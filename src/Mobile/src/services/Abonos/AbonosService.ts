import type { IAbonosService } from './IAbonosService';
import type {
  AbonoPasajeroDto, AbonosFailure, AbonosResult, ConjuntoAbonosPasajeroDto, EstadoAbono, ListaAbonosPasajeroDto, ParadaAbonoDto,
} from '../../contracts/abonos';
import type { AuthorizedRequest, AuthorizedResult } from '../../contracts/session';

/** The only capability this service needs from the session: authenticated requests. */
export interface AuthorizedRequester {
  authorizedRequest(request: AuthorizedRequest): Promise<AuthorizedResult>;
}

const messages: Record<AbonosFailure, string> = {
  unauthenticated: 'La sesión no es válida o venció. Ingresá nuevamente.',
  forbidden: 'Tu cuenta no tiene permiso para ver abonos. Ingresá con una cuenta de pasajero.',
  network: 'No se pudo conectar con la API o se agotó el tiempo. Revisá la conexión y reintentá.',
  server: 'La API no está disponible. Reintentá en unos minutos.',
  configuration: 'Configurá EXPO_PUBLIC_API_URL con la raíz HTTPS de la API, sin credenciales, query ni fragmento.',
  invalidResponse: 'Respuesta inválida del servidor. Reintentá.',
  cancelled: 'Solicitud descartada; sin confirmación remota.',
};

function fail<T>(failure: AbonosFailure, status?: number): AbonosResult<T> {
  return status === undefined ? { ok: false, failure, message: messages[failure] }
    : { ok: false, failure, message: messages[failure], status };
}

function record(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}
function text(value: unknown): value is string {
  return typeof value === 'string' && value.length > 0;
}
function day(value: unknown): value is string {
  return typeof value === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(value);
}
function whole(value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value);
}
function isState(value: unknown): value is EstadoAbono {
  return value === 'activo' || value === 'agotado' || value === 'vencido' || value === 'suspendido';
}
/** A string, or an absent/null value that is normalised to null; anything else is malformed. */
function optionalText(value: unknown): string | null | undefined {
  if (value === undefined || value === null) return null;
  return typeof value === 'string' ? value : undefined;
}

function toParada(value: unknown): ParadaAbonoDto | undefined {
  if (!record(value) || !text(value.nombre)) return undefined;
  return { id: typeof value.id === 'string' ? value.id : null, nombre: value.nombre };
}

function toAbono(value: unknown): AbonoPasajeroDto | undefined {
  if (!record(value) || !text(value.id) || !whole(value.orden) || value.orden < 1 || !isState(value.estado)
    || !day(value.vigenteDesde) || !day(value.vigenteHasta)
    || !whole(value.iniciales) || !whole(value.saldo) || value.saldo < 0 || value.saldo > value.iniciales) return undefined;
  const origen = toParada(value.origen);
  const destino = toParada(value.destino);
  const qrOpaco = optionalText(value.qrOpaco);
  const motivoQrOculto = optionalText(value.motivoQrOculto);
  if (!origen || !destino || qrOpaco === undefined || motivoQrOculto === undefined) return undefined;
  return {
    id: value.id, orden: value.orden, origen, destino, vigenteDesde: value.vigenteDesde, vigenteHasta: value.vigenteHasta,
    iniciales: value.iniciales, saldo: value.saldo, estado: value.estado,
    qrOpaco: qrOpaco === '' ? null : qrOpaco, motivoQrOculto,
  };
}

function toConjunto(value: unknown): ConjuntoAbonosPasajeroDto | undefined {
  if (!record(value) || !text(value.asignacionId) || !text(value.mes) || !day(value.vigenteDesde) || !day(value.vigenteHasta)
    || typeof value.suspendido !== 'boolean' || !Array.isArray(value.abonos)) return undefined;
  const origen = toParada(value.origen);
  const destino = toParada(value.destino);
  const abonos = value.abonos.map(toAbono);
  if (!origen || !destino || !abonos.every((item): item is AbonoPasajeroDto => item !== undefined)) return undefined;
  return {
    asignacionId: value.asignacionId, origen, destino, mes: value.mes,
    vigenteDesde: value.vigenteDesde, vigenteHasta: value.vigenteHasta, suspendido: value.suspendido, abonos,
  };
}

function toList(value: unknown): ListaAbonosPasajeroDto | undefined {
  if (!record(value) || !Array.isArray(value.conjuntos)) return undefined;
  const conjuntos = value.conjuntos.map(toConjunto);
  return conjuntos.every((item): item is ConjuntoAbonosPasajeroDto => item !== undefined) ? { conjuntos } : undefined;
}

export class AbonosService implements IAbonosService {
  private readonly session: AuthorizedRequester;

  constructor(session: AuthorizedRequester) {
    this.session = session;
  }

  async listAbonos(): Promise<AbonosResult<ListaAbonosPasajeroDto>> {
    const result = await this.session.authorizedRequest({ method: 'GET', path: '/api/abonos' });
    switch (result.outcome) {
      case 'unauthenticated': return fail('unauthenticated', result.status);
      case 'configuration': return fail('configuration');
      case 'network': return fail('network');
      case 'cancelled': return fail('cancelled');
      case 'invalidRequest': return fail('invalidResponse');
      case 'invalidResponse': return fail('invalidResponse', result.status);
      case 'response': break;
    }
    const status = result.status;
    if (status === undefined) return fail('invalidResponse');
    if (status === 200) {
      const data = toList(result.body);
      return data === undefined ? fail('invalidResponse', status) : { ok: true, data };
    }
    if (status === 401) return fail('unauthenticated', status);
    if (status === 403) return fail('forbidden', status);
    if (status >= 500) return fail('server', status);
    return fail('invalidResponse', status);
  }
}
