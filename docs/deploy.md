# Rilascio su un homelab

Questa guida porta Bus Roma su un server di casa con Docker. Per l'accesso da fuori casa usa
Nginx Proxy Manager e un tunnel Cloudflare, ma qualunque reverse proxy con HTTPS va bene.

- [Requisiti](#requisiti)
- [1. Installazione](#1-installazione)
- [2. Primo avvio e verifica](#2-primo-avvio-e-verifica)
- [3. Nginx Proxy Manager](#3-nginx-proxy-manager)
- [4. Cloudflare Tunnel](#4-cloudflare-tunnel)
- [5. Primo accesso e inviti](#5-primo-accesso-e-inviti)
- [Aggiornamenti](#aggiornamenti)
- [Backup e ripristino](#backup-e-ripristino)
- [Compilare dal sorgente](#compilare-dal-sorgente)
- [Problemi comuni](#problemi-comuni)

## Requisiti

- Un server Linux **x86-64** con Docker e il plugin Docker Compose.
- Circa **500 MB di RAM** liberi (il container usa circa 300 MB) e 500 MB di disco.
- Accesso a Internet in uscita verso `romamobilita.it`, da cui l'app legge orari e posizioni dei mezzi.
- Un dominio servito in **HTTPS**: il browser concede la posizione GPS solo su HTTPS.

## 1. Installazione

Bastano due file:

```bash
mkdir -p ~/atac-monitor && cd ~/atac-monitor
curl -fsSLO https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docker-compose.yml
curl -fsSL -o .env https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/.env.example
nano .env
```

Nel `.env` imposta almeno:

```dotenv
ADMIN_EMAIL=tu@example.com
ADMIN_PASSWORD='una-password-lunga'   # almeno 8 caratteri; con un "$" usa gli apici singoli
PORT=8080                             # porta pubblicata sull'host
```

In alternativa clona tutto il repository con
`git clone https://github.com/matteo-campana/atac-monitor.git`: il `docker-compose.yml` è lo stesso.

## 2. Primo avvio e verifica

```bash
docker compose pull
docker compose up -d
docker compose logs -f
```

Nei log devono comparire, nel giro di un minuto:

- `Amministratore … creato`
- `GTFS importato in …` (al primo avvio l'app scarica circa 50 MB di orari ATAC)
- `Indice indirizzi pronto in …`

Esci dai log con Ctrl+C e verifica:

```bash
curl -s http://localhost:8080/healthz
# {"status":"ok","gtfsReady":true,...}
docker ps --filter name=atac-monitor   # dopo un paio di minuti lo stato diventa "healthy"
```

## 3. Nginx Proxy Manager

Crea un **Proxy Host**:

| Campo | Valore |
|---|---|
| Domain Names | `bus.tuodominio.it` |
| Scheme | `http` |
| Forward Hostname / IP | IP del server (o `atac-monitor`, vedi sotto) |
| Forward Port | `8080` |
| Websockets Support | non serve |
| Block Common Exploits | attivo |

Nella scheda **SSL** non serve un certificato se il tunnel Cloudflare arriva a NPM in http: l'HTTPS lo
gestisce Cloudflare. Se invece esponi NPM direttamente su Internet, richiedi un certificato Let's Encrypt e
attiva *Force SSL*.

### NPM nella stessa rete Docker (facoltativo)

Per raggiungere l'app per nome, senza pubblicare la porta sull'host, crea accanto al
`docker-compose.yml` un file `docker-compose.override.yml`:

```yaml
services:
  atac-monitor:
    ports: !reset []
    networks: [npm]

networks:
  npm:
    external: true
    name: nome-della-rete-di-npm   # la trovi con: docker network ls
```

Rilancia con `docker compose up -d` e in NPM usa `atac-monitor` come *Forward Hostname* e `8080` come
porta.

## 4. Cloudflare Tunnel

Nel pannello Zero Trust → *Networks* → *Tunnels* → il tuo tunnel → *Public Hostname*, aggiungi:

| Campo | Valore |
|---|---|
| Subdomain / Domain | `bus` / `tuodominio.it` |
| Service | `http://<indirizzo-di-npm>:80`, come per gli altri servizi dietro NPM |

Per questo dominio **disattiva Rocket Loader** (*Speed* → *Optimization*) ed **Email Address Obfuscation**
(*Scrape Shield*). Entrambe le funzioni inseriscono script nelle pagine, e la Content Security Policy
dell'app li blocca.

Se vuoi un livello di protezione in più prima della pagina di login, puoi mettere il dominio dietro
**Cloudflare Access**. Non è obbligatorio: l'app ha già login, inviti e blocco dopo troppi tentativi.

## 5. Primo accesso e inviti

1. Apri `https://bus.tuodominio.it` e accedi con `ADMIN_EMAIL` e `ADMIN_PASSWORD`.
2. Dal menu ☰ cerca le tue linee e aggiungile al profilo. Puoi creare più profili, per esempio
   "Casa → Lavoro" e "Lavoro → Casa".
3. Per gli amici: menu ☰ → **Amministrazione** → **Inviti**. Scegli "Per una persona" (vale una volta)
   o "Per più persone" (vale fino al numero di iscrizioni che decidi). Il link si copia negli appunti.
   Con Mailgun configurato l'invito parte anche per email, a una persona o a una mailing list
   (vedi [Inviti per email con Mailgun](../README.md#inviti-per-email-con-mailgun)).

Con Mailgun e `PUBLIC_URL` configurati, chi dimentica la password la reimposta da solo con
**"Password dimenticata?"** nella pagina di accesso
(vedi [Password dimenticata](../README.md#password-dimenticata)).

Per ogni link la pagina di amministrazione mostra chi si è registrato e quando. Da lì puoi anche rendere
amministratore un amico (⭐), reimpostare la password di un utente o eliminarlo. La scheda Sistema mostra lo stato degli avvisi ATAC e, dopo qualche giorno
d'uso, quanto sono precise le stime.

Per sapere come usano l'app i tuoi amici puoi collegare la tua istanza di Umami: bastano
`UMAMI_SCRIPT_URL` e `UMAMI_WEBSITE_ID` nel `.env`
(vedi [Statistiche d'uso con Umami](../README.md#statistiche-duso-con-umami)).

## Aggiornamenti

A ogni modifica del ramo `main` viene pubblicata una nuova immagine.

```bash
cd ~/atac-monitor
docker compose pull && docker compose up -d
docker image prune -f   # facoltativo: elimina le immagini vecchie
```

Utenti, profili e storico dei tempi restano nel volume dei dati. Le migrazioni del database si applicano
da sole all'avvio.

Per restare su una versione precisa, imposta nel `.env` per esempio
`IMAGE=ghcr.io/matteo-campana/atac-monitor:1.0.0`. Le versioni disponibili sono nella pagina
[Packages](https://github.com/matteo-campana/atac-monitor/pkgs/container/atac-monitor) del repository.

## Backup e ripristino

L'unico file importante è il database `app.db`, con utenti, profili e storico dei tempi misurati. Le
chiavi in `keys/` evitano che gli utenti debbano rifare il login dopo un ripristino. Il resto si rigenera
da solo.

```bash
# backup (si può fare a container avviato)
docker run --rm --volumes-from atac-monitor -v "$PWD":/backup alpine \
  tar czf /backup/atac-backup-$(date +%F).tar.gz -C /data app.db keys

# ripristino
docker compose stop
docker run --rm --volumes-from atac-monitor -v "$PWD":/backup alpine \
  sh -c 'rm -f /data/app.db-wal /data/app.db-shm && tar xzf /backup/atac-backup-AAAA-MM-GG.tar.gz -C /data'
docker compose start
```

Per un backup automatico, metti il primo comando in un cron giornaliero.

## Compilare dal sorgente

Se preferisci non usare l'immagine pubblicata, o vuoi cambiare l'area della mappa (`MAP_BBOX` nel `.env`):

```bash
git clone https://github.com/matteo-campana/atac-monitor.git && cd atac-monitor
cp .env.example .env && nano .env
docker compose -f docker-compose.yml -f docker-compose.build.yml up -d --build
```

La prima build dura qualche minuto. Il server deve poter raggiungere GitHub, NuGet e `build.protomaps.com`,
da cui si estrae la mappa di Roma (circa 50 MB).

## Problemi comuni

| Sintomo | Causa e soluzione |
|---|---|
| "Email o password non corretti" al primo accesso | Vedi [Non riesco ad accedere](../README.md#non-riesco-ad-accedere): `docker exec -it atac-monitor dotnet AtacMonitor.dll reset-admin` |
| La posizione non viene chiesta o non funziona | Il sito deve essere aperto in **HTTPS**. Sul telefono controlla i permessi di posizione del browser per il dominio |
| La pagina resta bianca o i pulsanti non rispondono | Disattiva Rocket Loader su Cloudflare (vedi sopra) e ricarica la pagina |
| "Sto scaricando i dati ATAC…" per più di qualche minuto | Il server non raggiunge `romamobilita.it`: guarda `docker compose logs` |
| "Feed ATAC non raggiungibile" in fondo al pannello | Problema temporaneo di Roma Mobilità o della rete: l'app riprova da sola |
| Lo stato del container resta `unhealthy` | `docker compose logs` mostra l'errore. Spesso è RAM insufficiente: alza `mem_limit` nel compose |
