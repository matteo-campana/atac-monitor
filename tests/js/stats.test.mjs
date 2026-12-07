// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

// Eventi d'uso per Umami: devono passare solo nomi previsti e valori brevi e generici.
// Si esegue con: node --test tests/js/*.test.mjs
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { EVENTS, sanitize, track } from '../../src/AtacMonitor/wwwroot/js/stats.js';

test('tiene solo le proprietà previste per l\'evento', () => {
  assert.deepEqual(sanitize('aggiungi-linea', { linea: '8', lat: 41.9, lon: 12.5 }), { linea: '8' });
  assert.deepEqual(sanitize('ricerca-indirizzo', { trovato: 'si', q: 'via Appia' }), { trovato: 'si' });
  assert.deepEqual(sanitize('cambio-intervallo', { intervallo: 30 }), { intervallo: 30 });
});

test('scarta eventi sconosciuti e valori che sembrano dati personali', () => {
  assert.equal(sanitize('evento-inventato', {}), null);
  assert.deepEqual(sanitize('aggiungi-linea', { linea: 'via Appia Nuova 12' }), {});
  assert.deepEqual(sanitize('scelta-fermata', { modo: 'mario@example.com' }), {});
  assert.deepEqual(sanitize('scelta-fermata', { modo: 'x'.repeat(21) }), {});
});

test('nessun evento prevede posizione, indirizzi, email, inviti o fermate', () => {
  const forbidden = /lat|lon|pos|indirizzo|address|email|invit|codice|fermata|stop|query|testo/i;
  for (const [name, props] of Object.entries(EVENTS)) {
    for (const prop of props) assert.doesNotMatch(prop, forbidden, `${name}.${prop}`);
  }
});

test('invia a Umami solo se lo script è caricato', async () => {
  const sent = [];
  globalThis.window = { umami: { track: (name, data) => { sent.push([name, data]); return Promise.resolve(); } } };
  await track('login');
  await track('aggiungi-linea', { linea: 'C2', extra: 'no' });
  await track('non-esiste');
  assert.deepEqual(sent, [['login', undefined], ['aggiungi-linea', { linea: 'C2' }]]);

  globalThis.window = {};
  await track('login'); // nessun errore senza Umami
});

test('non blocca se Umami non risponde', async () => {
  globalThis.window = { umami: { track: () => new Promise(() => {}) } };
  const start = Date.now();
  await track('login', undefined, 50);
  assert.ok(Date.now() - start < 1000);
});
