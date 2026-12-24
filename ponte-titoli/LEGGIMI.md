# Ponte dei titoli

Il sito dei palinsesti (GitHub Pages) mostra titolo e cantante del brano in onda. Per RDS e Radio Subasio li legge
direttamente; per Radio Monte Carlo, Virgin Radio, Radio 105, R101, Radio Italia, Deejay, Capital e m2o il browser non
può (i server di quelle radio non lo permettono), quindi li legge questo piccolo programma su Cloudflare Workers
(piano gratuito: 100.000 richieste al giorno).

- `worker.js`: il codice da incollare nell'editor di Cloudflare (Workers & Pages ▸ il worker ▸ Edit code ▸ Deploy).
- Nome del worker: `radiotray-titoli`, indirizzo `https://radiotray-titoli.paselsoft.workers.dev/?radio=rmc`.
- Legge solo le fonti scritte nel codice (non è un proxy aperto) e tiene ogni risposta 15 secondi in cache.
- Se il ponte non risponde il sito funziona lo stesso, solo senza titoli per quelle radio.

## Traduzione (sito dei podcast)

`POST /translate` con `{"text": "…"}` traduce dall'inglese all'italiano con il modello gratuito di Cloudflare
(Workers AI, `@cf/meta/m2m100-1.2b`, paragrafo per paragrafo, al massimo 6000 caratteri). Serve il collegamento
**Workers AI** nelle impostazioni del worker (Settings ▸ Bindings ▸ Add ▸ Workers AI, nome della variabile `AI`).

## Aggiornamento orario del sito

GitHub esegue l'aggiornamento orario del sito (guida TV, palinsesti Rai, puntate dei podcast) solo ogni 4-8 ore. Il
ponte lo avvia ogni ora con il suo orologio, che è puntuale (funzione `scheduled` in `worker.js`). Si attiva una volta:

1. **Chiave di GitHub che può solo avviare i lavori** (non quella dei siti): su GitHub ▸ Settings ▸ Developer settings ▸
   Personal access tokens ▸ **Fine-grained tokens** ▸ Generate new token. Nome "RadioTray ponte", scadenza a scelta
   (anche nessuna), Repository access: **Only select repositories** ▸ `paselsoft/radiotray-mac`, Permissions ▸
   Repository permissions ▸ **Actions: Read and write** (il resto lasciato com'è). Generate token e copiarla.
2. Su Cloudflare, nel worker `radiotray-titoli`: **Settings ▸ Variables and Secrets ▸ Add**, tipo **Secret**, nome
   `GH_DISPATCH_TOKEN`, valore la chiave. Deploy.
3. **Settings ▸ Triggers ▸ Cron Triggers ▸ Add**: `23 * * * *` (ogni ora ai 23 minuti). Salva.
4. **Edit code**: incollare il nuovo `worker.js` e Deploy.

Per provarlo: nel worker ▸ Settings ▸ Triggers il cron ha "Trigger" o, dopo un'ora, su GitHub ▸ Actions ▸ "sito" compaiono
esecuzioni "workflow_dispatch". Nei log del worker si legge "aggiornamento del sito: avviato" (o l'errore).
