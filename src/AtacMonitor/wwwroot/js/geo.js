// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

// Calcoli fatti solo sul telefono: la posizione dell'utente non viene mai inviata al server.

const EARTH_RADIUS = 6371000;
/** Velocità a piedi: 4,8 km/h. */
const WALK_SPEED = 4.8 / 3.6;
/** Le strade non sono in linea d'aria: +30% di percorso. */
const DETOUR = 1.3;
/** Margine per arrivare in fermata prima del bus. */
const SAFETY_SECONDS = 30;

export function distance(a, b) {
  const toRad = Math.PI / 180;
  const dLat = (b.lat - a.lat) * toRad;
  const dLon = (b.lon - a.lon) * toRad;
  const h = Math.sin(dLat / 2) ** 2 + Math.cos(a.lat * toRad) * Math.cos(b.lat * toRad) * Math.sin(dLon / 2) ** 2;
  return 2 * EARTH_RADIUS * Math.asin(Math.min(1, Math.sqrt(h)));
}

export function walkSeconds(meters) {
  return (meters * DETOUR) / WALK_SPEED;
}

export function nearest(position, stops) {
  let best = null;
  let bestDist = Infinity;
  for (const s of stops) {
    const d = distance(position, s);
    if (d < bestDist) { best = s; bestDist = d; }
  }
  return best ? { stop: best, meters: bestDist } : null;
}

export function fmtDistance(meters) {
  if (meters < 1000) return `${Math.max(10, Math.round(meters / 10) * 10)} m`;
  return `${(meters / 1000).toFixed(1).replace('.', ',')} km`;
}

export function fmtMinutes(seconds) {
  return Math.max(0, Math.round(seconds / 60));
}

/**
 * Consiglio su quando uscire. Usa la stima più ottimistica dell'arrivo (il bus potrebbe essere in anticipo),
 * quindi "esci tra" è prudente.
 */
export function leaveAdvice(arrival, walkSec) {
  const slack = arrival.lowSec - walkSec - SAFETY_SECONDS;
  if (slack >= 60) return { cls: 'ok', text: `Esci tra ${Math.floor(slack / 60)} min` };
  if (slack >= 0) return { cls: 'now', text: 'Esci ora' };
  // Correndo (circa il doppio della velocità) si arriva prima della stima centrale?
  if (arrival.etaSec - walkSec * 0.55 >= 0) return { cls: 'now', text: 'Di corsa!' };
  return { cls: 'late', text: 'Non fai in tempo' };
}
