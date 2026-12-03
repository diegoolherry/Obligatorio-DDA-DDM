// Pure display and view-state helpers for «Mis abonos». No React Native imports.
import type {
  AbonoPasajeroDto, AbonosViewState, ConjuntoAbonosPasajeroDto, EstadoAbono,
} from '../../contracts/abonos';

export type AbonoBadgeKind = 'success' | 'neutral' | 'warning' | 'error';

/** Label plus glyph, so the state never depends on color alone. */
export function estadoBadge(estado: EstadoAbono): { label: string; icon: string; kind: AbonoBadgeKind } {
  switch (estado) {
    case 'activo': return { label: 'Activo', icon: '✓', kind: 'success' };
    case 'agotado': return { label: 'Agotado', icon: '⊘', kind: 'neutral' };
    case 'vencido': return { label: 'Vencido', icon: '✕', kind: 'error' };
    case 'suspendido': return { label: 'Suspendido', icon: 'Ⅱ', kind: 'warning' };
  }
}

/** True only when the list loaded and there is no abono to show. */
export function isEmptyList(state: AbonosViewState): boolean {
  return state.status === 'ready' && state.data.conjuntos.every(conjunto => conjunto.abonos.length === 0);
}

/** The abonos of a set by tramo; the input is not mutated. */
export function sortedAbonos(conjunto: ConjuntoAbonosPasajeroDto): AbonoPasajeroDto[] {
  return [...conjunto.abonos].sort((a, b) => a.orden - b.orden);
}

/** Sets only need their own heading when there are several; one set is already the screen's subject. */
export function needsSetHeading(state: AbonosViewState): boolean {
  return state.status === 'ready' && state.data.conjuntos.filter(conjunto => conjunto.abonos.length > 0).length > 1;
}

const months = ['Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'];

/** «Noviembre 2026» from a local date «yyyy-MM-dd» (the first day of the month). */
export function vigenciaLabel(vigenteDesde: string): string {
  const match = /^(\d{4})-(\d{2})-\d{2}$/.exec(vigenteDesde);
  const month = match ? months[Number(match[2]) - 1] : undefined;
  return match && month ? `${month} ${match[1]}` : 'Vigencia no disponible';
}

export function paradasTitle(abono: AbonoPasajeroDto): string {
  return `${abono.origen.nombre} – ${abono.destino.nombre}`;
}

export function setHeading(conjunto: ConjuntoAbonosPasajeroDto): string {
  return `${conjunto.origen.nombre} – ${conjunto.destino.nombre} · ${vigenciaLabel(conjunto.vigenteDesde)}`;
}

export function tramoLabel(abono: AbonoPasajeroDto, total: number): string {
  return `Tramo ${abono.orden} de ${total}`;
}

/** «18 de 20». */
export function saldoText(abono: AbonoPasajeroDto): string {
  return `${abono.saldo} de ${abono.iniciales}`;
}

/** Share of the initial units still available, 0 to 1, for the progress bar. */
export function saldoFraction(abono: AbonoPasajeroDto): number {
  if (abono.iniciales <= 0) return 0;
  return Math.min(1, Math.max(0, abono.saldo / abono.iniciales));
}

/** The QR is drawn only for an activo abono that the API sent a code for; never for any other state. */
export function showsQr(abono: AbonoPasajeroDto): boolean {
  return abono.estado === 'activo' && abono.qrOpaco !== null && abono.qrOpaco.length > 0;
}

export function cardAction(abono: AbonoPasajeroDto): string {
  return showsQr(abono) ? 'Mostrar QR de este tramo' : 'Ver detalle';
}

export function cardAccessibilityLabel(abono: AbonoPasajeroDto, total: number): string {
  return `${tramoLabel(abono, total)}, ${abono.origen.nombre} a ${abono.destino.nombre}, ${estadoBadge(abono.estado).label}, `
    + `${vigenciaLabel(abono.vigenteDesde)}, saldo ${saldoText(abono)}. ${cardAction(abono)}`;
}

export type AbonoQrMode = 'active' | 'unavailable';
export type AbonoNoticeTone = 'info' | 'warning' | 'neutral' | 'error';

function trips(count: number): string {
  return count === 1 ? '1 viaje' : `${count} viajes`;
}

/** Local reason for a hidden QR, used when the API does not send its own (motivoQrOculto). */
function fallbackReason(abono: AbonoPasajeroDto): { notice: string; tone: AbonoNoticeTone } {
  switch (abono.estado) {
    case 'agotado': return { notice: 'Este abono está sin saldo. Ya no sirve para viajar.', tone: 'neutral' };
    case 'vencido': return { notice: 'Este abono ya no está vigente: su mes terminó o se reemplazó por una renovación.', tone: 'error' };
    case 'suspendido':
      return {
        notice: `Suspendido por la administración. No sirve hasta que se reactive; tu saldo de ${trips(abono.saldo)} se conserva.`,
        tone: 'warning',
      };
    case 'activo': return { notice: 'El QR de este abono todavía no está disponible.', tone: 'info' };
  }
}

/** Only an active abono shows its QR; every other case shows the reason instead (L5: the QR is hidden, not dimmed). */
export function detailPresentation(abono: AbonoPasajeroDto): { qr: AbonoQrMode; notice: string; tone: AbonoNoticeTone } {
  if (showsQr(abono)) {
    return {
      qr: 'active', tone: 'info',
      notice: `Vale en los dos sentidos: ida y vuelta entre ${abono.origen.nombre} y ${abono.destino.nombre}.`,
    };
  }
  const reason = fallbackReason(abono);
  const motive = abono.motivoQrOculto;
  return { qr: 'unavailable', tone: reason.tone, notice: motive !== null && motive.trim().length > 0 ? motive : reason.notice };
}

export interface FoundAbono {
  conjunto: ConjuntoAbonosPasajeroDto;
  abono: AbonoPasajeroDto;
  /** Number of tramos of the set («Tramo 1 de 2»). */
  total: number;
  /** The next tramo of the same set (cyclic), for «Ver el otro tramo»; undefined when the set has one tramo. */
  other: AbonoPasajeroDto | undefined;
}

export function findAbono(state: AbonosViewState, id: string): FoundAbono | undefined {
  if (state.status !== 'ready') return undefined;
  for (const conjunto of state.data.conjuntos) {
    const ordered = sortedAbonos(conjunto);
    const index = ordered.findIndex(item => item.id === id);
    const abono = ordered[index];
    if (abono === undefined) continue;
    const other = ordered.length > 1 ? ordered[(index + 1) % ordered.length] : undefined;
    return { conjunto, abono, total: ordered.length, other };
  }
  return undefined;
}
