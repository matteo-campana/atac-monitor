# Sviluppo

Questa pagina riassume come lavorare sul codice. Le regole complete (stile, commit, PR, DCO) sono in
[CONTRIBUTING.md](https://github.com/matteo-campana/atac-monitor/blob/main/CONTRIBUTING.md).

## Ambiente

Prerequisiti: [.NET SDK 11](https://dotnet.microsoft.com/download), Docker (per l'immagine e la mappa
locale), un browser recente, Node.js per i test JavaScript.

```bash
git clone https://github.com/<il-tuo-utente>/atac-monitor.git
cd atac-monitor
dotnet tool restore          # dotnet-ef per le migrazioni
dotnet test                  # tutti i test devono passare

cd src/AtacMonitor
ASPNETCORE_ENVIRONMENT=Development dotnet run
# http://localhost:5278 · utente admin@example.com · password password-di-sviluppo
```

- Al primo avvio l'app scarica e importa gli orari ATAC (circa 30 secondi).
- I dati di sviluppo stanno in `src/AtacMonitor/data/` (ignorata da git): cancellala per ripartire da zero.
- **Mappa locale in sviluppo** (altrimenti si usano le tile online di OSM e la ricerca indirizzi è spenta):

  ```bash
  mkdir -p src/AtacMonitor/data/map
  docker create --name tmp ghcr.io/matteo-campana/atac-monitor:latest
  docker cp tmp:/app/map/roma.pmtiles src/AtacMonitor/data/map/ && docker rm tmp
  ```

## Struttura del repository

```
atac-monitor/
├── src/AtacMonitor/          # applicazione (vedi Architettura)
│   ├── Api/ Data/ Eta/ Geo/ Gtfs/ Mail/ Map/ Realtime/ Time/
│   ├── Protos/               # gtfs-realtime.proto, vector_tile.proto (compilati con Grpc.Tools)
│   └── wwwroot/              # interfaccia web senza build
├── tests/
│   ├── AtacMonitor.Tests/    # xUnit, con un GTFS sintetico in TestGtfs.cs
│   └── js/                   # test di node:test per i moduli JS
├── docs/                     # guida al rilascio, piano delle migliorie, screenshot
├── wiki/                     # sorgente di questa wiki
├── Dockerfile, docker-compose*.yml, .env.example
└── .github/workflows/        # CI, immagine Docker, wiki
```

Dettagli dei componenti in [[Architettura]].

## Principi del progetto

Le proposte che vanno contro questi principi difficilmente verranno accettate:

1. **La posizione resta sul telefono.** Niente codice che invii al server le coordinate GPS dell'utente.
2. **Nessun servizio esterno durante l'uso.** Niente CDN, analytics, font remoti o geocoder online, salvo
   Umami e Mailgun, spenti di default.
3. **Stime calcolate da noi.** Le previsioni ATAC non si usano come fonte; i miglioramenti all'algoritmo
   vanno spiegati e, se possibile, misurati.
4. **Leggero e facile da ospitare.** Un solo container, SQLite, niente Redis o code senza un motivo forte.
5. **Rispetto per le fonti dati.** Non leggere il feed più spesso di 10 s; mantenere le attribuzioni.
6. **Interfaccia in italiano**, tema chiaro e scuro, comoda col pollice.

## Convenzioni

- C#: convenzioni Microsoft, namespace a livello di file, `_camelCase` per i campi privati, nullable abilitato
  e **nessun avviso** (la CI compila con `-warnaserror`).
- Le API sono minimal API in `Api/*Endpoints.cs`; le regole di calcolo stanno in classi testabili fuori dagli
  endpoint (es. `InviteRules`, `PasswordResetThrottle`).
- Commenti e messaggi per l'utente **in italiano**; i commenti spiegano il *perché*.
- Errori per l'utente comprensibili e azionabili ("Codice d'invito non valido o già usato", non "Errore 400").
- JavaScript a moduli ES, senza build e senza dipendenze npm. Niente `style="…"`/`onclick="…"` (CSP); il testo
  in `innerHTML` passa sempre da `esc()`.
- Ogni file sorgente inizia con l'intestazione SPDX:

  ```csharp
  // SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
  // SPDX-License-Identifier: AGPL-3.0-or-later
  ```

## Test

```bash
dotnet test                         # test xUnit
node --test tests/js/*.test.mjs     # test dei moduli JS
dotnet format --verify-no-changes   # stile
```

| File di test | Cosa copre |
|---|---|
| `GtfsImporterTests` | import del GTFS, percorsi tipo, distanze lungo il tracciato |
| `RealtimeTests` | posizionamento dei bus, passaggi, tempi misurati, stime |
| `EtaAccuracyTests` | verifica delle stime e report |
| `ServiceAlertsTests` | lettura e filtro degli avvisi |
| `AddressIndexTests` | ricerca indirizzi, abbreviazioni, civici |
| `MapTilesTests` | lettura dei file PMTiles |
| `InviteTests`, `AdminRulesTests` | regole su inviti e amministratori |
| `PasswordResetTests`, `MailgunClientTests` | reset della password e invio email |
| `UmamiSettingsTests`, `BasicsTests` | configurazione e funzioni di base |
| `tests/js/stats.test.mjs` | filtro degli eventi Umami |

Regole: ogni correzione porta un test che senza la correzione fallisce; i test non dipendono dalla rete né
dall'ora reale (si passano istanti fissi); se servono più casi si estende il GTFS sintetico in `TestGtfs.cs`.
Le modifiche all'interfaccia si verificano a mano, su telefono o in emulazione, in tema chiaro e scuro.

## Migrazioni del database

```bash
cd src/AtacMonitor
dotnet ef migrations add NomeDescrittivo -o Data/Migrations
```

Si applicano da sole all'avvio. Vedi [[Database]].

## Dal fork al rilascio

```mermaid
flowchart LR
    I["💡 Issue<br>(per modifiche importanti)"] --> F["Fork e branch<br>fix/… o feat/…"]
    F --> C["Commit firmati<br>git commit -s"]
    C --> PR["Pull request"]
    PR --> CI{"CI verde?<br>build, test, format,<br>JS, SPDX"}
    CI -- no --> C
    CI -- sì --> R["Revisione<br>(almeno una)"]
    R --> M["Squash merge<br>su main"]
    M --> IMG["Immagine :latest<br>su GHCR"]
    M --> W["Wiki aggiornata<br>(se cambia wiki/)"]
    M -. "tag vX.Y.Z" .-> REL["Immagine :X.Y.Z"]
```

## Integrazione continua

| Workflow | Quando | Cosa fa |
|---|---|---|
| [`ci.yml`](https://github.com/matteo-campana/atac-monitor/blob/main/.github/workflows/ci.yml) | push su `main`, pull request | build con avvisi come errori, `dotnet test`, `dotnet format`, test e controllo di sintassi JS, verifica delle intestazioni SPDX |
| [`docker.yml`](https://github.com/matteo-campana/atac-monitor/blob/main/.github/workflows/docker.yml) | push su `main`, tag `v*` | build dell'immagine `linux/amd64` e pubblicazione su GHCR con tag `latest`, `X.Y.Z`, `X.Y` e `sha-…` |
| [`wiki.yml`](https://github.com/matteo-campana/atac-monitor/blob/main/.github/workflows/wiki.yml) | push su `main` che tocca `wiki/` | pubblica la cartella `wiki/` nella wiki di GitHub |

## Rilasciare una versione

1. Aggiorna `<Version>` in [`AtacMonitor.csproj`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/AtacMonitor.csproj): è quella
   mostrata in "Informazioni".
2. Aggiorna gli esempi di versione nel README, in `.env.example` e in `docs/deploy.md`.
3. Commit `chore: versione X.Y.Z` su `main`, poi tag `vX.Y.Z` e push del tag: il workflow pubblica
   `ghcr.io/matteo-campana/atac-monitor:X.Y.Z`.

## Commit e pull request

- [Conventional Commits](https://www.conventionalcommits.org/it/) in italiano:
  `fix(eta): ignora le posizioni più vecchie di 10 minuti`. Tipi: `feat`, `fix`, `docs`, `test`, `refactor`,
  `perf`, `build`, `chore`. Ambiti tipici: `gtfs`, `realtime`, `eta`, `map`, `api`, `ui`, `auth`, `docker`.
- Commit firmati con `git commit -s` ([DCO](https://developercertificate.org/)).
- Una modifica per PR, descrivendo cosa, perché, come l'hai verificato, screenshot ed effetti sul deploy
  (variabili d'ambiente, migrazioni).
- Squash merge: il titolo della PR diventa il messaggio del commit.

## Modificare la wiki

La wiki è generata dalla cartella [`wiki/`](https://github.com/matteo-campana/atac-monitor/tree/main/wiki) del repository:

- ogni file `Nome-Pagina.md` diventa la pagina "Nome Pagina"; `Home.md`, `_Sidebar.md` e `_Footer.md` sono
  la home, la barra laterale e il piè di pagina;
- i collegamenti tra pagine si scrivono con il nome della pagina tra doppie parentesi quadre, oppure come
  `[testo](Nome-Pagina#ancora)`;
- le immagini usano gli URL `raw.githubusercontent.com` dei file in `docs/`;
- dopo il merge su `main` il workflow `wiki.yml` copia la cartella nella wiki. Le modifiche fatte
  direttamente dal sito della wiki vengono sovrascritte al giro successivo: correggi sempre i file in `wiki/`.
