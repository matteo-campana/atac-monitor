# Statistiche con Umami

Le statistiche d'uso sono **facoltative e spente di default**. Se hai un'istanza di
[Umami](https://umami.is) puoi sapere quante visite riceve l'app e quali funzioni si usano davvero.

## Configurazione

1. In Umami crea **un solo sito** (*Settings → Websites → Add website*) con il dominio di Bus Roma. Pagina
   di login e app stanno sullo stesso dominio e usano lo stesso sito.
2. Copia il *Website ID* e l'indirizzo dello script dal codice di tracciamento del sito.
3. Nel `.env`:
   ```bash
   UMAMI_SCRIPT_URL=https://umami.tuodominio.it/script.js
   UMAMI_WEBSITE_ID=xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx
   ```
4. `docker compose up -d`. Nel log compare `Statistiche d'uso attive con Umami`.

L'app carica lo script nelle pagine e autorizza da sola l'origine di Umami nella Content Security Policy
(`script-src` e `connect-src`). `UMAMI_SCRIPT_URL` dev'essere raggiungibile **dal browser** di chi usa l'app,
non solo dal server. Se l'app è in HTTPS, anche Umami deve esserlo.

```mermaid
flowchart LR
    UI["Interfaccia<br>(es. aggiungi linea 81)"] -- "track('aggiungi-linea', {linea: '81'})" --> S["stats.js<br>sanitize()"]
    S -- "evento non in EVENTS" --> X["🗑 scartato"]
    S -- "chiave non ammessa o valore<br>non breve/generico" --> X2["🗑 chiave tolta"]
    S -- "solo dati ammessi" --> U["Script Umami<br>(se configurato)"]
    U --> I[("La tua istanza Umami")]
```

## Eventi

Oltre alle visite l'app invia alcuni **eventi** (sezione *Events* di Umami):

| Evento | Dati |
|---|---|
| `login`, `registrazione` | — |
| `password-dimenticata`, `password-reimpostata` | — |
| `cambio-profilo`, `nuovo-profilo` | — |
| `aggiungi-linea`, `rimuovi-linea` | `linea` (es. `8`) |
| `scelta-fermata` | `modo`: mappa / elenco / auto |
| `preferita` | `azione`: aggiungi / togli |
| `partenza-indirizzo` | `modo`: ricerca / mappa / recente / gps |
| `ricerca-indirizzo` | `trovato`: si / no |
| `aggiornamento-manuale` | — |
| `cambio-intervallo` | `intervallo` (secondi) |
| `apri-avvisi`, `nascondi-avvisi` | `numero` |
| `tocca-arrivo` | `tipo`: live / orario |
| `apri-amministrazione` | — |
| `crea-invito` | `giorni`, `tipo`: personale / link, `invio`: nessuno / persona / lista |

## Privacy

Gli eventi **non contengono mai** posizione, indirizzi o testo cercato, email, codici d'invito né fermate. Lo
garantisce `wwwroot/js/stats.js`, che ha un elenco chiuso di eventi e di dati ammessi e scarta tutto il resto;
un test (`tests/js/stats.test.mjs`) gira in CI.

Query string e hash degli indirizzi non vengono inviati: il codice nei link d'invito e il token di reset non
finiscono nelle statistiche. Nella sezione **Informazioni** gli utenti vedono che l'istanza raccoglie
statistiche d'uso anonime.

## Aggiungere un evento

1. Aggiungi l'evento e le chiavi ammesse all'oggetto `EVENTS` in `stats.js`, con i valori possibili in commento.
   I valori passano solo se sono numeri o parole brevi senza spazi (massimo 20 caratteri).
2. Chiama `track('nome-evento', { chiave: valore })` dal punto giusto dell'interfaccia.
3. Aggiorna la tabella qui sopra e quella del README.
4. Non aggiungere mai dati che identificano una persona, un luogo o una fermata.
