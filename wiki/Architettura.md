# Architettura

Bus Roma è **un solo processo ASP.NET Core** (.NET 11) in un solo container: serve l'interfaccia web,
espone le API, legge i feed di Roma Mobilità in sottofondo e salva i dati in SQLite. Non ci sono code,
cache esterne o altri servizi.

```mermaid
flowchart TB
    RM["🚌 Roma Mobilità<br>GTFS · posizioni · avvisi"]
    subgraph C["📦 Container ASP.NET Core"]
        direction TB
        G["Gtfs/<br>orari → modello in memoria"]
        RT["Realtime/<br>bus sul tracciato · passaggi · avvisi"]
        E["Eta/<br>stime e accuratezza"]
        MP["Map/<br>PMTiles · indirizzi"]
        ML["Mail/<br>Mailgun (opz.)"]
        API["Api/<br>login · profili · live · admin"]
        DB[("SQLite<br>/data/app.db")]
        PM[("roma.pmtiles")]
        G --> RT --> E --> API
        MP --> API
        ML --> API
        API <--> DB
        RT --> DB
        PM --> MP
    end
    RM -- "orari, ogni notte" --> G
    RM -- "posizioni ogni 30–60 s,<br>avvisi ogni 5 min" --> RT
    B["🌐 Browser<br>Leaflet + HTML/JS senza build<br>GPS · tempo a piedi · fermata più vicina"] <-- "HTTPS via proxy" --> API
```

## Componenti del server

| Cartella | Classi principali | Ruolo |
|---|---|---|
| [`Gtfs/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Gtfs) | `GtfsImporter`, `GtfsStore`, `GtfsSerializer`, `GtfsUpdateService` | Importa lo zip GTFS statico in un modello compatto, lo salva su disco e lo aggiorna ogni notte. Vedi [[Dati e mappa]]. |
| [`Realtime/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Realtime) | `RealtimeService`, `VehicleTracker`, `ServiceAlertsService` | Legge il feed delle posizioni e quello degli avvisi, colloca i bus sul tracciato, rileva i passaggi. |
| [`Eta/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Eta) | `TravelTimeModel`, `EtaCalculator`, `EtaAccuracyTracker` | Tempi tra fermate, stime d'arrivo, verifica delle stime. Vedi [[Come funzionano le stime]]. |
| [`Map/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Map) | `MapTiles`, `PmtilesReader`, `AddressIndex`, `AddressService` | Serve la mappa PMTiles e costruisce l'indice degli indirizzi. |
| [`Api/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Api) | `*Endpoints`, `LiveBuilder`, `InviteRules`, `PasswordResetThrottle` | Minimal API raggruppate per area. Vedi [[API HTTP]]. |
| [`Data/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Data) | `AppDbContext`, migrazioni | Entity Framework Core su SQLite con ASP.NET Core Identity. Vedi [[Database]]. |
| [`Mail/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Mail) | `MailgunClient`, `InviteEmail`, `PasswordResetEmail` | Email facoltative. Vedi [[Email con Mailgun]]. |
| [`Time/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Time) | `RomeClock` | Fuso di Roma, tipo di giorno, festività (Pasqua con l'algoritmo di Meeus/Jones/Butcher). |
| [`Geo/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Geo) | `GeoMath` | Distanze e proiezioni sul tracciato. |
| radice | [`Program.cs`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Program.cs), [`AppOptions.cs`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/AppOptions.cs), [`AdminCli.cs`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/AdminCli.cs) | Avvio, configurazione, header di sicurezza, comando `reset-admin`, `--healthcheck`. |

## Servizi in sottofondo

| Servizio | Quando lavora |
|---|---|
| `GtfsUpdateService` | All'avvio carica `gtfs/model.bin` (o importa il GTFS se manca). Ogni notte alle `GtfsUpdateHour` (default 4) controlla con una richiesta HEAD se il GTFS è cambiato e, se sì, lo reimporta. |
| `RealtimeService` | Legge il feed delle posizioni all'intervallo più breve chiesto dai client con l'app aperta; altrimenti ogni `BackgroundIntervalSeconds` se qualcuno segue delle linee; altrimenti mai. Mai più spesso di `MinFetchIntervalSeconds`. Ogni giorno cancella lo storico scaduto. |
| `ServiceAlertsService` | Legge gli avvisi ogni 5 minuti, ma solo se il feed delle posizioni è stato letto negli ultimi 10 minuti (cioè se l'app è in uso). Alla prima apertura li legge subito. |
| `AddressService` | Costruisce l'indice degli indirizzi dalla mappa all'avvio; ogni 10 minuti controlla se il file della mappa è cambiato e, se sì, lo ricostruisce. |

Un client "con l'app aperta" è registrato a ogni chiamata a `/api/profiles/{id}/live` e scade da solo dopo
circa il doppio dell'intervallo scelto.

### Ogni quanto si legge il feed delle posizioni

```mermaid
flowchart TD
    A{"Dati GTFS pronti?"} -- no --> W["Attende"]
    A -- sì --> B{"Qualcuno ha l'app aperta<br>con aggiornamento automatico?"}
    B -- sì --> I1["Ogni N s = l'intervallo più breve scelto<br>(mai sotto MinFetchIntervalSeconds = 10)"]
    B -- no --> C{"Qualcuno segue delle linee<br>e BackgroundIntervalSeconds > 0?"}
    C -- sì --> I2["Ogni BackgroundIntervalSeconds<br>(default 60 s), per lo storico"]
    C -- no --> I3["Nessuna lettura automatica"]
    R["⟳ refresh=true<br>o prima richiesta"] --> X["Lettura subito, salvo<br>un'altra negli ultimi 10 s"]
```

## Il percorso di una richiesta "live"

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser
    participant API as /api/profiles/{id}/live
    participant RT as RealtimeService
    participant AL as ServiceAlertsService
    participant LB as LiveBuilder
    participant R as romamobilita.it
    B->>API: GET ?stop=70549&interval=30
    API->>RT: Touch(client, 30 s)
    opt refresh=true o nessuna lettura ancora
        API->>RT: RefreshNow()
        RT->>R: feed posizioni (.pb)
        R-->>RT: ~1400 veicoli
        RT->>RT: tracker, passaggi, storico, verifica stime
    end
    API->>AL: EnsureLoaded() (attesa massima pochi secondi)
    API->>LB: Build(linee seguite, fermata, adesso)
    LB-->>API: veicoli, arrivi, passati, avvisi
    API-->>B: JSON
    B->>B: fermata più vicina, tempo a piedi,<br>"Esci tra" (la posizione non esce dal telefono)
```

In parole:

1. Il browser chiama `GET /api/profiles/{id}/live?stop=…&interval=30` ogni 30 s (o quando si preme ⟳ con
   `refresh=true`).
2. Il server registra il client e, se serve, legge subito il feed (non più spesso di 10 s).
3. Il `LiveBuilder` compone la risposta: bus delle linee seguite, arrivi alla fermata (veicoli in viaggio +
   corse da orario), passaggi recenti, avvisi pertinenti.
4. Le stime mostrate vengono messe da parte per la verifica dell'accuratezza.
5. Il browser calcola da sé fermata più vicina, tempo a piedi ed "esci tra", senza mai mandare la posizione.

Se il GTFS non è ancora pronto, le API rispondono `503` con `{ "error": …, "loading": true }` e l'interfaccia
mostra "Sto scaricando i dati ATAC…".

## Interfaccia web

HTML, CSS e JavaScript a moduli ES in [`wwwroot/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/wwwroot), **senza build e
senza dipendenze npm**. Librerie incluse: [Leaflet](https://leafletjs.com) e
[protomaps-leaflet](https://github.com/protomaps/protomaps-leaflet) in `wwwroot/lib/`.

| File | Ruolo |
|---|---|
| `index.html`, `js/app.js` | App principale: pannello arrivi, menu, profili. |
| `js/map.js` | Mappa Leaflet, mezzi, fermate, segnaposto di partenza. |
| `js/geo.js` | Distanze, tempo a piedi, fermata più vicina, "esci tra": tutto nel browser. |
| `js/alerts.js` | Banner degli avvisi ATAC. |
| `js/api.js` | Chiamate al server e gestione degli errori. |
| `js/stats.js` | Eventi Umami con elenco chiuso dei dati ammessi. |
| `login.html`, `js/login.js` | Accesso, registrazione con invito, "Password dimenticata?". |
| `reset-password.html`, `js/reset.js` | Scelta della nuova password dal link ricevuto. |
| `admin.html`, `js/admin.js` | Pannello di amministrazione. |
| `css/app.css` | Stili, tema chiaro e scuro. |

La Content Security Policy vieta script e stili inline: niente `style="…"` o `onclick="…"` nell'HTML.

## Cartella dei dati

```
/data
├── app.db            # SQLite (WAL): utenti, profili, inviti, storico, accuratezza
├── app.db-wal/-shm   # file del journal WAL
├── gtfs/
│   ├── model.bin     # modello GTFS compatto (formato binario proprio)
│   └── version.txt   # versione del GTFS importato (Last-Modified del server)
├── keys/             # chiavi Data Protection (cookie di login, token di reset)
└── map/roma.pmtiles  # facoltativo: sostituisce la mappa inclusa in /app/map
```

## Uso di memoria

Il modello GTFS sta tutto in memoria: lo zip di ~50 MB con ~5 milioni di orari viene ridotto a "percorsi
tipo" con tempi medi per fascia oraria. Dopo un import il server forza una garbage collection compattante.
Con il GC in modalità workstation e `GCConserveMemory`, il container usa circa 300 MB.
