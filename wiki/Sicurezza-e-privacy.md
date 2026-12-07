# Sicurezza e privacy

Bus Roma è pensata per essere ospitata da una persona per sé e pochi amici. Questa pagina riassume cosa resta
privato e quali difese ci sono.

## Privacy

### Dove vanno i dati

```mermaid
flowchart LR
    subgraph T["📱 Telefono"]
        GPS["Posizione GPS"]
        CALC["Fermata più vicina<br>tempo a piedi · Esci tra"]
        LS["localStorage:<br>partenza, fermata, recenti"]
        GPS --> CALC
    end
    subgraph S["🏠 Server di casa"]
        DB[("Email, profili, inviti,<br>tempi dei bus")]
        IDX["Ricerca indirizzi<br>e mappa"]
    end
    RM["🚌 Roma Mobilità"]
    T -- "profilo + id fermata<br>(mai coordinate GPS)" --> S
    T -- "testo dell'indirizzo cercato<br>(non salvato)" --> IDX
    S -- "solo letture dei feed" --> RM
    S -. "solo se configurato:<br>inviti e reset" .-> MG["✉️ Mailgun"]
    T -. "solo se configurato:<br>eventi filtrati" .-> UM["📊 Umami"]
```

| Dato | Telefono | Server di casa | Esterni |
|---|---|---|---|
| Posizione GPS | ✅ | ❌ mai | ❌ |
| Partenza e fermata scelte | ✅ localStorage | ❌ | ❌ |
| Indirizzo cercato | ✅ | passa, non salvato | ❌ |
| Email e password (hash) | — | ✅ | Mailgun solo per le email inviate |
| Linee seguite e preferite | — | ✅ | ❌ |
| Eventi d'uso | — | — | Umami, solo se attivo e senza dati personali |
| Tempi dei bus | — | ✅ non legati agli utenti | ❌ |

### La posizione resta sul telefono

La posizione GPS **non viene mai inviata al server**. Fermata più vicina, tempo a piedi ed "esci tra" si
calcolano nel browser ([`geo.js`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/wwwroot/js/geo.js)). La richiesta degli arrivi contiene solo il profilo e
l'id della fermata. La `Permissions-Policy` concede la geolocalizzazione solo al sito stesso.

Anche partenza, fermata scelta e indirizzi recenti restano nel browser (localStorage).

### Nessun servizio esterno durante l'uso

| Cosa | Dove |
|---|---|
| Mappa | servita dal tuo server (file PMTiles) |
| Ricerca indirizzi | indice sul tuo server, costruito dalla mappa |
| Librerie JS, CSS, font | inclusi nell'immagine, niente CDN |
| Dati ATAC | letti **dal server**, non dal browser |

Le sole eccezioni, **spente di default** e attive solo se le configura chi ospita l'app:

- **Umami**: statistiche d'uso anonime, con un elenco chiuso di eventi (vedi [[Statistiche con Umami]]);
- **Mailgun**: invio di inviti e link di reset, solo dal server (vedi [[Email con Mailgun]]);
- **tile di OpenStreetMap**: solo se manca la mappa locale. In quel caso il browser manda a OSM solo l'origine
  del sito come Referer (`strict-origin-when-cross-origin`).

### Cosa sa il server

L'email degli utenti, i loro profili (linee e fermate preferite), gli inviti e da chi sono stati usati, gli
indirizzi cercati (che non vengono salvati) e i tempi misurati dei bus, che non sono legati a nessun utente.

## Account

- Registrazione **solo su invito**; un invito personale inviato per email vale solo per quell'indirizzo.
- Password di almeno 8 caratteri con almeno 4 caratteri diversi, salvate con l'hashing di ASP.NET Core Identity.
- **Blocco** di 15 minuti dopo 5 tentativi falliti.
- **Rate limit** di 20 richieste al minuto per IP su tutte le API di autenticazione.
- Il cookie viene confrontato con il database **ogni minuto**: cambio password, password temporanea o cambio
  dei permessi hanno effetto quasi subito sulle altre sessioni.
- Reset della password: link valido un'ora e una volta sola, risposta identica che l'account esista o no, un'email
  ogni 5 minuti per account, link costruito solo da `PUBLIC_URL`, token dopo il `#`.
- Gli amministratori non possono declassare sé stessi né l'ultimo admin, e non si può eliminare un admin.

## Cookie

`atac_auth`: `HttpOnly`, `SameSite=Strict`, `Secure` quando la richiesta è HTTPS, 60 giorni con rinnovo.
Le chiavi che lo firmano (ASP.NET Core Data Protection) stanno in `/data/keys`.

## Intestazioni HTTP

| Intestazione | Valore |
|---|---|
| `Content-Security-Policy` | `default-src 'self'`; immagini anche `data:` e tile OSM; niente script o stili inline; `frame-ancestors 'none'`. L'origine di Umami si aggiunge solo se configurato. |
| `X-Frame-Options` | `DENY` |
| `X-Content-Type-Options` | `nosniff` |
| `Referrer-Policy` | `strict-origin-when-cross-origin` |
| `Permissions-Policy` | `geolocation=(self), camera=(), microphone=()` |

Per questo funzioni come Rocket Loader di Cloudflare, che iniettano script, rompono l'interfaccia.

## Reverse proxy

L'app si fida delle intestazioni `X-Forwarded-For/Proto/Host` da qualunque proxy. **Non esporre la porta
8080 direttamente su Internet**: mettila dietro il tuo reverse proxy o tunnel, che sovrascrive quelle
intestazioni. Il rate limit per IP si basa su `X-Forwarded-For`.

## Container

- gira come utente non privilegiato `app`;
- l'unico volume scrivibile è `/data`;
- limite di memoria di 768 MB nel compose.

## Segnalare una vulnerabilità

**Non aprire issue pubbliche.** Usa la
[segnalazione privata di GitHub](https://github.com/matteo-campana/atac-monitor/security/advisories/new) (scheda *Security* → *Report a vulnerability*),
indicando versione, passi per riprodurre e impatto. Vedi [CONTRIBUTING](https://github.com/matteo-campana/atac-monitor/blob/main/CONTRIBUTING.md#problemi-di-sicurezza).
