// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later

import { aboutHtml, api, loadAnalytics } from './api.js';
import { track } from './stats.js';

const loginForm = document.getElementById('login-form');
const registerForm = document.getElementById('register-form');
const tabLogin = document.getElementById('tab-login');
const tabRegister = document.getElementById('tab-register');

function showTab(register) {
  loginForm.hidden = register;
  registerForm.hidden = !register;
  tabLogin.classList.toggle('active', !register);
  tabRegister.classList.toggle('active', register);
  tabLogin.setAttribute('aria-selected', String(!register));
  tabRegister.setAttribute('aria-selected', String(register));
}

aboutHtml().then((html) => { document.getElementById('about').innerHTML = html; });
loadAnalytics();

tabLogin.addEventListener('click', () => showTab(false));
tabRegister.addEventListener('click', () => showTab(true));

// Link d'invito: /login.html?invito=ABCDE-FGHJK
const invite = new URLSearchParams(location.search).get('invito');
if (invite) {
  registerForm.inviteCode.value = invite;
  showTab(true);
  checkInvite();
}
registerForm.inviteCode.addEventListener('change', checkInvite);

/** Controlla subito l'invito: se è personale, l'email è già decisa e non si può cambiare. */
async function checkInvite() {
  const errorEl = document.getElementById('register-error');
  const hint = document.getElementById('invite-email-hint');
  const code = registerForm.inviteCode.value.trim();
  const email = registerForm.email;
  if (email.readOnly) {
    email.readOnly = false;
    email.value = '';
  }
  hint.hidden = true;
  errorEl.hidden = true;
  if (!code) return;
  try {
    const info = await api(`/api/auth/invite/${encodeURIComponent(code)}`, { redirectOn401: false });
    if (info.email) {
      email.value = info.email;
      email.readOnly = true;
      hint.hidden = false;
    }
  } catch (err) {
    errorEl.textContent = err.message;
    errorEl.hidden = false;
  }
}

// Già autenticato? Vai all'app.
api('/api/auth/me', { redirectOn401: false }).then(() => location.replace('/')).catch(() => {});

async function submit(form, errorEl, path, body, event) {
  errorEl.hidden = true;
  const button = form.querySelector('button[type=submit]');
  button.disabled = true;
  try {
    await api(path, { method: 'POST', body, redirectOn401: false });
    await track(event);
    location.replace('/');
  } catch (err) {
    errorEl.textContent = err.message;
    errorEl.hidden = false;
  } finally {
    button.disabled = false;
  }
}

loginForm.addEventListener('submit', (e) => {
  e.preventDefault();
  submit(loginForm, document.getElementById('login-error'), '/api/auth/login', {
    email: loginForm.email.value,
    password: loginForm.password.value,
    remember: loginForm.remember.checked,
  }, 'login');
});

registerForm.addEventListener('submit', (e) => {
  e.preventDefault();
  submit(registerForm, document.getElementById('register-error'), '/api/auth/register', {
    inviteCode: registerForm.inviteCode.value,
    email: registerForm.email.value,
    password: registerForm.password.value,
  }, 'registrazione');
});
