# RadioTray per Fire TV

Il sito di RadioTray a tutto schermo, in modalità TV, con un lettore Android vero: la radio continua anche dalla Home.
Fire OS 7 o successivo; provata su Fire TV Stick AFTSSS.

- **Telecomando**: frecce e OK; ⏯ pausa; ⏪ ⏩ radio precedente e successiva, o salto nelle puntate; Indietro.
- **Pagine**: l'app contiene una copia del sito e, quando si apre (al massimo una volta all'ora), scarica le pagine nuove.
  Si usano dalla prima pagina aperta dopo. Le novità del sito non richiedono quindi di reinstallare l'app.
- **Dati** (palinsesti, cataloghi): sempre dal sito.

## Com'è fatta

- `MainActivity`: la parte web, i tasti e il collegamento con il lettore.
- `PlayerService`: il lettore (Media3), in un servizio.
- `Pagine`: copia interna e aggiornamento delle pagine. `pages.yml` pubblica `pagine.txt`, con le impronte SHA-256.
- `assets/lettore.js`: aggiunto in fondo a `tv.js`, passa i comandi di `<audio>` al lettore. Usa questi nomi delle pagine:
  `player`, `radios`, `byId`, `audioUrl`, `stepRadio`, `seekBy`, `updatePlayer`, `updatePlayerInfo`, `renderAll` e gli
  id del lettore. **Se cambiano nel sito, l'app già installata smette di comandare l'audio.**

## Compilare

Servono Java 17 e gli strumenti Android (piattaforma 34). Versione di prova:

```bash
./gradlew testReleaseUnitTest assembleDebug
```

## Chiave di firma

Senza chiave, GitHub prova e compila l'app ma non prepara un APK installabile. La chiave **non va mai nel repository**.

1. Sul Mac, una volta sola: `./crea-chiave.sh`. Crea `~/.radiotray-firetv/firetv.jks` e `password.txt`: vanno conservati,
   perché senza la stessa chiave l'app si aggiorna solo disinstallandola, e si perdono i dati salvati.
2. Copia la chiave negli appunti: `base64 -i ~/.radiotray-firetv/firetv.jks | pbcopy`
3. Su GitHub, Settings → Secrets and variables → Actions → New repository secret: nome `FIRETV_CHIAVE_BASE64`.
4. Copia la password, `pbcopy < ~/.radiotray-firetv/password.txt`, nel secret `FIRETV_PASSWORD`.

L'APK firmato si trova tra gli artifact del workflow "firetv" (rami) o nella release "firetv" (`main`).

## Installare

```bash
adb connect INDIRIZZO:5555
adb install -r RadioTray-FireTV.apk
```

La prima volta va tolto il prototipo 0.1, che ha un'altra firma: `adb uninstall it.paselsoft.radiotray.tv`.
