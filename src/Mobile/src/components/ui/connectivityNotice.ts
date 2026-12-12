/**
 * FIN-035: what the global connectivity notice shows. hidden = online; full = compact notice with a close cross;
 * indicator = the user closed it during this outage, so only a minimal «Sin conexión» remains. No React imports.
 */
export type ConnectivityNotice = 'hidden' | 'full' | 'indicator';
export type ConnectivityEvent = 'offline' | 'online' | 'dismiss';

export function nextNotice(current: ConnectivityNotice, event: ConnectivityEvent): ConnectivityNotice {
  if (event === 'online') return 'hidden';
  if (event === 'dismiss') return current === 'full' ? 'indicator' : current;
  // A repeated offline event of the same outage keeps the user's dismissal; a new outage shows the full notice.
  return current === 'hidden' ? 'full' : current;
}
