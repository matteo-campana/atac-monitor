// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

import { aboutHtml, api, esc, loadAnalytics } from './api.js';
import { MapView } from './map.js';
import { distance, fmtDistance, fmtMinutes, leaveAdvice, nearest, walkSeconds } from './geo.js';
import { track } from './stats.js';
import { alertsModalHtml, alertStops, bannerHtml, dismissAlerts, routeHasAlert, visibleAlerts } from './alerts.js';

// Stessi colori delle classi .c0…c11 in app.css.
const PALETTE = ['#c62828', '#1565c0', '#2e7d32', '#ef6c00', '#6a1b9a', '#00838f', '#ad1457', '#4e342e', '#283593', '#558b2f', '#d84315', '#37474f'];
const INTERVALS = [{ value: 30, label: '30 s' }, { value: 60, label: '1 min' }, { value: 0, label: 'Manuale' }];
/** Oltre questa distanza la fermata non è "a piedi" e non si mostrano i consigli su quando uscire. */
const MAX_WALK_METERS = 2500;
/** Oltre questa imprecisione del GPS (metri) si suggerisce di inserire l'indirizzo di partenza. */
const WEAK_GPS_METERS = 100;
const MAX_RECENT_PLACES = 6;

const $ = (id) => document.getElementById(id);

const state = {
  me: null,
  profiles: [],
  profileId: null,
  mapData: null,
  live: null,
  liveAt: 0,
  loading: false,
  error: null,
  interval: Number(localStorage.getItem('interval') ?? 30),
  userPos: null, // posizione GPS
  start: null, // partenza scelta a mano: { lat, lon, label } (sostituisce il GPS)
  pickingStart: false,
  recentPlaces: JSON.parse(localStorage.getItem('recentPlaces') ?? '[]'),
  geoError: null,
  geoWatch: null,
  target: null, // { stop, mode: 'auto' | 'manual' }
  clientId: sessionStorage.getItem('clientId') ?? Math.random().toString(36).slice(2, 10),
  colors: new Map(),
};
sessionStorage.setItem('clientId', state.clientId);
if (!INTERVALS.some((i) => i.value === state.interval)) state.interval = 30;

const mapView = new MapView($('map'), {
  colorClass: (routeId) => (state.colors.has(routeId) ? `c${state.colors.get(routeId)}` : 'muted'),
  colorHex: (routeId) => PALETTE[state.colors.get(routeId) ?? 11],
  isFollowed: (routeId) => !!currentProfile()?.lines.some((l) => l.id === routeId),
  isFavorite: (stopId) => !!currentProfile()?.stops.some((s) => s.id === stopId),
  followLine: (routeId) => followLine(routeId),
  toggleFavorite: (stop) => toggleFavorite(stop),
  selectStop: (stop) => { track('scelta-fermata', { modo: 'mappa' }); selectStop(stop, 'manual'); },
  isPickingStart: () => state.pickingStart,
  pickStartAt: (lat, lon) => pickStartAt(lat, lon),
  moveStart: (lat, lon) => pickStartAt(lat, lon, { keepView: true }),
  showAlerts: () => openAlerts(),
});

/** Punto da cui si parte: l'indirizzo scelto, altrimenti la posizione GPS. */
function origin() {
  return state.start ?? state.userPos;
}

// ======================= Avvio =======================

async function init() {
  try {
    state.me = await api('/api/auth/me');
  } catch {
    return; // reindirizzato al login
  }
  bindUi();
  aboutHtml().then((html) => { state.about = html; });
  loadAnalytics();
  startGeolocation();
  await loadProfiles();
  setInterval(tick, 1000);
}

async function loadProfiles(selectId) {
  try {
    state.profiles = await api('/api/profiles/');
  } catch (err) {
    if (err.data?.loading) {
      renderMessage('Sto scaricando i dati ATAC (linee, fermate e orari). Ci vuole circa un minuto al primo avvio…');
      setTimeout(() => loadProfiles(selectId), 5000);
      return;
    }
    renderMessage(err.message);
    return;
  }
  if (state.profiles.length === 0) {
    state.profiles = [await api('/api/profiles/', { method: 'POST', body: { name: 'Il mio profilo' } })];
  }
  const saved = Number(selectId ?? localStorage.getItem('profileId'));
  const profile = state.profiles.find((p) => p.id === saved) ?? state.profiles[0];
  renderProfileSelect();
  await switchProfile(profile.id, { fit: true });
}

function currentProfile() {
  return state.profiles.find((p) => p.id === state.profileId) ?? null;
}

async function switchProfile(id, { fit = false } = {}) {
  state.profileId = id;
  localStorage.setItem('profileId', String(id));
  $('profile-select').value = String(id);
  const profile = currentProfile();

  // Colori stabili: ordine delle linee nel profilo.
  state.colors = new Map(profile.lines.map((l, i) => [l.id, i % PALETTE.length]));
  state.live = null;
  state.mapData = await api(`/api/profiles/${id}/map`);
  mapView.setProfileMap(state.mapData);
  mapView.setFavorites(profile.stops);
  mapView.setVehicles([]);

  // Partenza salvata per questo profilo (es. "Casa → Lavoro" parte sempre da casa).
  state.start = JSON.parse(localStorage.getItem(`start:${id}`) ?? 'null');
  mapView.setStart(state.start);

  // Fermata: quella scelta a mano per questo profilo, altrimenti la più vicina.
  const saved = JSON.parse(localStorage.getItem(`target:${id}`) ?? 'null');
  const savedStop = saved && (state.mapData.stops.find((s) => s.id === saved.id) ?? saved);
  state.target = savedStop ? { stop: savedStop, mode: 'manual' } : null;
  resolveAutoTarget();

  if (fit) {
    if (state.target?.mode === 'manual') mapView.flyTo(state.target.stop.lat, state.target.stop.lon, 15);
    else if (origin()) mapView.flyTo(origin().lat, origin().lon, 15);
    else mapView.fitRoutes();
  }
  render();
  await refresh(true);
}

// ======================= Fermata di riferimento =======================

/** In modalità automatica sceglie la fermata più vicina tra quelle delle linee seguite (e le preferite). */
function resolveAutoTarget() {
  if (state.target?.mode === 'manual') {
    mapView.setTarget(state.target.stop);
    return false;
  }
  const stops = state.mapData?.stops ?? [];
  let next = null;
  if (origin() && stops.length > 0) {
    next = nearest(origin(), stops)?.stop ?? null;
  } else if (currentProfile()?.stops.length) {
    next = currentProfile().stops[0];
  }
  const changed = next?.id !== state.target?.stop?.id;
  state.target = next ? { stop: next, mode: 'auto' } : null;
  mapView.setTarget(next);
  return changed;
}

function selectStop(stop, mode) {
  if (mode === 'manual') {
    localStorage.setItem(`target:${state.profileId}`, JSON.stringify({ id: stop.id, name: stop.name, code: stop.code, lat: stop.lat, lon: stop.lon }));
    state.target = { stop, mode };
    mapView.setTarget(stop);
  } else {
    localStorage.removeItem(`target:${state.profileId}`);
    state.target = null;
    resolveAutoTarget();
  }
  state.live = null;
  render();
  refresh(true);
}

// ======================= Geolocalizzazione =======================

function startGeolocation() {
  if (!('geolocation' in navigator)) {
    state.geoError = 'Il browser non supporta la geolocalizzazione.';
    return;
  }
  if (state.geoWatch !== null) navigator.geolocation.clearWatch(state.geoWatch);
  state.geoWatch = navigator.geolocation.watchPosition(
    (pos) => {
      const first = !state.userPos;
      const moved = state.userPos ? distance(state.userPos, { lat: pos.coords.latitude, lon: pos.coords.longitude }) : Infinity;
      state.userPos = { lat: pos.coords.latitude, lon: pos.coords.longitude, accuracy: pos.coords.accuracy };
      state.geoError = null;
      mapView.setUser(state.userPos);
      if (first && !state.start && state.target?.mode !== 'manual') mapView.flyTo(state.userPos.lat, state.userPos.lon, 15);
      if (!state.start && moved > 25 && state.mapData && resolveAutoTarget()) {
        state.live = null;
        refresh(true);
      }
      render();
    },
    (err) => {
      state.geoError = err.code === err.PERMISSION_DENIED
        ? 'Posizione non autorizzata: scegli una fermata dalla mappa o abilita la posizione nelle impostazioni del browser.'
        : 'Posizione non disponibile al momento.';
      render();
    },
    { enableHighAccuracy: true, maximumAge: 10000, timeout: 20000 },
  );
}

// ======================= Aggiornamento dati =======================

let inflight = null;

async function refresh(force = false) {
  if (!state.profileId) return;
  if (inflight) return inflight;
  const params = new URLSearchParams({ interval: String(state.interval), client: state.clientId });
  if (state.target) params.set('stop', state.target.stop.id);
  if (force) params.set('refresh', 'true');
  const profileId = state.profileId;

  state.loading = true;
  renderRefreshButton();
  inflight = api(`/api/profiles/${profileId}/live?${params}`)
    .then((live) => {
      if (profileId !== state.profileId) return;
      state.live = live;
      state.liveAt = Date.now();
      state.error = null;
      mapView.setVehicles(live.vehicles);
      mapView.setAlertStops(alertStops(live.alerts));
    })
    .catch((err) => {
      state.error = err.message;
      state.liveAt = Date.now(); // evita di riprovare a raffica
    })
    .finally(() => {
      state.loading = false;
      inflight = null;
      render();
    });
  return inflight;
}

function tick() {
  if (document.hidden) return;
  if (state.interval > 0 && !state.loading && Date.now() - state.liveAt >= state.interval * 1000) refresh();
  renderRefreshButton();
  renderStatusLine();
}

document.addEventListener('visibilitychange', () => {
  // Tornando sull'app i dati possono essere vecchi: aggiorna subito.
  if (!document.hidden && state.profileId && Date.now() - state.liveAt > 15000) refresh(true);
});

// ======================= Profili, linee, preferite =======================

async function reloadProfiles() {
  state.profiles = await api('/api/profiles/');
  renderProfileSelect();
}

async function followLine(routeId) {
  try {
    await api(`/api/profiles/${state.profileId}/lines`, { method: 'POST', body: { id: routeId } });
    await reloadProfiles();
    track('aggiungi-linea', { linea: currentProfile()?.lines.find((l) => l.id === routeId)?.line });
    await switchProfile(state.profileId);
    toast('Linea aggiunta al profilo');
    if (!$('drawer').hidden) renderDrawer();
  } catch (err) {
    toast(err.message);
  }
}

async function unfollowLine(routeId) {
  track('rimuovi-linea', { linea: currentProfile()?.lines.find((l) => l.id === routeId)?.line });
  await api(`/api/profiles/${state.profileId}/lines/${encodeURIComponent(routeId)}`, { method: 'DELETE' });
  await reloadProfiles();
  await switchProfile(state.profileId);
  renderDrawer();
}

async function toggleFavorite(stop) {
  const fav = currentProfile().stops.some((s) => s.id === stop.id);
  try {
    if (fav) await api(`/api/profiles/${state.profileId}/stops/${encodeURIComponent(stop.id)}`, { method: 'DELETE' });
    else await api(`/api/profiles/${state.profileId}/stops`, { method: 'POST', body: { id: stop.id } });
    await reloadProfiles();
    mapView.setFavorites(currentProfile().stops);
    toast(fav ? 'Tolta dai preferiti' : 'Aggiunta ai preferiti');
    track('preferita', { azione: fav ? 'togli' : 'aggiungi' });
    render();
    if (!$('drawer').hidden) renderDrawer();
  } catch (err) {
    toast(err.message);
  }
}

// ======================= Interfaccia: pannello arrivi =======================

function badge(route, small = false) {
  const kind = route.kind === 'tram' ? 'tram' : '';
  const color = state.colors.has(route.routeId ?? route.id) ? `c${state.colors.get(route.routeId ?? route.id)}` : 'muted';
  return `<span class="line-badge ${small ? 'small' : ''} ${kind} ${color}">${esc(route.line)}</span>`;
}

function renderMessage(text) {
  $('sheet-head').innerHTML = '';
  $('sheet-body').innerHTML = `<div class="empty">${esc(text)}</div>`;
}

function render() {
  renderSheetHead();
  renderSheetBody();
  renderRefreshButton();
}

function renderSheetHead() {
  const head = $('sheet-head');
  const profile = currentProfile();
  if (!profile) { head.innerHTML = ''; return; }
  const target = state.target;
  if (!target) {
    head.innerHTML = `${originRow()}
      <div class="stop-head"><div class="stop-info">
        <div class="stop-mode">Fermata</div>
        <div class="stop-name">Nessuna fermata</div>
        <div class="stop-meta">Inserisci da dove parti oppure tocca una fermata sulla mappa.</div>
      </div></div>`;
    $('origin-btn').addEventListener('click', openOriginPicker);
    return;
  }
  const stop = target.stop;
  const meta = [`n. ${esc(stop.code)}`];
  if (origin()) {
    const m = distance(origin(), stop);
    meta.push(fmtDistance(m));
    if (m <= MAX_WALK_METERS) meta.push(`🚶 ${Math.max(1, fmtMinutes(walkSeconds(m)))} min`);
  }
  const isFav = profile.stops.some((s) => s.id === stop.id);
  head.innerHTML = `${originRow()}
    <div class="stop-head">
      <div class="stop-info">
        <div class="stop-mode">${target.mode === 'auto' ? 'Fermata più vicina' : 'Fermata scelta'}</div>
        <div class="stop-name" title="${esc(stop.name)}">${esc(stop.name)}</div>
        <div class="stop-meta">${meta.join(' · ')}</div>
      </div>
      <button class="btn icon" type="button" id="fav-btn" title="${isFav ? 'Togli dai preferiti' : 'Aggiungi ai preferiti'}">${isFav ? '★' : '☆'}</button>
      ${target.mode === 'manual' ? '<button class="btn small" type="button" id="auto-btn" title="Torna alla fermata più vicina">📍 Auto</button>' : ''}
    </div>`;
  $('origin-btn').addEventListener('click', openOriginPicker);
  $('fav-btn').addEventListener('click', () => toggleFavorite(stop));
  $('auto-btn')?.addEventListener('click', () => { track('scelta-fermata', { modo: 'auto' }); selectStop(null, 'auto'); });
  head.querySelector('.stop-info').addEventListener('click', () => mapView.flyTo(stop.lat, stop.lon, 16));
}

function renderSheetBody() {
  const body = $('sheet-body');
  const profile = currentProfile();
  if (!profile) return;

  if (profile.lines.length === 0) {
    body.innerHTML = `
      <div class="empty">
        Questo profilo non segue ancora nessuna linea.<br><br>
        <button class="btn primary" type="button" id="add-line-btn">＋ Aggiungi una linea</button><br><br>
        <span class="small-text">Puoi anche ingrandire la mappa, toccare una fermata e scegliere le linee da lì.</span>
      </div>`;
    $('add-line-btn').addEventListener('click', () => openDrawer('lines'));
    return;
  }
  if (!state.target) {
    body.innerHTML = `${bannerHtml(state.live?.alerts)}<div class="empty">Tocca una fermata sulla mappa (ingrandisci per vederle tutte) oppure attiva la posizione per usare la più vicina.</div>`;
    bindAlertBanner();
    return;
  }

  const live = state.live;
  if (!live) {
    body.innerHTML = `<div class="empty">${state.error ? esc(state.error) : 'Carico i bus…'}</div>`;
    return;
  }

  const walk = origin() ? distance(origin(), state.target.stop) : null;
  const walkSec = walk !== null && walk <= MAX_WALK_METERS ? walkSeconds(walk) : null;
  const elapsed = (Date.now() - state.liveAt) / 1000; // i secondi passati dall'ultimo aggiornamento

  let html = bannerHtml(live.alerts);
  const servedHere = state.mapData.routes.filter((r) => r.directions.some((d) => d.stops.some((s) => s.id === state.target.stop.id)));
  if (live.arrivals.length === 0) {
    html += `<div class="empty">${servedHere.length === 0 && live.passed.length === 0
      ? 'Nessuna delle linee seguite passa da questa fermata.'
      : 'Nessun arrivo previsto nei prossimi 90 minuti.'}</div>`;
  } else {
    html += '<div class="section-title">In arrivo</div>';
    for (const [i, a] of live.arrivals.entries()) {
      const eta = Math.max(0, a.etaSec - elapsed);
      const low = Math.max(0, a.lowSec - elapsed);
      const high = Math.max(0, a.highSec - elapsed);
      const minutes = fmtMinutes(eta);
      const big = minutes === 0 ? '<span class="big">ora</span>' : `<span class="big">${minutes}</span> <span class="unit">min</span>`;
      const range = fmtMinutes(low) === fmtMinutes(high) ? '' : `${fmtMinutes(low)}–${fmtMinutes(high)} min`;
      const sub = a.live
        ? `<span class="live-dot"></span>${a.stopsAway === 0 ? 'alla fermata' : `${a.stopsAway} ferm${a.stopsAway === 1 ? 'ata' : 'ate'}`} · ${fmtDistance(a.meters)}${a.pace > 1.15 ? ' · rallentato' : ''}`
        : `Parte dal capolinea alle ${esc(a.departure)}`;
      const advice = walkSec !== null ? leaveAdvice({ ...a, etaSec: eta, lowSec: low, highSec: high }, walkSec) : null;
      html += `
        <div class="arrival ${a.live ? '' : 'scheduled'}" data-index="${i}">
          <div class="badge-col">${badge(a)}</div>
          <div class="dest">${routeHasAlert(live.alerts, a.routeId) ? '<span class="alert-flag" title="C\'è un avviso su questa linea">⚠️</span> ' : ''}${esc(a.headsign)}</div>
          <div class="eta">${big}<div class="range">${range}</div></div>
          <div class="sub">${sub}${advice ? `<br><span class="leave ${advice.cls}">${esc(advice.text)}</span>` : ''}</div>
        </div>`;
    }
  }

  if (live.passed.length > 0) {
    html += '<div class="section-title">Appena passati</div><div class="passed-list">';
    for (const p of live.passed) {
      const ago = Math.round((p.secondsAgo + elapsed) / 60);
      html += `<span class="passed-chip" title="${esc(p.headsign)} · vettura ${esc(p.vehicleLabel)}">${badge(p, true)} ${ago < 1 ? 'adesso' : `${ago} min fa`}</span>`;
    }
    html += '</div>';
  }
  html += '<div class="status-line" id="status-line"></div>';
  body.innerHTML = html;

  bindAlertBanner();
  body.querySelectorAll('.arrival').forEach((row) => {
    row.addEventListener('click', () => {
      const a = live.arrivals[Number(row.dataset.index)];
      track('tocca-arrivo', { tipo: a.live ? 'live' : 'orario' });
      if (a.vehicleId) mapView.highlight(a.vehicleId);
      else toast(`Corsa delle ${a.departure}: il bus non è ancora partito.`);
    });
  });
  renderStatusLine();
}

function bindAlertBanner() {
  const banner = $('alert-banner');
  if (!banner) return;
  banner.addEventListener('click', () => openAlerts());
  banner.addEventListener('keydown', (e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); openAlerts(); } });
  $('alert-dismiss').addEventListener('click', (e) => {
    e.stopPropagation();
    track('nascondi-avvisi', { numero: visibleAlerts(state.live?.alerts).length });
    dismissAlerts(visibleAlerts(state.live?.alerts));
    renderSheetBody();
  });
}

function openAlerts() {
  track('apri-avvisi', { numero: state.live?.alerts?.length ?? 0 });
  const modal = $('modal');
  $('backdrop').hidden = false;
  modal.hidden = false;
  modal.innerHTML = alertsModalHtml(state.live?.alerts);
  $('alerts-close').addEventListener('click', closeModal);
}

function renderStatusLine() {
  const el = $('status-line');
  if (!el || !state.live) return;
  const ago = Math.round((Date.now() - state.liveAt) / 1000);
  const feedAge = state.live.feedTime ? Math.round((Date.now() - Date.parse(state.live.feedTime)) / 1000) : null;
  const parts = [ago < 5 ? 'Aggiornato ora' : `Aggiornato ${ago < 60 ? `${ago} s` : `${Math.round(ago / 60)} min`} fa`];
  if (feedAge !== null && feedAge > 0) parts.push(`dati ATAC di ${feedAge < 90 ? `${feedAge} s` : `${Math.round(feedAge / 60)} min`} fa`);
  if (state.interval === 0) parts.push('aggiornamento manuale');
  const problem = state.error ?? state.live.error;
  el.className = `status-line ${problem ? 'warn' : ''}`;
  el.textContent = problem ? `${problem} · ${parts.join(' · ')}` : parts.join(' · ');
}

function renderRefreshButton() {
  const btn = $('refresh-btn');
  btn.classList.toggle('spinning', state.loading);
  const countdown = $('countdown');
  if (state.interval > 0 && state.liveAt && !state.loading) {
    const left = Math.max(0, Math.ceil(state.interval - (Date.now() - state.liveAt) / 1000));
    countdown.textContent = String(left);
    countdown.hidden = false;
  } else {
    countdown.hidden = true;
  }
}

function renderProfileSelect() {
  const select = $('profile-select');
  select.innerHTML = state.profiles.map((p) => `<option value="${p.id}">${esc(p.name)}</option>`).join('');
  if (state.profileId) select.value = String(state.profileId);
}

// ======================= Partenza (GPS o indirizzo) =======================

/** Riga "Da: …" in cima al pannello; avvisa se il GPS è impreciso. */
function originRow() {
  if (state.start) {
    return `<button class="origin-btn" type="button" id="origin-btn">🏠 Da: <b>${esc(state.start.label)}</b> <span class="faint">▾</span></button>`;
  }
  if (state.userPos && state.userPos.accuracy <= WEAK_GPS_METERS) {
    return `<button class="origin-btn" type="button" id="origin-btn">📍 Da: <b>la tua posizione</b> <span class="faint">±${Math.round(state.userPos.accuracy)} m ▾</span></button>`;
  }
  const why = state.userPos
    ? `GPS impreciso (±${fmtDistance(state.userPos.accuracy)})`
    : state.geoError ? 'Posizione non disponibile' : 'Cerco la posizione…';
  return `<button class="origin-btn warn" type="button" id="origin-btn">⚠️ ${esc(why)} · <b>inserisci l'indirizzo</b> ▾</button>`;
}

function saveStart() {
  if (state.start) localStorage.setItem(`start:${state.profileId}`, JSON.stringify(state.start));
  else localStorage.removeItem(`start:${state.profileId}`);
}

/** Imposta la partenza (null = torna al GPS) e ricalcola fermata più vicina e tempi a piedi. */
function setStart(place, { keepView = false } = {}) {
  state.start = place ? { lat: place.lat, lon: place.lon, label: place.label } : null;
  saveStart();
  mapView.setStart(state.start);
  if (place) {
    state.recentPlaces = [state.start, ...state.recentPlaces.filter((p) => p.label !== place.label)].slice(0, MAX_RECENT_PLACES);
    localStorage.setItem('recentPlaces', JSON.stringify(state.recentPlaces));
    if (!keepView) mapView.flyTo(place.lat, place.lon, 16);
  } else if (state.userPos && !keepView) {
    mapView.flyTo(state.userPos.lat, state.userPos.lon, 16);
  }
  if (resolveAutoTarget()) {
    state.live = null;
    refresh(true);
  }
  render();
}

/** Partenza da un punto della mappa: si cerca l'indirizzo più vicino per dargli un nome. */
async function pickStartAt(lat, lon, opts = {}) {
  state.pickingStart = false;
  document.body.classList.remove('picking-start');
  let label = 'Punto sulla mappa';
  try {
    const found = await api(`/api/geocode/reverse?lat=${lat}&lon=${lon}`);
    if (found?.label) label = found.label;
  } catch {
    // il nome è solo descrittivo
  }
  setStart({ lat, lon, label }, opts);
}

function closeModal() {
  $('modal').hidden = true;
  $('backdrop').hidden = true;
}

function openOriginPicker() {
  const modal = $('modal');
  $('backdrop').hidden = false;
  modal.hidden = false;
  const gps = state.userPos
    ? `±${fmtDistance(state.userPos.accuracy)}${state.userPos.accuracy > WEAK_GPS_METERS ? ' (impreciso)' : ''}`
    : esc(state.geoError ?? 'in attesa del segnale');
  modal.innerHTML = `
    <div class="row"><h2 class="grow">Da dove parti?</h2><button class="btn icon" type="button" id="origin-close" aria-label="Chiudi">✕</button></div>
    <input class="input" id="origin-search" placeholder="Indirizzo o luogo (es. via Appia Nuova 123, Termini)" autocomplete="street-address" enterkeyhint="search">
    <div class="search-results" id="origin-results"></div>
    <div class="origin-options">
      <button class="btn ${state.start ? '' : 'primary'}" type="button" id="origin-gps">📍 La mia posizione <span class="small-text">${gps}</span></button>
      <button class="btn" type="button" id="origin-map">🗺️ Scegli un punto sulla mappa</button>
    </div>
    ${state.recentPlaces.length ? `<h3 class="section-title">Recenti</h3>
      <div class="search-results" id="origin-recent">
        ${state.recentPlaces.map((p, i) => `<div class="row" data-recent="${i}"><span class="grow ellipsis">🕘 ${esc(p.label)}</span></div>`).join('')}
      </div>` : ''}
    <p class="faint small-text">L'indirizzo viene cercato sul tuo server, nei dati della mappa: non viene inviato a nessun altro servizio.</p>`;

  $('origin-close').addEventListener('click', closeModal);
  $('origin-gps').addEventListener('click', () => {
    closeModal();
    track('partenza-indirizzo', { modo: 'gps' });
    if (!state.userPos) startGeolocation();
    setStart(null);
  });
  $('origin-map').addEventListener('click', () => {
    closeModal();
    track('partenza-indirizzo', { modo: 'mappa' });
    state.pickingStart = true;
    document.body.classList.add('picking-start');
    setSheet('min');
    toast('Tocca sulla mappa il punto da cui parti');
  });
  modal.querySelectorAll('[data-recent]').forEach((row) => row.addEventListener('click', () => {
    closeModal();
    track('partenza-indirizzo', { modo: 'recente' });
    setStart(state.recentPlaces[Number(row.dataset.recent)]);
  }));

  const input = $('origin-search');
  const results = $('origin-results');
  let lastQuery = '';
  const search = debounce(async () => {
    const q = input.value.trim();
    lastQuery = q;
    if (q.length < 3) { results.innerHTML = ''; return; }
    const center = mapView.map.getCenter();
    let places;
    try {
      places = await api(`/api/geocode?q=${encodeURIComponent(q)}&lat=${center.lat.toFixed(4)}&lon=${center.lng.toFixed(4)}`);
    } catch (err) {
      results.innerHTML = `<p class="small-text error-text">${esc(err.message)}</p>`;
      return;
    }
    if (q !== lastQuery) return; // è arrivata una ricerca più recente
    track('ricerca-indirizzo', { trovato: places.length > 0 ? 'si' : 'no' });
    results.innerHTML = places.length === 0
      ? '<p class="muted small-text">Nessun risultato. Prova senza numero civico o scegli il punto sulla mappa.</p>'
      : places.map((p, i) => {
        // Vie omonime in altri comuni: la distanza aiuta a distinguerle.
        const km = distance({ lat: center.lat, lon: center.lng }, p) / 1000;
        const detail = [p.detail, km >= 3 ? `a ${Math.round(km)} km` : null].filter(Boolean).join(' · ');
        return `
        <div class="row" data-place="${i}">
          <span class="grow"><span class="ellipsis">${p.kind === 'poi' ? '📌' : '🏠'} ${esc(p.label)}</span>
          ${detail ? `<br><span class="small-text ${p.exact ? 'faint' : 'warn-text'}">${esc(detail)}</span>` : ''}</span>
        </div>`;
      }).join('');
    results.querySelectorAll('[data-place]').forEach((row) => row.addEventListener('click', () => {
      closeModal();
      track('partenza-indirizzo', { modo: 'ricerca' });
      setStart(places[Number(row.dataset.place)]);
    }));
  }, 250);
  input.addEventListener('input', search);
  input.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') results.querySelector('[data-place]')?.click();
  });
  input.focus();
}

// ======================= Menu =======================

function openDrawer(focus) {
  $('drawer').hidden = false;
  $('backdrop').hidden = false;
  renderDrawer();
  if (focus === 'lines') $('line-search')?.focus();
}

function closeDrawer() {
  $('drawer').hidden = true;
  $('backdrop').hidden = true;
}

function renderDrawer() {
  const profile = currentProfile();
  const body = $('drawer-body');
  body.innerHTML = `
    <section>
      <h3>Profili</h3>
      <div id="profile-list">
        ${state.profiles.map((p) => `
          <div class="row profile-item ${p.id === state.profileId ? 'active' : ''}" data-id="${p.id}">
            <button class="btn small grow ellipsis" type="button" data-action="switch">${esc(p.name)}</button>
            <button class="btn small" type="button" data-action="rename" title="Rinomina">✎</button>
            <button class="btn small danger" type="button" data-action="delete" title="Elimina" ${state.profiles.length <= 1 ? 'disabled' : ''}>🗑</button>
          </div>`).join('')}
      </div>
      <form class="row" id="new-profile-form">
        <input class="input grow" name="name" placeholder="Nuovo profilo (es. Casa → Lavoro)" maxlength="60" required>
        <button class="btn" type="submit">Crea</button>
      </form>
    </section>

    <section>
      <h3>Linee seguite in «${esc(profile?.name ?? '')}»</h3>
      <div>
        ${profile?.lines.length ? profile.lines.map((l) => `
          <div class="row">
            ${badge(l)}
            <span class="grow ellipsis small-text muted">${esc(l.headsigns.join(' ↔ '))}</span>
            <button class="btn small danger" type="button" data-unfollow="${esc(l.id)}" title="Smetti di seguire">✕</button>
          </div>`).join('') : '<p class="muted small-text">Nessuna linea: cercane una qui sotto.</p>'}
      </div>
      <input class="input" id="line-search" placeholder="Numero della linea (es. 64, 8, H)" autocomplete="off" inputmode="text">
      <div class="search-results" id="line-results"></div>
    </section>

    <section>
      <h3>Fermate preferite</h3>
      <div>
        ${profile?.stops.length ? profile.stops.map((s) => `
          <div class="row">
            <button class="btn small grow ellipsis" type="button" data-stop="${esc(s.id)}">★ ${esc(s.name)} <span class="faint">(${esc(s.code)})</span></button>
            <button class="btn small danger" type="button" data-unfav="${esc(s.id)}" title="Togli dai preferiti">✕</button>
          </div>`).join('') : '<p class="muted small-text">Tocca una fermata sulla mappa e premi «Preferita».</p>'}
      </div>
      <input class="input" id="stop-search" placeholder="Cerca fermata per nome o numero" autocomplete="off">
      <div class="search-results" id="stop-results"></div>
    </section>

    <section>
      <h3>Aggiornamento automatico</h3>
      <div class="segmented" id="interval-picker">
        ${INTERVALS.map((i) => `<button type="button" data-interval="${i.value}" class="${i.value === state.interval ? 'active' : ''}">${i.label}</button>`).join('')}
      </div>
      <p class="muted small-text">I dati ATAC si aggiornano circa ogni 30 secondi. In modalità manuale aggiorni con ⟳.</p>
    </section>

    <section>
      <h3>Account</h3>
      <div class="row"><span class="grow ellipsis">${esc(state.me.email)}</span></div>
      <form id="password-form" hidden>
        <input class="input" type="password" name="current" placeholder="Password attuale" autocomplete="current-password" required>
        <div class="row"></div>
        <input class="input" type="password" name="next" placeholder="Nuova password (min. 8 caratteri)" minlength="8" autocomplete="new-password" required>
        <div class="row"><button class="btn primary" type="submit">Salva password</button></div>
      </form>
      <div class="row">
        <button class="btn" type="button" id="password-btn">Cambia password</button>
        ${state.me.isAdmin ? '<button class="btn" type="button" id="admin-btn">Amministrazione</button>' : ''}
        <button class="btn danger" type="button" id="logout-btn">Esci</button>
      </div>
    </section>

    <section>
      <h3>Informazioni</h3>
      <p class="small-text muted about-line">${state.about ?? ''}</p>
      <p class="small-text faint">Dati: Roma Mobilità (open data). Mappa: Protomaps, © OpenStreetMap.</p>
    </section>`;

  // Profili
  body.querySelectorAll('.profile-item').forEach((row) => {
    const id = Number(row.dataset.id);
    row.querySelector('[data-action=switch]').addEventListener('click', async () => {
      await switchProfile(id, { fit: true });
      renderDrawer();
    });
    row.querySelector('[data-action=rename]').addEventListener('click', async () => {
      const p = state.profiles.find((x) => x.id === id);
      const name = prompt('Nuovo nome del profilo', p.name);
      if (!name?.trim()) return;
      await api(`/api/profiles/${id}`, { method: 'PUT', body: { name } }).catch((e) => toast(e.message));
      await reloadProfiles();
      renderDrawer();
    });
    row.querySelector('[data-action=delete]').addEventListener('click', async () => {
      const p = state.profiles.find((x) => x.id === id);
      if (!confirm(`Eliminare il profilo «${p.name}»?`)) return;
      await api(`/api/profiles/${id}`, { method: 'DELETE' });
      localStorage.removeItem(`target:${id}`);
      await reloadProfiles();
      if (id === state.profileId) await switchProfile(state.profiles[0].id, { fit: true });
      renderDrawer();
    });
  });
  $('new-profile-form').addEventListener('submit', async (e) => {
    e.preventDefault();
    try {
      const created = await api('/api/profiles/', { method: 'POST', body: { name: e.target.name.value } });
      track('nuovo-profilo');
      await reloadProfiles();
      await switchProfile(created.id);
      renderDrawer();
      $('line-search')?.focus();
    } catch (err) {
      toast(err.message);
    }
  });

  // Linee
  body.querySelectorAll('[data-unfollow]').forEach((b) => b.addEventListener('click', () => unfollowLine(b.dataset.unfollow)));
  const lineSearch = $('line-search');
  lineSearch.addEventListener('input', debounce(async () => {
    const q = lineSearch.value.trim();
    const results = $('line-results');
    if (!q) { results.innerHTML = ''; return; }
    const routes = await api(`/api/routes?q=${encodeURIComponent(q)}`).catch(() => []);
    const followed = new Set(profile.lines.map((l) => l.id));
    results.innerHTML = routes.length === 0 ? '<p class="muted small-text">Nessuna linea trovata.</p>' : routes.map((r) => `
      <div class="row" data-route="${esc(r.id)}">
        <span class="line-badge ${r.kind === 'tram' ? 'tram' : ''} ${followed.has(r.id) ? `c${state.colors.get(r.id)}` : 'muted'}">${esc(r.line)}</span>
        <span class="grow ellipsis small-text">${r.kind === 'tram' ? 'Tram · ' : ''}${esc(r.headsigns.join(' ↔ '))}</span>
        ${followed.has(r.id) ? '<span class="faint small-text">seguita</span>' : '<button class="btn small primary" type="button">Segui</button>'}
      </div>`).join('');
    results.querySelectorAll('[data-route] button').forEach((b) =>
      b.addEventListener('click', () => followLine(b.closest('[data-route]').dataset.route)));
  }, 200));

  // Fermate
  body.querySelectorAll('[data-stop]').forEach((b) => b.addEventListener('click', () => {
    const stop = profile.stops.find((s) => s.id === b.dataset.stop);
    track('scelta-fermata', { modo: 'elenco' });
    selectStop(stop, 'manual');
    mapView.flyTo(stop.lat, stop.lon, 16);
    closeDrawer();
  }));
  body.querySelectorAll('[data-unfav]').forEach((b) => b.addEventListener('click', () => {
    toggleFavorite(profile.stops.find((s) => s.id === b.dataset.unfav));
  }));
  const stopSearch = $('stop-search');
  stopSearch.addEventListener('input', debounce(async () => {
    const q = stopSearch.value.trim();
    const results = $('stop-results');
    if (q.length < 2) { results.innerHTML = ''; return; }
    const stops = await api(`/api/stops/search?q=${encodeURIComponent(q)}`).catch(() => []);
    results.innerHTML = stops.length === 0 ? '<p class="muted small-text">Nessuna fermata trovata.</p>' : stops.map((s, i) => `
      <div class="row" data-index="${i}">
        <span class="grow"><span class="ellipsis">${esc(s.name)}</span><br><span class="faint small-text">n. ${esc(s.code)} · ${esc(s.lines.slice(0, 8).join(', '))}${s.lines.length > 8 ? '…' : ''}</span></span>
      </div>`).join('');
    results.querySelectorAll('[data-index]').forEach((row) => row.addEventListener('click', () => {
      const s = stops[Number(row.dataset.index)];
      closeDrawer();
      mapView.flyTo(s.lat, s.lon, 17);
      setTimeout(() => mapView.openStopPopup(s), 700);
    }));
  }, 250));

  // Intervallo
  body.querySelectorAll('[data-interval]').forEach((b) => b.addEventListener('click', () => {
    state.interval = Number(b.dataset.interval);
    localStorage.setItem('interval', String(state.interval));
    track('cambio-intervallo', { intervallo: state.interval });
    renderDrawer();
    refresh();
  }));

  // Account
  $('password-btn').addEventListener('click', () => { $('password-form').hidden = !$('password-form').hidden; });
  $('password-form').addEventListener('submit', async (e) => {
    e.preventDefault();
    try {
      await api('/api/auth/password', { method: 'POST', body: { currentPassword: e.target.current.value, newPassword: e.target.next.value } });
      toast('Password aggiornata');
      e.target.reset();
      e.target.hidden = true;
    } catch (err) {
      toast(err.message);
    }
  });
  $('logout-btn').addEventListener('click', async () => {
    await api('/api/auth/logout', { method: 'POST' }).catch(() => {});
    location.href = '/login.html';
  });
  $('admin-btn')?.addEventListener('click', async () => {
    await track('apri-amministrazione');
    location.href = '/admin.html';
  });
}

// ======================= Varie =======================

let toastTimer;
function toast(text) {
  const el = $('toast');
  el.textContent = text;
  el.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { el.hidden = true; }, 3000);
}

function debounce(fn, ms) {
  let t;
  return (...args) => { clearTimeout(t); t = setTimeout(() => fn(...args), ms); };
}

function setSheet(size) {
  document.body.classList.toggle('sheet-min', size === 'min');
  document.body.classList.toggle('sheet-max', size === 'max');
}

function bindUi() {
  $('profile-select').addEventListener('change', (e) => { track('cambio-profilo'); switchProfile(Number(e.target.value), { fit: true }); });
  $('refresh-btn').addEventListener('click', () => { track('aggiornamento-manuale'); refresh(true); });
  $('menu-btn').addEventListener('click', () => openDrawer());
  $('drawer-close').addEventListener('click', closeDrawer);
  $('backdrop').addEventListener('click', () => { closeDrawer(); $('modal').hidden = true; });
  $('fit-btn').addEventListener('click', () => mapView.fitRoutes());
  $('locate-btn').addEventListener('click', () => {
    if (state.userPos) mapView.flyTo(state.userPos.lat, state.userPos.lon, 16);
    else {
      toast(state.geoError ?? 'Sto cercando la tua posizione…');
      startGeolocation();
    }
  });
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') {
      closeDrawer();
      $('modal').hidden = true;
      state.pickingStart = false;
      document.body.classList.remove('picking-start');
    }
  });

  // Altezza massima del pannello: lo spazio misurato tra la barra superiore e il fondo
  // dello schermo. Con vh/dvh i telefoni non sono d'accordo (barre del browser che
  // compaiono e spariscono) e il pannello finiva sotto la barra, senza più modo di riabbassarlo.
  const sheet = $('sheet');
  const fitSheet = () => {
    const top = document.querySelector('.topbar').getBoundingClientRect().bottom;
    const bottom = sheet.getBoundingClientRect().bottom;
    document.documentElement.style.setProperty('--sheet-limit', `${Math.max(120, Math.floor(bottom - top - 12))}px`);
  };
  fitSheet();
  window.addEventListener('resize', fitSheet);
  window.visualViewport?.addEventListener('resize', fitSheet);

  // Pannello: tocco sulla maniglia = cambia dimensione; trascinamento su/giù sulla maniglia
  // o sull'intestazione = espandi/riduci.
  const handle = $('sheet-handle');
  const sizes = ['min', 'mid', 'max'];
  const current = () => (document.body.classList.contains('sheet-min') ? 'min' : document.body.classList.contains('sheet-max') ? 'max' : 'mid');
  let drag = null;
  let swallowClick = false;
  handle.addEventListener('pointerdown', (e) => {
    drag = { y: e.clientY, id: e.pointerId, fromHandle: true };
    handle.setPointerCapture(e.pointerId);
  });
  $('sheet-head').addEventListener('pointerdown', (e) => {
    if (e.button > 0 || matchMedia('(min-width: 900px)').matches) return;
    drag = { y: e.clientY, id: e.pointerId, fromHandle: false };
  });
  window.addEventListener('pointerup', (e) => {
    if (!drag || e.pointerId !== drag.id) return;
    const dy = e.clientY - drag.y;
    const { fromHandle } = drag;
    drag = null;
    const i = sizes.indexOf(current());
    if (Math.abs(dy) < 10) {
      if (fromHandle) setSheet(sizes[(i + 1) % sizes.length]);
      return;
    }
    setSheet(sizes[Math.max(0, Math.min(2, i + (dy < 0 ? 1 : -1)))]);
    // Un trascinamento finito sopra un pulsante dell'intestazione non deve anche premerlo.
    swallowClick = true;
    setTimeout(() => { swallowClick = false; }, 400);
  });
  window.addEventListener('pointercancel', (e) => { if (drag?.id === e.pointerId) drag = null; });
  sheet.addEventListener('click', (e) => {
    if (!swallowClick) return;
    swallowClick = false;
    e.preventDefault();
    e.stopPropagation();
  }, true);
  handle.addEventListener('keydown', (e) => {
    if (e.key === 'Enter' || e.key === ' ') {
      e.preventDefault();
      setSheet(sizes[(sizes.indexOf(current()) + 1) % sizes.length]);
    }
  });
}

init();
