# Amministrazione

La pagina di amministrazione si apre dal **menu ☰ → Amministrazione** (indirizzo `/admin.html`) ed è
visibile solo agli amministratori. Ha tre schede:

| Scheda | A cosa serve |
|---|---|
| [Inviti](#inviti) | Creare link di registrazione, per una persona o per un gruppo, e vedere chi li ha usati. |
| [Utenti](#utenti) | Promuovere amministratori, reimpostare password, eliminare account. |
| [Sistema](#sistema) | Stato dei dati ATAC e del feed, email, accuratezza delle stime. |

## Il primo amministratore

Si crea al primo avvio da `ADMIN_EMAIL` e `ADMIN_PASSWORD` (vedi [[Configurazione]]), insieme a un profilo
"Il mio profilo". A ogni riavvio quell'account **torna amministratore** se gli erano stati tolti i
permessi: è l'accesso di emergenza. La password invece non viene mai riscritta dal `.env`.

## Inviti

Bus Roma non ha registrazione libera: ogni account nasce da un invito.

<p align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/admin-invites.webp" width="800" alt="Scheda Inviti: nuovo invito per più persone ed elenco degli inviti con gli iscritti"></p>

### Quale invito scegliere

```mermaid
flowchart TD
    A{"Quante persone?"} -- "una" --> B{"Conosci la sua email<br>e Mailgun è attivo?"}
    A -- "un gruppo" --> C{"Hai una mailing list<br>su Mailgun?"}
    B -- sì --> B1["Per una persona + email<br>→ parte l'email, vale solo per quell'indirizzo"]
    B -- no --> B2["Per una persona senza email<br>→ copi il link e lo mandi tu"]
    C -- sì --> C1["Per più persone + mailing list<br>→ l'email arriva a tutti gli iscritti"]
    C -- no --> C2["Per più persone<br>→ un link da condividere (es. in un gruppo)"]
```

| Tipo | Vale per | Note |
|---|---|---|
| **Per una persona** | 1 registrazione | Se indichi un'email, l'invito parte per email e vale **solo per quell'indirizzo**: nella pagina di registrazione l'email è già compilata e non si può cambiare. |
| **Per più persone** | fino a N registrazioni (max 500) | Un unico link da condividere, per esempio in un gruppo. Con Mailgun può partire verso una **mailing list**. |

- Durata: da 1 a 90 giorni (default 7). Puoi aggiungere una nota (max 100 caratteri) per ricordarti a chi
  l'hai mandato.
- Senza email il link viene **copiato negli appunti** e lo mandi tu.
- Stato di ogni invito: **attivo**, **esaurito**, **scaduto** o **disattivato**. Un invito mai usato si può
  eliminare; uno già usato si disattiva, così resta l'elenco di chi si è registrato. Si può fare
  in qualsiasi momento.
- Per ogni link vedi **chi si è registrato e quando**. L'elenco resta anche se poi l'account viene eliminato.
- Se l'invio dell'email non riesce, l'invito resta valido e appare come "email non inviata": riprova con ✉.
- I codici d'invito usano un alfabeto senza caratteri ambigui (niente `0/O`, `1/I/L`).

### Pulsanti della tabella

| Pulsante | Azione |
|---|---|
| ▸ codice | Apre i dettagli: chi l'ha creato, scadenza, esito dell'email, link completo ed elenco dei registrati. |
| 🔗 | Copia di nuovo il link negli appunti. |
| ✉ | Rinvia l'email (se l'invito era partito per email). |
| ✕ | Elimina un invito mai usato. |
| ⏻ | Disattiva un invito già usato da qualcuno (l'elenco dei registrati resta). |
| Attivi / Tutti | Mostra solo gli inviti ancora utilizzabili oppure anche quelli esauriti, scaduti e disattivati. |

### Ciclo di vita di un invito

```mermaid
stateDiagram-v2
    [*] --> Attivo: Crea invito
    Attivo --> Attivo: registrazione<br>(iscritti < massimo)
    Attivo --> Esaurito: ultima registrazione<br>disponibile
    Attivo --> Scaduto: passa la data<br>di scadenza
    Attivo --> Disattivato: ⏻ (già usato)
    Attivo --> [*]: ✕ (mai usato, eliminato)
    Esaurito --> [*]
    Scaduto --> [*]
    Disattivato --> [*]
```

### Cosa succede quando qualcuno usa il link

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Amministratore
    participant App as Bus Roma
    actor Amico
    Admin->>App: Crea invito (tipo, durata, nota, email)
    App-->>Admin: link copiato negli appunti<br>(o email inviata con Mailgun)
    Admin-->>Amico: manda il link
    Amico->>App: apre /login.html?invito=CODICE
    App-->>Amico: modulo di registrazione<br>con codice (ed email) già compilati
    Amico->>App: email + password
    App->>App: controlla stato, scadenza,<br>email riservata, posti liberi
    App-->>Amico: account creato, è dentro l'app
    Note over Admin,App: L'iscrizione compare nei dettagli dell'invito<br>e nella colonna "Invito" degli utenti
```

Gli errori che può vedere chi si registra:

| Messaggio | Causa |
|---|---|
| Codice d'invito non valido. | Il codice non esiste (o è stato eliminato). |
| Questo invito è già stato usato. | Invito personale già usato. |
| Questo link ha raggiunto il numero massimo di iscrizioni. | Link per più persone esaurito. |
| Questo invito è scaduto: chiedine uno nuovo. | Passata la scadenza. |
| Questo invito è stato disattivato. | Disattivato dall'amministratore. |
| Questo invito è riservato a un altro indirizzo… | Invito per email usato con un'altra email. |

Per gli inviti via email vedi [[Email con Mailgun]].

## Utenti

<p align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/admin-users.webp" width="800" alt="Scheda Utenti con email, data di registrazione, profili, invito usato e pulsanti"></p>

La tabella mostra per ogni account l'email, la data di registrazione, quanti profili ha e con quale invito si
è registrato.

| Pulsante | Azione |
|---|---|
| ⭐ / ☆ | Rende amministratore un utente / gli toglie i permessi. Vale entro un minuto, senza disconnettere la persona. |
| ✉ | Manda per email il link per scegliere una nuova password (serve Mailgun + `PUBLIC_URL`). |
| 🔑 | Genera una **password temporanea** (es. `Bus-1a2b3c4d5e`) da comunicare all'utente e chiude le sue sessioni aperte. |
| ✕ | Elimina l'account con i suoi profili. Non si può eliminare un amministratore: prima togligli i permessi. |

Regole di sicurezza:

- non puoi togliere i permessi a te stesso;
- deve restare almeno un amministratore;
- togliere i permessi all'utente di `ADMIN_EMAIL` è possibile, ma al prossimo riavvio tornerà admin.

Il cookie di login viene confrontato con il database **ogni minuto**: un cambio di password chiude le altre
sessioni e un cambio di permessi diventa effettivo entro un minuto.

## Sistema

<p align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/admin-system.webp" width="800" alt="Scheda Sistema: stato dei dati ATAC e del feed, configurazione delle email"></p>

### Stato

- **Dati linee**: stato dell'import GTFS, numero di linee e fermate.
- **Ultima/prossima lettura del feed** ed eventuale errore. Se nessuno segue linee, non è prevista nessuna
  lettura automatica.
- **Avvisi ATAC**: quanti sono attivi e quando sono stati letti. Si leggono solo mentre l'app è in uso.
- **Veicoli in servizio** e **storico dei tempi** (misure raccolte e tratti coperti).
- **Ora del server** (fuso di Roma).
- **Riscarica dati ATAC**: forza il download e l'import del GTFS statico, senza aspettare il controllo
  notturno. I nuovi dati sono attivi dopo un paio di minuti.

### Email (Mailgun)

Mostra dominio, regione, mittente, se "Password dimenticata?" è attivo e quale indirizzo finisce nei link.
Con **"Invia un'email di prova a me"** verifichi la configurazione: in caso di errore il messaggio dice cosa
non va (vedi [[Risoluzione dei problemi]]).

### Accuratezza delle stime

Confronta le stime **mostrate davvero nell'app** con il passaggio reale dei bus, sugli ultimi 7 o 30 giorni:

| Colonna | Significato |
|---|---|
| **N.** | Stime verificate. |
| **Errore** | Errore tipico: metà delle stime sbaglia meno di così. |
| **Tendenza** | Ritardo (+) o anticipo (−) medio del bus rispetto alla stima. Sotto i 15 s non si mostra. |
| **Nell'int.** | Quante volte l'arrivo reale è caduto nell'intervallo mostrato (es. "5–10 min"). |

Le righe sono divise per **orizzonte** (quanto mancava all'arrivo: 0–2, 2–5, 5–10, 10–15, 15–20, 20–30, oltre 30 min),
per **tipo di stima** (bus in viaggio o corsa da orario), per **fascia oraria** (notte, mattina, giorno, sera,
tarda sera) e per **linea** (solo quelle con almeno 10 stime). Servono qualche giorno d'uso per avere numeri
significativi. Come vengono raccolte: [Come funzionano le stime › Misurare l'accuratezza](Come-funzionano-le-stime#misurare-laccuratezza).

## Comando `reset-admin`

Se nessuno riesce più ad accedere come amministratore, dal server:

```bash
# usa ADMIN_EMAIL e ADMIN_PASSWORD del .env
docker exec -it atac-monitor dotnet AtacMonitor.dll reset-admin

# un'altra email: la password viene chiesta senza mostrarla
docker exec -it atac-monitor dotnet AtacMonitor.dll reset-admin tu@example.com
```

Il comando crea l'account se non esiste (con un profilo vuoto), altrimenti lo rende amministratore,
reimposta la password, **sblocca** l'account bloccato per troppi tentativi e indica quanti caratteri ha la
password impostata. Codici di uscita: `0` riuscito, `1` password rifiutata, `2` argomenti mancanti.
