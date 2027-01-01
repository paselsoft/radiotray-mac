# RadioTray per Mac

Lettore di radio via Internet nella barra dei menu di macOS, ispirato a
[Radiotray-NG](https://github.com/ebruck/radiotray-ng) per Linux, pensato per un iMac 27" Late 2009
con **macOS High Sierra 10.13** (funziona anche sulle versioni successive).

![icona](docs/icona.png)

- [Analisi di Radiotray-NG](docs/ANALISI.md)
- [Piano di sviluppo](docs/PIANO.md)
- [Piano per Windows 10](docs/PIANO-WINDOWS.md): fase 1 nella cartella `windows/` (prova: `RadioTray-Windows.zip` nell'anteprima)

## Stato

| Fase | Contenuto | Stato |
|---|---|---|
| 1 | icona e menu, stazioni a gruppi (stesso `bookmarks.json` di Radiotray-NG), playlist PLS/M3U/ASX/XSPF, AVPlayer, titolo e artista, volume, ultima stazione, notifiche, `.dmg` dalla CI | fatta (provata sull'iMac) |
| 2 | titolo letto dallo stream (ICY), timer di spegnimento, stazione successiva/precedente, tasti multimediali, Apri URL…, ricarica automatica, riconnessione | fatta (provata sull'iMac) |
| 2.5 | nome vero della stazione, Aggiungi alle stazioni…, Cerca stazioni (Radio Browser), radio italiane consigliate | fatta (ricerca provata sull'iMac) |
| 3 | editor delle stazioni, avvio al login, versione 1.0 | fatta |
| 1.1 | brani preferiti: aggiunta dal menu, finestra con ricerca, filtro, ordinamento, ricerca sul web, esportazione CSV | fatta (provata sull'iMac) |
| 1.2 | ★ nelle notifiche, ascoltati di recente, scorciatoie ⌃⌥, rotella per il volume, avviso di nuova versione | fatta (provata sull'iMac) |
| 1.3 | copertine, radiosveglia, stazioni più ascoltate, titolo nella barra dei menu | fatta (provata sull'iMac) |
| 1.4 | finestra In riproduzione, backup e iCloud Drive, pausa automatica, qualità dello stream | fatta (provata sull'iMac) |
| 1.4.1 | titolo e artista al contrario (105 Classics), formato "Titolo * Artista" (RDS) | fatta |
| 1.4.2 | loghi delle stazioni, jingle ignorati, "Ignora i titoli" per stazione, radio http, volume in percentuale | fatta (provata sull'iMac) |
| 1.5.0 | copertine ufficiali RDS, verifica delle stazioni con proposta di indirizzi nuovi, loghi nel menu e nell'editor, logo da indirizzo web | fatta (provata sull'iMac) |
| 1.6.0 | ricerca nell'editor delle stazioni, importazione di playlist .pls e .m3u | fatta (provata sull'iMac) |
| 1.7.0 | "Cerca stazioni" riprova con sigle e nomi corti (RMC, RDS, Deejay…) | fatta (provata sull'iMac) |
| 1.8.0 | finestra "In riproduzione" aperta all'avvio (facoltativo) | fatta (provata sull'iMac) |
| 1.9.0 | server di riserva, riconnessione al cambio di rete, spegnimento graduale, ascolti segnalati a Radio Browser | fatta (provata sull'iMac) |
| 1.10.0 | https quando la radio lo offre, volume ricordato per ogni stazione, uscita audio dal menu | fatta (provata sull'iMac) |
| 1.11.0 | ListenBrainz, Cerca stazioni per genere e più ascoltate | fatta (provata sull'iMac) |
| 1.12.0 | titoli per Deejay, Capital, m2o e programma Rai, testi delle canzoni, programmi | fatta (provata sull'iMac) |
| 1.13.0 | icona nel Dock, finestre del testo e In riproduzione attaccate | fatta (provata sull'iMac) |
| 1.14.0 | Avvisami quando passa…, statistiche, condividi il brano | fatta (provata sull'iMac) |
| 1.14.1 | titoli di Radio Monte Carlo (https senza titoli) | fatta (provata sull'iMac) |
| 1.15.0 | link al palinsesto della radio, palinsesto personale con foto | fatta (provata sull'iMac) |
| 1.16.0 | Ogg Vorbis, Opus e FLAC con ffmpeg, titoli di Radio Paradise | fatta (provata sull'iMac) |
| 1.17.0 | **RadioTray per Windows 10** (0.4.1, cartella `windows/`): proxy dell'ufficio, MP3/AAC/HLS, preferiti, ricerca, editor, backup comune col Mac, In riproduzione, scorciatoie, timer, sveglia | fasi 1–2 provate sul PC d'ufficio |
| 1.18.0 | telecomando dal telefono: pagina web sulla rete di casa con brano, comandi, volume, stazioni e recenti | fatta (provata sull'iMac) |
| 1.18.1 | Windows 0.4.2: finestra In riproduzione ridimensionabile (anche piccola), dimensione ricordata, loghi più morbidi | fatta (provata sul PC d'ufficio) |
| 1.19.0 | skin del mese per la finestra In riproduzione (Mac e Windows 0.5.0) | fatta (provata sull'iMac e sul PC d'ufficio) |
| 1.19.1 | Windows 0.6.0: avviso di nuova versione, volume per stazione, uscita audio dal menu, pausa con il PC bloccato | fatta (provata sul PC d'ufficio) |
| 1.20.0 | programma in onda su Radio 24 (palinsesto già pronto), palinsesto personale anche su Windows (0.7.0) | fatta (provata sul PC d'ufficio) |
| 1.20.1 | copertina del programma in onda su Radio 24 (dal suo podcast), Windows 0.7.1 | fatta (provata sul PC d'ufficio) |
| 1.21.0 | titoli di Radio Italia, programma Rai anche su Windows (0.8.0) | fatta (provata sul PC d'ufficio) |
| 1.22.0 | finestra In riproduzione con la barra del titolo solo al passaggio del mouse, Windows 0.9.0 | fatta (provata sul PC d'ufficio) |
| 1.22.1 | Windows 0.9.1: In riproduzione di nuovo ridimensionabile dai bordi; Mac invariato | fatta (provata sul PC d'ufficio) |
| 1.23.0 | aggiornamento dall'app (scarica, controlla l'impronta, installa e riavvia), Windows 0.10.0 | fatta (provata sul PC d'ufficio) |
| 1.24.0 | filtro qualità e gruppo proposto in Cerca stazioni, esporta come playlist .m3u/.pls, Windows 0.11.0 | fatta (provata sul PC d'ufficio) |
| 1.25.0 | "A seguire": il programma successivo con l'orario (Radio 24, Rai, palinsesto personale), Windows 0.12.0 | fatta (provata sul PC d'ufficio) |
| 1.26.0 | programmi seguiti: palinsesto di oggi, avviso prima che inizino, Windows 0.13.0 | fatta (provata sul PC d'ufficio) |
| 1.27.0 | sincronizzazione delle stazioni fra tutti i computer (Mac e Windows) attraverso GitHub, Windows 0.14.0 | fatta (provata sul PC d'ufficio) |
| 1.28.0 | Cerca stazioni anche su SomaFM e Xiph (Icecast), apri il sito della stazione, Windows 0.15.0 | fatta (provata sul PC d'ufficio) |
| 1.29.0 | palinsesto di Radio Monte Carlo, titoli giusti per le web radio RMC e 105, In riproduzione ridimensionabile sul Mac, Windows 0.16.0 | fatta (provata sul PC d'ufficio) |
| 1.29.1 | copertine dal catalogo italiano, web radio RMC con titoli, copertine e loghi giusti, palinsesto di Radio Italia, loghi Rai, Windows 0.16.1 | fatta (provata sul PC d'ufficio) |
| 1.30.0 | cartella palinsesti con aggiornamento giornaliero da GitHub, palinsesto di Radio 105, Windows 0.17.0 | fatta (provata sul PC d'ufficio) |
| 1.31.0 | palinsesti di R101, Virgin Radio e RTL 102.5, Windows 0.18.0 | fatta (provata sul PC d'ufficio) |
| 1.32.0 | palinsesti di Radiofreccia, Deejay, Capital, Kiss Kiss, Subasio e RDS (13 radio), Windows 0.19.0 | fatta (provata sul PC d'ufficio) |
| 1.33.0 | frequenze FM a Roma e Siena accanto alla stazione, Windows 0.20.0 | fatta (provata sul PC d'ufficio) |
| 1.34.0 | sito dei palinsesti (GitHub Pages) e voce nel menu, Windows 0.21.0 | fatta (provata sul PC d'ufficio) |
| 1.35.0 | trascina e ascolta (link e file .pls/.m3u), riascolta le ultime puntate dei programmi di Radio 24, Windows 0.22.0 | fatta (provata sul PC d'ufficio) |
| 1.36.0 | titoli di RTL 102.5 e Radiofreccia, brani preferiti condivisi con il sito, Windows 0.23.0 | fatta (provata sul PC d'ufficio) |
| 1.37.0 | riascolta con pausa, ±30 secondi e "riprendi da dove eri", puntate della Rai, orario del programma, Windows 0.24.0 | fatta (provata sul PC d'ufficio) |
| 1.38.0 | versione e pulsante "Aggiorna" nella finestra In riproduzione, Windows 0.25.0 | fatta (provata sul PC d'ufficio) |
| 1.39.0 | podcast nel menu (coda, nuove puntate, posizioni condivise con il sito dei podcast), Windows 0.26.0 | fatta (provata sul PC d'ufficio) |
| 1.40.0 | barra della puntata nella finestra In riproduzione, posizione subito sul sito in pausa, Windows 0.27.0 | fatta (provata sul PC d'ufficio) |
| 1.41.0 | podcast aggiunti dal sito con Scopri anche nel menu Podcast, Windows 0.28.0 | fatta (provata sul PC d'ufficio) |
| 1.42.0 | serie TV di RaiPlay nel menu (prossimo episodio, visti, avvisi dei nuovi episodi), Windows 0.29.0 | fatta (provata sul PC d'ufficio) |
| 1.43.0 | logo grande della stazione da TuneIn al posto della favicon (per esempio Smooth Jazz Global), Windows 0.30.0 | fatta (provata su Mac) |
| 1.44.0 | radio d'epoca: aspetto della finestra In riproduzione con scala delle stazioni, lancetta e manopole (solo Mac) | fatta (provata sull'iMac) |
| 1.44.1 | radio d'epoca anche su Windows (Windows 0.31.0); Mac invariato | fatta |
| 1.44.2 | radio d'epoca: lettere non più accavallate su Windows 10, riga del programma accorciata (Windows 0.31.2) | fatta |
| 1.44.3 | radio d'epoca: nomi scostati dalla lancetta, riga piccola più pulita (Windows 0.31.3) | fatta |
| 1.44.4 | **RadioTray per Linux** (0.3.4, cartella `linux/`); brani preferiti sul Mac aggiornati dopo la sincronizzazione; editor delle stazioni di Windows (0.31.4) | fatta (Linux provata su CachyOS) |
| 1.44.5 | Linux 0.5.0: finestra In riproduzione con la radio d'epoca, skin del mese, "Segui" e palinsesto di oggi; Mac e Windows invariati | fatta (provata su CachyOS) |
| 1.44.6 | Linux 0.7.0: podcast, puntate da riascoltare, serie TV, timer, radiosveglia, backup e avviso di nuova versione; Mac e Windows invariati | fatta (provata su CachyOS) |
| 1.44.7 | Linux 0.7.1: caselle "Sempre in primo piano" e "Apri all'avvio" nella finestra In riproduzione; Mac e Windows invariati | fatta (provata su Ubuntu) |
| 1.44.8 | Linux 0.7.2: l'icona torna quando il pannello si riavvia, carattere per le icone del menu; Mac e Windows invariati | fatta (provata su Artix) |
| 1.44.9 | Mac: la finestra In riproduzione torna dove l'hai lasciata e non finisce sotto il Dock all'accesso; Windows e Linux invariati | fatta (provata su macOS Sequoia) |

## Scaricare

La versione stabile è nella pagina [**Release**](../../releases/latest):
- **Mac**: `RadioTray-x.y.z.dmg`. Le istruzioni sono nel file `LEGGIMI.txt` dentro il `.dmg`.
  Al primo avvio: clic destro sull'app → Apri.
- **Windows 10**: `RadioTray-Windows-x.y.z.zip`, da estrarre e avviare (`RadioTray.exe`), senza installazione.
  Le istruzioni sono nel file `LEGGIMI.txt` dentro lo `.zip`.
- **Linux** (64 bit, per XFCE): `RadioTray-Linux-x.y.z.pkg.tar.zst` per Arch, CachyOS e derivate, `.deb` per Debian, Ubuntu e Mint.
  Le istruzioni sono in [`linux/LEGGIMI.md`](linux/LEGGIMI.md).

## Come si pubblica una versione

- `main` è il ramo principale: ogni push viene compilato e provato su GitHub Actions.
- I rami di sviluppo pubblicano il `.dmg` di prova nella release **anteprima**.
- Per una versione stabile: aggiornare `VERSION` nel `Makefile` e `docs/NOTE-VERSIONE.md`, poi
  in GitHub → Actions → build → **Run workflow** sul ramo `main` scrivere la versione (per esempio
  `1.0.1`), oppure creare l'etichetta `v1.0.1`. La CI crea l'etichetta, pubblica "RadioTray 1.0.1"
  e toglie l'anteprima.

## Compilare su un Mac

Servono gli strumenti a riga di comando di Xcode (`xcode-select --install`). Non servono altre dipendenze.

```sh
make test               # test della logica
make app                # build/RadioTray.app (x86_64, macOS 10.13)
make check-mac          # verifica architettura, versione minima, firma
make dmg                # build/RadioTray.dmg
make stations           # controlla che le stazioni predefinite rispondano
```

## Struttura

- `src/` Objective-C + Cocoa, nessuna libreria esterna:
  - `RTBookmarks`, `RTPlaylistParser`, `RTTrackInfo`: logica, solo Foundation (testata in `tests/`)
  - `RTStreamResolver`: scarica i primi 4 KB dell'URL e decide se è una playlist o uno stream
  - `RTPlayer`: AVPlayer, stato, titolo ICY, prova degli URL alternativi
  - `RTAppDelegate`: icona nella barra dei menu, menu, azioni, notifiche
- `resources/` Info.plist, icona, stazioni predefinite
- `mac/` script per bundle, verifica e `.dmg`
- `tools/make_icon.py` rigenera l'icona (Pillow)

Piano dei miglioramenti, fatti e da fare: [docs/PIANO-MIGLIORAMENTI.md](docs/PIANO-MIGLIORAMENTI.md)
