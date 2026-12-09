import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

async function load(relative) {
  const source = await readFile(new URL(`../../src/Mobile/src/${relative}`, import.meta.url), 'utf8');
  return { source, module: await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`) };
}
const { source: serviceSource, module: { LocationService, roundCoordinate } } = await load('services/Location/LocationService.ts');
const { module: format } = await load('services/Location/locationFormat.ts');
const { module: { AuthenticationService } } = await load('services/Authentication/AuthenticationService.ts');
const { module: pages } = await load('services/Location/servicePages.ts');

const service = { id: '1', origen: 'Montevideo', destino: 'Colonia', salida: '2026-11-11T01:00:00', llegada: '2026-11-11T03:00:00' };
const publication = {
  id: '10', servicioId: '1', latitud: -34.1928, longitud: -57.84, recibidaUtc: '2026-11-11T03:00:00Z',
  intervaloSegundos: null, periodicidadSegundos: 30, cumplePeriodicidad: null,
};
const query = {
  servicio: service, ultimaPosicion: { latitud: -34.19, longitud: -57.84, recibidaUtc: '2026-11-11T03:00:00Z', antiguedadSegundos: 12 },
  desactualizada: false, llegadaAproximada: '2026-11-11T01:18:00', estadoDemora: 'enHorario', motivo: null,
  parametros: { periodicidadSegundos: 30, umbralDesactualizacionSegundos: 120, velocidadPromedioKmH: 40, toleranciaDemoraMinutos: 5 },
  datosFicticios: true,
};

/** Fake session: records the requests and answers with scripted results. */
function fixture(...results) {
  const requests = [];
  const location = new LocationService({
    async authorizedRequest(request) {
      requests.push(request);
      return results.shift();
    },
  });
  return { location, requests };
}
const answer = (status, body) => ({ outcome: 'response', status, ...(body === undefined ? {} : { body }) });

const page = (items, total = items.length, pagina = 1, tamano = 20) => ({ items, total, pagina, tamano });

test('lists one page of collector and passenger services with the exact routes', async () => {
  const { location, requests } = fixture(answer(200, page([service], 21)), answer(200, page([], 0)), answer(200, page([service], 1, 2, 5)));
  assert.deepEqual(await location.listCollectorServices(1, 20), { ok: true, data: page([service], 21) });
  assert.deepEqual(await location.listCollectorServices(1, 20), { ok: true, data: page([], 0) });
  assert.deepEqual(await location.listPassengerServices(2, 5), { ok: true, data: page([service], 1, 2, 5) });
  assert.deepEqual(requests, [
    { method: 'GET', path: '/api/ubicacion/cobrador/servicios', query: { pagina: 1, tamano: 20 } },
    { method: 'GET', path: '/api/ubicacion/cobrador/servicios', query: { pagina: 1, tamano: 20 } },
    { method: 'GET', path: '/api/ubicacion/servicios', query: { pagina: 2, tamano: 5 } },
  ]);
});

test('invalid page or size fail locally without a request', async () => {
  for (const [pagina, tamano] of [[0, 20], [1.5, 20], [1, 0], [1, 51]]) {
    const { location, requests } = fixture();
    assert.equal((await location.listPassengerServices(pagina, tamano)).failure, 'invalid');
    assert.equal((await location.listCollectorServices(pagina, tamano)).failure, 'invalid');
    assert.equal(requests.length, 0);
  }
});

test('pages append in order without repeating a service and stop at the total', () => {
  const second = { ...service, id: '2' };
  const third = { ...service, id: '3' };
  let state = pages.firstPage(page([service, second], 3, 1, 2));
  assert.deepEqual(state, { services: [service, second], total: 3, nextPage: 2 });
  assert.equal(pages.hasMore(state), true);
  // The list moved: page 2 repeats '2' and brings '3'.
  state = pages.appendPage(state, page([second, third], 3, 2, 2));
  assert.deepEqual(state.services.map(s => s.id), ['1', '2', '3']);
  assert.equal(state.nextPage, 3);
  assert.equal(pages.hasMore(state), false);
  // An empty page ends the list even if the total said there were more.
  const shrunk = pages.appendPage({ services: [service], total: 5, nextPage: 2 }, page([], 5, 2, 2));
  assert.equal(pages.hasMore(shrunk), false);
  assert.equal(pages.servicePageSize, 20);
});

test('loadAllPages reads every page, stops at the total, at an empty page and at a failure', async () => {
  const second = { ...service, id: '2' };
  const third = { ...service, id: '3' };
  const asked = [];
  const serve = (...replies) => async (pagina, tamano) => { asked.push([pagina, tamano]); return replies.shift(); };
  const ok = data => ({ ok: true, data });
  assert.deepEqual(await pages.loadAllPages(serve(ok(page([service, second], 3, 1, 50)), ok(page([third], 3, 2, 50)))),
    { ok: true, data: [service, second, third] });
  assert.deepEqual(asked, [[1, 50], [2, 50]]);
  // The list shrank: an empty page ends the loop instead of asking forever.
  assert.deepEqual(await pages.loadAllPages(serve(ok(page([service], 5, 1, 50)), ok(page([], 5, 2, 50)))), { ok: true, data: [service] });
  const failure = { ok: false, failure: 'network', message: 'sin conexión' };
  assert.deepEqual(await pages.loadAllPages(serve(ok(page([service], 3, 1, 50)), failure)), failure);
  assert.deepEqual(await pages.loadAllPages(serve(ok(page([], 0, 1, 50)))), { ok: true, data: [] });
});

test('publishes the position with the exact route and body, rounded to 6 decimals', async () => {
  const { location, requests } = fixture(answer(201, publication));
  const result = await location.publishPosition('1', -34.19283456789, -57.8400004999);
  assert.deepEqual(result, { ok: true, data: publication });
  assert.deepEqual(requests, [{
    method: 'POST', path: '/api/ubicacion/servicios/1/posiciones', body: { latitud: -34.192835, longitud: -57.84 },
  }]);
  assert.equal(JSON.stringify(requests[0].body), '{"latitud":-34.192835,"longitud":-57.84}');
});

test('rounding keeps at most 6 decimals and is stable for typical GPS values', () => {
  for (const [input, expected] of [[-34.19283456789, -34.192835], [0.1 + 0.2, 0.3], [-57.123456499, -57.123456], [90, 90], [0, 0]]) {
    assert.equal(roundCoordinate(input), expected);
    assert.match(String(roundCoordinate(input)), /^-?\d+(\.\d{1,6})?$/);
  }
});

test('invalid coordinates or ids fail locally without a request', async () => {
  const { location, requests } = fixture();
  for (const [id, lat, lon] of [['1', NaN, 0], ['1', 0, Infinity], ['1', 91, 0], ['1', 0, -181], ['', 0, 0]]) {
    const result = await location.publishPosition(id, lat, lon);
    assert.equal(result.ok, false);
    assert.equal(result.failure, 'invalid');
  }
  assert.equal((await location.getServiceLocation('')).failure, 'invalid');
  assert.equal(requests.length, 0);
});

test('service id is encoded as one path segment', async () => {
  const { location, requests } = fixture(answer(200, query));
  await location.getServiceLocation('a/b?c');
  assert.equal(requests[0].path, '/api/ubicacion/servicios/a%2Fb%3Fc');
});

test('passenger query keeps arrival, delay state, parameters and fictitious label', async () => {
  const { location } = fixture(answer(200, query), answer(200, {
    ...query, ultimaPosicion: null, llegadaAproximada: null, estadoDemora: 'sinDatos', motivo: 'Sin posiciones recibidas.',
  }));
  assert.deepEqual(await location.getServiceLocation('1'), { ok: true, data: query });
  const empty = await location.getServiceLocation('1');
  assert.equal(empty.ok, true);
  assert.equal(empty.data.ultimaPosicion, null);
  assert.equal(empty.data.estadoDemora, 'sinDatos');
  assert.equal(empty.data.motivo, 'Sin posiciones recibidas.');
});

test('maps every HTTP and transport outcome to a typed failure with a Spanish message', async () => {
  const cases = [
    [answer(401), 'unauthenticated', /sesión/],
    [{ outcome: 'unauthenticated' }, 'unauthenticated', /sesión/],
    [answer(403), 'forbidden', /permiso|asignada/],
    [answer(404), 'notFound', /no existe/],
    [answer(400), 'invalid', /rechazó/],
    [{ outcome: 'network' }, 'network', /conectar/],
    [answer(500), 'server', /no está disponible/],
    [answer(503), 'server', /no está disponible/],
    [{ outcome: 'configuration' }, 'configuration', /EXPO_PUBLIC_API_URL/],
    [{ outcome: 'cancelled' }, 'cancelled', /descartada/],
    [{ outcome: 'invalidResponse', status: 200 }, 'invalidResponse', /inválida/],
    [answer(418), 'invalidResponse', /inválida/],
    [answer(200, { servicio: 1 }), 'invalidResponse', /inválida/],
  ];
  for (const [scripted, failure, message] of cases) {
    const { location } = fixture(scripted);
    const result = await location.getServiceLocation('1');
    assert.equal(result.ok, false, failure);
    assert.equal(result.failure, failure);
    assert.match(result.message, message);
  }
  assert.equal((await fixture(answer(403)).location.publishPosition('1', 1, 1)).status, 403);
});

test('responses with a wrong shape or status are never success', async () => {
  const wrongPages = [null, {}, [], [service], 'x', { ...page([]), total: -1 }, { ...page([]), pagina: undefined },
    { ...page([]), items: [{ id: 1 }] }, page([{ ...service, salida: undefined }]), { ...page([]), tamano: 1.5 }];
  for (const body of wrongPages) {
    assert.equal((await fixture(answer(200, body)).location.listCollectorServices(1, 20)).failure, 'invalidResponse', JSON.stringify(body));
  }
  // An empty page is a valid empty list.
  assert.equal((await fixture(answer(200, page([], 0))).location.listCollectorServices(1, 20)).ok, true);
  assert.equal((await fixture(answer(200, publication)).location.publishPosition('1', 1, 1)).failure, 'invalidResponse'); // must be 201
  assert.equal((await fixture(answer(201, { ...publication, periodicidadSegundos: 0 })).location.publishPosition('1', 1, 1)).failure, 'invalidResponse');
  assert.equal((await fixture(answer(200, { ...query, estadoDemora: 'otro' })).location.getServiceLocation('1')).failure, 'invalidResponse');
});

test('end to end with the real session: Bearer is attached by the session and 403 keeps it', async () => {
  // Desde FIN-005 el token es un JWT compacto (header.payload.firma); el identificador de usuario sigue opaco.
  const token = 'eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiJ1c3VhcmlvLV8tIn0.c2lnbmF0dXJlLV8';
  const calls = [];
  const replies = [
    new Response(JSON.stringify({ identificadorUsuario: 'B'.repeat(43), rol: 'cobrador', token, venceEnUtc: '2099-01-01T00:00:00.000000Z' }), { status: 200 }),
    new Response(JSON.stringify(page([service])), { status: 200 }),
    new Response(null, { status: 403 }),
    new Response(null, { status: 401 }),
  ];
  const session = new AuthenticationService('https://api.example.invalid', async (url, options) => { calls.push([url, options]); return replies.shift(); });
  await session.login({ correo: 'ficticio@example.invalid', contrasena: 'x' });
  const location = new LocationService(session);
  assert.equal((await location.listCollectorServices(1, 20)).ok, true);
  assert.equal((await location.publishPosition('1', 1, 1)).failure, 'forbidden');
  assert.equal(session.getState().authenticated, true);
  assert.equal((await location.listCollectorServices(1, 20)).failure, 'unauthenticated');
  assert.equal(session.getState().authenticated, false);
  assert.equal(calls[1][1].headers.Authorization, `Bearer ${token}`);
  assert.equal(calls[1][0], 'https://api.example.invalid/api/ubicacion/cobrador/servicios?pagina=1&tamano=20');
});

test('service module is pure: no React Native, storage, logging or token handling', () => {
  assert.doesNotMatch(serviceSource, /react-native|expo-|AsyncStorage|SecureStore|console\.|Authorization|fetch\(/);
});

test('UTC instants are shown in Uruguay time (UTC-3)', () => {
  assert.equal(format.formatUruguayDateTime('2026-11-11T03:00:05Z'), '11/11/2026 00:00:05');
  assert.equal(format.formatUruguayDateTime('2026-01-01T02:30:00.123456Z'), '31/12/2025 23:30:00');
  assert.equal(format.formatUruguayDateTime('no es fecha'), undefined);
});

test('local arrival time is read as written and ages are readable', () => {
  assert.equal(format.localHour('2026-11-11T01:18:00'), '01:18');
  assert.equal(format.localHour('x'), '--:--');
  assert.equal(format.formatAge(0), 'hace 0 s');
  assert.equal(format.formatAge(45.4), 'hace 45 s');
  assert.equal(format.formatAge(125), 'hace 2 min 5 s');
  assert.equal(format.formatAge(180), 'hace 3 min');
  assert.equal(format.formatAge(3 * 3600 + 120), 'hace 3 h 2 min');
  assert.equal(format.formatAge(-1), 'antigüedad desconocida');
  assert.equal(format.formatAge(Number.NaN), 'antigüedad desconocida');
});

const mobileFile = relative => readFile(new URL(`../../src/Mobile/${relative}`, import.meta.url), 'utf8');

test('session survives switching tabs: only the app root discards it on unmount (source check)', async () => {
  const login = await mobileFile('src/components/Authentication/PassengerLogin.tsx');
  const services = await mobileFile('src/context/AppServicesContext.tsx');
  const layout = await mobileFile('src/app/_layout.tsx');
  const loginCleanup = login.match(/return \(\) => \{([\s\S]*?)\};/)?.[1] ?? '';
  assert.doesNotMatch(loginCleanup, /discard\(\)/, 'leaving the Ingreso tab must not discard the session');
  assert.match(services, /useEffect\(\(\) => \(\) => authentication\.discard\(\), \[authentication\]\)/, 'the services provider discards the session when it unmounts');
  assert.match(layout, /<AppServicesProvider>[\s\S]*<Tabs[\s\S]*<\/AppServicesProvider>/, 'the root layout owns the provider above every tab');
});

test('tab bar sits at the bottom, above the bottom safe-area inset (source check)', async () => {
  const layout = await mobileFile('src/app/_layout.tsx');
  const tabBar = await mobileFile('src/components/ui/TabBar.tsx');
  assert.match(layout, /tabBarPosition: 'bottom'/, 'the tab bar is placed at the bottom');
  assert.match(layout, /<SafeAreaView[^>]*edges=\{\[[^\]]*'bottom'[^\]]*\]\}[^>]*>[\s\S]*<Tabs[\s\S]*<\/SafeAreaView>/, 'the bottom inset is applied around the tabs');
  assert.match(tabBar, /border-t /, 'the divider sits on the top edge of the bar');
  assert.doesNotMatch(tabBar, /border-b /, 'no divider below a bottom bar');
});

test('every bottom tab shows a lucide-react-native icon next to its label (source check)', async () => {
  const tabBar = await mobileFile('src/components/ui/TabBar.tsx');
  const manifest = JSON.parse(await mobileFile('package.json'));
  assert.ok(manifest.dependencies['lucide-react-native'], 'lucide-react-native is a direct dependency');
  assert.ok(manifest.dependencies['react-native-svg'], 'react-native-svg, the lucide peer, is a direct dependency');
  assert.match(tabBar, /from 'lucide-react-native'/, 'the tab bar draws its icons with lucide-react-native');
  for (const name of ['index', 'ingreso', 'compartir', 'ubicacion']) {
    assert.match(tabBar, new RegExp(`\\b${name}: [A-Z]\\w+`), `the ${name} tab has an icon`);
  }
});

test('sharing keeps running across tabs and stops without a collector session (source check)', async () => {
  const layout = await mobileFile('src/app/_layout.tsx');
  const route = await mobileFile('src/app/compartir.tsx');
  const sharing = await mobileFile('src/components/Location/LocationSharing.tsx');
  assert.match(layout, /name="compartir"[^>]*lazy: false/, 'the sharing screen mounts with the app and stays mounted');
  assert.doesNotMatch(route, /FocusedOnly/, 'the sharing screen must not unmount when changing tabs');
  assert.match(sharing, /if \(!allowed\) setSharing\(false\);/, 'sharing stops when there is no collector session');
});

test('both location screens list today\'s services in a FlatList that asks for the next page (source check)', async () => {
  const parts = await mobileFile('src/components/Location/LocationParts.tsx');
  assert.match(parts, /<FlatList[\s\S]*onEndReached=\{onEndReached\}/, 'ServiceChooser is a FlatList that reports the end of the list');
  for (const name of ['ServiceLocation', 'LocationSharing']) {
    const screen = await mobileFile(`src/components/Location/${name}.tsx`);
    assert.match(screen, /useServicePages\(/, `${name} pages through today's services`);
    assert.match(screen, /onEndReached=\{loadMore\}/, `${name} loads the next page at the end of the list`);
    assert.doesNotMatch(screen, /<ScrollView/, `${name} does not nest the FlatList in a ScrollView`);
  }
});

test('Ingreso and Ubicacion del servicio remount when their tab is focused again (source check)', async () => {
  for (const name of ['ingreso', 'ubicacion']) {
    assert.match(await mobileFile(`src/app/${name}.tsx`), /<FocusedOnly>/, `${name} renders only while focused`);
  }
});

test('the app starts with Expo Router (source check)', async () => {
  const manifest = JSON.parse(await mobileFile('package.json'));
  assert.equal(manifest.main, 'expo-router/entry');
  await assert.rejects(mobileFile('App.tsx'), { code: 'ENOENT' }, 'manual navigation in App.tsx is gone');
});

test('map centers on the last position with a marker only while it is current', () => {
  assert.deepEqual(format.serviceMapView(query), {
    center: { latitude: -34.19, longitude: -57.84 }, showMarker: true,
  });
  assert.deepEqual(format.serviceMapView({ ...query, desactualizada: true }), {
    center: { latitude: -34.19, longitude: -57.84 }, showMarker: false,
  });
  assert.equal(format.serviceMapView({ ...query, ultimaPosicion: null }), null);
  for (const bad of [Number.NaN, 91, -181]) {
    assert.equal(format.serviceMapView({ ...query, ultimaPosicion: { ...query.ultimaPosicion, latitud: bad, longitud: bad } }), null);
  }
});

test('map is hidden only on Android builds outside Expo Go without a Google Maps key', () => {
  assert.equal(format.mapAvailable('android', 'standalone', undefined), false);
  assert.equal(format.mapAvailable('android', 'standalone', ''), false);
  assert.equal(format.mapAvailable('android', 'standalone', '   '), false);
  assert.equal(format.mapAvailable('android', 'standalone', 'AIza-key'), true);
  assert.equal(format.mapAvailable('android', 'storeClient', undefined), true);
  assert.equal(format.mapAvailable('ios', 'standalone', undefined), true);
});
