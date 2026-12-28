// Mirrors the DTOs of POST /api/validaciones-ticket (docs/reference/api.md). JSON is camelCase.

/** The six business outcomes; all are answered with HTTP 200. anuladoPorDevolucion: the payment was refunded; the ticket is not consumed. */
export type ResultadoValidacion = 'valido' | 'yaUtilizado' | 'vencido' | 'tramoIncorrecto' | 'codigoInexistente' | 'anuladoPorDevolucion';

export interface ValidarTicketRequestDto {
  /** Content read from the QR, sent unchanged. */
  qrOpaco: string;
  /** The service (tramo) the collector chose; ids come from GET /api/ubicacion/cobrador/servicios. */
  servicioId: string;
  /** UUID generated once per scan and reused on every retry of that scan; the API returns the stored answer for a repeat (L18). */
  idValidacion: string;
}

export interface TicketValidadoDto {
  ticketId: string;
  servicioId: string;
  tramoId: string;
  origenNombre: string;
  destinoNombre: string;
  /** Uruguay local time without zone, e.g. 2026-11-13T07:00:00. */
  salida: string;
  /** Uruguay local time without zone. */
  llegada: string;
  /** FIN-048: the passenger travels standing. Only present when true. */
  parado?: boolean;
}

export interface ResultadoValidacionTicketDto {
  /** Always «ticket» here; a legacy answer without `tipo` is read as a ticket. */
  tipo: 'ticket';
  resultado: ResultadoValidacion;
  /** Absent in the API only for codigoInexistente; normalised to null. */
  ticket: TicketValidadoDto | null;
  /** valido: when it was consumed; yaUtilizado: first use; UTC with trailing Z. Normalised to null when absent. */
  usadoUtc: string | null;
}

/** The six outcomes of an abono scan (abono.resultado). */
export type ResultadoValidacionAbono = 'valido' | 'sinSaldo' | 'vencido' | 'noVigente' | 'suspendido' | 'tramoIncorrecto';

export interface AbonoValidadoDto {
  resultado: ResultadoValidacionAbono;
  abonoId: string;
  orden: number;
  /** Stop pair of the abono; it works in both directions. */
  origenNombre: string;
  destinoNombre: string;
  iniciales: number;
  /** With «valido» it already discounts this scan («17 de 20»). */
  saldo: number;
  /** Calendar month as local dates «yyyy-MM-dd». */
  vigenteDesde: string;
  vigenteHasta: string;
}

export interface ResultadoValidacionAbonoDto {
  tipo: 'abono';
  abono: AbonoValidadoDto;
}

/** A `tipo` or `abono.resultado` this app does not know: nothing is confirmed. */
export interface ResultadoValidacionDesconocidoDto {
  tipo: 'desconocido';
}

/** What the collector's screen receives, discriminated by `tipo`. */
export type ResultadoValidacionDto = ResultadoValidacionTicketDto | ResultadoValidacionAbonoDto | ResultadoValidacionDesconocidoDto;

export type TicketValidationFailure = 'unauthenticated' | 'forbidden' | 'invalid' | 'network' | 'server'
  | 'configuration' | 'invalidResponse' | 'cancelled';

export type TicketValidationResult<T> =
  | { ok: true; data: T }
  | { ok: false; failure: TicketValidationFailure; message: string; status?: number };
