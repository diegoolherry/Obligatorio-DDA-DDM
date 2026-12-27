import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

// FIN-047: the app says the service already departed, offers another search and no retry that cannot succeed.
const load = async path => {
  const source = await readFile(new URL(`../../src/Mobile/src/${path}`, import.meta.url), 'utf8');
  return import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`);
};
const { PurchaseService } = await load('services/Purchase/PurchaseService.ts');
const { AuthenticationService } = await load('services/Authentication/AuthenticationService.ts');
const flow = await readFile(new URL('../../src/Mobile/src/components/Purchase/PurchaseFlow.tsx', import.meta.url), 'utf8');

const apiText = 'El servicio ya salió; no se puede comprar.';
const notice = 'Este servicio ya salió y no se puede comprar. Buscá otro viaje.';
const reply = (status, motivo) => ({ outcome: 'response', status, motivo });
const fixture = responses => {
  const calls = [];
  const auth = { authorizedRequest: async request => { calls.push(request); return responses.shift(); } };
  return { client: new PurchaseService(auth), calls };
};
const fingerprint = 'a'.repeat(64);
const selection = [{ orden: 1, servicioId: 'SV-01' }];

test('create 400 with the departure text is reported as departed', async () => {
  const result = await fixture([reply(400, apiText)]).client.createAttempt(selection);
  assert.deepEqual(result, { ok: false, kind: 'departed', message: notice, status: 400 });
});

test('quote 409 with the departure text is reported as departed', async () => {
  const result = await fixture([reply(409, apiText)]).client.getQuote('IC-01');
  assert.deepEqual(result, { ok: false, kind: 'departed', message: notice, status: 409 });
});

test('payment 409 with the departure text is departed and does not request the quote again', async () => {
  const { client, calls } = fixture([reply(409, apiText)]);
  assert.deepEqual(await client.startPayment('IC-01', fingerprint), { kind: 'departed', message: notice, status: 409 });
  assert.equal(calls.length, 1);
});

test('a departure found while requoting after a payment 409 is reported as departed', async () => {
  const { client, calls } = fixture([reply(409), reply(409, apiText)]);
  assert.deepEqual(await client.startPayment('IC-01', fingerprint), { kind: 'departed', message: notice, status: 409 });
  assert.equal(calls.length, 2);
});

test('other 400 and 409 keep their messages, also with the departure text on another status', async () => {
  for (const motivo of [undefined, 'texto arbitrario del servidor', `${apiText} Extra`]) {
    const create = await fixture([reply(400, motivo)]).client.createAttempt(selection);
    assert.deepEqual([create.kind, create.message], ['error', 'Uno de los servicios no admite elegir asiento. Dejá que el servidor lo asigne.']);
    const quote = await fixture([reply(409, motivo)]).client.getQuote('IC-01');
    assert.deepEqual([quote.kind, quote.message], ['error', 'El intento venció o la selección ya no está disponible. El hold original no se extiende.']);
  }
  const conflict = await fixture([reply(409, apiText)]).client.createAttempt(selection);
  assert.equal(conflict.kind, 'conflict');
  const server = await fixture([reply(500, apiText)]).client.createAttempt(selection);
  assert.equal(server.kind, 'ambiguous');
  const invalid = await fixture([reply(400, apiText)]).client.getQuote('IC-01');
  assert.equal(invalid.kind, 'error');
});

async function session(status, body, contentType) {
  const json = payload => ({ status: 200, redirected: false, json: async () => payload, text: async () => JSON.stringify(payload) });
  const login = json({ identificadorUsuario: 'A'.repeat(43), rol: 'pasajero', token: 'a.b.c', venceEnUtc: '2099-01-01T00:00:00.000000Z' });
  const answers = [login, { status, redirected: false, headers: { get: () => contentType }, text: async () => body, json: async () => JSON.parse(body) }];
  const service = new AuthenticationService('https://api.test', async () => answers.shift());
  await service.login({ correo: 'a@b.test', contrasena: 'secreto' });
  return service.authorizedRequest({ method: 'GET', path: '/api/intentos-compra/IC-01/cotizacion' });
}

test('the session exposes the text reason of 400 and 409, plain or JSON string, without a body', async () => {
  for (const status of [400, 409]) {
    assert.deepEqual(await session(status, apiText, 'text/plain; charset=utf-8'), { outcome: 'response', status, motivo: apiText });
    assert.deepEqual(await session(status, JSON.stringify(apiText), 'application/json'), { outcome: 'response', status, motivo: apiText });
  }
});

test('the session keeps other error responses without a reason', async () => {
  assert.deepEqual(await session(404, apiText, 'text/plain'), { outcome: 'response', status: 404 });
  assert.deepEqual(await session(500, apiText, 'text/plain'), { outcome: 'response', status: 500 });
  assert.deepEqual(await session(400, '{"errors":{}}', 'application/problem+json'), { outcome: 'response', status: 400 });
  assert.deepEqual(await session(409, '<html>', 'text/html'), { outcome: 'response', status: 409 });
  assert.deepEqual(await session(409, '"sin cerrar', 'application/json'), { outcome: 'response', status: 409 });
});

test('purchase flow: departed state offers another search and hides retries, keeping cancel and verify', () => {
  assert.match(flow, /'Buscar otro viaje'/);
  assert.match(flow, /'Cancelar compra y buscar otro viaje'/);
  assert.match(flow, /result\.kind === 'departed'/);
  assert.match(flow, /!departed && <Button label="Reintentar consulta de precio"/);
  assert.match(flow, /!departed && <Button label="Revisar cotización para reintentar"/);
  assert.match(flow, /departed\?\.mayHavePayment/);
  assert.match(flow, /link && !departed/);
});

test('a departed pending payment is read with and without the flag and with a null checkout', async () => {
  const pago = { pagoId: 'PG-1', intentoId: 'IC-01', estado: 'pendiente', importe: 300, moneda: 'UYU', checkoutUrl: null,
    holdVenceEn: '2099-01-01T00:00:00Z', servicioSalido: true };
  const ok = body => ({ outcome: 'response', status: 200, body });
  const sync = await fixture([ok({ pago, compra: null })]).client.syncPayment('IC-01');
  assert.deepEqual([sync.ok, sync.data.pago.servicioSalido, sync.data.pago.checkoutUrl], [true, true, null]);
  const start = await fixture([ok(pago)]).client.startPayment('IC-01', fingerprint);
  assert.deepEqual([start.kind, start.payment.servicioSalido], ['started', true]);
  const invalid = await fixture([ok({ pago: { ...pago, servicioSalido: 'si' }, compra: null })]).client.syncPayment('IC-01');
  assert.equal(invalid.ok, false);
});

test('purchase flow: a payment marked as departed turns on the departed state on resume, start and verify', () => {
  assert.match(flow, /useState<[^>]*>\(\(\) => departedBy\(pending\?\.pago\)\)/);
  assert.match(flow, /noticeIfDeparted\(result\.payment\)/);
  assert.match(flow, /noticeIfDeparted\(paymentResult\)/);
});
