// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

import { aboutHtml, api, loadAnalytics } from './api.js';
import { track } from './stats.js';

/*
 * Pagina del link "Password dimenticata": /reset-password.html#u=<id utente>&t=<token>.
 * I dati stanno dopo "#", quindi non arrivano al server con la pagina né finiscono nelle statistiche.
 */

const form = document.getElementById('reset-form');
const errorEl = document.getElementById('reset-error');
const params = new URLSearchParams(location.hash.slice(1));
const userId = params.get('u');
const token = params.get('t');

aboutHtml().then((html) => { document.getElementById('about').innerHTML = html; });
loadAnalytics();

function showError(message) {
  errorEl.textContent = message;
  errorEl.hidden = false;
}

if (!userId || !token) {
  showError('Il link è incompleto: aprilo di nuovo dall\'email, oppure chiedine uno nuovo da "Password dimenticata?".');
  form.querySelector('button[type=submit]').disabled = true;
}

form.addEventListener('submit', async (e) => {
  e.preventDefault();
  errorEl.hidden = true;
  if (form.password.value !== form.confirm.value) {
    showError('Le due password non coincidono.');
    return;
  }
  const button = form.querySelector('button[type=submit]');
  button.disabled = true;
  try {
    await api('/api/auth/reset-password', {
      method: 'POST',
      body: { userId, token, password: form.password.value },
      redirectOn401: false,
    });
    await track('password-reimpostata');
    // Il token è già usato: lo si toglie dalla cronologia del browser.
    history.replaceState(null, '', location.pathname);
    location.replace('/');
  } catch (err) {
    showError(err.message);
    button.disabled = false;
  }
});
