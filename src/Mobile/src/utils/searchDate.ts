// Pure date helpers for the search form. They use local calendar parts, never toISOString,
// so a late-night or early-morning time cannot shift the day.

export function dateToApiDate(date: Date): string {
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${date.getFullYear()}-${month}-${day}`;
}

// Parses yyyy-MM-dd into a local date at noon, which is safe against DST edges.
export function apiDateToDate(value: string): Date {
  const [year, month, day] = value.split('-').map(Number);
  return new Date(year, month - 1, day, 12, 0, 0);
}

export function formatDisplayDate(value: string): string {
  const [year, month, day] = value.split('-');
  return `${day}/${month}/${year}`;
}
