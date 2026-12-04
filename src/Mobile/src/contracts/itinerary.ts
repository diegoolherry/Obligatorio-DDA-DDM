export type PoliticaAsiento = 'sinAsiento' | 'asignacionAutomatica';

export interface ParadaDto {
  id: number;
  nombre: string;
}

export interface TramoItinerarioDto {
  orden: number;
  servicioId: string;
  tramoId: string;
  origen: ParadaDto;
  destino: ParadaDto;
  salida: string;
  llegada: string;
  importe: number;
  /** FIN-017: el importe o la hora no están publicados; los estimó el equipo. Ausente en intentos guardados antes del cambio. */
  precioEstimado?: boolean;
  salidaEstimada?: boolean;
  llegadaEstimada?: boolean;
  politicaAsiento: PoliticaAsiento;
}

export interface TransbordoDto {
  parada: ParadaDto;
  minutos: number;
}

export interface ItinerarioDto {
  salida: string;
  llegada: string;
  precioTotal: number;
  precioEstimado?: boolean;
  salidaEstimada?: boolean;
  llegadaEstimada?: boolean;
  transbordo: TransbordoDto | null;
  tramos: TramoItinerarioDto[];
}

export interface BusquedaItinerarioRequest {
  origenId: number;
  destinoId: number;
  /** yyyy-MM-dd */
  fecha: string;
}

export type ItineraryResult<T> = { ok: true; data: T } | { ok: false; message: string };
