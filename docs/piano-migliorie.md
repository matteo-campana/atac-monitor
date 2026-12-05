# Piano delle migliorie

Contesto: Bus Roma lo usano il proprietario e pochi amici. Il problema più sentito è **scoprire scioperi e
deviazioni solo alla fermata**. Priorità scelte: avvisi di servizio ATAC, gestione degli admin dal pannello,
misura dell'accuratezza delle stime.

Ordine proposto (dal più piccolo e sicuro al più grande):

| # | Migliorìa | Dimensione | Perché in questo ordine |
|---|-----------|------------|-------------------------|
| 1 | Gestione admin dal pannello | S (½ giornata) | Piccola, autonoma, e corregge due difetti già presenti |
| 2 | Avvisi di servizio ATAC | M (1–2 giorni) | Risolve il problema principale |
| 3 | Misura dell'accuratezza delle stime | M–L (2–3 giorni) | Serve qualche settimana di dati per dire qualcosa: meglio iniziare presto a raccoglierli |

Ogni punto è un branch e un commit (o una PR) a sé, con test.

---

## 1. Gestione admin dal pannello

### Cosa cambia per te
Nella tabella **Utenti** compare un pulsante ⭐ "Rendi admin" / "Togli admin". Non serve più il comando
`reset-admin`, che reimposta anche la password, né modificare il database a mano.

### Backend (`Api/AdminEndpoints.cs`)
- `POST /api/admin/users/{id}/admin` con body `{ "isAdmin": true|false }`.
- Regole:
  - non puoi togliere i permessi a te stesso;
  - non si può togliere l'ultimo admin rimasto;
  - togliere i permessi all'utente di `ADMIN_EMAIL` è possibile, ma la risposta avvisa che al prossimo
    riavvio tornerà admin. Al riavvio `Program.cs` lo ripromuove: oggi è voluto, perché garantisce
    sempre un accesso di emergenza.
- Dopo il cambio: `UpdateSecurityStampAsync`, così il cookie della persona viene rigenerato con o senza
  il permesso admin.

### Due difetti che conviene correggere nello stesso giro
1. **Le sessioni non si chiudono subito.** "Reimposta password" dice di disconnettere le sessioni aperte,
   ma nessuno ha configurato `SecurityStampValidatorOptions.ValidationInterval`. Vale quindi il default di
   **30 minuti**: per mezz'ora la vecchia sessione resta valida, e lo stesso varrebbe per un admin appena
   declassato. Proposta: intervallo di 1 minuto. Il costo è una lettura dal DB al minuto per ogni utente
   connesso, trascurabile con pochi utenti.
2. **`DELETE /api/admin/users/{id}` non blocca l'eliminazione di un altro admin.** L'interfaccia nasconde
   il pulsante, ma l'API lo permette. Proposta: rifiutare l'eliminazione di un admin, che va prima declassato.

### Frontend (`wwwroot/js/admin.js`)
- Pulsante ⭐ con conferma ("Rendere admin x@y? Potrà creare inviti e gestire gli utenti.").
- Per gli admin diversi da te compaiono anche 🔑 (reimposta password) e ⭐ (togli admin).

### Test
Promozione, declassamento, rifiuto dell'auto-declassamento e dell'ultimo admin, rifiuto dell'eliminazione
di un admin.

---

## 2. Avvisi di servizio ATAC

### Cosa cambia per te
Quando una linea che segui ha un avviso attivo (sciopero, deviazione, fermata soppressa, lavori):
- in cima al pannello degli arrivi compare un **banner** con il titolo dell'avviso, tipo
  "⚠️ 2 avvisi sulle tue linee". Toccandolo leggi il testo completo e il periodo di validità;
- nella lista degli arrivi le righe delle linee coinvolte hanno un'icona ⚠️;
- se l'avviso riguarda una fermata precisa (fermata soppressa o spostata), la fermata è segnata anche sulla mappa.

### Da dove arrivano i dati
Roma Mobilità pubblica un feed GTFS-Realtime di *Service Alerts* accanto a quello delle posizioni che l'app
legge già. Il formato `.proto` è lo stesso, già incluso in `Protos/gtfs-realtime.proto`.
- Nuova opzione `Atac__ServiceAlertsUrl`. Il default è l'URL del feed degli avvisi; vuota disattiva la funzione.
- ⚠️ **Da verificare prima di iniziare**: l'URL esatto e la qualità dei dati, cioè se ATAC popola
  `informed_entity` con `route_id` e `stop_id` e in quali lingue scrive i testi. Da questo ambiente non
  posso raggiungere romamobilita.it, quindi lo verifico all'inizio del lavoro, oppure lo fai tu con un
  `curl` dall'homelab.
- Privacy: l'host è lo stesso già contattato per le posizioni, quindi nessun servizio esterno nuovo.

### Backend
- Nuovo `Realtime/ServiceAlertsService.cs` (`BackgroundService`):
  - legge il feed ogni **5 minuti**, solo se qualcuno ha l'app aperta o segue delle linee, come già fa
    `RealtimeService`;
  - tiene in memoria gli avvisi attivi: id, titolo e testo (preferendo `it`, altrimenti la prima lingua
    disponibile), periodi attivi, linee e fermate coinvolte, causa ed effetto;
  - scarta gli avvisi fuori dal loro `active_period`.
- `LiveResponse` (in `Api/LiveBuilder.cs`) riceve un nuovo campo `Alerts`: solo gli avvisi che toccano le
  linee del profilo attivo o la fermata selezionata. Il client non riceve tutto il feed.
- Lo stato del pannello admin mostra anche il feed degli avvisi: ultimo aggiornamento, numero di avvisi
  ed eventuale errore.
- Nessuna tabella nuova: gli avvisi sono temporanei e alla ripartenza si rileggono dal feed.

### Frontend (`app.js`, `map.js`, `app.css`)
- Banner richiudibile. Un avviso chiuso resta nascosto finché non cambia, grazie a `localStorage` con l'id
  dell'avviso.
- Icona ⚠️ sulle righe degli arrivi e sulle fermate coinvolte.

### Test
Parsing di un feed di esempio costruito nei test, come fa già `RealtimeTests.cs` per le posizioni, filtro
per periodo attivo, scelta della lingua, filtro per le linee del profilo.

### Fuori da questo giro (possibili seguiti)
- Notifiche push quando compare un avviso sulle tue linee. Richiedono di rendere l'app una PWA con service
  worker: è un pezzo a sé, che conviene fare dopo aver visto se gli avvisi del feed sono affidabili.

---

## 3. Misura dell'accuratezza delle stime

### Cosa cambia per te
Nel pannello admin compare la sezione **"Accuratezza delle stime"**, con i dati degli ultimi 7 e 30 giorni:
- **errore medio** (in minuti) per orizzonte di previsione: stime fatte a 0–5, 5–10, 10–20 e oltre 20
  minuti dall'arrivo;
- **ritardo o anticipo sistematico** (bias): ad esempio "le stime sono in media 40 s ottimiste";
- **% di arrivi caduti dentro l'intervallo mostrato** (il "5–10" di "7 min, 5–10"). Dice se l'intervallo
  è onesto: dovrebbe stare intorno all'80–90%;
- tutto diviso tra stime **live** (bus in viaggio) e **da orario** (corsa non ancora partita), con il
  dettaglio per linea.

### Come si misura
L'app sa già rilevare quando un bus passa da una fermata (`StopPassage` in `VehicleTracker`). Basta
confrontare quel passaggio con le stime fatte prima.

1. **Registrare le stime.** Quando `LiveBuilder` calcola un arrivo per una corsa a una fermata, salva in
   memoria un'istantanea: corsa, fermata, momento della stima, arrivo previsto, intervallo, live o da
   orario. Le istantanee della stessa corsa e fermata vengono campionate al massimo una per orizzonte
   (5, 10, 15… minuti prima), così non si registrano centinaia di stime quasi identiche.
   - Limite: si misurano solo le stime che qualcuno ha effettivamente visto, perché le stime si calcolano
     solo con l'app aperta. Per pochi utenti va bene, ed è proprio quello che interessa. In alternativa
     si possono calcolare a ogni lettura del feed per le fermate preferite dei profili: lo decidiamo dopo
     aver visto i primi dati.
2. **Confrontarle con il passaggio reale.** Quando arriva lo `StopPassage` per quella corsa e quella
   fermata, per ogni istantanea si calcolano l'errore (reale − previsto) e se il passaggio è caduto
   nell'intervallo. Le istantanee senza passaggio entro 45 minuti (corse saltate, bus fuori percorso)
   vengono scartate e contate a parte.
3. **Salvare.** Nuova tabella `EtaEvaluations` (con migrazione EF): `RouteId`, `StopId`, `DayType`, `Hour`,
   `HorizonSec`, `ErrorSec`, `InInterval`, `Live`, `EvaluatedAt`. La conservazione è la stessa dello
   storico (`HistoryRetentionDays`) e la pulizia avviene nello stesso passaggio giornaliero.
4. **Esporre.** `GET /api/admin/accuracy?days=7` aggrega con `GROUP BY` lato SQLite.

### Perché serve
Oggi non c'è modo di sapere se le modifiche a `EtaCalculator` e `TravelTimeModel` (sosta di 20 s,
decadimento dell'andatura, intervalli +60/+180 s per le corse da orario) migliorano o peggiorano le stime.
Con questa sezione ogni ritocco si giudica sui numeri. È anche la base per l'eventuale confronto con le
stime ufficiali ATAC (feed *TripUpdates*).

### Test
Abbinamento stima-passaggio, campionamento per orizzonte, calcolo di errore e intervallo, scarto delle
stime orfane.

---

## Domande aperte

1. **Avvisi**: ti bastano quelli sulle linee che segui, o vuoi anche quelli generali (ad esempio "sciopero
   di 24 ore su tutta la rete") anche se non citano le tue linee? Io li mostrerei: uno sciopero generale è
   proprio il caso che ti interessa.
2. **Accuratezza**: la sezione la vedono solo gli admin. Vuoi mostrare anche agli utenti un indicatore
   semplice, tipo "le stime su questa linea sono di solito precise entro ±2 min"?
3. **Recupero password in autonomia**: l'ho lasciato fuori. L'app non invia email e con pochi amici
   basta il 🔑 dell'admin. Ti va bene così?
