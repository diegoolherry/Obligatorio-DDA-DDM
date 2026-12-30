import type { IAuthenticationService } from '../Authentication/IAuthenticationService';
import type { ItinerarioDto, TramoItinerarioDto } from '../../contracts/itinerary';
import type {
  AsientosServicioDto, CotizarCompraResponseDto, IniciarIntentoCompraResponseDto, IntentoPendienteResponseDto, PagoResponseDto,
  PurchaseResult, PurchaseStartResult, SeleccionTramoCompraDto, SincronizarPagoResponseDto, TramoParadoDto,
} from '../../contracts/purchase';

const genericMessage = 'La API no pudo completar la compra. Revise la conexión e intente verificar el estado.';
const unauthenticatedMessage = 'Ingrese con tu cuenta de pasajero para continuar.';
const ambiguousCreateMessage = 'No se pudo confirmar la creación del intento. No vuelva a crearlo automáticamente.';

const seatConflictMessage = 'El asiento elegido ya no está disponible o cambió la configuración del vehículo. Volvé a elegir o confirmá la asignación automática antes de reintentar.';
const seatNotAllowedMessage = 'Uno de los servicios no admite elegir asiento. Dejá que el servidor lo asigne.';
const standingMessage = 'No quedan asientos: se viaja parado. Para continuar hay que aceptarlo.';
const noSeatPlanMessage = 'El servicio no tiene un plano de asientos.';
const seatsOfflineMessage = 'No se pudo consultar la disponibilidad de asientos. Revisá la conexión e intentá de nuevo.';
const seatsErrorMessage = 'No se pudo consultar la disponibilidad de asientos.';

// API contract (docs/reference/api.md, FIN-047): 400 on creating the attempt; 409 on quote and payment start.
const departedReason = 'El servicio ya salió; no se puede comprar.';
export const departedMessage = 'Este servicio ya salió y no se puede comprar. Buscá otro viaje.';

const pendingMessage = 'No se pudo consultar si tenés una compra pendiente. Revisá la conexión e intentá de nuevo.';

type ApiReply = { outcome: string; status?: number; body?: unknown; motivo?: string };
const politicaTexto = { sinAsiento: 'sin asiento asignado', asignacionAutomatica: 'asignación automática' };
const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value);
const nonEmpty = (value: unknown): value is string => typeof value === 'string' && value.length > 0;
const isDateString = (value: unknown): value is string => nonEmpty(value) && Number.isFinite(Date.parse(value));
const isPlace = (value: unknown): boolean => isRecord(value) && nonEmpty(value.nombre);
// FIN-017: las marcas de estimación son opcionales (intentos anteriores no las tienen) pero, si llegan, deben ser booleanas.
const isOptionalFlag = (value: unknown): boolean => value === undefined || typeof value === 'boolean';
const hasEstimateFlags = (value: Record<string, unknown>): boolean =>
  isOptionalFlag(value.precioEstimado) && isOptionalFlag(value.salidaEstimada) && isOptionalFlag(value.llegadaEstimada);
const isLeg = (value: unknown): value is TramoItinerarioDto => isRecord(value)
  && Number.isInteger(value.orden) && Number(value.orden) > 0
  && nonEmpty(value.servicioId) && nonEmpty(value.tramoId)
  && isPlace(value.origen) && isPlace(value.destino)
  && isDateString(value.salida) && isDateString(value.llegada)
  && typeof value.importe === 'number' && Number.isFinite(value.importe) && hasEstimateFlags(value) && isOptionalFlag(value.parado)
  && (value.politicaAsiento === 'sinAsiento' || value.politicaAsiento === 'asignacionAutomatica');
const isTransfer = (value: unknown): boolean => isRecord(value) && isPlace(value.parada)
  && Number.isInteger(value.minutos);
const isItinerary = (value: unknown): value is ItinerarioDto => isRecord(value)
  && isDateString(value.salida) && isDateString(value.llegada)
  && typeof value.precioTotal === 'number' && Number.isFinite(value.precioTotal) && hasEstimateFlags(value)
  && Array.isArray(value.tramos) && value.tramos.length > 0 && value.tramos.every(isLeg)
  && new Set(value.tramos.map(tramo => tramo.orden)).size === value.tramos.length
  && (value.transbordo === null || isTransfer(value.transbordo));
const isAttempt = (value: unknown): value is IniciarIntentoCompraResponseDto => isRecord(value)
  && nonEmpty(value.intentoId) && nonEmpty(value.holdVenceEn) && isItinerary(value.itinerario);
const isQuote = (value: unknown): value is CotizarCompraResponseDto => isRecord(value)
  && nonEmpty(value.intentoId) && nonEmpty(value.holdVenceEn) && nonEmpty(value.huellaCotizacion)
  && isItinerary(value.cotizacionActual) && isItinerary(value.cotizacionOriginal) && typeof value.cambioPrecio === 'boolean';
const states = ['pendiente', 'desconocido', 'aprobado', 'rechazado', 'devolucionPendiente', 'devuelto'];
const isPayment = (value: unknown): value is PagoResponseDto => isRecord(value)
  && nonEmpty(value.pagoId) && nonEmpty(value.intentoId) && typeof value.estado === 'string'
  && states.includes(value.estado) && typeof value.importe === 'number' && nonEmpty(value.moneda) && nonEmpty(value.holdVenceEn)
  && (value.checkoutUrl === null || typeof value.checkoutUrl === 'string') && isOptionalFlag(value.servicioSalido);
const isTicket = (value: unknown): boolean => isRecord(value) && nonEmpty(value.ticketId)
  && Number.isInteger(value.orden) && nonEmpty(value.servicioId) && nonEmpty(value.tramoId)
  && nonEmpty(value.origenNombre) && nonEmpty(value.destinoNombre) && typeof value.importe === 'number'
  && (value.numeroAsiento === null || Number.isInteger(value.numeroAsiento)) && nonEmpty(value.qrOpaco) && isOptionalFlag(value.parado);
const isPurchase = (value: unknown): boolean => isRecord(value) && nonEmpty(value.compraId)
  && nonEmpty(value.intentoId) && nonEmpty(value.pagoId) && typeof value.importeTotal === 'number'
  && Array.isArray(value.tickets) && value.tickets.every(isTicket);
const isSync = (value: unknown): value is SincronizarPagoResponseDto => isRecord(value)
  && isPayment(value.pago) && (value.compra === null || isPurchase(value.compra));
const isPending = (value: unknown): value is IntentoPendienteResponseDto => isRecord(value)
  && isAttempt(value.intento) && (value.pago === null || (isPayment(value.pago) && value.pago.intentoId === value.intento.intentoId));
const isSeatPlan = (value: unknown, servicioId: string): value is AsientosServicioDto => isRecord(value)
  && value.servicioId === servicioId && nonEmpty(value.salidaId) && Array.isArray(value.asientos)
  && value.asientos.every(seat => isRecord(seat) && Number.isInteger(seat.numero) && Number(seat.numero) > 0
    && typeof seat.disponible === 'boolean')
  && new Set(value.asientos.map(seat => seat.numero)).size === value.asientos.length;
const isSeatNumber = (value: unknown): boolean => value === undefined || (Number.isInteger(value) && Number(value) > 0);
const isCreationKey = (value: string): boolean =>
  /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/.test(value) && /[1-9a-fA-F]/.test(value);
const safeId = (id: string): boolean => /^[A-Za-z0-9-]+$/.test(id);
const attemptPath = (id: string): string | undefined => /^[A-Za-z0-9-]+$/.test(id)
  ? `/api/intentos-compra/${id}` : undefined;

export type PurchaseFinalization = 'confirmed' | 'refunded' | 'expired';

export function canFinishPurchase(state: string, holdUntil: string | undefined, paymentState: string | undefined, now: number): boolean {
  if (state === 'confirmed' || state === 'refunded') return true;
  if (state !== 'expired' && state !== 'rejected' && state !== 'error') return false;
  if (state === 'rejected' && paymentState !== 'rechazado') return false;
  if (paymentState !== undefined && paymentState !== 'rechazado') return false;
  if (!holdUntil) return false;
  const deadline = Date.parse(holdUntil);
  return Number.isFinite(deadline) && deadline <= now;
}

/**
 * FIN-030: request legs in route order. Only legs with automatic assignment carry a chosen seat; a leg without a choice
 * (or a sinAsiento leg) is sent without numeroAsiento, so the API keeps assigning it automatically.
 */
export function buildSeatSelection(tramos: TramoItinerarioDto[], chosen: Record<number, number | undefined>): SeleccionTramoCompraDto[] {
  return [...tramos].sort((a, b) => a.orden - b.orden).map(({ orden, servicioId, politicaAsiento }) => {
    const seat = politicaAsiento === 'asignacionAutomatica' ? chosen[orden] : undefined;
    return seat === undefined ? { orden, servicioId } : { orden, servicioId, numeroAsiento: seat };
  });
}

/** FIN-048: a single full leg makes the whole itinerary impossible to buy. */
export function isSoldOut(itinerary: Pick<ItinerarioDto, 'tramos'>): boolean {
  return itinerary.tramos.some(leg => leg.disponibilidad === 'completo');
}

/** Seat line of a search result leg. */
export function searchSeatText(leg: Pick<TramoItinerarioDto, 'politicaAsiento' | 'disponibilidad'>): string {
  if (leg.disponibilidad === 'completo') return 'Completo: no quedan lugares';
  if (leg.disponibilidad === 'soloParados') return 'No quedan asientos: se viaja parado';
  return `Asiento: ${politicaTexto[leg.politicaAsiento]}`;
}

type SeatsOfLeg = { state: string; plan?: AsientosServicioDto };

/** A loaded plan that shows a seat. False while loading or after a failed load. */
export function hasFreeSeat(load: SeatsOfLeg | undefined): boolean {
  return load?.plan?.asientos.some(seat => seat.disponible) === true;
}

/** A loaded plan with every seat taken. It does not say whether there is standing room (the maximum may be 0). */
export function isFullPlan(load: SeatsOfLeg | undefined): boolean {
  const seats = load?.plan?.asientos;
  return seats !== undefined && seats.length > 0 && seats.every(seat => !seat.disponible);
}

/**
 * FIN-048: whether an ordinary 409 on this create means there are no places left: no seat was chosen (so none can be
 * the reason) and a leg was already full, or standing had been accepted.
 */
export function noRoomOnConflict(selection: SeleccionTramoCompraDto[], fullLegs: number[], accepted: string): boolean {
  return selection.every(item => item.numeroAsiento === undefined)
    && (accepted !== '' || selection.some(item => fullLegs.includes(item.orden)));
}

/**
 * FIN-048: legs the passenger has to accept to travel standing. A leg with a chosen seat never stands. Only the API
 * rejection or the search say so; a free seat in the plan, newer than the search, means seated.
 */
export function standingLegs(
  tramos: TramoItinerarioDto[], plans: Record<number, SeatsOfLeg | undefined>,
  chosen: Record<number, number | undefined>, rejected: TramoParadoDto[],
): TramoParadoDto[] {
  return [...tramos].sort((a, b) => a.orden - b.orden).filter(leg => {
    if (chosen[leg.orden] !== undefined) return false;
    if (rejected.some(item => item.orden === leg.orden && item.servicioId === leg.servicioId)) return true;
    return leg.disponibilidad === 'soloParados' && !hasFreeSeat(plans[leg.orden]);
  }).map(leg => ({ orden: leg.orden, servicioId: leg.servicioId, origenNombre: leg.origen.nombre, destinoNombre: leg.destino.nombre }));
}

/** Identifies the exact legs an acceptance covers; '' when nobody stands. */
export function standingKey(legs: Pick<TramoParadoDto, 'orden' | 'servicioId'>[]): string {
  return legs.map(leg => `${leg.orden}:${leg.servicioId}`).join(',');
}

/** Seat part of a quote line. resumed/accepted: the attempt already holds a seat on a leg that is not standing. */
export function legSeatText(leg: TramoItinerarioDto, chosen: number | undefined, resumed: boolean, accepted: boolean): string {
  if (leg.politicaAsiento === 'sinAsiento') return 'sin asiento';
  if (leg.parado) return 'Va parado';
  if (chosen !== undefined) return `asiento ${chosen} elegido`;
  return resumed || accepted ? 'con asiento' : 'asiento automático';
}

export class PurchaseService {
  private readonly authentication: IAuthenticationService;

  constructor(authentication: IAuthenticationService) { this.authentication = authentication; }

  // FIN-030: read-only seat plan of the service interval; it never reserves a seat. The endpoint is public, but it is
  // only called inside the passenger purchase (which already requires the session), so it reuses that request path.
  async getSeatAvailability(servicioId: string): Promise<PurchaseResult<AsientosServicioDto>> {
    if (!safeId(servicioId)) return { ok: false, kind: 'error', message: seatsErrorMessage };
    const reply = await this.authentication.authorizedRequest({ method: 'GET', path: `/api/servicios/${servicioId}/asientos` });
    if (reply.outcome === 'network' || reply.outcome === 'cancelled') return { ok: false, kind: 'unknown', message: seatsOfflineMessage, status: reply.status };
    if (reply.outcome !== 'response') return { ok: false, kind: 'error', message: reply.outcome === 'unauthenticated' ? unauthenticatedMessage : seatsErrorMessage, status: reply.status };
    if (reply.status === 409) return { ok: false, kind: 'error', message: noSeatPlanMessage, status: 409 };
    if (reply.status === 404) return { ok: false, kind: 'error', message: 'El servicio ya no existe.', status: 404 };
    return reply.status === 200 && isSeatPlan(reply.body, servicioId)
      ? { ok: true, data: reply.body, status: 200 }
      : { ok: false, kind: 'error', message: seatsErrorMessage, status: reply.status };
  }

  // claveCreacion (optional) lets the UI repeat an ambiguous create with the identical request without a second hold.
  async createAttempt(tramos: SeleccionTramoCompraDto[], claveCreacion?: string, aceptaParados = false): Promise<PurchaseResult<IniciarIntentoCompraResponseDto>> {
    if (tramos.length < 1 || tramos.some(item => !Number.isInteger(item.orden) || item.orden < 1 || !item.servicioId || !isSeatNumber(item.numeroAsiento))
      || (claveCreacion !== undefined && !isCreationKey(claveCreacion))) {
      return { ok: false, kind: 'error', message: 'El itinerario no contiene una selección válida.' };
    }
    const selection = tramos.map(({ orden, servicioId, numeroAsiento }) =>
      numeroAsiento === undefined ? { orden, servicioId } : { orden, servicioId, numeroAsiento });
    const request = claveCreacion === undefined ? { tramos: selection } : { claveCreacion, tramos: selection };
    const body = aceptaParados ? { ...request, aceptaParados: true } : request;
    const reply = await this.authentication.authorizedRequest({ method: 'POST', path: '/api/intentos-compra', body });
    if (reply.outcome === 'network' || reply.outcome === 'cancelled' || reply.outcome === 'invalidResponse') {
      return { ok: false, kind: 'ambiguous', message: ambiguousCreateMessage, status: reply.status };
    }
    if (reply.outcome !== 'response') return { ok: false, kind: 'error', message: reply.outcome === 'unauthenticated' ? unauthenticatedMessage : genericMessage, status: reply.status };
    if (reply.status === undefined || reply.status >= 500) return { ok: false, kind: 'ambiguous', message: ambiguousCreateMessage, status: reply.status };
    if (reply.status >= 200 && reply.status < 300) return isAttempt(reply.body)
      ? { ok: true, data: reply.body, status: reply.status }
      : { ok: false, kind: 'ambiguous', message: ambiguousCreateMessage, status: reply.status };
    // Only legs that were requested without a chosen seat can stand; anything else is an ordinary conflict.
    const standing = reply.status === 409 ? reply.tramosParados : undefined;
    if (standing?.every(leg => selection.some(item => item.orden === leg.orden && item.servicioId === leg.servicioId && !('numeroAsiento' in item)))) {
      return { ok: false, kind: 'standing', tramos: standing, message: standingMessage, status: 409 };
    }
    if (reply.status === 409) return { ok: false, kind: 'conflict', message: seatConflictMessage, status: 409 };
    if (reply.status === 400 && reply.motivo === departedReason) return { ok: false, kind: 'departed', message: departedMessage, status: 400 };
    if (reply.status === 400) return { ok: false, kind: 'error', message: seatNotAllowedMessage, status: 400 };
    return { ok: false, kind: 'error', message: genericMessage, status: reply.status };
  }

  // 200 -> pending attempt, 204 -> nothing pending (data null). Runs with the current session only.
  async getPendingAttempt(): Promise<PurchaseResult<IntentoPendienteResponseDto | null>> {
    const reply = await this.authentication.authorizedRequest({ method: 'GET', path: '/api/intentos-compra/pendiente' });
    if (reply.outcome === 'network' || reply.outcome === 'cancelled' || reply.outcome === 'invalidResponse') return { ok: false, kind: 'unknown', message: pendingMessage, status: reply.status };
    if (reply.outcome !== 'response') return { ok: false, kind: 'error', message: reply.outcome === 'unauthenticated' ? unauthenticatedMessage : genericMessage, status: reply.status };
    if (reply.status === 204) return { ok: true, data: null, status: 204 };
    if (reply.status === 200 && isPending(reply.body)) return { ok: true, data: reply.body, status: 200 };
    return { ok: false, kind: reply.status === undefined || reply.status >= 500 || reply.status === 200 ? 'unknown' : 'error', message: reply.status === 200 || (reply.status ?? 500) >= 500 ? pendingMessage : genericMessage, status: reply.status };
  }

  async getQuote(id: string): Promise<PurchaseResult<CotizarCompraResponseDto>> {
    const base = attemptPath(id);
    if (!base) return { ok: false, kind: 'error', message: genericMessage };
    const reply = await this.authentication.authorizedRequest({ method: 'GET', path: `${base}/cotizacion` });
    if (reply.outcome === 'network' || reply.outcome === 'cancelled') return { ok: false, kind: 'error', message: genericMessage };
    if (reply.outcome !== 'response') return { ok: false, kind: 'error', message: reply.outcome === 'unauthenticated' ? unauthenticatedMessage : genericMessage, status: reply.status };
    if (reply.status === 409 && reply.motivo === departedReason) return { ok: false, kind: 'departed', message: departedMessage, status: 409 };
    if (reply.status === 409) return { ok: false, kind: 'error', message: 'El intento venció o la selección ya no está disponible. El hold original no se extiende.', status: 409 };
    return reply.status === 200 && isQuote(reply.body)
      ? { ok: true, data: reply.body, status: reply.status }
      : { ok: false, kind: 'error', message: genericMessage, status: reply.status };
  }

  async startPayment(id: string, fingerprint: string): Promise<PurchaseStartResult> {
    const base = attemptPath(id);
    if (!base || !/^[a-fA-F0-9]{64}$/.test(fingerprint)) return { kind: 'error', message: 'La cotización aceptada no es válida.' };
    const reply: ApiReply = await this.authentication.authorizedRequest({
      method: 'POST', path: `${base}/pagos`, body: { huellaCotizacionAceptada: fingerprint },
    });
    if (reply.outcome === 'network' || reply.outcome === 'cancelled' || reply.outcome === 'invalidResponse') return { kind: 'unknown', message: 'No se pudo confirmar el inicio del pago. Verifique su estado antes de intentar otra acción.', status: reply.status };
    if (reply.outcome !== 'response') return { kind: 'error', message: reply.outcome === 'unauthenticated' ? unauthenticatedMessage : genericMessage, status: reply.status };
    if (reply.status === 409) {
      if (reply.motivo === departedReason) return { kind: 'departed', message: departedMessage, status: 409 };
      const current = await this.getQuote(id);
      if (current.ok) return { kind: 'quoteChanged', quote: current.data };
      return { kind: current.kind === 'departed' ? 'departed' : 'error', message: current.message, status: current.status };
    }
    if (reply.status === undefined || reply.status >= 500) return { kind: 'unknown', message: 'No se pudo confirmar el inicio del pago. Verifique su estado antes de intentar otra acción.', status: reply.status };
    if (reply.status === 202) return { kind: 'unknown', message: 'El inicio del pago quedó pendiente. Verifique el estado de este mismo intento.', status: 202 };
    if (reply.status >= 200 && reply.status < 300) return isPayment(reply.body)
      ? { kind: 'started', payment: reply.body, status: reply.status }
      : { kind: 'unknown', message: 'No se pudo leer la respuesta de inicio. Verifique el estado del mismo intento.', status: reply.status };
    return { kind: 'error', message: genericMessage, status: reply.status };
  }

  async syncPayment(id: string): Promise<PurchaseResult<SincronizarPagoResponseDto>> {
    const base = attemptPath(id);
    if (!base) return { ok: false, kind: 'error', message: genericMessage };
    const reply = await this.authentication.authorizedRequest({ method: 'POST', path: `${base}/pagos/sincronizar` });
    if (reply.outcome === 'network' || reply.outcome === 'cancelled' || reply.outcome === 'invalidResponse') return { ok: false, kind: 'unknown', message: 'No se pudo verificar el pago. Conserve este intento y vuelva a intentar la verificación.', status: reply.status };
    if (reply.outcome !== 'response') return { ok: false, kind: 'error', message: reply.outcome === 'unauthenticated' ? unauthenticatedMessage : genericMessage, status: reply.status };
    if (reply.status === undefined || reply.status >= 500) return { ok: false, kind: 'unknown', message: 'No se pudo verificar el pago. Conserve este intento y reintente la verificación.', status: reply.status };
    if (reply.status === 202) return { ok: false, kind: 'unknown', message: 'El pago sigue pendiente. Vuelva a verificar el mismo intento.', status: 202 };
    return reply.status === 200 && isSync(reply.body)
      ? { ok: true, data: reply.body, status: reply.status }
      : { ok: false, kind: 'error', message: genericMessage, status: reply.status };
  }

  async cancelAttempt(id: string): Promise<PurchaseResult<null>> {
    const base = attemptPath(id);
    if (!base) return { ok: false, kind: 'error', message: genericMessage };
    const reply = await this.authentication.authorizedRequest({ method: 'POST', path: `${base}/cancelacion` });
    if (reply.outcome === 'network' || reply.outcome === 'cancelled' || reply.outcome === 'invalidResponse')
      return { ok: false, kind: 'unknown', message: 'No se pudo confirmar la cancelación. Verifique el estado antes de iniciar otra compra.', status: reply.status };
    if (reply.outcome !== 'response') return { ok: false, kind: 'error', message: reply.outcome === 'unauthenticated' ? unauthenticatedMessage : genericMessage, status: reply.status };
    if (reply.status === 204) return { ok: true, data: null, status: 204 };
    if (reply.status === undefined || reply.status >= 500)
      return { ok: false, kind: 'unknown', message: 'No se pudo confirmar la cancelación. Verifique el estado antes de iniciar otra compra.', status: reply.status };
    return { ok: false, kind: 'error', message: reply.status === 409
      ? 'No se puede cancelar porque el pago puede estar en proceso. Verifique el mismo intento.' : genericMessage, status: reply.status };
  }
}
