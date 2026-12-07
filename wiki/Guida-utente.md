# Guida utente

Questa pagina è per chi **usa** Bus Roma sul telefono o sul computer. Per installarla vedi [[Installazione]].

<table>
  <tr>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-light.webp" width="200" alt="Arrivi e mappa"><br><sub>Arrivi alla fermata più vicina</sub></td>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-stop.webp" width="200" alt="Scelta della fermata"><br><sub>Fermate e linee sulla mappa</sub></td>
    <td align="center"><img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-menu.webp" width="200" alt="Menu"><br><sub>Profili, linee e preferite</sub></td>
  </tr>
</table>

## Accesso

- **Primo accesso**: apri il link d'invito che hai ricevuto, scegli una password (almeno 8 caratteri, con
  almeno 4 caratteri diversi) e sei dentro. Gli inviti personali valgono una sola volta e, se arrivano per
  email, solo per quell'indirizzo.
- **Accessi successivi**: email e password. La sessione dura 60 giorni e si rinnova usando l'app.
- **Password dimenticata?**: compare nella pagina di accesso solo se l'istanza può inviare email. Il link
  ricevuto vale un'ora e una sola volta. Altrimenti chiedi all'amministratore una password temporanea.
- Dopo 5 tentativi sbagliati l'account si blocca per 15 minuti.
- **Cambia password** ed **Esci** sono nel menu ☰.

## Le prime cose da fare

1. **Aggiungi le tue linee**: menu ☰ → cerca il numero della linea. In alternativa ingrandisci la mappa,
   tocca una fermata e tocca una linea grigia. Una linea si segue sempre in entrambe le direzioni.
2. **Controlla la partenza**: di default è la tua posizione GPS.
3. Guarda gli arrivi nel pannello: la fermata è scelta da sola, la più vicina.

## Il pannello degli arrivi

Per ogni linea e direzione vedi i prossimi passaggi (fino a 3 per direzione, entro 90 minuti):

- **"7 min · 5–10"**: la stima centrale e l'intervallo in cui è probabile che arrivi il bus. Le stime sono
  calcolate dall'app, non sono quelle ufficiali ATAC (vedi [[Come funzionano le stime]]).
- **"parte dal capolinea alle 18:42"**: corsa non ancora partita, stimata dall'orario.
- **Esci tra X min / Esci ora / Di corsa! / Non fai in tempo**: il consiglio su quando uscire. Considera
  il tempo a piedi fino alla fermata più 30 secondi di margine, e usa la stima **più ottimistica**
  dell'arrivo: è prudente.
- **Appena passati**: i bus passati dalla fermata negli ultimi 30 minuti e quanti minuti fa.
- **Avvisi ATAC** (⚠️): un banner sopra gli arrivi per scioperi, deviazioni e fermate spostate che
  riguardano le tue linee, la tua fermata o tutta la rete. Gli avvisi annunciati (es. lo sciopero di domani)
  compaiono fino a 48 ore prima. Si possono nascondere.

### Il tempo a piedi

È calcolato **nel browser**: distanza in linea d'aria × 1,3 (le strade non sono dritte) a 4,8 km/h.
"Di corsa!" vuol dire che, andando circa al doppio della velocità, arrivi prima della stima centrale.

## La mappa

- I mezzi sono orientati nella **direzione di marcia** e colorati per linea.
- In **grigio**: hanno appena superato la tua fermata.
- Con il **bordo tratteggiato**: sono lontani dal tracciato, probabilmente in deviazione.
- Le fermate compaiono ingrandendo la mappa.
- Il tema chiaro o scuro segue quello del sistema.

## La fermata

- In **automatico** (📍 Auto) è la più vicina al punto di partenza tra le fermate delle linee seguite e le
  preferite.
- Tocca una fermata sulla mappa → **"Usa questa fermata"** per fissarla.
- ☆ / ★ la aggiunge o la toglie dalle **preferite** del profilo.
- Puoi cercare una fermata anche per nome o per codice (il numero sulla palina).

## La partenza

Di default è la **posizione GPS**. Se il segnale è debole (imprecisione oltre 100 m) o assente, il pannello
lo segnala. Tocca la riga **"Da: …"** per:

- cercare un indirizzo ("via appia nuova 123", "p.za bologna", "via xx settembre 8") o un luogo
  ("termini", "colosseo");
- scegliere un punto sulla mappa;
- riusare un indirizzo recente;
- tornare al GPS.

<img src="https://raw.githubusercontent.com/matteo-campana/atac-monitor/main/docs/screenshots/mobile-address.webp" width="200" align="right" alt="Ricerca dell'indirizzo">

Puoi anche **premere a lungo sulla mappa → "Parti da qui"** e trascinare il segnaposto 🏠. La partenza si
ricorda per ogni profilo.

La ricerca degli indirizzi usa la mappa sul server di casa, non servizi esterni. Capisce le abbreviazioni
romane (`p.za`, `v.le`, `l.go`…) e i numeri scritti in lettere o romani ("xx settembre", "iv novembre").
I civici sono quelli di OpenStreetMap: se il tuo manca, ti viene proposto il più vicino sullo stesso lato
della strada.

## I profili

Un profilo è un insieme di **linee seguite, fermate preferite e partenza**: per esempio "Casa → Lavoro"
e "Lavoro → Casa". Si creano, rinominano e cambiano dal menu ☰. Limiti: 20 profili, 30 linee e 50 fermate
preferite per profilo.

## L'aggiornamento

Dal menu ☰ scegli ogni **30 secondi**, ogni **minuto** o **manuale** (⟳). Il server legge il feed ATAC al
massimo ogni 10 secondi, qualunque cosa si chieda: le posizioni cambiano circa ogni 30 secondi.

## Informazioni

Nel menu ☰ → **Informazioni** trovi la versione, la licenza, il link al codice sorgente e, se l'istanza le
raccoglie, l'avviso sulle statistiche d'uso anonime.

## Privacy, in breve

La tua posizione GPS **non lascia il telefono**: fermata più vicina, tempo a piedi ed "esci tra" si calcolano
nel browser. Gli indirizzi che cerchi arrivano solo al server di chi ospita l'app. Vedi [[Sicurezza e privacy]].
