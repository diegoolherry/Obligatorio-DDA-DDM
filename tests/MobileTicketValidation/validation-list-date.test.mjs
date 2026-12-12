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

test('services departing on Uruguay\'s current day read «de hoy» with weekday and date', () => {
  const day = describeServiceDay('2026-12-12T07:00:00', new Date('2026-12-12T23:59:00-03:00'));
  assert.equal(day.text, 'Servicios de hoy, sáb 12/12');
  assert.equal(day.accessibilityLabel, 'Servicios de hoy, sábado 12 de diciembre');
});

test('services of another day name that day instead of «hoy»', () => {
  const day = describeServiceDay('2026-12-14T07:00:00', new Date('2026-12-12T10:00:00-03:00'));
  assert.equal(day.text, 'Servicios del lun 14/12');
  assert.equal(day.accessibilityLabel, 'Servicios del lunes 14 de diciembre');
});

test('the day comes from the local departure text, with no time-zone shift', () => {
  assert.equal(describeServiceDay('2026-01-01T00:30:00', new Date('2026-01-01T12:00:00-03:00')).text, 'Servicios de hoy, jue 01/01');
  assert.equal(describeServiceDay('2026-12-31T23:30:00', new Date('2026-01-01T00:00:00-03:00')).text, 'Servicios del jue 31/12');
});

test('an unreadable departure yields no heading', () => {
  assert.equal(describeServiceDay('mañana', new Date('2026-12-12T12:00:00-03:00')), undefined);
  assert.equal(describeServiceDay('2026-13-40T07:00:00', new Date('2026-12-12T12:00:00-03:00')), undefined);
});

test('the list header shows the day for the first service and keeps the hint', () => {
  assert.match(screenSource, /describeServiceDay\(/);
  assert.match(screenSource, /Tocá un servicio para escanear y validar\./);
  assert.doesNotMatch(screenSource, /toISOString/);
});

test('«hoy» follows Uruguay\'s date, not the phone\'s time zone', async () => {
  // 01:00 UTC on 13/12 is still 22:00 on 12/12 in Uruguay; 03:30 UTC is already 00:30 on 13/12.
  assert.equal(describeServiceDay('2026-12-12T07:00:00', new Date('2026-12-13T01:00:00Z')).text, 'Servicios de hoy, sáb 12/12');
  assert.equal(describeServiceDay('2026-12-12T07:00:00', new Date('2026-12-13T03:30:00Z')).text, 'Servicios del sáb 12/12');
});
