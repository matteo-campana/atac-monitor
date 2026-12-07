<p align="center">
  <img src="src/AtacMonitor/wwwroot/favicon.svg" width="96" alt="Logo di Bus Roma">
</p>

<h1 align="center">Bus Roma</h1>

<p align="center">
  <b>Dove sono i tuoi bus e tram ATAC, e quando arrivano davvero.</b><br>
  Una web app da ospitare in casa, con la mappa in tempo reale, stime d'arrivo calcolate da zero e la tua
  posizione che resta sul telefono.
</p>

<p align="center">
  <a href="https://github.com/matteo-campana/atac-monitor/actions/workflows/ci.yml"><img src="https://github.com/matteo-campana/atac-monitor/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/matteo-campana/atac-monitor/actions/workflows/docker.yml"><img src="https://github.com/matteo-campana/atac-monitor/actions/workflows/docker.yml/badge.svg" alt="Immagine Docker"></a>
  <a href="https://github.com/matteo-campana/atac-monitor/pkgs/container/atac-monitor"><img src="https://img.shields.io/badge/ghcr.io-atac--monitor-2496ED?logo=docker&logoColor=white" alt="Immagine su GitHub Container Registry"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/matteo-campana/atac-monitor?label=licenza" alt="Licenza AGPL-3.0"></a>
  <a href="https://github.com/matteo-campana/atac-monitor/commits/main"><img src="https://img.shields.io/github/last-commit/matteo-campana/atac-monitor?label=ultimo%20commit" alt="Ultimo commit"></a>
  <a href="https://github.com/matteo-campana/atac-monitor/issues"><img src="https://img.shields.io/github/issues/matteo-campana/atac-monitor?label=issue" alt="Issue aperte"></a>
  <a href="https://github.com/matteo-campana/atac-monitor/stargazers"><img src="https://img.shields.io/github/stars/matteo-campana/atac-monitor?style=flat&label=stelle" alt="Stelle"></a>
  <img src="https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white" alt=".NET 11">
  <img src="https://img.shields.io/badge/SQLite-003B57?logo=sqlite&logoColor=white" alt="SQLite">
  <img src="https://img.shields.io/badge/Leaflet-199900?logo=leaflet&logoColor=white" alt="Leaflet">
  <img src="https://img.shields.io/badge/mappa-OpenStreetMap-7EBC6F?logo=openstreetmap&logoColor=white" alt="OpenStreetMap">
  <img src="https://img.shields.io/badge/dati-Roma%20Mobilit%C3%A0%20open%20data-B3122E" alt="Dati Roma Mobilità">
  <img src="https://img.shields.io/badge/posizione-resta%20sul%20telefono-success" alt="La posizione resta sul telefono">
  <a href="CONTRIBUTING.md"><img src="https://img.shields.io/badge/PR-benvenute-brightgreen" alt="Pull request benvenute"></a>
</p>

<p align="center">
  <img src="docs/screenshots/desktop.webp" alt="Bus Roma su desktop: arrivi alla fermata Circo Massimo e bus delle linee seguite sulla mappa" width="900">
</p>

## Perché

Se usi sempre le stesse due o tre linee, non ti serve un'app con tutta Roma. Ti serve sapere **dove
sono quei bus adesso** e **quando devi uscire di casa** per prenderli. Bus Roma fa solo questo: segui
poche linee, vedi i mezzi sulla mappa e sai quanto manca alla tua fermata.

Le stime non sono quelle ufficiali ATAC. L'app le calcola da sola, partendo dalla posizione dei mezzi e
dai tempi di percorrenza che misura giorno dopo giorno.

## Funzionalità

- 🚌 **Bus e tram in tempo reale** sulla mappa, orientati nella direzione di marcia. Quelli che hanno
  appena superato la tua fermata sono in grigio, quelli fuori percorso hanno il bordo tratteggiato.
- ⏱️ **Arrivi stimati da zero**, con un intervallo ("7 min, 5–10"). Le stime partono dall'orario e
  diventano più precise con i tempi reali misurati dall'app, divisi per fascia oraria e per giorno
  feriale, sabato o festivo.
- 🚶 **"Esci tra X min"**: considera il tempo a piedi fino alla fermata e ti dice quando partire, quando
  correre e quando non fai più in tempo.
- 📍 **Fermata più vicina automatica**, oppure quella che scegli toccandola sulla mappa.
- 🏠 **Partenza da un indirizzo** se il GPS non prende bene: ricerca di vie, civici e luoghi, oppure
  pressione lunga sulla mappa.
- 🕘 **Appena passati**: quali bus sono passati dalla tua fermata e quanti minuti fa.
- ⚠️ **Avvisi ATAC** su scioperi, deviazioni e fermate spostate: un banner sopra gli arrivi per le
  linee che segui e per tutta la rete, anche con anticipo (es. lo sciopero di domani).
- 🗂️ **Profili** ("Casa → Lavoro", "Lavoro → Casa"), ognuno con le sue linee, fermate preferite e
  partenza.
- 🔄 **Aggiornamento** ogni 30 s, ogni minuto o manuale.
- 🗺️ **Mappa di Roma inclusa**, con tema chiaro e scuro automatico. Durante l'uso non si contattano
  servizi esterni.
- 👥 **Per te e i tuoi amici**: login con email e password, account creati con un invito personale o
  con un link valido per più persone. Gli inviti possono partire per email, anche a una mailing list,
  con Mailgun (facoltativo). Dalla pagina di amministrazione vedi chi si è registrato con ogni link e
  scegli chi è amministratore. Con Mailgun c'è anche "Password dimenticata?" nella pagina di accesso.
- 🎯 **Accuratezza misurata**: il pannello di amministrazione confronta le stime mostrate con il
  passaggio reale dei bus (errore tipico, tendenza, quante volte l'arrivo cade nell'intervallo).
- 🔒 **Privacy**: la posizione GPS non lascia il telefono. Indirizzi e mappa restano sul tuo server.
- 📊 **Statistiche d'uso facoltative** con la tua istanza di Umami, spente di default.

## Screenshot

<table>
  <tr>
    <td align="center"><img src="docs/screenshots/mobile-light.webp" width="220" alt="Arrivi e mappa, tema chiaro"><br><sub>Arrivi alla fermata più vicina</sub></td>
    <td align="center"><img src="docs/screenshots/mobile-dark.webp" width="220" alt="Tema scuro"><br><sub>Tema scuro automatico</sub></td>
    <td align="center"><img src="docs/screenshots/mobile-address.webp" width="220" alt="Ricerca dell'indirizzo di partenza"><br><sub>Partenza da un indirizzo</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/screenshots/mobile-stop.webp" width="220" alt="Scelta di una fermata sulla mappa"><br><sub>Scegli fermate e linee sulla mappa</sub></td>
    <td align="center"><img src="docs/screenshots/mobile-menu.webp" width="220" alt="Profili e linee seguite"><br><sub>Profili, linee e preferite</sub></td>
    <td></td>
  </tr>
</table>

## Avvio rapido

Serve un server Linux x86-64 con Docker e Docker Compose. L'immagine è già pronta su GitHub Container
Registry.

```bash
mkdir -p ~/atac-monitor && cd ~/atac-monitor
curl -fsSLO https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docker-compose.yml
curl -fsSL -o .env https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/.env.example
nano .env                   # imposta ADMIN_EMAIL e ADMIN_PASSWORD (almeno 8 caratteri)
docker compose pull && docker compose up -d
```

- Al primo avvio l'app scarica gli orari ATAC e li elabora: ci vogliono circa 30 secondi.
- Poi apri `http://<host>:8080` e accedi con le credenziali dell'amministratore.
- Per gli amici: **menu ☰ → Amministrazione → Inviti**. Un invito "per una persona" vale una sola
  volta; un link "per più persone" vale fino al numero di iscrizioni che scegli. Il link viene copiato
  negli appunti, oppure parte per email se hai configurato Mailgun ([vedi sotto](#inviti-per-email-con-mailgun)).
- **Aggiornare**: `docker compose pull && docker compose up -d`.

📖 La guida completa è in **[docs/deploy.md](docs/deploy.md)**. Spiega Nginx Proxy Manager, Cloudflare
Tunnel, backup, aggiornamenti e come compilare dal sorgente.

📚 Tutta la documentazione (uso, amministrazione, stime, architettura, API) è nella
**[wiki del progetto](https://github.com/matteo-campana/atac-monitor/wiki)**.

## Configurazione

Le variabili si impostano nel `.env` (vedi [`.env.example`](.env.example)) oppure direttamente come
variabili d'ambiente del container:

| Variabile (`.env`) | Variabile del container | Default | Significato |
|---|---|---|---|
| `ADMIN_EMAIL`, `ADMIN_PASSWORD` | `Atac__AdminEmail`, `Atac__AdminPassword` | — | Amministratore creato al primo avvio. Cambiarle dopo non cambia la password ([vedi sotto](#non-riesco-ad-accedere)). |
| `PORT` | — | `8080` | Porta pubblicata sull'host. |
| `BACKGROUND_INTERVAL` | `Atac__BackgroundIntervalSeconds` | `60` | Lettura del feed ad app chiusa, solo se qualcuno segue delle linee. Serve a costruire lo storico dei tempi. `0` la disattiva. |
| `HISTORY_DAYS` | `Atac__HistoryRetentionDays` | `42` | Giorni di tempi misurati da conservare. |
| `SOURCE_CODE_URL` | `Atac__SourceCodeUrl` | questo repository | Link al codice sorgente mostrato nell'app ([vedi Licenza](#licenza)). |
| — | `Atac__ServiceAlertsUrl` | feed di Roma Mobilità | Feed GTFS-Realtime degli avvisi di servizio. Vuoto li disattiva. |
| `UMAMI_SCRIPT_URL`, `UMAMI_WEBSITE_ID` | `Atac__UmamiScriptUrl`, `Atac__UmamiWebsiteId` | — (spente) | Statistiche d'uso con la tua istanza di Umami ([vedi sotto](#statistiche-duso-con-umami)). |
| `PUBLIC_URL` | `Atac__PublicUrl` | — | Indirizzo pubblico dell'app (es. `https://bus.tuodominio.it`), usato nei link delle email. Senza, i link d'invito usano l'indirizzo con cui l'amministratore apre il pannello e "Password dimenticata?" resta spento. |
| `MAILGUN_API_KEY`, `MAILGUN_DOMAIN` | `Atac__MailgunApiKey`, `Atac__MailgunDomain` | — (spento) | Inviti per email con Mailgun ([vedi sotto](#inviti-per-email-con-mailgun)). |
| `MAILGUN_REGION` | `Atac__MailgunRegion` | `us` | Regione dell'account Mailgun: `eu` o `us`. |
| `MAIL_FROM` | `Atac__MailFrom` | `Bus Roma <noreply@MAILGUN_DOMAIN>` | Mittente delle email. |
| `IMAGE` | — | `ghcr.io/matteo-campana/atac-monitor:latest` | Immagine da usare; per esempio `:1.1.2` per restare su una versione precisa. |
| `MAP_BBOX` (solo build dal sorgente) | — | `12.23,41.65,12.86,42.10` | Area della mappa scaricata durante la build (lon min, lat min, lon max, lat max). |
| — | `Atac__GtfsUpdateHour` | `4` | Ora del controllo notturno di nuovi orari ATAC. |
| — | `Atac__MinFetchIntervalSeconds` | `10` | Intervallo minimo tra due letture del feed, anche manuali. |

### Statistiche d'uso con Umami

Facoltative e spente di default. Se hai un'istanza di [Umami](https://umami.is):

1. In Umami crea **un solo sito** (*Settings → Websites → Add website*) con il dominio di Bus Roma.
   Pagina di login e app stanno sullo stesso dominio e usano lo stesso sito.
2. Copia il *Website ID* e l'indirizzo dello script dal codice di tracciamento del sito.
3. Nel `.env`:
   ```bash
   UMAMI_SCRIPT_URL=https://umami.tuodominio.it/script.js
   UMAMI_WEBSITE_ID=xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx
   ```
4. `docker compose up -d`. Nel log compare `Statistiche d'uso attive con Umami`.

L'app carica lo script in entrambe le pagine e autorizza da sola l'indirizzo di Umami nella
Content-Security-Policy. Oltre alle visite invia alcuni **eventi** (sezione *Events* di Umami), utili per
capire quali funzioni si usano davvero:

| Evento | Dati | Evento | Dati |
|---|---|---|---|
| `login`, `registrazione` | — | `aggiornamento-manuale` | — |
| `password-dimenticata`, `password-reimpostata` | — | | |
| `cambio-profilo`, `nuovo-profilo` | — | `cambio-intervallo` | `intervallo` (secondi) |
| `aggiungi-linea`, `rimuovi-linea` | `linea` (es. `8`) | `apri-avvisi`, `nascondi-avvisi` | `numero` |
| `scelta-fermata` | `modo`: mappa / elenco / auto | `tocca-arrivo` | `tipo`: live / orario |
| `preferita` | `azione`: aggiungi / togli | `apri-amministrazione` | — |
| `partenza-indirizzo` | `modo`: ricerca / mappa / recente / gps | `crea-invito` | `giorni`, `tipo`: personale / link, `invio`: nessuno / persona / lista |
| `ricerca-indirizzo` | `trovato`: si / no | | |

Gli eventi non contengono mai posizione, indirizzi o testo cercato, email, codici d'invito né fermate: lo
garantisce `wwwroot/js/stats.js`, che scarta tutto ciò che non è nell'elenco (con un test in CI). Query string e hash degli indirizzi non vengono inviati: il codice nei link
d'invito non finisce nelle statistiche. Nella sezione "Informazioni" gli utenti vedono che l'istanza
raccoglie statistiche d'uso anonime.

`UMAMI_SCRIPT_URL` dev'essere raggiungibile **dal browser** di chi usa l'app, non solo dal server. Se
l'app è in HTTPS, anche Umami deve esserlo, altrimenti il browser blocca lo script.

### Inviti per email con Mailgun

Facoltativi e spenti di default: senza Mailgun gli inviti funzionano lo stesso, copi il link e lo mandi
tu. Con [Mailgun](https://www.mailgun.com) l'app invia lei l'email con il link di registrazione, e chi
ha dimenticato la password può sceglierne una nuova da solo ([vedi sotto](#password-dimenticata)).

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
4. `docker compose up -d`. Nel log compare `Invio email attivo con Mailgun`. In **Amministrazione →
   Sistema** puoi mandarti un'email di prova.

Poi, in **Amministrazione → Inviti**:

- **Per una persona**: scrivi la sua email. Riceve un link personale che vale una sola volta e solo per
  quell'indirizzo: nella pagina di registrazione l'email è già compilata e non si può cambiare.
- **Per più persone**: scegli quante persone al massimo e, se vuoi, una **mailing list** di Mailgun
  (*Send → Mailing lists*). L'email arriva a tutti gli iscritti della lista; l'elenco delle liste e il
  numero di iscritti si leggono da Mailgun, e il limite di persone si propone uguale agli iscritti.

Il messaggio è lo stesso per tutti. Se l'invio non riesce l'invito resta valido: lo vedi segnato
"email non inviata" e puoi riprovare con ✉. Il tracciamento di aperture e clic di Mailgun è disattivato,
così i link portano direttamente all'app. L'app contatta Mailgun solo quando un amministratore invia
un invito o un'email di prova, o quando qualcuno chiede il link per una nuova password.

#### Password dimenticata

Con Mailgun **e** `PUBLIC_URL` configurati, nella pagina di accesso compare **"Password dimenticata?"**:

1. si scrive l'email dell'account e arriva un link per scegliere una nuova password;
2. il link vale **un'ora** e **una sola volta**; dopo il cambio si entra subito nell'app e le sessioni
   aperte sugli altri dispositivi si chiudono entro un minuto;
3. se l'account era bloccato per troppi tentativi falliti, viene sbloccato.

Accorgimenti di sicurezza:

- la risposta è sempre la stessa, che l'email abbia un account o no: la pagina non rivela chi è registrato;
- al massimo un'email ogni 5 minuti per account, oltre al limite di 20 richieste al minuto per indirizzo IP;
- il link usa sempre `PUBLIC_URL`, mai l'indirizzo della richiesta: altrimenti un malintenzionato potrebbe
  falsificare l'intestazione `Host` e farsi mandare nell'email di un altro un link al proprio sito;
- utente e token stanno dopo il `#` del link, quindi non finiscono nei log del proxy né nelle statistiche.

Dalla pagina **Amministrazione → Utenti** puoi anche mandare tu il link a un utente (✉), in alternativa
alla password temporanea (🔑).

### Dati e backup

Tutto è nel volume `/data`:

- `app.db`: utenti, profili e storico dei tempi (SQLite). **È l'unico file da salvare.**
- `gtfs/`: orari elaborati, si rigenerano da soli.
- `keys/`: chiavi dei cookie. Se le perdi, gli utenti devono rifare il login.
- `map/roma.pmtiles`: facoltativo. Se c'è, sostituisce la mappa inclusa nell'immagine.

### Mappa

La mappa contiene strade, nomi, edifici, verde e acqua, senza immagini satellitari. Durante la build si
estrae l'area del Comune di Roma, fino allo zoom 15, dalla mappa mondiale di
[Protomaps](https://protomaps.com), costruita con i dati © OpenStreetMap. Il file si scarica solo da
utenti autenticati. Se manca, l'app ripiega sulle tile online di OpenStreetMap.

Le strade cambiano raramente, quindi la mappa resta quella inclusa nell'immagine. Per un'area diversa da
Roma compila dal sorgente impostando `MAP_BBOX` (vedi [docs/deploy.md](docs/deploy.md#compilare-dal-sorgente)).

## Uso

- **Linee**: dal menu ☰ cerca il numero della linea, oppure ingrandisci la mappa, tocca una fermata e
  tocca una linea grigia. Una linea si segue sempre in entrambe le direzioni.
- **Fermata**:
  - di default è la più vicina al punto di partenza tra quelle delle linee seguite;
  - toccando una fermata e poi "Usa questa fermata" la fissi;
  - "📍 Auto" torna alla più vicina.
- **Partenza**: di default è la posizione GPS. Se il segnale è debole (imprecisione oltre 100 m) o
  assente, il pannello lo segnala. Toccando la riga **"Da: …"** puoi:
  - cercare un indirizzo ("via appia nuova 123", "p.za bologna", "via xx settembre 8") o un luogo
    ("termini", "colosseo");
  - scegliere un punto sulla mappa;
  - riusare un indirizzo recente.

  Puoi anche premere a lungo sulla mappa → **"Parti da qui"**, e trascinare il segnaposto 🏠. La partenza
  si ricorda per ogni profilo. I civici sono quelli presenti in OpenStreetMap: se il tuo manca, ti viene
  proposto il più vicino sullo stesso lato della strada.
- **Aggiornamento**: ogni 30 s, ogni minuto o manuale (⟳), dal menu.

## Come funziona la stima

1. Ogni bus viene **proiettato sul tracciato** della sua corsa, per sapere quanti metri ha percorso.
   La fermata indicata dal feed serve solo da suggerimento.
2. Quando un bus supera una fermata si registra l'istante del passaggio. Così si sa quali bus sono
   "appena passati" e si misura il **tempo reale tra due fermate consecutive**. Le misure vengono salvate
   per tipo di giorno (feriale, sabato, festivo, con le festività italiane e quella dei SS. Pietro e
   Paolo) e per ora.
3. Il tempo di ogni tratto mancante è la **mediana delle misure reali**, mescolata con il tempo da orario.
   L'orario pesa come 4 misure: all'inizio decide lui, dopo qualche giorno di storico prevalgono i dati
   reali.
4. La stima si corregge con l'**andatura del bus negli ultimi minuti**. Se è nel traffico, i tratti
   vicini si allungano; l'effetto svanisce per i tratti lontani.
5. Si tolgono i secondi di **ritardo della posizione**: le posizioni ATAC arrivano con 30–120 s di
   ritardo. Il risultato è un intervallo.
6. Le corse non ancora partite appaiono come "parte dal capolinea alle 18:42", con la stessa stima per il
   percorso.

"Esci tra X min" usa la stima più ottimistica dell'arrivo, quindi è prudente. Il tempo a piedi è la
distanza in linea d'aria × 1,3 a 4,8 km/h, calcolata nel browser.

## Architettura

```
Roma Mobilità (GTFS + GTFS-Realtime)
          │  orari ogni notte, posizioni ogni 30–60 s
          ▼
┌─────────────────────────── container ───────────────────────────┐
│  ASP.NET Core (.NET 11)                                         │
│   ├─ Gtfs/       import orari → modello compatto in memoria     │
│   ├─ Realtime/   bus sul tracciato, passaggi, avvisi ATAC       │
│   ├─ Eta/        stime d'arrivo e loro accuratezza              │
│   ├─ Map/        mappa PMTiles + ricerca indirizzi offline      │
│   └─ Api/        login, profili, tempo reale, amministrazione   │
│  SQLite (/data/app.db) · mappa di Roma (/app/map/roma.pmtiles)  │
└─────────────────────────────────────────────────────────────────┘
          ▲  HTTPS (proxy / tunnel)
          │
   Browser: Leaflet + HTML/JS senza build
   (posizione GPS, tempo a piedi e fermata più vicina calcolati qui)
```

## Risoluzione dei problemi

### Amministratori

Dalla pagina **Amministrazione → Utenti** (menu ☰ → Amministrazione):

- ⭐ rende amministratore un utente, ☆ gli toglie i permessi. Il cambio vale entro un minuto, senza
  disconnettere la persona;
- ✉ manda per email il link per scegliere una nuova password (con Mailgun configurato);
- 🔑 genera una password temporanea; ✕ elimina l'account (non quello di un amministratore: prima
  togligli i permessi).

Non puoi togliere i permessi a te stesso e deve restare almeno un amministratore. L'account di
`ADMIN_EMAIL` torna amministratore a ogni riavvio: è l'accesso di emergenza.

### Le email d'invito non arrivano

In **Amministrazione → Sistema** premi "Invia un'email di prova a me": il messaggio di errore dice cosa
non va.

- "Mailgun ha rifiutato la chiave API": controlla `MAILGUN_API_KEY` e che `MAILGUN_REGION` sia quella
  dell'account (`eu` per gli account europei).
- "Mailgun non trova il dominio": `MAILGUN_DOMAIN` dev'essere il dominio di invio verificato su Mailgun.
- Nessun errore ma l'email non arriva: guarda lo spam e i log di Mailgun (*Send → Logs*). Con un
  dominio *sandbox* Mailgun consegna solo ai destinatari autorizzati.
- Il link nell'email porta all'indirizzo sbagliato: imposta `PUBLIC_URL`.

### Non riesco ad accedere

Se hai configurato Mailgun e `PUBLIC_URL`, usa **"Password dimenticata?"** nella pagina di accesso: funziona
anche per l'amministratore e sblocca l'account bloccato per troppi tentativi. Altrimenti guarda i log: `docker logs atac-monitor 2>&1 | grep -A1 Startup`. Possono dire che:

- la password è troppo corta (servono almeno 8 caratteri, con almeno 4 diversi);
- l'admin esiste già con un'altra password: il `.env` vale solo al primo avvio.

Per creare l'admin o reimpostarne la password a container avviato:

```bash
docker exec -it atac-monitor dotnet AtacMonitor.dll reset-admin                  # usa ADMIN_EMAIL e ADMIN_PASSWORD del .env
docker exec -it atac-monitor dotnet AtacMonitor.dll reset-admin tu@example.com   # chiede la password senza mostrarla
```

Il comando sblocca anche l'account se è bloccato per troppi tentativi falliti e indica quanti caratteri
ha la password impostata.

**Attenzione al `$` nel `.env`**: Docker Compose lo interpreta come una variabile e cambia la password.
Metti il valore tra apici singoli (`ADMIN_PASSWORD='pa$$word'`) oppure evita il `$`.

### La posizione non funziona

Il browser concede la posizione solo su HTTPS (o `localhost`). Se il segnale è impreciso, usa
**"Da: … → inserisci l'indirizzo"**.

## Sviluppo

Serve il .NET SDK 11.

```bash
dotnet tool restore
dotnet test
cd src/AtacMonitor
ASPNETCORE_ENVIRONMENT=Development dotnet run   # http://localhost:5278 · admin@example.com / password-di-sviluppo
```

Struttura del progetto, convenzioni e istruzioni per la mappa locale in sviluppo sono in
[CONTRIBUTING.md](CONTRIBUTING.md).

## Contribuire

[Segnalazioni e idee](https://github.com/matteo-campana/atac-monitor/issues) e pull request sono benvenute. Leggi prima [CONTRIBUTING.md](CONTRIBUTING.md): spiega
come preparare l'ambiente, i principi del progetto (privacy, nessun servizio esterno) e come firmare i
commit (DCO).

## Licenza

Bus Roma è software libero, distribuito con licenza
[GNU Affero General Public License v3.0 o successiva](LICENSE) (AGPL-3.0-or-later).

In breve: puoi usarlo, studiarlo, modificarlo e ridistribuirlo. Se offri una versione **modificata** come
servizio in rete, devi rendere disponibile il codice sorgente a chi la usa. L'app mostra un link al codice
sorgente nella pagina di accesso e nel menu. Di default punta a questo repository: se pubblichi una
versione modificata, imposta `SOURCE_CODE_URL` nel `.env` sull'indirizzo del tuo fork.

### Ringraziamenti

- Orari e posizioni dei mezzi: [Roma Servizi per la Mobilità](https://romamobilita.it), open data.
- Mappa e indirizzi: © [OpenStreetMap](https://www.openstreetmap.org/copyright) e i suoi contributori,
  tramite [Protomaps](https://protomaps.com).
- [Leaflet](https://leafletjs.com) e [protomaps-leaflet](https://github.com/protomaps/protomaps-leaflet)
  per la mappa nel browser.

Licenze e attribuzioni di terze parti sono elencate in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
