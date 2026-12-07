# API HTTP

L'interfaccia web usa solo queste API: puoi usarle anche da uno script. Sono *minimal API* ASP.NET Core
raggruppate per area in `src/AtacMonitor/Api/*Endpoints.cs`.

## Convenzioni

- **JSON in camelCase**, sia nelle richieste sia nelle risposte. Le date sono ISO 8601 in UTC.
- **Autenticazione con cookie** `atac_auth` (HttpOnly, `SameSite=Strict`, 60 giorni con rinnovo). Si ottiene
  con `POST /api/auth/login`. Senza cookie le API rispondono `401`, senza permessi `403` (nessun redirect).
- **Errori** come `{ "error": "messaggio leggibile" }` con il codice HTTP adatto. Se i dati ATAC non sono
  ancora pronti: `503` con `{ "error": …, "loading": true }`.
- **Rate limit** su `/api/auth/*`: 20 richieste al minuto per indirizzo IP, poi `429`.
- Un percorso `/api/…` inesistente risponde `404`.

```mermaid
sequenceDiagram
    autonumber
    participant S as Script / browser
    participant A as Bus Roma
    S->>A: POST /api/auth/login {email, password}
    A-->>S: 200 {email, isAdmin} + Set-Cookie: atac_auth
    S->>A: GET /api/profiles/ (cookie)
    A-->>S: [{id: 1, name: "Casa → Lavoro", lines, stops}]
    S->>A: GET /api/profiles/1/live?stop=70549&interval=30
    A-->>S: {vehicles, arrivals, passed, alerts}
    Note over S,A: ripetere ogni 30 s, con refresh=true per forzare la lettura
```

Esempio con `curl`:

```bash
curl -c cookie.txt -H 'Content-Type: application/json' \
  -d '{"email":"tu@example.com","password":"…"}' https://bus.tuodominio.it/api/auth/login
curl -b cookie.txt https://bus.tuodominio.it/api/profiles/
```

### Codici di risposta

| Codice | Quando |
|---|---|
| `200` / `204` | Tutto bene (204 senza corpo). |
| `202` | Operazione avviata in sottofondo (`/api/admin/gtfs/update`). |
| `400` | Richiesta non valida: il messaggio in `error` spiega perché. |
| `401` | Manca il cookie o la sessione è scaduta. |
| `403` | Serve un amministratore. |
| `404` | Risorsa inesistente (o profilo di un altro utente). |
| `429` | Troppe richieste di autenticazione dallo stesso IP. |
| `502` | Mailgun ha rifiutato l'invio. |
| `503` | Dati ATAC o indice degli indirizzi in preparazione (`loading: true`). |

## Pubbliche

| Metodo | Percorso | Descrizione |
|---|---|---|
| GET | `/healthz` | `{ status, gtfsReady, gtfs }`. Usato dall'healthcheck di Docker. |
| GET | `/api/about` | Nome, versione, licenza, link al sorgente, se "Password dimenticata?" è attivo, configurazione di Umami (o `null`). |

## Autenticazione — `/api/auth`

| Metodo | Percorso | Corpo | Risposta |
|---|---|---|---|
| POST | `/login` | `{ email, password, remember }` | `{ email, isAdmin }` + cookie |
| GET | `/invite/{code}` | — | `{ email, expiresAt, personal }` se l'invito è valido |
| POST | `/register` | `{ email, password, inviteCode }` | `{ email, isAdmin }` + cookie |
| POST | `/forgot-password` | `{ email }` | `{ sent: true }` sempre, che l'account esista o no |
| POST | `/reset-password` | `{ userId, token, password }` | `{ email, isAdmin }` + cookie |
| POST | `/logout` | — | `204` |
| GET | `/me` | — | `{ email, isAdmin }` |
| POST | `/password` | `{ currentPassword, newPassword }` | `204` |

## Linee e fermate — `/api` (autenticato)

| Metodo | Percorso | Descrizione |
|---|---|---|
| GET | `/routes?q=8` | Linee il cui numero inizia con `q` (max 25; senza `q` tutte, max 500): `{ id, line, kind, headsigns }`. |
| GET | `/routes/{id}` | Dettaglio: per ogni direzione capolinea, fermate e tracciato (`[[lat, lon], …]`). |
| GET | `/stops?minLat=&minLon=&maxLat=&maxLon=` | Fermate nel riquadro (max 600). Riquadri più grandi di ~0,08° × 0,12° restituiscono una lista vuota. |
| GET | `/stops/{id}` | Una fermata e le linee che vi passano. |
| GET | `/stops/search?q=` | Fermate per codice esatto o nome (almeno 2 caratteri). |

## Mappa e indirizzi (autenticato)

| Metodo | Percorso | Descrizione |
|---|---|---|
| GET | `/api/map` | Informazioni sulla mappa locale (presente, zoom massimo, limiti, centro). |
| GET | `/map/roma.pmtiles` | Il file della mappa, con richieste Range ed ETag. |
| GET | `/api/geocode?q=&lat=&lon=` | Ricerca di indirizzi e luoghi (max 120 caratteri). `lat`/`lon` ordinano per vicinanza. `404` senza mappa locale, `503` se l'indice è in preparazione. |
| GET | `/api/geocode/reverse?lat=&lon=` | Indirizzo più vicino a un punto, oppure `204`. |

## Profili — `/api/profiles` (autenticato)

Ogni utente vede solo i propri profili.

| Metodo | Percorso | Descrizione |
|---|---|---|
| GET | `/` | Profili con linee e fermate preferite. |
| POST | `/` | Nuovo profilo `{ name }` (max 20 profili). |
| PUT | `/{id}` | Rinomina `{ name }`. |
| DELETE | `/{id}` | Elimina il profilo. |
| POST | `/{id}/lines` | Segue una linea `{ id }` (max 30). |
| DELETE | `/{id}/lines/{routeId}` | Smette di seguirla. |
| POST | `/{id}/stops` | Aggiunge una fermata preferita `{ id }` (max 50). |
| DELETE | `/{id}/stops/{stopId}` | La toglie. |
| GET | `/{id}/map` | Dettaglio delle linee seguite (fermate e tracciati) e delle preferite, per disegnare la mappa. |
| GET | `/{id}/live` | Stato in tempo reale, vedi sotto. |

### `GET /api/profiles/{id}/live`

| Parametro | Significato |
|---|---|
| `stop` | Id della fermata per cui calcolare gli arrivi (facoltativo). |
| `interval` | Intervallo di aggiornamento scelto dal client in secondi (default 30; `0` = manuale). Il server lo usa per decidere ogni quanto leggere il feed. |
| `refresh=true` | Legge subito il feed (non più spesso di 10 s). |
| `client` | Identificativo del client (default `web`), per distinguere più schede o dispositivi. |

Risposta (abbreviata):

```jsonc
{
  "serverTime": "…", "fetchedAt": "…", "feedTime": "…", "nextFetchAt": "…", "error": null,
  "stop": { "id": "…", "code": "…", "name": "…", "lat": 41.9, "lon": 12.5 },
  "vehicles": [ { "id", "label", "routeId", "line", "kind", "direction", "headsign",
                  "lat", "lon", "bearing", "ageSec", "occupancy", "offRoute", "passedStop", "nextStop" } ],
  "arrivals": [ { "routeId", "line", "direction", "headsign", "vehicleId", "vehicleLabel",
                  "live", "etaSec", "lowSec", "highSec", "stopsAway", "meters", "ageSec",
                  "departure", "pace", "tripId" } ],
  "passed":   [ { "routeId", "line", "headsign", "vehicleLabel", "secondsAgo" } ],
  "alerts":   [ { "id", "header", "description", "url", "cause", "effect", "severity",
                  "networkWide", "routeIds", "lines", "stops", "start", "end", "upcoming" } ]
}
```

- `live: false` = corsa non ancora partita; `departure` è l'ora di partenza dal capolinea.
- `pace` = andatura del bus rispetto al previsto (> 1 più lento).
- La posizione dell'utente **non** fa parte della richiesta: la fermata più vicina la sceglie il browser.

## Amministrazione — `/api/admin` (solo amministratori)

| Metodo | Percorso | Descrizione |
|---|---|---|
| GET | `/invites` | Inviti con stato, registrazioni e link. |
| POST | `/invites` | Crea un invito `{ note, days, maxUses, email, mailingList }`. |
| POST | `/invites/{code}/send` | Rinvia l'email dell'invito. |
| DELETE | `/invites/{code}` | Elimina l'invito se nessuno l'ha ancora usato, altrimenti lo disattiva: `{ deleted }`. |
| GET | `/mail` | Configurazione dell'invio email. |
| GET | `/mail/lists` | Mailing list dell'account Mailgun con il numero di iscritti. |
| POST | `/mail/test` | Email di prova all'amministratore. |
| GET | `/users` | Utenti. |
| POST | `/users/{id}/admin` | `{ isAdmin }`: promuove o declassa. |
| DELETE | `/users/{id}` | Elimina un utente (non un amministratore). |
| POST | `/users/{id}/reset-password` | Genera una password temporanea (`{ password }`) e chiude le sessioni aperte dell'utente. Non vale per sé stessi. |
| POST | `/users/{id}/send-reset` | Manda il link per una nuova password. |
| GET | `/status` | Stato di GTFS, feed, avvisi, storico, ora del server. |
| GET | `/accuracy?days=7` | Report di accuratezza (1–90 giorni). |
| POST | `/gtfs/update` | Avvia il download del GTFS (`202`). |
