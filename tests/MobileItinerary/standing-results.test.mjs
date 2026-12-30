import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

// FIN-048: the search results say «Completo» or that the passenger would travel standing.
const read = path => readFile(new URL(`../../src/Mobile/src/${path}`, import.meta.url), 'utf8');
const load = async path => import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(await read(path))).toString('base64')}`);
const { isSoldOut, searchSeatText } = await load('services/Purchase/PurchaseService.ts');
const screen = await read('components/Itinerary/ItinerarySearch.tsx');
const leg = (disponibilidad, politicaAsiento = 'asignacionAutomatica') => ({ politicaAsiento, ...(disponibilidad ? { disponibilidad } : {}) });

test('one full leg makes the whole itinerary sold out; standing only does not', () => {
  assert.equal(isSoldOut({ tramos: [leg(), leg('completo')] }), true);
  assert.equal(isSoldOut({ tramos: [leg(), leg('soloParados')] }), false);
  assert.equal(isSoldOut({ tramos: [leg()] }), false);
});

test('each leg line states availability and keeps the previous text when seats remain', () => {
  assert.equal(searchSeatText(leg('completo')), 'Completo: no quedan lugares');
  assert.equal(searchSeatText(leg('soloParados')), 'No quedan asientos: se viaja parado');
  assert.equal(searchSeatText(leg()), 'Asiento: asignación automática');
  assert.equal(searchSeatText(leg(undefined, 'sinAsiento')), 'Asiento: sin asiento asignado');
  assert.equal(searchSeatText(leg('completo', 'sinAsiento')), 'Completo: no quedan lugares');
});

test('a sold out card shows «Completo» instead of the buy button', () => {
  assert.match(screen, /isSoldOut\(itinerary\)\s*\?\s*<StatusBadge kind="error" label="Completo" \/>\s*:\s*<Button label="Comprar este viaje"/);
  assert.match(screen, /\{searchSeatText\(leg\)\}/);
});
