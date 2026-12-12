import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

const source = await readFile(new URL('../../src/Mobile/src/utils/searchDate.ts', import.meta.url), 'utf8');
const { dateToApiDate, apiDateToDate, formatDisplayDate } = await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`);

test('dateToApiDate uses local parts at 23:30 and 00:30 without time-zone shift', () => {
  assert.equal(dateToApiDate(new Date(2026, 11, 13, 23, 30)), '2026-12-13');
  assert.equal(dateToApiDate(new Date(2026, 11, 13, 0, 30)), '2026-12-13');
});

test('dateToApiDate handles month, year and leap-day boundaries and pads parts', () => {
  assert.equal(dateToApiDate(new Date(2026, 11, 31, 23, 59)), '2026-12-31');
  assert.equal(dateToApiDate(new Date(2027, 0, 1, 0, 0)), '2027-01-01');
  assert.equal(dateToApiDate(new Date(2028, 1, 29, 23, 30)), '2028-02-29');
  assert.equal(dateToApiDate(new Date(2026, 2, 5, 12, 0)), '2026-03-05');
});

test('apiDateToDate returns the local calendar day and round-trips', () => {
  const date = apiDateToDate('2026-12-13');
  assert.equal(date.getFullYear(), 2026);
  assert.equal(date.getMonth(), 11);
  assert.equal(date.getDate(), 13);
  for (const value of ['2026-01-01', '2026-12-31', '2028-02-29', '2026-03-08'])
    assert.equal(dateToApiDate(apiDateToDate(value)), value);
});

test('formatDisplayDate shows DD/MM/AAAA from yyyy-MM-dd', () => {
  assert.equal(formatDisplayDate('2026-12-13'), '13/12/2026');
  assert.equal(formatDisplayDate('2027-01-05'), '05/01/2027');
});

test('the date field is an accessible 48 dp button; only a confirmed pick changes the date and a search hides the calendar', async () => {
  const { readFile: read } = await import('node:fs/promises');
  const screen = await read(new URL('../../src/Mobile/src/components/Itinerary/ItinerarySearch.tsx', import.meta.url), 'utf8');
  const field = screen.match(/function DateField\([\s\S]*?\r?\n\}/);
  assert.ok(field, 'ItinerarySearch must keep the DateField component');
  assert.match(field[0], /if \(event\.type === 'set' && selected\) onChange\(dateToApiDate\(selected\)\)/);
  assert.match(field[0], /accessibilityRole="button"/);
  assert.match(field[0], /accessibilityLabel=\{`\$\{text\}\./);
  assert.match(field[0], /className="min-h-12 /);
  assert.match(field[0], /const visible = open && !disabled;/);
  assert.match(field[0], /onPress=\{\(\) => setOpen\(current => !current\)\}/);
  assert.match(field[0], /\{visible && Platform\.OS === 'ios' && <Button label="Listo"/);
  assert.match(screen, /fecha: date/);
});
