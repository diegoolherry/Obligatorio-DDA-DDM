// Pure helper: which day a list of services belongs to. No React Native imports.

const shortWeekdays = ['dom', 'lun', 'mar', 'mié', 'jue', 'vie', 'sáb'];
const longWeekdays = ['domingo', 'lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado'];
const months = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];

export interface ServiceDayHeading {
  /** Visible text, e.g. «Servicios de hoy, sáb 12/12». */
  text: string;
  /** Same heading with the words written out, for screen readers. */
  accessibilityLabel: string;
}

function pad(value: number): string {
  return String(value).padStart(2, '0');
}

/**
 * Heading for the day of a list of services. The page DTO carries no date, so it is read from the Uruguay
 * local departure («2026-12-12T07:00:00», no zone) of a service. «Hoy» compares with today's date in Uruguay.
 * The text is parsed, never converted through UTC, so no time zone can move the day. Undefined if unreadable.
 */
export function describeServiceDay(localDeparture: string, today: Date): ServiceDayHeading | undefined {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(localDeparture);
  if (!match) return undefined;
  const year = Number(match[1]);
  const month = Number(match[2]);
  const day = Number(match[3]);
  const calendar = new Date(Date.UTC(year, month - 1, day));
  if (calendar.getUTCFullYear() !== year || calendar.getUTCMonth() !== month - 1 || calendar.getUTCDate() !== day) return undefined;
  const weekday = calendar.getUTCDay();
  // «Hoy» is Uruguay's date, like the server's (UTC-3, no daylight saving), not the phone's time zone.
  const uruguay = new Date(today.getTime() - 3 * 60 * 60 * 1000);
  const isToday = uruguay.getUTCFullYear() === year && uruguay.getUTCMonth() === month - 1 && uruguay.getUTCDate() === day;
  const lead = isToday ? 'Servicios de hoy,' : 'Servicios del';
  return {
    text: `${lead} ${shortWeekdays[weekday]} ${pad(day)}/${pad(month)}`,
    accessibilityLabel: `${lead} ${longWeekdays[weekday]} ${day} de ${months[month - 1]}`,
  };
}
