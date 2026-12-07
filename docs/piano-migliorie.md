# Piano delle migliorie

Contesto: Bus Roma lo usano il proprietario e pochi amici. Il problema più sentito è **scoprire scioperi e
deviazioni solo alla fermata**. Priorità scelte: avvisi di servizio ATAC, gestione degli admin dal pannello,
misura dell'accuratezza delle stime, statistiche d'uso con Umami.

Ordine proposto (dal più piccolo e sicuro al più grande):

| # | Migliorìa | Dimensione | Perché in questo ordine |
|---|-----------|------------|-------------------------|
| 1 | Gestione admin dal pannello | S (½ giornata) | Piccola, autonoma, e corregge due difetti già presenti |
| 2 | Avvisi di servizio ATAC | M (1–2 giorni) | Risolve il problema principale |
| 3 | Misura dell'accuratezza delle stime | M–L (2–3 giorni) | Serve qualche settimana di dati per dire qualcosa: meglio iniziare presto a raccoglierli |
| 4 | Statistiche d'uso con Umami | S–M (1 giorno) | Indipendente dagli altri punti: si può anche anticipare, così si hanno dati d'uso prima e dopo gli avvisi |

Ogni punto è un branch e un commit (o una PR) a sé, con test.

---

## 1. Gestione admin dal pannello

> **Stato: fatto.** Pulsanti ⭐/☆ e 🔑 anche per gli altri admin, regole sull'ultimo admin e
> sull'auto-declassamento, eliminazione di un admin bloccata anche via API, cookie ricontrollato ogni minuto.

### Cosa cambia per te
Nella tabella **Utenti** compare un pulsante ⭐ "Rendi admin" / "Togli admin". Non serve più il comando
`reset-admin`, che reimposta anche la password, né modificare il database a mano.

### Backend (`Api/AdminEndpoints.cs`)
- `POST /api/admin/users/{id}/admin` con body `{ "isAdmin": true|false }`.
- Regole:
  - non puoi togliere i permessi a te stesso;
  - non si può togliere l'ultimo admin rimasto;
  - togliere i permessi all'utente di `ADMIN_EMAIL` è possibile, ma la risposta avvisa che al prossimo
    riavvio tornerà admin. Al riavvio `Program.cs` lo ripromuove: oggi è voluto, perché garantisce
    sempre un accesso di emergenza.
- Dopo il cambio: `UpdateSecurityStampAsync`, così il cookie della persona viene rigenerato con o senza
  il permesso admin.

### Due difetti che conviene correggere nello stesso giro
1. **Le sessioni non si chiudono subito.** "Reimposta password" dice di disconnettere le sessioni aperte,
   ma nessuno ha configurato `SecurityStampValidatorOptions.ValidationInterval`. Vale quindi il default di
   **30 minuti**: per mezz'ora la vecchia sessione resta valida, e lo stesso varrebbe per un admin appena
   declassato. Proposta: intervallo di 1 minuto. Il costo è una lettura dal DB al minuto per ogni utente
   connesso, trascurabile con pochi utenti.
2. **`DELETE /api/admin/users/{id}` non blocca l'eliminazione di un altro admin.** L'interfaccia nasconde
   il pulsante, ma l'API lo permette. Proposta: rifiutare l'eliminazione di un admin, che va prima declassato.

### Frontend (`wwwroot/js/admin.js`)
- Pulsante ⭐ con conferma ("Rendere admin x@y? Potrà creare inviti e gestire gli utenti.").
- Per gli admin diversi da te compaiono anche 🔑 (reimposta password) e ⭐ (togli admin).

### Test
Promozione, declassamento, rifiuto dell'auto-declassamento e dell'ultimo admin, rifiuto dell'eliminazione
di un admin.

---

## 2. Avvisi di servizio ATAC

> **Stato: fatto.** Banner, elenco completo, ⚠️ sulle righe e sulla mappa, avvisi "in arrivo" fino a 48 ore
> prima (o secondo il `communication_period` del feed), stato nel pannello admin. Da verificare sull'homelab:
> l'URL del feed (`Atac__ServiceAlertsUrl`) e come ATAC compila le entità coinvolte.

### Cosa cambia per te
Quando una linea che segui ha un avviso attivo (sciopero, deviazione, fermata soppressa, lavori):
- in cima al pannello degli arrivi compare un **banner** con il titolo dell'avviso, tipo
  "⚠️ 2 avvisi sulle tue linee". Toccandolo leggi il testo completo e il periodo di validità;
- nella lista degli arrivi le righe delle linee coinvolte hanno un'icona ⚠️;
- se l'avviso riguarda una fermata precisa (fermata soppressa o spostata), la fermata è segnata anche sulla mappa.

### Da dove arrivano i dati
Roma Mobilità pubblica un feed GTFS-Realtime di *Service Alerts* accanto a quello delle posizioni che l'app
legge già. Il formato `.proto` è lo stesso, già incluso in `Protos/gtfs-realtime.proto`.
- Nuova opzione `Atac__ServiceAlertsUrl`. Il default è l'URL del feed degli avvisi; vuota disattiva la funzione.
- ⚠️ **Da verificare prima di iniziare**: l'URL esatto e la qualità dei dati, cioè se ATAC popola
  `informed_entity` con `route_id` e `stop_id` e in quali lingue scrive i testi. Da questo ambiente non
  posso raggiungere romamobilita.it, quindi lo verifico all'inizio del lavoro, oppure lo fai tu con un
  `curl` dall'homelab.
- Privacy: l'host è lo stesso già contattato per le posizioni, quindi nessun servizio esterno nuovo.

### Backend
- Nuovo `Realtime/ServiceAlertsService.cs` (`BackgroundService`):
  - legge il feed ogni **5 minuti**, solo se qualcuno ha l'app aperta o segue delle linee, come già fa
    `RealtimeService`;
  - tiene in memoria gli avvisi attivi: id, titolo e testo (preferendo `it`, altrimenti la prima lingua
    disponibile), periodi attivi, linee e fermate coinvolte, causa ed effetto;
  - scarta gli avvisi fuori dal loro `active_period`.
- `LiveResponse` (in `Api/LiveBuilder.cs`) riceve un nuovo campo `Alerts`: solo gli avvisi che toccano le
  linee del profilo attivo o la fermata selezionata. Il client non riceve tutto il feed.
- Lo stato del pannello admin mostra anche il feed degli avvisi: ultimo aggiornamento, numero di avvisi
  ed eventuale errore.
- Nessuna tabella nuova: gli avvisi sono temporanei e alla ripartenza si rileggono dal feed.

### Frontend (`app.js`, `map.js`, `app.css`)
- Banner richiudibile. Un avviso chiuso resta nascosto finché non cambia, grazie a `localStorage` con l'id
  dell'avviso.
- Icona ⚠️ sulle righe degli arrivi e sulle fermate coinvolte.

### Test
Parsing di un feed di esempio costruito nei test, come fa già `RealtimeTests.cs` per le posizioni, filtro
per periodo attivo, scelta della lingua, filtro per le linee del profilo.

### Fuori da questo giro (possibili seguiti)
- Notifiche push quando compare un avviso sulle tue linee. Richiedono di rendere l'app una PWA con service
  worker: è un pezzo a sé, che conviene fare dopo aver visto se gli avvisi del feed sono affidabili.

---

## 3. Misura dell'accuratezza delle stime

> **Stato: fatto.** Tabella `EtaEvaluations` (migrazione `EtaEvaluations`), una stima per corsa, fermata e
> fascia di orizzonte, sezione nel pannello admin con 7 o 30 giorni. L'arrivo reale si ricava dalla
> partenza dalla fermata meno la sosta media (20 s), tranne al capolinea finale.

### Cosa cambia per te
Nel pannello admin compare la sezione **"Accuratezza delle stime"**, con i dati degli ultimi 7 e 30 giorni:
- **errore medio** (in minuti) per orizzonte di previsione: stime fatte a 0–5, 5–10, 10–20 e oltre 20
  minuti dall'arrivo;
- **ritardo o anticipo sistematico** (bias): ad esempio "le stime sono in media 40 s ottimiste";
- **% di arrivi caduti dentro l'intervallo mostrato** (il "5–10" di "7 min, 5–10"). Dice se l'intervallo
  è onesto: dovrebbe stare intorno all'80–90%;
- tutto diviso tra stime **live** (bus in viaggio) e **da orario** (corsa non ancora partita), con il
  dettaglio per linea.

### Come si misura
L'app sa già rilevare quando un bus passa da una fermata (`StopPassage` in `VehicleTracker`). Basta
confrontare quel passaggio con le stime fatte prima.

1. **Registrare le stime.** Quando `LiveBuilder` calcola un arrivo per una corsa a una fermata, salva in
   memoria un'istantanea: corsa, fermata, momento della stima, arrivo previsto, intervallo, live o da
   orario. Le istantanee della stessa corsa e fermata vengono campionate al massimo una per orizzonte
   (5, 10, 15… minuti prima), così non si registrano centinaia di stime quasi identiche.
   - Limite: si misurano solo le stime che qualcuno ha effettivamente visto, perché le stime si calcolano
     solo con l'app aperta. Per pochi utenti va bene, ed è proprio quello che interessa. In alternativa
     si possono calcolare a ogni lettura del feed per le fermate preferite dei profili: lo decidiamo dopo
     aver visto i primi dati.
2. **Confrontarle con il passaggio reale.** Quando arriva lo `StopPassage` per quella corsa e quella
   fermata, per ogni istantanea si calcolano l'errore (reale − previsto) e se il passaggio è caduto
   nell'intervallo. Le istantanee senza passaggio entro 45 minuti (corse saltate, bus fuori percorso)
   vengono scartate e contate a parte.
3. **Salvare.** Nuova tabella `EtaEvaluations` (con migrazione EF): `RouteId`, `StopId`, `DayType`, `Hour`,
   `HorizonSec`, `ErrorSec`, `InInterval`, `Live`, `EvaluatedAt`. La conservazione è la stessa dello
   storico (`HistoryRetentionDays`) e la pulizia avviene nello stesso passaggio giornaliero.
4. **Esporre.** `GET /api/admin/accuracy?days=7` aggrega con `GROUP BY` lato SQLite.

### Perché serve
Oggi non c'è modo di sapere se le modifiche a `EtaCalculator` e `TravelTimeModel` (sosta di 20 s,
decadimento dell'andatura, intervalli +60/+180 s per le corse da orario) migliorano o peggiorano le stime.
Con questa sezione ogni ritocco si giudica sui numeri. È anche la base per l'eventuale confronto con le
stime ufficiali ATAC (feed *TripUpdates*).

### Test
Abbinamento stima-passaggio, campionamento per orizzonte, calcolo di errore e intervallo, scarto delle
stime orfane.

---

## 4. Statistiche d'uso con Umami

> **Stato: fatto.** Script caricato dalla tua istanza di Umami con `UMAMI_SCRIPT_URL` e `UMAMI_WEBSITE_ID`,
> CSP aggiornata da sola, query string e hash esclusi, nota nella sezione "Informazioni". Il collegamento è
> **diretto** browser → Umami, senza il proxy descritto sotto: hai già un'istanza raggiungibile. Gli eventi
> personalizzati sono in `wwwroot/js/stats.js` e nel README; l'evento `esci-tra` non c'è, perché il consiglio
> si mostra e non si tocca: misurarlo vorrebbe dire un evento a ogni aggiornamento.

### Cosa cambia per te
Se configuri un'istanza di [Umami](https://umami.is), l'app le invia le visite e alcuni eventi d'uso.
Nella dashboard di Umami vedi quante persone usano l'app, quando la usano (ore e giorni), da quale
dispositivo, e quali funzioni usano davvero: profili, ricerca indirizzi, avvisi, aggiornamento manuale e
così via. Così capisci cosa migliorare e cosa invece nessuno usa.

### Principio: disattivato di default, self-hosted, niente dati personali
Il progetto promette "nessun servizio esterno durante l'uso" (README e `CONTRIBUTING.md`). Per non
tradire questa promessa:
- **Disattivato di default.** Si attiva solo impostando le variabili sotto. Chi usa l'immagine pubblica
  senza configurarle non invia niente a nessuno.
- **Umami self-hosted sull'homelab**, accanto a Bus Roma. Umami non usa cookie e non salva l'IP: lo usa
  solo per calcolare un identificativo anonimo della visita, che cambia ogni mese.
- **Nessun dato sensibile negli eventi.** Mai la posizione GPS, gli indirizzi cercati, le email, i codici
  d'invito né gli id delle fermate: un elenco di fermate frequenti rivelerebbe dove abita qualcuno. Gli
  eventi contengono al massimo il numero della linea ("linea 8") e valori generici ("intervallo: 30 s").
- **Informare gli amici.** Una riga nella pagina "Informazioni" dell'app ("Questa istanza raccoglie
  statistiche d'uso anonime con Umami") compare solo se le statistiche sono attive.

### Configurazione
| Variabile `.env` | Variabile app | Esempio | Note |
|---|---|---|---|
| `UMAMI_URL` | `Atac__UmamiUrl` | `http://umami:3000` | Indirizzo di Umami **visto dal server** di Bus Roma (rete Docker interna) |
| `UMAMI_WEBSITE_ID` | `Atac__UmamiWebsiteId` | `a1b2c3d4-…` | Lo crei nella dashboard di Umami: *Settings → Websites → Add* |

In `docs/deploy.md` aggiungo un esempio di `docker-compose` con Umami e il suo Postgres, più i passi per
creare il sito nella dashboard.

### Come lo collego: proxy dal server di Bus Roma
Il browser non contatta mai Umami direttamente. Bus Roma inoltra le richieste:
- `GET /stats/script.js` → `UMAMI_URL/script.js` (con cache di un giorno);
- `POST /stats/api/send` → `UMAMI_URL/api/send`, passando `User-Agent` e l'IP del client in
  `X-Forwarded-For`, che Umami usa per distinguere le visite e il paese.

I vantaggi:
- la **Content-Security-Policy resta `'self'`**: oggi blocca qualunque script o connessione esterna, e
  non serve allentarla;
- Umami non deve essere esposto su Internet né passare da Cloudflare: basta la rete interna di Docker;
- i blocchi pubblicitari non bloccano lo script, perché è servito dallo stesso dominio dell'app. Per pochi
  amici è meglio avere numeri completi.

Con `UMAMI_URL` vuota gli endpoint `/stats/*` rispondono 404.

### Frontend
- `/api/about` restituisce anche `analytics: { websiteId }`, oppure `null` se le statistiche sono spente.
  `app.js` e `login.js` caricano lo script solo in quel caso, con:
  - `data-host-url="/stats"`, così le chiamate passano dal proxy;
  - `data-exclude-search="true"`, **indispensabile**: il link d'invito contiene il codice in
    `?invito=…`, che altrimenti finirebbe nelle statistiche;
  - `data-do-not-track="true"`, che rispetta il "Do Not Track" del browser.
- L'app è una pagina unica (`index.html`): Umami vede quindi una sola pagina. Per capire l'uso servono
  **eventi personalizzati**, inviati con un piccolo modulo `js/stats.js` che non fa nulla se Umami non è
  caricato:

| Evento | Dati inviati | Domanda a cui risponde |
|---|---|---|
| `login`, `registrazione` | — | Quante persone entrano, quanti inviti vengono usati |
| `apertura-app` | modalità: GPS / fermata scelta / indirizzo | Come si sceglie il punto di partenza |
| `cambio-profilo` | — | I profili multipli servono? |
| `aggiungi-linea`, `rimuovi-linea` | numero della linea | Quali linee interessano |
| `scelta-fermata` | da mappa / più vicina | Si tocca la mappa o ci si affida al GPS? |
| `ricerca-indirizzo` | trovato: sì/no (mai il testo) | La ricerca funziona? |
| `aggiornamento-manuale`, `cambio-intervallo` | intervallo scelto | Qual è l'intervallo preferito |
| `apri-avviso` | causa dell'avviso (sciopero, lavori…) | Gli avvisi vengono letti? (dopo il punto 2) |
| `esci-tra` | stato: in tempo / corri / perso | Quanto spesso si arriva in ritardo |

### Test
- Proxy: inoltro di `script.js` e `/api/send`, header `X-Forwarded-For`, 404 con Umami spento.
- `/api/about` senza `analytics` quando le variabili mancano.
- Un test che verifica che nessun evento contenga coordinate, testo libero o id di fermata, controllando
  la lista degli eventi ammessi in `stats.js`.

---

## 5. Inviti per più persone e per email (Mailgun)

> **Stato: fatto.** Link con numero massimo di iscrizioni e durata, inviti personali per email legati
> all'indirizzo, invio a una mailing list di Mailgun, pagina di amministrazione a sé con lo storico delle
> registrazioni.

### Cosa cambia per te
- Il pannello di amministrazione diventa una pagina (`/admin.html`) con tre schede: **Inviti**,
  **Utenti**, **Sistema**.
- **Per una persona**: vale una volta. Se scrivi l'email, l'invito parte con Mailgun e ci si può
  registrare solo con quell'indirizzo (nella pagina di registrazione è già compilato e bloccato).
- **Per più persone**: scegli il numero massimo di iscrizioni (fino a 500) e la durata (1–90 giorni).
  Facoltativamente lo invii a una mailing list di Mailgun: Mailgun lo distribuisce agli iscritti.
- Per ogni invito: iscritti / massimo, stato (attivo, completo, scaduto, disattivato), esito dell'email,
  elenco di chi si è registrato e quando. Un invito mai usato si elimina; uno usato si disattiva, così
  lo storico resta.
- Messaggio uguale per tutti, in testo e HTML; tracciamento di Mailgun disattivato.

### Backend
- `Invite`: `MaxUses`, `UseCount`, `Email`, `MailingList`, `RevokedAt`, `EmailSentAt`, `EmailError`.
  Nuova tabella `InviteRedemptions` (invito, utente, email, data); la migrazione vi sposta gli inviti già
  usati.
- Registrazione in una transazione con prenotazione atomica del posto (`UPDATE … WHERE UseCount <
  MaxUses`): registrazioni contemporanee non superano il limite, e un errore (es. password debole) non
  consuma il posto.
- `GET /api/auth/invite/{code}`: validità dell'invito ed email da usare, per la pagina di registrazione.
- `Mail/MailgunClient`: API HTTP di Mailgun (`/v3/{dominio}/messages`, `/v3/lists/pages`), regione EU o
  US, errori tradotti in indicazioni pratiche. `POST /api/admin/invites/{code}/send` per reinviare,
  `POST /api/admin/mail/test` per l'email di prova.
- Configurazione: `PUBLIC_URL`, `MAILGUN_API_KEY`, `MAILGUN_DOMAIN`, `MAILGUN_REGION`, `MAIL_FROM`.

### Test
Regole sugli inviti (validità, limite, email vincolata, validazione), configurazione di Mailgun, testo
dell'email, client Mailgun con un finto server HTTP.

### Possibili seguiti
- Stato di consegna (consegnata / rimbalzata) tramite i webhook di Mailgun.
- Limitare i link inviati a una lista ai soli iscritti della lista (controllo con le API di Mailgun).

## 6. Password dimenticata

> **Stato: fatto.** Link per email valido un'ora e una volta, risposta uguale per account esistenti e
> non, limite di un'email ogni 5 minuti per account, link costruito solo da `PUBLIC_URL`.

### Cosa cambia per te
- Nella pagina di accesso compare **"Password dimenticata?"** (solo con Mailgun e `PUBLIC_URL`).
- Il link porta a `/reset-password.html`: si sceglie la nuova password e si entra subito nell'app.
- In **Amministrazione → Utenti** il pulsante ✉ manda il link a un utente, in alternativa alla password
  temporanea 🔑.

### Backend
- `POST /api/auth/forgot-password`: risponde sempre `{ sent: true }`; l'email parte in background, così
  né il testo né il tempo di risposta dicono se l'account esiste. `PasswordResetThrottle` limita a
  un'email ogni 5 minuti per account (in memoria).
- `POST /api/auth/reset-password`: token di Identity (`DataProtectionTokenProviderOptions.TokenLifespan` =
  1 ora). Il reset cambia il security stamp: il token non vale più e le altre sessioni si chiudono entro
  un minuto. Sblocca l'account e azzera i tentativi falliti.
- `POST /api/admin/users/{id}/send-reset`.
- Il link usa solo `PUBLIC_URL` (mai `Host` o `X-Forwarded-Host`, falsificabili) e porta utente e token
  dopo il `#` (Base64 URL-safe).

### Test
Codifica del token, forma del link, testo dell'email, limite per account, condizioni di attivazione.

## Decisioni prese

1. **Avvisi**: si mostrano anche quelli di tutta la rete (es. sciopero generale), oltre a quelli sulle linee
   seguite e sulla fermata scelta.
2. **Accuratezza**: solo nel pannello admin, per ora.
3. **Recupero password in autonomia**: inizialmente fuori; aggiunto con Mailgun (punto 6). Il 🔑 dell'admin
   resta per le istanze senza email.
4. **Umami**: statistiche anonime, nessun `umami.identify`.
5. **Umami**: c'è già un'istanza, si collega con due variabili.
6. **Inviti**: link per più persone con numero massimo e durata; inviti personali per email vincolati
   all'indirizzo; mailing list gestite in Mailgun; messaggio uguale per tutti; solo gli admin invitano.
