import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

async function load(relative) {
  const source = await readFile(new URL(`../../src/Mobile/src/${relative}`, import.meta.url), 'utf8');
  return { source, module: await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`) };
}
const { source: serviceSource, module: { AbonosService } } = await load('services/Abonos/AbonosService.ts');
const { module: format } = await load('services/Abonos/abonoFormat.ts');
const myAbonosSource = await readFile(new URL('../../src/Mobile/src/components/Abonos/MyAbonos.tsx', import.meta.url), 'utf8');
const detailSource = await readFile(new URL('../../src/Mobile/src/components/Abonos/AbonoDetail.tsx', import.meta.url), 'utf8');

const parada = nombre => ({ id: `P-${nombre}`, nombre });
const abono = (orden, extra = {}) => ({
  id: `AB-${orden}`, orden,
  origen: orden === 1 ? parada('Ombúes de Lavalle') : parada('Radial'),
  destino: orden === 1 ? parada('Radial') : parada('Colonia'),
  vigenteDesde: '2026-11-01', vigenteHasta: '2026-11-30', iniciales: 20, saldo: orden === 1 ? 18 : 20,
  estado: 'activo', qrOpaco: `qr-secret-${orden}`, motivoQrOculto: null, ...extra,
});
const conjunto = (abonos, extra = {}) => ({
  asignacionId: 'AS-1', origen: parada('Ombúes de Lavalle'), destino: parada('Colonia'), mes: '2026-11',
  vigenteDesde: '2026-11-01', vigenteHasta: '2026-11-30', suspendido: false, abonos, ...extra,
});
const list = { conjuntos: [conjunto([abono(1), abono(2)])] };

const answer = (status, body) => ({ outcome: 'response', status, ...(body === undefined ? {} : { body }) });
function fixture(...results) {
  const requests = [];
  const abonos = new AbonosService({ async authorizedRequest(request) { requests.push(request); return results.shift(); } });
  return { abonos, requests };
}

// ---- Service -------------------------------------------------------------------------------

test('lists abonos with GET /api/abonos through the session and keeps sets, tramos and the QR of active ones', async () => {
  const { abonos, requests } = fixture(answer(200, list));
  const result = await abonos.listAbonos();
  assert.deepEqual(requests, [{ method: 'GET', path: '/api/abonos' }]);
  assert.equal(result.ok, true);
  assert.equal(result.data.conjuntos.length, 1);
  assert.deepEqual(result.data.conjuntos[0].abonos.map(item => [item.orden, item.saldo, item.iniciales, item.estado]),
    [[1, 18, 20, 'activo'], [2, 20, 20, 'activo']]);
  assert.equal(result.data.conjuntos[0].abonos[0].qrOpaco, 'qr-secret-1');
  assert.equal(result.data.conjuntos[0].abonos[0].origen.nombre, 'Ombúes de Lavalle');
  assert.equal(result.data.conjuntos[0].mes, '2026-11');
});

test('an empty list is a success, not an error; a null QR and motive are normalised', async () => {
  const empty = fixture(answer(200, { conjuntos: [] }));
  assert.deepEqual(await empty.abonos.listAbonos(), { ok: true, data: { conjuntos: [] } });
  const hidden = abono(1, { estado: 'suspendido', qrOpaco: undefined, motivoQrOculto: 'Suspendido por la administración.' });
  const { abonos } = fixture(answer(200, { conjuntos: [conjunto([hidden])] }));
  const item = (await abonos.listAbonos()).data.conjuntos[0].abonos[0];
  assert.equal(item.qrOpaco, null);
  assert.equal(item.motivoQrOculto, 'Suspendido por la administración.');
});

test('network, server, auth and invalid-response failures never produce ok', async () => {
  const cases = [
    [{ outcome: 'network' }, 'network'], [{ outcome: 'cancelled' }, 'cancelled'], [{ outcome: 'configuration' }, 'configuration'],
    [{ outcome: 'unauthenticated', status: 401 }, 'unauthenticated'], [{ outcome: 'invalidRequest' }, 'invalidResponse'],
    [{ outcome: 'invalidResponse', status: 200 }, 'invalidResponse'],
    [answer(500), 'server'], [answer(503), 'server'], [answer(401), 'unauthenticated'], [answer(403), 'forbidden'],
    [answer(404), 'invalidResponse'], [answer(204), 'invalidResponse'], [{ outcome: 'response' }, 'invalidResponse'],
  ];
  for (const [scripted, failure] of cases) {
    const { abonos } = fixture(scripted);
    const result = await abonos.listAbonos();
    assert.equal(result.ok, false, failure);
    assert.equal(result.failure, failure);
    assert.ok(result.message.length > 0);
  }
});

test('a 200 with a malformed body is not trusted: unknown estado, impossible saldo, missing fields', async () => {
  const bad = [
    undefined, null, 'x', [], {}, { conjuntos: {} },
    { conjuntos: [conjunto([abono(1, { estado: 'pausado' })])] },
    { conjuntos: [conjunto([abono(1, { saldo: 21 })])] },
    { conjuntos: [conjunto([abono(1, { saldo: -1 })])] },
    { conjuntos: [conjunto([abono(1, { saldo: '3' })])] },
    { conjuntos: [conjunto([abono(1, { id: '' })])] },
    { conjuntos: [conjunto([abono(1, { vigenteDesde: 'hoy' })])] },
    { conjuntos: [conjunto([abono(1, { origen: null })])] },
    { conjuntos: [conjunto([abono(1, { qrOpaco: 7 })])] },
    { conjuntos: [conjunto([abono(1)], { suspendido: 'no' })] },
  ];
  for (const body of bad) {
    const { abonos } = fixture(answer(200, body));
    const result = await abonos.listAbonos();
    assert.equal(result.ok, false, JSON.stringify(body));
    assert.equal(result.failure, 'invalidResponse');
  }
});

test('a 403 explains that the account is not a passenger; the service never logs or exposes the QR in messages', async () => {
  const { abonos } = fixture(answer(403));
  const result = await abonos.listAbonos();
  assert.match(result.message, /pasajero/);
  assert.doesNotMatch(serviceSource, /console\./);
});

// ---- View state and presentation -------------------------------------------------------------

const ready = data => ({ status: 'ready', data });

test('list state: empty only when it loaded without any abono; loading and error are never empty', () => {
  assert.equal(format.isEmptyList({ status: 'loading' }), false);
  assert.equal(format.isEmptyList({ status: 'error', message: 'x' }), false);
  assert.equal(format.isEmptyList(ready({ conjuntos: [] })), true);
  assert.equal(format.isEmptyList(ready({ conjuntos: [conjunto([])] })), true);
  assert.equal(format.isEmptyList(ready(list)), false);
});

test('badges carry a word and a glyph for each of the four states', () => {
  assert.deepEqual(format.estadoBadge('activo'), { label: 'Activo', icon: '✓', kind: 'success' });
  assert.equal(format.estadoBadge('agotado').label, 'Agotado');
  assert.equal(format.estadoBadge('vencido').label, 'Vencido');
  assert.deepEqual([format.estadoBadge('suspendido').label, format.estadoBadge('suspendido').kind], ['Suspendido', 'warning']);
  const glyphs = new Set(['activo', 'agotado', 'vencido', 'suspendido'].map(estado => format.estadoBadge(estado).icon));
  assert.equal(glyphs.size, 4);
});

test('card texts: tramo N de M, stops, vigencia month, saldo X de Y and a proportional bar', () => {
  const first = abono(1);
  assert.equal(format.tramoLabel(first, 2), 'Tramo 1 de 2');
  assert.equal(format.saldoText(first), '18 de 20');
  assert.equal(format.saldoFraction(first), 0.9);
  assert.equal(format.saldoFraction(abono(1, { saldo: 0 })), 0);
  assert.equal(format.saldoFraction(abono(1, { saldo: 20 })), 1);
  assert.equal(format.saldoFraction(abono(1, { iniciales: 0, saldo: 0 })), 0);
  assert.equal(format.vigenciaLabel('2026-11-01'), 'Noviembre 2026');
  assert.equal(format.vigenciaLabel('2026-01-01'), 'Enero 2026');
  assert.equal(format.vigenciaLabel('2026-12-01'), 'Diciembre 2026');
  assert.equal(format.vigenciaLabel('x'), 'Vigencia no disponible');
  assert.equal(format.paradasTitle(first), 'Ombúes de Lavalle – Radial');
});

test('only an activo abono with a QR offers «Mostrar QR de este tramo»; the others say «Ver detalle»', () => {
  assert.equal(format.showsQr(abono(1)), true);
  assert.equal(format.cardAction(abono(1)), 'Mostrar QR de este tramo');
  for (const estado of ['agotado', 'vencido', 'suspendido']) {
    const item = abono(1, { estado, qrOpaco: null });
    assert.equal(format.showsQr(item), false, estado);
    assert.equal(format.cardAction(item), 'Ver detalle');
  }
  // An activo abono whose month has not started has no QR yet (the API sends null with a motive).
  const future = abono(1, { qrOpaco: null, motivoQrOculto: 'Vigente desde el 01/12/2026.' });
  assert.equal(format.showsQr(future), false);
  // Even if a QR arrived for an inactive abono, it is never drawn.
  assert.equal(format.showsQr(abono(1, { estado: 'agotado', qrOpaco: 'leak' })), false);
});

test('detail presentation: the QR is active only for activo; the others show the reason instead', () => {
  const active = format.detailPresentation(abono(1));
  assert.deepEqual([active.qr, active.tone], ['active', 'info']);
  assert.match(active.notice, /dos sentidos/);
  assert.match(active.notice, /Ombúes de Lavalle y Radial/);

  const exhausted = format.detailPresentation(abono(1, { estado: 'agotado', saldo: 0, qrOpaco: null }));
  assert.equal(exhausted.qr, 'unavailable');
  assert.match(exhausted.notice, /sin saldo/i);

  const suspended = format.detailPresentation(abono(2, { estado: 'suspendido', saldo: 12, qrOpaco: null }));
  assert.deepEqual([suspended.qr, suspended.tone], ['unavailable', 'warning']);
  assert.match(suspended.notice, /Suspendido por la administración/);
  assert.match(suspended.notice, /saldo de 12 viajes se conserva/);

  const expired = format.detailPresentation(abono(1, { estado: 'vencido', qrOpaco: null }));
  assert.equal(expired.qr, 'unavailable');
  assert.match(expired.notice, /ya no está vigente/);
});

test('the server reason (motivoQrOculto) wins over the local text, and an activo abono without QR is explained', () => {
  const withMotive = format.detailPresentation(abono(1, { estado: 'agotado', qrOpaco: null, motivoQrOculto: 'Sin saldo.' }));
  assert.equal(withMotive.notice, 'Sin saldo.');
  const future = format.detailPresentation(abono(1, { qrOpaco: null, motivoQrOculto: 'Todavía no vigente: desde el 01/12/2026.' }));
  assert.deepEqual([future.qr, future.notice], ['unavailable', 'Todavía no vigente: desde el 01/12/2026.']);
  const nothing = format.detailPresentation(abono(1, { qrOpaco: null }));
  assert.equal(nothing.qr, 'unavailable');
  assert.ok(nothing.notice.length > 0);
});

test('findAbono locates an abono with its position, total and the other tramo; unknown ids and loading give nothing', () => {
  const state = ready(list);
  const found = format.findAbono(state, 'AB-2');
  assert.equal(found.abono.id, 'AB-2');
  assert.equal(found.total, 2);
  assert.equal(found.other.id, 'AB-1'); // cyclic: «Ver el otro tramo»
  assert.equal(format.findAbono(state, 'AB-1').other.id, 'AB-2');
  assert.equal(format.findAbono(state, 'AB-9'), undefined);
  assert.equal(format.findAbono({ status: 'loading' }, 'AB-1'), undefined);
  assert.equal(format.findAbono({ status: 'error', message: 'x' }, 'AB-1'), undefined);
  const single = ready({ conjuntos: [conjunto([abono(1)])] });
  assert.equal(format.findAbono(single, 'AB-1').other, undefined); // direct itinerary: nothing else to show
});

test('abonos are ordered by tramo and grouped by set; the set heading is only needed with several sets', () => {
  const shuffled = conjunto([abono(2), abono(1)]);
  assert.deepEqual(format.sortedAbonos(shuffled).map(item => item.orden), [1, 2]);
  assert.deepEqual(shuffled.abonos.map(item => item.orden), [2, 1]); // the input is not mutated
  assert.equal(format.needsSetHeading(ready(list)), false);
  assert.equal(format.needsSetHeading(ready({ conjuntos: [conjunto([abono(1)]), conjunto([abono(1)], { asignacionId: 'AS-2' })] })), true);
  assert.equal(format.setHeading(list.conjuntos[0]), 'Ombúes de Lavalle – Colonia · Noviembre 2026');
});

test('accessibility label reads as a tramo with its state and saldo', () => {
  assert.equal(format.cardAccessibilityLabel(abono(1), 2),
    'Tramo 1 de 2, Ombúes de Lavalle a Radial, Activo, Noviembre 2026, saldo 18 de 20. Mostrar QR de este tramo');
});

// ---- Screen wiring (static) --------------------------------------------------------------------

test('the list screen models loading, empty and error with retry, and the detail draws the QR only when active', () => {
  assert.match(myAbonosSource, /Cargando tus abonos/);
  assert.match(myAbonosSource, /No pudimos cargar tus abonos/);
  assert.match(myAbonosSource, /actionLabel="Reintentar"/);
  assert.match(myAbonosSource, /isEmptyList\(state\)/);
  assert.match(myAbonosSource, /listAbonos\(\)/);
  assert.match(detailSource, /qr === 'active'/);
  assert.equal((detailSource.match(/<QrCode/g) ?? []).length, 1);
  assert.ok(detailSource.indexOf("qr === 'active'") < detailSource.indexOf('<QrCode'));
  assert.match(detailSource, /label="Ver el otro tramo"/);
});
