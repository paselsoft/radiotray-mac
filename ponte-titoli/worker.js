// Ponte dei titoli per il sito dei palinsesti di RadioTray (https://paselsoft.github.io/radiotray-mac/).
// Gira su Cloudflare Workers (piano gratuito). Il browser non può leggere i titoli di alcune radio (i loro server non
// lo permettono): il ponte li legge al suo posto e li rende al sito.
//
//   GET https://<nome>.<account>.workers.dev/?radio=rmc  →  {"radio": "rmc", "track": {"title", "artist", "cover"} | null}
//
// Legge solo le fonti scritte qui sotto (non è un proxy aperto) e tiene ogni risposta 15 secondi in cache.

const ICY = {
  rmc: "https://icy.unitedradio.it/RMC.aac",
  virgin: "https://icy.unitedradio.it/Virgin.aac",
  "105": "https://icy.unitedradio.it/Radio105.aac",
  r101: "https://icecast.unitedradio.it/r101",
};
const STATION_NAMES = /^(radio monte carlo|virgin radio|radio 105|r101.*)$/i;
const GEDI = {
  deejay: "https://www.deejay.it/api/pub/v2/all/gdwc-audio-player/onair?format=json",
  capital: "https://www.capital.it/api/pub/v2/all/gdwc-audio-player/onair?format=json",
  m2o: "https://www.m2o.it/api/pub/v2/all/gdwc-audio-player/onair?format=json",
};
const RADIO_ITALIA = "https://www.radioitalia.it/onAir";
const UA = "RadioTray-Ponte (https://github.com/paselsoft/radiotray-mac)";

// Traduzione (sito dei podcast): POST /translate {"text": "…"} → {"text": "… in italiano"}, con il modello di traduzione
// gratuito di Cloudflare (Workers AI: nelle impostazioni del worker serve il collegamento "Workers AI" chiamato AI).
const MAX_TRANSLATE = 6000;
async function translate(request, env) {
  const cors = { "Access-Control-Allow-Origin": "*", "Access-Control-Allow-Methods": "POST, OPTIONS",
                 "Access-Control-Allow-Headers": "Content-Type", "Content-Type": "application/json; charset=utf-8" };
  if (request.method === "OPTIONS") return new Response(null, { headers: cors });
  if (!env.AI) return new Response(JSON.stringify({ error: "manca il collegamento Workers AI (AI)" }), { status: 501, headers: cors });
  let text = "";
  try { text = String((await request.json()).text || ""); } catch (e) { /* niente */ }
  if (!text.trim() || text.length > MAX_TRANSLATE) return new Response(JSON.stringify({ error: "testo vuoto o troppo lungo" }), { status: 400, headers: cors });
  // riga per riga (il modello lavora meglio su testi brevi), 8 alla volta. Le righe vuote e quelle di una o due parole
  // (nomi di app, link) restano come sono; al massimo 40 righe tradotte per richiesta
  const lines = text.split("\n"), out = lines.slice();
  const todo = lines.map((l, i) => i).filter(i => /[A-Za-z]{2}/.test(lines[i]) && lines[i].trim().split(/\s+/).length >= 3).slice(0, 40);
  let next = 0;
  async function worker() {
    while (next < todo.length) {
      const i = todo[next++];
      try {
        const r = await env.AI.run("@cf/meta/m2m100-1.2b", { text: lines[i], source_lang: "english", target_lang: "italian" });
        if (r && r.translated_text) out[i] = r.translated_text;
      } catch (e) { /* resta l'originale */ }
    }
  }
  await Promise.all(Array.from({ length: 8 }, worker));
  return new Response(JSON.stringify({ text: out.join("\n") }), { headers: cors });
}

// Aggiornamento del sito ogni ora: GitHub esegue il suo orario solo ogni 4-8 ore, il cron di Cloudflare è puntuale.
// Serve un "Cron Trigger" (Settings ▸ Triggers, per esempio "23 * * * *") e il segreto GH_DISPATCH_TOKEN: una chiave
// di GitHub che può solo avviare i lavori (Actions: Read and write) del repository paselsoft/radiotray-mac.
async function updateSite(env) {
  if (!env.GH_DISPATCH_TOKEN) return "manca il segreto GH_DISPATCH_TOKEN";
  const res = await fetch("https://api.github.com/repos/paselsoft/radiotray-mac/actions/workflows/pages.yml/dispatches", {
    method: "POST",
    headers: { Authorization: "Bearer " + env.GH_DISPATCH_TOKEN, Accept: "application/vnd.github+json",
               "User-Agent": "radiotray-titoli", "Content-Type": "application/json" },
    body: JSON.stringify({ ref: "main" }),
  });
  return res.status === 204 ? "avviato" : "GitHub ha risposto " + res.status + ": " + (await res.text()).slice(0, 200);
}

export default {
  async scheduled(event, env, ctx) {
    ctx.waitUntil(updateSite(env).then(r => console.log("aggiornamento del sito: " + r)));
  },
  async fetch(request, env, ctx) {
    if (new URL(request.url).pathname === "/translate") return translate(request, env);
    const cors = { "Access-Control-Allow-Origin": "*", "Content-Type": "application/json; charset=utf-8" };
    const radio = new URL(request.url).searchParams.get("radio") || "";
    if (!(radio in ICY || radio in GEDI || radio === "radioitalia")) {
      return new Response(JSON.stringify({ error: "radio sconosciuta", radios: [...Object.keys(ICY), ...Object.keys(GEDI), "radioitalia"] }),
                          { status: 404, headers: cors });
    }
    const cache = caches.default;
    const key = new Request("https://ponte.cache/" + radio);
    const hit = await cache.match(key);
    if (hit) return new Response(hit.body, { headers: { ...cors, "Cache-Control": "public, max-age=15" } });
    let track = null;
    try { track = await lookup(radio); } catch (e) { /* fonte non raggiungibile: nessun titolo */ }
    const body = JSON.stringify({ radio, track });
    ctx.waitUntil(cache.put(key, new Response(body, { headers: { "Cache-Control": "public, max-age=15" } })));
    return new Response(body, { headers: { ...cors, "Cache-Control": "public, max-age=15" } });
  },
};

export async function lookup(radio) {
  if (radio in ICY) return fromMediaset(await icyTitle(ICY[radio]));
  if (radio in GEDI) return fromGedi(await (await fetch(GEDI[radio], { headers: { "User-Agent": UA } })).json());
  if (radio === "radioitalia") return fromRadioItalia(await (await fetch(RADIO_ITALIA, { headers: { "User-Agent": UA } })).json());
  return null;
}

// il primo StreamTitle dello stream: si leggono solo i primi byte, poi si chiude
async function icyTitle(url) {
  const res = await fetch(url, { headers: { "Icy-MetaData": "1", "User-Agent": UA } });
  const metaint = Number(res.headers.get("icy-metaint")) || 0;
  if (!metaint || !res.body) return null;
  const reader = res.body.getReader();
  const need = metaint + 1 + 255 * 16;
  const buf = new Uint8Array(need);
  let have = 0;
  try {
    while (have < need) {
      const { value, done } = await reader.read();
      if (done) break;
      const n = Math.min(value.length, need - have);
      buf.set(value.subarray(0, n), have);
      have += n;
      if (have > metaint) {
        const len = buf[metaint] * 16;
        if (have >= metaint + 1 + len) {
          const meta = decode(buf.subarray(metaint + 1, metaint + 1 + len));
          const m = /StreamTitle='(.*?)';/s.exec(meta);
          return m ? m[1] : null;
        }
      }
    }
  } finally {
    reader.cancel().catch(() => {});
  }
  return null;
}

function decode(bytes) {
  try { return new TextDecoder("utf-8", { fatal: true, ignoreBOM: false }).decode(bytes); } catch (e) { return new TextDecoder("latin1").decode(bytes); }
}

// radio Mediaset: "ARTISTA~TITOLO~ALBUM~ANNO~ISRC~DURATA~inizio~fine~STAZIONE"; a volte "~ARTISTA - TITOLO~…";
// senza brano solo il nome della radio
export function fromMediaset(raw) {
  if (!raw) return null;
  const f = raw.split("~");
  let artist = (f[0] || "").trim(), title = (f[1] || "").trim();
  if (f.length < 2) {
    const i = raw.indexOf(" - ");
    if (i <= 0) return null;
    artist = raw.slice(0, i).trim(); title = raw.slice(i + 3).trim();
  } else if (!artist && title.includes(" - ")) {
    const i = title.indexOf(" - ");
    artist = title.slice(0, i).trim(); title = title.slice(i + 3).trim();
  }
  if (!artist || !title || STATION_NAMES.test(artist)) return null;
  return { title, artist, cover: null };
}

const isUpperWord = w => w === "&" || w === "X" || w === "+" || (/\p{L}/u.test(w) && w === w.toUpperCase() && w !== w.toLowerCase());

// GEDI (Deejay, Capital, m2o): "Titolo del brano ARTISTA IN MAIUSCOLO"; se non si sa dividere è il programma
export function fromGedi(j) {
  const full = String((j && j.title) || "").trim();
  if (!full) return null;
  const words = full.split(" ");
  let cut = words.length;
  while (cut > 0 && isUpperWord(words[cut - 1])) cut--;
  if (cut === 0 || cut === words.length) return null;
  const cover = /^https:/.test(j.image || "") ? j.image : null;
  return { title: words.slice(0, cut).join(" "), artist: words.slice(cut).join(" "), cover };
}

// "AMORE E'" → "Amore e'"
function sentence(t) {
  t = String(t || "").trim();
  if (!/\p{L}/u.test(t) || t !== t.toUpperCase()) return t;
  const lower = t.toLowerCase();
  const i = lower.search(/\p{L}/u);
  return lower.slice(0, i) + lower[i].toUpperCase() + lower.slice(i + 1);
}

// Radio Italia: {"title", "artist", "image"} durante un brano, solo {"program"} altrimenti
export function fromRadioItalia(j) {
  const title = sentence(j && j.title), artist = String((j && j.artist) || "").trim();
  if (!title || !artist) return null;
  return { title, artist, cover: /^https:/.test(j.image || "") ? j.image : null };
}
