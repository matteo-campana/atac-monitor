// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

/*
 * Eventi d'uso per Umami (facoltativo: senza lo script di Umami non fa nulla).
 * Regola: mai posizione, indirizzi, testo cercato, email, codici d'invito o id delle fermate.
 * Si inviano solo i nomi elencati qui sotto, con valori brevi e generici (numero di linea, sì/no, modalità).
 */
export const EVENTS = {
  login: [],
  registrazione: [],
  'password-dimenticata': [],
  'password-reimpostata': [],
  'cambio-profilo': [],
  'nuovo-profilo': [],
  'aggiungi-linea': ['linea'],
  'rimuovi-linea': ['linea'],
  'scelta-fermata': ['modo'], // mappa | elenco | auto
  preferita: ['azione'], // aggiungi | togli
  'partenza-indirizzo': ['modo'], // ricerca | mappa | recente | gps
  'ricerca-indirizzo': ['trovato'], // si | no
  'aggiornamento-manuale': [],
  'cambio-intervallo': ['intervallo'],
  'apri-avvisi': ['numero'],
  'nascondi-avvisi': ['numero'],
  'tocca-arrivo': ['tipo'], // live | orario
  'apri-amministrazione': [],
  'crea-invito': ['giorni', 'tipo', 'invio'], // tipo: personale | link · invio: nessuno | persona | lista
};

/** Valori ammessi: numeri e parole brevi senza spazi (es. "8", "mappa", "si"). */
const SAFE_VALUE = /^[\p{L}\p{N}._-]{1,20}$/u;

/** Tiene solo le proprietà previste per l'evento e con valori innocui. */
export function sanitize(name, data = {}) {
  const allowed = EVENTS[name];
  if (!allowed) return null;
  const clean = {};
  for (const key of allowed) {
    const value = data[key];
    if (value === undefined || value === null) continue;
    const text = String(value);
    if (SAFE_VALUE.test(text)) clean[key] = typeof value === 'number' ? value : text;
  }
  return clean;
}

/**
 * Invia un evento a Umami se le statistiche sono attive. Restituisce una promessa che si risolve
 * al più tardi dopo maxWaitMs, utile prima di cambiare pagina.
 */
export function track(name, data, maxWaitMs = 400) {
  const umami = window.umami;
  const clean = sanitize(name, data);
  if (!umami?.track || !clean) return Promise.resolve();
  let sent;
  try {
    sent = Object.keys(clean).length > 0 ? umami.track(name, clean) : umami.track(name);
  } catch {
    return Promise.resolve();
  }
  return Promise.race([Promise.resolve(sent).catch(() => {}), new Promise((r) => { setTimeout(r, maxWaitMs); })]);
}
