# Email con Mailgun

L'invio di email è **facoltativo e spento di default**. Senza, gli inviti funzionano lo stesso: copi il link
e lo mandi tu. Con [Mailgun](https://www.mailgun.com):

- l'app invia lei gli **inviti** con il link di registrazione, a una persona o a una **mailing list**;
- chi ha dimenticato la password può sceglierne una nuova da solo con **"Password dimenticata?"**;
- l'amministratore può mandare a un utente il link per una nuova password (✉ in **Utenti**).

L'app contatta Mailgun **solo dal server** e solo quando un amministratore invia un invito o un'email di prova,
o quando qualcuno chiede il link per una nuova password.

## Cosa si attiva con quali impostazioni

| Funzione | `MAILGUN_*` | `PUBLIC_URL` |
|---|---|---|
| Inviti per email a una persona o a una mailing list | ✅ serve | consigliato (altrimenti si usa l'indirizzo con cui apri il pannello) |
| Email di prova da Amministrazione → Sistema | ✅ serve | — |
| ✉ "manda il link per una nuova password" in Utenti | ✅ serve | ✅ serve |
| "Password dimenticata?" nella pagina di accesso | ✅ serve | ✅ serve |

## Configurazione

1. In Mailgun verifica un dominio di invio (*Sending → Domains*), per esempio `mg.tuodominio.it`.
2. Crea una chiave API (*Account → API Keys*). Nota la **regione** dell'account: EU o US.
3. Nel `.env`:
   ```bash
   PUBLIC_URL=https://bus.tuodominio.it
   MAILGUN_API_KEY=la-tua-chiave
   MAILGUN_DOMAIN=mg.tuodominio.it
   MAILGUN_REGION=eu
   MAIL_FROM=Bus Roma <inviti@tuodominio.it>   # facoltativo
   ```
4. `docker compose up -d`. Nel log compare `Invio email attivo con Mailgun`.
5. In **Amministrazione → Sistema** premi **"Invia un'email di prova a me"**.

`PUBLIC_URL` non è obbligatorio per gli inviti (senza, il link usa l'indirizzo con cui l'amministratore ha
aperto il pannello), ma **è obbligatorio per "Password dimenticata?"**.

## Inviti per email

In **Amministrazione → Inviti**:

- **Per una persona**: scrivi la sua email. Riceve un link personale che vale una sola volta e solo per
  quell'indirizzo.
- **Per più persone**: scegli quante persone al massimo e, se vuoi, una **mailing list** di Mailgun
  (*Send → Mailing lists*). L'email arriva a tutti gli iscritti; l'elenco delle liste e il numero di iscritti
  si leggono da Mailgun, e il limite di persone si propone uguale agli iscritti.

Il messaggio è lo stesso per tutti. Se l'invio non riesce l'invito resta valido: appare come "email non
inviata" e puoi riprovare con ✉. Il **tracciamento di aperture e clic** di Mailgun è disattivato, così i link
portano direttamente all'app.

## Password dimenticata

Con Mailgun **e** `PUBLIC_URL` configurati, nella pagina di accesso compare **"Password dimenticata?"**:

1. si scrive l'email dell'account e arriva un link per scegliere una nuova password;
2. il link vale **un'ora** e **una sola volta**; dopo il cambio si entra subito nell'app e le sessioni aperte
   sugli altri dispositivi si chiudono entro un minuto;
3. se l'account era bloccato per troppi tentativi falliti, viene sbloccato.

```mermaid
sequenceDiagram
    autonumber
    actor U as Utente
    participant A as Bus Roma
    participant M as Mailgun
    U->>A: "Password dimenticata?" + email
    A->>A: limite: 20 richieste/min per IP,<br>1 email ogni 5 min per account
    alt l'account esiste
        A->>M: email con PUBLIC_URL/reset-password.html#u=…&t=…
        M-->>U: email "Reimposta la password di Bus Roma"
    end
    A-->>U: risposta sempre uguale, che l'account esista o no
    U->>A: apre il link (entro 1 ora) e sceglie la nuova password
    A->>A: verifica il token (una volta sola), sblocca l'account,<br>chiude le altre sessioni entro 1 minuto
    A-->>U: accesso all'app
```

Accorgimenti di sicurezza:

- la risposta è **sempre la stessa**, che l'email abbia un account o no: la pagina non rivela chi è registrato;
- al massimo **un'email ogni 5 minuti per account**, oltre al limite di 20 richieste al minuto per IP;
- il link usa sempre `PUBLIC_URL`, mai l'indirizzo della richiesta: altrimenti un malintenzionato potrebbe
  falsificare l'intestazione `Host` e farsi mandare nell'email di un altro un link al proprio sito;
- utente e token stanno **dopo il `#`** del link, quindi non finiscono nei log del proxy né nelle statistiche.

## Problemi

| Messaggio o sintomo | Soluzione |
|---|---|
| "Mailgun ha rifiutato la chiave API" | Controlla `MAILGUN_API_KEY` e che `MAILGUN_REGION` sia quella dell'account (`eu` per gli account europei). |
| "Mailgun non trova il dominio" | `MAILGUN_DOMAIN` dev'essere il dominio di invio verificato su Mailgun. |
| Nessun errore ma l'email non arriva | Guarda lo spam e i log di Mailgun (*Send → Logs*). Con un dominio *sandbox* Mailgun consegna solo ai destinatari autorizzati. |
| Il link nell'email porta all'indirizzo sbagliato | Imposta `PUBLIC_URL`. |
| "Password dimenticata?" non compare | Servono sia Mailgun sia `PUBLIC_URL`; il log all'avvio dice cosa manca. |
