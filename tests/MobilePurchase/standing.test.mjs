import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

// FIN-048: standing places are announced and accepted before anything is reserved.
const read = path => readFile(new URL(`../../src/Mobile/src/${path}`, import.meta.url), 'utf8');
const load = async path => import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(await read(path))).toString('base64')}`);
const { PurchaseService, standingLegs, standingKey, legSeatText, buildSeatSelection, isFullPlan, noRoomOnConflict } = await load('services/Purchase/PurchaseService.ts');
const flow = await read('components/Purchase/PurchaseFlow.tsx');
const picker = await read('components/Purchase/SeatPicker.tsx');

const leg = (orden, extra = {}) => ({ orden, servicioId: `SV-0${orden}`, tramoId: `TR-0${orden}`,
  origen: { id: orden, nombre: `P${orden}` }, destino: { id: orden + 1, nombre: `P${orden + 1}` },
  salida: '2026-11-18T09:00:00', llegada: '2026-11-18T09:30:00', importe: 50, politicaAsiento: 'asignacionAutomatica', ...extra });
const itinerary = tramos => ({ salida: tramos[0].salida, llegada: tramos.at(-1).llegada, precioTotal: 100, transbordo: null, tramos });
const named = orden => ({ orden, servicioId: `SV-0${orden}`, origenNombre: `P${orden}`, destinoNombre: `P${orden + 1}` });
const plan = (...free) => ({ state: 'ready', plan: { servicioId: 'SV-01', salidaId: 'SA-1', asientos: free.map((disponible, i) => ({ numero: i + 1, disponible })) } });
const fixture = responses => {
  const calls = [];
  const auth = { authorizedRequest: async request => { calls.push(request); return responses.shift(); } };
  return { client: new PurchaseService(auth), calls };
};
const selection = [{ orden: 1, servicioId: 'SV-01' }, { orden: 2, servicioId: 'SV-02' }];
const key = '3f2b8c1e-7a4d-4e0b-9c55-0d1f6a2b7e91';
const rejected409 = { outcome: 'response', status: 409, tramosParados: [named(2)] };

test('without acceptance the request is the one seated purchases always sent; accepting adds only aceptaParados', async () => {
  const { client, calls } = fixture([{ outcome: 'network' }, { outcome: 'network' }, { outcome: 'network' }]);
  await client.createAttempt(selection, key);
  await client.createAttempt(selection, key, false);
  await client.createAttempt(selection, key, true);
  assert.equal(JSON.stringify(calls[0].body), JSON.stringify({ claveCreacion: key, tramos: selection }));
  assert.equal(JSON.stringify(calls[1].body), JSON.stringify(calls[0].body));
  assert.deepEqual(calls[2].body, { claveCreacion: key, tramos: selection, aceptaParados: true });
});

test('409 requiereViajarParado is reported as standing with the named legs and an app text', async () => {
  const { client, calls } = fixture([rejected409]);
  const result = await client.createAttempt(selection, key);
  assert.deepEqual(result, { ok: false, kind: 'standing', tramos: [named(2)], status: 409,
    message: 'No quedan asientos: se viaja parado. Para continuar hay que aceptarlo.' });
  assert.equal(calls.length, 1);
});

test('a 409 naming a leg that was not requested, or a leg with a chosen seat, stays a seat conflict', async () => {
  for (const tramos of [[{ orden: 1, servicioId: 'SV-01', numeroAsiento: 3 }, { orden: 2, servicioId: 'SV-02', numeroAsiento: 4 }], [{ orden: 1, servicioId: 'SV-01' }]]) {
    const result = await fixture([rejected409]).client.createAttempt(tramos, key);
    assert.equal(result.kind, 'conflict');
  }
});

test('attempt and purchase accept parado true or absent and reject other values', async () => {
  const attempt = parado => ({ intentoId: 'IC-01', holdVenceEn: '2026-11-18T09:15:00Z', itinerario: itinerary([leg(1, { parado })]) });
  const ok = await fixture([{ outcome: 'response', status: 201, body: attempt(true) }]).client.createAttempt(selection);
  assert.equal(ok.data.itinerario.tramos[0].parado, true);
  const bad = await fixture([{ outcome: 'response', status: 201, body: attempt('si') }]).client.createAttempt(selection);
  assert.equal(bad.kind, 'ambiguous');
  const ticket = parado => ({ ticketId: 'TI-1', orden: 1, servicioId: 'SV-01', tramoId: 'TR-01', origenNombre: 'A', destinoNombre: 'B',
    importe: 50, politicaAsiento: 'asignacionAutomatica', numeroAsiento: null, qrOpaco: 'q', parado });
  const sync = parado => ({ outcome: 'response', status: 200, body: { pago: { pagoId: 'PG-1', intentoId: 'IC-01', estado: 'aprobado',
    importe: 50, moneda: 'UYU', checkoutUrl: null, holdVenceEn: '2026-11-18T09:15:00Z' },
    compra: { compraId: 'CO-1', intentoId: 'IC-01', pagoId: 'PG-1', importeTotal: 50, tickets: [ticket(parado)] } } });
  assert.equal((await fixture([sync(true)]).client.syncPayment('IC-01')).data.compra.tickets[0].parado, true);
  assert.equal((await fixture([sync(1)]).client.syncPayment('IC-01')).ok, false);
});

test('standing is announced only when the search or the API said so; a free or chosen seat wins', () => {
  const only = leg(1, { disponibilidad: 'soloParados' });
  assert.deepEqual(standingLegs([only], {}, {}, []), [named(1)]);
  assert.deepEqual(standingLegs([only], { 1: plan(false, false) }, {}, []), [named(1)]);
  assert.deepEqual(standingLegs([only], { 1: plan(false, true) }, {}, []), [], 'a seat was freed');
  assert.deepEqual(standingLegs([leg(1)], { 1: plan(false, false) }, {}, []), [], 'a full map does not prove there is standing room');
  assert.deepEqual(standingLegs([leg(1)], { 1: plan(false) }, {}, [named(1)]), [named(1)]);
  assert.deepEqual(standingLegs([leg(1)], { 1: plan(true) }, {}, [named(1)]), [named(1)], 'the reservation is authoritative');
  assert.deepEqual(standingLegs([leg(1)], { 1: plan(true) }, { 1: 1 }, [named(1)]), []);
  assert.deepEqual(standingLegs([leg(2, { disponibilidad: 'soloParados' }), leg(1, { disponibilidad: 'soloParados' })], {}, {}, []), [named(1), named(2)]);
  assert.deepEqual(standingLegs([leg(1)], {}, {}, []), []);
});

test('an acceptance identifies the exact legs, so another set has to be accepted again', () => {
  assert.equal(standingKey([]), '');
  assert.notEqual(standingKey([named(1)]), standingKey([named(1), named(2)]));
  assert.notEqual(standingKey([named(1)]), standingKey([named(2)]));
});

test('the purchase line says «Va parado», the assigned seat or the previous text', () => {
  assert.equal(legSeatText(leg(1, { parado: true }), undefined, true, false), 'Va parado');
  assert.equal(legSeatText(leg(1), undefined, false, true), 'con asiento');
  assert.equal(legSeatText(leg(1), undefined, true, false), 'con asiento');
  assert.equal(legSeatText(leg(1), 7, false, false), 'asiento 7 elegido');
  assert.equal(legSeatText(leg(1), undefined, false, false), 'asiento automático');
  assert.equal(legSeatText(leg(1, { politicaAsiento: 'sinAsiento' }), undefined, false, false), 'sin asiento');
  assert.deepEqual(buildSeatSelection([leg(1, { disponibilidad: 'soloParados' })], {}), [{ orden: 1, servicioId: 'SV-01' }]);
});

test('purchase flow: explicit, accessible acceptance gates the reservation and is bound to the shown legs', () => {
  assert.match(flow, /accessibilityRole="checkbox"/);
  assert.match(flow, /accessibilityState=\{\{ checked, disabled \}\}/);
  assert.match(flow, /Acepto viajar parado en los tramos indicados/);
  assert.match(flow, /No quedan asientos de \{leg\.origenNombre\} a \{leg\.destinoNombre\}: se viaja parado\./);
  assert.match(flow, /const acceptanceMissing = standingKey\(standing\) !== '' && acceptedKey !== standingKey\(standing\)/);
  assert.match(flow, /acceptanceMissing\) return;/, 'createAttempt must not send anything without acceptance');
  assert.match(flow, /disabled=\{busy \|\| acceptanceMissing \|\| \(seatLegs\.length > 0 && seatsBlocked\)\}/);
  assert.match(flow, /request\.accepted === '' \? await service\.createAttempt\(request\.tramos, request\.key\)\s*: await service\.createAttempt\(request\.tramos, request\.key, true\)/);
  assert.match(flow, /result\.kind === 'standing'/);
  assert.match(flow, /setRejected\(result\.tramos\); setAcceptedKey\(''\)/);
  assert.match(flow, /useState\(''\)/);
  assert.match(flow, /disabled=\{state !== 'consent' \|\| lateMissing\}/);
  assert.match(flow, /ticket\.parado \? 'Va parado' : `asiento \$\{ticket\.numeroAsiento \?\? 'sin asiento'\}`/);
});

test('seat picker: a full leg says there are no seats and offers no automatic assignment', () => {
  assert.match(picker, /No quedan asientos en este tramo\./);
  assert.match(picker, /!full &&/);
});

test('a full seat map is only «no seats»: the start stays open without aceptaParados and the API decides', () => {
  assert.equal(isFullPlan(plan(false, false)), true);
  assert.equal(isFullPlan(plan(false, true)), false);
  assert.equal(isFullPlan(plan()), false, 'an empty plan is not a full one');
  assert.equal(isFullPlan({ state: 'loading' }), false);
  assert.equal(isFullPlan(undefined), false);
  assert.match(flow, /standing\.some\(item => item\.orden === leg\.orden\) \|\| isFullPlan\(load\)/, 'a full leg has no seat to confirm');
});

test('the ordinary 409 means no places left when a full or accepted leg was sent without a chosen seat', () => {
  const chosen = [{ orden: 1, servicioId: 'SV-01' }, { orden: 2, servicioId: 'SV-02', numeroAsiento: 4 }];
  assert.equal(noRoomOnConflict(selection, [1], ''), true);
  assert.equal(noRoomOnConflict(selection, [], '1:SV-01'), true);
  assert.equal(noRoomOnConflict(selection, [], ''), false, 'seats were free at submit: reload and choose again');
  assert.equal(noRoomOnConflict(chosen, [1], ''), false, 'the chosen seat may be the reason');
  assert.match(flow, /if \(result\.kind === 'conflict' && request\.noRoom\) \{\s*setNoPlaces\(true\)/);
  assert.match(flow, /No quedan lugares en este viaje\. Volvé a los resultados y elegí otro\./);
  assert.match(flow, /!noPlaces && [^\n]*standing\.length > 0/, 'no acceptance is offered');
  assert.match(flow, /!departed && !noPlaces && [^\n]*\(\r?\n\s*<Button label=\{state === 'seatConflict'/, 'nor another start');
});

test('a rejection only covers the same leg of the same service', async () => {
  const other = { outcome: 'response', status: 409, tramosParados: [{ ...named(2), servicioId: 'SV-99' }] };
  assert.equal((await fixture([other]).client.createAttempt(selection, key)).kind, 'conflict');
  assert.deepEqual(standingLegs([leg(1)], {}, {}, [{ ...named(1), servicioId: 'SV-99' }]), []);
});
