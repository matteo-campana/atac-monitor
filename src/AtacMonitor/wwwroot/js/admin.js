// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

import { api, esc } from './api.js';
import { track } from './stats.js';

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
        <span class="muted">Avvisi ATAC</span><span>${!status.alerts.enabled ? 'disattivati' : status.alerts.lastFetch
          ? `${status.alerts.active} attivi · letti ${fmt(status.alerts.lastFetch)}${status.alerts.lastError ? ` · <span class="error-text">${esc(status.alerts.lastError)}</span>` : ''}`
          : 'non ancora letti (si leggono mentre l\'app è in uso)'}</span>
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
              <td>${esc(u.email)}${u.isMe ? ' <span class="faint">(tu)</span>' : ''}${u.isAdmin ? ' <span class="faint">(admin)</span>' : ''}</td>
              <td class="small-text">${fmt(u.createdAt)}</td>
              <td>${u.profiles}</td>
              <td>${u.isMe ? '' : `
                <button class="btn small" type="button" data-admin="${esc(u.id)}" data-email="${esc(u.email)}" data-make="${!u.isAdmin}"
                  title="${u.isAdmin ? 'Togli i permessi di amministratore' : 'Rendi amministratore'}">${u.isAdmin ? '☆' : '⭐'}</button>
                <button class="btn small" type="button" data-reset="${esc(u.id)}" title="Reimposta password">🔑</button>
                ${u.isAdmin ? '' : `<button class="btn small danger" type="button" data-delete="${esc(u.id)}" data-email="${esc(u.email)}" title="Elimina">✕</button>`}`}
              </td>
            </tr>`).join('')}
        </tbody>
      </table>

      <div class="row section-row">
        <h3 class="section-title grow">Accuratezza delle stime</h3>
        <select class="input small" id="accuracy-days" aria-label="Periodo">
          <option value="7">Ultimi 7 giorni</option><option value="30">Ultimi 30 giorni</option>
        </select>
      </div>
      <div id="accuracy"><p class="muted small-text">Caricamento…</p></div>`;

    modal.querySelector('#admin-close').addEventListener('click', close);
    const daysSelect = modal.querySelector('#accuracy-days');
    daysSelect.addEventListener('change', () => loadAccuracy(modal.querySelector('#accuracy'), Number(daysSelect.value)));
    loadAccuracy(modal.querySelector('#accuracy'), Number(daysSelect.value));
    modal.querySelector('#gtfs-update').addEventListener('click', async () => {
      await api('/api/admin/gtfs/update', { method: 'POST' });
      toast('Download avviato: i nuovi dati saranno attivi tra un paio di minuti.');
    });
    modal.querySelector('#invite-form').addEventListener('submit', async (e) => {
      e.preventDefault();
      const created = await api('/api/admin/invites', { method: 'POST', body: { note: e.target.note.value, days: Number(e.target.days.value) } });
      track('crea-invito', { giorni: Number(e.target.days.value) });
      await copyLink(created.code, toast);
      render();
    });
    modal.querySelectorAll('[data-copy]').forEach((b) => b.addEventListener('click', () => copyLink(b.dataset.copy, toast)));
    modal.querySelectorAll('[data-revoke]').forEach((b) => b.addEventListener('click', async () => {
      await api(`/api/admin/invites/${encodeURIComponent(b.dataset.revoke)}`, { method: 'DELETE' });
      render();
    }));
    modal.querySelectorAll('[data-admin]').forEach((b) => b.addEventListener('click', async () => {
      const make = b.dataset.make === 'true';
      const question = make
        ? `Rendere amministratore ${b.dataset.email}? Potrà creare inviti, gestire gli utenti e vedere le statistiche.`
        : `Togliere i permessi di amministratore a ${b.dataset.email}?`;
      if (!confirm(question)) return;
      try {
        const result = await api(`/api/admin/users/${encodeURIComponent(b.dataset.admin)}/admin`, { method: 'POST', body: { isAdmin: make } });
        toast(result.warning ?? (make ? `${b.dataset.email} ora è amministratore.` : `${b.dataset.email} non è più amministratore.`));
      } catch (err) {
        toast(err.message);
      }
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

/** Secondi in forma leggibile: "45 s", "2,5 min". */
function fmtSec(sec) {
  const abs = Math.abs(sec);
  return abs < 90 ? `${Math.round(abs)} s` : `${(abs / 60).toLocaleString('it-IT', { maximumFractionDigits: 1 })} min`;
}

/** Tendenza: positiva se i bus arrivano più tardi della stima. */
function fmtBias(sec) {
  if (Math.abs(sec) < 15) return '<span class="faint">—</span>';
  return sec > 0 ? `+${fmtSec(sec)}` : `−${fmtSec(sec)}`;
}

function accuracyTable(title, rows) {
  if (rows.length === 0) return '';
  return `
    <div class="table-scroll"><table class="accuracy-table">
      <thead><tr><th>${esc(title)}</th><th title="Stime verificate">N.</th><th title="Metà delle stime sbaglia meno di così">Errore</th><th title="Ritardo (+) o anticipo (−) medio del bus rispetto alla stima">Tendenza</th><th title="Arrivi caduti nell'intervallo mostrato (es. 5–10 min)">Nell'int.</th></tr></thead>
      <tbody>${rows.map((r) => `
        <tr>
          <td>${esc(r.label)}</td>
          <td>${r.count.toLocaleString('it-IT')}</td>
          <td>${fmtSec(r.medianAbsSec)}</td>
          <td class="bias">${fmtBias(r.biasSec)}</td>
          <td class="${r.inIntervalPct >= 80 ? 'ok-text' : r.inIntervalPct >= 60 ? '' : 'error-text'}">${r.inIntervalPct.toLocaleString('it-IT')}%</td>
        </tr>`).join('')}
      </tbody>
    </table></div>`;
}

async function loadAccuracy(el, days) {
  el.innerHTML = '<p class="muted small-text">Caricamento…</p>';
  let data;
  try {
    data = await api(`/api/admin/accuracy?days=${days}`);
  } catch (err) {
    el.innerHTML = `<p class="error-text">${esc(err.message)}</p>`;
    return;
  }
  const { report } = data;
  const waiting = `${data.pending.toLocaleString('it-IT')} corse in attesa di passare dalla fermata`;
  if (report.total === 0) {
    el.innerHTML = `<p class="muted small-text">Nessun dato ancora. Le stime mostrate nell'app vengono confrontate con il
      passaggio reale del bus: i numeri compaiono dopo i primi passaggi (${waiting}).</p>`;
    return;
  }
  el.innerHTML = `
    <p class="small-text muted">${report.total.toLocaleString('it-IT')} stime verificate · ${waiting}
      · ${data.expired.toLocaleString('it-IT')} scartate perché il bus non è stato visto passare (da quando il server è acceso).</p>
    ${accuracyTable('Quanto mancava', report.byHorizon)}
    ${accuracyTable('Tipo di stima', report.byKind)}
    ${accuracyTable('Fascia oraria', report.byHour)}
    ${accuracyTable('Linea', report.byRoute)}
    <p class="small-text faint"><b>Errore</b>: metà delle stime sbaglia meno di così, tra arrivo stimato e arrivo reale
      (ricavato dal passaggio del bus). <b>Tendenza</b>: + vuol dire che i bus arrivano in media più tardi della stima,
      − prima. <b>Nell'int.</b>: quante volte l'arrivo è caduto nell'intervallo mostrato ("5–10 min"); per un intervallo
      onesto dovrebbe stare sopra l'80%. Le linee compaiono da 10 stime in su.</p>`;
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
