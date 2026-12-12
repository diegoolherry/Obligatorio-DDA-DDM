import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

// FIN-035: the global offline notice is compact, can be dismissed with a cross, and leaves a minimal indicator.
const source = await readFile(new URL('../../src/Mobile/src/components/ui/connectivityNotice.ts', import.meta.url), 'utf8');
const { nextNotice } = await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`);
const screen = await readFile(new URL('../../src/Mobile/src/components/ui/ConnectivityStatus.tsx', import.meta.url), 'utf8');

test('offline → dismissed → indicator → reconnection → a new outage shows the full notice again', () => {
  let notice = 'hidden';
  notice = nextNotice(notice, 'offline');
  assert.equal(notice, 'full');
  notice = nextNotice(notice, 'dismiss');
  assert.equal(notice, 'indicator');
  notice = nextNotice(notice, 'offline');
  assert.equal(notice, 'indicator', 'a repeated offline event of the same outage keeps it dismissed');
  notice = nextNotice(notice, 'online');
  assert.equal(notice, 'hidden');
  notice = nextNotice(notice, 'offline');
  assert.equal(notice, 'full');
});

test('dismissing or going online while connected keeps it hidden', () => {
  assert.equal(nextNotice('hidden', 'dismiss'), 'hidden');
  assert.equal(nextNotice('hidden', 'online'), 'hidden');
  assert.equal(nextNotice('full', 'online'), 'hidden');
  assert.equal(nextNotice('full', 'offline'), 'full');
});

test('the notice is compact, has an accessible 48 dp close cross, and the indicator says «Sin conexión» in text', () => {
  assert.doesNotMatch(screen, /<Banner/, 'the full-width banner is replaced');
  assert.match(screen, /self-end/);
  assert.match(screen, /max-w-/);
  assert.match(screen, /accessibilityLabel="Cerrar aviso de sin conexión"/);
  assert.match(screen, /className="min-h-12 min-w-12 /);
  assert.match(screen, /notice === 'indicator'/);
  assert.match(screen, /accessibilityLiveRegion="polite"/);
  assert.equal((screen.match(/Sin conexión/g) ?? []).length >= 2, true, 'both the notice and the indicator say it in words');
  assert.match(screen, /nextNotice\(current, offline \? 'offline' : 'online'\)/);
  assert.match(screen, /nextNotice\(current, 'dismiss'\)/);
});
