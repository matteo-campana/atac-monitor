# Come contribuire

Grazie per l'interesse verso Bus Roma! Sono benvenuti segnalazioni di bug, idee, correzioni, documentazione
e nuovo codice. Questa guida spiega come lavoriamo, così il tuo contributo arriva al traguardo senza
sorprese.

## Indice

- [Prima di iniziare](#prima-di-iniziare)
- [Segnalare un bug](#segnalare-un-bug)
- [Proporre una funzionalità](#proporre-una-funzionalità)
- [Problemi di sicurezza](#problemi-di-sicurezza)
- [Ambiente di sviluppo](#ambiente-di-sviluppo)
- [Struttura del progetto](#struttura-del-progetto)
- [Principi del progetto](#principi-del-progetto)
- [Stile del codice](#stile-del-codice)
- [Test](#test)
- [Messaggi di commit](#messaggi-di-commit)
- [Pull request](#pull-request)
- [Revisione del codice](#revisione-del-codice)
- [Firma dei contributi (DCO)](#firma-dei-contributi-dco)
- [Licenza](#licenza)

## Prima di iniziare

- **Cerca tra le [issue](https://github.com/matteo-campana/atac-monitor/issues)** se qualcuno ha già segnalato lo stesso problema o proposto la stessa idea.
- **Per modifiche importanti apri prima una issue.** Sono importanti le nuove funzionalità, i cambi
  all'algoritmo delle stime e i nuovi servizi o dipendenze. Così ci accordiamo sull'approccio prima che tu
  scriva molto codice. Per correzioni piccole ed evidenti puoi aprire direttamente una pull request.
- **Una modifica, una pull request.** Le PR piccole e mirate si rivedono e si accettano molto più in
  fretta.
- **Sii gentile.** Rispetta chiunque partecipi, critica il codice e non le persone, e dai per scontata la
  buona fede. Chi non lo fa può essere escluso dal progetto.

## Segnalare un bug

Apri una [issue](https://github.com/matteo-campana/atac-monitor/issues/new) indicando:

1. **cosa è successo** e **cosa ti aspettavi**;
2. **come riprodurlo**: linea, fermata, ora del giorno e passi nell'interfaccia;
3. **dove**: browser e sistema operativo, telefono o desktop, versione dell'app (menu ☰ → Informazioni);
4. **i log**, se sono utili: `docker logs atac-monitor`.

Prima di allegarli, togli dai log e dagli screenshot email, indirizzi di casa e posizioni.

Per le stime sbagliate aiutano molto linea, fermata, ora, la stima mostrata e il tempo reale di arrivo
del bus.

## Proporre una funzionalità

Apri una issue che descriva il **problema** da risolvere prima della soluzione: chi lo incontra, quando,
e perché le funzioni attuali non bastano. Valuteremo insieme se rientra negli obiettivi del progetto
(vedi [Principi del progetto](#principi-del-progetto)).

## Problemi di sicurezza

**Non aprire issue pubbliche per le vulnerabilità.** Usa la
[segnalazione privata di GitHub](https://github.com/matteo-campana/atac-monitor/security/advisories/new) (scheda *Security* → *Report a
vulnerability*). Indica:

- la versione;
- i passi per riprodurre il problema;
- l'impatto: per esempio accesso ai profili di altri utenti, aggiramento del login o lettura della
  posizione.

Risponderemo il prima possibile e concorderemo con te i tempi della correzione e della divulgazione.

## Ambiente di sviluppo

Prerequisiti:

- [.NET SDK 11](https://dotnet.microsoft.com/download);
- Docker, per costruire l'immagine e per avere la mappa locale;
- un browser recente.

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
- I dati di sviluppo stanno in `src/AtacMonitor/data/`, che git ignora: cancellala per ripartire da zero.
- **Mappa locale in sviluppo**: senza, l'app usa le tile online di OpenStreetMap. Per averla, copia il
  file dall'immagine pubblicata (oppure da una costruita da te con `docker build -t atac-monitor .`):

  ```bash
  mkdir -p src/AtacMonitor/data/map
  docker create --name tmp ghcr.io/matteo-campana/atac-monitor:latest
  docker cp tmp:/app/map/roma.pmtiles src/AtacMonitor/data/map/ && docker rm tmp
  ```

- **Migrazioni del database**: dopo aver modificato le entità in `Data/`:

  ```bash
  cd src/AtacMonitor
  dotnet ef migrations add NomeDescrittivo -o Data/Migrations
  ```

## Struttura del progetto

| Percorso | Contenuto |
|---|---|
| `src/AtacMonitor/Gtfs/` | Import del GTFS statico, modello compatto in memoria, aggiornamento notturno |
| `src/AtacMonitor/Realtime/` | Lettura del feed GTFS-Realtime, posizionamento dei bus sul tracciato, passaggi alle fermate |
| `src/AtacMonitor/Eta/` | Modello dei tempi di percorrenza e calcolo degli arrivi |
| `src/AtacMonitor/Map/` | Mappa locale (PMTiles) e ricerca indirizzi offline |
| `src/AtacMonitor/Api/` | Endpoint HTTP (login, profili, linee, fermate, tempo reale, amministrazione) |
| `src/AtacMonitor/Data/` | Database SQLite (Entity Framework Core) e migrazioni |
| `src/AtacMonitor/wwwroot/` | Interfaccia web: HTML, CSS e JavaScript (moduli ES), senza build |
| `tests/AtacMonitor.Tests/` | Test xUnit, con un piccolo GTFS sintetico in `TestGtfs.cs` |

## Principi del progetto

Le proposte che vanno contro questi principi difficilmente verranno accettate, quindi conviene
conoscerli prima.

1. **La posizione resta sul telefono.** Fermata più vicina, tempo a piedi e "esci tra" si calcolano nel
   browser. Non aggiungere codice che invii al server le coordinate GPS dell'utente.
2. **Nessun servizio esterno durante l'uso.** Mappa e ricerca indirizzi sono locali. Le sole richieste
   esterne sono i dati di Roma Mobilità, letti dal server. Niente CDN, analytics, font remoti o
   geocoder online. Uniche eccezioni, spente di default e attive solo se configurate da chi ospita
   l'app: le statistiche con un'istanza Umami e l'invio degli inviti per email con Mailgun (solo dal
   server, solo quando un amministratore invia un invito).
3. **Stime calcolate da noi.** Le previsioni ATAC non si usano come fonte delle stime. I miglioramenti
   all'algoritmo vanno spiegati e, se possibile, misurati.
4. **Leggero e facile da ospitare.** Un solo container, SQLite e niente servizi aggiuntivi (Redis, code,
   database esterni) senza un motivo forte. Deve girare bene su un homelab modesto.
5. **Rispetto per le fonti dati.** Non leggere il feed più spesso del necessario: il minimo è 10 secondi
   e i dati cambiano circa ogni 30. Mantieni le attribuzioni di OpenStreetMap e Roma Mobilità.
6. **Interfaccia in italiano**, che si adatta al tema del sistema e si usa bene col pollice su un telefono.

## Stile del codice

Le regole di base (indentazione, fine riga, ecc.) sono in [`.editorconfig`](.editorconfig): configura il
tuo editor per rispettarle. Prima di aprire una PR esegui:

```bash
dotnet format --verify-no-changes
```

### C#

- Segui le [convenzioni di codifica C# di Microsoft](https://learn.microsoft.com/dotnet/csharp/fundamentals/coding-style/coding-conventions):
  namespace a livello di file, `var` quando il tipo è evidente, campi privati `_camelCase`.
- Nullable abilitato: niente avvisi nuovi in compilazione.
- Le API sono *minimal API* raggruppate per area in `Api/*Endpoints.cs`. Le regole di calcolo stanno fuori
  dagli endpoint, in classi testabili.
- Commenti e messaggi per l'utente **in italiano**. I commenti spiegano il *perché*, non ripetono il codice.
- Gli errori mostrati all'utente devono essere comprensibili e azionabili, per esempio "Codice d'invito non
  valido o già usato", e non "Errore 400".

### JavaScript, HTML e CSS

- JavaScript moderno a moduli ES, **senza passaggi di build** e senza nuove dipendenze npm.
- La Content Security Policy vieta script e stili inline: niente attributi `style="…"` o `onclick="…"`
  nell'HTML. Usa classi CSS e `addEventListener`. Per i valori dinamici usa le proprietà personalizzate
  CSS impostate da JavaScript (`el.style.setProperty`).
- Il testo inserito con `innerHTML` passa sempre da `esc()`.
- Prova le modifiche all'interfaccia su un telefono (o in emulazione mobile), in tema chiaro e scuro.

### Librerie di terze parti

Le librerie incluse in `wwwroot/lib/` vanno aggiunte solo se strettamente necessarie, con il loro file
di licenza e una riga in [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md). La licenza deve essere
compatibile con l'AGPL-3.0.

## Test

```bash
dotnet test
```

- Ogni correzione di bug porta con sé un test che senza la correzione fallisce.
- Le modifiche a import GTFS, tracciamento dei veicoli, stime e ricerca indirizzi devono avere test in
  `tests/AtacMonitor.Tests/`. Se ti servono più casi, estendi il GTFS sintetico in `TestGtfs.cs`.
- I test non devono dipendere dalla rete né dall'ora reale: passa istanti fissi, come fanno i test
  esistenti.
- Le modifiche all'interfaccia vanno verificate a mano. Descrivi nella PR cosa hai provato e allega
  screenshot.

## Messaggi di commit

Usiamo [Conventional Commits](https://www.conventionalcommits.org/it/), in italiano:

```
<tipo>(<ambito facoltativo>): <descrizione breve all'imperativo>

<corpo facoltativo: cosa cambia e perché>

Signed-off-by: Nome Cognome <email@example.com>
```

- Tipi: `feat`, `fix`, `docs`, `test`, `refactor`, `perf`, `build`, `chore`.
- Ambiti tipici: `gtfs`, `realtime`, `eta`, `map`, `api`, `ui`, `auth`, `docker`.
- Esempio: `fix(eta): ignora le posizioni più vecchie di 10 minuti`.

## Pull request

1. Fai un [fork del repository](https://github.com/matteo-campana/atac-monitor/fork) e crea un branch dal ramo principale, per esempio `fix/stima-capolinea`.
2. Fai le modifiche, con i test e l'eventuale documentazione: README, `.env.example` e questa guida se
   cambia il flusso di lavoro.
3. Verifica che `dotnet test` e `dotnet format --verify-no-changes` passino. Gli stessi controlli girano
   in automatico sulla pull request (workflow [CI](.github/workflows/ci.yml)), insieme alla verifica delle
   intestazioni SPDX.
4. Firma i commit (vedi [DCO](#firma-dei-contributi-dco)).
5. Apri la pull request descrivendo:
   - **cosa** cambia e **perché**, con il riferimento alla issue (`Risolve #123`);
   - **come l'hai verificato**;
   - **screenshot** per le modifiche visibili;
   - eventuali **effetti sul deploy**: nuove variabili d'ambiente, migrazioni del database, nuova
     immagine Docker.

Checklist:

- [ ] I test passano e ce ne sono di nuovi per il comportamento cambiato
- [ ] Nessun dato personale, segreto o file pesante nel commit (vedi `.gitignore`)
- [ ] I nuovi file sorgente hanno l'intestazione SPDX
- [ ] Documentazione aggiornata
- [ ] Commit firmati con `Signed-off-by`

## Revisione del codice

Ogni modifica, anche dei maintainer, passa da una pull request con almeno una revisione.

- Chi rivede risponde di solito entro una settimana. Se non senti nessuno, un commento di sollecito è
  benvenuto.
- I commenti marcati **nit** sono suggerimenti facoltativi. Gli altri vanno risolti o discussi.
- Preferiamo il *squash merge*: il titolo della PR diventa il messaggio del commit, quindi deve seguire
  le [regole sui messaggi](#messaggi-di-commit).

## Firma dei contributi (DCO)

Non chiediamo un Contributor License Agreement. Ogni commit va però firmato secondo il
[Developer Certificate of Origin 1.1](https://developercertificate.org/): firmando dichiari di avere il
diritto di contribuire quel codice con la licenza del progetto. Basta aggiungere `-s` al commit:

```bash
git commit -s -m "fix(eta): …"
```

Il commit avrà la riga `Signed-off-by: Nome Cognome <email>`, che deve corrispondere all'autore del
commit. Se hai dimenticato la firma: `git commit --amend -s`, oppure `git rebase --signoff main` per più
commit.

## Licenza

Il progetto è distribuito con licenza **GNU Affero General Public License v3.0 o successiva**
([`LICENSE`](LICENSE)). Contribuendo accetti che il tuo contributo sia rilasciato con la stessa licenza.

Ogni nuovo file sorgente inizia con:

```csharp
// SPDX-FileCopyrightText: 2026 Gli autori di Bus Roma
// SPDX-License-Identifier: AGPL-3.0-or-later
```

Per il CSS usa la stessa intestazione in un commento `/* … */`.

L'AGPL vale anche per chi offre l'app come servizio in rete. Il link al codice sorgente mostrato
nell'app punta di default a https://github.com/matteo-campana/atac-monitor: se pubblichi una versione modificata, imposta `SOURCE_CODE_URL` sul
tuo fork.
