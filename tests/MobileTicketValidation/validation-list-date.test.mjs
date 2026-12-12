import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

async function load(relative) {
  const source = await readFile(new URL(`../../src/Mobile/src/${relative}`, import.meta.url), 'utf8');
  return { source, module: await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`) };
}
const { module: { describeServiceDay } } = await load('utils/serviceDay.ts');
// TSX cannot be stripped by node, so the screen is only checked statically.
const screenSource = await readFile(new URL('../../src/Mobile/src/components/TicketValidation/TicketValidationScreen.tsx', import.meta.url), 'utf8');

test('services departing on the device day read «de hoy» with weekday and date', () => {
  const day = describeServiceDay('2026-12-12T07:00:00', new Date(2026, 11, 12, 23, 59));
  assert.equal(day.text, 'Servicios de hoy, sáb 12/12');
  assert.equal(day.accessibilityLabel, 'Servicios de hoy, sábado 12 de diciembre');
});

test('services of another day name that day instead of «hoy»', () => {
  const day = describeServiceDay('2026-12-14T07:00:00', new Date(2026, 11, 12, 10, 0));
  assert.equal(day.text, 'Servicios del lun 14/12');
  assert.equal(day.accessibilityLabel, 'Servicios del lunes 14 de diciembre');
});

test('the day comes from the local departure text, with no time-zone shift', () => {
  assert.equal(describeServiceDay('2026-01-01T00:30:00', new Date(2026, 0, 1, 12)).text, 'Servicios de hoy, jue 01/01');
  assert.equal(describeServiceDay('2026-12-31T23:30:00', new Date(2026, 0, 1)).text, 'Servicios del jue 31/12');
});

test('an unreadable departure yields no heading', () => {
  assert.equal(describeServiceDay('mañana', new Date(2026, 11, 12)), undefined);
  assert.equal(describeServiceDay('2026-13-40T07:00:00', new Date(2026, 11, 12)), undefined);
});

test('the list header shows the day for the first service and keeps the hint', () => {
  assert.match(screenSource, /describeServiceDay\(/);
  assert.match(screenSource, /Tocá un servicio para escanear y validar\./);
  assert.doesNotMatch(screenSource, /toISOString/);
});
