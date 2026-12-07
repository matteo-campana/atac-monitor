# Come funzionano le stime

Bus Roma **non usa le previsioni ufficiali ATAC**. Calcola gli arrivi da sé, partendo da due fonti:

- la **posizione dei mezzi** dal feed GTFS-Realtime di Roma Mobilità (aggiornata circa ogni 30 s, con
  30–120 s di ritardo);
- i **tempi di percorrenza** tra fermate: quelli dell'orario all'inizio, poi quelli misurati dall'app.

Il codice è in [`Realtime/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Realtime) e
[`Eta/`](https://github.com/matteo-campana/atac-monitor/tree/main/src/AtacMonitor/Eta).

```mermaid
flowchart TB
    F["🛰️ Feed posizioni<br>GTFS-Realtime"] --> T["VehicleTracker<br>bus sul tracciato"]
    T --> P["Passaggi<br>alle fermate"]
    P --> AP["🕘 Appena passati"]
    P --> O["Tempi reali<br>tra fermate"]
    O --> DB[("SQLite<br>SegmentObservations")]
    O --> M["TravelTimeModel<br>storico + orario"]
    G["📅 GTFS statico<br>tempi da orario"] --> M
    T --> E["EtaCalculator"]
    M --> E
    E --> UI["⏱️ 7 min · 5–10"]
    UI --> A["EtaAccuracyTracker"]
    P --> A
    A --> DB2[("SQLite<br>EtaEvaluations")]
```

## 1. Il bus sul tracciato

Ogni corsa del GTFS appartiene a un **percorso tipo** (sequenza di fermate + tracciato). Il
[`VehicleTracker`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Realtime/VehicleTracker.cs) proietta la posizione GPS del
bus sul tracciato e ricava **quanti metri ha percorso** dall'inizio della corsa.

- La fermata indicata dal feed serve solo da **suggerimento** per cercare il punto giusto: se è sbagliata
  si riprova su tutto il tracciato.
- Se il bus è lontano dal tracciato è considerato **in deviazione** (bordo tratteggiato sulla mappa) e
  collocato tra la fermata precedente e la successiva.
- La posizione lungo il tracciato **non torna mai indietro**: gli arretramenti sono rumore GPS.
- Le posizioni più vecchie di 10 minuti si ignorano; un bus non più visto da 3 minuti si dimentica.

## 2. Passaggi alle fermate e tempi misurati

Un bus **lascia** una fermata quando la supera di 20 metri. Tra due letture del feed l'istante del
passaggio si ricava per **interpolazione**. Se le due posizioni distano più di 150 s, o il bus è fuori
percorso, il passaggio è segnato come **poco affidabile**: serve per "Appena passati" ma non per le misure.

Da due passaggi consecutivi si ottiene il **tempo reale del tratto** (da partenza a partenza). Ogni misura
si salva con:

- **tipo di giorno**: feriale, sabato o festivo. Sono festivi le domeniche, le festività nazionali, Pasqua e
  Pasquetta e i **SS. Pietro e Paolo (29 giugno)**, patroni di Roma
  ([`RomeClock.cs`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Time/RomeClock.cs));
- **ora** del giorno (fuso di Roma).

Si registrano solo i tratti delle linee che **almeno un utente segue**, e si conservano per
`HISTORY_DAYS` giorni (default 42). Il modello è per coppia di fermate, quindi linee che condividono un
tratto condividono anche le misure.

Per avere storico anche quando nessuno ha l'app aperta, il server legge il feed ogni
`BACKGROUND_INTERVAL` secondi (default 60) finché c'è almeno una linea seguita.

## 3. Il tempo di un tratto

Il [`TravelTimeModel`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Eta/TravelTimeModel.cs) stima ogni tratto mescolando:

- **orario**: il tempo medio del tratto nel GTFS per quel tipo di giorno e quell'ora (o l'ora più vicina,
  fino a ±4 h, o un altro tipo di giorno). Senza orario usa la distanza a ~15 km/h per i bus e ~14 km/h per i
  tram;
- **misure reali**: le ultime 40 misure per tratto, tipo di giorno e ora. Con meno di 6 misure si aggiungono
  quelle dell'ora precedente e della successiva.

Con almeno 3 misure il valore centrale è una media pesata tra la **mediana delle misure** e l'orario, dove
l'orario vale come **4 misure**:

```
centrale = (n · mediana + 4 · orario) / (n + 4)
basso    = (n · 20° percentile + 4 · orario · 0,85) / (n + 4)
alto     = (n · 80° percentile + 4 · orario · 1,30) / (n + 4)
```

All'inizio decide l'orario; dopo qualche giorno di storico prevalgono i dati reali:

| Misure nella fascia (n) | Peso dell'orario | Peso delle misure reali |
|---|---|---|
| 0–2 | 100% (solo orario, intervallo −15% / +30%) | 0% |
| 4 | 50% | 50% |
| 12 | 25% | 75% |
| 20 | 17% | 83% |
| 40 (massimo per ora) | 9% | 91% |

```mermaid
flowchart TD
    A["Tratto A → B<br>giorno feriale, ore 8"] --> B{"Misure reali<br>nella fascia ≥ 6?"}
    B -- no --> C["Aggiungi le misure<br>delle ore 7 e 9"]
    B -- sì --> D
    C --> D{"Misure ≥ 3?"}
    D -- no --> E["Solo orario<br>(×0,85 – ×1,30)"]
    D -- sì --> F["Mediana e percentili 20°/80°<br>mescolati con l'orario (peso 4)"]
    E --> G["Tempo del tratto:<br>centrale, basso, alto"]
    F --> G
```

## 4. L'arrivo di un bus in viaggio

```mermaid
flowchart LR
    BUS(("🚌")) -- "resto del<br>tratto 1" --> S1["fermata 1"] -- "tratto 2" --> S2["fermata 2"] -- "tratto 3" --> S3["📍 tua<br>fermata"]
```

**Esempio.** Un 81 è a metà di un tratto da 90 s, poi mancano due tratti da 120 s e 100 s (dal modello). Negli
ultimi 8 minuti ha impiegato il 30% in più del previsto:

| Passo | Calcolo | Risultato |
|---|---|---|
| Somma dei tratti | 45 + 120 + 100 | 265 s |
| Andatura (8 min osservati → correzione all'80%) | 1 + 0,30 × 0,8 | 1,24 |
| Correzione: 1 + 0,24 × 0,7 ≈ +17% sul primo tratto, un po' meno sui successivi | 52 + 139 + 114 | ~305 s |
| Meno la sosta alla tua fermata | − 20 s | ~285 s |
| Meno l'età della posizione (es. 40 s fa) | − 40 s | **~245 s ≈ 4 min** |
| Intervallo | percentili 20°/80° ± 30% dell'età della posizione | es. **3–6 min** |

I numeri sono indicativi: il calcolo esatto è in `EtaCalculator.Travel`.

L'[`EtaCalculator`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Eta/EtaCalculator.cs) somma i tratti che mancano tra la
posizione del bus e la fermata (il primo solo per la parte non ancora percorsa), usando per ciascuno l'ora
in cui il bus lo percorrerà.

**Correzione per l'andatura.** Confronta il tempo che il bus ha impiegato davvero negli ultimi 2–10 minuti
con quello previsto per la stessa distanza:

- rapporto > 1: va più lento del solito (traffico); < 1: più veloce. Il rapporto è limitato tra 0,6 e 2,2;
- se è quasi fermo da più di 3 minuti si usa 1,8;
- con poco tempo osservato la correzione è parziale (piena da 10 minuti in su);
- l'effetto vale per i tratti vicini e **svanisce** per quelli lontani (decadimento esponenziale, ~15 minuti);
- al capolinea, in attesa della partenza, non si applica: un bus fermo lì non è nel traffico.

**Altri aggiustamenti:**

- i tratti sono misurati da partenza a partenza: per l'**arrivo** si tolgono i 20 s medi di sosta;
- si tiene conto dell'**età della posizione**: la stima parte dall'istante della posizione, e l'intervallo
  si allarga del 30% dei secondi di ritardo;
- se il bus è al capolinea e la partenza da orario è nel futuro, si parte da quell'orario.

## 5. Le corse non ancora partite

Per le corse che secondo l'orario partiranno dal capolinea, e di cui non c'è ancora un bus nel feed, l'app
mostra "parte dal capolinea alle 18:42" con la stessa stima del percorso. L'intervallo si allarga
(−1 min, +3 min) perché le partenze possono slittare.

Il pannello mostra fino a **3 arrivi per direzione** entro **90 minuti**, e i bus passati negli ultimi
**30 minuti**.

## 6. "Esci tra X min"

Le etichette e i colori sono spiegati in [Guida utente › Esci tra X min](Guida-utente#esci-tra-x-min).

È calcolato **nel browser** ([`geo.js`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/wwwroot/js/geo.js)), con la stima
**più ottimistica** dell'arrivo (il bus potrebbe essere in anticipo):

```
tempo a piedi = distanza in linea d'aria × 1,3 / 4,8 km/h
margine       = arrivo minimo − tempo a piedi − 30 s

margine ≥ 60 s                         → "Esci tra N min"
0 ≤ margine < 60 s                     → "Esci ora"
correndo (≈ metà del tempo) arrivi
prima della stima centrale             → "Di corsa!"
altrimenti                             → "Non fai in tempo"
```

## Misurare l'accuratezza

L'[`EtaAccuracyTracker`](https://github.com/matteo-campana/atac-monitor/blob/main/src/AtacMonitor/Eta/EtaAccuracy.cs) tiene da parte le stime
**mostrate davvero** a qualcuno e, quando il bus passa dalla fermata, calcola l'errore.

- Per ogni corsa e fermata si tiene solo la prima stima di ogni **fascia di orizzonte** (0–2, 2–5, 5–10,
  10–15, 15–20, 20–30, oltre 30 min): chi tiene l'app aperta dieci minuti non registra centinaia di stime
  quasi uguali.
- L'arrivo reale è il passaggio meno i 20 s di sosta (al capolinea finale, il passaggio stesso).
- Una stima è "nell'intervallo" se l'arrivo cade tra basso e alto, con 30 s di tolleranza (le stime si
  leggono arrotondate al minuto).
- Le stime il cui passaggio non arriva entro 45 minuti, o è poco affidabile, si scartano e si contano a parte.

I risultati sono nella tabella `EtaEvaluations` (vedi [[Database]]) e in **Amministrazione → Sistema**
(vedi [[Amministrazione]]).

## Contribuire all'algoritmo

Le modifiche alle stime vanno **spiegate e, se possibile, misurate**: il pannello dell'accuratezza serve
proprio a confrontare prima e dopo. Le stime ATAC non si usano come fonte. Vedi [[Sviluppo]].
