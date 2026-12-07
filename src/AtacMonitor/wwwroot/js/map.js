// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

import { api, esc } from './api.js';

const L = window.L;
const ROME = [41.8986, 12.4768];
const ALL_STOPS_MIN_ZOOM = 16;

const OCCUPANCY = {
  Empty: 'Vuoto',
  ManySeatsAvailable: 'Molti posti liberi',
  FewSeatsAvailable: 'Pochi posti liberi',
  StandingRoomOnly: 'Solo posti in piedi',
  CrushedStandingRoomOnly: 'Molto affollato',
  Full: 'Pieno',
  NotAcceptingPassengers: 'Non accetta passeggeri',
};

/**
 * Mappa Leaflet: tracciati e fermate delle linee seguite, bus in tempo reale, posizione dell'utente
 * e, a zoom alti, tutte le fermate per poterle scegliere.
 * `ctx` fornisce i dati e le azioni dell'app (colori, linee seguite, preferite, callback).
 */
export class MapView {
  constructor(element, ctx) {
    this.ctx = ctx;
    this.map = L.map(element, { zoomControl: false, attributionControl: true, maxZoom: 19 }).setView(ROME, 13);
    this.map.attributionControl.setPrefix(false);
    this.baseLayer = null;
    this.initBaseLayer();

    this.routesLayer = L.layerGroup().addTo(this.map);
    this.allStopsLayer = L.layerGroup().addTo(this.map);
    this.stopsLayer = L.layerGroup().addTo(this.map);
    this.favLayer = L.layerGroup().addTo(this.map);
    this.alertLayer = L.layerGroup().addTo(this.map);
    this.targetLayer = L.layerGroup().addTo(this.map);
    this.busLayer = L.layerGroup().addTo(this.map);
    this.userLayer = L.layerGroup().addTo(this.map);

    this.busMarkers = new Map();
    this.profileStopIds = new Set();
    this.routeBounds = null;
    this.userMarker = null;
    this.accuracyCircle = null;
    this.highlightId = null;

    this.map.on('moveend', () => this.#scheduleAllStops());

    // Scelta del punto di partenza: tocco (in modalità "scegli sulla mappa") o pressione lunga.
    this.startMarker = null;
    this.map.on('click', (e) => {
      if (this.ctx.isPickingStart()) this.ctx.pickStartAt(e.latlng.lat, e.latlng.lng);
    });
    this.map.on('contextmenu', (e) => {
      const root = document.createElement('div');
      root.append(button('🏠 Parti da qui', 'btn small primary', () => {
        this.map.closePopup();
        this.ctx.pickStartAt(e.latlng.lat, e.latlng.lng);
      }));
      L.popup({ closeButton: false }).setLatLng(e.latlng).setContent(root).openOn(this.map);
    });
  }

  // ---------- Mappa di base ----------

  /**
   * Usa la mappa vettoriale di Roma servita dal container; se non c'è, ripiega sulle tile di OpenStreetMap.
   * Il tema (chiaro/scuro) segue quello del sistema.
   */
  async initBaseLayer() {
    let info = null;
    try {
      info = await api('/api/map');
    } catch {
      // senza informazioni si usa OpenStreetMap
    }
    const dark = window.matchMedia('(prefers-color-scheme: dark)');
    const build = () => {
      this.baseLayer?.remove();
      if (info?.available && window.protomapsL) {
        this.baseLayer = window.protomapsL.leafletLayer({
          url: info.url,
          flavor: dark.matches ? 'dark' : 'light',
          lang: 'it',
          maxDataZoom: info.maxZoom,
          attribution: '<a href="https://protomaps.com">Protomaps</a> &copy; <a href="https://openstreetmap.org/copyright">OpenStreetMap</a>',
        });
      } else {
        this.baseLayer = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
          maxZoom: 19,
          className: 'osm-tiles',
          attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>',
        });
      }
      this.baseLayer.addTo(this.map);
      this.baseLayer.bringToBack();
    };
    build();
    dark.addEventListener('change', build);

    if (info?.available && info.bounds) {
      // Fuori dall'area scaricata non c'è mappa: si resta nei dintorni.
      const bounds = L.latLngBounds(info.bounds);
      this.map.setMaxBounds(bounds.pad(0.15));
      this.map.options.maxBoundsViscosity = 0.7;
      this.map.setMinZoom(Math.max(9, this.map.getBoundsZoom(bounds) - 1));
    }
  }

  // ---------- Linee e fermate del profilo ----------

  setProfileMap(data) {
    this.routesLayer.clearLayers();
    this.stopsLayer.clearLayers();
    this.profileStopIds = new Set(data.stops.map((s) => s.id));
    const bounds = L.latLngBounds([]);

    for (const route of data.routes) {
      const color = this.ctx.colorHex(route.id);
      route.directions.forEach((dir, i) => {
        if (dir.shape.length < 2) return;
        // Andata piena, ritorno tratteggiato: le due direzioni restano distinguibili.
        const line = L.polyline(dir.shape, {
          color, weight: 5, opacity: 0.7, dashArray: i === 1 ? '8 8' : null, interactive: false,
        });
        line.addTo(this.routesLayer);
        bounds.extend(line.getBounds());
      });
    }

    for (const stop of data.stops) {
      const marker = L.circleMarker([stop.lat, stop.lon], {
        radius: 6, weight: 2, color: '#374151', fillColor: '#ffffff', fillOpacity: 1,
      });
      marker.on('click', () => this.openStopPopup(stop));
      marker.addTo(this.stopsLayer);
    }
    this.routeBounds = bounds.isValid() ? bounds : null;
    this.#scheduleAllStops();
  }

  fitRoutes() {
    if (this.routeBounds) this.map.fitBounds(this.routeBounds, { padding: [30, 30] });
  }

  setFavorites(stops) {
    this.favLayer.clearLayers();
    for (const stop of stops) {
      const marker = L.marker([stop.lat, stop.lon], {
        icon: L.divIcon({ className: 'fav-marker', iconSize: [20, 20], iconAnchor: [10, 24] }),
        keyboard: false,
      });
      marker.on('click', () => this.openStopPopup(stop));
      marker.addTo(this.favLayer);
    }
  }

  /** Fermate coinvolte da un avviso (soppressa, spostata, lavori…). */
  setAlertStops(stops) {
    const ids = stops.map((s) => s.id).join(',');
    if (ids === this.alertStopIds) return;
    this.alertStopIds = ids;
    this.alertLayer.clearLayers();
    for (const stop of stops) {
      const marker = L.marker([stop.lat, stop.lon], {
        icon: L.divIcon({ className: 'alert-marker', iconSize: [22, 22], iconAnchor: [11, 30] }),
        keyboard: false,
        zIndexOffset: 400,
        title: `Avviso: ${stop.name}`,
      });
      marker.on('click', () => this.ctx.showAlerts());
      marker.addTo(this.alertLayer);
    }
  }

  setTarget(stop) {
    this.targetLayer.clearLayers();
    if (!stop) return;
    const marker = L.marker([stop.lat, stop.lon], {
      icon: L.divIcon({ className: 'target-marker', iconSize: [30, 30], iconAnchor: [15, 30] }),
      zIndexOffset: 500,
      title: stop.name,
    });
    marker.on('click', () => this.openStopPopup(stop));
    marker.addTo(this.targetLayer);
  }

  // ---------- Tutte le fermate (zoom alto) ----------

  #scheduleAllStops() {
    clearTimeout(this.allStopsTimer);
    this.allStopsTimer = setTimeout(() => this.#loadAllStops(), 250);
  }

  async #loadAllStops() {
    if (this.map.getZoom() < ALL_STOPS_MIN_ZOOM) {
      this.allStopsLayer.clearLayers();
      return;
    }
    const b = this.map.getBounds().pad(0.2);
    this.allStopsAbort?.abort();
    this.allStopsAbort = new AbortController();
    try {
      const stops = await api(
        `/api/stops?minLat=${b.getSouth()}&minLon=${b.getWest()}&maxLat=${b.getNorth()}&maxLon=${b.getEast()}`,
        { signal: this.allStopsAbort.signal },
      );
      this.allStopsLayer.clearLayers();
      for (const stop of stops) {
        if (this.profileStopIds.has(stop.id)) continue;
        const marker = L.circleMarker([stop.lat, stop.lon], {
          radius: 5, weight: 1.5, color: '#6b7280', fillColor: '#d1d5db', fillOpacity: 0.9,
        });
        marker.on('click', () => this.openStopPopup(stop));
        marker.addTo(this.allStopsLayer);
      }
    } catch (err) {
      if (err.name !== 'AbortError') console.warn(err);
    }
  }

  // ---------- Popup di una fermata ----------

  async openStopPopup(stop) {
    const popup = L.popup({ maxWidth: 300, autoPanPaddingTopLeft: [10, 70] })
      .setLatLng([stop.lat, stop.lon])
      .setContent(`<div class="popup-title">${esc(stop.name)}</div><div class="popup-hint">Caricamento…</div>`)
      .openOn(this.map);

    let detail;
    try {
      detail = await api(`/api/stops/${encodeURIComponent(stop.id)}`);
    } catch (err) {
      popup.setContent(`<div class="popup-title">${esc(stop.name)}</div><div class="error-text">${esc(err.message)}</div>`);
      return;
    }

    const root = document.createElement('div');
    root.innerHTML = `
      <div class="popup-title">${esc(detail.stop.name)}</div>
      <div class="popup-hint">Fermata ${esc(detail.stop.code)}</div>
      <div class="popup-lines"></div>
      <div class="popup-hint lines-hint"></div>
      <div class="popup-actions"></div>`;

    const lines = root.querySelector('.popup-lines');
    let notFollowed = 0;
    for (const route of detail.routes) {
      const followed = this.ctx.isFollowed(route.id);
      const badge = document.createElement('span');
      badge.className = `line-badge small ${route.kind === 'tram' ? 'tram' : ''} ${followed ? this.ctx.colorClass(route.id) : 'muted'}`;
      badge.textContent = route.line;
      badge.title = followed ? `${route.line}: già seguita` : `Segui la linea ${route.line}`;
      if (!followed) {
        notFollowed++;
        badge.addEventListener('click', async () => {
          await this.ctx.followLine(route.id);
          this.map.closePopup();
        });
      }
      lines.append(badge);
    }
    root.querySelector('.lines-hint').textContent = notFollowed > 0 ? 'Tocca una linea grigia per seguirla.' : '';

    const actions = root.querySelector('.popup-actions');
    const use = button('Usa questa fermata', 'btn small primary', () => {
      this.ctx.selectStop(detail.stop);
      this.map.closePopup();
    });
    const fav = this.ctx.isFavorite(detail.stop.id);
    const star = button(fav ? '★ Togli dai preferiti' : '☆ Preferita', 'btn small', async () => {
      await this.ctx.toggleFavorite(detail.stop);
      this.map.closePopup();
    });
    actions.append(use, star);
    popup.setContent(root);
  }

  // ---------- Bus ----------

  setVehicles(vehicles) {
    const seen = new Set();
    for (const v of vehicles) {
      seen.add(v.id);
      let marker = this.busMarkers.get(v.id);
      if (!marker) {
        marker = L.marker([v.lat, v.lon], {
          icon: L.divIcon({
            className: 'bus-marker',
            html: '<div class="bus-arrow"></div><div class="bus-body"></div>',
            iconSize: [48, 48],
            iconAnchor: [24, 24],
          }),
          keyboard: false,
        });
        marker.bindPopup(() => this.#busPopup(marker.vehicle), { maxWidth: 260 });
        marker.addTo(this.busLayer);
        this.busMarkers.set(v.id, marker);
      } else {
        marker.setLatLng([v.lat, v.lon]);
      }
      marker.vehicle = v;
      marker.setZIndexOffset(v.passedStop ? -100 : v.id === this.highlightId ? 1000 : 0);
      this.#styleBus(marker);
      if (marker.isPopupOpen()) marker.setPopupContent(this.#busPopup(v));
    }
    for (const [id, marker] of this.busMarkers) {
      if (!seen.has(id)) {
        marker.remove();
        this.busMarkers.delete(id);
      }
    }
  }

  #styleBus(marker) {
    const el = marker.getElement();
    const v = marker.vehicle;
    if (!el || !v) return;
    el.className = [
      'leaflet-marker-icon', 'leaflet-interactive', 'bus-marker', this.ctx.colorClass(v.routeId),
      v.kind === 'tram' ? 'tram' : '',
      v.passedStop ? 'passed' : '',
      v.offRoute ? 'offroute' : '',
      v.ageSec > 180 ? 'stale' : '',
      v.id === this.highlightId ? 'highlight' : '',
    ].filter(Boolean).join(' ');
    el.querySelector('.bus-body').textContent = v.line;
    el.querySelector('.bus-arrow').style.setProperty('--bearing', `${v.bearing}deg`);
    el.title = `${v.line} → ${v.headsign}`;
  }

  #busPopup(v) {
    const age = v.ageSec < 60 ? `${v.ageSec} s fa` : `${Math.round(v.ageSec / 60)} min fa`;
    const occupancy = v.occupancy && OCCUPANCY[v.occupancy] ? `<div>👥 ${esc(OCCUPANCY[v.occupancy])}</div>` : '';
    const off = v.offRoute ? '<div class="error-text">Fuori percorso (deviazione?)</div>' : '';
    const passed = v.passedStop ? '<div class="faint">Ha già superato la tua fermata</div>' : '';
    return `
      <div class="popup-title">${esc(v.line)} → ${esc(v.headsign)}</div>
      ${v.nextStop ? `<div>Prossima fermata: <b>${esc(v.nextStop)}</b></div>` : ''}
      ${occupancy}${off}${passed}
      <div class="popup-hint">Vettura ${esc(v.label)} · posizione di ${age}</div>`;
  }

  highlight(vehicleId, pan = true) {
    this.highlightId = vehicleId;
    for (const marker of this.busMarkers.values()) this.#styleBus(marker);
    const marker = this.busMarkers.get(vehicleId);
    if (marker && pan) {
      this.map.panTo(marker.getLatLng());
      marker.openPopup();
    }
  }

  // ---------- Partenza scelta a mano ----------

  setStart(start) {
    if (!start) {
      this.startMarker?.remove();
      this.startMarker = null;
      return;
    }
    if (!this.startMarker) {
      this.startMarker = L.marker([start.lat, start.lon], {
        icon: L.divIcon({ className: 'start-marker', iconSize: [34, 34], iconAnchor: [17, 34] }),
        draggable: true,
        zIndexOffset: 900,
        title: 'Partenza (trascinala per spostarla)',
      }).addTo(this.userLayer);
      // Trascinando il segnaposto si sposta la partenza.
      this.startMarker.on('dragend', () => {
        const p = this.startMarker.getLatLng();
        this.ctx.moveStart(p.lat, p.lng);
      });
    } else {
      this.startMarker.setLatLng([start.lat, start.lon]);
    }
    this.startMarker.options.title = start.label;
  }

  // ---------- Utente ----------

  setUser(position) {
    if (!position) {
      this.userMarker?.remove();
      this.accuracyCircle?.remove();
      this.userMarker = null;
      this.accuracyCircle = null;
      return;
    }
    const latLng = [position.lat, position.lon];
    if (!this.userMarker) {
      this.accuracyCircle = L.circle(latLng, {
        radius: position.accuracy, weight: 1, color: '#2563eb', fillColor: '#2563eb', fillOpacity: 0.08, interactive: false,
      }).addTo(this.userLayer);
      this.userMarker = L.marker(latLng, {
        icon: L.divIcon({ className: 'user-marker', iconSize: [18, 18] }),
        interactive: false,
        keyboard: false,
        zIndexOffset: 800,
      }).addTo(this.userLayer);
    } else {
      this.userMarker.setLatLng(latLng);
      this.accuracyCircle.setLatLng(latLng).setRadius(position.accuracy);
    }
  }

  flyTo(lat, lon, zoom = 16) {
    this.map.flyTo([lat, lon], Math.max(zoom, this.map.getZoom()), { duration: 0.6 });
  }
}

function button(text, className, onClick) {
  const b = document.createElement('button');
  b.type = 'button';
  b.className = className;
  b.textContent = text;
  b.addEventListener('click', onClick);
  return b;
}
