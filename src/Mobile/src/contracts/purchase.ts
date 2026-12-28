import type { ItinerarioDto } from './itinerary';

export type EstadoPago = 'pendiente' | 'desconocido' | 'aprobado' | 'rechazado' | 'devolucionPendiente' | 'devuelto';
export type PoliticaAsiento = 'sinAsiento' | 'asignacionAutomatica';

/** numeroAsiento is optional (FIN-003): without it the API assigns the first free seat of that leg. */
export interface SeleccionTramoCompraDto { orden: number; servicioId: string; numeroAsiento?: number; }
/** claveCreacion makes the create idempotent: repeating it with the same selection returns the stored attempt. */
/** aceptaParados (FIN-048): consent for the whole purchase; sent only after the passenger accepts. */
export interface IniciarIntentoCompraRequestDto { claveCreacion?: string; tramos: SeleccionTramoCompraDto[]; aceptaParados?: boolean; }
/** A leg named by the 409 requiereViajarParado. */
export interface TramoParadoDto { orden: number; servicioId: string; origenNombre: string; destinoNombre: string; }
/** Seat availability for the service interval; read-only, it never reserves a seat. */
export interface AsientoDisponibilidadDto { numero: number; disponible: boolean; }
export interface AsientosServicioDto { servicioId: string; salidaId: string; asientos: AsientoDisponibilidadDto[]; }
export interface IniciarIntentoCompraResponseDto {
  intentoId: string;
  itinerario: ItinerarioDto;
  holdVenceEn: string;
}
export interface CotizarCompraResponseDto {
  intentoId: string;
  cotizacionOriginal: ItinerarioDto;
  cotizacionActual: ItinerarioDto;
  cambioPrecio: boolean;
  huellaCotizacion: string;
  holdVenceEn: string;
}
export interface IniciarPagoRequestDto { huellaCotizacionAceptada: string; }
export interface PagoResponseDto {
  pagoId: string;
  intentoId: string;
  estado: EstadoPago;
  importe: number;
  moneda: string;
  checkoutUrl: string | null;
  // FIN-047: the trip of this pending payment already departed, so the API sends no checkout.
  servicioSalido?: boolean;
  holdVenceEn: string;
}
export interface TicketEmitidoDto {
  ticketId: string;
  orden: number;
  servicioId: string;
  tramoId: string;
  origenNombre: string;
  destinoNombre: string;
  salida?: string;
  llegada?: string;
  importe: number;
  politicaAsiento: PoliticaAsiento;
  numeroAsiento: number | null;
  parado?: boolean;
  qrOpaco: string;
}
export interface CompraConfirmadaResponseDto {
  compraId: string;
  intentoId: string;
  pagoId: string;
  confirmadoUtc: string;
  importeTotal: number;
  tickets: TicketEmitidoDto[];
}
export interface IntentoPendienteResponseDto {
  intento: IniciarIntentoCompraResponseDto;
  pago: PagoResponseDto | null;
}
export interface SincronizarPagoResponseDto { pago: PagoResponseDto; compra: CompraConfirmadaResponseDto | null; }

// conflict: the chosen seat (or the vehicle configuration) changed; the UI refreshes the plan before retrying.
export type PurchaseResult<T> = { ok: true; data: T; status: number } | {
  ok: false; kind: 'error' | 'ambiguous' | 'unknown' | 'conflict' | 'departed'; message: string; status?: number;
} | { ok: false; kind: 'standing'; tramos: TramoParadoDto[]; message: string; status: number };
export type PurchaseStartResult =
  | { kind: 'started'; payment: PagoResponseDto; status: number }
  | { kind: 'unknown'; message: string; status?: number }
  | { kind: 'quoteChanged'; quote: CotizarCompraResponseDto }
  | { kind: 'departed'; message: string; status?: number }
  | { kind: 'error'; message: string; status?: number };
