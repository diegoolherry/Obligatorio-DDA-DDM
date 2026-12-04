import type {
  ConsultaUbicacionResponse, LocationResult, PaginaServiciosUbicacionDto, PublicacionPosicionResponse,
} from '../../contracts/location';

export interface ILocationService {
  /** Cobrador: one page of today's services assigned to the signed-in collector. */
  listCollectorServices(page: number, size: number): Promise<LocationResult<PaginaServiciosUbicacionDto>>;
  /** Cobrador: publishes one position; coordinates are rounded to 6 decimals. */
  publishPosition(serviceId: string, latitude: number, longitude: number): Promise<LocationResult<PublicacionPosicionResponse>>;
  /** Pasajero: one page of today's services. */
  listPassengerServices(page: number, size: number): Promise<LocationResult<PaginaServiciosUbicacionDto>>;
  /** Pasajero: last position, delay state and academic parameters of a service. */
  getServiceLocation(serviceId: string): Promise<LocationResult<ConsultaUbicacionResponse>>;
}
