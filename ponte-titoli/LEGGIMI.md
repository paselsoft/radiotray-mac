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
