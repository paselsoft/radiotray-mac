// Oggi: in una pagina sola i programmi ★ delle radio, le nuove puntate dei podcast e i nuovi episodi delle serie TV.
// Legge i dati pubblici dei siti (palinsesti, puntate, catalogo) e quello che gli altri tre siti hanno salvato in questo
// browser (stessa origine: programmi ★, posizioni e coda dei podcast, serie seguite ed episodi visti).
"use strict";

const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
function load(key, fallback) { try { const v = localStorage.getItem(key); return v === null ? fallback : JSON.parse(v); } catch (e) { return fallback; } }
const RAI = "https://www.raiplay.it";
const DAY = 86400000;

// --- ore italiane (come il sito dei palinsesti) ---
function rome(date = new Date()) {
  const p = {};
  for (const x of new Intl.DateTimeFormat("en-GB", { timeZone: "Europe/Rome", year: "numeric", month: "2-digit", day: "2-digit",
    hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).formatToParts(date)) p[x.type] = x.value;
  return { day: `${p.year}-${p.month}-${p.day}`, min: Number(p.hour) * 60 + Number(p.minute), hhmm: `${p.hour}:${p.minute}` };
}
const dowOf = day => (new Date(day + "T12:00:00Z").getUTCDay() + 6) % 7;   // lunedì = 0
const mins = t => { const [h, m] = t.split(":").map(Number); return h * 60 + m; };
const hhmm = m => m >= 1440 ? "24:00" : `${String(Math.floor(m / 60)).padStart(2, "0")}:${String(m % 60).padStart(2, "0")}`;
const slots = text => (text || "").split(/[,;]/).map(s => s.trim()).filter(Boolean)
  .map(s => s.split(/[-–]/).map(x => mins(x.trim().replace(".", ":"))));

function dayItems(radio, day) {
  const out = [];
  if (radio.rai) {
    for (const e of radio.rai[day] || []) {
      const s = mins(e.start); let en = mins(e.end); if (en <= s) en = 1440;
      out.push({ s, e: en, show: { name: e.name, host: e.host || "", cover: e.cover } });
    }
  } else {
    const dow = dowOf(day), prev = (dow + 6) % 7;
    for (const show of radio.shows) for (const [a, b] of slots(show.slots)) {
      if (show.days & (1 << dow)) out.push({ s: a, e: b > a ? b : 1440, show });
      if (b <= a && b > 0 && (show.days & (1 << prev))) out.push({ s: 0, e: b, show });
    }
  }
  return out.sort((x, y) => x.s - y.s);
}

// --- radio: i programmi ★ di oggi, poi cosa va in onda adesso sulle altre ---
let radios = [];
async function loadRadios() {
  const [pal, rai] = await Promise.all([
    fetch("../palinsesti.json", { cache: "no-cache" }).then(r => r.json()),
    fetch("../rai.json", { cache: "no-cache" }).then(r => r.ok ? r.json() : { radios: [] }).catch(() => ({ radios: [] })),
  ]);
  const raiByName = new Map((rai.radios || []).map(x => [x.name, x.days || {}]));
  radios = (pal.radios || []).map(r => ({ name: r.name, shows: r.shows || [],
    rai: raiByName.has(r.name) ? raiByName.get(r.name) : (r.name.startsWith("Rai ") ? {} : null) }));
}

function renderRadio() {
  const box = document.getElementById("radio"), now = rome();
  if (!radios.length) { box.innerHTML = `<p class="hint">Palinsesti non disponibili.</p>`; return; }
  const favs = new Set(load("preferiti", []));
  const mine = [];
  for (const r of radios) for (const it of dayItems(r, now.day)) if (favs.has(r.name + "|" + it.show.name) && it.e > now.min) mine.push({ r, it });
  mine.sort((a, b) => a.it.s - b.it.s);
  const rows = mine.slice(0, 12).map(({ r, it }) => {
    const live = it.s <= now.min;
    return `<li class="${live ? "live" : ""}"><span class="when">${live ? "● in onda" : hhmm(it.s)}</span>
      <span class="what"><b>${esc(it.show.name)}</b> <small>${esc(r.name)} · ${hhmm(it.s)}–${hhmm(it.e)}${live ? ` · mancano ${it.e - now.min} min` : ""}</small></span></li>`;
  }).join("");
  const onAir = radios.map(r => {
    const cur = dayItems(r, now.day).find(i => i.s <= now.min && now.min < i.e);
    return cur ? `<li><span class="when">${esc(r.name)}</span><span class="what">${esc(cur.show.name)} <small>fino alle ${hhmm(cur.e)}</small></span></li>` : "";
  }).filter(Boolean).join("");
  box.innerHTML = (rows ? `<h3>I tuoi programmi ★ di oggi</h3><ul class="list">${rows}</ul>`
      : `<p class="hint">${favs.size ? "Per oggi i tuoi programmi ★ sono finiti." : "Segna con ☆ i programmi che ti piacciono sul sito dei palinsesti: qui vedi quando vanno in onda oggi."}</p>`)
    + `<details${rows ? "" : " open"}><summary>In onda adesso su tutte le radio</summary><ul class="list compact">${onAir}</ul></details>`;
}

// --- podcast: da riprendere, coda, nuove puntate (dai dati del sito dei podcast) ---
let podcasts = [];
async function loadPodcasts() {
  const j = await fetch("../podcast/episodi.json", { cache: "no-cache" }).then(r => r.json()).catch(() => ({ podcasts: [] }));
  podcasts = j.podcasts || [];
}

function renderPodcasts() {
  const box = document.getElementById("pod");
  const pos = load("pc-pos", {}), done = load("pc-done", {}), queue = load("pc-queue", []);
  const byId = new Map();
  for (const p of podcasts) for (const e of p.episodes) byId.set(e.id, { e, p });
  // il podcast porta alla sua pagina, la puntata alla stessa pagina con la puntata in evidenza (e le note aperte)
  const row = (x, note) => `<li><span class="when"><a href="../podcast/#p=${encodeURIComponent(x.p.id)}">${esc(x.p.title)}</a></span>
    <span class="what"><a href="../podcast/#e=${encodeURIComponent(x.e.id)}">${esc(x.e.title)}</a> <small>${esc(note)}</small></span></li>`;
  const clock = s => { s = Math.floor(s); return s >= 3600 ? `${Math.floor(s / 3600)}:${String(Math.floor(s / 60) % 60).padStart(2, "0")}:${String(s % 60).padStart(2, "0")}` : `${Math.floor(s / 60)}:${String(s % 60).padStart(2, "0")}`; };
  // da riprendere: le posizioni più recenti
  const resume = Object.entries(pos).filter(([id]) => byId.has(id) && !done[id]).sort((a, b) => (b[1].t || 0) - (a[1].t || 0)).slice(0, 3)
    .map(([id, p]) => row(byId.get(id), "riprendi da " + clock(p.s || 0)));
  const queued = queue.filter(id => byId.has(id) && !done[id]).slice(0, 5).map(id => row(byId.get(id), "in coda"));
  const now = Date.now();
  const fresh = [...byId.values()].filter(x => x.e.date && now - new Date(x.e.date) < 3 * DAY && !done[x.e.id] && !pos[x.e.id])
    .sort((a, b) => new Date(b.e.date) - new Date(a.e.date)).slice(0, 8)
    .map(x => row(x, new Intl.DateTimeFormat("it-IT", { weekday: "short", day: "numeric", month: "short" }).format(new Date(x.e.date))));
  box.innerHTML = [resume.length && `<h3>Da riprendere</h3><ul class="list">${resume.join("")}</ul>`,
    queued.length && `<h3>Da ascoltare (${queue.length})</h3><ul class="list">${queued.join("")}</ul>`,
    `<h3>Nuove puntate</h3>${fresh.length ? `<ul class="list">${fresh.join("")}</ul>` : `<p class="hint">Nessuna puntata nuova negli ultimi tre giorni.</p>`}`]
    .filter(Boolean).join("");
}

// --- serie TV: nuovi episodi e prossimo episodio delle serie seguite (da RaiPlay, come il sito delle serie) ---
let catalog = { titles: {} };
async function loadCatalog() {
  catalog = await fetch("../serie/catalogo.json", { cache: "no-cache" }).then(r => r.json()).catch(() => ({ titles: {} }));
}
// le stagioni già lette dal sito delle serie restano un'ora nel browser; qui si rileggono se più vecchie di 30 minuti
async function setItems(path) {
  const hit = load("tv-set:" + path, null);
  if (hit && Date.now() - hit.t < 30 * 60000) return hit.items;
  try {
    const res = await fetch(RAI + path);
    if (!res.ok) throw new Error(res.status);
    return ((await res.json()).items || []).map(e => ({ id: String(e.id || "").replace(/^ContentItem-/, ""), season: e.season || "", episode: e.episode || "",
      episode_title: e.episode_title || "", name: e.name || e.toptitle || "", weblink: e.weblink || e.path_id || "" }));
  } catch (e) { return hit ? hit.items : []; }
}
const epTitle = e => e.season && e.episode && e.episode_title ? `S${e.season} E${e.episode} · ${e.episode_title}` : e.name || "Episodio";
const epLink = e => RAI + String(e.weblink).replace(/\.json$/, ".html").replace(/^(?!.*\.html$)(.*)$/, "$1.html");

async function renderSeries() {
  const box = document.getElementById("tv");
  const follow = load("tv-follow", {}), seen = load("tv-seen", {}), known = load("tv-known", {});
  const isSeen = id => !!(seen[id] && seen[id].on);
  const ids = Object.keys(follow).filter(id => follow[id].on && catalog.titles[id]).sort((a, b) => follow[b].t - follow[a].t);
  if (!ids.length) { box.innerHTML = `<p class="hint">Non segui ancora nessuna serie: premi <b>+ Segui</b> sul sito delle serie TV.</p>`; return; }
  const now = Date.now(), fresh = [], next = [];
  await Promise.all(ids.map(async id => {
    const t = catalog.titles[id];
    const bi = Math.max(0, t.blocks.findIndex(b => /episodi|puntate/i.test(b.name)));
    const sets = t.blocks[bi] ? (t.kind === "serie" ? t.blocks[bi].sets : t.blocks[bi].sets.slice(0, 1)) : [];
    const eps = (await Promise.all(sets.map(s => setItems(s.path)))).flat();
    for (const e of eps) if (!isSeen(e.id) && known[e.id] > 0 && now - known[e.id] < 30 * DAY) fresh.push({ id, e });
    let n;
    if (t.kind === "serie") {
      let last = -1;
      eps.forEach((e, k) => { if (isSeen(e.id)) last = k; });
      n = eps.slice(last + 1).find(e => !isSeen(e.id)) || eps.find(e => !isSeen(e.id));
    } else n = eps.find(e => !isSeen(e.id));
    if (n) next.push({ id, e: n });
  }));
  const row = x => `<li><span class="when"><a href="../serie/#t=${encodeURIComponent(x.id)}">${esc(catalog.titles[x.id].title)}</a></span>
    <span class="what"><a href="${esc(epLink(x.e))}" target="_blank" rel="noopener">▶ ${esc(epTitle(x.e))}</a></span></li>`;
  const order = id => ids.indexOf(id);
  next.sort((a, b) => order(a.id) - order(b.id));
  box.innerHTML = (fresh.length ? `<h3>Nuovi episodi (${fresh.length})</h3><ul class="list">${fresh.slice(0, 10).map(row).join("")}</ul>` : "")
    + `<h3>Prossimi da vedere</h3>${next.length ? `<ul class="list">${next.slice(0, 10).map(row).join("")}</ul>` : `<p class="hint">Hai visto tutto quello che c'è su RaiPlay.</p>`}`;
}

// --- in arrivo: la prima serata della settimana su Rai 1, 2 e 3 (guida TV di RaiPlay) e le notizie sulle fiction ---
let upcoming = { prime: [], news: [] };
async function loadUpcoming() {
  upcoming = await fetch("inarrivo.json", { cache: "no-cache" }).then(r => r.json()).catch(() => ({ prime: [], news: [] }));
}
const dayName = (iso, today) => {
  if (iso === today) return "Stasera";
  const d = new Date(iso + "T12:00:00Z");
  if ((d - new Date(today + "T12:00:00Z")) / DAY === 1) return "Domani";
  return new Intl.DateTimeFormat("it-IT", { weekday: "long", day: "numeric", month: "long", timeZone: "UTC" }).format(d);
};
// "stasera", "domani", "mar 15"
const shortDay = (iso, today) => iso === today ? "stasera" : dayName(iso, today) === "Domani" ? "domani"
  : new Intl.DateTimeFormat("it-IT", { weekday: "short", day: "numeric", timeZone: "UTC" }).format(new Date(iso + "T12:00:00Z")).replace(".", "");
function renderUpcoming() {
  const box = document.getElementById("next"), today = rome().day;
  const follow = load("tv-follow", {}), fav = load("tv-fav", {});
  const mine = id => id && ((follow[id] && follow[id].on) || (fav[id] && fav[id].on));
  const prime = (upcoming.prime || []).filter(e => e.date >= today);
  const line = e => {
    const what = e.episode && !/^puntata del/i.test(e.episode) && e.episode !== e.name ? ` <small>· ${esc(e.episode)}</small>` : "";
    const name = e.program && catalog.titles[e.program] ? `<a href="../serie/#t=${encodeURIComponent(e.program)}">${esc(e.name)}</a>`
               : e.link ? `<a href="${esc(e.link)}" target="_blank" rel="noopener">${esc(e.name)}</a>` : esc(e.name);
    return `<li class="${mine(e.program) ? "live" : ""}"><span class="when">${esc(e.channel)} ${esc(e.hour)}</span>
      <span class="what">${mine(e.program) ? "★ " : ""}${name}${what}</span></li>`;
  };
  // in cima, se ci sono, le serie e i programmi che segui o che hai tra i preferiti
  const yours = prime.filter(e => mine(e.program));
  const days = [...new Set(prime.map(e => e.date))].slice(0, 4);
  const news = (upcoming.news || []).slice(0, 5).map(n => `<li><span class="when">${n.date ? esc(new Intl.DateTimeFormat("it-IT", { day: "numeric", month: "short" }).format(new Date(n.date))) : ""}</span>
    <span class="what"><a href="${esc(n.link)}" target="_blank" rel="noopener">${esc(n.title)}</a></span></li>`).join("");
  box.innerHTML = (yours.length ? `<h3>Le tue serie e i tuoi programmi</h3><ul class="list">${yours.map(e => line({ ...e, hour: shortDay(e.date, today) + " " + e.hour })).join("")}</ul>` : "")
    + (days.length ? days.map(d => `<h3>${esc(dayName(d, today))}, prima serata</h3><ul class="list">${prime.filter(e => e.date === d).map(line).join("")}</ul>`).join("")
                   : `<p class="hint">Guida TV non disponibile.</p>`)
    + (news ? `<h3>Notizie sulle fiction <small>(TV Sorrisi e Canzoni)</small></h3><ul class="list">${news}</ul>` : "");
}

// --- avvio ---
function tick() {
  document.getElementById("clock").textContent = rome().hhmm;
  renderRadio();
  renderPodcasts();
}
async function start() {
  await Promise.all([loadRadios().catch(() => {}), loadPodcasts(), loadCatalog(), loadUpcoming()]);
  tick();
  renderUpcoming();
  renderSeries();
  setInterval(tick, 60000);
  setInterval(renderSeries, 30 * 60000);
  // tornando sulla pagina (per esempio dopo aver segnato qualcosa su un altro sito) si ridisegna tutto
  document.addEventListener("visibilitychange", () => { if (!document.hidden) { tick(); renderUpcoming(); renderSeries(); } });
  setInterval(() => loadUpcoming().then(renderUpcoming), 60 * 60000);
}
start();
