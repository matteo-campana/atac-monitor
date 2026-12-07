# FAQ

### Le stime sono quelle ufficiali ATAC?
No. Bus Roma le calcola da sé dalla posizione dei mezzi e dai tempi di percorrenza, prima quelli dell'orario e
poi quelli misurati giorno dopo giorno. Vedi [[Come funzionano le stime]].

### Perché un intervallo ("5–10 min") e non un numero solo?
Perché le posizioni arrivano con 30–120 s di ritardo e il traffico di Roma è imprevedibile: l'intervallo dice
quanto fidarsi della stima. Il pannello di amministrazione misura quante volte l'arrivo cade davvero lì dentro.

### Quanto ci mette a diventare precisa?
Da subito usa l'orario. Dopo qualche giorno con `BACKGROUND_INTERVAL` attivo e le linee seguite, lo storico
pesa più dell'orario. Lo storico si raccoglie solo per le linee che qualcuno segue.

### La mia posizione finisce sul server?
No. Fermata più vicina, tempo a piedi ed "esci tra" si calcolano nel telefono. Vedi [[Sicurezza e privacy]].

### Funziona per la metro o i treni?
No: l'app importa solo bus e tram.

### Funziona fuori Roma?
I dati sono quelli di Roma Mobilità. La mappa copre il Comune di Roma; per un'area diversa si compila dal
sorgente con `MAP_BBOX`. Per un'altra città servirebbero anche feed GTFS e GTFS-Realtime diversi
(`Atac__StaticGtfsUrl`, `Atac__VehiclePositionsUrl`, `Atac__ServiceAlertsUrl`), ma l'app non è pensata né
provata per altre reti (festività e fuso orario, per esempio, sono quelli di Roma).

### Posso installarla come app sul telefono?
Non è una app da store né una PWA completa, ma puoi aggiungerla alla schermata Home dal menu del browser
("Aggiungi a schermata Home"): si apre come un collegamento al sito.

### Posso farla usare a chiunque?
È pensata per te e pochi amici, con account su invito. Non c'è registrazione libera.

### Serve un server potente?
No: circa 300 MB di RAM e 500 MB di disco, su Linux x86-64 con Docker.

### Funziona su Raspberry Pi (ARM)?
L'immagine pubblicata è solo `linux/amd64`. Lo stadio che estrae la mappa nel `Dockerfile` scarica lo
strumento `pmtiles` per x86-64, quindi per ARM bisogna adattarlo.

### Ogni quanto si aggiornano i dati?
Le posizioni al massimo ogni 10 secondi (di solito 30 s, come sceglie l'utente), gli avvisi ogni 5 minuti mentre
l'app è in uso, gli orari ogni notte.

### Perché la mappa non ha le immagini satellitari?
È una mappa vettoriale di OpenStreetMap inclusa nel container: niente servizi esterni e pochi MB.

### Se modifico il codice e lo pubblico, cosa devo fare?
La licenza è AGPL-3.0-or-later: se offri una versione **modificata** come servizio in rete, devi rendere
disponibile il sorgente a chi la usa. Imposta `SOURCE_CODE_URL` sull'indirizzo del tuo fork.

### Come contribuisco?
Leggi [[Sviluppo]] e [CONTRIBUTING.md](https://github.com/matteo-campana/atac-monitor/blob/main/CONTRIBUTING.md).
Per modifiche importanti apri prima una issue.
