import type { RolIngreso } from '../contracts/authentication';

/** Route file names in src/app, in tab bar order. */
export type TabRoute = 'index' | 'ingreso' | 'tickets' | 'abonos' | 'validar' | 'compartir' | 'ubicacion';

const TAB_ORDER: readonly TabRoute[] = ['index', 'ingreso', 'tickets', 'abonos', 'validar', 'compartir', 'ubicacion'];

/** Shown without a session and to a role that does not use Mobile (the administrator works in Web). */
const PUBLIC_TABS: readonly TabRoute[] = ['index', 'ingreso'];

const TABS_BY_ROLE: Record<RolIngreso, readonly TabRoute[]> = {
  pasajero: ['index', 'ingreso', 'tickets', 'abonos', 'ubicacion'],
  // Ubicación del servicio is passenger only in the API (GET /api/ubicacion/servicios), so the collector does not get it.
  cobrador: ['ingreso', 'validar', 'compartir'],
  administrador: PUBLIC_TABS,
};

/** Tabs of the session rol, or the public tabs when there is no session. */
export function visibleTabs(rol: RolIngreso | undefined): readonly TabRoute[] {
  const allowed = new Set<TabRoute>(rol === undefined ? PUBLIC_TABS : TABS_BY_ROLE[rol]);
  return TAB_ORDER.filter(route => allowed.has(route));
}
