// Mirrors the DTOs of GET /api/abonos (docs/reference/api.md, «Abonos (MVP-006)»). JSON is camelCase.

export type EstadoAbono = 'activo' | 'agotado' | 'vencido' | 'suspendido';

export interface ParadaAbonoDto {
  /** Absent or null in some answers; the screens only use the name. */
  id: string | null;
  nombre: string;
}

export interface AbonoPasajeroDto {
  id: string;
  /** Position of the tramo in the itinerary, starting at 1. */
  orden: number;
  /** Stop pair of the tramo; the abono works in both directions. */
  origen: ParadaAbonoDto;
  destino: ParadaAbonoDto;
  /** Calendar month as local dates «yyyy-MM-dd». */
  vigenteDesde: string;
  vigenteHasta: string;
  iniciales: number;
  /** Remaining units, 0 <= saldo <= iniciales. */
  saldo: number;
  estado: EstadoAbono;
  /** Opaque code to render as a QR. Only sent while the abono is activo and already in force; never log it or show it as text. */
  qrOpaco: string | null;
  /** Why the QR is hidden, when it is. */
  motivoQrOculto: string | null;
}

export interface ConjuntoAbonosPasajeroDto {
  asignacionId: string;
  origen: ParadaAbonoDto;
  destino: ParadaAbonoDto;
  /** «yyyy-MM». */
  mes: string;
  vigenteDesde: string;
  vigenteHasta: string;
  suspendido: boolean;
  abonos: AbonoPasajeroDto[];
}

/** GET /api/abonos (rol Pasajero): only sets in force, the most recent month first. */
export interface ListaAbonosPasajeroDto {
  conjuntos: ConjuntoAbonosPasajeroDto[];
}

export type AbonosFailure = 'unauthenticated' | 'forbidden' | 'network' | 'server'
  | 'configuration' | 'invalidResponse' | 'cancelled';

export type AbonosResult<T> =
  | { ok: true; data: T }
  | { ok: false; failure: AbonosFailure; message: string; status?: number };

export type AbonosViewState =
  | { status: 'loading' }
  | { status: 'error'; message: string }
  | { status: 'ready'; data: ListaAbonosPasajeroDto };
