import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

async function load(relative) {
  const source = await readFile(new URL(`../../src/Mobile/src/${relative}`, import.meta.url), 'utf8');
  return { source, module: await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`) };
}
const { module: { TicketValidationService } } = await load('services/TicketValidation/TicketValidationService.ts');
const { module: { TicketValidationFlow } } = await load('services/TicketValidation/TicketValidationFlow.ts');
const { module: format } = await load('services/TicketValidation/ticketValidationFormat.ts');
const { module: { LocationService } } = await load('services/Location/LocationService.ts');
const { module: { loadAllPages } } = await load('services/Location/servicePages.ts');
const { module: { formatUruguayDateTime } } = await load('services/Location/locationFormat.ts');
// TSX cannot be stripped by node, so the screen is only checked statically.
const screenSource = await readFile(new URL('../../src/Mobile/src/components/TicketValidation/TicketValidationScreen.tsx', import.meta.url), 'utf8');

const ticket = {
  ticketId: 'TI-01', servicioId: 'SV-01', tramoId: 'TR-01', origenNombre: 'Ombúes de Lavalle', destinoNombre: 'Radial',
  salida: '2026-11-13T07:00:00', llegada: '2026-11-13T07:40:00',
};
const ID = '3f2b8c1e-7a4d-4e0b-9c55-0d1f6a2b7e91';
const answer = (status, body) => ({ outcome: 'response', status, ...(body === undefined ? {} : { body }) });

/** Fake session: records the authorized requests and answers with scripted results. */
function serviceFixture(...results) {
  const requests = [];
  const service = new TicketValidationService({
    async authorizedRequest(request) {
      requests.push(request);
      return results.shift();
    },
  });
  return { service, requests };
}

// ---- Service -------------------------------------------------------------------------------

test('validate posts qrOpaco and servicioId to the exact route through the session', async () => {
  const { service, requests } = serviceFixture(answer(200, { resultado: 'valido', ticket, usadoUtc: '2026-11-13T10:02:00Z' }));
  const result = await service.validate('qr-abc', 'SV-01', ID);
  assert.deepEqual(result, { ok: true, data: { tipo: 'ticket', resultado: 'valido', ticket, usadoUtc: '2026-11-13T10:02:00Z' } });
  assert.deepEqual(requests, [{ method: 'POST', path: '/api/validaciones-ticket', body: { qrOpaco: 'qr-abc', servicioId: 'SV-01', idValidacion: ID } }]);
});

test('the QR content is sent unchanged (case and symbols are significant)', async () => {
  const { service, requests } = serviceFixture(answer(200, { resultado: 'codigoInexistente' }));
  await service.validate('AbC-dEf_123', 'SV-01', ID);
  assert.equal(requests[0].body.qrOpaco, 'AbC-dEf_123');
});

test('maps the five business results, all answered with 200', async () => {
  const { service } = serviceFixture(
    answer(200, { resultado: 'valido', ticket, usadoUtc: '2026-11-13T10:02:00Z' }),
    answer(200, { resultado: 'yaUtilizado', ticket, usadoUtc: '2026-11-13T09:58:00Z' }),
    answer(200, { resultado: 'vencido', ticket, usadoUtc: null }),
    answer(200, { resultado: 'tramoIncorrecto', ticket: { ...ticket, servicioId: 'SV-02' } }),
    answer(200, { resultado: 'codigoInexistente' }),
  );
  const results = [];
  for (let i = 0; i < 5; i++) results.push(await service.validate('qr', 'SV-01', ID));
  assert.deepEqual(results.map(r => r.ok && r.data.resultado), ['valido', 'yaUtilizado', 'vencido', 'tramoIncorrecto', 'codigoInexistente']);
  assert.equal(results[0].data.usadoUtc, '2026-11-13T10:02:00Z');
  assert.equal(results[1].data.usadoUtc, '2026-11-13T09:58:00Z');
  assert.equal(results[2].data.usadoUtc, null);
  assert.equal(results[3].data.usadoUtc, null); // absent field is normalised to null
  assert.equal(results[3].data.ticket.servicioId, 'SV-02');
  assert.equal(results[4].data.ticket, null);
});

test('network, server, auth and invalid-response failures never produce ok', async () => {
  const cases = [
    [{ outcome: 'network' }, 'network'],
    [{ outcome: 'cancelled' }, 'cancelled'],
    [{ outcome: 'configuration' }, 'configuration'],
    [{ outcome: 'unauthenticated', status: 401 }, 'unauthenticated'],
    [{ outcome: 'invalidRequest' }, 'invalid'],
    [{ outcome: 'invalidResponse', status: 200 }, 'invalidResponse'],
    [answer(500), 'server'],
    [answer(503), 'server'],
    [answer(401), 'unauthenticated'],
    [answer(403), 'forbidden'],
    [answer(400), 'invalid'],
    [answer(204), 'invalidResponse'],
    [{ outcome: 'response' }, 'invalidResponse'],
  ];
  for (const [scripted, failure] of cases) {
    const { service } = serviceFixture(scripted);
    const result = await service.validate('qr', 'SV-01', ID);
    assert.equal(result.ok, false, failure);
    assert.equal(result.failure, failure);
    assert.ok(result.message.length > 0);
  }
});

test('a 200 with an unknown result or a malformed body is not trusted as success', async () => {
  const bodies = [
    undefined, null, 'valido', [], {}, { resultado: 'ok', ticket },
    { resultado: 'valido' }, // a valid scan must carry its ticket
    { resultado: 'valido', ticket: { ...ticket, ticketId: undefined } },
    { resultado: 'yaUtilizado', ticket, usadoUtc: 5 },
  ];
  for (const body of bodies) {
    const { service } = serviceFixture(answer(200, body));
    const result = await service.validate('qr', 'SV-01', ID);
    assert.equal(result.ok, false, JSON.stringify(body));
    assert.equal(result.failure, 'invalidResponse');
  }
});

test('an empty code or service fails locally without a request', async () => {
  const { service, requests } = serviceFixture();
  for (const [code, id] of [['', 'SV-01'], ['qr', '']]) {
    const result = await service.validate(code, id, ID);
    assert.equal(result.ok, false);
    assert.equal(result.failure, 'invalid');
  }
  const noId = await service.validate('qr', 'SV-01', '');
  assert.equal(noId.failure, 'invalid'); // a scan without its idValidacion is never sent
  assert.equal(requests.length, 0);
});

// ---- State machine -------------------------------------------------------------------------

const granted = { status: 'granted', canAskAgain: true };
const undetermined = { status: 'undetermined', canAskAgain: true };
const denied = { status: 'denied', canAskAgain: false };
const validResult = { resultado: 'valido', ticket, usadoUtc: '2026-11-13T10:02:00Z' };

/** Validation service double whose responses the test resolves by hand. */
function pendingService() {
  const calls = [];
  const service = {
    validate(qr, id, vid) {
      return new Promise(resolve => calls.push({ qr, id, vid, resolve }));
    },
  };
  return { service, calls };
}
const settle = () => new Promise(resolve => setTimeout(resolve, 0));

test('starts selecting and requires a service before scanning', () => {
  const flow = new TicketValidationFlow(pendingService().service);
  assert.deepEqual(flow.state, { kind: 'selecting', servicioId: undefined });
  flow.requestScan(granted);
  assert.equal(flow.state.kind, 'selecting');
});

test('permission paths: granted scans, undetermined explains, denied blocks, then retry', () => {
  const flow = new TicketValidationFlow(pendingService().service);
  flow.selectService('SV-01');
  flow.requestScan(undetermined);
  assert.deepEqual(flow.state, { kind: 'permission-explain', servicioId: 'SV-01' });
  flow.permissionAnswered(denied);
  assert.deepEqual(flow.state, { kind: 'permission-denied', servicioId: 'SV-01' });
  flow.permissionAnswered(granted); // «Volver a intentar» after enabling it in Ajustes
  assert.deepEqual(flow.state, { kind: 'scanning', servicioId: 'SV-01' });
  flow.cancel();
  assert.deepEqual(flow.state, { kind: 'selecting', servicioId: 'SV-01' });
  flow.requestScan(denied);
  assert.equal(flow.state.kind, 'permission-denied');
  flow.requestScan(granted);
  assert.equal(flow.state.kind, 'scanning');
});

test('a scan sends one request with the chosen service and shows the server result', async () => {
  const { service, calls } = pendingService();
  const flow = new TicketValidationFlow(service);
  const seen = [];
  flow.subscribe(state => seen.push(state.kind));
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.codeScanned('qr-abc');
  assert.deepEqual(flow.state, { kind: 'validating', servicioId: 'SV-01', code: 'qr-abc' });
  assert.equal(calls.length, 1);
  assert.deepEqual([calls[0].qr, calls[0].id], ['qr-abc', 'SV-01']);
  calls[0].resolve({ ok: true, data: validResult });
  await settle();
  assert.deepEqual(flow.state, { kind: 'result', servicioId: 'SV-01', result: validResult });
  // subscribe() reports the current state at once; then one entry per transition.
  assert.deepEqual(seen, ['selecting', 'selecting', 'scanning', 'validating', 'result']);
});

test('duplicate barcode events while validating or after a result are ignored: one request per scan', async () => {
  const { service, calls } = pendingService();
  const flow = new TicketValidationFlow(service);
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.codeScanned('qr-abc');
  flow.codeScanned('qr-abc'); // same frame delivered twice
  flow.codeScanned('qr-other'); // another code while in flight
  assert.equal(calls.length, 1);
  assert.equal(flow.state.code, 'qr-abc');
  calls[0].resolve({ ok: true, data: validResult });
  await settle();
  flow.codeScanned('qr-abc'); // the camera is stopped after a result
  assert.equal(calls.length, 1);
  assert.equal(flow.state.kind, 'result');
});

test('scans outside the scanning state or with an empty code do nothing', () => {
  const { service, calls } = pendingService();
  const flow = new TicketValidationFlow(service);
  flow.codeScanned('qr'); // selecting
  flow.selectService('SV-01');
  flow.requestScan(undetermined);
  flow.codeScanned('qr'); // permission-explain
  flow.permissionAnswered(granted);
  flow.codeScanned('');
  assert.equal(calls.length, 0);
  assert.equal(flow.state.kind, 'scanning');
});

test('a network error is not a result: retry resends the same code and service', async () => {
  const { service, calls } = pendingService();
  const flow = new TicketValidationFlow(service);
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.codeScanned('qr-abc');
  calls[0].resolve({ ok: false, failure: 'network', message: 'sin conexión' });
  await settle();
  assert.deepEqual(flow.state, {
    kind: 'network-error', servicioId: 'SV-01', code: 'qr-abc', failure: 'network', message: 'sin conexión',
  });
  flow.codeScanned('qr-other'); // the camera is stopped
  assert.equal(calls.length, 1);
  flow.retry();
  flow.retry(); // double tap
  assert.equal(calls.length, 2);
  assert.deepEqual([calls[1].qr, calls[1].id], ['qr-abc', 'SV-01']);
  assert.equal(flow.state.kind, 'validating');
  calls[1].resolve({ ok: true, data: { ...validResult, resultado: 'yaUtilizado' } });
  await settle();
  assert.equal(flow.state.kind, 'result');
  assert.equal(flow.state.result.resultado, 'yaUtilizado');
});

test('every failure kind ends in network-error, never in a result', async () => {
  for (const failure of ['network', 'server', 'unauthenticated', 'forbidden', 'invalid', 'invalidResponse', 'configuration', 'cancelled']) {
    const { service, calls } = pendingService();
    const flow = new TicketValidationFlow(service);
    flow.selectService('SV-01');
    flow.requestScan(granted);
    flow.codeScanned('qr');
    calls[0].resolve({ ok: false, failure, message: 'x' });
    await settle();
    assert.equal(flow.state.kind, 'network-error', failure);
    assert.equal(flow.state.failure, failure);
  }
});

test('scan another returns to scanning keeping the service; retry is only valid after an error', async () => {
  const { service, calls } = pendingService();
  const flow = new TicketValidationFlow(service);
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.retry(); // scanning: nothing to retry
  assert.equal(calls.length, 0);
  flow.codeScanned('qr');
  calls[0].resolve({ ok: true, data: validResult });
  await settle();
  flow.retry(); // a result is final: no resend
  assert.equal(calls.length, 1);
  flow.scanAnother();
  assert.deepEqual(flow.state, { kind: 'scanning', servicioId: 'SV-01' });
  flow.codeScanned('qr-2');
  assert.equal(calls.length, 2);
});

test('the service cannot change while validating and cancel does not abort a request in flight', async () => {
  const { service, calls } = pendingService();
  const flow = new TicketValidationFlow(service);
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.codeScanned('qr');
  flow.selectService('SV-02');
  flow.cancel();
  assert.equal(flow.state.kind, 'validating');
  assert.equal(flow.state.servicioId, 'SV-01');
  calls[0].resolve({ ok: true, data: validResult });
  await settle();
  assert.equal(flow.state.kind, 'result');
  assert.equal(flow.state.servicioId, 'SV-01');
});

test('formats the service day with weekday from the local date, without time-zone shifts', () => {
  assert.equal(format.formatServiceDay('2026-11-13T07:00:00'), '07:00 · Vie 13/11/2026');
  assert.equal(format.formatServiceDay('2026-11-12T23:59:00'), '23:59 · Jue 12/11/2026');
  assert.equal(format.formatServiceDay('2026-11-15T00:05:00'), '00:05 · Dom 15/11/2026');
  assert.equal(format.formatServiceDay('garbage'), 'Fecha no disponible');
});

test('shortDateTime keeps day/month and hour:minute of the Uruguay formatted instant', () => {
  assert.equal(format.shortDateTime('13/11/2026 07:02:09'), '13/11 07:02');
  assert.equal(format.shortDateTime(undefined), 'no disponible');
});

test('403 (service not assigned) is a clear non-success message, never a result', async () => {
  const { service } = serviceFixture(answer(403));
  const result = await service.validate('qr', 'SV-09', ID);
  assert.equal(result.ok, false);
  assert.equal(result.failure, 'forbidden');
  assert.equal(result.status, 403);
  assert.match(result.message, /no está asignado/);
  assert.match(result.message, /no se validó/);
});

test('change tramo after a result or an error keeps the service; reset forgets it and drops late answers', async () => {
  const { service, calls } = pendingService();
  const flow = new TicketValidationFlow(service);
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.backToSelection(); // scanning: not allowed
  assert.equal(flow.state.kind, 'scanning');
  flow.codeScanned('qr');
  calls[0].resolve({ ok: false, failure: 'forbidden', message: 'x' });
  await settle();
  flow.backToSelection();
  assert.deepEqual(flow.state, { kind: 'selecting', servicioId: 'SV-01' });
  flow.requestScan(granted);
  flow.codeScanned('qr-2');
  flow.reset(); // session ended while the request is in flight
  assert.deepEqual(flow.state, { kind: 'selecting', servicioId: undefined });
  calls[1].resolve({ ok: true, data: validResult });
  await settle();
  assert.deepEqual(flow.state, { kind: 'selecting', servicioId: undefined }); // no late success
});

test('the unconfirmed view is a warning without any success wording, and only transient failures offer retry', () => {
  const chosen = { origen: 'Ombúes de Lavalle', destino: 'Radial', salida: '2026-11-13T07:00:00' };
  const view = format.describeUnconfirmed('Sin respuesta.', chosen);
  assert.equal(view.tone, 'warning');
  assert.equal(view.title, 'No se pudo confirmar');
  assert.deepEqual(view.rows.at(-1), { label: 'Estado', value: 'Sin confirmar' });
  assert.doesNotMatch(JSON.stringify(view), /válido|Puede viajar/);
  for (const failure of ['network', 'server', 'invalidResponse', 'cancelled']) assert.equal(format.canRetryFailure(failure), true, failure);
  for (const failure of ['unauthenticated', 'forbidden', 'invalid', 'configuration']) assert.equal(format.canRetryFailure(failure), false, failure);
});

test('each of the five results has its own title, tone and rows; only valido is a success', () => {
  const chosen = { origen: 'Ombúes de Lavalle', destino: 'Radial', salida: '2026-11-13T07:00:00' };
  const other = { ...ticket, origenNombre: 'Radial', destinoNombre: 'Colonia', salida: '2026-11-12T07:00:00' };
  const view = (resultado, withTicket, usadoUtc = null) =>
    format.describeResult({ resultado, ticket: withTicket, usadoUtc }, chosen, formatUruguayDateTime);
  const valido = view('valido', ticket, '2026-11-13T10:02:00Z');
  assert.deepEqual([valido.tone, valido.title], ['success', 'Ticket válido']);
  assert.deepEqual(valido.rows, [
    { label: 'Tramo', value: 'Ombúes de Lavalle a Radial' }, { label: 'Servicio', value: '07:00 · Vie 13/11/2026' },
    { label: 'Validado', value: '13/11 07:02' },
  ]);
  const used = view('yaUtilizado', ticket, '2026-11-13T09:58:00Z');
  assert.deepEqual([used.tone, used.title, used.rows.at(-1)], ['error', 'Ya utilizado', { label: 'Primer uso', value: '13/11 06:58' }]);
  const expired = view('vencido', other);
  assert.deepEqual([expired.tone, expired.title, expired.rows.at(-1)], ['error', 'Vencido', { label: 'Servicio del ticket', value: '07:00 · Jue 12/11/2026' }]);
  const wrong = view('tramoIncorrecto', other);
  assert.deepEqual([wrong.tone, wrong.title], ['error', 'Tramo incorrecto']);
  assert.deepEqual(wrong.rows.slice(-2), [
    { label: 'Tramo del ticket', value: 'Radial a Colonia' }, { label: 'Ticket', value: 'No se consumió · sigue vigente' },
  ]);
  const unknown = view('codigoInexistente', null);
  assert.deepEqual([unknown.tone, unknown.title], ['error', 'Código inexistente']);
  assert.match(unknown.rows.at(-1).value, /abra el ticket en su app/);
  const titles = new Set([valido, used, expired, wrong, unknown].map(item => item.title));
  assert.equal(titles.size, 5);
  assert.equal([valido, used, expired, wrong, unknown].filter(item => item.tone === 'success').length, 1);
  for (const item of [valido, used, expired, wrong, unknown]) assert.ok(item.glyph.length > 0); // icon next to the words
});

// ---- Screen wiring (static: a camera scan cannot run here) -----------------------------------

test('the screen reads QR only, with the agreed camera API and no success on its own', () => {
  assert.match(screenSource, /barcodeScannerSettings=\{\{\s*barcodeTypes:\s*\['qr'\]\s*\}\}/);
  assert.match(screenSource, /onBarcodeScanned=/);
  assert.match(screenSource, /useCameraPermissions/);
  assert.match(screenSource, /Linking\.openSettings\(\)/);
  assert.match(screenSource, /export function TicketValidationScreen/);
  assert.match(screenSource, /'Abrir Ajustes'|label="Abrir Ajustes"/);
  assert.match(screenSource, /label="Volver a intentar"/);
  assert.match(screenSource, /Validando…/);
  assert.match(screenSource, /listCollectorServices/); // same source as the location sharing flow
  // The camera exists only while scanning, so it stops after a result until «Escanear otro».
  assert.ok(screenSource.indexOf("state.kind === 'scanning' &&") >= 0
    && screenSource.indexOf("state.kind === 'scanning' &&") < screenSource.indexOf('<CameraView'));
  assert.equal((screenSource.match(/<CameraView/g) ?? []).length, 1);
});

// ---- Abonos (MVP-006, T4) ---------------------------------------------------------------------

const abono = {
  resultado: 'valido', abonoId: 'AB-01', orden: 1, origenNombre: 'Ombúes de Lavalle', destinoNombre: 'Radial',
  iniciales: 20, saldo: 17, vigenteDesde: '2026-11-01', vigenteHasta: '2026-11-30',
};
const abonoBody = (resultado, extra = {}) => ({ tipo: 'abono', resultado: null, ticket: null, usadoUtc: null, abono: { ...abono, resultado, ...extra } });
const chosenService = { origen: 'Ombúes de Lavalle', destino: 'Radial', salida: '2026-11-13T07:00:00' };
const abonoView = (resultado, extra) => format.describeValidation({ tipo: 'abono', abono: { ...abono, resultado, ...extra } }, chosenService, formatUruguayDateTime);

test('every abono result is parsed from abono.resultado, with the remaining saldo and iniciales', async () => {
  const names = ['valido', 'sinSaldo', 'vencido', 'noVigente', 'suspendido', 'tramoIncorrecto'];
  const { service } = serviceFixture(...names.map(name => answer(200, abonoBody(name, name === 'sinSaldo' ? { saldo: 0 } : {}))));
  for (const name of names) {
    const result = await service.validate('qr-abono', 'SV-01', ID);
    assert.equal(result.ok, true, name);
    assert.equal(result.data.tipo, 'abono');
    assert.equal(result.data.abono.resultado, name);
    assert.equal(result.data.abono.iniciales, 20);
    assert.equal(result.data.abono.saldo, name === 'sinSaldo' ? 0 : 17);
    assert.equal(result.data.abono.vigenteDesde, '2026-11-01');
    assert.equal('ticket' in result.data, false); // the ticket fields of an abono answer are never read
  }
});

test('an explicit tipo ticket and a legacy answer without tipo both take the ticket path', async () => {
  const { service } = serviceFixture(
    answer(200, { tipo: 'ticket', resultado: 'codigoInexistente', ticket: null, usadoUtc: null, abono: null }),
    answer(200, { resultado: 'yaUtilizado', ticket, usadoUtc: '2026-11-13T09:58:00Z' }),
  );
  const unknownCode = await service.validate('qr', 'SV-01', ID);
  assert.deepEqual(unknownCode, { ok: true, data: { tipo: 'ticket', resultado: 'codigoInexistente', ticket: null, usadoUtc: null } });
  const legacy = await service.validate('qr', 'SV-01', ID);
  assert.equal(legacy.data.tipo, 'ticket');
  assert.equal(legacy.data.resultado, 'yaUtilizado');
});

test('unknown abono results or tipo values never crash: they parse as «desconocido», not as a result', async () => {
  const { service } = serviceFixture(
    answer(200, abonoBody('caducadoRaro')),
    answer(200, { tipo: 'abono', resultado: null, ticket: null, usadoUtc: null, abono: { resultado: 'nuevoEstado' } }),
    answer(200, { tipo: 'pase', resultado: null }),
  );
  for (let i = 0; i < 3; i++) {
    const result = await service.validate('qr', 'SV-01', ID);
    assert.deepEqual(result, { ok: true, data: { tipo: 'desconocido' } }, String(i));
  }
});

test('a malformed abono answer is not trusted: invalidResponse, never a success', async () => {
  const bodies = [
    { tipo: 'abono', resultado: null, abono: null },
    { tipo: 'abono', resultado: null },
    abonoBody('valido', { abonoId: undefined }),
    abonoBody('valido', { saldo: '17' }),
    abonoBody('valido', { saldo: -1 }),
    abonoBody('valido', { saldo: 21 }), // never more than iniciales
    abonoBody('valido', { iniciales: 1.5 }),
    abonoBody('valido', { vigenteDesde: 'noviembre' }),
    abonoBody('sinSaldo', { origenNombre: '' }),
    { tipo: 'ticket', resultado: null, ticket: null }, // a ticket answer must carry its resultado
    { tipo: 'ticket', resultado: 'valido', ticket: null },
  ];
  for (const body of bodies) {
    const { service } = serviceFixture(answer(200, body));
    const result = await service.validate('qr', 'SV-01', ID);
    assert.equal(result.ok, false, JSON.stringify(body));
    assert.equal(result.failure, 'invalidResponse');
  }
});

test('the idValidacion helper makes UUID v4 strings that differ on every call', async () => {
  const { module: { newIdValidacion } } = await load('services/TicketValidation/TicketValidationFlow.ts');
  const ids = new Set(Array.from({ length: 50 }, () => newIdValidacion()));
  assert.equal(ids.size, 50);
  for (const id of ids) assert.match(id, /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/);
});

/** Flow with a predictable id generator: id-1, id-2, … */
function flowWithIds(service) {
  let n = 0;
  return new TicketValidationFlow(service, () => `id-${++n}`);
}

test('«Reintentar» reuses the idValidacion of that scan on every retry (L14 F1: no second discount)', async () => {
  const { service, calls } = pendingService();
  const flow = flowWithIds(service);
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.codeScanned('qr-abono');
  calls[0].resolve({ ok: false, failure: 'network', message: 'sin conexión' });
  await settle();
  flow.retry();
  calls[1].resolve({ ok: false, failure: 'server', message: 'caído' });
  await settle();
  flow.retry();
  calls[2].resolve({ ok: true, data: validResult });
  await settle();
  assert.deepEqual(calls.map(call => call.vid), ['id-1', 'id-1', 'id-1']);
  assert.deepEqual(calls.map(call => call.qr), ['qr-abono', 'qr-abono', 'qr-abono']);
  assert.equal(flow.state.kind, 'result');
});

test('a new scan gets a new idValidacion, even for the same code and after a failed scan', async () => {
  const { service, calls } = pendingService();
  const flow = flowWithIds(service);
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.codeScanned('qr-abono');
  calls[0].resolve({ ok: false, failure: 'network', message: 'x' });
  await settle();
  flow.scanAnother(); // gives up on the first scan
  flow.codeScanned('qr-abono'); // same code, but a different scan
  calls[1].resolve({ ok: true, data: validResult });
  await settle();
  flow.scanAnother();
  flow.codeScanned('qr-abono');
  assert.deepEqual(calls.map(call => call.vid), ['id-1', 'id-2', 'id-3']);
});

test('duplicate barcode frames of one scan do not spend extra ids or requests', async () => {
  const { service, calls } = pendingService();
  const flow = flowWithIds(service);
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.codeScanned('qr');
  flow.codeScanned('qr');
  assert.equal(calls.length, 1);
  calls[0].resolve({ ok: true, data: validResult });
  await settle();
  flow.scanAnother();
  flow.codeScanned('qr-2');
  assert.deepEqual(calls.map(call => call.vid), ['id-1', 'id-2']);
});

test('the default flow generates its own idValidacion and the service receives it', () => {
  const { service, calls } = pendingService();
  const flow = new TicketValidationFlow(service);
  flow.selectService('SV-01');
  flow.requestScan(granted);
  flow.codeScanned('qr');
  assert.match(calls[0].vid, /^[0-9a-f-]{36}$/);
});

test('abono results: each has its own title; only valido is a success and shows «17 de 20»', () => {
  const names = ['valido', 'sinSaldo', 'vencido', 'noVigente', 'suspendido', 'tramoIncorrecto'];
  const views = names.map(name => abonoView(name, name === 'sinSaldo' ? { saldo: 0 } : {}));
  assert.deepEqual(views.map(view => view.title), [
    'Abono válido', 'Sin saldo', 'Abono vencido', 'Todavía no vigente', 'Abono suspendido', 'Tramo incorrecto',
  ]);
  assert.deepEqual(views.map(view => view.tone), ['success', 'error', 'error', 'error', 'error', 'error']);
  assert.deepEqual(views[0].highlight, { value: '17 de 20', caption: 'viajes restantes' });
  assert.match(views[0].message, /Se descontó 1 viaje/);
  assert.deepEqual(views[1].highlight, { value: '0 de 20', caption: 'viajes restantes' });
  for (const view of views.slice(2)) assert.equal(view.highlight, undefined);
  for (const view of views.slice(1)) assert.doesNotMatch(JSON.stringify(view), /Puede viajar|Confirmado/);
  for (const view of views) assert.ok(view.glyph.length > 0);
});

test('abono result rows follow M36–M40: tramo actual, abono and vigencia in month words', () => {
  const valido = abonoView('valido');
  assert.deepEqual(valido.rows, [
    { label: 'Tramo actual', value: 'Ombúes de Lavalle a Radial' },
    { label: 'Abono', value: 'Ombúes de Lavalle – Radial (ida y vuelta)' },
    { label: 'Vigencia', value: 'Noviembre 2026' },
  ]);
  assert.deepEqual(abonoView('sinSaldo', { saldo: 0 }).rows[1], { label: 'Abono', value: 'Ombúes de Lavalle – Radial' });
  const wrong = abonoView('tramoIncorrecto', { origenNombre: 'Radial', destinoNombre: 'Colonia' });
  assert.deepEqual(wrong.rows.slice(0, 2), [
    { label: 'Tramo actual', value: 'Ombúes de Lavalle a Radial' }, { label: 'Tramo del abono', value: 'Radial a Colonia' },
  ]);
  assert.ok(wrong.rows.some(row => row.label === 'Abono' && /No se descontó ningún viaje/.test(row.value)));
  assert.ok(wrong.rows.some(row => /muestre el abono de este tramo/.test(row.value)));
  const expired = abonoView('vencido', { saldo: 3, vigenteDesde: '2026-10-01', vigenteHasta: '2026-10-31' });
  assert.deepEqual(expired.rows.find(row => row.label === 'Vigencia'), { label: 'Vigencia', value: 'Octubre 2026 (terminó el 31/10)' });
  assert.deepEqual(expired.rows.at(-1), { label: 'Saldo', value: 'No se modificó' });
  assert.deepEqual(abonoView('suspendido').rows.at(-1), { label: 'Saldo', value: 'No se modificó' });
});

test('noVigente says «Todavía no vigente» and shows vigenteDesde; nothing was discounted', () => {
  const view = abonoView('noVigente', { vigenteDesde: '2026-12-01', vigenteHasta: '2026-12-31' });
  assert.equal(view.title, 'Todavía no vigente');
  assert.deepEqual(view.rows.find(row => row.label === 'Vigente desde'), { label: 'Vigente desde', value: '01/12/2026' });
  assert.deepEqual(view.rows.find(row => row.label === 'Vigencia'), { label: 'Vigencia', value: 'Diciembre 2026' });
  assert.deepEqual(view.rows.at(-1), { label: 'Saldo', value: 'No se modificó' });
  assert.match(view.message, /todavía no comenzó/);
});

test('an unknown result is a warning that says nothing was confirmed, with no success wording', () => {
  const view = format.describeValidation({ tipo: 'desconocido' }, chosenService, formatUruguayDateTime);
  assert.equal(view.tone, 'warning');
  assert.equal(view.title, 'Resultado desconocido');
  assert.match(view.message, /no se confirmó/i);
  assert.deepEqual(view.rows.at(-1), { label: 'Estado', value: 'Sin confirmar' });
  assert.doesNotMatch(JSON.stringify(view), /válido|Puede viajar|descontó/);
});

test('describeValidation keeps the ticket presentation unchanged for tipo ticket', () => {
  const data = { tipo: 'ticket', resultado: 'valido', ticket, usadoUtc: '2026-11-13T10:02:00Z' };
  const view = format.describeValidation(data, chosenService, formatUruguayDateTime);
  assert.deepEqual(view, format.describeResult(data, chosenService, formatUruguayDateTime));
  assert.equal(view.title, 'Ticket válido');
});

test('the screen renders any answer through describeValidation', () => {
  assert.match(screenSource, /describeValidation\(state\.result, chosen, formatUruguayDateTime\)/);
  assert.doesNotMatch(screenSource, /describeResult\(/);
  assert.match(screenSource, /<ValidationResultCard view=\{/);
});

// ---- FIN-013: ticket anulado por devolución del pago ----------------------------------------

test('anuladoPorDevolucion parses with its ticket and no usadoUtc', async () => {
  const { service } = serviceFixture(answer(200, { resultado: 'anuladoPorDevolucion', ticket, usadoUtc: null }));
  const result = await service.validate('qr', 'SV-01', ID);
  assert.equal(result.ok, true);
  assert.equal(result.data.tipo, 'ticket');
  assert.equal(result.data.resultado, 'anuladoPorDevolucion');
  assert.equal(result.data.ticket.ticketId, 'TI-01');
  assert.equal(result.data.usadoUtc, null);
});

test('anuladoPorDevolucion without ticket is an invalid response', async () => {
  const { service } = serviceFixture(answer(200, { resultado: 'anuladoPorDevolucion' }));
  assert.equal((await service.validate('qr', 'SV-01', ID)).failure, 'invalidResponse');
});

test('anuladoPorDevolucion is shown as a rejection: «Ticket anulado», do not allow the trip', () => {
  const chosen = { origen: 'Ombúes de Lavalle', destino: 'Radial', salida: '2026-11-13T07:00:00' };
  const view = format.describeResult({ resultado: 'anuladoPorDevolucion', ticket, usadoUtc: null }, chosen, formatUruguayDateTime);
  assert.deepEqual([view.tone, view.title, view.message], ['error', 'Ticket anulado', 'El pago de esta compra fue devuelto. No permitir el viaje.']);
  assert.notEqual(view.glyph, '✓');
  assert.deepEqual(view.rows, [
    { label: 'Tramo', value: 'Ombúes de Lavalle a Radial' }, { label: 'Servicio', value: '07:00 · Vie 13/11/2026' },
  ]);
});

// ---- Collector service loader binding --------------------------------------------------------

test('loadAllPages needs a bound listCollectorServices: the unbound method loses `this`', async () => {
  const page = { items: [{ id: '1', origen: 'Montevideo', destino: 'Colonia', salida: '2026-11-11T01:00:00', llegada: '2026-11-11T03:00:00' }], total: 1, pagina: 1, tamano: 50 };
  const location = new LocationService({ async authorizedRequest() { return answer(200, page); } });
  await assert.rejects(() => loadAllPages(location.listCollectorServices), TypeError);
  const loaded = await loadAllPages((p, size) => location.listCollectorServices(p, size));
  assert.equal(loaded.ok, true);
});

test('the validation screen does not pass listCollectorServices unbound', () => {
  assert.doesNotMatch(screenSource, /listPage = useCallback\(\s*locations\.listCollectorServices\s*[,)]/);
  assert.match(screenSource, /\(page: number, size: number\) => locations\.listCollectorServices\(page, size\)/);
  assert.match(screenSource, /useServicePages\(listPage, allowed\)/);
});

// ---- FIN-034: list → detail, validate without scrolling ---------------------------------------

const partsSource = await readFile(new URL('../../src/Mobile/src/components/Location/LocationParts.tsx', import.meta.url), 'utf8');

test('the services are a paged list screen and the old radio list inside a ScrollView is gone', () => {
  assert.match(screenSource, /<ServiceChooser/);
  assert.match(screenSource, /onEndReached=\{loadMore\}/);
  assert.match(screenSource, /<MoreServices/);
  assert.match(screenSource, /<ListWithDetail list=\{list\} detail=\{detail\} \/>/);
  assert.doesNotMatch(screenSource, /ServiceOptions|<ScrollView|loadAllPages/);
  assert.doesNotMatch(partsSource, /export function ServiceOptions/);
});

test('choosing a service selects it in the flow and opens the detail', () => {
  assert.match(screenSource, /onSelect=\{openService\}/);
  const open = screenSource.slice(screenSource.indexOf('function openService'), screenSource.indexOf('function changeService'));
  assert.match(open, /flow\.selectService\(id\)/);
  assert.match(open, /setDetailOpen\(true\)/);
  assert.match(screenSource, /const showDetail = state\.kind !== 'selecting' \|\| \(detailOpen && state\.servicioId !== undefined\)/);
  assert.match(screenSource, /<ServiceDetailScreen[^>]*>/);
});

test('the detail shows the chosen service first and the validate action before any other content', () => {
  const detail = screenSource.slice(screenSource.indexOf('const detail = showDetail'));
  const card = detail.indexOf('Tramo: ${chosen.origen} a ${chosen.destino}');
  const scan = detail.indexOf('label="Escanear"');
  assert.ok(card > 0 && scan > card, 'chosen service, then «Escanear»');
  for (const later of ["state.kind === 'permission-explain'", "state.kind === 'scanning'", "state.kind === 'result'", 'label="Cambiar servicio"']) {
    assert.ok(detail.indexOf(later) < 0 || detail.indexOf(later) > scan, `${later} comes after «Escanear»`);
  }
  // The detail has no list above it: the back action is rendered last by ServiceDetailScreen.
  assert.match(screenSource, /backPosition="last"/);
  assert.match(partsSource, /\{backPosition === 'first' && back\}\s*\{children\}\s*\{backPosition === 'last' && back\}/);
  assert.match(partsSource, /backPosition = 'first'/); // the location screens keep «Volver a la lista» on top
});

test('«Cambiar servicio» returns to the list, keeping the chosen service, and is hidden while busy', () => {
  assert.match(screenSource, /backLabel="Cambiar servicio"/);
  assert.match(screenSource, /onBack=\{canChangeService \? changeService : undefined\}/);
  const change = screenSource.slice(screenSource.indexOf('function changeService'), screenSource.indexOf('const canChangeService'));
  assert.match(change, /flow\.backToSelection\(\)/);
  assert.match(change, /setDetailOpen\(false\)/);
  assert.match(screenSource, /canChangeService = state\.kind === 'selecting' \|\| state\.kind === 'result' \|\| state\.kind === 'network-error'/);
  assert.doesNotMatch(screenSource, /Cambiar tramo/);
});

test('the flow keeps the service on «Cambiar servicio» and every permission and result state stays in the detail', () => {
  const flow = new TicketValidationFlow({ validate: async () => ({ ok: false, failure: 'network', message: 'x' }) }, () => ID);
  flow.selectService('SV-01');
  flow.requestScan({ status: 'granted', canAskAgain: true });
  flow.cancel();
  assert.deepEqual(flow.state, { kind: 'selecting', servicioId: 'SV-01' }); // the detail reopens with the same service
  for (const kind of ['permission-explain', 'permission-denied', 'scanning', 'validating', 'result', 'network-error']) {
    assert.match(screenSource, new RegExp(`state\\.kind === '${kind}'`));
  }
  const detailStart = screenSource.indexOf('const detail = showDetail');
  for (const kind of ['permission-explain', 'permission-denied', 'scanning', 'validating', 'result', 'network-error']) {
    assert.ok(screenSource.indexOf(`state.kind === '${kind}'`, detailStart) > detailStart);
  }
  assert.match(screenSource, /new TicketValidationFlow\(service\)/); // idValidacion per scan stays in the flow
});

test('FIN-048: a valid standing ticket says «Va parado»; other results are unchanged', async () => {
  const chosen = { origen: 'A', destino: 'B', salida: '2026-11-13T07:00:00' };
  const instant = () => undefined;
  const run = async (resultado, extra) => (await serviceFixture(answer(200, { resultado, ticket: { ...ticket, ...extra } })).service.validate('q', 'SV-01', ID));
  const standing = await run('valido', { parado: true });
  assert.equal(standing.data.ticket.parado, true);
  assert.equal(format.describeValidation(standing.data, chosen, instant).message, 'Confirmado por el servidor. Puede viajar. Va parado.');
  const seated = await run('valido', {});
  assert.equal('parado' in seated.data.ticket, false);
  assert.equal(format.describeValidation(seated.data, chosen, instant).message, 'Confirmado por el servidor. Puede viajar.');
  for (const resultado of ['yaUtilizado', 'vencido', 'tramoIncorrecto', 'anuladoPorDevolucion']) {
    const plain = format.describeValidation((await run(resultado, {})).data, chosen, instant);
    assert.deepEqual(format.describeValidation((await run(resultado, { parado: true })).data, chosen, instant), plain);
  }
  assert.equal((await run('valido', { parado: 'si' })).ok, false);
});
