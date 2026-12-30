import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

const source = await readFile(new URL('../../src/Mobile/src/services/Tickets/TicketsCache.ts', import.meta.url), 'utf8');
const { TicketsCache } = await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`);

const ticket = {
  ticketId: 'T-1', estado: 'sinUsar', servicioId: 'S-1', tramoId: 'TR-1', origenNombre: 'Origen', destinoNombre: 'Destino',
  salida: '2026-12-01T08:00:00', llegada: '2026-12-01T09:00:00', politicaAsiento: 'sinAsiento',
  numeroAsiento: null, qrOpaco: 'opaque-qr', usadoUtc: null,
};
const list = { vigentes: [ticket], anteriores: [] };
function storage(initial = null) {
  let value = initial;
  return {
    async getItem() { return value; },
    async setItem(_key, next) { value = next; },
    async removeItem() { value = null; },
    value: () => value,
  };
}

test('stores only the current ticket snapshot, schema, timestamp and public subject', async () => {
  const store = storage();
  const cache = new TicketsCache(store, () => '2026-12-06T12:00:00.000Z');
  await cache.replace('subject-1', list);
  const raw = JSON.parse(store.value());
  assert.deepEqual(Object.keys(raw).sort(), ['data', 'schemaVersion', 'subject', 'updatedAt']);
  assert.deepEqual(await cache.load('subject-1'), { data: list, updatedAt: '2026-12-06T12:00:00.000Z' });
  assert.equal(await cache.load('subject-2'), undefined);
  assert.doesNotMatch(store.value(), /token|password|email|payment|correo|contrasena/i);
});

test('a successful empty list replaces the prior snapshot', async () => {
  const store = storage();
  const cache = new TicketsCache(store, () => '2026-12-06T12:00:00.000Z');
  await cache.replace('subject-1', list);
  await cache.replace('subject-1', { vigentes: [], anteriores: [] });
  assert.deepEqual((await cache.load('subject-1')).data, { vigentes: [], anteriores: [] });
});

test('does not expose another subject or malformed, unknown-schema, or incomplete snapshots', async () => {
  const store = storage();
  const cache = new TicketsCache(store);
  await cache.replace('subject-1', list);
  assert.equal(await cache.load('subject-2'), undefined);
  const saved = JSON.parse(store.value());
  for (const invalid of [
    { ...saved, schemaVersion: 99 }, { ...saved, updatedAt: 'bad' },
    { ...saved, data: { vigentes: [ticket], anteriores: null } },
    { ...saved, data: { vigentes: [{ ...ticket, qrOpaco: '' }], anteriores: [] } },
  ]) {
    await store.setItem('', JSON.stringify(invalid));
    assert.equal(await cache.load('subject-1'), undefined);
  }
});

test('clear removes the persisted passenger cache and prevents a queued late write from restoring it', async () => {
  let finishWrite;
  const store = storage();
  const originalSet = store.setItem;
  store.setItem = async (key, value) => new Promise(resolve => {
    finishWrite = async () => { await originalSet(key, value); resolve(); };
  });
  const cache = new TicketsCache(store);
  const write = cache.replace('subject-1', list);
  const clear = cache.clear();
  if (finishWrite) await finishWrite();
  await Promise.all([write, clear]);
  assert.equal(await cache.load('subject-1'), undefined);
});

test('a same-account session change keeps its tickets, but a different account clears the old snapshot', async () => {
  const store = storage();
  const cache = new TicketsCache(store);
  await cache.replace('subject-1', list);
  await cache.clear('subject-1');
  assert.deepEqual((await cache.load('subject-1')).data, list);
  await cache.clear('subject-2');
  assert.equal(await cache.load('subject-1'), undefined);
});

test('storage errors and malformed ticket snapshots fail closed', async () => {
  const failed = { async getItem() { throw Error('storage'); }, async setItem() { throw Error('storage'); }, async removeItem() { throw Error('storage'); } };
  const cache = new TicketsCache(failed);
  assert.equal(await cache.load('subject-1'), undefined);
  assert.equal(await cache.replace('subject-1', list), false);
  assert.equal(await cache.replace('subject-1', { vigentes: [{ ...ticket, payment: 'secret' }], anteriores: [] }), false);
});

test('FIN-048: a standing ticket is cached and read back offline; caches without the field keep loading', async () => {
  const standing = { ...ticket, politicaAsiento: 'asignacionAutomatica', parado: true };
  const store = storage();
  const cache = new TicketsCache(store, () => '2026-12-06T12:00:00.000Z');
  assert.equal(await cache.replace('subject-1', { vigentes: [standing], anteriores: [] }), true);
  assert.deepEqual((await new TicketsCache(store).load('subject-1')).data.vigentes, [standing]);
  // Snapshot exactly as the installed version wrote it (no «parado» key).
  const installed = storage(JSON.stringify({ schemaVersion: 1, subject: 'subject-1', updatedAt: '2026-12-01T00:00:00.000Z', data: list }));
  assert.deepEqual((await new TicketsCache(installed).load('subject-1')).data, list);
  assert.equal(await cache.replace('subject-1', { vigentes: [{ ...ticket, parado: 'si' }], anteriores: [] }), false);
});

test('a voided ticket is cached and read back as voided, so it does not keep newer tickets out; unknown states are rejected', async () => {
  const voided = { ...ticket, ticketId: 'T-2', estado: 'anulado' };
  const standing = { ...ticket, ticketId: 'T-3', politicaAsiento: 'asignacionAutomatica', parado: true };
  const data = { vigentes: [standing], anteriores: [voided] };
  const store = storage();
  assert.equal(await new TicketsCache(store).replace('subject-1', data), true);
  assert.deepEqual((await new TicketsCache(store).load('subject-1')).data, data);
  assert.equal(await new TicketsCache(store).replace('subject-1', { vigentes: [], anteriores: [{ ...ticket, estado: 'otro' }] }), false);
});

test('an unknown ticket key invalidates the copy on save and on load', async () => {
  const data = { vigentes: [{ ...ticket, extra: 1 }], anteriores: [] };
  assert.equal(await new TicketsCache(storage()).replace('subject-1', data), false);
  const saved = storage(JSON.stringify({ schemaVersion: 1, subject: 'subject-1', updatedAt: '2026-12-01T00:00:00.000Z', data }));
  assert.equal(await new TicketsCache(saved).load('subject-1'), undefined);
});
