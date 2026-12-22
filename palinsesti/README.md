# Palinsesti già pronti

Le radio che non mandano né il titolo del brano né il nome del programma (Radio 24, la diretta di Radio Monte Carlo,
Radio 105) e quelle che lo mandano solo a volte (Radio Italia) hanno qui il loro palinsesto della settimana tipo.
RadioTray lo usa per mostrare il programma in onda con i conduttori e la foto, "A seguire", il "Palinsesto di oggi" e
per gli avvisi dei programmi seguiti.

| Radio | File | Tabella |
|---|---|---|
| Radio 24 | [radio24.json](radio24.json) | [radio24.md](radio24.md) |
| Radio Monte Carlo | [radio-monte-carlo.json](radio-monte-carlo.json) | [radio-monte-carlo.md](radio-monte-carlo.md) |
| Radio Italia | [radio-italia.json](radio-italia.json) | [radio-italia.md](radio-italia.md) |
| Radio 105 | [radio-105.json](radio-105.json) | [radio-105.md](radio-105.md) |
| R101 | [r101.json](r101.json) | [r101.md](r101.md) |
| Virgin Radio | [virgin-radio.json](virgin-radio.json) | [virgin-radio.md](virgin-radio.md) |
| RTL 102.5 | [rtl-1025.json](rtl-1025.json) | [rtl-1025.md](rtl-1025.md) |
| Radiofreccia | [radiofreccia.json](radiofreccia.json) | [radiofreccia.md](radiofreccia.md) |
| Radio Deejay | [radio-deejay.json](radio-deejay.json) | [radio-deejay.md](radio-deejay.md) |
| Radio Capital | [radio-capital.json](radio-capital.json) | [radio-capital.md](radio-capital.md) |
| Radio Kiss Kiss | [radio-kiss-kiss.json](radio-kiss-kiss.json) | [radio-kiss-kiss.md](radio-kiss-kiss.md) |
| Radio Subasio | [radio-subasio.json](radio-subasio.json) | [radio-subasio.md](radio-subasio.md) |
| RDS 100% Grandi Successi | [rds.json](rds.json) | [rds.md](rds.md) |

L'elenco delle stazioni italiane, con quelle che hanno già il palinsesto spuntate, è in [STAZIONI.md](STAZIONI.md).

## Come si aggiorna

1. Si modifica il file `.json` della radio (anche dal sito di GitHub, con la matita). Formato di ogni programma:
   `{"name": "La Zanzara", "host": "Giuseppe Cruciani", "days": 31, "slots": "18:30-21:00"}`
   - `days`: lunedì = 1, martedì = 2, mercoledì = 4, giovedì = 8, venerdì = 16, sabato = 32, domenica = 64, si
     sommano (dal lunedì al venerdì = 31, sabato e domenica = 96, tutti i giorni = 127);
   - `slots`: una o più fasce "HH:MM-HH:MM" separate da virgole; "22:00-01:00" passa la mezzanotte, "23:00-24:00"
     finisce a mezzanotte;
   - per la radio, facoltativo: `stream`, l'indirizzo https della diretta (per il pulsante Ascolta del sito);
   - per la radio, facoltativo: `fm`, le frequenze FM per provincia ("RM") e per città ("RM-città"), la prima è la
     principale, con `fm_source` (la pagina da cui vengono);
   - facoltativi: `cover` (foto del programma, indirizzo https), `podcast` (nome del podcast per la copertina, "-"
     se non c'è).
2. Si esegue `python3 palinsesti/genera.py`: controlla orari e sovrapposizioni, rigenera le tabelle `.md` e il file
   unico `resources/palinsesti.json`. La compilazione su GitHub ripete il controllo (`--check`).
3. Una volta su `main`, le app già installate ricevono il palinsesto aggiornato entro un giorno, senza nuova versione:
   lo scaricano da GitHub (se GitHub non risponde usano quello che hanno dentro).

Una radio nuova è un file nuovo con `name`, `match` (una parte dell'indirizzo dello stream, almeno 4 caratteri,
minuscola; con `$` alla fine vale solo se l'indirizzo finisce così, per esempio `shoutcast.com/rtl-1025$`), `source`, `updated`, `note`, `shows`, e una riga in questa tabella.

## Fonti

Ogni palinsesto è ricavato dalla pagina ufficiale della radio (campo `source`), con la data del controllo. Nella
cartella [fonti](fonti) ci sono i documenti di partenza (per esempio quelli preparati con manus.ai), da controllare
sempre sul sito: per Radio Italia, per esempio, riportava per tutta la settimana il palinsesto del fine settimana.

## Controllo automatico

Ogni lunedì mattina il workflow `controllo palinsesti` (`.github/workflows/palinsesti-controllo.yml`) esegue
`controlla.py`: rilegge le pagine dei palinsesti dei siti delle radio e le confronta con quelle della settimana prima.
Se un programma del file non compare più sul sito, o se gli orari del sito sono cambiati, apre una segnalazione
(issue) "Palinsesti da controllare" con il riepilogo; GitHub la manda anche per email. I palinsesti non si cambiano da
soli: si aggiornano i file `.json` indicati (per esempio chiedendo a Claude). Le pagine che si caricano solo nel
browser (Radio 24, Radio Italia, Radio Capital) non si possono leggere così: per quelle si segnala solo se il sito
smette di rispondere. Si può avviare anche a mano, da Actions ▸ controllo palinsesti ▸ Run workflow.
