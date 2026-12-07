// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

import { esc } from './api.js';

/** Causa dell'avviso (enum GTFS-Realtime, come lo serializza il server). */
const CAUSES = {
  Strike: 'Sciopero', Demonstration: 'Manifestazione', Accident: 'Incidente', TechnicalProblem: 'Guasto tecnico',
  Holiday: 'Festività', Weather: 'Maltempo', Maintenance: 'Manutenzione', Construction: 'Lavori',
  PoliceActivity: 'Intervento delle forze dell\'ordine', MedicalEmergency: 'Emergenza sanitaria', SpecialEvent: 'Evento',
};
const EFFECTS = {
  NoService: 'Servizio sospeso', ReducedService: 'Servizio ridotto', SignificantDelays: 'Forti ritardi', Detour: 'Deviazione',
  AdditionalService: 'Servizio aggiuntivo', ModifiedService: 'Servizio modificato', StopMoved: 'Fermata spostata',
  AccessibilityIssue: 'Problema di accessibilità',
};
const ICONS = { Strike: '✊', Demonstration: '📢', Construction: '🚧', Maintenance: '🛠️', Weather: '🌧️', Accident: '💥' };

const STORAGE_KEY = 'dismissedAlerts';

export function causeLabel(alert) { return CAUSES[alert.cause] ?? null; }
export function effectLabel(alert) { return EFFECTS[alert.effect] ?? null; }
function icon(alert) { return ICONS[alert.cause] ?? '⚠️'; }

/** Chiave che cambia se l'avviso cambia testo: un avviso aggiornato torna visibile. */
function key(alert) { return `${alert.id}|${alert.header}`; }

function dismissed() {
  try { return new Set(JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '[]')); } catch { return new Set(); }
}

/** Nasconde gli avvisi indicati dal banner (restano nell'elenco completo). */
export function dismissAlerts(alerts) {
  const set = dismissed();
  for (const a of alerts) set.add(key(a));
  localStorage.setItem(STORAGE_KEY, JSON.stringify([...set].slice(-100)));
}

/** Avvisi non ancora chiusi dall'utente. */
export function visibleAlerts(alerts) {
  const set = dismissed();
  return (alerts ?? []).filter((a) => !set.has(key(a)));
}

/** true se un avviso riguarda proprio questa linea (gli avvisi di tutta la rete stanno nel banner). */
export function routeHasAlert(alerts, routeId) {
  return (alerts ?? []).some((a) => a.routeIds.includes(routeId));
}

const fmtDate = (iso) => new Date(iso).toLocaleString('it-IT', { weekday: 'short', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });

function when(alert) {
  if (alert.upcoming && alert.start) return `Dal ${fmtDate(alert.start)}${alert.end ? ` al ${fmtDate(alert.end)}` : ''}`;
  if (alert.end) return `Fino al ${fmtDate(alert.end)}`;
  return '';
}

function scope(alert) {
  if (alert.lines.length > 0) return `${alert.lines.length === 1 ? 'Linea' : 'Linee'} ${alert.lines.map(esc).join(', ')}`;
  if (alert.networkWide) return 'Tutta la rete';
  if (alert.stops.length > 0) return alert.stops.length === 1 ? `Fermata ${esc(alert.stops[0].name)}` : `${alert.stops.length} fermate`;
  return '';
}

/** Banner in cima agli arrivi; stringa vuota se non c'è niente da mostrare. */
export function bannerHtml(alerts) {
  const shown = visibleAlerts(alerts);
  if (shown.length === 0) return '';
  const first = shown[0];
  const prefix = first.upcoming ? '<span class="alert-tag">In arrivo</span> ' : '';
  const more = shown.length > 1 ? `<div class="alert-more">e altri ${shown.length - 1} avvisi · tocca per leggerli</div>` : '<div class="alert-more">Tocca per i dettagli</div>';
  return `
    <div class="alert-banner ${first.upcoming ? 'upcoming' : ''}" id="alert-banner" role="button" tabindex="0">
      <span class="alert-icon">${icon(first)}</span>
      <div class="alert-text">
        <div class="alert-title">${prefix}${esc(first.header)}</div>
        ${more}
      </div>
      <button class="btn icon small" type="button" id="alert-dismiss" aria-label="Nascondi gli avvisi" title="Nascondi">✕</button>
    </div>`;
}

/** Elenco completo degli avvisi in una finestra. */
export function alertsModalHtml(alerts) {
  const items = (alerts ?? []).map((a) => {
    const tags = [causeLabel(a), effectLabel(a)].filter(Boolean).map((t) => `<span class="alert-tag">${esc(t)}</span>`).join(' ');
    const meta = [scope(a), when(a)].filter(Boolean).join(' · ');
    return `
      <article class="alert-item ${a.upcoming ? 'upcoming' : ''}">
        <h3>${icon(a)} ${a.upcoming ? '<span class="alert-tag">In arrivo</span> ' : ''}${esc(a.header)}</h3>
        ${tags ? `<div class="alert-tags">${tags}</div>` : ''}
        ${meta ? `<div class="small-text muted">${meta}</div>` : ''}
        ${a.description ? `<p class="alert-description">${esc(a.description)}</p>` : ''}
        ${a.url && /^https?:\/\//.test(a.url) ? `<a href="${esc(a.url)}" target="_blank" rel="noopener">Maggiori informazioni</a>` : ''}
      </article>`;
  }).join('');
  return `
    <div class="row"><h2 class="grow">Avvisi ATAC</h2><button class="btn icon" type="button" id="alerts-close" aria-label="Chiudi">✕</button></div>
    ${items || '<p class="muted">Nessun avviso sulle tue linee.</p>'}
    <p class="small-text faint">Fonte: Roma Mobilità. Gli avvisi si aggiornano ogni 5 minuti.</p>`;
}

/** Fermate coinvolte dagli avvisi, senza doppioni, da segnare sulla mappa. */
export function alertStops(alerts) {
  const byId = new Map();
  for (const a of alerts ?? []) for (const s of a.stops) if (!byId.has(s.id)) byId.set(s.id, s);
  return [...byId.values()];
}
