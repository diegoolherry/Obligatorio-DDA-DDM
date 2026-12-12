import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

// FIN-030: seat selection in Mobile uses the FIN-003 contract (same as Web FIN-004).
const source = await readFile(new URL('../../src/Mobile/src/services/Purchase/PurchaseService.ts', import.meta.url), 'utf8');
const { PurchaseService } = await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`);

const response = (status, body) => ({ outcome: 'response', status, ...(body === undefined ? {} : { body }) });
const fixture = responses => {
  const calls = [];
  const auth = { authorizedRequest: async request => { calls.push(request); return responses.shift(); } };
  return { client: new PurchaseService(auth), calls };
};
const seats = { servicioId: 'SV-02', salidaId: 'SA-02', asientos: [{ numero: 1, disponible: true }, { numero: 2, disponible: false }, { numero: 3, disponible: true }] };
const key = '3f2504e0-4f89-41d3-9a0c-0305e82c3301';
const leg = (orden, servicioId) => ({ servicioId, tramoId: `TR-0${orden}`, origen: { id: orden, nombre: 'A' }, destino: { id: orden + 1, nombre: 'B' },
  salida: '2026-11-18T09:00:00', llegada: '2026-11-18T09:30:00', importe: 50, politicaAsiento: 'asignacionAutomatica', orden });
const attempt = { intentoId: 'IC-01', holdVenceEn: '2026-11-18T09:15:00Z',
  itinerario: { salida: '2026-11-18T09:00:00', llegada: '2026-11-18T10:00:00', precioTotal: 100, transbordo: null, tramos: [leg(1, 'SV-01'), leg(2, 'SV-02')] } };

test('seat availability is a GET per service and returns the validated plan in seat order', async () => {
  const { client, calls } = fixture([response(200, seats)]);
  const result = await client.getSeatAvailability('SV-02');
  assert.equal(result.ok, true);
  assert.deepEqual(result.data, seats);
  assert.deepEqual(calls, [{ method: 'GET', path: '/api/servicios/SV-02/asientos' }]);
});

test('malformed seat plans are rejected instead of reaching the picker', async () => {
  const bad = [
    { ...seats, servicioId: 'SV-99' },
    { ...seats, asientos: null },
    { ...seats, asientos: [{ numero: 1, disponible: true }, { numero: 1, disponible: false }] },
    { ...seats, asientos: [{ numero: 0, disponible: true }] },
    { ...seats, asientos: [{ numero: 1.5, disponible: true }] },
    { ...seats, asientos: [{ numero: 1, disponible: 'si' }] },
  ];
  for (const body of bad) {
    const result = await fixture([response(200, body)]).client.getSeatAvailability('SV-02');
    assert.equal(result.ok, false, JSON.stringify(body));
    assert.equal(result.kind, 'error');
  }
});

test('an empty plan is valid: the UI offers automatic assignment', async () => {
  const result = await fixture([response(200, { ...seats, asientos: [] })]).client.getSeatAvailability('SV-02');
  assert.equal(result.ok, true);
  assert.equal(result.data.asientos.length, 0);
});

test('seat availability errors are typed: no plan, missing service, offline, server', async () => {
  const { client } = fixture([response(409), response(404), { outcome: 'network' }, response(500, { detail: 'secret stack' })]);
  const noPlan = await client.getSeatAvailability('SV-02');
  assert.deepEqual([noPlan.ok, noPlan.kind, noPlan.status], [false, 'error', 409]);
  assert.match(noPlan.message, /no tiene un plano de asientos/);
  const missing = await client.getSeatAvailability('SV-02');
  assert.deepEqual([missing.ok, missing.kind, missing.status], [false, 'error', 404]);
  const offline = await client.getSeatAvailability('SV-02');
  assert.deepEqual([offline.ok, offline.kind], [false, 'unknown']);
  assert.match(offline.message, /conexión/);
  const server = await client.getSeatAvailability('SV-02');
  assert.equal(server.ok, false);
  assert.equal(JSON.stringify(server).includes('secret'), false);
});

test('an unsafe service id never reaches the API', async () => {
  const { client, calls } = fixture([]);
  const result = await client.getSeatAvailability('../admin');
  assert.equal(result.ok, false);
  assert.equal(calls.length, 0);
});

test('create sends the chosen seat per leg independently, the creation key, and omits seats left to the server', async () => {
  const { client, calls } = fixture([response(201, attempt)]);
  const result = await client.createAttempt([{ orden: 1, servicioId: 'SV-01' }, { orden: 2, servicioId: 'SV-02', numeroAsiento: 3 }], key);
  assert.equal(result.ok, true);
  assert.deepEqual(calls, [{ method: 'POST', path: '/api/intentos-compra', body: {
    claveCreacion: key, tramos: [{ orden: 1, servicioId: 'SV-01' }, { orden: 2, servicioId: 'SV-02', numeroAsiento: 3 }],
  } }]);
});

test('a transfer may choose a different seat on each leg', async () => {
  const { client, calls } = fixture([response(201, attempt)]);
  await client.createAttempt([{ orden: 1, servicioId: 'SV-01', numeroAsiento: 4 }, { orden: 2, servicioId: 'SV-02', numeroAsiento: 9 }], key);
  assert.deepEqual(calls[0].body.tramos.map(tramo => tramo.numeroAsiento), [4, 9]);
});

test('retrying an ambiguous create with the same key sends the identical request and accepts the stored attempt (200)', async () => {
  const selection = [{ orden: 1, servicioId: 'SV-01', numeroAsiento: 4 }, { orden: 2, servicioId: 'SV-02' }];
  const { client, calls } = fixture([{ outcome: 'network' }, response(200, attempt)]);
  const first = await client.createAttempt(selection, key);
  assert.equal(first.ok, false);
  assert.equal(first.kind, 'ambiguous');
  const retried = await client.createAttempt(selection, key);
  assert.equal(retried.ok, true);
  assert.equal(retried.status, 200);
  assert.deepEqual(calls[1], calls[0]);
});

test('a 409 on create is a seat conflict the UI can recover from, without retrying by itself', async () => {
  const { client, calls } = fixture([response(409)]);
  const result = await client.createAttempt([{ orden: 2, servicioId: 'SV-02', numeroAsiento: 3 }], key);
  assert.equal(result.ok, false);
  assert.equal(result.kind, 'conflict');
  assert.equal(result.status, 409);
  assert.match(result.message, /ya no está disponible/);
  assert.match(result.message, /configuración/);
  assert.equal(calls.length, 1);
});

test('a 400 on create explains the service does not allow choosing a seat', async () => {
  const result = await fixture([response(400)]).client.createAttempt([{ orden: 1, servicioId: 'SV-01', numeroAsiento: 3 }], key);
  assert.deepEqual([result.ok, result.kind, result.status], [false, 'error', 400]);
  assert.match(result.message, /no admite elegir asiento/);
});

test('invalid seat numbers or creation keys are rejected before any request', async () => {
  for (const [tramos, clave] of [
    [[{ orden: 1, servicioId: 'SV-01', numeroAsiento: 0 }], key],
    [[{ orden: 1, servicioId: 'SV-01', numeroAsiento: 2.5 }], key],
    [[{ orden: 1, servicioId: 'SV-01' }], 'not-a-guid'],
    [[{ orden: 1, servicioId: 'SV-01' }], '00000000-0000-0000-0000-000000000000'],
  ]) {
    const { client, calls } = fixture([]);
    const result = await client.createAttempt(tramos, clave);
    assert.equal(result.ok, false, JSON.stringify([tramos, clave]));
    assert.equal(calls.length, 0);
  }
});

const { buildSeatSelection } = await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`);
const flowSource = await readFile(new URL('../../src/Mobile/src/components/Purchase/PurchaseFlow.tsx', import.meta.url), 'utf8');
const pickerSource = await readFile(new URL('../../src/Mobile/src/components/Purchase/SeatPicker.tsx', import.meta.url), 'utf8');

test('the request carries a chosen seat only on legs with automatic assignment, in route order', () => {
  const noSeat = { ...leg(1, 'SV-01'), politicaAsiento: 'sinAsiento' };
  const tramos = [leg(3, 'SV-03'), noSeat, leg(2, 'SV-02')];
  assert.deepEqual(buildSeatSelection(tramos, { 1: 5, 2: 7 }), [
    { orden: 1, servicioId: 'SV-01' }, { orden: 2, servicioId: 'SV-02', numeroAsiento: 7 }, { orden: 3, servicioId: 'SV-03' },
  ]);
  assert.deepEqual(buildSeatSelection(tramos, {}), [{ orden: 1, servicioId: 'SV-01' }, { orden: 2, servicioId: 'SV-02' }, { orden: 3, servicioId: 'SV-03' }]);
});

test('purchase flow: seats per leg, conflict reloads the plan and asks to confirm each leg, ambiguous retry keeps the key', () => {
  assert.match(flowSource, /leg\.politicaAsiento === 'asignacionAutomatica'/);
  assert.match(flowSource, /service\.getSeatAvailability\(leg\.servicioId\)/);
  assert.match(flowSource, /tramos: buildSeatSelection\(itinerary\.tramos, chosenSeats\)/);
  assert.match(flowSource, /service\.createAttempt\(request\.tramos, request\.key\)/);
  const conflict = flowSource.match(/if \(result\.kind === 'conflict'\) \{([\s\S]*?)return;\r?\n\s*\}/);
  assert.ok(conflict, 'a 409 must be handled as a seat conflict');
  assert.match(conflict[1], /setChosenSeats\(\{\}\); setConfirmedLegs\(\{\}\); setState\('seatConflict'\)/);
  assert.match(conflict[1], /await loadSeats\(\)/);
  assert.match(conflict[1], /no se pudo actualizar/);
  assert.match(flowSource, /mustConfirmSeats && !confirmedLegs\[leg\.orden\]/);
  assert.match(flowSource, /Reintentar compra con esta selección/);
  assert.match(flowSource, /if \(creating\.current \|\| !creation \|\| state !== 'uncertainCreate'\) return;/);
  assert.match(flowSource, /Reintentar la misma solicitud/);
  assert.match(flowSource, /if \(!pending && seatLegs\.length > 0\) void loadSeats\(\)/);
});

test('purchase flow: any failed plan blocks the start, a 409 without seat legs is a visible error, and a failed retry keeps the key', () => {
  assert.match(flowSource, /return !load \|\| load\.state !== 'ready' \|\| \(mustConfirmSeats && !confirmedLegs\[leg\.orden\]\)/);
  assert.match(flowSource, /offline: result\.kind === 'unknown'/);
  assert.match(flowSource, /noPlan: result\.status === 409 \|\| result\.status === 404/);
  assert.match(flowSource, /finally \{ creating\.current = false; \}/);
  assert.match(flowSource, /if \(result\.kind === 'conflict' && seatLegs\.length === 0\) \{[\s\S]*?setState\('error'\); setMessage\('El itinerario ya no está disponible/);
  assert.match(flowSource, /if \(retry && result\.kind === 'error'\) \{ setState\('uncertainCreate'\)/);
  assert.match(flowSource, /await submitCreation\(creation, true\)/);
  assert.match(flowSource, /if \(creating\.current \|\| busy \|\| attempt/);
});

test('seat picker states use words and symbols, accessible targets, and never present the choice as a reservation', () => {
  for (const text of ['Cargando asientos del tramo', 'No hay asientos para elegir', 'Reintentar asientos del tramo',
    'No se puede iniciar la compra de este itinerario', 'no reserva ni compra el asiento', "chosen: ' ✓'", "taken: ' ×'", "'Elegido'", "'Ocupado'", 'Libre',
    'Falta confirmar este tramo', 'Dejar que el servidor asigne el asiento']) assert.ok(pickerSource.includes(text), text);
  assert.match(pickerSource, /accessibilityState=\{\{ selected: kind === 'chosen'/);
  assert.match(pickerSource, /accessibilityLabel=\{`Asiento \$\{seat\.numero\}, \$\{seat\.disponible \? 'disponible' : 'ocupado'\}/);
  for (const box of pickerSource.match(/(free|chosen|taken): 'min-h-12[^']*'/g) ?? []) assert.match(box, /min-h-12 min-w-12/);
  assert.match(pickerSource, /<Banner kind=\{load\.offline \? 'offline' : 'error'\}>/);
  assert.equal((pickerSource.match(/: 'min-h-12/g) ?? []).length, 3);
  assert.equal(/reservad|reserva confirmada|vendid/i.test(pickerSource), false);
});
