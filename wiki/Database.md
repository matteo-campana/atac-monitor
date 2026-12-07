# Database

Bus Roma usa **SQLite** in un solo file, `/data/app.db`, con **Entity Framework Core** e
**ASP.NET Core Identity**. Il modello è in [`Data/AppDbContext.cs`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Data/AppDbContext.cs).

- Le **migrazioni** si applicano da sole a ogni avvio (`Database.MigrateAsync()`).
- Il journal è in modalità **WAL**: letture e scritture concorrenti senza bloccarsi.
- Le date si salvano e si rileggono in **UTC**.
- I profili si caricano con *split query*, per non moltiplicare righe di linee e fermate.

## Schema

```mermaid
erDiagram
    AspNetUsers ||--o{ Profiles : "ha"
    Profiles ||--o{ ProfileLines : "segue"
    Profiles ||--o{ ProfileStops : "preferisce"
    AspNetUsers ||--o{ Invites : "crea"
    Invites ||--o{ InviteRedemptions : "usato da"
    AspNetUsers |o--o{ InviteRedemptions : "registrato con"

    AspNetUsers {
        string Id PK
        string Email
        bool IsAdmin
        datetime CreatedAt
    }
    Profiles {
        int Id PK
        string UserId FK
        string Name
        int SortOrder
    }
    ProfileLines {
        int Id PK
        int ProfileId FK
        string RouteId
    }
    ProfileStops {
        int Id PK
        int ProfileId FK
        string StopId
    }
    Invites {
        string Code PK
        string CreatedById
        datetime ExpiresAt
        int MaxUses
        int UseCount
        string Email
        string MailingList
        datetime RevokedAt
    }
    InviteRedemptions {
        long Id PK
        string InviteCode FK
        string UserId
        string Email
        datetime RedeemedAt
    }
    SegmentObservations {
        long Id PK
        string FromStopId
        string ToStopId
        string RouteId
        long DepartedAt
        byte DayType
        byte Hour
        float Seconds
    }
    EtaEvaluations {
        long Id PK
        string RouteId
        string StopId
        long PredictedAt
        int HorizonSec
        float ErrorSec
        bool InInterval
        bool Live
    }
```

`SegmentObservations` ed `EtaEvaluations` non sono legate agli utenti: contengono solo linee, fermate e tempi.
`RouteId` e `StopId` sono gli identificativi del GTFS, che sta in memoria e non nel database.

## Tabelle

### Utenti (Identity)

Le tabelle standard di Identity (`AspNetUsers`, `AspNetRoles`, …). `AppUser` aggiunge:

| Campo | Significato |
|---|---|
| `IsAdmin` | Amministratore. Diventa il claim `atac_admin` nel cookie. |
| `CreatedAt` | Data di registrazione. |

Password: almeno 8 caratteri, 4 diversi, email unica. Blocco di 15 minuti dopo 5 tentativi falliti.

### `Profiles`, `ProfileLines`, `ProfileStops`

| Tabella | Campi | Vincoli |
|---|---|---|
| `Profiles` | `Id`, `UserId`, `Name` (max 60), `SortOrder` | si cancella con l'utente |
| `ProfileLines` | `ProfileId`, `RouteId` | unico per (profilo, linea); si cancella con il profilo |
| `ProfileStops` | `ProfileId`, `StopId` (fermate preferite) | unico per (profilo, fermata) |

Restano invece **nel browser** (localStorage), non nel database: la partenza e la fermata scelte per ogni
profilo, gli indirizzi recenti, l'intervallo di aggiornamento, l'ultimo profilo aperto e gli avvisi nascosti.

### `Invites` e `InviteRedemptions`

| Campo di `Invites` | Significato |
|---|---|
| `Code` (chiave) | Codice d'invito. |
| `CreatedById`, `CreatedAt`, `ExpiresAt` | Chi l'ha creato, quando, fino a quando vale. |
| `MaxUses`, `UseCount` | Quante registrazioni ammette e quante ne ha avute (aggiornato in modo atomico). |
| `Email` | Invito personale: vale solo per questo indirizzo. |
| `MailingList` | Mailing list Mailgun a cui è stato inviato. |
| `Note` | Promemoria dell'amministratore (max 100). |
| `RevokedAt` | Disattivato. |
| `EmailSentAt`, `EmailError` | Esito dell'invio per email. |

`InviteRedemptions` registra **chi si è registrato con quale invito e quando**; l'email resta anche se
l'account viene eliminato.

### `SegmentObservations` — storico dei tempi

Una riga per ogni tempo reale misurato tra due fermate consecutive (vedi [[Come funzionano le stime]]).

| Campo | Significato |
|---|---|
| `FromStopId`, `ToStopId`, `RouteId` | Tratto e linea. |
| `DepartedAt` | Secondi Unix della partenza dalla prima fermata. |
| `DayType` | 0 feriale, 1 sabato, 2 festivo. |
| `Hour` | Ora locale. |
| `Seconds` | Durata misurata. |

Indicizzata per tratto/tipo di giorno/ora e per data. Le righe più vecchie di `HISTORY_DAYS` si cancellano
all'avvio e ogni giorno; quelle recenti si caricano in memoria all'avvio.

### `EtaEvaluations` — accuratezza

Una riga per ogni stima mostrata e poi verificata.

| Campo | Significato |
|---|---|
| `RouteId`, `StopId` | Linea e fermata. |
| `PredictedAt` | Secondi Unix del momento in cui la stima è stata mostrata. |
| `HorizonSec` | Quanto mancava all'arrivo secondo la stima. |
| `ErrorSec` | Arrivo reale − arrivo stimato (positivo = bus in ritardo rispetto alla stima). |
| `InInterval` | L'arrivo è caduto nell'intervallo mostrato. |
| `Live` | Bus in viaggio (`true`) o corsa da orario (`false`). |
| `DayType`, `Hour` | Tipo di giorno e ora. |

## Migrazioni

| Migrazione | Contenuto |
|---|---|
| `20261204181212_Initial` | Identity, profili, inviti, storico dei tempi. |
| `20261207131421_EtaEvaluations` | Tabella dell'accuratezza delle stime. |
| `20261207143610_InviteLinks` | Inviti per più persone, email, mailing list e registrazioni. |

Per aggiungerne una dopo aver cambiato le entità:

```bash
dotnet tool restore
cd src/AtacMonitor
dotnet ef migrations add NomeDescrittivo -o Data/Migrations
```

## Consultare il database

```bash
docker run --rm -it --volumes-from atac-monitor alpine sh -c \
  'apk add -q sqlite && sqlite3 -readonly /data/app.db ".tables"'
```

Meglio aprirlo in sola lettura: a container avviato l'app sta scrivendo. Per i backup vedi
[Installazione › Backup e ripristino](Installazione#backup-e-ripristino).
