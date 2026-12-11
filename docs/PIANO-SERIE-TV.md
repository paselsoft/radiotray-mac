# Piano: sito delle serie TV italiane di RaiPlay

Stato: **tutte e quattro le fasi fatte** (sito: catalogo, segui e visti, avvisi; app: menu 📺 Serie TV dalla 1.42; 10 dicembre 2026).
Pagina di partenza: <https://www.raiplay.it/serieitaliane>

## In breve

Si può fare un sito "gemello" di quello dei podcast, ma con **una differenza importante**: i video non si possono
guardare dentro il nostro sito. RaiPlay chiede l'accesso con il proprio account per quasi tutte le serie e i video
si vedono solo dall'Italia. Il nostro sito quindi farebbe da **guida e da diario**: cosa c'è, cosa è uscito di nuovo,
quali episodi hai già visto e qual è il prossimo; il pulsante "Guarda" apre l'episodio su RaiPlay.

## Cosa ho verificato (dicembre 2026)

| Cosa | Risultato |
|---|---|
| Elenco delle serie | `https://www.raiplay.it/tipologia/serieitaliane/index.json`: la stessa pagina del sito in JSON, 29 fasce ("Da non perdere", "Top 10 serie italiane", …), **165 serie** diverse |
| Scheda di una serie | `https://www.raiplay.it/programmi/<nome>.json` (per esempio `marefuori.json`): titolo, anno, descrizione, immagini, blocchi "Episodi", "Highlights", "Extra" con una voce per stagione |
| Episodi di una stagione | `…/ContentSet-<id>.json`: per ogni episodio titolo, stagione, numero, durata ("01:09:02"), data di pubblicazione, immagini, sottotitoli (.srt), indirizzo della pagina su RaiPlay |
| Lettura dal browser | permessa (`Access-Control-Allow-Origin: *`): il sito può leggere i JSON direttamente, come fa con Apple Podcasts e Spreaker |
| Accesso | negli episodi `login_required: true` (per esempio Mare fuori): serve l'account RaiPlay |
| Diritti | `geoprotection: "Fuori dall'Italia"`; per le serie provate niente DRM, ma il video passa dal relinker Rai, che fuori dall'Italia risponde "Access Denied" |
| Scadenza degli episodi | nella pagina c'è solo un segnaposto ("availability"): la data di fine disponibilità non è nel JSON |

## Cosa farebbe il sito (`sito/serie/`)

Stessa grafica, stessi colori e stessa sincronizzazione del sito dei palinsesti e di quello dei podcast.

1. **Catalogo**: tutte le serie italiane di RaiPlay con locandina, anno, genere e numero di stagioni; filtri per
   genere e ricerca per titolo o attore. Le fasce di RaiPlay ("Top 10", "Da non perdere") in cima.
2. **Scheda della serie**: descrizione, cast, stagioni con l'elenco degli episodi (titolo, durata, data), e per ogni
   episodio i pulsanti **▶ Guarda su RaiPlay** (apre la pagina dell'episodio, dove si guarda con il proprio account) e
   **✓ Visto**.
3. **Le mie serie**: le serie che segui (pulsante "+ Segui"), ognuna con il **prossimo episodio da vedere**
   ("S6 E3 – titolo") e quanti ne mancano alla fine della stagione.
4. **Nuovi episodi**: gli episodi usciti negli ultimi giorni delle serie che segui, con "● nuovo"; volendo, una
   notifica del browser quando ne esce uno (come gli avvisi dei programmi sul sito dei palinsesti).
5. **Sincronizzazione**: serie seguite ed episodi visti nello stesso Gist segreto delle stazioni e dei podcast
   (nuovo file `radiotray-serie.json`), con la stessa chiave di GitHub: si ritrovano sul Mac, sul PC d'ufficio e
   sul telefono.
6. **Traduzione e note**: non servono (contenuti già in italiano).

### Cosa non può fare

- **Guardare i video nella pagina**: servono l'account RaiPlay e una connessione dall'Italia, e i video vanno visti
  su RaiPlay (lo dicono anche le sue condizioni d'uso). Non si prova a scaricarli né a ritrasmetterli.
- **Riprendi da dove eri**: il punto in cui ti sei fermato lo ricorda RaiPlay nel tuo account; il nostro sito sa solo
  quali episodi hai segnato come visti.
- **Scadenze** ("disponibile fino al…"): RaiPlay non le mette nel JSON; si potrebbe solo segnalare quando un episodio
  sparisce dal catalogo.

## Come sarebbe fatto

- **Dati preparati da GitHub**: un programma `sito/serie/catalogo.py` nel workflow delle pagine (una volta al giorno,
  alle 6) legge l'elenco, le 165 schede e le stagioni (qualche centinaio di richieste, con una pausa tra l'una e
  l'altra per non pesare su RaiPlay) e scrive `serie/catalogo.json`: per serie titolo, anno, generi, immagine, e
  l'elenco compatto degli episodi (id, stagione, numero, titolo, durata, data, pagina RaiPlay).
  Così il sito si apre subito, anche dal telefono.
- **Aggiornamento veloce dal browser**: aprendo la scheda di una serie seguita, il sito rilegge direttamente da RaiPlay
  la stagione in corso (lettura permessa), così un episodio uscito stasera compare senza aspettare il giorno dopo.
- **Stato condiviso** (`radiotray-serie.json` nel Gist): `{follow: {serie: quando}, seen: {episodio: quando},
  followAt}`; unione come per i podcast (visti sommati, seguite: vince la modifica più recente).
- Immagini prese da RaiPlay (`https://www.raiplay.it` + percorso dell'immagine), senza copiarle.

## Fasi proposte

1. **Fase 1 – catalogo e schede** (sito): `catalogo.py` nel workflow, pagine Catalogo e Scheda con "Guarda su
   RaiPlay". Prova: trovare Mare fuori, aprire la S6 E1 su RaiPlay.
2. **Fase 2 – le mie serie e visti**: "+ Segui", "✓ Visto", prossimo episodio, nuovi episodi, sincronizzazione nel Gist.
3. **Fase 3 – avvisi**: notifica del browser per i nuovi episodi delle serie seguite.
4. **Fase 4 (facoltativa) – nell'app**: nel menu di RadioTray una voce "📺 Serie TV" con i nuovi episodi delle serie
   seguite; un clic apre l'episodio su RaiPlay nel browser (l'app non riproduce video).

Ogni fase si pubblica da sola (per il sito basta il push su main).

## Da decidere prima di partire

- Solo **Serie italiane** o anche le altre sezioni di RaiPlay (Film, Serie straniere, Documentari)? Il meccanismo è
  lo stesso: cambia solo l'elenco di partenza.
- Il nome e il posto del sito: `…/radiotray-mac/serie/`, con il collegamento dagli altri due siti come "📺 Serie TV".
- Se aggiungere anche i **sottotitoli** (RaiPlay li pubblica in .srt: si potrebbero leggere nella scheda
  dell'episodio, per esempio per cercare una frase).

## Dopo le quattro fasi

- **Filtro per anno** (sito): il catalogo segna per ogni stagione gli anni in cui i suoi episodi sono stati pubblicati
  su RaiPlay (dall'indirizzo degli episodi, `/video/2026/02/…`); nelle schede Serie italiane e Programmi il menu
  "Anno" (in onda quest'anno, un anno, prima del 2015), combinabile con il genere; nella scheda la stagione di quell'anno
  e "Solo le stagioni del …". Il catalogo legge circa 2.200 stagioni ogni notte (circa 3 minuti).
- **Preferiti** (sito): ☆/★ sulle locandine e "☆ Preferita" nella scheda; "★ Solo preferiti" in Serie italiane,
  Programmi e Cerca (insieme a genere e anno); fascia "★ I tuoi preferiti" in cima. Sincronizzati in un file a parte
  del Gist (`radiotray-serie-preferiti.json`), così le app, che riscrivono il file delle serie, non li toccano.
- **Ordinamento** (sito): "come RaiPlay" (le fasce), "usciti di recente" (mese dell'episodio più recente, campo `last`
  del catalogo), "dalla A alla Z", "più stagioni"; si combina con genere, anno e preferiti.
- **Pagina "Oggi"** (`sito/oggi/`): i programmi ★ delle radio di oggi e cosa va in onda adesso, i podcast da riprendere,
  in coda e le nuove puntate, i nuovi episodi e il prossimo da vedere delle serie seguite; legge i dati degli altri siti
  e quello che hanno salvato nel browser.
