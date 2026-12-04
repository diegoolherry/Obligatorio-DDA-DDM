import type { PaginaServiciosUbicacionDto, ServicioUbicacionDto } from '../../contracts/location';

/** Services requested per page; the API accepts 1 to 50. */
export const servicePageSize = 20;

/** Services already shown in the list and the next page to ask for. */
export interface ServicePages {
  services: ServicioUbicacionDto[];
  total: number;
  nextPage: number;
}

export function firstPage(page: PaginaServiciosUbicacionDto): ServicePages {
  return appendPage({ services: [], total: 0, nextPage: 1 }, page);
}

/** Adds a page without repeating a service already shown (the list can move between requests). */
export function appendPage(current: ServicePages, page: PaginaServiciosUbicacionDto): ServicePages {
  const known = new Set(current.services.map(item => item.id));
  const services = [...current.services, ...page.items.filter(item => !known.has(item.id))];
  // An empty page means the list ended, even if the total said otherwise: stop asking.
  const total = page.items.length === 0 ? services.length : page.total;
  return { services, total, nextPage: page.pagina + 1 };
}

export function hasMore(pages: ServicePages): boolean {
  return pages.services.length < pages.total;
}
