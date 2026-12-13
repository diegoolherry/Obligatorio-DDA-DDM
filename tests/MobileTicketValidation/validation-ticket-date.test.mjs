import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { stripTypeScriptTypes } from 'node:module';

async function load(relative) {
  const source = await readFile(new URL(`../../src/Mobile/src/${relative}`, import.meta.url), 'utf8');
  return { source, module: await import(`data:text/javascript;base64,${Buffer.from(stripTypeScriptTypes(source)).toString('base64')}`) };
}
const { module: format } = await load('services/TicketValidation/ticketValidationFormat.ts');
const cardSource = await readFile(new URL('../../src/Mobile/src/components/TicketValidation/ValidationResultCard.tsx', import.meta.url), 'utf8');

const chosen = { origen: 'Nueva Palmira', destino: 'Carmelo', salida: '2026-12-12T07:45:00' };
const ticket = { origenNombre: 'Nueva Palmira', destinoNombre: 'Carmelo', salida: '2026-12-13T07:45:00' };
const view = (resultado, withTicket = true) => format.describeResult(
  { resultado, ticket: withTicket ? ticket : null, usadoUtc: null }, chosen, () => undefined);

test('tramoIncorrecto shows the ticket own day, hour and route as text', () => {
  assert.equal(view('tramoIncorrecto').ticketLine, 'Ticket del 13/12 07:45 · Nueva Palmira → Carmelo');
});

test('every rejection that carries the ticket description shows the same line', () => {
  for (const resultado of ['yaUtilizado', 'vencido', 'anuladoPorDevolucion']) {
    assert.equal(view(resultado).ticketLine, 'Ticket del 13/12 07:45 · Nueva Palmira → Carmelo', resultado);
  }
});

test('no line without a ticket description or with an unreadable departure', () => {
  assert.equal(view('codigoInexistente', false).ticketLine, undefined);
  const bad = format.describeResult({ resultado: 'tramoIncorrecto', ticket: { ...ticket, salida: 'x' }, usadoUtc: null }, chosen, () => undefined);
  assert.equal(bad.ticketLine, undefined);
});

test('the line reads the local wall-clock text, never a Date conversion', () => {
  const late = format.describeResult({ resultado: 'tramoIncorrecto', ticket: { ...ticket, salida: '2026-12-13T23:50:00' }, usadoUtc: null }, chosen, () => undefined);
  assert.match(late.ticketLine, /^Ticket del 13\/12 23:50/);
});

test('the card renders the line and includes it in the accessibility label', () => {
  assert.match(cardSource, /view\.ticketLine/);
  assert.match(cardSource, /accessibilityLabel=.*view\.ticketLine \?/);
});

test('a valid ticket does not get the rejection line', () => {
  assert.equal(view('valido').ticketLine, undefined);
});
