// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

export class ApiError extends Error {
  constructor(status, message, data) {
    super(message);
    this.status = status;
    this.data = data;
  }
}

/** Chiamata JSON alle API; se la sessione è scaduta torna alla pagina di accesso. */
export async function api(path, { method = 'GET', body, redirectOn401 = true, signal } = {}) {
  let res;
  try {
    res = await fetch(path, {
      method,
      headers: body !== undefined ? { 'Content-Type': 'application/json' } : {},
      body: body !== undefined ? JSON.stringify(body) : undefined,
      credentials: 'same-origin',
      signal,
    });
  } catch (err) {
    if (err.name === 'AbortError') throw err;
    throw new ApiError(0, 'Connessione assente: controlla la rete.');
  }
  if (res.status === 401 && redirectOn401) {
    location.href = '/login.html';
    throw new ApiError(401, 'Sessione scaduta');
  }
  if (res.status === 204 || res.status === 202) return null;
  const data = await res.json().catch(() => null);
  if (!res.ok) {
    const fallback = res.status === 429 ? 'Troppe richieste: aspetta un momento.' : `Errore ${res.status}`;
    throw new ApiError(res.status, data?.error ?? fallback, data);
  }
  return data;
}

let aboutRequest;

/** Informazioni pubbliche sull'istanza (/api/about), lette una sola volta. */
export function aboutInfo() {
  aboutRequest ??= api('/api/about', { redirectOn401: false }).catch(() => null);
  return aboutRequest;
}

/** Licenza e link al codice sorgente (AGPL, art. 13), come HTML pronto da mostrare. */
export async function aboutHtml() {
  const about = await aboutInfo();
  const source = about?.sourceCodeUrl
    ? ` · <a href="${esc(about.sourceCodeUrl)}" target="_blank" rel="noopener">Codice sorgente</a>`
    : '';
  const version = about?.version ? ` ${esc(about.version)}` : '';
  const stats = about?.analytics ? '<br>Questa istanza raccoglie statistiche d\'uso anonime con Umami.' : '';
  return `Bus Roma${version} · software libero con licenza <a href="https://www.gnu.org/licenses/agpl-3.0.html" target="_blank" rel="noopener">AGPL-3.0</a>${source}${stats}`;
}

/** Carica lo script di Umami se l'istanza ha attivato le statistiche d'uso. */
export async function loadAnalytics() {
  const analytics = (await aboutInfo())?.analytics;
  if (!analytics || document.querySelector('script[data-website-id]')) return;
  const script = document.createElement('script');
  script.defer = true;
  script.src = analytics.scriptUrl;
  script.dataset.websiteId = analytics.websiteId;
  // Il link d'invito contiene il codice in ?invito=…: niente query string né hash nelle statistiche.
  script.dataset.excludeSearch = 'true';
  script.dataset.excludeHash = 'true';
  document.head.append(script);
}

/** Escape per inserire testo in HTML. */
export function esc(value) {
  return String(value ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
