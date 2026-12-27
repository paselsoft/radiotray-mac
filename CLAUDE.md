# RadioTray: istruzioni per Claude

Il repository è **pubblico**: qui e negli altri file non vanno mai chiavi, token o dati personali.

## Regole di lavoro

- Rispondi sempre in italiano, dando del tu e in modo conciso. Per le funzioni grandi, prima un breve piano.
- Lavora sul ramo `claude/youthful-wozniak-48oyeu`, salvo indicazione diversa dell'utente.
- **Mai push su `main` senza che l'utente scriva "pubblica".**
- Pochi messaggi di attesa; controlla la compilazione in CI una volta sola, a fine lavoro.
- Il piano è in `docs/PIANO-MIGLIORAMENTI.md`: i punti sono numerati, e si spuntano dopo la pubblicazione.

## Che cosa vuol dire "pubblica"

**App (Mac, Windows e Linux)**
1. Aggiorna `VERSION` nel `Makefile`, `<Version>` in `windows/RadioTray/RadioTray.csproj` e `linux/RadioTray/RadioTray.csproj` (se sono cambiate) e `docs/NOTE-VERSIONE.md`.
2. Porta il codice su `main` (`git push origin HEAD:main`).
3. Avvia la release:
   `gh api -X POST repos/paselsoft/radiotray-mac/actions/workflows/build.yml/dispatches -f ref=main -f 'inputs[versione]=X.Y.Z'`
4. Verifica con `gh api repos/paselsoft/radiotray-mac/releases/latest`, poi spunta il punto nel piano.

**Solo sito**: `git push origin HEAD:main` avvia il workflow "sito". Poi verifica il file online. Stato:
`gh api "repos/paselsoft/radiotray-mac/actions/runs?head_sha=$sha" --jq '[.workflow_runs[]|select(.name=="sito")][0]|"\(.status) \(.conclusion)"'`

Nelle sessioni cloud funziona solo `gh api` (REST): `gh pr`, `gh run` e gli altri comandi GraphQL sono rifiutati.

## Le parti del progetto

- **App Mac** (`src/`, `mac/`, `tests/`): Objective-C, macOS 10.13, x86_64. Si compila solo in CI (`build.yml`).
- **App Windows** (`windows/`): C# WinForms, .NET Framework 4.8. Usa il proxy di sistema, senza aggirarlo.
- **App Linux** (`linux/`): C#, .NET 10, Avalonia e mpv, per XFCE; usa `windows/RadioTray.Core` e alcuni file di `windows/RadioTray` (elenco nel
  `.csproj`): le modifiche a quelli valgono per entrambe. Pacchetti e prove in `linux/pacchetti/`; esce insieme alle altre app.
- **Palinsesti** (`palinsesti/`): dopo una modifica rigenera con `genera.py`; la CI esegue `genera.py --check`.
  `controlla.py` confronta ogni lunedì i siti delle radio e apre una segnalazione se qualcosa è cambiato.
- **Sito** (`sito/`): https://paselsoft.github.io/radiotray-mac/ con palinsesti (radice), `/podcast/`, `/serie/`,
  `/film/`, `/oggi/` e `/stato/`.
- **App per Fire TV** (`firetv/`): Android, Java, Media3; mostra le pagine del sito e le aggiorna da sola. `lettore.js` usa
  funzioni e id delle pagine: prima di rinominarli nel sito leggi `firetv/LEGGIMI.md`. La chiave di firma sta fuori dal repository.
- **Ponte** (`ponte-titoli/worker.js`): Worker Cloudflare "radiotray-titoli" per i titoli dei brani; al minuto 23 di
  ogni ora avvia anche il workflow "sito". Istruzioni in `ponte-titoli/LEGGIMI.md`.

## Prove

```bash
dotnet run --project windows/RadioTray.Tests -c Release -- resources/bookmarks.json resources/stazioni-italiane.json resources/palinsesti.json
timeout 300 dotnet build windows/RadioTray/RadioTray.csproj -c Release
python3 palinsesti/genera.py --check
```

I test del Mac (`make test`) girano in CI. `make window` disegna la finestra In riproduzione in vari stati e prova i clic: le
immagini sono nell'artefatto "finestra" di `build.yml`, da guardare dopo ogni modifica alla grafica. Per Windows lo stesso fa
`windows/RadioTray.WindowTests` (artefatto "finestra-windows") e per Linux `linux/Prove` (artefatto "finestra-linux"). La radio
d'epoca è disegnata tre volte, in `src/RTRadioView.m`, `windows/RadioTray/RadioView.cs` e `linux/RadioTray/RadioView.cs`, con gli stessi
colori (`RTRadioDial`, `RadioDial`): le modifiche vanno fatte in tutte e tre.

## Workflow

- `build.yml`: un push su un ramo di sviluppo aggiorna la release "anteprima". Le modifiche solo a `sito/`,
  `ponte-titoli/`, `docs/`, `firetv/` o ai file `.md` non avviano la compilazione.
- `firetv.yml`: prova e compila l'app per Fire TV; su `main`, con la chiave nei secret, aggiorna la release "firetv".
- `pages.yml` ("sito"): push su `main` che toccano il sito, ogni ora e a mano. I cataloghi di serie e film si rifanno
  a ogni push o quando hanno più di 20 ore (`sito/serie/recente.py`).
- `palinsesti-controllo.yml`: ogni lunedì.

## Modalità TV del sito

`sito/tv.js` (caricato prima degli altri script) e il fondo di `sito/style.css` (`html.tv`): si attiva da sola con Silk
sulla Fire TV, altrove con `?tv=1` (`?tv=0` la spegne). Con `window.RADIOTRAY_TV` le frecce restano al telecomando:
le nuove scorciatoie da tastiera non devono usarle. Una pagina nuova deve caricare `tv.js`.

## Grafica del sito

La "scala parlante" delle vecchie radio: colori (`--glass`, `--ink`, `--needle`) e carattere condensato (`--narrow`) sono in
`sito/style.css`. Il color paglia è solo della scala e di quello che stai ascoltando, il rosso solo di "adesso" (anche il
punto a cui sei in una puntata). Niente riquadri: righe sottili tra le voci, riga spessa sopra i titoli delle sezioni.
Oggi usa `body.giornata`, Palinsesti `body.palinsesti`; `serie.css` vale anche per i Film.

## Dati del sito

- Tutto è nel `localStorage`: prefissi `pc-` (podcast), `tv-` (serie), `fm-` (film), `bak-` (copie), `st-` (stato).
- `gh-token` resta solo nel browser. Le copie di sicurezza escludono `gh-token`, `modalita-tv`, `tv-set:*`, `bak-*` e `st-*`: ogni
  nuova chiave riservata o temporanea va esclusa allo stesso modo.
- La sincronizzazione passa da un Gist segreto: `radiotray-bookmarks.json`, `-brani`, `-podcast`, `-serie`,
  `-serie-preferiti`, `-film`, più `radiotray-copia-<deviceId>.json` per ogni browser.
- `GH_DISPATCH_TOKEN` è un secret di Cloudflare e può solo avviare i workflow.
