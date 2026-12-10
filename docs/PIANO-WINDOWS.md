# Piano: RadioTray per Windows 10 (PC d'ufficio dietro proxy)

Stato: **tutte e quattro le fasi fatte**, pubblicate nella versione stabile 1.17.0 (Windows 0.4.1). Fasi 1 e 2 provate sul PC d'ufficio; della fase 4 provate le copertine (RDS e Radio 105).

## Si può fare?

Sì. L'app per Mac è scritta in Objective-C con le librerie di macOS (Cocoa, AVFoundation): il codice
non si può riusare così com'è, ma **la logica sì** (formati delle playlist, titoli ICY e Mediaset,
"Titolo * Artista", jingle, copertine, loghi, sveglia, backup) e soprattutto **i file restano gli
stessi**: `bookmarks.json`, `brani-preferiti.json`, il file di backup. Si potranno passare dal Mac
al PC e viceversa.

## Il punto delicato: il proxy del Ministero

In un ufficio pubblico il proxy di solito:
- è configurato da Windows (spesso con uno script PAC) e chiede **l'autenticazione con l'utente di
  dominio** (NTLM/Kerberos), senza che l'utente scriva la password;
- può **filtrare le categorie** di siti (lo streaming audio è spesso bloccato o limitato);
- talvolta **ispeziona le connessioni HTTPS** con un certificato aziendale.

Scelte per gestirlo **in modo corretto**, usando il proxy come previsto e senza aggirarlo:
- tutto il traffico (playlist, stream, titoli, copertine, ricerca) passa da **un solo componente di
  rete dell'app** che usa le impostazioni proxy di Windows e le credenziali di dominio
  dell'utente (come fanno Edge e Chrome);
- il lettore audio non va su Internet da solo: legge lo stream da un **piccolo ripetitore interno**
  (`127.0.0.1`, solo sul PC) che l'app alimenta tramite quel componente. Così un solo punto
  conosce il proxy, e lo stesso collegamento serve anche per leggere i titoli (una connessione
  invece di due, meglio per proxy e server);
- se il proxy **blocca** le radio, l'app lo dice chiaramente ("Accesso bloccato dal proxy
  dell'ufficio") e **non prova a eluderlo**: in quel caso si chiede l'abilitazione all'assistenza
  informatica, oppure si rinuncia.

> Prima di installarla conviene verificare che le regole d'uso della postazione permettano
> l'ascolto di radio via Internet e l'uso di programmi non installati dall'assistenza.

## Tecnologia proposta

| Esigenza | Scelta | Perché |
|---|---|---|
| Linguaggio e finestre | **C# con WinForms su .NET Framework 4.8** | già presente in Windows 10: nessun runtime da installare, niente permessi di amministratore |
| Icona nell'area di notifica | `NotifyIcon` + menu | equivalente dell'icona nella barra dei menu del Mac |
| Rete e proxy | `HttpClient` con proxy di sistema e credenziali predefinite | proxy PAC, NTLM/Kerberos come il browser |
| Audio MP3/AAC | **NAudio** (decodifica tramite Media Foundation di Windows) | libreria piccola, nessun codec da installare |
| HLS (Deejay, RDS, Radio Italia…) | il ripetitore interno scarica playlist e segmenti e li passa al decodificatore | stessa strada del proxy |
| Notifiche | notifiche di Windows 10 (toast) | con il pulsante "★ Preferito" |
| Distribuzione | **cartella portatile** (`RadioTray.exe` + DLL) in un `.zip`; impostazioni in `%APPDATA%\RadioTray` | si avvia senza installazione e senza permessi di amministratore |
| Compilazione | GitHub Actions su runner Windows, `.zip` come release | come per il Mac |

Alternativa scartata: VLC (libVLC) riproduce tutto, ma pesa circa 80 MB e non gestisce
l'autenticazione NTLM dei proxy.

## Fasi

1. **Base e proxy**: icona nell'area di notifica, gruppi di stazioni da `bookmarks.json`, playlist
   PLS/M3U/ASX/XSPF, MP3/AAC, titolo e artista, volume, accendi/spegni, notifiche, ripetitore
   interno attraverso il proxy, messaggi chiari se il proxy blocca. → **prova sul PC d'ufficio.**
2. **HLS e radio italiane**: Deejay, Capital, m2o, RDS, Radio Italia; correzioni Mediaset
   (formato "~", titolo/artista al contrario, jingle).
3. **Preferiti e ricerca**: brani preferiti (finestra con ricerca, filtro, CSV), cronologia,
   Cerca stazioni (Radio Browser), editor delle stazioni, importazione del backup del Mac.
4. **Rifiniture**: copertine e loghi, finestra "In riproduzione", scorciatoie da tastiera
   (Ctrl+Alt invece di ⌃⌥), timer e sveglia, avvio all'accesso.

## Cosa serve sapere prima di iniziare

1. Sul PC d'ufficio **una radio si ascolta dal browser**? Per esempio
   `https://ice1.somafm.com/groovesalad-128-mp3` in Edge o Chrome. Se no, il proxy blocca lo
   streaming e l'app non potrà fare di meglio.
2. Il browser **chiede utente e password** per il proxy, o entra da solo?
3. Si possono **avviare programmi** scaricati (un `.exe` da una cartella in Documenti), o
   compaiono blocchi di sicurezza (SmartScreen, AppLocker)?
4. Versione di Windows 10 (Impostazioni → Sistema → Informazioni).

## Risposte (verificate sul PC d'ufficio, novembre 2026)

1. **Streaming nel browser: sì.** `https://ice1.somafm.com/groovesalad-128-mp3` si ascolta senza problemi
   in Edge/Chrome: il proxy lascia passare gli stream audio.
2. **Proxy senza credenziali:** il browser entra da solo (autenticazione integrata di Windows o proxy
   trasparente). L'app deve usare il proxy di sistema con le credenziali predefinite (`UseDefaultCredentials`).
3. **Programmi scaricati: sì.** A volte compare SmartScreen ma si può proseguire (account amministratore);
   va bene un `.exe` non firmato, con l'avviso "Esegui comunque" la prima volta.
4. **Windows 10 Enterprise 22H2**, build 19045.6456 (64 bit): .NET Framework 4.8 è già presente.

Si può partire dalla fase 1.

## Fase 1: com'è fatta (novembre 2026)

```
windows/RadioTray.Core/   logica senza interfaccia (netstandard2.0): bookmarks.json, playlist PLS/M3U/ASX/XSPF,
                          titoli (ICY, Mediaset "~", RDS " * ", jingle), separazione audio/titoli ICY,
                          riconoscimento del formato dai primi byte, messaggi del proxy
windows/RadioTray.Tests/  test della logica (dotnet run, anche su Linux): gli stessi casi dei test per Mac
windows/RadioTray/        app WinForms .NET Framework 4.8 + NAudio
```

- **Rete** (`Net.cs`): un solo `HttpClient` con il proxy di sistema (PAC compreso) e
  `CredentialCache.DefaultNetworkCredentials` per il proxy; le credenziali non vengono mai mandate alle radio.
  Errori tradotti: 407 → "chiede utente e password", 403/451 o pagina web attraverso il proxy →
  "Accesso bloccato dal proxy dell'ufficio", certificato rifiutato → "forse il proxy controlla le https".
- **Una connessione per stazione** (`StreamConnection.cs`): con `Icy-MetaData: 1` l'audio va nel tubo
  (`AudioPipe.cs`, con contropressione) e i titoli si leggono dagli stessi byte.
- **Decodifica**: MP3 con il codec MP3 di Windows (ACM, frame per frame, dal tubo); AAC con Media Foundation,
  che legge dal **ripetitore interno** (`LocalRelay.cs`: `TcpListener` solo su 127.0.0.1, porta casuale,
  nessun permesso di amministratore, aperto solo quando serve). Se l'ACM non c'è, anche l'MP3 passa da lì.
  Poi buffer di qualche secondo, volume, `WaveOutEvent`.
- **Riconnessione** come sul Mac (2, 5, 10, 15, 20, 30… s) e server successivi della playlist / `mirrors`.
- **Menu**: brano (clic = copia), Accendi/Spegni, formato, volume, gruppi, stazioni, precedente/successiva,
  Apri indirizzo…, Preferenze (Modifica stazioni nel Blocco note con ricarica automatica, notifiche,
  accendi all'avvio, **Diagnostica di rete…**, registro), Informazioni, Esci.
- **CI**: job `windows` (runner Windows): test, compilazione, prova di avvio, `RadioTray-Windows.zip`;
  il job `release` pubblica `.dmg` e `.zip` insieme nell'anteprima (e nelle versioni stabili).

Provato qui (Linux, .NET 8) con radio vere: rete + titoli ICY + tubo + ripetitore su SomaFM (MP3 e AAC da
playlist PLS) e Radio 105 (titoli Mediaset); riconoscimento di HLS e delle pagine web al posto dell'audio.
**Non provato**: la parte Windows (audio NAudio/Media Foundation, menu, notifiche, proxy dell'ufficio).

### Diagnostica di rete sul PC d'ufficio (23 novembre 2026, build 113)

Windows 10 22H2 (19045), .NET Framework 4.8. Tutte e tre le radio passano dal proxy `10.139.232.11:8080`
letto dallo script PAC, senza credenziali da inserire:

| Radio | Risposta | Titoli ICY | Velocità |
|---|---|---|---|
| RTL 102.5 (https, Shoutcast) | 200 `audio/mpeg` in 2,6 s | sì | 534 kbit/s |
| SomaFM Groove Salad (https) | 200 `audio/mpeg` in 1,1 s | sì | 2118 kbit/s |
| Radio 105 (http) | 200 `audio/mpeg` in 0,5 s | sì | 1217 kbit/s |

Il proxy aggiunge `Via: … Cluster` anche alle https: le apre e le ricontrolla con il certificato
dell'ufficio, che Windows (e quindi l'app) accetta. Restano da provare l'audio e il menu.

### Prova d'ascolto sul PC d'ufficio (23 novembre 2026, build 113)

- **Si sentono** (MP3 e AAC): Radio 105, RTL 102.5, Virgin, R101, Radio Monte Carlo, Kiss Kiss, Radio 24,
  Radiofreccia, Subasio; Rai Radio 1, 2, 3, Isoradio; Radio Swiss Jazz, SomaFM Groove Salad, Secret Agent,
  Sonic Universe; Radio Swiss Classic; Radio Paradise. Menu, titolo e artista, formato, volume: a posto.
- **Non si sentono** (come previsto, sono HLS `.m3u8`, fase 2): RDS, Deejay, Capital, m2o.
- **Problema**: "Modifica stazioni…" dava "Accesso negato": la politica della postazione non lascia avviare il
  Blocco note da un altro programma. Dalla 0.1.1 stazioni e registro si aprono in una finestra interna
  (editor con controllo prima di salvare, copia in `bookmarks.json.bak`; registro con "Copia tutto").
  "Apri la cartella", se bloccato, copia il percorso negli appunti.
- **0.1.1 provata** (build 115): Modifica stazioni, Apri il registro e Apri la cartella di RadioTray funzionano.
  **Fase 1 conclusa.**

### Da provare sul PC d'ufficio
1. Scaricare `RadioTray-Windows.zip` dalla release **anteprima**, estrarlo in Documenti, avviare `RadioTray.exe`
   (SmartScreen: "Ulteriori informazioni" → "Esegui comunque").
2. Preferenze → **Diagnostica di rete…**: incollare qui il rapporto (è negli appunti).
3. Ascoltare una radio MP3 (Radio 105, SomaFM Groove Salad) e una AAC (SomaFM da playlist `.pls`):
   audio, titolo nella notifica, volume, Spegni/Accendi, cambio di stazione.
4. Se qualcosa non va: Preferenze → Apri il registro, e copiare qui le ultime righe.

## Fase 2: HLS e radio italiane (novembre 2026)

Com'è fatto lo streaming delle quattro radio che non suonavano:

| Radio | Playlist | Segmenti | Titoli |
|---|---|---|---|
| RDS | master → `chunklist.m3u8`, segmenti da 4 s | `.aac` (ADTS, AAC-LC 128k) con tag ID3 in testa | JSON nel frame ID3 `JSI3` (`traccia`, `artista`, `cover`) |
| Deejay, Capital, m2o | master → `play1.m3u8`, segmenti da 10 s | `.ts` (MPEG-TS, solo audio HE-AAC 122k, PID 513) | nessuno nello stream: servizio GEDI `…/api/pub/v2/all/gdwc-audio-player/onair?format=json` |

- **Logica comune**: `HlsPlaylist` (master/media, scelta della variante solo audio fino a 320 kbit/s, fMP4 e
  cifratura riconosciuti), `TsDemuxer` (PAT/PMT, PES audio AAC/MP3, metadati ID3), `Id3` (frame v2.3/2.4,
  JSON di RDS, TIT2/TPE1), `OnAir` (titoli GEDI: "Titolo ARTISTA MAIUSCOLO", o dal nome della copertina).
  "LINK * 1002264" di RDS (codice al posto dell'artista) non è un brano.
- **App**: `HlsSource` scarica playlist e segmenti attraverso il proxy (si parte 3 segmenti indietro, la
  playlist si rilegge a metà della durata di un segmento) e mette l'AAC nel tubo: da lì Media Foundation dal
  ripetitore interno, come per le altre radio AAC. Una playlist HLS senza estensione `.m3u8` viene riconosciuta
  dal contenuto. `OnAirPoller` legge il servizio GEDI ogni 20 s.
- **Menu**: "Titoli di questa stazione" → "Titolo e artista al contrario" e "Ignora i titoli".

Provato qui (Linux, .NET 8) con le radio vere: RDS, Deejay, Capital e m2o danno audio AAC continuo
(controllato con ffmpeg: AAC-LC per RDS, HE-AAC per le GEDI, nessun errore) e i titoli (RDS dal JSON ID3,
le altre dal servizio GEDI). **Da provare sul PC d'ufficio**: che Media Foundation suoni l'HE-AAC con la
qualità piena (48 kHz) e non solo la parte base a 24 kHz.

**0.2.0 provata sul PC d'ufficio** (23 novembre 2026, build 117): RDS, Deejay, Capital e m2o suonano
perfettamente, con i titoli; le altre radio continuano ad andare. **Fase 2 conclusa.**

## Fase 3: preferiti, cronologia, ricerca, editor, backup (novembre 2026)

Stessi file e formati della versione per Mac, così si passa da un computer all'altro:
`brani-preferiti.json` e `ascoltati-di-recente.json` (`[{"title","artist","station","added"}]`, data ISO 8601),
backup `RadioTray-backup.json` (`"format": "radiotray-mac-backup"`, impostazioni con i nomi del Mac:
`volume-level`, `swapped-title-artist-stations`…), chiavi per stazione `gruppo\nstazione` o `url\n…`.

- **Logica comune** (testata): `FavoriteTracks` (aggiunta senza doppioni, ricerca senza accenti a parole,
  cronologia con limite, CSV per Excel, indirizzi di ricerca YouTube/Spotify/Apple Music), `RadioBrowser`
  (indirizzi, lettura, Ogg/Opus/FLAC/WMA in fondo, nomi alternativi come sul Mac), `Backup`,
  `BookmarksDocument` (modifica di bookmarks.json che conserva i campi sconosciuti; unione per indirizzo).
- **Menu**: sottomenu del brano (★ Aggiungi ai preferiti, Copia, Cerca su YouTube), Ascoltati di recente,
  Brani preferiti…, Cerca stazioni…, "Aggiungi «…» alle stazioni…" per gli indirizzi aperti a mano,
  Preferenze → Backup (Esporta / Importa anche dal Mac).
- **"★ Preferito" nella notifica**: le notifiche a fumetto di `NotifyIcon` non hanno pulsanti (i "toast" con
  pulsanti richiedono un collegamento nel menu Start con un AppUserModelID, cioè un'installazione). Al loro posto:
  **clic sulla notifica** = aggiungi ai preferiti (la notifica lo scrive).
- **Finestre**: Brani preferiti (ricerca, filtro, ordinamento, Canc, Ctrl+C, doppio clic = YouTube, CSV),
  Cerca stazioni (per nome/genere/più ascoltate, Italia/mondo, Ascolta, Aggiungi), Stazioni (albero gruppi/stazioni,
  nome/indirizzo/notifiche, nuovo, elimina, su/giù, sposta, prova, salva con controllo e `.bak`).
- Il browser per le ricerche si apre con ShellExecute; se la politica del PC lo blocca, l'indirizzo va negli appunti.

Provato qui: 307 controlli sulla logica; ricerche vere su Radio Browser (Radio Italia, Radio Monte Carlo,
genere jazz, più ascoltate in Italia) lette correttamente. Le finestre vanno provate sul PC d'ufficio.

## Fase 4: rifiniture (novembre 2026)

- **Copertine**: prima quella ufficiale della radio (RDS nel JSON ID3, GEDI nel campo `image`), poi il catalogo
  pubblico di Apple (iTunes Search, accettata solo se l'artista corrisponde, come sul Mac). Se manca: **logo** della
  stazione (campo `image` di bookmarks.json, file o indirizzo; poi Radio Browser per indirizzo e per nome, niente SVG).
  Cache in `%LOCALAPPDATA%\RadioTray\immagini`; si scarica solo con la finestra In riproduzione aperta.
  Le notifiche a fumetto di Windows non mostrano immagini.
- **Finestra In riproduzione** (`NowPlayingWindow`): copertina/logo, titolo, artista, stazione, ★, ⏮ ⏻ ⏭, volume,
  "Sempre in primo piano"; si riapre all'avvio se era aperta.
- **Scorciatoie** (`HotKeys`, RegisterHotKey): Ctrl+Alt+P/F/←/→/↑/↓ come ⌃⌥ sul Mac, più i tasti multimediali.
  Se un tasto è già usato da un altro programma si salta (scritto nel registro). Ctrl+Alt è AltGr sulla tastiera
  italiana: P, F e le frecce non producono caratteri con AltGr, quindi non danno fastidio.
- **Timer di spegnimento** (15 min – 2 ore, volume che cala negli ultimi 30 s) e **radiosveglia** (`Alarm` nella
  logica comune, stessa regola del Mac: giorni a bit, 10 minuti di tolleranza, una volta al giorno; volume crescente
  in 2 minuti).
- **Avvio con Windows**: valore `RadioTray` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (solo utente,
  senza amministratore); il percorso si aggiorna se la cartella viene spostata.
- Il backup esporta anche sveglia e scorciatoie con i nomi del Mac (`alarm-minutes`, `alarm-days`, `hot-keys`…).

Provato qui: 343 controlli sulla logica (copertine, loghi, sveglia); richieste vere al catalogo di Apple (copertine
di Stevie Wonder, Gazzelle, Miles Davis) e a Radio Browser (loghi di Radio 105, RTL 102.5, Deejay).
Finestre, scorciatoie, sveglia e avvio vanno provati sul PC d'ufficio.

### 0.4.1 (versione stabile 1.17.0)
Dalla prova della finestra In riproduzione: le copertine funzionano (ufficiale per RDS, dal catalogo di Apple
per Radio 105), ma il simbolo ⏻ non esiste nel font di Windows 10 e compariva come un quadratino. Ora i pulsanti
usano le icone di Windows 10 (Segoe MDL2 Assets): riproduci/ferma, stella vuota/piena. In più la finestra mostra
la qualità dello stream (per esempio "AAC (HLS) 129 kbps") e la percentuale del volume, anche mentre si trascina.

**0.4.1 provata sul PC d'ufficio** (23 novembre 2026): con la radio spenta il pulsante ▶ verde, la stella disattivata
e il logo della stazione (Radio Capital); in ascolto il ■ rosso, la stella, la copertina (Franco Battiato, "Impressioni
di Settembre", su Radio Capital via GEDI), la riga "AAC (HLS) 122 kbps" e il volume "70%". Tutto corretto.

### 0.4.2 (versione stabile 1.18.1, provata sul PC d'ufficio)
Finestra In riproduzione **ridimensionabile**: copertina quadrata alta quanto la finestra (al massimo metà della
larghezza), testi a destra con il titolo che prende lo spazio in più, comandi in basso; dimensione e posizione
salvate in settings.json (`nowPlayingBounds`) e ripristinate se sono ancora su uno schermo collegato.
I loghi piccoli di Radio Browser (48–96 pixel) si ingrandiscono con un filtro bicubico invece che a blocchi.
Da spenta "Spenta" compare una volta sola (nel titolo).
Dopo la prova sul monitor dell'ufficio (HP EliteDisplay E201, 1600×900): la finestra si può anche **rimpicciolire**
fino a circa 260×112 (prima non andava sotto la misura iniziale). Da piccola si stringono margini e titolo e
spariscono, nell'ordine, "Sempre in primo piano" (resta nel menu del tasto destro, con "Dimensione predefinita"),
qualità, stazione, artista e, se stretta, la copertina.

### 0.6.0: funzioni del Mac per l'ufficio (versione stabile 1.19.1, provata sul PC d'ufficio)
- **Avviso di nuova versione** (`UpdateCheck` nella logica comune, testato): `api.github.com/…/releases/latest`
  attraverso il proxy, versione Windows letta dal nome dello `.zip`; al massimo una volta al giorno (primo controllo un
  minuto dopo l'avvio), notifica cliccabile che apre la pagina della release; "Controlla gli aggiornamenti ora".
- **Volume per stazione** (chiave `gruppo\nstazione` come sul Mac, `stationVolumes` in settings.json): si salva quando
  l'utente cambia volume e torna a ogni accensione; non durante il volume crescente della sveglia, che sale fino al
  volume della stazione.
- **Uscita audio** dal menu: dispositivi letti con `waveOutGetDevCaps` (winmm), salvati per nome; se la radio suona
  riparte sull'uscita scelta; un'uscita scollegata torna a quella predefinita.
- **Pausa automatica**: `SystemEvents.SessionSwitch` (blocco e sblocco della sessione, Win+L); allo sblocco riparte
  solo se era stata spenta dal blocco.

### 0.7.0: palinsesti
- **Palinsesto personale** (`Shows` nella logica comune, gli stessi dati e le stesse regole di `src/RTShows.m`: giorni a
  bit, fasce che passano la mezzanotte, impostazione `shows`, anche nel backup), finestra `ShowsWindow`.
- **Palinsesti già pronti** in `resources/palinsesti.json` (incorporato nell'exe, copiato nel bundle del Mac): per le radio
  che non mandano né titoli né programma, riconosciute da una parte dell'indirizzo (`match`). Primo: Radio 24 (lo stream
  non ha metadati e il palinsesto del sito arriva da un servizio interno, non pubblico, quindi va trascritto a mano).
  Settimana tipo di dicembre 2026 (83 voci): prima bozza raccolta con Gemini da fonti non ufficiali, poi controllata
  sulla pagina ufficiale del palinsesto (screenshot e trascrizione dei giorni dal 3 al 10 dicembre, in
  [palinsesto-radio24.md](palinsesto-radio24.md)); la fine di ogni
  programma è l'inizio del successivo. Le feste (8 dicembre) hanno un palinsesto a parte e non sono considerate.
  Un controllo automatico ha verificato che non ci siano sovrapposizioni. Da aggiornare a ogni cambio di stagione.
- Il programma in onda (personale, poi già pronto) si vede al posto di "In riproduzione" quando non c'è un brano: menu,
  descrizione dell'icona, finestra In riproduzione (con la foto, se c'è), telecomando del Mac.

### 0.9.0: barra del titolo al passaggio del mouse
- `NowPlayingWindow` con `FormBorderStyle.None` (impostazione `nowPlayingHideTitle`, predefinita sì): barra sottile
  disegnata da RadioTray (pannello sopra il contenuto, colore `Bar` della skin) che appare con il mouse nei primi 40
  pixel (controllo ogni 120 ms); spostamento con `WM_NCLBUTTONDOWN`/`HTCAPTION` da sfondo, copertina e testi;
  ridimensionamento dai bordi con `WM_NCHITTEST`; ombra (`CS_DROPSHADOW`) e bordo di 1 pixel; `WS_MINIMIZEBOX` e
  `WS_SYSMENU` per la barra delle applicazioni. Cambiando la scelta la finestra si riapre nello stesso posto.
- 0.9.1: tolto `WS_SYSMENU`: senza `WS_THICKFRAME` il menu di sistema ha "Ridimensiona" disattivato e Windows rifiuta
  il ridimensionamento dai bordi anche se `WM_NCHITTEST` risponde `HTLEFT`, `HTBOTTOMRIGHT`…

### 0.10.0: aggiornamento dall'app
- `UpdateCheck.Parse` legge anche `size` e `digest` ("sha256:…") dello .zip; `Verify` li confronta con il file
  scaricato (senza impronta non si installa); `PackagePath` toglie la cartella "RadioTray/" e scarta "..", percorsi
  assoluti e cartelle. Tutto provato nei test.
- `Updater`: scarica con `Net` (proxy dell'ufficio), scrive i file accanto come `.new`, rinomina quelli in uso in `.old`
  (Windows lo permette anche per l'.exe avviato) e mette al loro posto i nuovi; a un errore rimette i vecchi. Poi avvia
  `RadioTray.exe --aggiornato` ed esce. `Program.Main` con `--aggiornato` aspetta il mutex della copia vecchia (al
  massimo 30 secondi) invece di dire "già avviato", toglie i `.old`/`.new` e mostra "RadioTray è stato aggiornato".
- Impostazione `installUpdates` (predefinita sì); senza, la notifica apre la pagina come prima.

### 0.11.0: Cerca stazioni più comodo, esporta come playlist
- `RadioBrowser.WithMinimumBitrate` (bitrate sconosciuto = resta) e menu della qualità in `SearchWindow`, ricordato in
  `searchMinBitrate`; i risultati si rifiltrano senza rifare la ricerca.
- `RadioBrowser.SuggestGroup(nome, generi, paese, gruppi)`: gruppo con tutte le sue parole nel nome, poi per genere
  (con le parole italiane: classical → classica, news → notizie, 80s → anni 80; stessa radice di 5 lettere), poi per
  paese. Usato come scelta iniziale in "Aggiungi alle stazioni".
- `PlaylistParser.ToM3u` / `ToPls` e Preferenze ▸ Backup ▸ "Esporta stazioni come playlist": stazione in ascolto,
  un gruppo o tutte; i file si rileggono con il lettore di playlist (provato nei test).

### 0.12.0: "A seguire"
- `Shows.Next(programmi, ora, out inizio)`: il primo che inizia nelle prossime 24 ore (oggi e domani, secondo i giorni
  di ciascuno); `Shows.DescribeNext` → "A seguire alle 20:00: …" / "Domani alle 6:00: …".
- `OnAir.ProgramInfoFromRaiJson(…, out next, out nextStartUtc)`: dal palinsesto del giorno di RaiPlay Sound il primo
  evento che inizia dalla fine di quello in onda; `OnAirPoller.NextProgram` lo passa in ora locale.
- `TrayApp.UpdateCurrentShow` sceglie il primo tra palinsesto personale e già pronto, altrimenti quello della Rai; riga
  in più nel menu e "Stazione · A seguire…" nella finestra In riproduzione.

### Sito dei podcast (senza nuova versione dell'app)
- `sito/podcast/podcast.json` (elenco, dall'OPML di Castamatic), `feed.py` nel workflow ogni ora → `podcast/episodi.json`
  (ultime 30 puntate per podcast: id da guid, data UTC, durata, audio, immagine, note in testo semplice); i feed non
  si leggono dal browser (CORS) e alcuni certificati non valgono ovunque. `podcast.js`: Nuove puntate, I miei
  podcast, Da ascoltare (coda; finita una puntata parte la successiva), Cerca; lettore `<audio>` con −15/+30, barra,
  velocità 0,8–2×, timer, Media Session (seekbackward/forward/seekto). Stato in localStorage (`pc-pos` {id: {s, t, d}},
  `pc-done`, `pc-queue`), sincronizzato nel Gist (file `radiotray-podcast.json`): vince la posizione più recente,
  ascoltate unite, coda modificata per ultima. Stessa chiave del sito dei palinsesti (stessa origine).

### 0.29.0: serie TV nel menu
- `SeriesLibrary.ParseCatalog` (serie/catalogo.json del sito: per ogni titolo le stagioni da seguire, tutte quelle del
  blocco Episodi/Puntate per le serie, la più recente per i programmi), `ParseSet` (stagione di RaiPlay: id senza
  "ContentItem-", "S6 E1 · titolo", pagina .html), `Next` (come "Le mie serie" del sito). `SeriesState`: {follow, seen}
  con {on, t} per voce, unione per data. Quarto file del Gist `radiotray-serie.json` in `StationSync` (`SeriesJson`).
- `TrayApp`: menu 📺 Serie TV, `LoadSeries` ogni mezz'ora (catalogo al massimo ogni 6 ore), episodi "nuovi" come sul
  sito (comparsi dopo il primo controllo della serie: `serie-episodi-noti.json`), una notifica per i nuovi (clic: RaiPlay).
  Mac: `RTSeriesLibrary` / `RTSeriesState`, stessa logica.

### 0.28.0: podcast di Scopri nell'app
- `PodcastLibrary.AddedShows(state)`: il campo `added` dello stato condiviso (`key`, `source` apple/spreaker, `id`,
  `title`, `image`); `AddedEpisodesUrl` (lookup di Apple con `entity=podcastEpisode`, `api.spreaker.com/v2/shows/ID/episodes`),
  `EpisodesFromApple` (id "a" + trackId) e `EpisodesFromSpreaker` (id "s" + episode_id), come `addedEpisodes()` del sito.
- `LoadPodcasts` aggiunge in fondo i podcast di Scopri (`PodcastShow.Added`), dopo l'intestazione "Aggiunti dal sito";
  se dopo una sincronizzazione `addedAt` è cambiato, l'elenco si ricarica. Mac: `addedShowsIn:`, `episodesFromApple:show:`,
  `episodesFromSpreaker:show:` e il caricamento con un dispatch_group.

### 0.27.0: barra della puntata
- `NowPlayingWindow.SetProgress(position, duration)` (−1 = nessuna puntata; 0 = durata non nota: solo il tempo) e
  `SeekBar` (controllo disegnato: riempimento e pallino nei colori del mese; il salto si fa al rilascio del mouse,
  evento `SeekTo`). `TrayApp.SeekEpisodeTo` riusa `SeekEpisode`. `SaveEpisodePosition(force, important)`: alla pausa
  lo stato dei podcast si sincronizza dopo 15 secondi invece che con il giro dei 5 minuti.
- Mac: `setProgress:duration:` (NSSlider non continuo: salta quando si lascia il cursore), `nowPlayingSeekTo:`,
  `RTPlayer seekTo:`.

### 0.26.0: podcast nel menu, stato condiviso con il sito dei podcast
- `PodcastLibrary.Parse` legge `podcast/episodi.json` del sito (id delle puntate = quelli del sito, sha1 del guid),
  `Latest`, `IsNew`, `Find`, `Label`. `PodcastState`: lo stesso JSON del sito (`pos` {id: {s, t ms, d}}, `done` {id: ms},
  `queue` + `queueAt`, `added` + `addedAt` conservati così come sono), `SetPosition` (ultimi 30 s = ascoltata, primi 5 s
  ignorati), `MarkDone` (toglie dalla coda), `ToggleQueue`, `NextInQueue`, `Merge` uguale a `merge()` di podcast.js.
- `StationSync.RunAsync`: terzo file del Gist `radiotray-podcast.json`, unito e caricato se diverso; il risultato
  (`PodcastJson`) torna all'app, che lo unisce allo stato in memoria e lo salva (`podcast-stato.json`).
- `TrayApp`: menu 🎧 Podcast (caricato all'avvio e al massimo ogni ora), `PlayPodcastEpisode` (riusa le puntate del
  riascolta: `_episode` con `Id`), posizioni nello stato condiviso; a fine puntata ascoltata e via con la successiva
  della coda. Mac: `RTPodcastLibrary` / `RTPodcastState`, stessa logica; `RTBookmarksSync` con il terzo file.

### 0.25.0: versione e pulsante "Aggiorna" nella finestra In riproduzione
- `NowPlayingWindow.SetVersion(version, newVersion, installing)`: in basso a destra, sulla riga di "Sempre in primo piano",
  "RadioTray 0.25.0" oppure il pulsante "⬆ Aggiorna a X.Y.Z" (evento `UpdateClicked`); se non c'è posto non compare.
- `TrayApp`: `_availableRelease` (ultima versione nuova trovata), `UpdateFromWindow` (installa con `OfferUpdate`, o apre la
  pagina se l'installazione dall'app è spenta). `CheckForUpdates(false)` alla partenza si fa sempre (`_launchUpdateCheckDone`),
  ma se l'ultimo controllo è di meno di un giorno non manda notifiche. Mac: `setVersion:update:installing:` e
  `nowPlayingUpdate` (stessa logica, `launchUpdateCheckDone`).

### 0.24.0: riascolta con pausa, ±30 secondi e posizione; puntate Rai
- Windows: il lettore delle dirette non sa saltare nel file, quindi pausa e ±30 secondi ripartono dal punto giusto con
  una richiesta HTTP `Range: bytes=N-` (anche attraverso il proxy): N = secondi × bitrate MP3 (`AudioFormat.Mp3Bitrate`
  dal primo frame dopo il tag ID3; se manca, una lettura dei primi 256 KB). `Player.Position` (punto di partenza +
  `WaveOutEvent.GetPosition`), `Player.Duration` (lunghezza da `Content-Range`/`Content-Length` ÷ byte al secondo).
  Se il server non accetta il Range si riparte dall'inizio. `EpisodePositions` (posizioni-puntate.json, ultime 200;
  si dimenticano prima dei 30 s e negli ultimi 30). ⏮ ⏭ della finestra diventano −30/+30.
- Mac: `RTAVPlayerEngine` pausa/ripresa/seek nativi di AVPlayer, `startAt` applicato quando l'elemento è pronto;
  `RTPlayer.paused/seekBy:/position/duration`; posizioni nelle preferenze ("episode-positions").
- Rai: `OnAir.RaiProgramPathFromJson` (palinsesto del giorno → `program.path_id`), `Podcasts.EpisodesFromRaiProgramJson`
  (`block.cards[].audio.url` del relinker, `duration`, `create_date`); le puntate Rai passano dal risolutore come le dirette.

### 0.23.0: titoli di RTL e Radiofreccia, brani preferiti condivisi con il sito
- `OnAir.RtlHlsUrl` (Shoutcast "rtl-1025"/"radiofreccia" anche con "_48.aac", o msvdn S97044836/S3160845) → playlist
  HLS del lettore ufficiale; `OnAirPoller` ogni 20 s legge l'ultimo segmento (primi 32 KB) e `OnAir.SongFromRtlSegment`
  (frame ID3 "TEXT" con `songInfo.present`, class "Music"; altrimenti il programma `show.prg_title` → Program).
  `TrackInfo.StationSongFromData` riconosce anche `songInfo` (vale pure se si ascolta direttamente lo stream HLS).
  Mac: `RTOnAir rtlPlaylistForURL:`, `songFromRTLSegment:` (piccolo lettore ID3), sorgente "rtl:…".
- Sincronizzazione: secondo file `radiotray-brani.json` nello stesso Gist ([{title, artist, station, added}]);
  `FavoriteTracks.SyncMerge` (unione a tre vie, base `brani-sincronizzati.json`), `GistBody(stazioni, brani, create)`,
  `FindGistId` trova anche un Gist creato dal sito con i soli brani. Dopo un brano aggiunto o tolto la sincronizzazione
  parte entro 30 secondi. Sito: "Sincronizza con l'app" (token in localStorage, API dei Gist con CORS), stessa unione.

### 0.22.0: trascina e ascolta, riascolta l'ultima puntata
- `PlaylistParser.StationsFromPlaylistData` (come la versione Mac: titoli, server di riserva, nome dal file),
  `LinkFromText`, `IsPlaylistFileName`; `NowPlayingWindow.Dropped` (AllowDrop su tutti i controlli: file, testo,
  UniformResourceLocatorW) → `TrayApp.PlayDropped` → `PlayUrl` (stazione fuori elenco, "Aggiungi … alle stazioni").
  Mac: `registerForDraggedTypes` sulla finestra e sulla finestra del pulsante nella barra dei menu (i messaggi del
  trascinamento arrivano al delegato), `CFBundleDocumentTypes` (pls, m3u, xspf, asx, rango Alternate) e
  `application:openFiles:` (anche prima della fine dell'avvio).
- `Podcasts.FeedUrlFromJson` (lo stesso podcast della copertina: nome ed editore su Apple Podcasts, campo `feedUrl`),
  `EpisodesFromRss` (enclosure audio, pubDate RFC 822, itunes:image; dalla più recente), `Label`. Sottomenu
  "Riascolta" (programma in onda, Palinsesto di oggi con Segui in cima, Programmi seguiti con Non seguire più):
  le puntate si scaricano quando si apre, cache di 3 ore. `Player.Play(…, finite: true)`: alla fine dello stream si
  ferma (evento `Finished`) invece di ricollegarsi; sul Mac `RTPlayer.finite` e `playerDidFinish:`.

### Sito: brano in onda, brani preferiti, volume per radio
- Titoli: ID3 dentro l'HLS (hls.js `FRAG_PARSING_METADATA`, mostrati quando `currentTime` arriva al `pts`; su Safari le
  tracce di metadati del lettore nativo); RDS manda in TXXX "JSI3" un JSON con type/titolo/sottotitolo/cover
  ("link" = pubblicità). ICY: ogni 20 s una connessione breve con `Icy-MetaData: 1` che legge solo StreamTitle; i server
  che non lo permettono al browser (unitedradio, shoutcast, Rai) si saltano. Le pagine "in onda" di Deejay, Capital,
  m2o e Radio Italia non hanno CORS: dal sito non si leggono.
- Verifica di tutte le radio (7 dicembre): titoli leggibili dal browser solo per RDS (ID3 nell'HLS) e Radio Subasio
  (`meta1.xdevel.com/song/group/radiosubasio`, con CORS). RMC, Virgin e Subasio hanno i titoli nell'ICY ma i server
  unitedradio non accettano `Icy-MetaData` dal browser; 105, R101, RTL, Radiofreccia e Kiss Kiss nell'ICY mandano solo
  il nome o lo slogan; i servizi dei siti (Mediaset `getStreamInfo`, Radio Italia `onAir`, GEDI `onair`) sono senza CORS;
  Radio 24, Deejay, Capital, m2o e Radio Italia non hanno titoli nell'HLS; Rai niente titoli.
- RTL 102.5 e Radiofreccia (trovato con l'aiuto di Gemini): lo stream Shoutcast manda solo il nome, ma lo stream HLS
  del lettore ufficiale (`cloud.rtl.it/api-play.rtl.it/media/1.0/live/<id>/<slug>/-1/0/` → `uri` …/playlist_audio.m3u8)
  ha in ogni segmento un frame ID3 "TEXT" con JSON `songInfo.present` (`class` "Music", `mus_sng_title`, `mus_art_name`,
  `mus_sng_itunescoverbig`), con CORS. Il campo `stream` dei due palinsesti punta a quello.
- localStorage: `volumi` (radio → 0–100), `brani` (☆ nel lettore, scheda "Brani ★" con link a YouTube Music e Spotify).

### Sito: ascolta la diretta (senza nuova versione dell'app)
- Campo `stream` (https) nei file dei palinsesti; nel sito pulsante ▶ Ascolta e lettore in basso (`<audio>`; HLS con il
  lettore del browser e, se non va, con hls.js 1.5.17 da jsDelivr), Media Session per la schermata di blocco. Foto Rai
  in JPEG (`cropgd/600x600`).

### 0.21.0: sito dei palinsesti
- `sito/` (index.html, style.css, app.js, senza librerie): legge `palinsesti.json` e `rai.json` e mostra In onda,
  Palinsesto del giorno (griglia), Settimana, Cerca, Frequenze FM; orari di Roma con Intl. `sito/rai.py` scarica il
  palinsesto Rai dei prossimi giorni (RaiPlay Sound non è leggibile dal browser). Workflow `pages.yml`: pubblica su
  GitHub Pages a ogni modifica su main e ogni 3 ore. Voce di menu "Palinsesti di tutte le radio (sito)" (`Shows.SiteUrl`).

### 0.20.0: frequenze FM
- palinsesti/*.json: campo facoltativo `fm` ("RM", "RM-città", "SI", "SI-città" → MHz, la prima è la principale) e
  `fm_source`; `radio-m2o.json` ha solo le frequenze (`shows` vuoto). `Shows.FmFor` (se manca la città si usa la
  provincia e viceversa), `Shows.DescribeFm`; impostazione `fmPlace`, Preferenze ▸ Frequenze FM.
- Fonti: pagine regionali di Deejay, Capital e m2o (provincia e città), JSON delle città di Radio Italia, pagine
  regionali di RDS, servizio "get_frequency" dei siti Mediaset (105, R101, Virgin, RMC: comune di Roma 5908, Siena 6889),
  elenco alfabetico di Kiss Kiss (solo fino alla L).

### 0.18.0: R101, Virgin Radio, RTL 102.5
- palinsesti/: `r101.json` ("unitedradio.it/r101$": la diretta; R101_558 è la web radio R101 Christmas), `virgin-radio.json` ("unitedradio.it/virgin."),
  `rtl-1025.json`. `match` che finisce con "$" vale solo se l'indirizzo finisce così (`Shows.RadioForUrl`,
  `RTShows`): "shoutcast.com/rtl-1025$" non prende RTL 102.5 Groove ("rtl-1025-broandsis").

### 0.17.0: palinsesti in una cartella, aggiornati da GitHub
- `palinsesti/`: un file `.json` per radio (Radio 24, RMC, Radio Italia, Radio 105) e `genera.py`, che controlla
  orari e sovrapposizioni, scrive le tabelle `.md` e il file unico `resources/palinsesti.json` (dentro l'app). In CI
  `genera.py --check`. Radio 105: solo la diretta (`match` "unitedradio.it/radio105.").
- L'app scarica `resources/palinsesti.json` dal ramo main (`Shows.OnlineUrl`) 2 minuti dopo l'avvio e poi ogni 24 ore,
  lo salva in `%APPDATA%\RadioTray\palinsesti.json` e lo usa al posto di quello incorporato (se è valido).

### 0.16.1: copertine e loghi
- `Artwork.SearchUrl` con `country=it` (il negozio americano non ha molti brani italiani); primo artista anche prima
  di ";". `Artwork.KnownLogo`: loghi delle web radio RMC (`rmcweb001`…`rmcweb026`, su unitedradio.it o
  radiomontecarlo.net) dal sito di RMC, e delle radio Rai (canale da `OnAir.RaiChannel`) da RaiPlay Sound, usati
  quando la stazione non ha un "image". palinsesti.json: Radio Italia ("radioitaliasmi"), dai dati della pagina
  ufficiale del palinsesto (settimana e fine settimana diversi; le fasce "On Air" sono solo musica).

### 0.16.0: Radio Monte Carlo
- palinsesti.json: Radio Monte Carlo (solo la diretta, `match` "unitedradio.it/rmc.", "radiomontecarlo.net/rmc.";
  le web radio rmcweb… mandano i titoli), settimana tipo controllata sul sito il 5 dicembre 2026. Campo nuovo
  `cover` per programma: foto dal sito, usata al posto della copertina del podcast (`Show.PresetCover` → `Cover`).
- TrackInfo: il formato Mediaset a 11 o più campi ("Titolo~Artista~~anno~ISRC~durata~inizio~fine~stazione~secondi~
  codice", web radio RMC e 105) ha prima il titolo; quello a 9 campi (105, R101, Virgin, Subasio) prima l'artista.

### 0.15.0: SomaFM, Xiph e sito della stazione
- `StationDirectories` (Core): `SomaFmFromJson` (somafm.com/channels.json; playlist di qualità più alta, MP3 a parità),
  `XiphFromXml` (dir.xiph.org/yp.xml, solo le voci con `listen_url`, senza doppioni), `Search` locale per nome
  (nome, descrizione, genere) o per genere. In Cerca stazioni il menu Fonte; SomaFM resta in memoria per la sessione,
  Xiph in `xiph-stazioni.xml` per un giorno (sul Mac nella cartella Caches).
- `Homepage.Clean` (niente indirizzi generici dei server: shoutcast.com, icecast.org…), campo `homepage` delle
  stazioni (Radio Browser e SomaFM lo danno; si salva aggiungendo). "Apri il sito di …": salvato → Radio Browser
  `byurl` → intestazione `icy-url` → ricerca sul web; quello trovato si salva nella stazione.

### 0.14.0: sincronizzazione delle stazioni
- `BookmarksSync` (Core, stessa logica di `src/RTBookmarksSync.m`): unione a tre vie fra l'elenco di qui, quello su
  GitHub e l'ultimo sincronizzato (`bookmarks-sincronizzato.json`). Stazione = gruppo + nome; aggiunte di tutti,
  eliminazioni ovunque (salvo modifica altrove), modifica in tutti e due = vince la più recente (data del file contro
  `updated_at` del Gist); ordine da chi l'ha cambiato, con gli elementi nuovi dopo il loro precedente. Prima volta
  (senza base): unione senza doppioni di indirizzo. Gli `image` con un percorso locale non vanno su GitHub e si
  rimettono dopo l'unione.
- `StationSync` (app): Gist segreto `radiotray-bookmarks.json` (si cerca fra i Gist dell'utente, altrimenti si crea),
  chiave cifrata con DPAPI (`syncToken`), sincronizzazione 15 secondi dopo l'avvio, ogni 5 minuti e 3 secondi dopo
  ogni modifica del file. Copia `bookmarks-prima-della-sincronizzazione.json` alla prima unione che cambia l'elenco.

### 0.13.0: programmi seguiti
- Chiave comune con il Mac `Shows.FollowKey` = "gruppo\tstazione\tnome" (gruppo vuoto per i palinsesti già pronti,
  stazione = nome della radio); impostazioni `followedShows` e `showAlertMinutes` (predefinito 5), nel backup come
  `followed-shows` e `show-alert-minutes`.
- `Shows.Today` (sottomenu "Palinsesto di oggi"), `Shows.DueAlerts` (inizio entro l'anticipo o da meno di un minuto;
  gli avvisi già dati si ricordano con chiave + ora di inizio), `Shows.DescribeAlert`. Controllo ogni 15 secondi con
  la radiosveglia; la stazione da accendere è quella del palinsesto personale o la prima dell'elenco con lo stream di
  quella radio. I programmi che arrivano dal servizio della radio (Rai) non si possono ancora seguire.

### 0.8.0: Radio Italia e Rai
- `OnAirPoller.StartFor(url)` sceglie il servizio: GEDI e Radio Italia ogni 20 secondi (brano; per Radio Italia
  `https://www.radioitalia.it/onAir`, JSON con `title`, `artist`, `program`; i titoli tutti maiuscoli diventano normali),
  Rai ogni 2 minuti (palinsesto del giorno, in ora italiana, `raiplaysound.it/palinsesto/app/<canale>/<gg-mm-aaaa>.json`,
  canale da `icestreaming.rai.it/N.mp3` o dal `cont=` di mediapolis, come `src/RTOnAir.m`). Il programma Rai si mostra
  come quello del palinsesto già pronto (dopo quello personale e quello di palinsesti.json).

### 0.7.1: copertine dei programmi
- Per il palinsesto già pronto, la copertina del programma è quella del suo podcast (iTunes Search API, `media=podcast`):
  editore dal campo `podcasts` della radio ("Radio 24"), nome del podcast dal campo `podcast` del programma o dal nome
  senza "(replica)"; `"podcast": "-"` per GR e repliche notturne. Si accetta solo un risultato con nome ed editore
  uguali (a parte maiuscole, accenti e punteggiatura). Cache come le copertine dei brani. Stesso codice sul Mac
  (`RTArtwork artworkForShow:`).

## Limiti noti

- Il codice Windows non si può provare qui né sul Mac: la prova vera è sul PC d'ufficio, come per
  l'iMac.
- Ogg/Opus: decodifica da valutare (NAudio non la ha di serie).
- Senza un certificato di firma (costa), Windows SmartScreen mostrerà un avviso al primo avvio
  ("Ulteriori informazioni" → "Esegui comunque"), se la politica dell'ufficio lo permette.
