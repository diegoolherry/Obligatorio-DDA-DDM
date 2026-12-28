import type { ITicketValidationService } from './ITicketValidationService';
import type {
  AbonoValidadoDto, ResultadoValidacion, ResultadoValidacionAbono, ResultadoValidacionDto, ResultadoValidacionTicketDto, TicketValidadoDto, TicketValidationFailure, TicketValidationResult,
} from '../../contracts/ticketValidation';
import type { AuthorizedRequest, AuthorizedResult } from '../../contracts/session';

/** The only capability this service needs from the session: authenticated requests. */
export interface AuthorizedRequester {
  authorizedRequest(request: AuthorizedRequest): Promise<AuthorizedResult>;
}

const messages: Record<TicketValidationFailure, string> = {
  unauthenticated: 'La sesión no es válida o venció. Ingresá nuevamente como cobrador.',
  forbidden: 'No podés validar en este tramo: el servicio no está asignado a tu cuenta de cobrador. El ticket no se validó.',
  invalid: 'La API rechazó la validación: falta el código o el tramo.',
  network: 'No hubo respuesta del servidor. Todavía no sabemos si el ticket se validó.',
  server: 'La API no está disponible. Todavía no sabemos si el ticket se validó.',
  configuration: 'Configurá EXPO_PUBLIC_API_URL con la raíz HTTPS de la API, sin credenciales, query ni fragmento.',
  invalidResponse: 'Respuesta inválida del servidor. Todavía no sabemos si el ticket se validó.',
  cancelled: 'Solicitud descartada; sin confirmación remota.',
};

const results: readonly ResultadoValidacion[] = ['valido', 'yaUtilizado', 'vencido', 'tramoIncorrecto', 'codigoInexistente', 'anuladoPorDevolucion'];
const abonoResults: readonly ResultadoValidacionAbono[] = ['valido', 'sinSaldo', 'vencido', 'noVigente', 'suspendido', 'tramoIncorrecto'];

function fail<T>(failure: TicketValidationFailure, status?: number): TicketValidationResult<T> {
  return status === undefined ? { ok: false, failure, message: messages[failure] }
    : { ok: false, failure, message: messages[failure], status };
}
function record(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}
function text(value: unknown): value is string {
  return typeof value === 'string' && value.length > 0;
}

function toTicket(value: unknown): TicketValidadoDto | undefined {
  if (!record(value) || !text(value.ticketId) || !text(value.servicioId) || !text(value.tramoId)
    || !text(value.origenNombre) || !text(value.destinoNombre) || !text(value.salida) || !text(value.llegada)
    || !(value.parado === undefined || typeof value.parado === 'boolean')) return undefined;
  return {
    ticketId: value.ticketId, servicioId: value.servicioId, tramoId: value.tramoId,
    origenNombre: value.origenNombre, destinoNombre: value.destinoNombre, salida: value.salida, llegada: value.llegada,
    ...(value.parado === true ? { parado: true } : {}),
  };
}

function toTicketValidation(value: Record<string, unknown>): ResultadoValidacionTicketDto | undefined {
  const resultado = results.find(item => item === value.resultado);
  if (resultado === undefined) return undefined;
  const used = value.usadoUtc;
  if (!(used === undefined || used === null || text(used))) return undefined;
  const hasTicket = value.ticket !== undefined && value.ticket !== null;
  const ticket = hasTicket ? toTicket(value.ticket) : null;
  if (ticket === undefined) return undefined;
  // Only an unknown code may come without a ticket; a ticket-less success is never trusted.
  if (ticket === null && resultado !== 'codigoInexistente') return undefined;
  return { tipo: 'ticket', resultado, ticket, usadoUtc: used ?? null };
}

function whole(value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value);
}
function day(value: unknown): value is string {
  return typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value);
}

/** A known abono result must carry all its data; saldo is never negative nor above iniciales. */
function toAbono(value: Record<string, unknown>, resultado: ResultadoValidacionAbono): AbonoValidadoDto | undefined {
  if (!text(value.abonoId) || !whole(value.orden) || !text(value.origenNombre) || !text(value.destinoNombre)
    || !whole(value.iniciales) || !whole(value.saldo) || value.saldo < 0 || value.saldo > value.iniciales
    || !day(value.vigenteDesde) || !day(value.vigenteHasta)) return undefined;
  return {
    resultado, abonoId: value.abonoId, orden: value.orden, origenNombre: value.origenNombre, destinoNombre: value.destinoNombre,
    iniciales: value.iniciales, saldo: value.saldo, vigenteDesde: value.vigenteDesde, vigenteHasta: value.vigenteHasta,
  };
}

/**
 * Reads `tipo` first. A missing or «ticket» tipo takes the unchanged ticket path; «abono» reads abono.resultado;
 * a tipo or abono result this app does not know becomes «desconocido» (nothing is confirmed) instead of failing.
 */
function toValidation(value: unknown): ResultadoValidacionDto | undefined {
  if (!record(value)) return undefined;
  const tipo = value.tipo;
  if (tipo === undefined || tipo === null || tipo === 'ticket') return toTicketValidation(value);
  if (tipo !== 'abono') return typeof tipo === 'string' ? { tipo: 'desconocido' } : undefined;
  const raw = value.abono;
  if (!record(raw) || !text(raw.resultado)) return undefined;
  const resultado = abonoResults.find(item => item === raw.resultado);
  if (resultado === undefined) return { tipo: 'desconocido' };
  const abono = toAbono(raw, resultado);
  return abono === undefined ? undefined : { tipo: 'abono', abono };
}

export class TicketValidationService implements ITicketValidationService {
  private readonly session: AuthorizedRequester;

  constructor(session: AuthorizedRequester) {
    this.session = session;
  }

  async validate(qrOpaco: string, servicioId: string, idValidacion: string): Promise<TicketValidationResult<ResultadoValidacionDto>> {
    if (!qrOpaco || !servicioId || !idValidacion) return fail('invalid');
    const result = await this.session.authorizedRequest({
      method: 'POST', path: '/api/validaciones-ticket', body: { qrOpaco, servicioId, idValidacion },
    });
    switch (result.outcome) {
      case 'unauthenticated': return fail('unauthenticated', result.status);
      case 'configuration': return fail('configuration');
      case 'network': return fail('network');
      case 'cancelled': return fail('cancelled');
      case 'invalidRequest': return fail('invalid');
      case 'invalidResponse': return fail('invalidResponse', result.status);
      case 'response': break;
    }
    const status = result.status;
    if (status === undefined) return fail('invalidResponse');
    if (status === 200) {
      const data = toValidation(result.body);
      return data === undefined ? fail('invalidResponse', status) : { ok: true, data };
    }
    if (status === 400) return fail('invalid', status);
    if (status === 401) return fail('unauthenticated', status);
    if (status === 403) return fail('forbidden', status);
    if (status >= 500) return fail('server', status);
    return fail('invalidResponse', status);
  }
}
