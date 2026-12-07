// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

import { api, esc, loadAnalytics } from './api.js';
import { track } from './stats.js';

/*
 * Pagina di amministrazione (/admin.html): inviti, utenti e stato del sistema.
 * Le API sono protette lato server: qui si controlla solo per reindirizzare chi non è admin.
 */

const $ = (id) => document.getElementById(id);
const fmt = (iso) => (iso ? new Date(iso).toLocaleString('it-IT', { dateStyle: 'short', timeStyle: 'short' }) : '—');
const TABS = ['inviti', 'utenti', 'sistema'];
const STATUS = {
  attivo: ['Attivo', 'ok'],
  esaurito: ['Completo', 'muted'],
  scaduto: ['Scaduto', 'muted'],
  disattivato: ['Disattivato', 'bad'],
};

const state = {
  mail: null, // configurazione dell'invio email (/api/admin/mail)
  lists: null, // mailing list di Mailgun, lette quando servono
  invites: [],
  filter: 'attivi',
  open: new Set(), // inviti con i dettagli aperti
  kind: 'personale', // tipo di invito nel modulo
  maxUsesTouched: false,
};

let toastTimer;
function toast(text) {
  const el = $('toast');
  el.textContent = text;
  el.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { el.hidden = true; }, 3500);
}

async function init() {
  loadAnalytics();
  let me;
  try {
    me = await api('/api/auth/me');
  } catch {
    return; // api() porta già alla pagina di accesso
  }
  if (!me.isAdmin) {
    location.replace('/');
    return;
  }
  $('admin-loading').hidden = true;
  document.querySelectorAll('[data-tab]').forEach((b) => b.addEventListener('click', () => { location.hash = b.dataset.tab; }));
  window.addEventListener('hashchange', showTab);
  showTab();
}

function showTab() {
  const name = location.hash.slice(1);
  const tab = TABS.includes(name) ? name : 'inviti';
  document.querySelectorAll('[data-tab]').forEach((b) => {
    const active = b.dataset.tab === tab;
    b.classList.toggle('active', active);
    b.setAttribute('aria-selected', String(active));
  });
  for (const t of TABS) $(`tab-${t}`).hidden = t !== tab;
  if (tab === 'inviti') showInvites();
  else if (tab === 'utenti') showUsers();
  else showSystem();
}

async function mailConfig() {
  state.mail ??= await api('/api/admin/mail');
  return state.mail;
}

// ---------- Inviti ----------

async function showInvites() {
  const panel = $('tab-inviti');
  if (!panel.dataset.ready) {
    let mail;
    try {
      mail = await mailConfig();
    } catch (err) {
      panel.innerHTML = `<p class="error-text">${esc(err.message)}</p>`;
      return;
    }
    panel.innerHTML = `${inviteFormHtml(mail)}
      <div class="card">
        <div class="row card-head">
          <h2 class="grow">Inviti</h2>
          <div class="segmented small" role="radiogroup" aria-label="Filtro">
            <button type="button" data-filter="attivi">Attivi</button>
            <button type="button" data-filter="tutti">Tutti</button>
          </div>
        </div>
        <div id="invite-list"><p class="muted small-text">Caricamento…</p></div>
      </div>`;
    panel.dataset.ready = '1';
    bindInviteForm(panel);
    panel.querySelectorAll('[data-filter]').forEach((b) => b.addEventListener('click', () => {
      state.filter = b.dataset.filter;
      renderInviteList();
    }));
  }
  await loadInvites();
}

async function loadInvites() {
  try {
    state.invites = await api('/api/admin/invites');
  } catch (err) {
    $('invite-list').innerHTML = `<p class="error-text">${esc(err.message)}</p>`;
    return;
  }
  renderInviteList();
}

function inviteFormHtml(mail) {
  const noMail = 'Invio email non configurato: crea l\'invito e manda tu il link (vedi la scheda Sistema).';
  return `
    <div class="card">
      <h2>Nuovo invito</h2>
      <div class="segmented" role="radiogroup" aria-label="Tipo di invito">
        <button type="button" data-kind="personale" class="active">Per una persona</button>
        <button type="button" data-kind="link">Per più persone</button>
      </div>
      <form id="invite-form" class="form-grid" novalidate>
        <label data-kind-field="personale">Email della persona <span class="faint">(facoltativa)</span>
          <input class="input" type="email" name="email" maxlength="256" placeholder="nome@esempio.it" autocomplete="off" ${mail.enabled ? '' : 'disabled'}>
          <span class="hint">${mail.enabled
    ? 'Se la scrivi, l\'invito parte subito per email e vale solo per questo indirizzo.'
    : noMail}</span>
        </label>
        <label data-kind-field="link" hidden>Numero massimo di persone
          <input class="input" type="number" name="maxUses" min="2" max="500" value="10" required>
          <span class="hint">Il link smette di funzionare quando si sono registrate tutte.</span>
        </label>
        <label data-kind-field="link" hidden>Invia a una mailing list <span class="faint">(facoltativo)</span>
          <input class="input" type="email" name="mailingList" list="mailing-lists" maxlength="256" placeholder="amici@mg.tuodominio.it" autocomplete="off" ${mail.enabled ? '' : 'disabled'}>
          <datalist id="mailing-lists"></datalist>
          <span class="hint" id="list-hint">${mail.enabled
    ? 'Indirizzo di una mailing list di Mailgun: l\'email con il link arriva a tutti gli iscritti.'
    : noMail}</span>
        </label>
        <label>Durata
          <select class="input" name="days">
            <option value="1">1 giorno</option><option value="3">3 giorni</option><option value="7" selected>7 giorni</option>
            <option value="14">14 giorni</option><option value="30">30 giorni</option><option value="90">90 giorni</option>
          </select>
        </label>
        <label>Nota <span class="faint">(facoltativa, la vedi solo tu)</span>
          <input class="input" name="note" maxlength="100" placeholder="Per chi è?">
        </label>
        <p class="error-text small-text" id="invite-error" role="alert" hidden></p>
        <div class="form-actions"><button class="btn primary" type="submit" id="invite-submit">Crea invito</button></div>
      </form>
      <div id="invite-result" aria-live="polite"></div>
    </div>`;
}

function bindInviteForm(panel) {
  const form = $('invite-form');
  const updateSubmit = () => {
    const email = state.kind === 'personale' && form.email.value.trim();
    const list = state.kind === 'link' && form.mailingList.value.trim();
    $('invite-submit').textContent = email ? 'Crea e invia per email' : list ? 'Crea e invia alla lista' : 'Crea invito';
  };
  panel.querySelectorAll('[data-kind]').forEach((b) => b.addEventListener('click', () => {
    state.kind = b.dataset.kind;
    panel.querySelectorAll('[data-kind]').forEach((x) => x.classList.toggle('active', x === b));
    panel.querySelectorAll('[data-kind-field]').forEach((f) => { f.hidden = f.dataset.kindField !== state.kind; });
    if (state.kind === 'link') loadMailingLists();
    updateSubmit();
  }));
  form.email.addEventListener('input', updateSubmit);
  form.maxUses.addEventListener('input', () => { state.maxUsesTouched = true; });
  form.mailingList.addEventListener('input', () => {
    updateSubmit();
    // Scegliendo una lista, propone come limite il numero dei suoi iscritti.
    const list = state.lists?.find((l) => l.address.toLowerCase() === form.mailingList.value.trim().toLowerCase());
    if (list && list.members > 0 && !state.maxUsesTouched) form.maxUses.value = Math.min(500, Math.max(2, list.members));
  });

  form.addEventListener('submit', async (e) => {
    e.preventDefault();
    const error = $('invite-error');
    error.hidden = true;
    const personal = state.kind === 'personale';
    const body = {
      days: Number(form.days.value),
      note: form.note.value,
      maxUses: personal ? 1 : Number(form.maxUses.value),
      email: personal ? form.email.value.trim() || null : null,
      mailingList: personal ? null : form.mailingList.value.trim() || null,
    };
    const submit = $('invite-submit');
    submit.disabled = true;
    let created;
    try {
      created = await api('/api/admin/invites', { method: 'POST', body });
    } catch (err) {
      error.textContent = err.message;
      error.hidden = false;
      return;
    } finally {
      submit.disabled = false;
    }
    track('crea-invito', {
      giorni: body.days,
      tipo: personal ? 'personale' : 'link',
      invio: body.email ? 'persona' : body.mailingList ? 'lista' : 'nessuno',
    });
    showResult(created, body.email ?? body.mailingList);
    form.email.value = '';
    form.note.value = '';
    updateSubmit();
    await loadInvites();
  });
}

async function loadMailingLists() {
  if (!state.mail?.enabled || state.lists) return;
  try {
    state.lists = await api('/api/admin/mail/lists');
  } catch (err) {
    state.lists = [];
    $('list-hint').innerHTML = `<span class="warn-text">Non riesco a leggere le liste da Mailgun (${esc(err.message)}). Puoi comunque scrivere l'indirizzo.</span>`;
    return;
  }
  $('mailing-lists').innerHTML = state.lists.map((l) =>
    `<option value="${esc(l.address)}">${esc(l.name ?? l.address)} · ${l.members} iscritti</option>`).join('');
}

function showResult(created, recipient) {
  const sent = recipient && !created.emailError;
  $('invite-result').innerHTML = `
    <div class="notice ${created.emailError ? 'warn' : 'ok'}">
      <p><b>Invito creato.</b> ${sent ? `Email inviata a ${esc(recipient)}.` : ''}
        ${created.emailError ? `<br>L'email non è partita: ${esc(created.emailError)} Puoi riprovare con ✉ dall'elenco oppure mandare tu il link.` : ''}</p>
      <div class="row">
        <input class="input grow code" readonly value="${esc(created.link)}" aria-label="Link d'invito">
        <button class="btn small" type="button" data-copy-link="${esc(created.link)}">Copia link</button>
      </div>
    </div>`;
  const copyButton = $('invite-result').querySelector('[data-copy-link]');
  copyButton.addEventListener('click', () => copyLink(copyButton.dataset.copyLink));
  if (!recipient) copyLink(created.link);
}

function renderInviteList() {
  document.querySelectorAll('[data-filter]').forEach((b) => b.classList.toggle('active', b.dataset.filter === state.filter));
  const invites = state.filter === 'attivi' ? state.invites.filter((i) => i.status === 'attivo') : state.invites;
  const el = $('invite-list');
  if (invites.length === 0) {
    el.innerHTML = `<p class="muted small-text">${state.filter === 'attivi' && state.invites.length > 0
      ? 'Nessun invito attivo. Scegli "Tutti" per vedere quelli usati o scaduti.' : 'Nessun invito.'}</p>`;
    return;
  }
  el.innerHTML = `
    <div class="table-scroll"><table class="data-table invites-table">
      <thead><tr><th>Codice</th><th>Tipo</th><th>Iscritti</th><th>Scadenza</th><th>Stato</th><th><span class="sr-only">Azioni</span></th></tr></thead>
      <tbody>${invites.map(inviteRowHtml).join('')}</tbody>
    </table></div>`;
  // La Content-Security-Policy non ammette attributi style nell'HTML: la larghezza si imposta da qui.
  el.querySelectorAll('.meter span').forEach((bar) => { bar.style.width = `${bar.dataset.pct}%`; });

  el.querySelectorAll('[data-toggle]').forEach((b) => b.addEventListener('click', () => {
    const code = b.dataset.toggle;
    if (state.open.has(code)) state.open.delete(code); else state.open.add(code);
    renderInviteList();
  }));
  el.querySelectorAll('[data-copy-link]').forEach((b) => b.addEventListener('click', () => copyLink(b.dataset.copyLink)));
  el.querySelectorAll('[data-send]').forEach((b) => b.addEventListener('click', async () => {
    const invite = state.invites.find((i) => i.code === b.dataset.send);
    if (!confirm(`Inviare di nuovo l'email d'invito a ${invite.email ?? invite.mailingList}?`)) return;
    b.disabled = true;
    try {
      await api(`/api/admin/invites/${encodeURIComponent(invite.code)}/send`, { method: 'POST' });
      toast(`Email inviata a ${invite.email ?? invite.mailingList}.`);
    } catch (err) {
      toast(err.message);
    }
    await loadInvites();
  }));
  el.querySelectorAll('[data-remove]').forEach((b) => b.addEventListener('click', async () => {
    const invite = state.invites.find((i) => i.code === b.dataset.remove);
    const question = invite.useCount === 0
      ? `Eliminare l'invito ${invite.code}? Il link smetterà di funzionare.`
      : `Disattivare il link ${invite.code}? Nessun altro potrà registrarsi; chi l'ha già usato resta iscritto.`;
    if (!confirm(question)) return;
    try {
      await api(`/api/admin/invites/${encodeURIComponent(invite.code)}`, { method: 'DELETE' });
    } catch (err) {
      toast(err.message);
    }
    await loadInvites();
  }));
}

function inviteRowHtml(i) {
  const [label, tone] = STATUS[i.status] ?? [i.status, 'muted'];
  const open = state.open.has(i.code);
  const personal = i.maxUses === 1;
  const recipient = i.email ?? i.mailingList;
  const active = i.status === 'attivo';
  const pct = Math.round((i.useCount / i.maxUses) * 100);
  const actions = [
    active ? `<button class="btn small" type="button" data-copy-link="${esc(i.link)}" title="Copia il link d'invito" aria-label="Copia il link d'invito">🔗</button>` : '',
    active && recipient && state.mail?.enabled ? `<button class="btn small" type="button" data-send="${esc(i.code)}" title="Invia di nuovo l'email" aria-label="Invia di nuovo l'email">✉</button>` : '',
    i.useCount === 0
      ? `<button class="btn small danger" type="button" data-remove="${esc(i.code)}" title="Elimina" aria-label="Elimina">✕</button>`
      : active ? `<button class="btn small danger" type="button" data-remove="${esc(i.code)}" title="Disattiva" aria-label="Disattiva">⏻</button>` : '',
  ].join('');
  return `
    <tr class="${open ? 'open' : ''}">
      <td>
        <button class="link-btn code" type="button" data-toggle="${esc(i.code)}" aria-expanded="${open}" title="Mostra i dettagli">${open ? '▾' : '▸'} ${esc(i.code)}</button>
        ${i.note ? `<div class="small-text muted ellipsis">${esc(i.note)}</div>` : ''}
      </td>
      <td>
        ${personal ? 'Personale' : 'Più persone'}
        ${recipient ? `<div class="small-text muted ellipsis" title="${esc(recipient)}">✉ ${esc(recipient)}</div>` : ''}
      </td>
      <td data-label="Iscritti">
        <span class="nowrap">${i.useCount} / ${i.maxUses}</span>
        ${personal ? '' : `<div class="meter" aria-hidden="true"><span data-pct="${pct}"></span></div>`}
      </td>
      <td class="small-text nowrap" data-label="Scade">${fmt(i.expiresAt)}</td>
      <td>
        <span class="badge ${tone}">${label}</span>
        ${i.emailError && active ? '<span class="badge warn" title="L\'ultima email non è partita">email non inviata</span>' : ''}
      </td>
      <td class="actions">${actions}</td>
    </tr>
    ${open ? `<tr class="details"><td colspan="6">${inviteDetailsHtml(i)}</td></tr>` : ''}`;
}

function inviteDetailsHtml(i) {
  const emailStatus = !(i.email ?? i.mailingList) ? 'non inviata: il link va mandato a mano'
    : i.emailError ? `<span class="error-text">non inviata: ${esc(i.emailError)}</span>${i.emailSentAt ? ` (ultimo invio riuscito ${fmt(i.emailSentAt)})` : ''}`
      : i.emailSentAt ? `inviata il ${fmt(i.emailSentAt)}` : 'non ancora inviata';
  const registrations = i.redemptions.length === 0
    ? '<p class="muted small-text">Nessuna registrazione ancora.</p>'
    : `<ol class="registrations">${i.redemptions.map((r) => `
        <li><span>${esc(r.accountEmail ?? (r.email || 'indirizzo sconosciuto'))}</span>
          <span class="small-text muted">${fmt(r.redeemedAt)}${r.accountDeleted ? ' · account eliminato' : ''}</span></li>`).join('')}
      </ol>`;
  return `
    <div class="kv">
      <span class="muted">Creato</span><span>${fmt(i.createdAt)}${i.createdBy ? ` da ${esc(i.createdBy)}` : ''}</span>
      <span class="muted">Valido fino al</span><span>${fmt(i.expiresAt)}</span>
      ${i.revokedAt ? `<span class="muted">Disattivato</span><span>${fmt(i.revokedAt)}</span>` : ''}
      <span class="muted">Per</span><span>${i.email ? `solo ${esc(i.email)}` : i.mailingList ? `iscritti a ${esc(i.mailingList)}, massimo ${i.maxUses}` : i.maxUses === 1 ? 'una persona' : `massimo ${i.maxUses} persone`}</span>
      <span class="muted">Email</span><span>${emailStatus}</span>
      ${i.status === 'attivo' ? `<span class="muted">Link</span><span class="code break">${esc(i.link)}</span>` : ''}
    </div>
    <h3 class="section-title">Registrati (${i.useCount})</h3>
    ${registrations}`;
}

async function copyLink(link) {
  try {
    await navigator.clipboard.writeText(link);
    toast('Link d\'invito copiato negli appunti.');
  } catch {
    prompt('Copia questo link d\'invito:', link);
  }
}

// ---------- Utenti ----------

async function showUsers() {
  const panel = $('tab-utenti');
  let users, mail;
  try {
    [users, mail] = await Promise.all([api('/api/admin/users'), mailConfig()]);
  } catch (err) {
    panel.innerHTML = `<p class="error-text">${esc(err.message)}</p>`;
    return;
  }
  panel.innerHTML = `
    <div class="card">
      <h2>Utenti <span class="faint">(${users.length})</span></h2>
      <div class="table-scroll"><table class="data-table">
        <thead><tr><th>Email</th><th>Dal</th><th>Profili</th><th>Invito</th><th><span class="sr-only">Azioni</span></th></tr></thead>
        <tbody>
          ${users.map((u) => `
            <tr>
              <td>${esc(u.email)}${u.isMe ? ' <span class="faint">(tu)</span>' : ''}${u.isAdmin ? ' <span class="badge muted">admin</span>' : ''}</td>
              <td class="small-text nowrap" data-label="Dal">${fmt(u.createdAt)}</td>
              <td data-label="Profili">${u.profiles}</td>
              <td class="small-text code" data-label="Invito">${u.invitedWith ? esc(u.invitedWith) : '<span class="faint">—</span>'}</td>
              <td class="actions">${u.isMe ? '' : `
                <button class="btn small" type="button" data-admin="${esc(u.id)}" data-email="${esc(u.email)}" data-make="${!u.isAdmin}"
                  title="${u.isAdmin ? 'Togli i permessi di amministratore' : 'Rendi amministratore'}">${u.isAdmin ? '☆' : '⭐'}</button>
                ${mail.enabled ? `<button class="btn small" type="button" data-send-reset="${esc(u.id)}" data-email="${esc(u.email)}" title="Manda per email il link per scegliere una nuova password" aria-label="Manda il link per una nuova password">✉</button>` : ''}
                <button class="btn small" type="button" data-reset="${esc(u.id)}" title="Nuova password temporanea" aria-label="Nuova password temporanea">🔑</button>
                ${u.isAdmin ? '' : `<button class="btn small danger" type="button" data-delete="${esc(u.id)}" data-email="${esc(u.email)}" title="Elimina account" aria-label="Elimina account">✕</button>`}`}
              </td>
            </tr>`).join('')}
        </tbody>
      </table></div>
    </div>`;

  panel.querySelectorAll('[data-admin]').forEach((b) => b.addEventListener('click', async () => {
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
    showUsers();
  }));
  panel.querySelectorAll('[data-reset]').forEach((b) => b.addEventListener('click', async () => {
    if (!confirm('Generare una nuova password temporanea per questo utente?')) return;
    try {
      const { password } = await api(`/api/admin/users/${encodeURIComponent(b.dataset.reset)}/reset-password`, { method: 'POST' });
      prompt('Password temporanea (comunicala all\'utente, potrà cambiarla dal menu):', password);
    } catch (err) {
      toast(err.message);
    }
  }));
  panel.querySelectorAll('[data-send-reset]').forEach((b) => b.addEventListener('click', async () => {
    if (!confirm(`Mandare a ${b.dataset.email} un'email con il link per scegliere una nuova password? La password attuale resta valida finché non la cambia.`)) return;
    b.disabled = true;
    try {
      const { to } = await api(`/api/admin/users/${encodeURIComponent(b.dataset.sendReset)}/send-reset`, { method: 'POST' });
      toast(`Link inviato a ${to}: vale un'ora.`);
    } catch (err) {
      toast(err.message);
    } finally {
      b.disabled = false;
    }
  }));
  panel.querySelectorAll('[data-delete]').forEach((b) => b.addEventListener('click', async () => {
    if (!confirm(`Eliminare l'account ${b.dataset.email} e tutti i suoi profili?`)) return;
    try {
      await api(`/api/admin/users/${encodeURIComponent(b.dataset.delete)}`, { method: 'DELETE' });
    } catch (err) {
      toast(err.message);
    }
    showUsers();
  }));
}

// ---------- Sistema ----------

async function showSystem() {
  const panel = $('tab-sistema');
  let status, mail;
  try {
    [status, mail] = await Promise.all([api('/api/admin/status'), mailConfig()]);
  } catch (err) {
    panel.innerHTML = `<p class="error-text">${esc(err.message)}</p>`;
    return;
  }
  panel.innerHTML = `
    <div class="card">
      <h2>Stato</h2>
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
      <div class="form-actions"><button class="btn small" type="button" id="gtfs-update">Riscarica dati ATAC</button></div>
    </div>

    <div class="card">
      <h2>Email (Mailgun)</h2>
      ${mail.enabled ? `
        <div class="kv">
          <span class="muted">Stato</span><span class="ok-text">Attivo</span>
          <span class="muted">Dominio</span><span>${esc(mail.domain)} · regione ${esc(mail.region)}</span>
          <span class="muted">Mittente</span><span>${esc(mail.from)}</span>
          <span class="muted">Password dimenticata</span><span>${mail.passwordReset
    ? 'Attivo: dalla pagina di accesso chiunque può chiedere il link per email'
    : '<span class="warn-text">Spento: serve PUBLIC_URL nel .env, perché il link nell\'email non può fidarsi dell\'indirizzo della richiesta.</span>'}</span>
          <span class="muted">Link negli inviti</span><span class="break">${esc(mail.baseUrl)}${mail.publicUrlConfigured ? ''
    : '<br><span class="small-text warn-text">Preso dall\'indirizzo con cui hai aperto questa pagina. Per fissarlo imposta PUBLIC_URL nel .env.</span>'}</span>
        </div>
        <div class="form-actions"><button class="btn small" type="button" id="mail-test">Invia un'email di prova a me</button></div>`
    : `<p class="small-text">Spento. Per inviare gli inviti per email imposta <span class="code">MAILGUN_API_KEY</span>,
        <span class="code">MAILGUN_DOMAIN</span> e <span class="code">MAILGUN_REGION</span> nel <span class="code">.env</span>
        e riavvia (vedi "Inviti per email" nel README). Senza, gli inviti funzionano lo stesso: copi il link e lo mandi tu.</p>`}
    </div>

    <div class="card">
      <div class="row card-head">
        <h2 class="grow">Accuratezza delle stime</h2>
        <select class="input small" id="accuracy-days" aria-label="Periodo">
          <option value="7">Ultimi 7 giorni</option><option value="30">Ultimi 30 giorni</option>
        </select>
      </div>
      <div id="accuracy"><p class="muted small-text">Caricamento…</p></div>
    </div>`;

  $('gtfs-update').addEventListener('click', async () => {
    await api('/api/admin/gtfs/update', { method: 'POST' });
    toast('Download avviato: i nuovi dati saranno attivi tra un paio di minuti.');
  });
  $('mail-test')?.addEventListener('click', async () => {
    const button = $('mail-test');
    button.disabled = true;
    try {
      const { to } = await api('/api/admin/mail/test', { method: 'POST' });
      toast(`Email di prova inviata a ${to}: controlla la posta (anche lo spam).`);
    } catch (err) {
      toast(err.message);
    } finally {
      button.disabled = false;
    }
  });
  const daysSelect = $('accuracy-days');
  daysSelect.addEventListener('change', () => loadAccuracy($('accuracy'), Number(daysSelect.value)));
  loadAccuracy($('accuracy'), Number(daysSelect.value));
}

// ---------- Accuratezza delle stime ----------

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

init();
