# Configurazione

Le impostazioni si scrivono nel file `.env` accanto al `docker-compose.yml` (vedi
[`.env.example`](https://github.com/matteo-campana/atac-monitor/blob/main/.env.example)) oppure direttamente come variabili d'ambiente del container.

Dentro l'app tutte le opzioni stanno nella sezione `Atac` della configurazione ASP.NET Core
([`AppOptions.cs`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/AppOptions.cs)): come variabile d'ambiente si scrivono
`Atac__NomeOpzione` (due trattini bassi). Il `docker-compose.yml` fa da ponte tra i nomi brevi del `.env` e
quelli del container. Dopo ogni modifica: `docker compose up -d`.

## Di cosa ho bisogno?

```mermaid
flowchart TD
    S(["Installazione base:<br>ADMIN_EMAIL, ADMIN_PASSWORD, PORT"]) --> Q1{"Vuoi mandare gli inviti<br>per email o avere<br>'Password dimenticata?'"}
    Q1 -- sì --> E["PUBLIC_URL + MAILGUN_API_KEY,<br>MAILGUN_DOMAIN, MAILGUN_REGION"]
    Q1 -- no --> Q2
    E --> Q2{"Vuoi sapere come<br>si usa l'app?"}
    Q2 -- sì --> U["UMAMI_SCRIPT_URL +<br>UMAMI_WEBSITE_ID"]
    Q2 -- no --> Q3
    U --> Q3{"Vuoi restare su<br>una versione precisa?"}
    Q3 -- sì --> I["IMAGE=ghcr.io/…:X.Y.Z"]
    Q3 -- no --> Q4
    I --> Q4{"Hai modificato<br>il codice?"}
    Q4 -- sì --> SC["SOURCE_CODE_URL<br>= il tuo fork"]
    Q4 -- no --> F(["Fatto: docker compose up -d"])
    SC --> F
```

Un `.env` completo di esempio:

```dotenv
ADMIN_EMAIL=tu@example.com
ADMIN_PASSWORD='una-password-lunga'
PORT=8080
BACKGROUND_INTERVAL=60
HISTORY_DAYS=42
PUBLIC_URL=https://bus.tuodominio.it
MAILGUN_API_KEY=la-tua-chiave
MAILGUN_DOMAIN=mg.tuodominio.it
MAILGUN_REGION=eu
UMAMI_SCRIPT_URL=https://umami.tuodominio.it/script.js
UMAMI_WEBSITE_ID=xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx
```

## Opzioni

### Base

| `.env` | Container | Default | Significato |
|---|---|---|---|
| `ADMIN_EMAIL`, `ADMIN_PASSWORD` | `Atac__AdminEmail`, `Atac__AdminPassword` | — | Amministratore creato al **primo** avvio. A ogni avvio quell'account torna amministratore (accesso di emergenza), ma la password non viene cambiata. |
| `PORT` | — | `8080` | Porta pubblicata sull'host. Dentro il container l'app ascolta sempre su 8080. |
| `IMAGE` | — | `ghcr.io/matteo-campana/atac-monitor:latest` | Immagine da usare, per esempio `:1.1.2` per fissare la versione. |
| `SOURCE_CODE_URL` | `Atac__SourceCodeUrl` | questo repository | Link al codice sorgente mostrato nell'app. Se pubblichi una versione modificata deve puntare al tuo fork (licenza AGPL). |

### Tempo reale e storico

| `.env` | Container | Default | Significato |
|---|---|---|---|
| `BACKGROUND_INTERVAL` | `Atac__BackgroundIntervalSeconds` | `60` | Secondi tra due letture del feed **ad app chiusa**, solo se qualcuno segue delle linee. Serve a costruire lo storico dei tempi. `0` la disattiva. |
| `HISTORY_DAYS` | `Atac__HistoryRetentionDays` | `42` | Giorni di tempi misurati da conservare. Lo storico più vecchio si cancella ogni giorno. |
| — | `Atac__MinFetchIntervalSeconds` | `10` | Intervallo minimo tra due letture del feed, anche manuali. Non abbassarlo: i dati cambiano circa ogni 30 s. |
| — | `Atac__GtfsUpdateHour` | `4` | Ora locale (0–23) del controllo notturno di nuovi orari ATAC. |
| — | `Atac__StaticGtfsUrl` | feed di Roma Mobilità | Zip del GTFS statico. |
| — | `Atac__VehiclePositionsUrl` | feed di Roma Mobilità | Feed GTFS-Realtime delle posizioni dei mezzi. |
| — | `Atac__ServiceAlertsUrl` | feed di Roma Mobilità | Feed GTFS-Realtime degli avvisi di servizio. Vuoto li disattiva. |
| — | `Atac__DataDir` | `/data` nel container | Cartella dei dati persistenti. |

### Email (facoltative)

| `.env` | Container | Default | Significato |
|---|---|---|---|
| `PUBLIC_URL` | `Atac__PublicUrl` | — | Indirizzo pubblico dell'app (es. `https://bus.tuodominio.it`), usato nei link delle email. Senza, "Password dimenticata?" resta spento. |
| `MAILGUN_API_KEY` | `Atac__MailgunApiKey` | — | Chiave API privata di Mailgun. |
| `MAILGUN_DOMAIN` | `Atac__MailgunDomain` | — | Dominio di invio verificato (es. `mg.tuodominio.it`). |
| `MAILGUN_REGION` | `Atac__MailgunRegion` | `us` | `eu` o `us`, come l'account Mailgun. |
| `MAIL_FROM` | `Atac__MailFrom` | `Bus Roma <noreply@MAILGUN_DOMAIN>` | Mittente delle email. |

Dettagli in [[Email con Mailgun]].

### Statistiche d'uso (facoltative)

| `.env` | Container | Default | Significato |
|---|---|---|---|
| `UMAMI_SCRIPT_URL` | `Atac__UmamiScriptUrl` | — | Indirizzo dello script di Umami, raggiungibile **dal browser**. |
| `UMAMI_WEBSITE_ID` | `Atac__UmamiWebsiteId` | — | Id del sito creato in Umami (un GUID). |

Dettagli in [[Statistiche con Umami]].

### Solo per la build dal sorgente

| `.env` | Default | Significato |
|---|---|---|
| `MAP_BBOX` | `12.23,41.65,12.86,42.10` | Area della mappa estratta durante la build: lon min, lat min, lon max, lat max. |
| `MAP_BUILD` | la più recente | Data della mappa Protomaps (es. `20261203`). |

## Controlli all'avvio

All'avvio l'app controlla la configurazione e scrive nel log cosa è attivo e cosa no, senza fermarsi:

| Messaggio | Cosa vuol dire |
|---|---|
| `Statistiche d'uso attive con Umami (…)` | Umami configurato correttamente. |
| `Statistiche Umami spente: servono sia …` | Uno dei due valori manca o non è valido (lo script dev'essere http/https, l'id un GUID). |
| `Invio email attivo con Mailgun (…)` | Mailgun configurato correttamente. |
| `Invio email spento: servono …` | Chiave, dominio, regione o mittente non validi. |
| `"Password dimenticata" spento: …` | Mailgun c'è ma manca `PUBLIC_URL`. |
| `Atac__PublicUrl non valido` | `PUBLIC_URL` deve essere un indirizzo http/https senza query string. |
| `Nessun amministratore: …` | Il database non ha admin e `ADMIN_EMAIL`/`ADMIN_PASSWORD` mancano. |
| `L'amministratore … esiste già e la sua password NON è quella di ADMIN_PASSWORD` | Il `.env` vale solo al primo avvio: vedi [[Risoluzione dei problemi]]. |

## Il carattere `$` nel `.env`

Docker Compose interpreta `$` come l'inizio di una variabile. Una password come `pa$$word` diventa
`pa$word` o peggio. Metti il valore tra apici singoli (`ADMIN_PASSWORD='pa$$word'`) oppure evita il `$`.

## Impostazioni fisse del container

Il [`Dockerfile`](https://github.com/matteo-campana/atac-monitor/blob/main/Dockerfile) imposta anche: `TZ=Europe/Rome`, un solo heap del garbage
collector (`DOTNET_gcServer=0`, `DOTNET_GCConserveMemory=5`) per contenere la RAM, l'utente non
privilegiato `app` e un `HEALTHCHECK` che ogni 60 s chiama `/healthz` (`dotnet AtacMonitor.dll --healthcheck`,
perché l'immagine non contiene curl).
