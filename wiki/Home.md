<p align="center">
  <img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/src/AtacMonitor/wwwroot/favicon.svg" width="80" alt="Logo di Bus Roma">
</p>

# Bus Roma — wiki

**Dove sono i tuoi bus e tram ATAC, e quando arrivano davvero.** Bus Roma è una web app da ospitare in
casa: mostra sulla mappa i mezzi delle linee che segui, calcola da sé gli arrivi alla tua fermata e ti dice
quando uscire di casa. La tua posizione resta sul telefono.

<p align="center">
  <img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/desktop.webp" alt="Bus Roma su desktop" width="800">
</p>

## Com'è fatta

<table>
  <tr>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-arrivals.webp" width="180" alt="Arrivi"><br><sub>Arrivi ed "Esci tra"</sub></td>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-alerts.webp" width="180" alt="Avvisi ATAC"><br><sub>Avvisi ATAC</sub></td>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-stop.webp" width="180" alt="Fermate sulla mappa"><br><sub>Fermate e linee</sub></td>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-dark.webp" width="180" alt="Tema scuro"><br><sub>Tema scuro</sub></td>
  </tr>
</table>

```mermaid
flowchart LR
    RM["🚌 Roma Mobilità<br>orari · posizioni · avvisi"] --> S["🏠 Bus Roma<br>sul tuo server"]
    S -- "arrivi stimati<br>mappa · avvisi" --> P["📱 Telefoni<br>tuoi e degli amici"]
    P -. "la posizione<br>resta qui" .-> P
```

## Da dove iniziare

| Se vuoi… | Leggi |
|---|---|
| installarla sul tuo server | [[Installazione]] |
| impostare porte, storico, email, statistiche | [[Configurazione]] |
| capire come si usa l'app | [[Guida utente]] |
| gestire inviti, utenti e lo stato del sistema | [[Amministrazione]] |
| mandare gli inviti per email | [[Email con Mailgun]] |
| sapere come usano l'app i tuoi amici | [[Statistiche con Umami]] |
| capire da dove vengono i minuti mostrati | [[Come funzionano le stime]] |
| conoscere i componenti interni | [[Architettura]], [[Dati e mappa]], [[Database]] |
| parlare con il server da uno script | [[API HTTP]] |
| sapere cosa resta privato | [[Sicurezza e privacy]] |
| contribuire al codice | [[Sviluppo]] |
| risolvere un problema | [[Risoluzione dei problemi]], [[FAQ]] |

## In breve

- 🚌 bus e tram **in tempo reale**, orientati nella direzione di marcia;
- ⏱️ **arrivi stimati da zero**, con un intervallo ("7 min, 5–10") che migliora con lo storico;
- 🚶 **"Esci tra X min"** in base al tempo a piedi fino alla fermata;
- ⚠️ **avvisi ATAC** (scioperi, deviazioni, fermate spostate) per le tue linee e per tutta la rete;
- 🗂️ **profili** come "Casa → Lavoro", ognuno con linee, fermate preferite e partenza;
- 🗺️ **mappa di Roma inclusa** e ricerca indirizzi offline: durante l'uso non si contattano servizi esterni;
- 👥 **per te e i tuoi amici**, con account su invito;
- 🔒 **privacy**: la posizione GPS non lascia il telefono.

## Il progetto in numeri

| | |
|---|---|
| Linguaggio del server | C# su ASP.NET Core (.NET 11) |
| Interfaccia | HTML, CSS e JavaScript a moduli ES, senza build; mappa con Leaflet |
| Database | SQLite (un file, `app.db`) |
| Distribuzione | un solo container Docker, immagine su `ghcr.io/matteo-campana/atac-monitor` |
| Fonti dati | GTFS e GTFS-Realtime di Roma Servizi per la Mobilità (open data), mappa © OpenStreetMap via Protomaps |
| Licenza | [AGPL-3.0-or-later](https://github.com/matteo-campana/atac-monitor/blob/main/LICENSE) |

## Link utili

- [Repository](https://github.com/matteo-campana/atac-monitor) · [Issue](https://github.com/matteo-campana/atac-monitor/issues) · [Immagine Docker](https://github.com/matteo-campana/atac-monitor/pkgs/container/atac-monitor)
- [README](https://github.com/matteo-campana/atac-monitor#readme) · [Guida al rilascio su homelab](https://github.com/matteo-campana/atac-monitor/blob/main/docs/deploy.md) · [CONTRIBUTING](https://github.com/matteo-campana/atac-monitor/blob/main/CONTRIBUTING.md)

> Questa wiki è generata dalla cartella [`wiki/`](https://github.com/matteo-campana/atac-monitor/tree/main/wiki) del repository: per correggerla apri
> una pull request su quei file (vedi [Sviluppo › Modificare la wiki](Sviluppo#modificare-la-wiki)).
