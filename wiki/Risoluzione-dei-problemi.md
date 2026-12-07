# Risoluzione dei problemi

Il primo passo è quasi sempre il log:

```bash
docker compose logs --tail 200 atac-monitor
```

## Da dove partire

```mermaid
flowchart TD
    A{"La pagina si apre?"} -- no --> A1{"curl localhost:8080/healthz<br>dal server risponde?"}
    A1 -- no --> A2["docker compose logs:<br>container fermo o unhealthy (RAM?)"]
    A1 -- sì --> A3["Problema del proxy o del tunnel:<br>destinazione, porta, DNS"]
    A -- "sì, ma bianca" --> B1["Cloudflare: spegni Rocket Loader<br>ed Email Obfuscation"]
    A -- sì --> L{"Riesci ad accedere?"}
    L -- no --> L1["'Password dimenticata?'<br>oppure reset-admin"]
    L -- sì --> D{"Vedi gli arrivi?"}
    D -- "Sto scaricando i dati ATAC…" --> D1["Il server non raggiunge<br>romamobilita.it"]
    D -- "Feed ATAC non raggiungibile" --> D2["Temporaneo: l'app riprova"]
    D -- "nessuna fermata" --> D3["Segui almeno una linea<br>e consenti la posizione (HTTPS)"]
    D -- sì --> OK(["Tutto a posto"])
```

## Problemi comuni

| Sintomo | Causa e soluzione |
|---|---|
| "Email o password non corretti" al primo accesso | La password del `.env` non è quella salvata: vedi [Non riesco ad accedere](#non-riesco-ad-accedere). |
| La posizione non viene chiesta o non funziona | Il sito dev'essere in **HTTPS** (o `localhost`). Sul telefono controlla i permessi di posizione del browser per il dominio. Se il segnale è impreciso usa "Da: … → inserisci l'indirizzo". |
| Pagina bianca o pulsanti che non rispondono | Su Cloudflare disattiva **Rocket Loader** ed **Email Address Obfuscation**, poi ricarica. Qualunque proxy che inserisce script viene bloccato dalla Content Security Policy. |
| "Sto scaricando i dati ATAC…" per più di qualche minuto | Il server non raggiunge `romamobilita.it`: guarda il log. |
| "Feed ATAC non raggiungibile" in fondo al pannello | Problema temporaneo di Roma Mobilità o della rete: l'app riprova da sola. |
| Nessun bus sulla mappa | Linee senza servizio in quell'ora, oppure feed fermo: guarda **Amministrazione → Sistema → Ultima lettura feed**. |
| Lo stato del container resta `unhealthy` | Il log mostra l'errore. Spesso è RAM insufficiente: alza `mem_limit` nel compose. |
| La ricerca indirizzi dice che manca la mappa locale | Il file `roma.pmtiles` non c'è (build personalizzata?). Vedi [[Dati e mappa]]. |
| "Sto preparando l'elenco degli indirizzi" | L'indice si costruisce all'avvio: riprova tra qualche secondo. |
| Gli utenti devono rifare il login dopo un ripristino | Mancano le chiavi in `/data/keys`: includile nel backup. |
| Le stime sono poco precise | All'inizio l'app usa solo l'orario. Lascia `BACKGROUND_INTERVAL` attivo: dopo qualche giorno di storico prevalgono i tempi reali. Controlla **Amministrazione → Sistema → Accuratezza**. |
| Un avviso ATAC già finito resta visibile | Gli avvisi sono quelli del feed di Roma Mobilità; si possono nascondere dal banner. |
| Errore `429` | Troppe richieste di login dallo stesso IP: aspetta un minuto. Dietro un proxy, verifica che passi `X-Forwarded-For`. |

## Non riesco ad accedere

Se hai configurato Mailgun e `PUBLIC_URL`, usa **"Password dimenticata?"** nella pagina di accesso: funziona
anche per l'amministratore e sblocca l'account bloccato.

Altrimenti guarda i log di avvio:

```bash
docker logs atac-monitor 2>&1 | grep -A1 Startup
```

Possono dire che:

- la password è troppo corta (servono almeno 8 caratteri, con almeno 4 diversi);
- l'admin esiste già con un'altra password: il `.env` vale solo al primo avvio.

Per creare l'admin o reimpostarne la password a container avviato:

```bash
docker exec -it atac-monitor dotnet AtacMonitor.dll reset-admin                  # usa ADMIN_EMAIL e ADMIN_PASSWORD del .env
docker exec -it atac-monitor dotnet AtacMonitor.dll reset-admin tu@example.com   # chiede la password senza mostrarla
```

Il comando sblocca anche l'account bloccato per troppi tentativi e dice quanti caratteri ha la password
impostata: utile per scoprire problemi con il `$`.

**Attenzione al `$` nel `.env`**: Docker Compose lo interpreta come una variabile e cambia la password. Metti
il valore tra apici singoli (`ADMIN_PASSWORD='pa$$word'`) oppure evita il `$`.

## Le email non arrivano

In **Amministrazione → Sistema** premi "Invia un'email di prova a me" e leggi il messaggio. Vedi
[Email con Mailgun › Problemi](Email-con-Mailgun#problemi).

## Le statistiche Umami non compaiono

- Nel log deve esserci `Statistiche d'uso attive con Umami`; altrimenti uno dei due valori non è valido.
- `UMAMI_SCRIPT_URL` dev'essere raggiungibile dal **browser**, in HTTPS se l'app è in HTTPS.
- Un blocco pubblicità nel browser può fermare lo script.

## Aprire una segnalazione

Se il problema resta, apri una [issue](https://github.com/matteo-campana/atac-monitor/issues/new) con: cosa è
successo e cosa ti aspettavi, come riprodurlo (linea, fermata, ora), browser e versione dell'app (menu ☰ →
Informazioni), e le righe utili del log. **Togli da log e screenshot email, indirizzi e posizioni.**
