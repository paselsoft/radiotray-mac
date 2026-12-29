# RadioTray per Linux

Le tue radio nell'area di notifica del pannello. Pensata per XFCE su X11; l'audio lo riproduce **mpv**.

## Installazione

Serve un computer a 64 bit (x86_64). mpv e le librerie si installano insieme. Per le icone a colori nel menu serve un carattere con le emoji:
su Debian, Ubuntu e Mint arriva da solo, su Arch e derivate è `noto-fonts-emoji`. Scarica il pacchetto dalla pagina
[Release](https://github.com/paselsoft/radiotray-mac/releases/latest) e, dalla cartella in cui sta, usa il comando della tua
distribuzione (il numero è quello del file scaricato).

**CachyOS, Arch, EndeavourOS, Manjaro, Artix**

```bash
sudo pacman -U RadioTray-Linux-0.7.2.pkg.tar.zst
```

**Debian 13, Ubuntu 24.04 e 26.04, Linux Mint 22**

```bash
sudo apt install ./RadioTray-Linux-0.7.2.deb
```

Si avvia dal menu delle applicazioni (Multimedia ▸ RadioTray) o con `radiotray`. Per aggiornarla si installa allo stesso modo
il pacchetto nuovo; per toglierla: `sudo pacman -R radiotray-paselsoft` oppure `sudo apt remove radiotray-paselsoft`.

## Uso

- **Clic sinistro** sull'icona: accende o spegne. **Clic destro**: menu con stazioni, volume e preferenze.
- L'icona è a colori quando suona, grigia quando è spenta. Se non compare: Pannello ▸ Aggiungi nuovi elementi ▸
  **Plugin area di notifica** (*Status Tray*).
- La notifica del brano ha il pulsante **★ Aggiungi ai preferiti**.

| Tasti | |
|---|---|
| Ctrl+Alt+P | accendi / spegni |
| Ctrl+Alt+B | aggiungi il brano ai preferiti |
| Ctrl+Alt+Pag↓ / Pag↑ | stazione successiva / precedente |
| Ctrl+Alt++ / − | volume |
| ⏯ ⏭ ⏮ ⏹ | tasti multimediali |

Sono diversi da Mac e Windows perché XFCE usa già Ctrl+Alt con le frecce (aree di lavoro) e Ctrl+Alt+F (file).
Dal terminale o da una scorciatoia di XFCE: `radiotray play-pause`, `next`, `previous`, `stop`, `volume-up`, `volume-down`,
`favorite`, `restart-audio`, `status`, `quit`.

## Le tue stazioni

Sono in `~/.config/RadioTray/bookmarks.json`, lo stesso formato di Mac, Windows e Radiotray-NG: copia lì il tuo file e il menu si
aggiorna da solo. Nella stessa cartella ci sono le impostazioni e il registro `radiotray.log`.

## Le stesse stazioni e gli stessi brani ovunque

Menu ▸ **Sincronizza con gli altri computer…** e si incolla la chiave di GitHub con il permesso "gist", la stessa di Mac, Windows e sito.
Poi si aggiornano da soli ogni 5 minuti. Se qui c'è ancora l'elenco predefinito, viene sostituito dal tuo; se l'hai modificato, i due
elenchi si uniscono. La copia di com'era prima è `bookmarks-prima-della-sincronizzazione.json`.

La chiave sta nel portachiavi del desktop (GNOME Keyring, KWallet…); se non c'è, in `~/.config/RadioTray/chiave-github`, leggibile
solo dal tuo utente.

**Avvio automatico**: menu ▸ Preferenze ▸ Avvia RadioTray con il desktop.

## Trovare e modificare le stazioni

- **Cerca stazioni…**: Radio Browser, SomaFM o Xiph, per nome, genere o tra le più ascoltate. Doppio clic per ascoltare, poi
  "Aggiungi alle stazioni…".
- **Modifica stazioni…**: nomi, indirizzi, gruppi e ordine; le modifiche valgono dopo "Salva" (Ctrl+S). Se intanto arrivano novità
  dagli altri computer, si uniscono. La versione di prima resta in `bookmarks.json.bak`.
- **Apri indirizzo…**: ascolta uno stream o una playlist senza aggiungerla.

## Se l'audio si ferma

Se la radio cade, l'app si ricollega da sola. Se invece si blocca l'audio del computer (succede nelle macchine virtuali), dopo pochi
secondi riavvia mpv e riprende la stazione. Se l'app dice "in onda" ma non si sente niente: menu ▸ **Non si sente? Riavvia l'audio**.
Il motivo resta nel registro: menu ▸ Preferenze ▸ Apri il registro.

## La finestra In riproduzione

Menu ▸ **Finestra In riproduzione**: una radio d'epoca con la copertina, la scala delle stazioni, le manopole del volume e delle
stazioni (si trascinano o si usa la rotella) e l'orario del programma in onda.

- Si **sposta** trascinando il legno e si **ridimensiona** dai bordi: piccola diventa compatta.
- **Tasto destro**: aspetto, sempre in primo piano, apri all'avvio, barra del titolo, chiudi. Con la skin del mese e i colori del desktop le
  opzioni "Sempre in primo piano" e "Apri all'avvio" sono anche caselle nella finestra.
- **Aspetto** (anche in Preferenze): radio d'epoca chiara o scura, skin del mese, un mese fisso o i colori del desktop.
- Dalla tastiera: spazio accende e spegne, ← → cambiano stazione, ↑ ↓ regolano il volume.

## Programmi e palinsesti

- **Segui**, nella finestra o nel menu, per il programma in onda; **Palinsesto di oggi** mostra gli altri della stessa radio. Un avviso
  arriva 5 minuti prima (si cambia in Programmi seguiti ▸ Quando avvisare), con il pulsante per ascoltare.
- I palinsesti si aggiornano da soli una volta al giorno. Li hanno le radio italiane più ascoltate; per le radio Rai si vede il
  programma in onda, ma non si può seguire.
- Preferenze ▸ **Frequenze FM**: accanto alla stazione, la frequenza della tua zona.

## Timer, sveglia, backup, nuove versioni

- **Timer di spegnimento**: da 15 minuti a 2 ore; negli ultimi 30 secondi il volume cala, poi torna quello di prima.
- **Radiosveglia**: ora, giorni, stazione e volume crescente. Il computer deve essere acceso, con RadioTray aperta.
- **Backup** (Preferenze): lo stesso file di Mac e Windows. Importando si aggiunge quello che manca. Esporta anche le stazioni in `.m3u`.
- **Nuova versione**: l'app guarda una volta al giorno, scarica il pacchetto, ne controlla l'impronta e dà il comando da incollare nel
  terminale. L'avviso si spegne in Preferenze.

## Podcast e serie TV

- **🎧 Podcast**: la coda "Da ascoltare", le nuove puntate e i podcast del sito, compresi quelli aggiunti con Scopri. Una puntata riprende
  da dove eri arrivato, anche sul sito o su un altro computer; finita una della coda parte la successiva.
- Durante una puntata ⏮ e ⏭ della finestra saltano di 30 secondi, e sulla barra si va a un punto qualsiasi. Pausa ricorda il punto.
- **⟲ Riascolta le ultime puntate** è nel Palinsesto di oggi e sul programma in onda, per quelli che hanno un podcast (Radio 24, Rai…).
- **📺 Serie TV**: nuovi episodi e prossimo da vedere delle serie seguite sul sito, con un avviso quando ne esce uno; si guardano su RaiPlay.
- Coda, posizioni, serie seguite ed episodi visti passano dalla sincronizzazione.

## Differenze dal Mac

Mancano il palinsesto personale e il testo dei brani.

## Com'è fatta

- `RadioTray/`: C#, .NET 10 (incluso nel pacchetto), Avalonia per icona e menu. La logica è `windows/RadioTray.Core`; registro,
  impostazioni, titoli "in onda" e playlist sono gli stessi file dell'app per Windows.
- `Mpv.cs` comanda mpv con messaggi JSON su un socket dell'utente; `Desktop.cs` fa notifiche e MPRIS; `HotKeys.cs` le scorciatoie X11.
- `RadioView.cs` disegna la radio d'epoca: è lo stesso disegno di `windows/RadioTray/RadioView.cs` e `src/RTRadioView.m`, le modifiche vanno
  fatte in tutti e tre. Immagini e clic: `dotnet run --project linux/Prove -c Release -- finestra cartella`. Il carattere stretto è
  Barlow Condensed (licenza OFL, in `RadioTray/Caratteri/`).
- `StationSync.cs` è quello dell'app per Windows; `StationSyncKey.cs` custodisce la chiave. `Prove/` li controlla con un GitHub finto:
  `dotnet run --project linux/Prove -c Release` (con `portachiavi` in fondo prova quello vero del desktop).
- `pacchetti/crea.sh` compila e crea il `.deb`; il pacchetto per Arch lo fa `makepkg` con `PKGBUILD`; `pacchetti/prova.sh` è la prova
  automatica della CI. Per provare senza audio: `RADIOTRAY_MPV_OPTIONS=--ao=null`.
