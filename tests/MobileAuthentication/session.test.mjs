import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

const source = await readFile(new URL('../../src/Mobile/src/services/Authentication/AuthenticationService.ts', import.meta.url), 'utf8');
const { AuthenticationService } = await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`);
const request = { correo: 'ficticio@example.invalid', contrasena: 'x' };
const now = Date.parse('2026-01-01T00:00:00Z');
// El token ahora es un JWT compacto (header.payload.firma); identificadorUsuario sigue siendo opaco de 43 caracteres.
const token = 'eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiJ1c3VhcmlvLV8tIn0.c2lnbmF0dXJlLV8';
const identity = { identificadorUsuario: 'B'.repeat(43), rol: 'pasajero' };
const success = { ...identity, token, venceEnUtc: '2026-01-08T00:00:00.000000Z' };
const reply = (status, body) => new Response(body === undefined ? null : JSON.stringify(body), { status });
function fixture(responses, url = 'https://api.example.invalid', timeout = 100) {
  const calls = [];
  const service = new AuthenticationService(url, async (...args) => {
    calls.push(args);
    const next = responses.shift();
    if (typeof next === 'function') return next(...args);
    if (next instanceof Error) throw next;
    return next;
  }, () => now, timeout);
  return { service, calls };
}

test('public interface: exact requests, confirmed session, logout and instance isolation', async () => {
  const { service, calls } = fixture([reply(200, success), reply(200, identity), reply(204)]);
  assert.deepEqual(service.getState(), { authenticated: false, logoutPending: false });
  assert.equal(service.getIdentificadorUsuario(), undefined);
  const login = await service.login(request);
  assert.equal(login.outcome, 'success');
  assert.equal(login.status, 200);
  assert.equal(login.message, 'Sesión confirmada.');
  assert.deepEqual(service.getState(), { authenticated: true, logoutPending: false });
  assert.equal(service.getIdentificadorUsuario(), identity.identificadorUsuario);
  assert.equal(JSON.stringify(service.getState()).includes(token), false);
  assert.equal((await service.checkPassenger()).outcome, 'success');
  assert.equal((await service.logout()).message, 'Cierre de sesión confirmado.');
  assert.equal(service.getIdentificadorUsuario(), undefined);
  assert.equal((await service.checkPassenger()).outcome, 'unauthenticated');
  assert.equal(calls.length, 3);
  assert.equal(calls[0][0], 'https://api.example.invalid/api/autenticacion/ingreso');
  assert.equal(calls[0][1].method, 'POST');
  assert.deepEqual(JSON.parse(calls[0][1].body), request);
  assert.deepEqual(calls[0][1].headers, { 'Content-Type': 'application/json' });
  assert.equal(calls[1][0], 'https://api.example.invalid/api/autenticacion/prueba-pasajero');
  assert.equal(calls[1][1].method, 'GET');
  assert.deepEqual(calls[1][1].headers, { Authorization: `Bearer ${token}` });
  assert.equal(calls[2][0], 'https://api.example.invalid/api/autenticacion/salida');
  assert.equal(calls[2][1].method, 'POST');
  assert.deepEqual(calls[2][1].headers, { Authorization: `Bearer ${token}` });
  for (const [, options] of calls) {
    assert.equal(options.credentials, 'omit');
    assert.equal(options.redirect, 'error');
    assert.ok(options.signal instanceof AbortSignal);
  }
  const isolated = fixture([]);
  assert.equal((await isolated.service.checkPassenger()).outcome, 'unauthenticated');
  assert.equal(isolated.calls.length, 0);
});

test('collector probe: exact GET, denial preserves session, retry and confirmed logout', async () => {
  const collector = { ...identity, rol: 'cobrador' };
  const { service, calls } = fixture([
    reply(200, { ...success, ...collector }), reply(403),
    reply(503), new Error('private offline detail'), reply(200, collector), reply(204),
  ]);
  assert.deepEqual(await service.login(request), { outcome: 'success', message: 'Sesión confirmada.', status: 200 });
  const state = { authenticated: true, logoutPending: false };
  assert.deepEqual(await service.checkCollector(), { outcome: 'denied', message: 'Acceso denegado por la API.', status: 403 });
  assert.deepEqual(service.getState(), state);
  assert.deepEqual(await service.checkCollector(), { outcome: 'server', message: 'La API no está disponible. Reintentá.', status: 503 });
  assert.deepEqual(service.getState(), state);
  assert.deepEqual(await service.checkCollector(), { outcome: 'network', message: 'No se pudo conectar con la API o se agotó el tiempo. Revisá la conexión y reintentá.' });
  assert.deepEqual(service.getState(), state);
  assert.deepEqual(await service.checkCollector(), { outcome: 'success', message: 'Acceso de cobrador confirmado por la API.', status: 200 });
  for (const [url, options] of calls.slice(1)) {
    assert.equal(url, 'https://api.example.invalid/api/autenticacion/prueba-cobrador');
    assert.equal(options.method, 'GET');
    assert.deepEqual(options.headers, { Authorization: `Bearer ${token}` });
    assert.equal(options.body, undefined);
    assert.equal(options.credentials, 'omit');
    assert.equal(options.redirect, 'error');
    assert.ok(options.signal instanceof AbortSignal);
  }
  assert.deepEqual(await service.logout(), { outcome: 'success', message: 'Cierre de sesión confirmado.', status: 204 });
  assert.deepEqual(await service.checkCollector(), { outcome: 'unauthenticated', message: 'La sesión no es válida o venció. Ingresá nuevamente.' });
  assert.deepEqual(service.getState(), { authenticated: false, logoutPending: false });
  assert.equal(calls.length, 6);
  const isolated = fixture([]);
  assert.equal((await isolated.service.checkCollector()).outcome, 'unauthenticated');
  assert.equal(isolated.calls.length, 0);
});

test('shared Mobile form exposes both permission checks without a role selector', async () => {
  const screen = await readFile(new URL('../../src/Mobile/src/components/Authentication/PassengerLogin.tsx', import.meta.url), 'utf8');
  assert.match(screen, /'Ingresá a tu cuenta'/);
  assert.match(screen, /service\.checkPassenger\(\)/);
  assert.match(screen, /service\.checkCollector\(\)/);
  assert.match(screen, /label="Comprobar acceso de cobrador"/);
});

test('configuration rejected before transport, and local required validation', async () => {
  for (const url of [undefined, '', 'http://api.invalid', 'https://a:b@api.invalid', 'https://api.invalid?q=x', 'https://api.invalid#x', 'https://@api.invalid', 'https:///api.invalid', 'https://api.\ninvalid', 'https://api.invalid/path', 'not a url']) {
    const { service, calls } = fixture([], url === undefined ? '' : url);
    assert.equal((await service.login(request)).outcome, 'configuration');
    assert.equal(calls.length, 0);
  }
  const { service, calls } = fixture([]);
  const result = await service.login({ correo: ' ', contrasena: '' });
  assert.equal(result.outcome, 'validation');
  assert.equal(result.message, 'El correo es obligatorio. La contraseña es obligatoria.');
  assert.equal(calls.length, 0);
});

test('recognized 400 and exact generic 401; safe messages and retry', async () => {
  const { service } = fixture([
    reply(400, { errors: { Correo: ['El correo no es válido.'], Contrasena: ['secret from server'] } }),
    reply(401, { mensaje: 'secret from server' }), reply(200, success),
  ]);
  assert.equal((await service.login(request)).message, 'El correo no es válido.');
  assert.equal((await service.login(request)).message, 'No se pudo ingresar con las credenciales proporcionadas.');
  assert.deepEqual(service.getState(), { authenticated: false, logoutPending: false });
  assert.equal((await service.login(request)).outcome, 'success');
});

test('errors never create session or expose raw errors', async () => {
  for (const response of [reply(400, {}), reply(403), reply(503), reply(500), reply(302), reply(200, {}), new Error('private detail')]) {
    const { service } = fixture([response]);
    const result = await service.login(request);
    assert.notEqual(result.outcome, 'success');
    assert.equal(result.message.includes('private'), false);
    assert.deepEqual(service.getState(), { authenticated: false, logoutPending: false });
  }
});

test('validate shape, single rol, JWT-shaped token and future UTC expiry', async () => {
  for (const bad of [
    { ...success, token: 'US-1' }, { ...success, token: identity.identificadorUsuario },
    { ...success, rol: 0 }, { ...success, rol: 'unknown' }, { ...success, rol: null }, { ...success, rol: ['pasajero'] },
    { ...success, rol: undefined }, { ...success, rol: undefined, roles: ['pasajero'] }, { ...success, rol: '' },
    { ...success, identificadorUsuario: '' }, { ...success, venceEnUtc: '2026-01-08T00:00:00+00:00' },
    { ...success, venceEnUtc: '2026-02-30T00:00:00.000000Z' },
    { ...success, venceEnUtc: '2026-01-01T00:00:00.000000Z' },
  ]) {
    const { service } = fixture([reply(200, bad)]);
    assert.equal((await service.login(request)).outcome, 'invalidResponse');
    assert.equal(service.getState().authenticated, false);
  }
  const { service } = fixture([reply(200, { ...success, rol: 'administrador' })]);
  assert.equal((await service.login(request)).outcome, 'success');
  assert.equal(service.getRol(), 'administrador');
});

test('token must be a compact JWT shape: three non-empty base64url segments, no padding/whitespace, at most 4096 chars', async () => {
  for (const bad of [
    'aaa.bbb', 'aaa.bbb.ccc.ddd', 'aaa..ccc', '.bbb.ccc', 'aaa.bbb.', 'aaa.bbb.ccc=', 'aaa.bb=.ccc',
    'aaa. bbb.ccc', 'aaa.bbb.ccc\n', ' aaa.bbb.ccc', 'aaa.b+b.ccc', 'aaa.b/b.ccc', 'aaa.bbb.cñc',
    'A'.repeat(43), 'aaa.bbb.' + 'c'.repeat(4096 - 7),
  ]) {
    const { service, calls } = fixture([reply(200, { ...success, token: bad })]);
    assert.equal((await service.login(request)).outcome, 'invalidResponse', JSON.stringify(bad));
    assert.equal(service.getState().authenticated, false);
    assert.equal(calls.length, 1);
  }
  const max = 'aaa.bbb.' + 'c'.repeat(4096 - 8);
  const { service, calls } = fixture([reply(200, { ...success, token: max }), reply(200, identity)]);
  assert.equal((await service.login(request)).outcome, 'success');
  await service.checkPassenger();
  assert.equal(calls[1][1].headers.Authorization, `Bearer ${max}`);
});

test('authenticated 403 preserves state, 401 clears it; malformed identity is not success', async () => {
  const { service } = fixture([reply(200, success), reply(403), reply(200, {}), reply(401)]);
  await service.login(request);
  assert.equal((await service.checkPassenger()).outcome, 'denied');
  assert.equal(service.getState().authenticated, true);
  assert.equal((await service.checkPassenger()).outcome, 'invalidResponse');
  assert.equal(service.getState().authenticated, true);
  assert.equal((await service.checkPassenger()).outcome, 'unauthenticated');
  assert.equal(service.getState().authenticated, false);
});

test('failed logout blocks protected work, retains safe retry, never confirms logout', async () => {
  for (const failure of [reply(503), reply(500), reply(403), reply(200, {}), new Error('offline')]) {
    const { service, calls } = fixture([reply(200, success), failure, reply(204)]);
    await service.login(request);
    const result = await service.logout();
    assert.notEqual(result.outcome, 'success');
    assert.match(result.message, /No se pudo confirmar el cierre de sesión/);
    assert.equal(service.getState().logoutPending, true);
    assert.equal((await service.checkPassenger()).outcome, 'unauthenticated');
    assert.equal(calls.length, 2);
    assert.equal((await service.logout()).outcome, 'success');
    assert.equal(calls[2][1].headers.Authorization, `Bearer ${token}`);
    assert.equal(service.getState().authenticated, false);
  }
});

test('logout 401 clears invalid session but does not confirm logout', async () => {
  const { service } = fixture([reply(200, success), reply(401)]);
  await service.login(request);
  const result = await service.logout();
  assert.equal(result.outcome, 'unauthenticated');
  assert.match(result.message, /No se pudo confirmar el cierre de sesión/);
  assert.equal(service.getState().authenticated, false);
});

test('duplicates, discard and late transport responses cannot resurrect session', async () => {
  let finish;
  const { service, calls } = fixture([() => new Promise(resolve => { finish = resolve; })]);
  const pending = service.login(request);
  assert.equal((await service.login(request)).outcome, 'busy');
  service.discard();
  finish(reply(200, success));
  assert.equal((await pending).outcome, 'cancelled');
  assert.equal(service.getState().authenticated, false);
  assert.equal(calls.length, 1);
});

test('timeout bounds ignored abort and response body; safe retry', async () => {
  for (const stalled of [() => new Promise(() => {}), () => ({ status: 200, redirected: false, json: () => new Promise(() => {}) })]) {
    const { service } = fixture([stalled, reply(200, success)], 'https://api.example.invalid', 5);
    assert.equal((await service.login(request)).outcome, 'network');
    assert.equal(service.getState().authenticated, false);
    assert.equal((await service.login(request)).outcome, 'success');
  }
});

test('authenticated failures preserve state and a new login cannot overwrite it', async () => {
  for (const failure of [reply(503), reply(500), new Error('offline'), reply(200, null)]) {
    const { service, calls } = fixture([reply(200, success), failure, reply(200, identity)]);
    await service.login(request);
    const state = service.getState();
    assert.notEqual((await service.checkPassenger()).outcome, 'success');
    assert.deepEqual(service.getState(), state);
    assert.equal((await service.login(request)).outcome, 'denied');
    assert.equal((await service.checkPassenger()).outcome, 'success');
    assert.equal(calls.length, 3);
  }
});

test('late body after discard cannot overwrite a different confirmed session', async () => {
  let resolveBody;
  let bodyStarted;
  const started = new Promise(resolve => { bodyStarted = resolve; });
  const secondToken = 'eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJjIn0.Y19zaWc';
  const { service, calls } = fixture([
    () => ({ status: 200, redirected: false, json: () => {
      bodyStarted();
      return new Promise(resolve => { resolveBody = resolve; });
    } }),
    reply(200, { ...success, token: secondToken }), reply(200, identity),
  ]);
  const old = service.login(request);
  await started;
  service.discard();
  assert.equal((await old).outcome, 'cancelled');
  assert.equal((await service.login(request)).outcome, 'success');
  resolveBody(success);
  await new Promise(resolve => setImmediate(resolve));
  await service.checkPassenger();
  assert.equal(calls[2][1].headers.Authorization, `Bearer ${secondToken}`);
});

test('simultaneous instances do not share credentials or logout state', async () => {
  const first = fixture([reply(200, success), reply(204)]);
  const secondToken = 'eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJkIn0.ZF9zaWc';
  const second = fixture([reply(200, { ...success, token: secondToken }), reply(200, identity)]);
  await Promise.all([first.service.login(request), second.service.login(request)]);
  await first.service.logout();
  assert.equal(second.service.getState().authenticated, true);
  await second.service.checkPassenger();
  assert.equal(second.calls[1][1].headers.Authorization, `Bearer ${secondToken}`);
});

test('implementation contains no persistent storage or global authorization consumer', () => {
  assert.doesNotMatch(source, /AsyncStorage|SecureStore|localStorage|sessionStorage|document\.cookie|defaults\.headers/);
  assert.doesNotMatch(source, /console\.|JSON\.stringify\(this/);
});

test('expiry clears local state without sending Bearer; redirects cannot succeed', async () => {
  let clock = now;
  const service = new AuthenticationService('https://api.example.invalid', async () => reply(200, success), () => clock);
  await service.login(request);
  clock = Date.parse(success.venceEnUtc);
  assert.equal((await service.checkPassenger()).outcome, 'unauthenticated');
  const redirected = fixture([() => ({ status: 200, redirected: true, json: async () => success })]);
  assert.equal((await redirected.service.login(request)).outcome, 'invalidResponse');
});

test('the rol is exposed from the confirmed session only, never the token', async () => {
  const collector = { ...identity, rol: 'cobrador' };
  const { service } = fixture([reply(200, { ...success, ...collector }), reply(204)]);
  assert.equal(service.getRol(), undefined);
  await service.login(request);
  assert.equal(service.getRol(), 'cobrador');
  assert.equal(JSON.stringify(service.getRol()).includes(token), false);
  assert.equal(service.getRoles, undefined);
  await service.logout();
  assert.equal(service.getRol(), undefined);
});

test('authorizedRequest: Bearer attached internally, exact request, token never returned', async () => {
  const payload = { servicios: [1] };
  const { service, calls } = fixture([reply(200, success), reply(200, payload), reply(201, { id: 'x' })]);
  await service.login(request);
  const read = await service.authorizedRequest({ method: 'GET', path: '/api/ubicacion/servicios' });
  assert.deepEqual(read, { outcome: 'response', status: 200, body: payload });
  const write = await service.authorizedRequest({ method: 'POST', path: '/api/ubicacion/servicios/1/posiciones', body: { latitud: 1, longitud: 2 } });
  assert.deepEqual(write, { outcome: 'response', status: 201, body: { id: 'x' } });
  assert.equal(JSON.stringify([read, write]).includes(token), false);
  assert.equal(calls[1][0], 'https://api.example.invalid/api/ubicacion/servicios');
  assert.equal(calls[1][1].method, 'GET');
  assert.equal(calls[1][1].body, undefined);
  assert.deepEqual(calls[1][1].headers, { Accept: 'application/json', Authorization: `Bearer ${token}` });
  assert.equal(calls[2][1].method, 'POST');
  assert.deepEqual(JSON.parse(calls[2][1].body), { latitud: 1, longitud: 2 });
  assert.deepEqual(calls[2][1].headers, { Accept: 'application/json', Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' });
  for (const [, options] of calls.slice(1)) {
    assert.equal(options.credentials, 'omit');
    assert.equal(options.redirect, 'error');
    assert.ok(options.signal instanceof AbortSignal);
  }
});

test('authorizedRequest encodes an integer query itself; the path still cannot carry one', async () => {
  const { service, calls } = fixture([reply(200, success), reply(200, { items: [] })]);
  await service.login(request);
  const read = await service.authorizedRequest({ method: 'GET', path: '/api/ubicacion/servicios', query: { pagina: 2, tamano: 20 } });
  assert.deepEqual(read, { outcome: 'response', status: 200, body: { items: [] } });
  assert.equal(calls[1][0], 'https://api.example.invalid/api/ubicacion/servicios?pagina=2&tamano=20');
  const rejected = [null, 'pagina=1', { pagina: 1.5 }, { pagina: -1 }, { pagina: Number.NaN }, { pagina: '1' }, { 'a&b': 1 }, { 'x=y': 1 }, { '': 1 }];
  for (const query of rejected) {
    assert.deepEqual(await service.authorizedRequest({ method: 'GET', path: '/api/ubicacion/servicios', query }), { outcome: 'invalidRequest' }, JSON.stringify(query));
  }
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path: '/api/x?y=1', query: { pagina: 1 } }), { outcome: 'invalidRequest' });
  assert.equal(calls.length, 2);
});

test('authorizedRequest without session, with bad path or configuration never reaches transport', async () => {
  const anonymous = fixture([]);
  assert.deepEqual(await anonymous.service.authorizedRequest({ method: 'GET', path: '/api/ubicacion/servicios' }), { outcome: 'unauthenticated' });
  const { service, calls } = fixture([reply(200, success)]);
  await service.login(request);
  for (const path of ['https://evil.invalid/api/x', '//evil.invalid', '/api/../secreto', '/api/%2e%2e/x', '/api/%2E%2E/x', '/api/a%2fb', '/otra/ruta', '/api/x?y=1', '/api/']) {
    assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'invalidRequest' });
  }
  assert.equal(calls.length, 1);
  const unconfigured = fixture([], '');
  assert.deepEqual(await unconfigured.service.authorizedRequest({ method: 'GET', path: '/api/x' }), { outcome: 'configuration' });
  assert.equal(unconfigured.calls.length, 0);
});

test('authorizedRequest: 401 discards the session, 403 and 5xx preserve it, no body or message leaks', async () => {
  const { service } = fixture([reply(200, success), reply(403, { secret: 1 }), reply(404), reply(400, { secret: 1 }), reply(503), new Error('private detail'), reply(401)]);
  await service.login(request);
  const path = '/api/ubicacion/servicios/1';
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'response', status: 403 });
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'response', status: 404 });
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'response', status: 400 });
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'response', status: 503 });
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'network' });
  assert.deepEqual(service.getState(), { authenticated: true, logoutPending: false });
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'unauthenticated', status: 401 });
  assert.deepEqual(service.getState(), { authenticated: false, logoutPending: false });
  assert.equal(service.getRol(), undefined);
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'unauthenticated' });
});

test('authorizedRequest: redirects, malformed JSON and timeouts are not successes; blocked during pending logout', async () => {
  const { service, calls } = fixture([
    reply(200, success),
    () => ({ status: 200, redirected: true, json: async () => ({}) }),
    () => ({ status: 302, redirected: false, json: async () => ({}) }),
    () => ({ status: 200, redirected: false, json: async () => { throw new Error('bad json'); } }),
    () => new Promise(() => {}),
    reply(503),
  ], 'https://api.example.invalid', 5);
  await service.login(request);
  const path = '/api/ubicacion/servicios';
  assert.equal((await service.authorizedRequest({ method: 'GET', path })).outcome, 'invalidResponse');
  assert.equal((await service.authorizedRequest({ method: 'GET', path })).outcome, 'invalidResponse');
  assert.equal((await service.authorizedRequest({ method: 'GET', path })).outcome, 'invalidResponse');
  assert.equal((await service.authorizedRequest({ method: 'GET', path })).outcome, 'network');
  assert.equal((await service.logout()).outcome, 'server');
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'unauthenticated' });
  assert.equal(calls.length, 6);
});

test('authorizedRequest: discard cancels requests in flight and a late response is not delivered', async () => {
  let finish;
  const { service } = fixture([reply(200, success), () => new Promise(resolve => { finish = resolve; })]);
  await service.login(request);
  const pending = service.authorizedRequest({ method: 'GET', path: '/api/ubicacion/servicios' });
  service.discard();
  finish(reply(200, [1]));
  assert.deepEqual(await pending, { outcome: 'cancelled' });
  assert.equal(service.getState().authenticated, false);
});

test('authorizedRequest runs concurrently with a probe without reporting busy', async () => {
  let finish;
  const { service } = fixture([reply(200, success), () => new Promise(resolve => { finish = resolve; }), reply(200, [])]);
  await service.login(request);
  const probe = service.checkPassenger();
  const read = await service.authorizedRequest({ method: 'GET', path: '/api/ubicacion/servicios' });
  assert.deepEqual(read, { outcome: 'response', status: 200, body: [] });
  finish(reply(200, identity));
  assert.equal((await probe).outcome, 'success');
});

test('authorizedRequest: a late 401 from an old request cannot clear a newer session', async () => {
  const secondToken = 'eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJjIn0.Y19zaWc';
  let late;
  const { service } = fixture([
    reply(200, success), () => new Promise(resolve => { late = resolve; }), reply(401),
    reply(200, { ...success, token: secondToken }), reply(200, identity),
  ]);
  await service.login(request);
  const path = '/api/ubicacion/servicios';
  const old = service.authorizedRequest({ method: 'GET', path });
  assert.deepEqual(await service.authorizedRequest({ method: 'GET', path }), { outcome: 'unauthenticated', status: 401 });
  assert.equal(service.getState().authenticated, false);
  assert.equal((await service.login(request)).outcome, 'success');
  late(reply(401));
  assert.deepEqual(await old, { outcome: 'unauthenticated', status: 401 });
  assert.equal(service.getState().authenticated, true);
  assert.equal((await service.checkPassenger()).outcome, 'success');
});

// FIN-023: alta de pasajero (S1, S4, S6, S7, S8)
const registration = { nombre: 'Persona Ficticia', correo: 'nueva@example.invalid', contrasena: 'clave-larga-1' };

test('register: exact request, 201 maps to success and never touches the session', async () => {
  const { service, calls } = fixture([reply(201, { correo: registration.correo, rol: 'pasajero' })]);
  const result = await service.register({ ...registration, rol: 'administrador' });
  assert.deepEqual(result, { outcome: 'success', message: 'Cuenta creada. Ingresá con tu correo y contraseña.', status: 201 });
  assert.equal(calls.length, 1);
  const [url, options] = calls[0];
  assert.equal(url, 'https://api.example.invalid/api/autenticacion/registro');
  assert.equal(options.method, 'POST');
  assert.equal(options.body, JSON.stringify(registration));
  assert.deepEqual(options.headers, { 'Content-Type': 'application/json' });
  assert.equal('Authorization' in options.headers, false);
  assert.equal(options.credentials, 'omit');
  assert.equal(options.redirect, 'error');
  assert.ok(options.signal instanceof AbortSignal);
  assert.deepEqual(service.getState(), { authenticated: false, logoutPending: false });
  assert.equal(service.getRol(), undefined);
});

test('register: does not clear or replace an existing session and sends no Bearer', async () => {
  const { service, calls } = fixture([reply(200, success), reply(201, { correo: registration.correo, rol: 'pasajero' })]);
  await service.login(request);
  assert.equal((await service.register(registration)).outcome, 'success');
  assert.equal('Authorization' in calls[1][1].headers, false);
  assert.deepEqual(service.getState(), { authenticated: true, logoutPending: false });
});

test('register: 409 carries the server message; unknown 409 shape is invalid', async () => {
  const message = 'Ya existe una cuenta con ese correo.';
  const { service } = fixture([
    reply(409, { codigo: 'correoRegistrado', mensaje: message }),
    reply(409, { codigo: 'otro', mensaje: 'secret from server' }),
    reply(409),
  ]);
  assert.deepEqual(await service.register(registration), { outcome: 'conflict', message, status: 409 });
  assert.equal((await service.register(registration)).outcome, 'invalidResponse');
  assert.equal((await service.register(registration)).outcome, 'invalidResponse');
});

test('register: 400 shows only known messages; unknown ones are invalidResponse', async () => {
  const { service } = fixture([
    reply(400, { errors: { Nombre: ['El nombre es obligatorio.'], Contrasena: ['La contraseña debe tener entre 8 y 255 caracteres.', 'secret from server'] } }),
    reply(400, { errors: { Correo: ['secret from server'] } }),
  ]);
  const known = await service.register(registration);
  assert.deepEqual(known, { outcome: 'validation', message: 'El nombre es obligatorio. La contraseña debe tener entre 8 y 255 caracteres.', status: 400 });
  assert.equal((await service.register(registration)).outcome, 'invalidResponse');
});

test('register: 500, network failure, malformed 201 and redirects are retryable non-successes', async () => {
  const { service } = fixture([
    reply(500), new Error('private offline detail'), reply(201, { correo: 'x', rol: 'administrador' }),
    reply(201), reply(204), reply(200, { correo: registration.correo, rol: 'pasajero' }),
  ]);
  assert.deepEqual(await service.register(registration), { outcome: 'server', message: 'La API no está disponible. Reintentá.', status: 500 });
  assert.deepEqual(await service.register(registration), { outcome: 'network', message: 'No se pudo conectar con la API o se agotó el tiempo. Revisá la conexión y reintentá.' });
  for (let index = 0; index < 4; index++) assert.equal((await service.register(registration)).outcome, 'invalidResponse');
  assert.deepEqual(service.getState(), { authenticated: false, logoutPending: false });
});

test('register: local validation uses the API rules and messages without calling the transport', async () => {
  const { service, calls } = fixture([]);
  const check = async (body, message) => {
    const result = await service.register({ ...registration, ...body });
    assert.equal(result.outcome, 'validation');
    assert.equal(result.message, message);
  };
  await check({ nombre: ' ', correo: '', contrasena: '' }, 'El nombre es obligatorio. El correo es obligatorio. La contraseña es obligatoria.');
  await check({ nombre: 'a'.repeat(101) }, 'El nombre admite hasta 100 caracteres.');
  await check({ correo: 'sin-arroba' }, 'El correo no es válido.');
  await check({ correo: `${'a'.repeat(250)}@x.co` }, 'El correo admite hasta 254 caracteres.');
  await check({ contrasena: '1234567' }, 'La contraseña debe tener entre 8 y 255 caracteres.');
  await check({ contrasena: 'a'.repeat(256) }, 'La contraseña debe tener entre 8 y 255 caracteres.');
  // Same as .NET [Required] / [EmailAddress]: blank password is missing; exactly one inner @ and no line breaks.
  await check({ contrasena: ' '.repeat(8) }, 'La contraseña es obligatoria.');
  for (const correo of ['@x.co', 'a@', 'a@b@c', 'a\n@b.co', 'a@b\r.co'])
    await check({ correo }, 'El correo no es válido.');
  assert.equal(calls.length, 0);
  const lenient = fixture([reply(201, { correo: 'a b@c', rol: 'pasajero' })]);
  assert.equal((await lenient.service.register({ ...registration, correo: 'a b@c' })).outcome, 'success');
  assert.equal(lenient.calls.length, 1);
  const configured = fixture([], '');
  assert.equal((await configured.service.register(registration)).outcome, 'configuration');
});

test('register: timeout is bounded and a second concurrent call is busy', async () => {
  const { service } = fixture([() => new Promise(() => {})], 'https://api.example.invalid', 20);
  const first = service.register(registration);
  assert.equal((await service.register(registration)).outcome, 'busy');
  assert.equal((await first).outcome, 'network');
  assert.equal((await fixture([reply(201, { correo: registration.correo, rol: 'pasajero' })]).service.register(registration)).outcome, 'success');
});

test('Mobile registration mode lives inside the ingreso screen without a new tab or stored session', async () => {
  const component = await readFile(new URL('../../src/Mobile/src/components/Authentication/PassengerRegistration.tsx', import.meta.url), 'utf8');
  const login = await readFile(new URL('../../src/Mobile/src/components/Authentication/PassengerLogin.tsx', import.meta.url), 'utf8');
  assert.match(component, /service\.register\(/);
  assert.match(component, /Crear cuenta/);
  assert.match(login, /PassengerRegistration/);
  assert.match(login, /¿No tenés cuenta\?/);
  assert.doesNotMatch(component, /AsyncStorage|SecureStore|localStorage/);
});

// FIN-024: on the Railway Free plan the first request after idle waits for the API and MySQL to wake (12.7 s measured).
test('default timeout waits 20 s for a waking API before aborting', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  let aborted = false;
  const service = new AuthenticationService('https://api.example.invalid', (_url, init) => new Promise((_resolve, reject) => {
    init.signal.addEventListener('abort', () => { aborted = true; reject(new Error('aborted')); }, { once: true });
  }), () => now);
  const pending = service.login(request);
  for (let i = 0; i < 5; i++) await new Promise((resolve) => setImmediate(resolve));
  t.mock.timers.tick(12_800);
  for (let i = 0; i < 5; i++) await new Promise((resolve) => setImmediate(resolve));
  assert.equal(aborted, false, 'a 12.8 s cold start must not be aborted');
  t.mock.timers.tick(7_300);
  const result = await pending;
  assert.equal(aborted, true);
  assert.notEqual(result.outcome, 'success');
});

test('itinerary search uses the same 20 s default timeout', async () => {
  const itinerary = await readFile(new URL('../../src/Mobile/src/services/Itinerary/ItinerarySearchService.ts', import.meta.url), 'utf8');
  assert.match(itinerary, /timeoutMs = 20000\)/);
});

// FIN-044: pedido de recuperación de contraseña (S6, S9)
const recovery = { correo: 'ficticio@example.invalid' };
const recoveryMessage = 'Si el correo corresponde a una cuenta, vas a recibir un enlace para restablecer la contraseña.';
const unavailableMessage = 'La recuperación de contraseña no está disponible en este entorno.';

test('recovery: exact anonymous request, 202 carries the API message and never touches the session', async () => {
  const { service, calls } = fixture([
    reply(202, { mensaje: recoveryMessage }), reply(200, success), reply(202, { mensaje: recoveryMessage }),
  ]);
  const expected = { outcome: 'success', message: recoveryMessage, status: 202 };
  assert.deepEqual(await service.requestRecovery({ ...recovery, contrasena: 'no-se-envia' }), expected);
  const [url, options] = calls[0];
  assert.equal(url, 'https://api.example.invalid/api/autenticacion/recuperacion');
  assert.equal(options.method, 'POST');
  assert.equal(options.body, JSON.stringify(recovery));
  assert.deepEqual(options.headers, { 'Content-Type': 'application/json' });
  assert.equal(options.credentials, 'omit');
  assert.equal(options.redirect, 'error');
  assert.ok(options.signal instanceof AbortSignal);
  assert.deepEqual(service.getState(), { authenticated: false, logoutPending: false });
  await service.login(request);
  assert.deepEqual(await service.requestRecovery(recovery), expected);
  assert.equal('Authorization' in calls[2][1].headers, false);
  assert.deepEqual(service.getState(), { authenticated: true, logoutPending: false });
});

test('recovery: local validation and configuration never reach the transport', async () => {
  const { service, calls } = fixture([]);
  for (const [correo, message] of [
    ['', 'El correo es obligatorio.'], ['   ', 'El correo es obligatorio.'], ['sin-arroba', 'El correo no es válido.'],
    ['@x.co', 'El correo no es válido.'], ['a@', 'El correo no es válido.'], ['a@b@c', 'El correo no es válido.'],
    ['a\n@b.co', 'El correo no es válido.'],
  ]) {
    assert.deepEqual(await service.requestRecovery({ correo }), { outcome: 'validation', message }, JSON.stringify(correo));
  }
  assert.equal(calls.length, 0);
  const unconfigured = fixture([], '');
  assert.equal((await unconfigured.service.requestRecovery(recovery)).outcome, 'configuration');
  assert.equal(unconfigured.calls.length, 0);
});

test('recovery: 400 keeps only known messages; 503 unavailable is not a retryable success', async () => {
  const { service } = fixture([
    reply(400, { errors: { Correo: ['El correo no es válido.', 'secret from server'] } }),
    reply(400, { errors: { Correo: ['secret from server'] } }),
    reply(503, { codigo: 'recuperacionNoDisponible', mensaje: unavailableMessage }),
    reply(503, { codigo: 'otro', mensaje: 'secret from server' }), reply(503), reply(500),
  ]);
  assert.deepEqual(await service.requestRecovery(recovery), { outcome: 'validation', message: 'El correo no es válido.', status: 400 });
  assert.equal((await service.requestRecovery(recovery)).outcome, 'invalidResponse');
  assert.deepEqual(await service.requestRecovery(recovery), { outcome: 'denied', message: unavailableMessage, status: 503 });
  for (const status of [503, 503, 500]) {
    assert.deepEqual(await service.requestRecovery(recovery), { outcome: 'server', message: 'La API no está disponible. Reintentá.', status });
  }
});

test('recovery: unexpected responses and connection failures are never successes', async () => {
  const { service } = fixture([
    reply(202, {}), reply(202, { mensaje: '' }), reply(202), reply(200, { mensaje: recoveryMessage }),
    () => ({ status: 202, redirected: true, json: async () => ({ mensaje: recoveryMessage }) }),
    new Error('private offline detail'),
  ]);
  for (let index = 0; index < 5; index++) assert.equal((await service.requestRecovery(recovery)).outcome, 'invalidResponse');
  assert.deepEqual(await service.requestRecovery(recovery), { outcome: 'network', message: 'No se pudo conectar con la API o se agotó el tiempo. Revisá la conexión y reintentá.' });
});

test('recovery: timeout is bounded, a concurrent call is busy and retry works', async () => {
  const { service, calls } = fixture([() => new Promise(() => {}), reply(202, { mensaje: recoveryMessage })], 'https://api.example.invalid', 20);
  const first = service.requestRecovery(recovery);
  assert.equal((await service.requestRecovery(recovery)).outcome, 'busy');
  assert.equal((await first).outcome, 'network');
  assert.equal((await service.requestRecovery(recovery)).outcome, 'success');
  assert.equal(calls.length, 2);
});

test('Mobile recovery mode lives inside the ingreso screen, with a way back and no logging or password', async () => {
  const component = await readFile(new URL('../../src/Mobile/src/components/Authentication/PasswordRecovery.tsx', import.meta.url), 'utf8');
  const login = await readFile(new URL('../../src/Mobile/src/components/Authentication/PassengerLogin.tsx', import.meta.url), 'utf8');
  assert.match(login, /label="Olvidé mi contraseña"/);
  assert.match(login, /<PasswordRecovery/);
  assert.match(component, /service\.requestRecovery\(/);
  assert.match(component, /if \(submitting\.current\) return;/);
  assert.match(component, /El enlace se abre en el navegador\./);
  assert.match(component, /label="Volver al ingreso"/);
  assert.doesNotMatch(component, /console\.|secureTextEntry|AsyncStorage|SecureStore|Linking|router/);
});

// FIN-048: the only object body of an error that leaves the session, rebuilt field by field.
const standingLeg = { orden: 1, servicioId: 'SV-01', origenNombre: 'Ombúes', destinoNombre: 'Colonia' };
const standingBody = { codigo: 'requiereViajarParado', mensaje: 'texto del servidor', tramos: [{ ...standingLeg, secreto: 'x' }], secreto: 'y' };

test('authorizedRequest: 409 requiereViajarParado exposes only the validated legs, never server text', async () => {
  const { service } = fixture([reply(200, success), reply(409, standingBody)]);
  await service.login(request);
  assert.deepEqual(await service.authorizedRequest({ method: 'POST', path: '/api/intentos-compra', body: {} }),
    { outcome: 'response', status: 409, tramosParados: [standingLeg] });
});

test('authorizedRequest: any other object, status or malformed or oversized standing body stays hidden', async () => {
  const bodies = [
    { ...standingBody, codigo: 'otro' },
    { ...standingBody, tramos: [] },
    { ...standingBody, tramos: 'x' },
    { ...standingBody, tramos: Array.from({ length: 11 }, (_, i) => ({ ...standingLeg, orden: i + 1 })) },
    { ...standingBody, tramos: [standingLeg, standingLeg] },
    { ...standingBody, tramos: [{ ...standingLeg, orden: 0 }] },
    { ...standingBody, tramos: [{ ...standingLeg, servicioId: '../x' }] },
    { ...standingBody, tramos: [{ ...standingLeg, origenNombre: 'a'.repeat(201) }] },
    { ...standingBody, tramos: [{ ...standingLeg, destinoNombre: '' }] },
    { ...standingBody, mensaje: 'a'.repeat(9000) },
  ];
  const { service } = fixture([reply(200, success), ...bodies.map(body => reply(409, body)), reply(400, standingBody), reply(403, standingBody)]);
  await service.login(request);
  const path = '/api/intentos-compra';
  for (const body of bodies) assert.deepEqual(await service.authorizedRequest({ method: 'POST', path, body: {} }), { outcome: 'response', status: 409 }, JSON.stringify(body).slice(0, 80));
  assert.deepEqual(await service.authorizedRequest({ method: 'POST', path, body: {} }), { outcome: 'response', status: 400 });
  assert.deepEqual(await service.authorizedRequest({ method: 'POST', path, body: {} }), { outcome: 'response', status: 403 });
});
