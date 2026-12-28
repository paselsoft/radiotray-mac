# Piano dei miglioramenti di RadioTray per Mac

Elenco dei miglioramenti, fatti e da fare. A ogni versione pubblicata si spuntano quelli
realizzati e si ripropone quello che manca.

Legenda: `[x]` fatto (versione) · `[ ]` da fare · 🚧 in preparazione nell'anteprima

## Fatti

- [x] Menu nella barra, stazioni a gruppi, file `bookmarks.json` di Radiotray-NG (1.0)
- [x] Titoli dei brani anche con le radio Mediaset, notifiche, tasti multimediali (1.0)
- [x] Cerca stazioni nell'archivio Radio Browser, editor delle stazioni, avvio al login (1.0)
- [x] Brani preferiti con ricerca, filtri ed esportazione CSV (1.1)
- [x] ★ nelle notifiche, ascoltati di recente, scorciatoie ⌃⌥, rotella per il volume, avviso di nuova versione (1.2)
- [x] Copertine degli album, radiosveglia, più ascoltate, titolo nella barra dei menu (1.3)
- [x] Finestra "In riproduzione", backup e iCloud, pausa con schermo bloccato e cuffie, qualità dello stream (1.4)
- [x] Titolo e artista al contrario, formato "Titolo * Artista" (1.4.1)
- [x] Loghi delle stazioni, "Ignora i titoli", jingle ignorati, radio http (1.4.2)
- [x] Copertine ufficiali di RDS, Verifica le stazioni, loghi nel menu, logo da indirizzo web (1.5)
- [x] Ricerca nell'editor, importazione di playlist .pls e .m3u (1.6)
- [x] Cerca stazioni riprova con le sigle (RMC, RDS, Deejay…) (1.7)
- [x] Finestra "In riproduzione" aperta all'avvio (1.8)
- [x] **1. Server di riserva** per ogni stazione, salvati anche importando le playlist (1.9)
- [x] **2. Riconnessione al cambio di rete** (1.9)
- [x] **5. Spegnimento graduale** con il timer di spegnimento (1.9)
- [x] **9. Ascolti segnalati all'archivio Radio Browser** (1.9)
- [x] Compilazione su Mac Intel di GitHub: niente più code bloccate (1.9)
- [x] **3. https quando la radio lo offre** (1.10)
- [x] **4. Volume ricordato per ogni stazione** (1.10)
- [x] **6. Scelta dell'uscita audio dal menu** (1.10)
- [x] **8. Storico degli ascolti su ListenBrainz** (1.11)
- [x] **Ricerca per genere e "più ascoltate"** in Cerca stazioni (1.11)
- [x] **10. Titoli per Deejay, Capital, m2o** e programma in onda per la Rai (1.12)
- [x] **11. Testi delle canzoni** (LRCLIB) (1.12)
- [x] **13. Programmi**: accensioni programmate oltre alla radiosveglia (1.12)
- [x] Finestra In riproduzione al centro a destra, si riapre dove l'hai lasciata (1.12)
- [x] **Icona nel Dock** con menu dei comandi (1.13)
- [x] **Finestre attaccate**: testo e In riproduzione si spostano insieme (1.13)
- [x] **15. Avvisami quando passa…** un artista su una delle tue stazioni (1.14)
- [x] **14. Statistiche**: ore per stazione, artisti più sentiti (1.14)
- [x] **16. Condividi il brano** (1.14)
- [x] Finestra del testo larga come In riproduzione, con l'altezza ricordata (1.14)
- [x] https solo se il server manda anche i titoli (Radio Monte Carlo) (1.14.1)
- [x] **Palinsesto della radio** dal menu (Radio 24, Rai, Deejay, RMC…) (1.15)
- [x] **Palinsesto personale** con orari e foto del conduttore (1.15)
- [x] **Ogg Vorbis, Opus e FLAC** con il motore ffmpeg; titoli e copertine di Radio Paradise (1.16)
- [x] **RadioTray per Windows 10** (0.4.1), dietro il proxy dell'ufficio: dettagli in `docs/PIANO-WINDOWS.md` (1.17)
- [x] **12. Telecomando dal telefono**: pagina web sulla rete di casa, con codice QR e codice di sicurezza (1.18)
- [x] **18. Skin del mese** per la finestra In riproduzione, una colorazione per mese, su Mac e Windows (1.19)
- [x] **19. Programma in onda su Radio 24** (palinsesto già pronto) e palinsesto personale su Windows (1.20)
- [x] Copertina del programma in onda su Radio 24, dal suo podcast (1.20.1)
- [x] **20. Titoli di Radio Italia** e programma Rai anche su Windows, con l'immagine del programma (1.21)
- [x] **21. Barra del titolo di In riproduzione solo al passaggio del mouse** (Mac e Windows) (1.22)
- [x] **22. Aggiornamento dall'app** (Mac e Windows): scarica la nuova versione, controlla dimensione e impronta
  SHA-256, la installa e riavvia RadioTray, sempre dopo un clic su "Installa ora" (1.23)
- [x] **24. Filtro qualità** in Cerca stazioni (bitrate minimo) e formato visibile nei risultati (1.24)
- [x] **25. Gruppo proposto** dal nome, dal genere o dal paese quando aggiungi una stazione da Cerca stazioni (1.24)
- [x] **26. Esporta una stazione o un gruppo** come playlist `.m3u` / `.pls` (1.24)
- [x] **29. "A seguire" nel palinsesto**: dopo il programma in onda, il successivo con l'orario (menu e In riproduzione) (1.25)
- [x] **30. Programmi seguiti**: ★ (o 🔔 nella finestra In riproduzione) su un programma del palinsesto e avviso qualche minuto prima che inizi, con "Ascolta" (1.26)
- [x] **31. Sincronizza le stazioni** fra tutti i computer (Mac e Windows) attraverso un Gist segreto di GitHub (1.27)
- [x] **23. Cerca stazioni: SomaFM e Xiph (Icecast)** come altre fonti oltre a Radio Browser (1.28)
- [x] **27. Apri il sito della stazione** dal menu e dalla finestra In riproduzione (1.28)
- [x] **33. Radio Monte Carlo**: palinsesto già pronto con conduttori e foto, titoli giusti per le web radio RMC e 105, finestra In riproduzione ridimensionabile sul Mac (1.29)
- [x] **34. Palinsesti nella cartella `palinsesti/`**, aggiornati da GitHub ogni giorno, e palinsesto di Radio 105; programma in onda anche durante le canzoni (1.30)
- [x] **35. Altri palinsesti già pronti**: R101, Virgin Radio e RTL 102.5 con conduttori e foto (1.31)
- [x] **36a. Palinsesti di Radiofreccia, Deejay, Capital, Kiss Kiss, Subasio e RDS** (13 radio in tutto) ed elenco delle stazioni italiane in `palinsesti/STAZIONI.md` (1.32)
- [x] **36. Palinsesti delle stazioni italiane che mancavano**: m2o e Radio Siena, completati con il punto 63; elenco in `palinsesti/STAZIONI.md`
- [x] **37. Frequenze FM** a Roma e Siena (città e provincia) accanto alla stazione, per 18 radio (1.33)
- [x] **39. Sito dei palinsesti** su GitHub Pages: in onda, palinsesto del giorno, settimana, ricerca, frequenze FM (1.34)
- [x] **40. Ascolta dal sito**: pulsante ▶ Ascolta sulle dirette, lettore in basso, comandi sulla schermata di blocco
- [x] **28. Trascina e ascolta**: link e file .pls/.m3u sulla finestra In riproduzione (sul Mac anche sull'icona e doppio clic sui file) (1.35)
- [x] **32a. Riascolta l'ultima puntata**: le ultime 5 puntate dei programmi di Radio 24 accanto al programma in onda, nel Palinsesto di oggi e nei Programmi seguiti (1.35)
- [x] **41. Sito: brano in onda, brani preferiti, volume per radio**: titolo e cantante dove il browser li riceve (RDS e altre con i titoli nello stream), ☆ nel lettore e scheda "Brani ★", volume ricordato per ogni radio
- [x] **42. Ponte dei titoli** su Cloudflare Workers (`ponte-titoli/`): brano in onda nel sito anche per RMC, Virgin, R101, 105, Radio Italia, Deejay, Capital e m2o; Radio Subasio dal servizio xdevel
- [x] **43. Sito: ultimi brani, brano sulle schede, timer**: 🕘 ultimi 10 brani di ogni radio con ☆, "♪ brano" sulle schede In onda (aggiornato ogni minuto), ⏾ timer di spegnimento 15/30/60/90 minuti
- [x] **44. Sito: tastiera e avvisi**: spazio pausa, ↑ ↓ volume, ← → radio; "Avvisi ★" con una notifica del browser prima dei programmi segnati (quando inizia, 5 o 15 minuti prima)
- [x] **45. Sito: riascolta e copertine grandi**: ultime 5 puntate dei programmi di Radio 24 (puntate.json preparato dal workflow), lettore con −30/+30 secondi, tempo e "riprendi da dove eri"; copertine 600×600 dal catalogo di Apple per i brani che arrivano senza
- [x] **46. Titoli di RTL 102.5 e Radiofreccia nell'app**, dallo stream HLS del loro lettore ufficiale (1.36)
- [x] **47. Brani preferiti condivisi tra app e sito**, nello stesso Gist della sincronizzazione delle stazioni (1.36)
- [x] **32b. Riascolta, secondo passo**: pausa vera, ±30 secondi, "riprendi da dove eri", puntate di RaiPlay Sound; orario del programma in onda nell'app (1.37)
- [x] **48. Sito dei podcast** (`sito/podcast/`): i podcast seguiti (da Castamatic), nuove puntate lette dai feed ogni ora, coda, ricerca, lettore con −15/+30, velocità, timer e riprendi da dove eri; posizioni, ascoltate e coda sincronizzate nel Gist
- [x] **49. Sito dei podcast: Scopri**: ricerca di nuovi podcast su Apple Podcasts e Spreaker, "+ Aggiungi" (puntate lette dal browser con il lookup di Apple o il servizio di Spreaker), sincronizzati nel Gist
- [x] **50. Versione e pulsante "Aggiorna" nella finestra In riproduzione** (controllo a ogni avvio, notifiche una al giorno) (1.38)
- [x] **51. Podcast nell'app**: menu 🎧 Podcast con coda, nuove puntate e un sottomenu per podcast (dal sito dei podcast); posizioni, ascoltate e coda condivise con il sito nel Gist (1.39)
- [x] **52. Barra della puntata** nella finestra In riproduzione (trascinabile), posizione inviata al sito alla pausa (1.40)
- [x] **53. Podcast di Scopri nell'app**: quelli aggiunti dal sito compaiono nel menu 🎧 Podcast, con le puntate da Apple Podcasts o Spreaker (1.41)
- [x] **54. Sito delle serie TV** (`sito/serie/`, piano in PIANO-SERIE-TV.md): fase 1, catalogo delle serie italiane e dei programmi di RaiPlay, schede con stagioni ed episodi e "Guarda su RaiPlay"; fase 2, "+ Segui", "✓ Visto", "Le mie serie" (prossimo episodio, nuovi episodi) e sincronizzazione nel Gist (`radiotray-serie.json`); fase 3, notifiche del browser per i nuovi episodi delle serie seguite (controllo ogni mezz'ora con il sito aperto) e il numero dei nuovi nel titolo della pagina
- [x] **55. Serie TV nell'app** (fase 4 del sito delle serie): menu 📺 Serie TV con nuovi episodi, prossimo episodio, "visto" condiviso con il sito e avvisi (1.42)
- [x] **56. Sito delle serie TV: filtro per anno** (anni di pubblicazione su RaiPlay di ogni stagione; "in onda quest'anno", stagione dell'anno scelto nella scheda)
- [x] **57. Sito delle serie TV: preferiti** (☆ sulle locandine, "Solo preferiti" combinabile con genere, anno e ricerca, sincronizzati nel Gist)
- [x] **58. Pagina "Oggi"** (`sito/oggi/`): programmi ★ della radio di oggi, podcast da riprendere e nuove puntate, nuovi episodi delle serie seguite, in una pagina sola
- [x] **59. Sito delle serie TV: ordinamento** (come RaiPlay, usciti di recente, A–Z, più stagioni)
- [x] **60. Pagina "Oggi": In arrivo su Rai** (prima serata dei prossimi 7 giorni su Rai 1, 2 e 3 dalla guida TV di RaiPlay, con le serie seguite e i preferiti in evidenza; notizie sulle fiction da TV Sorrisi e Canzoni; `sito/oggi/inarrivo.py` ogni ora)
- [x] **61. Pagina "Oggi": ricerca unica** (una casella che cerca insieme radio e programmi, podcast e puntate, serie e programmi TV, a inizio parola e senza accenti; i programmi radio aprono Cerca sul sito dei palinsesti con `#cerca=`)
- [x] **62. Copia di sicurezza dei siti** (sulla pagina Oggi: scarica in un file JSON tutto quello salvato nel browser dai quattro siti, tranne la chiave di GitHub e le copie delle stagioni RaiPlay, e lo ricarica)
- [x] **63. Palinsesti di m2o e Radio Siena** (m2o: feriali e sabato dal sito; Radio Siena: i programmi principali dal nuovo sito radiosienatv.it)
- [x] **64. Sito dei film italiani di RaiPlay** (`sito/film/`: catalogo giornaliero dei film con l'Italia tra i paesi, dalle fasce della pagina Film e dagli elenchi A–Z dei generi, circa 1200 film; filtri per genere, decennio, durata, visione e preferiti, ordinamenti, ricerca, scheda con "Guarda su RaiPlay", preferiti e visti sincronizzati nel Gist in `radiotray-film.json`; anche nella ricerca unica della pagina Oggi)
- [x] **65. Logo grande della stazione da TuneIn** (1.43 / Windows 0.30: se il logo di Radio Browser è sotto i 100 pixel, il logo 600×600 di TuneIn cercato per nome e per sito; i loghi piccoli in cache si riprovano una volta al mese)
- [x] **66. Sezioni nuove subito nella scheda delle serie** (all'apertura la scheda rilegge da RaiPlay stagioni e sezioni: una sezione aggiunta dopo il catalogo del giorno compare subito, segnata "nuova")
- [x] **67. Film appena arrivati** (il catalogo dei film ricorda il giorno in cui ogni film è comparso, `added`; fascia "🆕 Appena arrivati su RaiPlay" degli ultimi 7 giorni, segno "arrivato oggi/ieri" sulle locandine, ordinamento "arrivati di recente")
- [x] **68. Film nella pagina Oggi** (riquadro 🎬 Film italiani: appena arrivati su RaiPlay negli ultimi 7 giorni e preferiti ancora da vedere, con il collegamento alla scheda)
- [x] **69. Film in prima serata** (pagina Oggi, In arrivo su Rai: i film della settimana su Rai 1, 2 e 3 segnati 🎬 con la durata, riconosciuti dalla guida, cioè lunghi, senza tipologia, scheda né puntata, o dal titolo nel catalogo dei film italiani, con il collegamento alla scheda)
- [x] **70. Avvisi per registi e attori** (sito dei film: ☆ accanto ai nomi nella scheda o nome scritto in "I miei film"; i loro film arrivati negli ultimi 30 giorni in "I miei film" e nella pagina Oggi; notifica del browser per i film nuovi, se attivata; persone seguite sincronizzate nel Gist in `radiotray-film.json`)
- [x] **71. Controllo automatico dei palinsesti** (ogni lunedì `palinsesti/controlla.py` rilegge i siti delle radio e li confronta con la settimana prima: programmi del file spariti dal sito e orari cambiati finiscono in una segnalazione su GitHub, che arriva anche per email; pagine che si caricano solo nel browser segnalate solo se smettono di rispondere)
- [x] **72. Pagina "Stato dei siti"** (`sito/stato/`: quando sono stati aggiornati guida TV, palinsesti Rai, podcast, cataloghi di serie e film e palinsesti delle radio, con ✅/⚠️/❌ secondo il ritardo; ultime esecuzioni dei lavori su GitHub, segnalazioni aperte sui palinsesti, ultima versione delle app; chiave di GitHub e file del Gist; dati del browser, ultima copia di sicurezza e notifiche; collegamento dalla pagina Oggi)
- [x] **73. Avviso dei problemi nella pagina Oggi** (in cima: dati in ritardo, segnalazioni aperte sui palinsesti, copia automatica non riuscita o copia di sicurezza da fare, con il collegamento alla pagina Stato)
- [x] **74. Copia di sicurezza automatica** (con la chiave di GitHub, la pagina Oggi salva una volta a settimana la copia completa nel Gist, `radiotray-copia.json`; pulsanti "Fai ora" e "Ricarica dalla copia nel Gist"; data dell'ultima copia anche nella pagina Stato)
- [x] **75. Copia automatica separata per ogni browser** (`radiotray-copia-<codice>.json` con il nome del browser, così la copia di un browser quasi vuoto non sostituisce quella di un altro; "Ricarica da una copia nel Gist…" elenca le copie con data e numero di voci; elenco anche nella pagina Stato)
- [x] **76. Aggiornamento orario puntuale del sito** (GitHub esegue l'orario solo ogni 4-8 ore: il ponte su Cloudflare lo avvia ogni ora con un Cron Trigger e una chiave che può solo avviare i lavori, `GH_DISPATCH_TOKEN`; istruzioni in `ponte-titoli/LEGGIMI.md`; i cataloghi si rifanno subito solo dopo un push)
- [x] **77. Modalità TV per la Fire TV** (`sito/tv.js` e fondo di `style.css`: attiva da sola con Silk sulla Fire TV, altrove con `?tv=1`, si spegne con `?tv=0`; con la "Navigazione spaziale" di Silk le frecce spostano la selezione, che resta quando la pagina si ridisegna; ⏯ pausa, ⏪ ⏩ radio precedente e successiva o salto nelle puntate; Indietro chiude la finestra aperta; "Guarda su RaiPlay" apre l'app; provata su Fire TV Stick AFTSSS)

## Da fare

- [x] **78. App per Fire TV** (`firetv/`: prototipo 0.1 portato dall'iMac nel repository; 0.2: pagine aggiornate da sole dal sito, radio che continua se Android chiude la parte web, compilazione su GitHub, versione definitiva firmata con una chiave fuori dal repository; provata su Fire TV Stick AFTSSS e pubblicata nella release "firetv")
- [x] **79. Nuova grafica della pagina Oggi** (in cima la "scala parlante": le ore della giornata, le radio con i programmi ★ e la prima serata Rai, con la lancetta su adesso; sotto, tre colonne: Da ascoltare, Da guardare, In TV)
- [x] **80. Nuova grafica dei Palinsesti** (In onda senza riquadri, con una scala in piccolo per ogni programma e la radio in ascolto illuminata; Palinsesto del giorno come scala parlante di tutte le radio, con i notiziari brevi ridotti a tacche; Settimana, Cerca e Brani con lo stesso stile; pagina Oggi: prima serata scelta tra i programmi di almeno 45 minuti, rosso solo per quello che è in onda, nomi non ripetuti)
- [x] **81. Nuova grafica di Serie TV, Film, Podcast e Stato** (stesso stile di Oggi e Palinsesti: locandine senza riquadri, titoli condensati, elenchi con righe sottili; nei podcast la scala con la lancetta per le puntate iniziate e la puntata in ascolto illuminata; lettore in basso allineato al contenuto)
- [x] **82. Novità sulle serie seguite** (pagina Oggi: notizie degli ultimi tre mesi da TV Sorrisi e Canzoni, TVBlog e DavideMaggio sulle serie e sui programmi seguiti o preferiti, e la loro prossima messa in onda su Rai 1, 2 e 3 a qualsiasi ora; `inarrivo.py` raccoglie i dati per tutto il catalogo, la scelta resta nel browser)
- [x] **83. Radio d'epoca** (1.44: aspetto facoltativo della finestra In riproduzione, su Mac: legno, tela, vetro chiaro o scuro, scala con le stazioni e lancetta, seconda scala per il programma in onda o la puntata, manopole del volume e delle stazioni, tasti; forma compatta rimpicciolendo; Preferenze ▸ Aspetto della finestra In riproduzione)
- [x] **84. Radio d'epoca su Windows** (1.44.1, Windows 0.31: lo stesso aspetto della finestra In riproduzione, dopo la 1.44 del Mac: scala, lancetta, manopole, cinque tasti; anche da tastiera con spazio e frecce)
- [x] **85. Film in scadenza su RaiPlay** (sito dei film: "fino a martedì 29" sulle locandine negli ultimi 30 giorni e nella scheda, fascia "Ultimi giorni su RaiPlay", ordinamento "in scadenza", preferiti da vedere prima che scadano in "I miei film" e nella pagina Oggi, avviso facoltativo tre giorni prima; la data viene dal video di RaiPlay, che la dà per circa due film su tre; messaggio più chiaro quando la chiave di GitHub non può usare i Gist)
- [x] **86. Episodi in scadenza su RaiPlay** (sito delle serie: "fino a…" sugli episodi negli ultimi 30 giorni; in "Le mie serie" e nella pagina Oggi "Da vedere prima che scadano", una riga per titolo; avviso tre giorni prima per le serie seguite, al massimo uno a settimana per serie; la data arriva insieme agli episodi, senza richieste in più)
- [x] **87. RadioTray per Linux** (stabile dalla 1.44.4, completa con la 1.44.6; `linux/`: pensata per XFCE; stessa logica della versione Windows, audio con mpv; fase 1: icona nell'area di notifica, stazioni a gruppi, volume, titoli, notifiche con ★, tasti multimediali e MPRIS, scorciatoie, pacchetti per Arch e Debian, provata su CachyOS; fase 2: sincronizzazione di stazioni e brani con la chiave nel portachiavi, brani preferiti e avvio automatico, provati; ricerca ed editor delle stazioni, provati; fase 3: finestra In riproduzione con la radio d'epoca, provata; "Segui" con l'avviso, palinsesto del giorno, frequenze FM, aspetto classico e skin del mese, provati; fase 4, prima parte: timer, radiosveglia, backup e avviso di nuova versione, provati; seconda parte: podcast, puntate da riascoltare e serie TV, provate)

Il prossimo punto nuovo è l'88 (i numeri 7, 17 e 38, tolti dal piano, non si riusano).
