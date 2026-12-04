// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

import { api, esc } from './api.js';

const fmt = (iso) => (iso ? new Date(iso).toLocaleString('it-IT', { dateStyle: 'short', timeStyle: 'short' }) : '—');

/** Pannello amministratore: stato del sistema, inviti e utenti. */
export async function openAdmin(toast) {
  const modal = document.getElementById('modal');
  const backdrop = document.getElementById('backdrop');
  const close = () => {
    modal.hidden = true;
    backdrop.hidden = true;
    backdrop.removeEventListener('click', close);
  };
  modal.hidden = false;
  backdrop.hidden = false;
  backdrop.addEventListener('click', close);
  modal.innerHTML = '<p class="muted">Caricamento…</p>';

  async function render() {
    let status, invites, users;
    try {
      [status, invites, users] = await Promise.all([
        api('/api/admin/status'), api('/api/admin/invites'), api('/api/admin/users'),
      ]);
    } catch (err) {
      modal.innerHTML = `<p class="error-text">${esc(err.message)}</p>`;
      return;
    }

    modal.innerHTML = `
      <div class="row"><h2 class="grow">Amministrazione</h2><button class="btn icon" type="button" id="admin-close" aria-label="Chiudi">✕</button></div>

      <h3 class="section-title">Stato</h3>
      <div class="kv">
        <span class="muted">Dati linee</span><span>${esc(status.gtfs.status)} · ${status.gtfs.routes ?? '—'} linee, ${status.gtfs.stops ?? '—'} fermate</span>
        <span class="muted">Ultima lettura feed</span><span>${fmt(status.feed.lastFetch)}${status.feed.lastError ? ` · <span class="error-text">${esc(status.feed.lastError)}</span>` : ''}</span>
        <span class="muted">Prossima lettura</span><span>${status.feed.nextFetch ? fmt(status.feed.nextFetch) : 'nessuna (nessuna linea seguita)'}</span>
        <span class="muted">Veicoli in servizio</span><span>${status.feed.vehicles}</span>
        <span class="muted">Storico tempi</span><span>${status.history.observations.toLocaleString('it-IT')} misure su ${status.history.segments.toLocaleString('it-IT')} tratti</span>
        <span class="muted">Ora del server</span><span>${esc(status.serverTime)}</span>
      </div>
      <div class="row"><button class="btn small" type="button" id="gtfs-update">Riscarica dati ATAC</button></div>

      <h3 class="section-title">Inviti</h3>
      <form class="row" id="invite-form">
        <input class="input grow" name="note" placeholder="Per chi è? (facoltativo)" maxlength="100">
        <select class="input" name="days" aria-label="Validità">
          <option value="1">1 giorno</option><option value="7" selected>7 giorni</option><option value="30">30 giorni</option>
        </select>
        <button class="btn primary" type="submit">Crea</button>
      </form>
      <table>
        <thead><tr><th>Codice</th><th>Nota</th><th>Stato</th><th></th></tr></thead>
        <tbody>
          ${invites.length === 0 ? '<tr><td colspan="4" class="muted">Nessun invito.</td></tr>' : invites.map((i) => `
            <tr>
              <td class="code">${esc(i.code)}</td>
              <td>${esc(i.note ?? '')}</td>
              <td class="small-text">${i.usedAt ? `Usato da ${esc(i.usedBy ?? '?')}` : i.expired ? '<span class="faint">Scaduto</span>' : `Valido fino al ${fmt(i.expiresAt)}`}</td>
              <td>${i.usedAt ? '' : `
                ${i.expired ? '' : `<button class="btn small" type="button" data-copy="${esc(i.code)}" title="Copia il link d'invito">🔗</button>`}
                <button class="btn small danger" type="button" data-revoke="${esc(i.code)}" title="Elimina">✕</button>`}
              </td>
            </tr>`).join('')}
        </tbody>
      </table>

      <h3 class="section-title">Utenti</h3>
      <table>
        <thead><tr><th>Email</th><th>Dal</th><th>Profili</th><th></th></tr></thead>
        <tbody>
          ${users.map((u) => `
            <tr>
              <td>${esc(u.email)}${u.isAdmin ? ' <span class="faint">(admin)</span>' : ''}</td>
              <td class="small-text">${fmt(u.createdAt)}</td>
              <td>${u.profiles}</td>
              <td>${u.isAdmin ? '' : `
                <button class="btn small" type="button" data-reset="${esc(u.id)}" title="Reimposta password">🔑</button>
                <button class="btn small danger" type="button" data-delete="${esc(u.id)}" data-email="${esc(u.email)}" title="Elimina">✕</button>`}
              </td>
            </tr>`).join('')}
        </tbody>
      </table>`;

    modal.querySelector('#admin-close').addEventListener('click', close);
    modal.querySelector('#gtfs-update').addEventListener('click', async () => {
      await api('/api/admin/gtfs/update', { method: 'POST' });
      toast('Download avviato: i nuovi dati saranno attivi tra un paio di minuti.');
    });
    modal.querySelector('#invite-form').addEventListener('submit', async (e) => {
      e.preventDefault();
      const created = await api('/api/admin/invites', { method: 'POST', body: { note: e.target.note.value, days: Number(e.target.days.value) } });
      await copyLink(created.code, toast);
      render();
    });
    modal.querySelectorAll('[data-copy]').forEach((b) => b.addEventListener('click', () => copyLink(b.dataset.copy, toast)));
    modal.querySelectorAll('[data-revoke]').forEach((b) => b.addEventListener('click', async () => {
      await api(`/api/admin/invites/${encodeURIComponent(b.dataset.revoke)}`, { method: 'DELETE' });
      render();
    }));
    modal.querySelectorAll('[data-reset]').forEach((b) => b.addEventListener('click', async () => {
      if (!confirm('Generare una nuova password temporanea per questo utente?')) return;
      const { password } = await api(`/api/admin/users/${encodeURIComponent(b.dataset.reset)}/reset-password`, { method: 'POST' });
      prompt('Password temporanea (comunicala all\'utente, potrà cambiarla dal menu):', password);
    }));
    modal.querySelectorAll('[data-delete]').forEach((b) => b.addEventListener('click', async () => {
      if (!confirm(`Eliminare l'account ${b.dataset.email} e tutti i suoi profili?`)) return;
      await api(`/api/admin/users/${encodeURIComponent(b.dataset.delete)}`, { method: 'DELETE' });
      render();
    }));
  }

  await render();
}

async function copyLink(code, toast) {
  const link = `${location.origin}/login.html?invito=${encodeURIComponent(code)}`;
  try {
    await navigator.clipboard.writeText(link);
    toast(`Link d'invito copiato: ${code}`);
  } catch {
    prompt('Copia questo link d\'invito:', link);
  }
}
