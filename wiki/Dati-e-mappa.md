# Dati e mappa

## Fonti

| Dato | Fonte | Frequenza | Chi lo legge |
|---|---|---|---|
| Orari, linee, fermate, tracciati (GTFS statico) | [Roma Servizi per la Mobilità](https://romamobilita.it), open data | controllo ogni notte | server |
| Posizioni dei mezzi (GTFS-Realtime) | Roma Mobilità | ogni 30–60 s mentre serve | server |
| Avvisi di servizio (GTFS-Realtime) | Roma Mobilità | ogni 5 min mentre l'app è in uso | server |
| Mappa e indirizzi | © [OpenStreetMap](https://www.openstreetmap.org/copyright) tramite [Protomaps](https://protomaps.com) | inclusa nell'immagine | server |

Il browser parla **solo** con il server di casa (salvo Umami, se configurato, e le tile online di OSM se
manca la mappa locale).

## Import del GTFS statico

Il [`GtfsImporter`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Gtfs/GtfsImporter.cs) trasforma lo zip GTFS (~50 MB, ~5 milioni di righe di orari) in
un modello compatto in memoria ([`GtfsModel.cs`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Gtfs/GtfsModel.cs)):

- tiene **solo bus e tram** (le metro e i treni no) e solo le fermate vere (niente stazioni o ingressi);
- normalizza i nomi: "TERMINI (MA-MB-FS)" → "Termini (MA-MB-FS)", lasciando in maiuscolo le sigle brevi;
- raggruppa le corse in **percorsi tipo** (stessa sequenza di fermate e stesso tracciato) con i **tempi
  medi tra fermate per tipo di giorno e ora**: sono la base delle stime prima che ci sia storico;
- calcola la **distanza di ogni fermata lungo il tracciato**, usando quella dichiarata nel GTFS come
  suggerimento e la proiezione geometrica per correggerla o sostituirla; senza tracciato usa la spezzata
  tra le fermate;
- indicizza le fermate in una griglia di celle di ~1 km per le ricerche sulla mappa.

Il modello si salva in `/data/gtfs/model.bin` ([`GtfsSerializer`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Gtfs/GtfsSerializer.cs), formato
binario con intestazione `ATAC` e numero di versione): ai riavvii successivi si carica in pochi secondi senza
riscaricare nulla. Lo zip viene cancellato dopo l'import.

**Aggiornamento.** Ogni notte alle `GtfsUpdateHour` (default 4) il server fa una richiesta HEAD allo zip e
confronta `Last-Modified` (o la dimensione) con quella salvata. Se è cambiato, scarica e reimporta; il nuovo
modello sostituisce quello vecchio in blocco, e il tracciamento dei mezzi riparte da zero perché gli indici
cambiano. Si può forzare da **Amministrazione → Sistema → Riscarica dati ATAC**.

## Avvisi di servizio

Il [`ServiceAlertsService`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Realtime/ServiceAlerts.cs) legge il feed GTFS-Realtime degli avvisi
(scioperi, deviazioni, fermate soppresse o spostate). Per ogni avviso:

- sceglie il testo in italiano se c'è;
- capisce a cosa si riferisce: linee, fermate o **tutta la rete** (avvisi legati solo all'agenzia o al tipo
  di mezzo, come uno sciopero generale);
- lo mostra se è in corso, o se è **annunciato** e inizia entro 48 ore.

All'utente arrivano gli avvisi di tutta la rete, quelli sulle linee seguite e quelli sulla fermata scelta.
Un avviso legato solo ad altre linee non compare anche se cita fermate in comune. Gli errori di lettura non
bloccano mai gli arrivi: restano gli avvisi dell'ultima lettura riuscita.

## La mappa

La mappa è un unico file **PMTiles** vettoriale con strade, nomi, edifici, verde e acqua (niente immagini
satellitari), fino allo zoom 15.

**Come nasce.** Nel primo stadio del [`Dockerfile`](https://github.com/matteo-campana/atac-monitor/blob/main/Dockerfile) lo strumento
[`pmtiles`](https://github.com/protomaps/go-pmtiles) estrae dalla mappa mondiale di Protomaps solo l'area di
`MAP_BBOX` (default `12.23,41.65,12.86,42.10`, tutto il Comune di Roma, Ostia compresa), scaricando solo i
pezzi necessari. Le strade cambiano raramente: la mappa resta quella dell'immagine.

**Come si serve.** Il server cerca il file prima in `/data/map/roma.pmtiles` (così puoi sostituirlo senza
ricompilare) e poi in `/app/map/roma.pmtiles`. Lo serve su `/map/roma.pmtiles` **solo agli utenti
autenticati**, con richieste HTTP Range: il browser scarica solo i pezzi che servono. Lo disegna
protomaps-leaflet, con tema chiaro o scuro.

**Se manca** l'app ripiega sulle tile online di `tile.openstreetmap.org` e la ricerca indirizzi non è
disponibile.

### Usare una mappa diversa

- **Un'altra area**: compila dal sorgente con `MAP_BBOX` (vedi [Installazione › Compilare dal sorgente](Installazione#compilare-dal-sorgente)).
- **Un file già pronto**: copia il tuo `roma.pmtiles` (formato PMTiles v3, schema Protomaps) nel volume in
  `map/roma.pmtiles`. L'indice degli indirizzi si ricostruisce da solo entro 10 minuti.

## Ricerca indirizzi offline

L'[`AddressIndex`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Map/AddressIndex.cs) legge le tile del livello di zoom massimo della mappa e
costruisce un indice di **vie, numeri civici e luoghi con nome**. L'indirizzo cercato non esce mai dal server.

- I tratti di via con lo stesso nome che si toccano diventano una via sola; "Via Roma" a Ostia e altrove
  restano distinte.
- Nelle tile i civici non indicano la via: si assegnano alla **via con nome più vicina**.
- Il testo si normalizza: minuscole, senza accenti né punteggiatura, con le abbreviazioni romane espanse
  (`p.za`, `p.le`, `v.le`, `l.go`, `c.so`, `l.re`/`lgt`, `v.lo`, `circ.ne`, `staz.ne`, `v.`…).
- I numeri si riconoscono in cifre, lettere o romani: "4", "quattro" e "iv" sono la stessa cosa
  ("via iv novembre", "via xx settembre").
- Ogni parola cercata deve essere l'inizio di una parola diversa del nome, in qualsiasi ordine. Il punteggio
  premia la corrispondenza esatta e penalizza le parole in più; a parità vince il risultato più vicino.
- Se il civico manca si propone il più vicino **sullo stesso lato** della strada (pari/dispari).
- `/api/geocode/reverse` dà l'indirizzo più vicino a un punto ("Parti da qui").

## Attribuzioni

Mantieni sempre le attribuzioni di OpenStreetMap e Roma Mobilità. Le licenze di terze parti sono in
[THIRD_PARTY_NOTICES.md](https://github.com/matteo-campana/atac-monitor/blob/main/THIRD_PARTY_NOTICES.md).
