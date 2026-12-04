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

/** Licenza e link al codice sorgente (AGPL, art. 13), come HTML pronto da mostrare. */
export async function aboutHtml() {
  const about = await api('/api/about', { redirectOn401: false }).catch(() => null);
  const source = about?.sourceCodeUrl
    ? ` · <a href="${esc(about.sourceCodeUrl)}" target="_blank" rel="noopener">Codice sorgente</a>`
    : '';
  const version = about?.version ? ` ${esc(about.version)}` : '';
  return `Bus Roma${version} · software libero con licenza <a href="https://www.gnu.org/licenses/agpl-3.0.html" target="_blank" rel="noopener">AGPL-3.0</a>${source}`;
}

/** Escape per inserire testo in HTML. */
export function esc(value) {
  return String(value ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
