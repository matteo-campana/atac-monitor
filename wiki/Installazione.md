# Installazione

Bus Roma gira in **un solo container Docker**. L'immagine è già pronta su GitHub Container Registry e
contiene anche la mappa di Roma.

## Requisiti

- un server Linux **x86-64** con Docker e il plugin Docker Compose;
- circa **500 MB di RAM** liberi (il container ne usa circa 300 MB; il compose lo limita a 768 MB) e 500 MB di disco;
- accesso a Internet in uscita verso `romamobilita.it`, da cui l'app legge orari, posizioni dei mezzi e avvisi;
- per l'uso da telefono, un dominio servito in **HTTPS**: il browser concede la posizione GPS solo su HTTPS
  (o su `localhost`).

## Avvio rapido

```bash
mkdir -p ~/atac-monitor && cd ~/atac-monitor
curl -fsSLO https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docker-compose.yml
curl -fsSL -o .env https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/.env.example
nano .env                   # imposta ADMIN_EMAIL e ADMIN_PASSWORD (almeno 8 caratteri)
docker compose pull && docker compose up -d
```

Nel `.env` servono almeno:

```dotenv
ADMIN_EMAIL=tu@example.com
ADMIN_PASSWORD='una-password-lunga'   # almeno 8 caratteri; con un "$" usa gli apici singoli
PORT=8080                             # porta pubblicata sull'host
```

> ⚠️ `ADMIN_EMAIL` e `ADMIN_PASSWORD` servono **solo al primo avvio**, per creare l'amministratore.
> Cambiarle dopo non cambia la password: vedi [[Risoluzione dei problemi]].

Tutte le altre variabili sono descritte in [[Configurazione]].

## Primo avvio e verifica

```bash
docker compose logs -f
```

Nel giro di un minuto devono comparire:

- `Amministratore … creato`
- `GTFS importato in …` (al primo avvio l'app scarica circa 50 MB di orari ATAC e li elabora in ~30 s)
- `Indice indirizzi pronto in …`

Poi verifica lo stato:

```bash
curl -s http://localhost:8080/healthz
# {"status":"ok","gtfsReady":true,...}
docker ps --filter name=atac-monitor   # dopo un paio di minuti lo stato diventa "healthy"
```

Apri `http://<host>:8080`, accedi con le credenziali dell'amministratore e aggiungi le tue linee dal menu ☰.
Per invitare gli amici vedi [[Amministrazione]].

## Accesso da fuori casa

Qualunque reverse proxy con HTTPS va bene. La guida completa
[docs/deploy.md](https://github.com/matteo-campana/atac-monitor/blob/main/docs/deploy.md) spiega passo passo la combinazione **Nginx Proxy Manager +
Cloudflare Tunnel**. I punti da ricordare:

- l'app si fida delle intestazioni `X-Forwarded-For`, `X-Forwarded-Proto` e `X-Forwarded-Host` del proxy;
- i WebSocket non servono: l'interfaccia interroga il server a intervalli;
- su Cloudflare **disattiva Rocket Loader** ed **Email Address Obfuscation** per il dominio dell'app:
  inseriscono script nelle pagine e la Content Security Policy li blocca (pagina bianca o pulsanti che
  non rispondono);
- Cloudflare Access davanti al login è facoltativo: l'app ha già login, inviti e blocco dopo troppi tentativi.

### Proxy nella stessa rete Docker

Per non pubblicare la porta sull'host, crea accanto al `docker-compose.yml` un
`docker-compose.override.yml`:

```yaml
services:
  atac-monitor:
    ports: !reset []
    networks: [npm]

networks:
  npm:
    external: true
    name: nome-della-rete-del-proxy   # la trovi con: docker network ls
```

e nel proxy usa `atac-monitor:8080` come destinazione.

## Aggiornamenti

A ogni modifica del ramo `main` viene pubblicata una nuova immagine (`latest`); i tag `vX.Y.Z`
pubblicano anche `X.Y.Z` e `X.Y`.

```bash
cd ~/atac-monitor
docker compose pull && docker compose up -d
docker image prune -f   # facoltativo
```

Utenti, profili e storico restano nel volume; le migrazioni del database si applicano da sole all'avvio.
Per restare su una versione precisa imposta nel `.env`, per esempio,
`IMAGE=ghcr.io/matteo-campana/atac-monitor:1.1.2`. Le versioni sono nella pagina
[Packages](https://github.com/matteo-campana/atac-monitor/pkgs/container/atac-monitor).

## Backup e ripristino

Tutto è nel volume montato su `/data`:

| Percorso | Contenuto | Da salvare? |
|---|---|---|
| `app.db` | utenti, profili, inviti, storico dei tempi, accuratezza delle stime (SQLite) | **sì, è l'unico indispensabile** |
| `keys/` | chiavi dei cookie di login | consigliato: senza, tutti devono rifare il login |
| `gtfs/` | orari elaborati | no, si rigenerano |
| `map/roma.pmtiles` | mappa personalizzata (facoltativa) | solo se l'hai messa tu |

```bash
# backup (anche a container avviato)
docker run --rm --volumes-from atac-monitor -v "$PWD":/backup alpine \
  tar czf /backup/atac-backup-$(date +%F).tar.gz -C /data app.db keys

# ripristino
docker compose stop
docker run --rm --volumes-from atac-monitor -v "$PWD":/backup alpine \
  sh -c 'rm -f /data/app.db-wal /data/app.db-shm && tar xzf /backup/atac-backup-AAAA-MM-GG.tar.gz -C /data'
docker compose start
```

Per un backup automatico metti il primo comando in un cron giornaliero.

## Compilare dal sorgente

Se non vuoi usare l'immagine pubblicata, o vuoi una mappa di un'area diversa da Roma:

```bash
git clone https://github.com/matteo-campana/atac-monitor.git && cd atac-monitor
cp .env.example .env && nano .env        # eventualmente MAP_BBOX=lon_min,lat_min,lon_max,lat_max
docker compose -f docker-compose.yml -f docker-compose.build.yml up -d --build
```

La prima build dura qualche minuto. Il server deve raggiungere GitHub, NuGet e `build.protomaps.com`, da
cui si estrae la mappa (circa 50 MB). Con `MAP_BUILD` (es. `20261203`) scegli una data precisa della
mappa Protomaps invece della più recente. Vedi anche [[Dati e mappa]].
