# Guida utente

Questa pagina è per chi **usa** Bus Roma sul telefono o sul computer. Per installarla vedi [[Installazione]].

## In tre passi

```mermaid
flowchart LR
    A["📩 Apri il link<br>d'invito"] --> B["🔑 Scegli<br>la password"]
    B --> C["☰ Aggiungi<br>le tue linee"]
    C --> D["📍 Consenti<br>la posizione"]
    D --> E["⏱️ Guarda arrivi<br>ed 'Esci tra'"]
```

## Accesso

<table>
  <tr>
    <td align="center" width="50%"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-register.webp" width="240" alt="Registrazione con un invito"><br><sub>Registrazione con il link d'invito: il codice è già compilato</sub></td>
    <td align="center" width="50%"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-login.webp" width="240" alt="Pagina di accesso"><br><sub>Accessi successivi: email e password</sub></td>
  </tr>
</table>

| Situazione | Cosa fare |
|---|---|
| **Primo accesso** | Apri il link d'invito, scrivi email e password (almeno 8 caratteri, 4 diversi) e premi **Crea account**. Se l'invito ti è arrivato per email, l'indirizzo è già compilato e non si può cambiare. |
| **Accessi successivi** | Email e password nella scheda **Accedi**. Con **"Ricordami su questo dispositivo"** la sessione dura 60 giorni e si rinnova usando l'app. |
| **Password dimenticata** | Se l'istanza invia email, **"Password dimenticata?"** sotto il modulo: il link vale un'ora e una volta sola. Altrimenti chiedi all'amministratore una password temporanea. |
| **Troppi tentativi** | Dopo 5 password sbagliate l'account si blocca per 15 minuti. |
| **Cambiare password o uscire** | Menu ☰ → **Cambia password** / **Esci**. |

## Com'è fatto lo schermo

<p align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/desktop.webp" width="760" alt="Schermata principale su desktop: barra in alto, pannello degli arrivi e mappa"></p>

| Zona | Cosa trovi |
|---|---|
| **Barra in alto** | Il profilo attivo (tocca per cambiarlo), ⟳ aggiorna adesso (il numero rosso è il conto alla rovescia), ☰ menu. |
| **Mappa** | Le linee seguite con i mezzi in tempo reale, le fermate, la tua posizione (punto blu). |
| **Pulsanti sulla mappa** | ◎ centra sulla tua posizione, ⤢ inquadra tutte le linee. |
| **Pannello in basso** | Partenza ("Da: …"), fermata, avvisi, arrivi. Tocca la maniglia o trascinalo per ingrandirlo o ridurlo. |

Su desktop il pannello sta a sinistra e la mappa occupa il resto dello schermo; sul telefono il pannello sta
in basso, come negli screenshot qui sotto.

## Il pannello degli arrivi

<table>
  <tr>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-arrivals.webp" width="240" alt="Arrivi con Esci tra"><br><sub>Arrivi, intervalli ed "Esci tra"</sub></td>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-passed.webp" width="240" alt="Appena passati"><br><sub>Corse da orario e "Appena passati"</sub></td>
  </tr>
</table>

Per ogni linea e direzione vedi i prossimi passaggi (fino a 3 per direzione, entro 90 minuti). Ecco come
leggere una riga:

| Elemento | Esempio | Significato |
|---|---|---|
| Numero di linea | `81` | Colore della linea, uguale a quello sulla mappa. |
| Destinazione | Malatesta (MC) | Capolinea verso cui va il mezzo. ⚠️ se c'è un avviso sulla linea. |
| Posizione | 9 fermate · 2,7 km | Quante fermate e quanta strada mancano. Il pallino verde indica un mezzo in viaggio con posizione in tempo reale; "alla fermata" vuol dire che è lì adesso; "rallentato" che negli ultimi minuti va più piano del solito. |
| Partenza da orario | Parte dal capolinea alle 17:48 | Corsa non ancora partita: stima dall'orario. |
| Stima | **18 min** · 14–24 min | Valore centrale e intervallo probabile. Calcolati dall'app, non sono quelli ATAC (vedi [[Come funzionano le stime]]). |
| Consiglio | Esci tra 7 min | Quando uscire di casa, vedi sotto. |

### "Esci tra X min"

Il consiglio considera il **tempo a piedi** fino alla fermata più **30 secondi di margine** e usa la stima **più
ottimistica** dell'arrivo, perché il bus potrebbe essere in anticipo:

| Etichetta | Quando compare |
|---|---|
| 🟢 **Esci tra N min** | Hai almeno un minuto di margine. |
| 🟠 **Esci ora** | Il margine è sotto il minuto. |
| 🟠 **Di corsa!** | Camminando non arrivi, ma andando circa al doppio della velocità sì, prima della stima centrale. |
| 🔴 **Non fai in tempo** | Neanche correndo. Guarda il bus successivo. |

```mermaid
flowchart TD
    A["Arrivo più ottimistico<br>− tempo a piedi − 30 s"] --> B{"Margine ≥ 1 min?"}
    B -- sì --> OK["🟢 Esci tra N min"]
    B -- no --> C{"Margine ≥ 0?"}
    C -- sì --> NOW["🟠 Esci ora"]
    C -- no --> D{"Correndo arrivi prima<br>della stima centrale?"}
    D -- sì --> RUN["🟠 Di corsa!"]
    D -- no --> LATE["🔴 Non fai in tempo"]
```

Il tempo a piedi è calcolato **nel browser**: distanza in linea d'aria × 1,3 (le strade non sono dritte) a
4,8 km/h. Nell'intestazione vedi distanza e minuti a piedi, per esempio "390 m · 🚶 6 min".

### Appena passati

In fondo al pannello: i bus passati dalla fermata negli ultimi 30 minuti e quanti minuti fa. Utile per capire se
hai appena perso il tuo.

## Gli avvisi ATAC

<img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-alerts.webp" width="240" align="right" alt="Elenco degli avvisi ATAC">

Sopra gli arrivi compare un banner ⚠️ quando ci sono scioperi, deviazioni, lavori o fermate spostate che
riguardano:

- le **linee che segui**;
- la **fermata** scelta;
- **tutta la rete** (per esempio uno sciopero generale).

Tocca il banner per leggerli tutti, con le linee coinvolte, la causa, l'effetto e fino a quando valgono. Gli
avvisi **annunciati** (es. lo sciopero di domani) compaiono fino a 48 ore prima. Con ✕ nascondi dal banner quelli che hai
già letto: restano nell'elenco completo, e tornano nel banner se ATAC ne cambia il testo.

<br clear="right">

## La mappa

| Sulla mappa | Significato |
|---|---|
| Etichetta colorata con il numero | Un mezzo in servizio, orientato nella direzione di marcia. |
| Etichetta **grigia** | Ha appena superato la tua fermata. |
| Etichetta con **bordo tratteggiato** | È lontano dal tracciato: probabilmente in deviazione. |
| Linea colorata | Il percorso di una linea seguita. |
| Cerchi bianchi | Le fermate (ingrandisci per vederle tutte). |
| Punto blu | La tua posizione. |
| 🏠 | La partenza scelta a mano. |

Il tema chiaro o scuro segue quello del telefono.

<p align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-dark.webp" width="240" alt="Tema scuro"></p>

## La fermata

<img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-stop.webp" width="240" align="right" alt="Scelta di una fermata sulla mappa">

```mermaid
flowchart TD
    A{"Hai fissato<br>una fermata?"} -- sì --> F["Usa quella fermata"]
    A -- no --> B["📍 Auto: la più vicina alla partenza<br>tra le fermate delle linee seguite<br>e le preferite"]
    F -- "📍 Auto" --> B
```

- Tocca una fermata sulla mappa → **"Usa questa fermata"** per fissarla.
- **📍 Auto** torna alla più vicina.
- ☆ / ★ la aggiunge o la toglie dalle **preferite** del profilo.
- Dal menu ☰ puoi cercarla per nome o per codice (il numero sulla palina).
- Toccando una fermata vedi anche le linee che vi passano: tocca una linea grigia per seguirla.

<br clear="right">

## La partenza

<img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-address.webp" width="240" align="right" alt="Ricerca dell'indirizzo di partenza">

Di default è la **posizione GPS**. Tocca la riga **"Da: …"** per cambiarla.

```mermaid
flowchart TD
    G{"GPS disponibile<br>e preciso (≤ 100 m)?"} -- sì --> OK["Da: la tua posizione"]
    G -- no --> W["Il pannello lo segnala"]
    W --> S["Tocca 'Da: …'"]
    S --> S1["🔎 Cerca un indirizzo o un luogo"]
    S --> S2["🗺️ Scegli un punto sulla mappa"]
    S --> S3["🕘 Riusa un indirizzo recente"]
    S --> S4["📍 Torna al GPS"]
```

Puoi anche **premere a lungo sulla mappa → "Parti da qui"** e trascinare il segnaposto 🏠. La partenza si
ricorda per ogni profilo.

<br clear="right">

Esempi di ricerca che funzionano:

| Scrivi | Trova |
|---|---|
| `via appia nuova 123` | Via Appia Nuova, civico 123 |
| `p.za bologna` | Piazza Bologna |
| `via xx settembre 8` | Via Venti Settembre, civico 8 |
| `v.le trastevere` | Viale di Trastevere |
| `termini`, `colosseo` | Luoghi con nome |

La ricerca usa la mappa sul server di casa, non servizi esterni. Capisce le abbreviazioni romane (`p.za`,
`v.le`, `l.go`, `c.so`, `lgt`…) e i numeri scritti in lettere o romani. I civici sono quelli di OpenStreetMap:
se il tuo manca, ti viene proposto il più vicino sullo stesso lato della strada.

## Linee e profili

<table>
  <tr>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-lines.webp" width="240" alt="Ricerca di una linea"><br><sub>Menu ☰: cerca una linea e premi "Segui"</sub></td>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-menu.webp" width="240" alt="Profili e linee seguite"><br><sub>Profili, linee seguite e preferite</sub></td>
  </tr>
</table>

Un **profilo** è un insieme di linee seguite, fermate preferite e partenza. Per esempio:

| Profilo | Linee | Partenza | Fermata |
|---|---|---|---|
| Casa → Lavoro | 81, 160, 628 | GPS | 📍 Auto |
| Lavoro → Casa | 8, 75 | Indirizzo dell'ufficio | Fissata |

- **Seguire una linea**: menu ☰ → scrivi il numero → **Segui**. Una linea si segue sempre in entrambe le direzioni.
- **Smettere di seguirla**: ✕ accanto alla linea.
- **Nuovo profilo**: scrivi il nome e premi **Crea**. ✎ lo rinomina, 🗑 lo elimina.
- **Cambiare profilo**: dal menu a tendina nella barra in alto.
- Limiti: 20 profili, 30 linee e 50 fermate preferite per profilo.

## L'aggiornamento

Dal menu ☰ scegli ogni **30 secondi**, ogni **minuto** o **manuale** (⟳). Il server legge il feed ATAC al massimo
ogni 10 secondi: le posizioni cambiano circa ogni 30. In fondo al pannello vedi quando è stato l'ultimo
aggiornamento e quanto sono "vecchi" i dati ATAC.

## Informazioni

Menu ☰ → **Informazioni**: versione, licenza, link al codice sorgente e, se l'istanza le raccoglie, l'avviso
sulle statistiche d'uso anonime.

## Privacy, in breve

La tua posizione GPS **non lascia il telefono**: fermata più vicina, tempo a piedi ed "esci tra" si calcolano nel
browser. Gli indirizzi che cerchi arrivano solo al server di chi ospita l'app. Vedi [[Sicurezza e privacy]].
