Lettore di radio via Internet nella barra dei menu per **macOS 10.13 High Sierra** e successivi
(Intel 64 bit; provato su iMac 27" Late 2009), ispirato a Radiotray-NG per Linux.
Anche **per Windows 10** e **per Linux**, nell'area di notifica.

**Installazione su Mac:** apri `RadioTray-….dmg`, trascina RadioTray in Applicazioni, poi la prima volta
clic destro sull'app → Apri → Apri. Istruzioni complete nel file LEGGIMI.txt dentro il .dmg.

**Installazione su Windows 10:** estrai `RadioTray-Windows-….zip` (per esempio in Documenti) e avvia
`RadioTray.exe`; non serve installare niente né essere amministratori. La prima volta SmartScreen può dire
"PC protetto da Windows": "Ulteriori informazioni" → "Esegui comunque". Istruzioni nel file LEGGIMI.txt dentro lo .zip.

**Installazione su Linux** (64 bit, pensata per XFCE): `sudo pacman -U RadioTray-Linux-….pkg.tar.zst` su Arch, CachyOS,
EndeavourOS, Manjaro e Artix; `sudo apt install ./RadioTray-Linux-….deb` su Debian 13, Ubuntu e Linux Mint 22.
[Istruzioni](https://github.com/paselsoft/radiotray-mac/blob/main/linux/LEGGIMI.md).

### Novità della 1.44.9 (solo Mac; su Windows e Linux niente di nuovo)
- **Mac: la finestra In riproduzione torna dove l'hai lasciata**: prima, all'avvio, poteva spostarsi da sola e finire sotto il Dock

### Novità della 1.44.8 (Linux 0.7.2; su Mac e Windows niente di nuovo)
- **Linux: l'icona torna da sola** quando il pannello del desktop si riavvia
- **Linux: icone a colori nel menu**: il carattere che serve si installa da solo su Debian, Ubuntu e Mint, ed è consigliato su Arch e derivate

### Novità della 1.44.7 (Linux 0.7.1; su Mac e Windows niente di nuovo)
- **Linux: finestra In riproduzione** con le caselle "Sempre in primo piano" e "Apri all'avvio" (con la radio d'epoca sono nel menu del
  tasto destro) e il nome RadioTray accanto alla versione

### Novità della 1.44.6 (Linux 0.7.0; su Mac e Windows niente di nuovo)
- **Linux: podcast** con coda, ripresa dal punto in cui eri, salti di 30 secondi e barra del tempo; puntate da riascoltare dei
  programmi della radio; **serie TV** seguite, con l'avviso dei nuovi episodi. Tutto sincronizzato con il sito, il Mac e Windows
- **Linux: timer di spegnimento** con il volume che cala, **radiosveglia**, **backup** compatibile con Mac e Windows
- **Linux: avviso di nuova versione**: scarica il pacchetto, lo controlla e dà il comando per installarlo

### Novità della 1.44.5 (Linux 0.5.0; su Mac e Windows niente di nuovo)
- **Linux: finestra In riproduzione** con la radio d'epoca, chiara o scura: copertina, scala delle stazioni, manopole e orario del
  programma; rimpicciolita diventa compatta. In alternativa la skin del mese o i colori del desktop
- **Linux: programmi**: "Segui" con l'avviso prima dell'inizio e il pulsante per ascoltare, palinsesto di oggi, frequenze FM

### Novità della 1.44.4 (Windows 0.31.4, Linux 0.3.4)
- **RadioTray per Linux**: icona nel pannello con le stazioni a gruppi, titoli, notifiche con ★, tasti multimediali e scorciatoie;
  stazioni e brani preferiti sincronizzati con gli altri computer e con il sito; ricerca ed editor delle stazioni
- **Mac**: la finestra Brani preferiti mostra anche i brani aggiunti dopo una sincronizzazione (prima bisognava riaprire l'app)
- **Windows**: se mentre modifichi le stazioni ne arrivano altre da un altro computer, "Salva" le unisce invece di toglierle

### Novità della 1.44.3 (Windows 0.31.3)
- **Radio d'epoca, Mac e Windows**: i nomi delle stazioni accanto alla lancetta si scostano di poco e non la coprono più a metà;
  se la riga piccola è troppo lunga sparisce la qualità audio, invece di restare troncata

### Novità della 1.44.2 (Windows 0.31.2)
- **Radio d'epoca, Windows 10**: il titolo, la stazione accesa e il nome RadioTray avevano le lettere accavallate; ora si leggono bene
- **Radio d'epoca, Mac e Windows**: con tanti conduttori la riga del programma si accorcia, e si legge sempre quanti minuti mancano
  alla fine senza allargare la finestra

### Novità della 1.44.1 (Windows 0.31.0; sul Mac niente di nuovo)
- **Radio d'epoca anche su Windows**: lo stesso aspetto della finestra In riproduzione arrivato sul Mac con la 1.44, con la
  scala delle stazioni, la lancetta, le manopole e la seconda scala. Si sceglie in **Preferenze ▸ Aspetto della finestra In
  riproduzione**: chiara o scura come Windows, sempre chiara, sempre scura
- Anche da tastiera, con la finestra attiva: spazio accende e spegne, ← → cambiano stazione, ↑ ↓ regolano il volume

### Novità della 1.44 (Mac)
- **Radio d'epoca**: un nuovo aspetto, facoltativo, per la finestra In riproduzione. Legno, tela, vetro chiaro o scuro,
  la **scala con le tue stazioni** e la lancetta rossa su quella accesa: un clic su un nome, o trascinando la lancetta, e si
  cambia radio
- **Manopole** del volume e delle stazioni, da girare trascinando o con la rotella del mouse; tasti che restano abbassati
- **Seconda scala**: a che punto è il programma in onda, quando la radio ha un palinsesto; con una puntata è la barra del
  tempo, trascinabile
- Rimpicciolendo la finestra passa a una forma compatta; la sua dimensione è ricordata a parte
- Si sceglie in **Preferenze ▸ Aspetto della finestra In riproduzione**: chiara o scura come il Mac, sempre chiara, sempre
  scura. La skin del mese e l'aspetto classico restano
- Tasto destro sulla finestra: anche "Sempre in primo piano" e "Apri all'avvio"

### Novità della 1.43 (Mac e Windows 0.30.0)
- **Logo della stazione più nitido**: quando l'archivio delle radio ha solo un'icona piccola (una favicon, che
  ingrandita si vede sgranata), RadioTray cerca il logo ufficiale su TuneIn, in 600×600, per nome e per sito della
  radio. Per esempio Smooth Jazz Global mostra ora il suo logo rotondo quando il brano non ha la copertina. I loghi
  piccoli già scaricati si aggiornano da soli al prossimo ascolto

### Novità della 1.42 (Mac e Windows 0.29.0)
- **📺 Serie TV nel menu**: le serie e i programmi di RaiPlay che segui sul sito delle serie TV, con "Nuovi episodi"
  e un sottomenu per ognuno: il **prossimo episodio da vedere**, "visti 14 di 72" e gli altri episodi della stagione
- Su ogni episodio "▶ Guarda su RaiPlay" (si apre nel browser, dove si guarda con il proprio account) e
  "✓ Segna come visto", condiviso con il sito e con gli altri computer
- **Avvisi**: ogni mezz'ora RadioTray controlla RaiPlay e manda una notifica per gli episodi nuovi delle serie seguite
  (anche con il sito chiuso); un clic apre l'episodio

### Novità della 1.41 (Mac e Windows 0.28.0)
- **Podcast aggiunti dal sito con Scopri** anche nel menu 🎧 Podcast (per esempio AppStories), sotto "Aggiunti dal sito
  (Scopri)", con le loro puntate in "Nuove puntate"; le puntate arrivano da Apple Podcasts o da Spreaker, come sul sito,
  con gli stessi id: posizioni, ascoltate e coda restano condivise. Un podcast aggiunto o tolto sul sito compare o
  sparisce nell'app alla sincronizzazione successiva

### Novità della 1.40 (Mac e Windows 0.27.0)
- **Barra della puntata** nella finestra In riproduzione: durante un podcast (o un riascolta), sotto il titolo, il
  tempo trascorso, una barra che avanza e la durata; trascinandola o con un clic si salta a quel punto, anche in pausa
- In pausa la posizione della puntata va subito su GitHub: sul sito dei podcast si riprende dallo stesso punto
  (l'app la manda circa 10 secondi dopo la pausa; il sito, se è aperto, controlla ogni minuto)
- Il pulsante ⏯ della finestra mostra ▶︎ quando la puntata è in pausa

### Novità della 1.39 (Mac e Windows 0.26.0)
- **🎧 Podcast nel menu**: i podcast del sito dei podcast (gli stessi di Castamatic), con "Da ascoltare" (la coda),
  "Nuove puntate" (● nuova, "riprendi da 12:30", ✓ ascoltata) e un sottomenu per ogni podcast con le ultime 15 puntate
- Un clic e la puntata parte da dove eri arrivato; pausa vera e ±30 secondi come per il riascolta; finita una
  puntata parte la successiva della coda. Nel menu, mentre ascolti: "+ Aggiungi alla coda", "✓ Segna come ascoltata",
  "Pagina della puntata"
- **Continuità con il sito**: con la sincronizzazione delle stazioni attiva (stessa chiave di GitHub), posizioni,
  puntate ascoltate e coda sono le stesse dell'app e del sito dei podcast (anche dal telefono)
- L'elenco delle puntate arriva dal sito (aggiornato ogni ora), non dai feed: funziona anche con macOS 10.13 e dietro
  il proxy dell'ufficio

### Novità della 1.38 (Mac e Windows 0.25.0)
- **Versione e pulsante "Aggiorna" nella finestra In riproduzione**: in basso a destra il numero della versione
  (per esempio "RadioTray 1.38.0"); se all'avvio RadioTray trova una versione nuova, al suo posto compare
  "⬆︎ Aggiorna a X.Y.Z", che la installa come la voce del menu (o apre la pagina da cui scaricarla)
- Il controllo delle versioni si fa a ogni avvio; le notifiche restano al massimo una al giorno

### Novità della 1.37 (Mac e Windows 0.24.0)
- **Riascolta, pausa vera e ±30 secondi**: durante una puntata ⏯ mette in pausa (e riprende dallo stesso punto), nella
  finestra In riproduzione ◀︎ e ▶︎▶︎ diventano −30 e +30 secondi, con il tempo trascorso e la durata; nel menu
  "Indietro / Avanti di 30 secondi"
- **Riprendi da dove eri**: RadioTray ricorda a che punto sei arrivato in ogni puntata; nell'elenco compare
  "riprendi da 25:10" e la puntata riparte da lì
- **Puntate della Rai**: ascoltando Rai Radio 1, 2 o 3, sotto il programma in onda "⟲ Riascolta le ultime puntate"
  con le ultime 5 da RaiPlay Sound
- **Orario del programma in onda**: nel menu e nella finestra In riproduzione "21:00–22:00 · mancano 55 min", oltre ad
  "A seguire alle 22:00: …"
- Se il feed di un podcast non si legge (per esempio un certificato che macOS 10.13 non riconosce), l'elenco delle
  puntate arriva dal sito dei palinsesti

### Novità della 1.36 (Mac e Windows 0.23.0)
- **Titoli di RTL 102.5 e Radiofreccia**: anche se il loro stream manda solo il nome della radio, RadioTray legge brano,
  artista e copertina dallo stream ufficiale del loro lettore web (ogni 20 secondi, poche decine di KB)
- **Brani preferiti condivisi con il sito**: la sincronizzazione delle stazioni (GitHub) porta anche i brani preferiti,
  in un secondo file dello stesso Gist. Sul sito dei palinsesti, in "Brani ★", "Sincronizza con l'app" con la stessa
  chiave: i preferiti segnati sul sito arrivano nell'app e viceversa; un brano tolto da una parte sparisce ovunque

### Novità della 1.35 (Mac e Windows 0.22.0)
- **Trascina e ascolta**: trascina un link a una radio, o un file .pls / .m3u, sulla finestra In riproduzione e parte
  subito; poi dal menu "Aggiungi … alle stazioni". Sul Mac anche trascinandolo sull'icona nella barra dei menu, o con
  doppio clic sul file (RadioTray compare in "Apri con")
- **Riascolta l'ultima puntata**: per i programmi di Radio 24 (che li pubblica come podcast), accanto al programma in
  onda, nel Palinsesto di oggi e nei Programmi seguiti compaiono le ultime 5 puntate; un clic e la puntata parte, e
  si ferma quando finisce

### Novità della 1.34 (Mac e Windows 0.21.0)
- **Sito dei palinsesti**: https://paselsoft.github.io/radiotray-mac/ mostra cosa va in onda adesso su tutte le radio
  (programma, conduttori, foto, quanto manca, "A seguire"), il palinsesto del giorno come una guida TV, la settimana di
  ogni radio, la ricerca per programma o conduttore e le frequenze FM a Roma o a Siena. Anche la Rai, dal palinsesto di
  RaiPlay Sound. Si apre dal menu di RadioTray (Palinsesti di tutte le radio) e funziona anche sull'iPhone (si può
  aggiungere alla schermata Home)

### Novità della 1.33 (Mac e Windows 0.20.0)
- **Frequenze FM**: in Preferenze ▸ Frequenze FM scegli Roma (città), Provincia di Roma, Siena (città) o Provincia di
  Siena; accanto alla stazione compare la frequenza su cui la ascolti anche con una radio normale ("Radio Deejay · FM
  90.3"), e nel menu, sotto la stazione, anche le altre frequenze della zona. Per ora Roma e Siena, per RDS, Radio
  Deejay, Radio Capital, m2o, Radio 105, R101, Virgin Radio, Radio Monte Carlo, Radio Italia, Radio Kiss Kiss, RTL
  102.5, Radiofreccia, Radio Subasio, Radio 24, Rai Radio 1, 2 e 3 e Radio Siena; si aggiornano da GitHub come i
  palinsesti

### Novità della 1.32 (Mac e Windows 0.19.0)
- **Palinsesti già pronti per altre sei radio**: Radiofreccia, Radio Deejay, Radio Capital, Radio Kiss Kiss, Radio
  Subasio e RDS, dai siti ufficiali, con i conduttori e (dove il sito le ha) le foto. In tutto sono 13 radio; l'elenco
  delle stazioni italiane con quelle che hanno il palinsesto è in [palinsesti/STAZIONI.md](palinsesti/STAZIONI.md)
- Restano senza palinsesto m2o (il sito non lo pubblica in modo leggibile; manda già titoli e programma) e Radio Siena
  (il sito non risponde)

### Novità della 1.31 (Mac e Windows 0.18.0)
- **Palinsesti di R101, Virgin Radio e RTL 102.5** già pronti, dai siti ufficiali, con conduttori (R101, RTL) e foto: il
  programma in onda quando parla il conduttore e, durante le canzoni, accanto alla stazione; "A seguire", "Palinsesto
  di oggi" e programmi seguiti. Valgono per le dirette, non per le web radio (R101 '80, RTL 102.5 Groove…)
- Gli speciali di una sola settimana (Champions League, X Factor…) sono sostituiti dal programma di sempre
- Radio con il nome corto (R101): "R101 Enjoy the music", che la radio manda quando parla il conduttore, non è più preso
  per un brano

### Novità della 1.30 (Mac e Windows 0.17.0)
- **Palinsesto di Radio 105** già pronto (la diretta principale manda solo "Radio 105"): programma in onda con
  conduttori e foto, giorno per giorno come sul sito ufficiale, "A seguire", "Palinsesto di oggi" e programmi seguiti
- **Palinsesti sempre aggiornati**: i palinsesti già pronti (Radio 24, Radio Monte Carlo, Radio Italia, Radio 105) ora
  stanno nella cartella [palinsesti](palinsesti) del progetto, un file per radio con la sua tabella leggibile. RadioTray
  li scarica da lì una volta al giorno: quando un palinsesto cambia arriva senza una nuova versione (se GitHub non
  risponde si usano quelli che ci sono). Radio per radio vale il più aggiornato fra quello scaricato e quello dell'app
- **Programma in onda anche durante le canzoni**: nella finestra In riproduzione, accanto alla stazione ("Radio 105 ·
  105 Mindset"); quando parla il conduttore compaiono il programma, la foto e "A seguire"
- **Logo di Radio 105** (anche per 105 Hits, Classics…), quando non c'è la copertina del brano

### Novità della 1.29.1 (Mac e Windows 0.16.1)
- **Copertine**: si cercano sul catalogo italiano di Apple Music, che ha anche i brani italiani (Coez, Patrizia…) oltre a
  quelli internazionali; trovate anche con più artisti separati da punto e virgola ("Massive Attack; Shara Nelson")
- **Web radio di RMC sul Mac**: le stazioni che RadioTray aveva segnato da sole come "titolo e artista al contrario"
  (prima della 1.29) si correggono da sole al primo brano, e tornano le copertine
- **Loghi delle web radio di RMC** (RMC Hits, Jazz, 90, Cool…) anche con gli indirizzi edge.radiomontecarlo.net,
  dal sito di RMC
- Palinsesto di RMC: conduttori di Take It Easy (Tamara Donà e Giancarlo Cattaneo)
- **Palinsesto di Radio Italia** già pronto (dal sito ufficiale: dal lunedì al venerdì e nel fine settimana è diverso),
  con le foto dei conduttori: "A seguire", "Palinsesto di oggi" e programmi seguiti anche per Radio Italia
- **Loghi delle radio Rai** (Radio 1, 2, 3 e Isoradio) da RaiPlay Sound, quando l'archivio non li ha. Isoradio non
  pubblica un palinsesto, quindi lì il programma in onda non c'è

### Novità della 1.29 (Mac e Windows 0.16.0)
- **Radio Monte Carlo**: la diretta principale non manda i titoli dei brani (nemmeno sul suo sito), quindi ora c'è il
  suo palinsesto già pronto, come per Radio 24: programma in onda con il conduttore e la foto, "A seguire", "Palinsesto
  di oggi" e programmi seguiti con l'avviso
- **Web radio di RMC e 105** (VIP Lounge, RMC Jazz, 105 Hits…): titolo e artista non sono più invertiti
- **Finestra In riproduzione ridimensionabile anche sul Mac**: trascinando i bordi la copertina si ingrandisce e i
  testi si allargano; piccola restano titolo, comandi e volume. La dimensione è ricordata; tasto destro ▸ Dimensione
  predefinita per tornare a quella di partenza

### Novità della 1.28 (Mac e Windows 0.15.0)
- **Cerca stazioni anche su SomaFM e Xiph**: il nuovo menu Fonte sceglie fra Radio Browser (come prima), SomaFM (i
  suoi canali ufficiali senza pubblicità, con descrizione e la qualità migliore) e Xiph, l'elenco pubblico dei server
  Icecast (circa 13.000 stazioni, spesso piccole o amatoriali: alcune rispondono solo a tratti). L'elenco di Xiph si
  scarica al massimo una volta al giorno (circa 9 MB). Per nome, per genere o tutte; filtro qualità e gruppo proposto
  come prima
- **Apri il sito della stazione**: nel menu, sotto la stazione, e nel tasto destro della finestra In riproduzione. Si
  usa il sito salvato nella stazione (le stazioni aggiunte da Cerca stazioni lo salvano subito); altrimenti RadioTray
  lo cerca in Radio Browser o nelle informazioni che manda la radio, e lo salva nella stazione (si sincronizza anche
  sugli altri computer). Se non lo trova apre una ricerca sul web

### Novità della 1.27 (Mac e Windows 0.14.0)
- **Sincronizza le stazioni**: lo stesso elenco di stazioni su tutti i computer con RadioTray, Mac e Windows.
  Preferenze ▸ Sincronizza le stazioni ▸ Attiva con GitHub…: serve una chiave di GitHub con il solo permesso "gist"
  (RadioTray apre la pagina per crearla), la stessa per tutti i computer. L'elenco si salva in un Gist segreto del tuo
  account. Quando aggiungi, modifichi o elimini una stazione, gli altri computer la ricevono entro pochi minuti; se
  due computer cambiano l'elenco prima di sincronizzarsi, le modifiche si uniscono (le aggiunte di tutti restano, le
  eliminazioni valgono ovunque). Alla prima sincronizzazione gli elenchi si uniscono senza doppioni (stesso
  indirizzo = stessa stazione) e resta una copia, bookmarks-prima-della-sincronizzazione.json. I loghi presi da un
  file restano sul computer dove li hai scelti. La chiave resta sul computer (portachiavi del Mac, cifrata su Windows)
  e non va nel backup

### Novità della 1.26 (Mac e Windows 0.13.0)
- **Programmi seguiti**: "☆ Segui questo programma" sotto il programma in onda (o il pulsante 🔔 nella finestra In riproduzione), oppure un clic su un programma del
  nuovo sottomenu "Palinsesto di oggi" (Radio 24 e palinsesto personale). Qualche minuto prima che inizi arriva
  l'avviso "Tra 5 minuti su Radio 24: La Zanzara"; un clic (sul Mac il pulsante "Ascolta") accende la radio. Non arriva
  se la stai già ascoltando. "Programmi seguiti" nel menu li elenca (un clic smette di seguire); l'anticipo si sceglie
  in Preferenze ▸ Avviso dei programmi seguiti (all'inizio, 5, 10 o 15 minuti prima). Vanno anche nel backup

### Novità della 1.25 (Mac e Windows 0.12.0)
- **"A seguire"**: sotto il programma in onda c'è anche il successivo con l'orario ("A seguire alle 20:00: La
  Zanzara", oppure "Domani alle 6:00: …" la sera tardi), nel menu e nella finestra In riproduzione. Vale per Radio 24
  (palinsesto già pronto), per le radio Rai (palinsesto di RaiPlay Sound) e per il tuo palinsesto personale

### Novità della 1.24 (Mac e Windows 0.11.0)
- **Filtro qualità in Cerca stazioni**: "Almeno 64 / 128 / 192 kbps" nasconde le stazioni con una qualità più bassa
  (quelle che non dichiarano il bitrate restano). La scelta è ricordata; il formato è nella colonna Formato
- **Gruppo proposto**: aggiungendo una stazione da Cerca stazioni, il gruppo è già scelto in base al nome ("Rai
  Radio 3" → Rai), al genere (jazz → "Jazz e lounge", classical → Classica) o al paese (Italia → "Radio italiane").
  Si può sempre cambiare
- **Esporta come playlist**: Preferenze ▸ Backup ▸ Esporta stazioni come playlist salva la stazione in ascolto, un
  gruppo o tutte le stazioni in un file .m3u o .pls, da aprire con VLC o da mandare a qualcuno

### Novità della 1.23 (Mac e Windows 0.10.0)
- **Aggiornamento dall'app**: quando c'è una versione nuova, la notifica (o la voce in cima al menu su Mac, o
  Preferenze ▸ Controlla gli aggiornamenti ora) offre "Installa ora" / "Più tardi". RadioTray scarica il file da
  GitHub, controlla che sia identico a quello pubblicato (dimensione e impronta SHA-256), sostituisce l'app, si chiude
  e si riapre da solo. Stazioni e impostazioni restano. Non installa mai niente senza un tuo clic; se qualcosa va
  storto resta la versione di prima e si apre la pagina per scaricarla a mano. Si può tornare al solo avviso da
  Preferenze ▸ Installa gli aggiornamenti dall'app
- Su Mac funziona se RadioTray è in una cartella dove puoi scrivere (Applicazioni va bene); su Windows nella cartella
  dove hai estratto lo .zip. Questa è l'ultima versione da installare a mano: le prossime arrivano dall'app

### Novità della 1.22.1 (solo Windows, 0.9.1)
- La finestra In riproduzione si ridimensiona di nuovo dai bordi anche con la barra del titolo a scomparsa
- La versione per Mac è la stessa della 1.22

### Novità della 1.22 (Mac e Windows 0.9.0)
- **Finestra In riproduzione più pulita**: la barra del titolo appare solo quando porti il mouse in alto (titolo,
  riduci a icona e chiudi, nei colori della skin del mese) e la finestra si sposta trascinandola da un punto
  qualsiasi. Su Windows si ridimensiona dai bordi come prima. Si torna alla barra sempre visibile da Preferenze ▸
  Aspetto della finestra In riproduzione o con il tasto destro sulla finestra

### Novità della 1.21 (Mac e Windows 0.8.0)
- **Titoli di Radio Italia**: Radio Italia non manda i titoli nello stream; ora arrivano dal servizio "in onda" del suo
  sito (titolo, artista e copertina; quando non c'è un brano, il programma con la sua immagine). Radio Italia è anche
  tra le radio italiane consigliate
- **Programma in onda sulle radio Rai anche su Windows** (Radio 1, 2, 3, Isoradio…), dal palinsesto di RaiPlay Sound,
  come sul Mac; su entrambi ora con l'**immagine del programma** al posto del logo

### Novità della 1.20.1 (Mac e Windows 0.7.1)
- **Copertina del programma in onda su Radio 24**: è quella del suo podcast su Apple Podcasts (lo stesso servizio delle
  copertine dei brani), presa solo se il nome e l'editore corrispondono; salvata, si scarica una volta sola. Il GR e le
  repliche notturne restano con il logo. La foto del palinsesto personale ha la precedenza
- Palinsesto di Radio 24 controllato su tutta la settimana sulla pagina ufficiale

### Novità della 1.20 (Mac e Windows 0.7.0)
- **Programma in onda su Radio 24**: Radio 24 non manda né titoli né nome del programma; RadioTray ha il suo palinsesto
  già pronto (file palinsesti.json, riconosce la radio dall'indirizzo dello stream) e mostra il programma con il
  conduttore al posto di "In riproduzione", nel menu, nella finestra In riproduzione e nel telecomando dal telefono
- **Palinsesto personale anche su Windows** (stesso formato del Mac, anche nel backup): i programmi che segui, con
  giorni, orari e foto. Ha la precedenza sul palinsesto già pronto

### Novità della 1.19.1 (solo Windows, 0.6.0)
- **Avviso di nuova versione**: una volta al giorno (attraverso il proxy) RadioTray guarda se su GitHub c'è una versione
  più nuova e lo dice con una notifica; un clic apre la pagina per scaricarla. C'è anche "Controlla gli aggiornamenti ora"
- **Volume ricordato per ogni stazione** e **uscita audio dal menu** (altoparlanti, cuffie USB…), come sul Mac
- **Pausa automatica**: con il PC bloccato (Win+L) la radio si spegne e allo sblocco si riaccende
- La versione per Mac è la stessa della 1.19

### Novità della 1.19 (Mac e Windows 0.5.0)
- **Skin del mese** per la finestra In riproduzione: dodici colorazioni, una per mese (gennaio ghiaccio, febbraio rosa,
  marzo germogli, aprile glicine, maggio ginestra, giugno cielo, luglio corallo, agosto sabbia, settembre uva,
  ottobre zucca, novembre nebbia, dicembre abete in tema scuro), che cambiano da sole il primo del mese.
  Ogni testo ha un contrasto di almeno 4,5:1 con il suo sfondo, quindi resta sempre leggibile
- Preferenze ▸ Aspetto della finestra In riproduzione: skin del mese (predefinita), classica, oppure un mese fisso

### Novità della 1.18.1 (solo Windows, 0.4.2)
- **Finestra In riproduzione ridimensionabile**: si ingrandisce (la copertina cresce con la finestra) e si rimpicciolisce
  fino a una striscia con titolo, comandi e volume, comoda sui monitor piccoli; dimensione e posizione restano quelle
  dell'ultima volta. Tasto destro sulla finestra: "Sempre in primo piano" e "Dimensione predefinita"
- Loghi piccoli delle stazioni ingranditi in modo morbido invece che a blocchi; "Spenta" scritto una volta sola
- La versione per Mac è la stessa della 1.18

### Novità della 1.18
- **Telecomando dal telefono**: una pagina web servita da RadioTray sulla rete di casa, da aprire in Safari sull'iPhone
  (e da aggiungere alla schermata Home). Mostra brano, artista, copertina, stazione e qualità; pulsanti ⏮ ⏯ ⏭ ★,
  volume; le stazioni più ascoltate e i tuoi gruppi con i loghi (un tocco e la radio parte sul Mac); gli ascoltati di
  recente con la ★. Tema chiaro e scuro automatico
- Si accende da Preferenze ▸ Telecomando dal telefono (spento di predefinito); nel menu compaiono l'indirizzo e il
  codice QR da inquadrare. Risponde solo alla rete di casa e solo con il codice di sicurezza contenuto
  nell'indirizzo, che si può cambiare ("Nuovo codice di sicurezza…")

### Novità della 1.17: RadioTray per Windows 10 (0.4.1)
- **Prima versione per Windows 10**, pensata anche per i PC d'ufficio dietro un proxy: usa le impostazioni proxy di
  Windows (anche con script automatico) e l'utente di dominio, come Edge e Chrome, senza aggirarlo; se il proxy blocca
  una radio lo dice chiaramente. Preferenze → Diagnostica di rete prova la connessione e prepara un rapporto
- Le stesse stazioni della versione per Mac (bookmarks.json), MP3, AAC e HLS (RDS, Deejay, Capital, m2o, Radio Italia),
  titoli e artista anche per le radio Mediaset, RDS e GEDI, notifiche, riconnessione automatica
- Brani preferiti (clic sulla notifica per aggiungerli), ascoltati di recente, Cerca stazioni (Radio Browser),
  editor delle stazioni, backup compatibile con la versione per Mac in entrambe le direzioni
- Finestra In riproduzione con copertina o logo, qualità dello stream e percentuale del volume;
  scorciatoie Ctrl+Alt e tasti multimediali, timer di spegnimento, radiosveglia, avvio con Windows
- La versione per Mac è la stessa della 1.16 (nessuna novità)

### Novità della 1.16
- **Ogg Vorbis, Opus e FLAC**: le radio in questi formati (per esempio Radio Paradise FLAC) ora si ascoltano,
  con ffmpeg installato in /usr/local/bin. RadioTray lo usa da solo quando serve (formato riconosciuto
  dall'indirizzo o dal server, oppure se AVPlayer non riesce ad aprire lo stream); MP3, AAC e HLS restano su AVPlayer.
  Con ffmpeg funzionano volume, uscita audio (anche cambiandola mentre suona), titoli e formato (FLAC, Opus…)
- "Cerca stazioni" non mostra più in grigio le radio Ogg, Opus e FLAC quando ffmpeg è installato
- **Radio Paradise**: titolo, artista e copertina ufficiale dal suo servizio pubblico, anche per i canali FLAC

### Novità della 1.15
- **Palinsesto della radio**: con Radio 24, le radio Rai, Deejay, Capital, m2o, RDS, RMC, Virgin, 105, R101,
  Kiss Kiss, Subasio e Radio Italia, nel menu (sotto il volume) compare "Palinsesto di …", che apre
  la pagina ufficiale del palinsesto
- **Palinsesto personale** (nel menu): i programmi che segui, con stazione, giorni, orari e foto del conduttore;
  quando vanno in onda si vedono nome e foto al posto di "In riproduzione" e del logo. Utile per Radio 24,
  che non manda il nome del programma

### Novità della 1.14.1
- Tornano titoli e copertine di **Radio Monte Carlo**: il suo indirizzo https suona ma non manda i titoli.
  Ora RadioTray passa a https solo se quel server manda i titoli come l'http (le prove già fatte si ripetono)

### Novità della 1.14
- **Avvisami quando passa…**: scrivi i tuoi artisti preferiti (o "Avvisami quando passa…" dal sottomenu
  del brano) e RadioTray controlla a giro i titoli delle tue stazioni; quando ne passa uno arriva un avviso
  con il pulsante "Ascolta"
- **Statistiche**: ore di ascolto per stazione e artisti più sentiti
- **Condividi il brano** dal sottomenu del brano: Messaggi, Mail, AirDrop, Note…
- La finestra del testo attaccata sopra o sotto è larga come la finestra In riproduzione, e ricorda
  l'altezza che le dai

### Novità della 1.13
- **Icona nel Dock**: clic sull'icona per la finestra In riproduzione; clic destro per accendere, spegnere,
  cambiare stazione o scegliere una delle più ascoltate, e per "Mantieni nel Dock". Si toglie da
  Preferenze ▸ Icona nel Dock
- **Finestre attaccate**: avvicinando la finestra del testo alla finestra In riproduzione (sotto, sopra
  o di lato) le due si uniscono e si spostano insieme; trascinando via il testo si staccano.
  Il testo si apre già attaccato sotto la finestra In riproduzione

### Novità della 1.12
- **Titoli anche per Radio Deejay, Radio Capital e m2o**: titolo, artista e copertina presi dal sito
  della radio; per le radio Rai si vede il programma in onda
- **Testo della canzone**: pulsante "Testo" nella finestra In riproduzione e nel sottomenu del brano
  (testi dall'archivio gratuito LRCLIB); la finestra si aggiorna da sola quando cambia brano
- **Programmi**: altre accensioni programmate oltre alla radiosveglia (ora, giorni, stazione) che possono
  anche spegnere la radio dopo qualche minuto, per esempio il giornale radio delle 18:00
- La finestra In riproduzione si apre al centro sul lato destro dello schermo e poi si riapre
  sempre dove l'hai lasciata l'ultima volta

### Novità della 1.11
- **ListenBrainz**: i brani ascoltati (per almeno un minuto) finiscono nel tuo profilo listenbrainz.org,
  con storico e statistiche. Si collega da Preferenze ▸ ListenBrainz… incollando il tuo «User token»;
  il token resta nel portachiavi del Mac. Senza rete gli ascolti aspettano e partono dopo
- **Cerca stazioni per genere** (jazz, rock, classica, news, anni 80…) e **le più ascoltate** del paese scelto

### Novità della 1.10
- **https quando la radio lo offre**: per ogni stazione http si prova da soli la versione https
  (connessione cifrata) e dalla volta dopo si usa quella, con l'http come riserva
- **Volume di ogni stazione**: le radio non hanno tutte lo stesso volume; quello che scegli per
  una stazione torna ogni volta che la riascolti (Preferenze ▸ Ricorda il volume di ogni stazione)
- **Uscita audio dal menu**: altoparlanti, cuffie, casse USB o AirPlay, senza aprire Preferenze di Sistema

### Novità della 1.9
- **Server di riserva**: se lo stream cade, RadioTray passa subito a un altro server della stessa
  radio (quelli della playlist, e quelli salvati importando i file .pls e .m3u) prima di riprovare
- **Riconnessione al cambio di rete**: Wi-Fi che cade e torna o rete diversa, la radio si ricollega da sola
- **Spegnimento graduale** con il timer: nell'ultimo minuto il volume scende piano fino a zero
- **Ascolti segnalati all'archivio Radio Browser**, come chiede l'archivio, per migliorare la ricerca
  (si può togliere da Preferenze)

### Novità della 1.8
- **Finestra "In riproduzione" all'avvio**: casella "Apri all'avvio" nella finestra (oppure
  Preferenze ▸ Apri la finestra In riproduzione all'avvio) per averla sempre aperta quando parte RadioTray

### Novità della 1.7
- **"Cerca stazioni" più furba**: se il nome intero non trova nulla, riprova da sola con le sigle
  e i nomi corti dell'archivio (Radio Monte Carlo Hits → RMC Hits, Radio Deejay → Deejay,
  Radio Dimensione Suono → RDS, Radio Subasio → Subasio…) e dice con quale nome ha trovato

### Novità della 1.6
- **Ricerca nell'editor delle stazioni**: scrivi una parte del nome, del gruppo o dell'indirizzo
  e restano solo le stazioni che corrispondono (maiuscole e accenti non contano)
- **Importa playlist…**: aggiunge le stazioni dei file .pls e .m3u scaricati dai siti delle radio,
  anche trascinandoli nell'elenco; nome preso dalla playlist, scelta del gruppo, niente doppioni
  (i server di riserva della stessa radio diventano una stazione sola)

### Novità della 1.5
- **Copertine ufficiali di RDS**: titolo, artista e copertina arrivano direttamente dalla radio
  (prima del catalogo Apple), anche per i brani italiani che il catalogo non trova
- **Verifica le stazioni** (Preferenze ▸ Verifica le stazioni…): prova tutte le stazioni, mostra
  quelle che non rispondono e propone un indirizzo nuovo dall'archivio Radio Browser;
  "Ascolta la proposta" per provarlo, "Usa l'indirizzo proposto" per sostituirlo con un clic
- **Loghi nel menu** accanto al nome di ogni stazione, e anche nell'editor delle stazioni
  (si possono togliere: Preferenze ▸ Loghi delle stazioni nel menu)
- **Logo da indirizzo web**: nell'editor, "Logo…" accetta l'indirizzo di un'immagine
  (in Safari: clic destro sul logo ▸ Copia indirizzo immagine) oltre a un file sul Mac

### Novità della 1.4.2
- **Logo della stazione** al posto della copertina durante jingle, parlato e con le radio che non
  mandano i titoli: dall'archivio Radio Browser, oppure scelto da te nell'editor (pulsante "Logo…")
- "Ignora i titoli di questa stazione" (nel menu, sotto il volume) per le radio che mandano titoli
  sbagliati o vecchi, come a volte RMC 80 e 105 Hits: al loro posto si vede il logo
- Jingle e slogan delle radio ("Radio 105", "RadioFreccia"…) non vengono più presi per brani
- Le radio con indirizzo http:// (per esempio Radio Siena) ora funzionano
- Percentuale del volume nella finestra "In riproduzione"
- La copertina non resta quella della stazione precedente

### Novità della 1.4.1
- Copertine e titoli corretti per le radio che scrivono "Titolo - Artista" al contrario
  (per esempio Radio 105 Classics): rilevate da sole, o a mano dal sottomenu del brano
- Riconosciuto il formato "Titolo * Artista * codice" (per esempio RDS Next)

### Novità della 1.4
- **Finestra "In riproduzione"**: copertina grande, ◀︎ ⏯ ▶︎ ★, volume, sempre in primo piano
- **Backup**: esporta/importa tutto in un file (unisci o sostituisci) e copia giornaliera su iCloud Drive
- **Pausa automatica** quando blocchi lo schermo o stacchi le cuffie, con ripresa al ritorno
- **Qualità dello stream** nel menu: formato e bitrate

### Novità della 1.3
- **Copertine degli album** nella notifica, nel menu e nei brani preferiti (catalogo pubblico di Apple)
- **Radiosveglia**: ora, giorni della settimana, stazione, volume crescente
- **Più ascoltate**: le 5 stazioni che ascolti di più in cima al menu
- **Titolo nella barra dei menu** accanto all'icona (facoltativo, da Preferenze)

### Novità della 1.2
- **★ Preferito nelle notifiche** del cambio di brano (sempre visibile con lo stile "Avvisi")
- **Ascoltati di recente**: gli ultimi brani nel menu, un clic per aggiungerli ai preferiti
- **Scorciatoie da tastiera** in qualsiasi app: ⌃⌥P accendi/spegni, ⌃⌥F preferito,
  ⌃⌥→ / ⌃⌥← stazione, ⌃⌥↑ / ⌃⌥↓ volume
- **Rotella sull'icona** per il volume
- **Avviso di nuova versione** (controllo su GitHub al massimo una volta al giorno)

### Novità della 1.1
- **Brani preferiti**: clic sul brano in ascolto ▸ ★ Aggiungi ai brani preferiti. Nella finestra
  "Brani preferiti…": ricerca istantanea, filtro per stazione, ordinamento per colonna, elimina,
  copia, cerca su YouTube / YouTube Music / Apple Music / Spotify, esporta in CSV.
- Righe selezionate leggibili (testo bianco sul blu) in tutte le finestre.

### Cosa fa
- Stazioni a gruppi nel menu, con lo stesso `bookmarks.json` di Radiotray-NG
- Playlist PLS, M3U, ASX, XSPF; stream MP3, AAC e HLS
- Titolo e artista del brano nel menu e nelle notifiche (anche con le radio Mediaset)
- Volume, accendi/spegni l'ultima stazione, stazione precedente/successiva, tasti multimediali
- Timer di spegnimento, riconnessione automatica (anche dopo lo stop del Mac)
- **Cerca stazioni**: archivio pubblico Radio Browser, ascolto di prova e aggiunta ai preferiti
- **Editor delle stazioni**: rinomina, sposta (anche trascinando) ed elimina stazioni e gruppi
- Apri URL… con il nome vero della stazione e "Aggiungi alle stazioni…"
- Radio italiane consigliate (RTL 102.5, RDS, Deejay, 105, Virgin, R101, RMC, Kiss Kiss,
  Capital, m2o, Radio 24, Radiofreccia, Subasio, Rai)
- Avvio automatico al login

### Limiti noti
- Ogg Vorbis/Opus, FLAC e WMA non sono riproducibili su macOS (la ricerca li mostra in grigio).
- Alcune radio non inviano il titolo del brano (Rai, Radio 24, quelle in HLS come Deejay e Capital).
