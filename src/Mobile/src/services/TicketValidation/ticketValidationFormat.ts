// Pure display helpers for the validation results. No React Native imports.

const weekdays = ['Dom', 'Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb'] as const;

/** «07:00 · Vie 13/11/2026» from a local time without zone (the API already sends Uruguay time). */
export function formatServiceDay(local: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(local);
  if (!match) return 'Fecha no disponible';
  const [, year, month, day, hour, minute] = match;
  // Weekday of the calendar date only: UTC arithmetic avoids any device time-zone shift.
  const weekday = weekdays[new Date(Date.UTC(Number(year), Number(month) - 1, Number(day))).getUTCDay()];
  return `${hour}:${minute} · ${weekday} ${day}/${month}/${year}`;
}

/** «13/11 07:02» from «dd/MM/yyyy HH:mm:ss» (see formatUruguayDateTime). */
export function shortDateTime(formatted: string | undefined): string {
  const match = formatted === undefined ? null : /^(\d{2}\/\d{2})\/\d{4} (\d{2}:\d{2})/.exec(formatted);
  return match ? `${match[1]} ${match[2]}` : 'no disponible';
}

// ---- Result presentation (pure; the components only render this) ---------------------------

export type ResultTone = 'success' | 'error' | 'warning';

export interface ResultRow { label: string; value: string }

export interface ResultView {
  tone: ResultTone;
  /** Text glyph that repeats the meaning of the title (color is never the only signal). */
  glyph: string;
  title: string;
  message: string;
  /** Big figure under the message, e.g. «17 de 20» viajes restantes of an abono. */
  highlight?: { value: string; caption: string };
  /** «Ticket del 13/12 07:45 · Origen → Destino»: the ticket's own departure, on rejections that describe the ticket. */
  ticketLine?: string;
  rows: ResultRow[];
}

/** The tramo (service) the collector chose; shown as context in every result. */
export interface ChosenService { origen: string; destino: string; salida: string }

/** Minimal shape of a validation answer (structurally the contract DTO; kept local so this file has no imports). */
export interface ResultInput {
  resultado: 'valido' | 'yaUtilizado' | 'vencido' | 'tramoIncorrecto' | 'codigoInexistente' | 'anuladoPorDevolucion';
  ticket: { origenNombre: string; destinoNombre: string; salida: string; parado?: boolean } | null;
  usadoUtc: string | null;
}

/** Formats a UTC instant as «dd/MM/yyyy HH:mm:ss» in Uruguay time (formatUruguayDateTime). */
export type InstantFormatter = (utc: string) => string | undefined;

function chosenRows(chosen: ChosenService): ResultRow[] {
  return [
    { label: 'Tramo', value: `${chosen.origen} a ${chosen.destino}` },
    { label: 'Servicio', value: formatServiceDay(chosen.salida) },
  ];
}

/** «Ticket del 13/12 07:45 · Nueva Palmira → Carmelo»; DD/MM and HH:mm are read from the local text (no Date, no UTC). */
export function ticketDepartureLine(ticket: { origenNombre: string; destinoNombre: string; salida: string } | null): string | undefined {
  const match = ticket === null ? null : /^\d{4}-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(ticket.salida);
  if (ticket === null || !match) return undefined;
  return `Ticket del ${match[2]}/${match[1]} ${match[3]}:${match[4]} · ${ticket.origenNombre} → ${ticket.destinoNombre}`;
}

export function describeResult(result: ResultInput, chosen: ChosenService, formatInstant: InstantFormatter): ResultView {
  const view = describeTicketResult(result, chosen, formatInstant);
  const line = result.resultado === 'valido' ? undefined : ticketDepartureLine(result.ticket);
  return line === undefined ? view : { ...view, ticketLine: line };
}

function describeTicketResult(result: ResultInput, chosen: ChosenService, formatInstant: InstantFormatter): ResultView {
  const { ticket, usadoUtc } = result;
  const ticketRoute = ticket ? `${ticket.origenNombre} a ${ticket.destinoNombre}` : 'no disponible';
  const ticketDay = ticket ? formatServiceDay(ticket.salida) : 'no disponible';
  const when = shortDateTime(usadoUtc === null ? undefined : formatInstant(usadoUtc));
  switch (result.resultado) {
    case 'valido':
      return {
        tone: 'success', glyph: '✓', title: 'Ticket válido',
        // FIN-048: in the message so it is shown large and read by the live region.
        message: `Confirmado por el servidor. Puede viajar.${ticket?.parado ? ' Va parado.' : ''}`,
        rows: [{ label: 'Tramo', value: ticketRoute }, { label: 'Servicio', value: ticketDay }, { label: 'Validado', value: when }],
      };
    case 'yaUtilizado':
      return {
        tone: 'error', glyph: '✕', title: 'Ya utilizado', message: 'Este ticket ya se validó. No es válido para viajar.',
        rows: [{ label: 'Tramo', value: ticketRoute }, { label: 'Servicio', value: ticketDay }, { label: 'Primer uso', value: when }],
      };
    case 'vencido':
      return {
        tone: 'error', glyph: '▦', title: 'Vencido', message: 'El ticket es de un servicio que ya pasó. No es válido para viajar.',
        rows: [...chosenRows(chosen), { label: 'Servicio del ticket', value: ticketDay }],
      };
    case 'tramoIncorrecto':
      return {
        tone: 'error', glyph: '⇄', title: 'Tramo incorrecto', message: 'Este ticket es de otro tramo. No es válido en este tramo.',
        rows: [...chosenRows(chosen), { label: 'Tramo del ticket', value: ticketRoute }, { label: 'Ticket', value: 'No se consumió · sigue vigente' }],
      };
    case 'anuladoPorDevolucion':
      return {
        tone: 'error', glyph: '⊘', title: 'Ticket anulado', message: 'El pago de esta compra fue devuelto. No permitir el viaje.',
        rows: [{ label: 'Tramo', value: ticketRoute }, { label: 'Servicio', value: ticketDay }],
      };
    case 'codigoInexistente':
      return {
        tone: 'error', glyph: '?', title: 'Código inexistente', message: 'El código no corresponde a ningún ticket. No es válido para viajar.',
        rows: [...chosenRows(chosen), { label: 'Qué hacer', value: 'Pedí al pasajero que abra el ticket en su app' }],
      };
  }
}

/** «No se pudo confirmar»: nothing was confirmed, so this is never presented as a result. */
export function describeUnconfirmed(message: string, chosen: ChosenService): ResultView {
  return {
    tone: 'warning', glyph: '!', title: 'No se pudo confirmar', message,
    rows: [...chosenRows(chosen), { label: 'Estado', value: 'Sin confirmar' }],
  };
}

/** Failures where sending the same code again can help; otherwise the collector has to act first. */
export function canRetryFailure(failure: string): boolean {
  return failure === 'network' || failure === 'server' || failure === 'invalidResponse' || failure === 'cancelled';
}

// ---- Abonos (MVP-006) -------------------------------------------------------------------------

/** Minimal shape of an abono answer (structurally AbonoValidadoDto; local so this file has no imports). */
export interface AbonoInput {
  resultado: 'valido' | 'sinSaldo' | 'vencido' | 'noVigente' | 'suspendido' | 'tramoIncorrecto';
  origenNombre: string;
  destinoNombre: string;
  iniciales: number;
  saldo: number;
  vigenteDesde: string;
  vigenteHasta: string;
}

/** What the screen can receive: a ticket answer, an abono answer or one this app does not understand. */
export type ValidationInput =
  | (ResultInput & { tipo: 'ticket' })
  | { tipo: 'abono'; abono: AbonoInput }
  | { tipo: 'desconocido' };

const months = ['Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'] as const;

/** «Noviembre 2026» from «yyyy-MM-dd». */
function monthLabel(date: string): string {
  const match = /^(\d{4})-(\d{2})-\d{2}$/.exec(date);
  const month = match ? months[Number(match[2]) - 1] : undefined;
  return match && month ? `${month} ${match[1]}` : 'no disponible';
}

/** «31/10/2026» from «yyyy-MM-dd». */
function dayLabel(date: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(date);
  return match ? `${match[3]}/${match[2]}/${match[1]}` : 'no disponible';
}

function currentTramoRow(chosen: ChosenService): ResultRow {
  return { label: 'Tramo actual', value: `${chosen.origen} a ${chosen.destino}` };
}

export function describeAbonoResult(abono: AbonoInput, chosen: ChosenService): ResultView {
  const pair = `${abono.origenNombre} – ${abono.destinoNombre}`;
  const current = currentTramoRow(chosen);
  const vigencia: ResultRow = { label: 'Vigencia', value: monthLabel(abono.vigenteDesde) };
  const untouched: ResultRow = { label: 'Saldo', value: 'No se modificó' };
  const balance = { value: `${abono.saldo} de ${abono.iniciales}`, caption: 'viajes restantes' };
  switch (abono.resultado) {
    case 'valido':
      return {
        tone: 'success', glyph: '✓', title: 'Abono válido', message: 'Confirmado por el servidor. Se descontó 1 viaje. Puede viajar.',
        highlight: balance,
        rows: [current, { label: 'Abono', value: `${pair} (ida y vuelta)` }, vigencia],
      };
    case 'sinSaldo':
      return {
        tone: 'error', glyph: '⊘', title: 'Sin saldo', message: 'Este abono está agotado. No es válido para viajar.',
        highlight: balance,
        rows: [current, { label: 'Abono', value: pair }, vigencia],
      };
    case 'vencido':
      return {
        tone: 'error', glyph: '▦', title: 'Abono vencido', message: 'La vigencia del abono terminó. No es válido para viajar.',
        rows: [current, { label: 'Abono', value: pair },
          { label: 'Vigencia', value: `${monthLabel(abono.vigenteDesde)} (terminó el ${dayLabel(abono.vigenteHasta).slice(0, 5)})` }, untouched],
      };
    case 'noVigente':
      return {
        tone: 'error', glyph: '◷', title: 'Todavía no vigente', message: 'La vigencia de este abono todavía no comenzó. No es válido para viajar.',
        rows: [current, { label: 'Abono', value: pair }, { label: 'Vigente desde', value: dayLabel(abono.vigenteDesde) }, vigencia, untouched],
      };
    case 'suspendido':
      return {
        tone: 'error', glyph: 'Ⅱ', title: 'Abono suspendido', message: 'La administración suspendió este abono. No es válido para viajar.',
        rows: [current, { label: 'Abono', value: pair }, vigencia, untouched],
      };
    case 'tramoIncorrecto':
      return {
        tone: 'error', glyph: '⇄', title: 'Tramo incorrecto', message: 'Este abono es de otro tramo. No es válido en este tramo.',
        rows: [current, { label: 'Tramo del abono', value: `${abono.origenNombre} a ${abono.destinoNombre}` },
          { label: 'Abono', value: 'No se descontó ningún viaje' },
          { label: 'Qué hacer', value: 'Pedí al pasajero que muestre el abono de este tramo' }],
      };
  }
}

/** A tipo or abono result this app does not know: the server may have answered, but nothing can be confirmed. */
export function describeUnknownResult(chosen: ChosenService): ResultView {
  return {
    tone: 'warning', glyph: '?', title: 'Resultado desconocido',
    message: 'El servidor respondió algo que esta versión de la app no entiende, así que no se confirmó. Actualizá la app o consultá al administrador.',
    rows: [...chosenRows(chosen), { label: 'Estado', value: 'Sin confirmar' }],
  };
}

/** Single entry for any answer of the API: ticket (unchanged), abono or unknown. */
export function describeValidation(result: ValidationInput, chosen: ChosenService, formatInstant: InstantFormatter): ResultView {
  switch (result.tipo) {
    case 'ticket': return describeResult(result, chosen, formatInstant);
    case 'abono': return describeAbonoResult(result.abono, chosen);
    case 'desconocido': return describeUnknownResult(chosen);
  }
}
