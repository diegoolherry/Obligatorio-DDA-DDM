import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { createRequire } from 'node:module';

// FIN-048: runs the real PurchaseFlow and PurchaseService with a minimal synchronous JSX/hooks runtime.
// Needs only the TypeScript that `npm ci` already installs in src/Mobile; without it the file is skipped.
const mobile = new URL('../../src/Mobile/', import.meta.url);
const skip = existsSync(new URL('node_modules/typescript/package.json', mobile)) ? false : 'run npm ci in src/Mobile';
const ts = skip ? undefined : createRequire(new URL('package.json', mobile))('typescript');
// A skipped render test must not pass unnoticed: it is the only one that runs the real screen.
if (skip) console.warn(`SKIPPED standing-flow.test.mjs (screen render tests): ${skip}.`);

let hooks = []; let cursor = 0; let effects = []; let alerts = [];
const react = {
  useState(initial) {
    const n = cursor++; const own = hooks;
    if (!(n in own)) own[n] = typeof initial === 'function' ? initial() : initial;
    return [own[n], next => { own[n] = typeof next === 'function' ? next(own[n]) : next; }];
  },
  useRef(current) { const n = cursor++; return hooks[n] ??= { current }; },
  useEffect(run) { const n = cursor++; if (!(n in hooks)) { hooks[n] = true; effects.push(run); } },
};
const jsx = (type, props) => (typeof type === 'function' ? type(props) : { type, props });
const stubs = {
  react, 'react/jsx-runtime': { jsx, jsxs: jsx, Fragment: 'Fragment' },
  'react-native': { View: 'View', Text: 'Text', Pressable: 'Pressable', ActivityIndicator: 'ActivityIndicator',
    Alert: { alert: (...args) => alerts.push(args) }, Linking: { openURL: async () => {} } },
};
const modules = new Map();
function load(url) {
  if (!modules.has(url.href)) {
    const exports = {}; modules.set(url.href, exports);
    const { outputText } = ts.transpileModule(readFileSync(url, 'utf8'), { compilerOptions: { module: 1, target: 99, jsx: 4 } });
    const requireFrom = name => stubs[name] ?? load(['.ts', '.tsx'].map(end => new URL(name + end, url)).find(existsSync));
    new Function('exports', 'require', outputText)(exports, requireFrom);
  }
  return modules.get(url.href);
}

const START = 'Iniciar compra'; const RETRY = 'Reintentar compra con esta selección'; const SAME = 'Reintentar la misma solicitud';
const PAY = 'Acepto el precio y continuar'; const BOX = 'Acepto viajar parado en los tramos indicados';
const holdVenceEn = '2099-01-01T00:00:00Z';
const leg = (orden, extra = {}) => ({ orden, servicioId: `SV-0${orden}`, tramoId: `TR-0${orden}`,
  origen: { id: orden, nombre: `P${orden}` }, destino: { id: orden + 1, nombre: `P${orden + 1}` },
  salida: '2099-11-18T09:00:00', llegada: '2099-11-18T09:30:00', importe: 50, politicaAsiento: 'asignacionAutomatica', ...extra });
const only = { disponibilidad: 'soloParados' };
const trip = (...tramos) => ({ salida: tramos[0].salida, llegada: tramos.at(-1).llegada, precioTotal: 100, transbordo: null, tramos });
const stand = (itinerary, ...orders) => trip(...itinerary.tramos.map(({ disponibilidad, ...item }) => (orders.includes(item.orden) ? { ...item, parado: true } : item)));
const answer = (status, body) => ({ outcome: 'response', status, body });
const needs = (...orders) => ({ outcome: 'response', status: 409,
  tramosParados: orders.map(orden => ({ orden, servicioId: `SV-0${orden}`, origenNombre: `P${orden}`, destinoNombre: `P${orden + 1}` })) });
const conflict = { outcome: 'response', status: 409, motivo: 'texto' };
const attempt = (itinerary, ...orders) => ({ intentoId: 'IC-1', holdVenceEn, itinerario: stand(itinerary, ...orders) });
const settle = async () => { for (let i = 0; i < 10; i++) await new Promise(resolve => { setImmediate(resolve); }); };

/** plans: free seats per leg, one entry per load (the last one repeats). standing: legs the created attempt stands. */
async function mount({ itinerary, plans = {}, creates = [], standing = [], pays = [], pending }) {
  hooks = []; effects = []; alerts = [];
  const sent = []; const payments = []; const events = [];
  const authentication = { getState: () => ({ authenticated: true }), async authorizedRequest({ path, body }) {
    const seats = /servicios\/(SV-0(\d))\/asientos/.exec(path);
    if (seats) {
      const queue = plans[seats[2]];
      const free = await (queue.length > 1 ? queue.shift() : queue[0]);
      if (free === null) return answer(500);
      return answer(200, { servicioId: seats[1], salidaId: 'SA-1', asientos: free.map((disponible, i) => ({ numero: i + 1, disponible })) });
    }
    if (path.endsWith('/cotizacion')) {
      const quoted = stand(itinerary, ...standing);
      return answer(200, { intentoId: 'IC-1', holdVenceEn, huellaCotizacion: 'a'.repeat(64), cambioPrecio: false, cotizacionActual: quoted, cotizacionOriginal: quoted });
    }
    if (path.endsWith('/pagos')) { payments.push(body); return pays.shift() ?? { outcome: 'network' }; }
    if (path.endsWith('/cancelacion')) return { outcome: 'response', status: 204 };
    sent.push(JSON.stringify(body));
    return creates.shift();
  } };
  const { PurchaseFlow } = load(new URL('src/components/Purchase/PurchaseFlow.tsx', mobile));
  const { PurchaseService } = load(new URL('src/services/Purchase/PurchaseService.ts', mobile));
  const props = { itinerary, authentication, service: new PurchaseService(authentication), pending,
    onClose() {}, onFinalize() {}, onDiscard: () => events.push('discard'), onCancel: () => events.push('cancel') };
  const render = () => { cursor = 0; const tree = PurchaseFlow(props); effects.splice(0).forEach(run => run()); return tree; };
  const walk = node => (Array.isArray(node) ? node.flatMap(walk) : node?.props ? [node, ...walk(node.props.children)] : []);
  const text = node => (Array.isArray(node) ? node.map(text).join('') : node?.props ? `${text(node.props.children)}\n` : typeof node === 'string' || typeof node === 'number' ? `${node}` : '');
  const find = label => walk(render()).find(node => node.type === 'Pressable' && node.props.accessibilityLabel === label);
  render(); await settle();
  return { payments, events, sent, bodies: () => sent.map(item => JSON.parse(item)), text: () => text(render()),
    enabled: label => { const node = find(label); return node !== undefined && !node.props.disabled; },
    checked: () => find(BOX)?.props.accessibilityState.checked,
    /** force: calls the handler even when the control is disabled (a tap that arrives late). */
    /** nth: which control with that label, in screen order (one seat map per leg). */
    async press(label, { times = 1, force = false, nth = 0 } = {}) {
      const node = walk(render()).filter(item => item.type === 'Pressable' && item.props.accessibilityLabel === label)[nth];
      assert.ok(node && (force || !node.props.disabled), `«${label}» is not available`);
      for (let i = 0; i < times; i++) node.props.onPress();
      await settle();
    } };
}

test('S3: starts unchecked; nothing is sent until the box is checked, and a double tap sends one accepted create', { skip }, async () => {
  const itinerary = trip(leg(1, only));
  const flow = await mount({ itinerary, plans: { 1: [[false]] }, creates: [answer(201, attempt(itinerary, 1))], standing: [1] });
  assert.equal(flow.checked(), false);
  await flow.press(START, { force: true });
  assert.equal(flow.sent.length, 0);
  await flow.press(BOX); await flow.press(START, { times: 2 });
  assert.deepEqual(flow.bodies().map(body => body.aceptaParados), [true]);
  assert.match(flow.text(), /Va parado/);
  assert.equal(flow.enabled(PAY), true, 'an accepted leg is not asked twice');
});

test('S6: a seated purchase never carries aceptaParados nor asks anything', { skip }, async () => {
  const itinerary = trip(leg(1), leg(2));
  const flow = await mount({ itinerary, plans: { 1: [[true]], 2: [[true]] }, creates: [answer(201, attempt(itinerary))] });
  assert.equal(flow.checked(), undefined);
  await flow.press(START);
  assert.deepEqual(Object.keys(flow.bodies()[0]), ['claveCreacion', 'tramos']);
  assert.equal(flow.checked(), undefined);
  assert.equal(flow.enabled(PAY), true);
});

test('S3, S9: the API rejection asks for its legs and the accepted create uses a new key', { skip }, async () => {
  const itinerary = trip(leg(1));
  const flow = await mount({ itinerary, plans: { 1: [[true], [false]] }, creates: [needs(1), answer(201, attempt(itinerary, 1))], standing: [1] });
  await flow.press(START);
  assert.equal(flow.checked(), false);
  assert.equal(flow.enabled(START), false);
  await flow.press(BOX); await flow.press(START);
  const [first, second] = flow.bodies();
  assert.deepEqual([first.aceptaParados, second.aceptaParados], [undefined, true]);
  assert.notEqual(first.claveCreacion, second.claveCreacion);
});

test('S3: retrying an ambiguous accepted create repeats the same bytes; a later rejection asks again', { skip }, async () => {
  const itinerary = trip(leg(1, only));
  const flow = await mount({ itinerary, plans: { 1: [[false]] }, creates: [{ outcome: 'network' }, needs(1)] });
  await flow.press(BOX); await flow.press(START); await flow.press(SAME);
  assert.equal(flow.sent[0], flow.sent[1]);
  assert.equal(flow.checked(), false);
  assert.equal(flow.enabled(START), false);
});

test('S9: a full map or an accepted leg without room ends in «No quedan lugares», with no other start', { skip }, async () => {
  for (const extra of [{}, only]) {
    const flow = await mount({ itinerary: trip(leg(1, extra)), plans: { 1: [[false]] }, creates: [conflict] });
    if (extra === only) await flow.press(BOX);
    await flow.press(START);
    assert.match(flow.text(), /No quedan lugares en este viaje/);
    assert.equal(flow.enabled(START) || flow.enabled(RETRY), false);
    assert.equal(flow.checked(), undefined);
  }
});

test('S3: a leg the API stood without being announced is asked before paying and can be cancelled', { skip }, async () => {
  const itinerary = trip(leg(1, only), leg(2));
  const flow = await mount({ itinerary, plans: { 1: [[false]], 2: [[true]] }, creates: [answer(201, attempt(itinerary, 1, 2))], standing: [1, 2] });
  await flow.press(BOX); await flow.press(START);
  assert.equal(flow.checked(), false);
  assert.match(flow.text(), /Tramo 2: No quedan asientos de P2 a P3/);
  assert.doesNotMatch(flow.text(), /Tramo 1: No quedan asientos/);
  assert.equal(flow.enabled(PAY), false);
  assert.equal(flow.enabled('Cancelar compra'), true);
  await flow.press(BOX); await flow.press(PAY);
  assert.equal(flow.payments.length, 1);
});

test('S3: a resumed attempt without a payment asks for its standing legs before paying', { skip }, async () => {
  const itinerary = stand(trip(leg(1), leg(2)), 1, 2);
  const flow = await mount({ itinerary, standing: [1, 2], pending: { intento: attempt(itinerary, 1, 2), pago: null } });
  assert.equal(flow.checked(), false);
  assert.equal(flow.enabled(PAY), false);
  await flow.press(BOX);
  assert.equal(flow.enabled(PAY), true);
});

test('S3: losing a chosen seat drops an earlier acceptance', { skip }, async () => {
  const flow = await mount({ itinerary: trip(leg(1)), plans: { 1: [[true], [true], [false]] }, creates: [needs(1), conflict] });
  await flow.press(START); await flow.press(BOX);
  await flow.press('Asiento 1, disponible'); await flow.press(START);
  assert.equal(flow.bodies()[1].aceptaParados, undefined);
  assert.equal(flow.checked(), false);
  assert.equal(flow.enabled(RETRY), false);
});

test('S3, S9: an accepted create without room ends the purchase', { skip }, async () => {
  const lost = await mount({ itinerary: trip(leg(1)), plans: { 1: [[true]] }, creates: [needs(1), conflict] });
  await lost.press(START); await lost.press(BOX); await lost.press(START);
  assert.match(lost.text(), /No quedan lugares en este viaje/);
  assert.equal(lost.enabled(RETRY), false);
});

test('S3: a box checked while the maps load is unchecked if a seat turns out to be free', { skip }, async () => {
  let arrive;
  const late = new Promise(resolve => { arrive = () => resolve([true]); });
  const flow = await mount({ itinerary: trip(leg(1, only), leg(2, only)), plans: { 1: [[false]], 2: [late] } });
  await flow.press(BOX);
  assert.equal(flow.checked(), true);
  arrive(); await settle();
  assert.doesNotMatch(flow.text(), /Tramo 2: No quedan asientos de/);
  assert.equal(flow.checked(), false);
  assert.equal(flow.enabled(START), false);
});

test('S3: two rejections naming different legs need two acceptances', { skip }, async () => {
  const flow = await mount({ itinerary: trip(leg(1), leg(2)), plans: { 1: [[true]], 2: [[true]] }, creates: [needs(1), needs(2)] });
  await flow.press(START); await flow.press(BOX); await flow.press(START);
  assert.match(flow.text(), /Tramo 2: No quedan asientos de P2 a P3/);
  assert.equal(flow.checked(), false);
  assert.equal(flow.enabled(START), false);
});

const BACK = 'Volver a los resultados';
const started = { pagoId: 'PG-1', intentoId: 'IC-1', estado: 'rechazado', importe: 100, moneda: 'UYU', checkoutUrl: null, holdVenceEn };

test('S3: a resumed attempt with its payment already started is not asked again', { skip }, async () => {
  const itinerary = stand(trip(leg(1)), 1);
  const flow = await mount({ itinerary, standing: [1], pending: { intento: attempt(itinerary, 1), pago: started } });
  assert.equal(flow.checked(), undefined);
  assert.match(flow.text(), /Va parado/);
});

test('S3: whoever does not want to stand can go back to the results while nothing is reserved', { skip }, async () => {
  const flow = await mount({ itinerary: trip(leg(1, only)), plans: { 1: [[false]] } });
  await flow.press(BACK);
  assert.deepEqual(flow.events, ['discard']);
  const rejected = await mount({ itinerary: trip(leg(1)), plans: { 1: [[true]] }, creates: [needs(1)] });
  assert.equal(rejected.enabled(BACK), false, 'a seated purchase shows no extra way back');
  await rejected.press(START);
  assert.equal(rejected.enabled(BACK), true);
});

test('S3: the way back is also in the seat conflict of a standing or full purchase, not of a seated one', { skip }, async () => {
  const full = await mount({ itinerary: trip(leg(1)), plans: { 1: [[true], [false]] }, creates: [conflict] });
  await full.press(START);
  assert.equal(full.enabled(BACK), true);
  const seated = await mount({ itinerary: trip(leg(1)), plans: { 1: [[true]] }, creates: [conflict] });
  await seated.press(START);
  assert.match(seated.text(), /La disponibilidad cambió/);
  assert.equal(seated.enabled(BACK), false);
  const attempted = await mount({ itinerary: trip(leg(1, only)), plans: { 1: [[false]] }, creates: [answer(201, attempt(trip(leg(1)), 1))], standing: [1] });
  await attempted.press(BOX); await attempted.press(START);
  assert.equal(attempted.enabled(BACK), false, 'with an attempt the way out is cancelling it');
});

test('S9: a seat conflict also names the leg without seats instead of blaming only the chosen seat', { skip }, async () => {
  const flow = await mount({ itinerary: trip(leg(1), leg(2)), plans: { 1: [[false]], 2: [[true]] }, creates: [conflict] });
  await flow.press('Asiento 1, disponible'); await flow.press(START);
  assert.match(flow.text(), /No quedan asientos en el tramo 1 \(P1 a P2\)\./);
  assert.doesNotMatch(flow.text(), /No quedan asientos en el tramo 2|No quedan lugares/);
});

test('S3: paying is refused while the late acceptance is missing, and a double tap pays once', { skip }, async () => {
  const itinerary = stand(trip(leg(1)), 1);
  const flow = await mount({ itinerary, standing: [1], pending: { intento: attempt(itinerary, 1), pago: null } });
  await flow.press(PAY, { force: true });
  assert.equal(flow.payments.length, 0);
  await flow.press(BOX); await flow.press(PAY, { times: 2 });
  assert.equal(flow.payments.length, 1);
});

test('S9: after an ordinary conflict a freed seat wins over an earlier standing rejection', { skip }, async () => {
  const itinerary = trip(leg(1));
  const flow = await mount({ itinerary, plans: { 1: [[true, false], [false, true], [true, false]] },
    creates: [needs(1), conflict, needs(1), answer(201, attempt(itinerary, 1))], standing: [1] });
  await flow.press(START); await flow.press(BOX);
  await flow.press('Asiento 2, disponible'); await flow.press(START);
  assert.doesNotMatch(flow.text(), /se viaja parado/);
  await flow.press('Confirmar asignación automática'); await flow.press(RETRY);
  assert.equal(flow.bodies()[2].aceptaParados, undefined);
  // The API is still authoritative: a new rejection asks again, even with a free seat in the map.
  assert.equal(flow.checked(), false);
  assert.equal(flow.enabled(START), false);
  await flow.press(BOX); await flow.press(START);
  assert.equal(flow.bodies()[3].aceptaParados, true);
});

test('S3: retrying a rejected payment of a resumed attempt asks for every standing leg before the new payment', { skip }, async () => {
  const itinerary = stand(trip(leg(1)), 1);
  const flow = await mount({ itinerary, standing: [1], pending: { intento: attempt(itinerary, 1), pago: started } });
  await flow.press('Revisar cotización para reintentar');
  assert.match(flow.text(), /Tramo 1: No quedan asientos de P1 a P2/);
  assert.equal(flow.checked(), false);
  assert.equal(flow.enabled(PAY), false);
  await flow.press(PAY, { force: true });
  assert.equal(flow.payments.length, 0);
  await flow.press(BOX); await flow.press(PAY);
  assert.equal(flow.payments.length, 1);
});

test('S3: a price change keeps the consent for the same legs only, and paying works again', { skip }, async () => {
  const itinerary = trip(leg(1), leg(2));
  const standing = [1];
  const flow = await mount({ itinerary, standing, pays: [conflict, conflict],
    pending: { intento: attempt(itinerary, 1), pago: null } });
  await flow.press(BOX); await flow.press(PAY);
  assert.equal(flow.checked(), true);
  standing.push(2);
  await flow.press(PAY);
  assert.equal(flow.payments.length, 2);
  assert.equal(flow.checked(), false, 'another set of standing legs has to be accepted');
  assert.equal(flow.enabled(PAY), false);
});

test('S9: the notice stays when the map cannot be reloaded after an ordinary conflict', { skip }, async () => {
  const flow = await mount({ itinerary: trip(leg(1), leg(2)), plans: { 1: [[true], [true], null], 2: [[true]] }, creates: [needs(1), conflict] });
  await flow.press(START); await flow.press(BOX);
  // A chosen seat on leg 2 keeps the purchase open after the ordinary conflict.
  await flow.press('Asiento 1, disponible', { nth: 1 }); await flow.press(START);
  assert.match(flow.text(), /Tramo 1: No quedan asientos de P1 a P2: se viaja parado/);
  assert.equal(flow.checked(), false);
});

test('S9: a later error does not bring back a rejection that the reloaded map outdated', { skip }, async () => {
  const flow = await mount({ itinerary: trip(leg(1)), plans: { 1: [[true]] },
    creates: [needs(1), conflict, { outcome: 'response', status: 400 }] });
  await flow.press(START); await flow.press(BOX);
  await flow.press('Asiento 1, disponible'); await flow.press(START);
  await flow.press('Confirmar asignación automática'); await flow.press(RETRY);
  assert.doesNotMatch(flow.text(), /se viaja parado/);
  assert.equal(flow.checked(), undefined);
});
