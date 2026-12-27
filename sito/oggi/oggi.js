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
const generated = {};   // quando è stato generato ogni file di dati (per l'avviso dei problemi)
async function loadRadios() {
  const [pal, rai] = await Promise.all([
    fetch("../palinsesti.json", { cache: "no-cache" }).then(r => r.json()),
    fetch("../rai.json", { cache: "no-cache" }).then(r => r.ok ? r.json() : { radios: [] }).catch(() => ({ radios: [] })),
  ]);
  generated.rai = rai.generated || "";
  const raiByName = new Map((rai.radios || []).map(x => [x.name, x.days || {}]));
  radios = (pal.radios || []).map(r => ({ name: r.name, shows: r.shows || [],
    rai: raiByName.has(r.name) ? raiByName.get(r.name) : (r.name.startsWith("Rai ") ? {} : null) }));
}

// --- la scala della giornata: le ore, le radio dei programmi ★ (o le prime quattro) e la prima serata Rai; la lancetta è adesso ---
let dialHtml = "";
function renderDial() {
  const box = document.getElementById("dial"), now = rome();
  const from = Math.max(0, Math.min(Math.floor(now.min / 60) - 1, 19)) * 60, span = 1440 - from;
  const favs = new Set(load("preferiti", [])), isFav = (r, it) => favs.has(r.name + "|" + it.show.name);
  const place = (s, e) => `--s:${((Math.max(s, from) - from) / span).toFixed(4)};--w:${((Math.min(e, 1440) - Math.max(s, from)) / span).toFixed(4)}`;
  const item = (s, e, name, href, out, fav) => `<a class="${s <= now.min && now.min < e ? "on" : e <= now.min ? "past" : ""}${fav ? " fav" : ""}" style="${place(s, e)}"
    href="${esc(href)}"${out ? ` target="_blank" rel="noopener"` : ""} title="${esc(name)}, ${hhmm(s)}–${hhmm(e)}"><b>${fav ? "★ " : ""}${esc(name)}</b><small>${hhmm(s)}</small></a>`;
  const lane = (name, items, later) => items ? `<div class="lane${later ? " later" : ""}"><span class="st">${esc(name)}</span><div class="tr">${items}</div></div>` : "";
  const mine = radios.filter(r => dayItems(r, now.day).some(it => isFav(r, it) && it.e > now.min));
  // i notiziari di pochi minuti non ci starebbero
  const radio = (mine.length ? mine.slice(0, 6) : radios.slice(0, 4)).map(r => lane(r.name, dayItems(r, now.day)
    .filter(it => it.e > from && it.e - it.s >= 20).map(it => item(it.s, it.e, it.show.name, "../#cerca=" + encodeURIComponent(it.show.name), false, isFav(r, it))).join("")));
  const tonight = (upcoming.prime || []).filter(e => e.date === now.day && /^\d/.test(e.hour));
  const tv = [...new Set(tonight.map(e => e.channel))].map(c => lane(c, tonight.filter(e => e.channel === c)
    .map(e => { const s = mins(e.hour); return item(s, Math.min(1440, s + Math.max(e.minutes || 0, 60)), e.name, e.link || "https://www.raiplay.it/guidatv", true, false); }).join(""), from < 18 * 60));
  box.hidden = !radio.length && !tv.length;
  const hours = Array.from({ length: span / 60 }, (_, i) => `<i style="--s:${(i * 60 / span).toFixed(4)}">${from / 60 + i}</i>`).join("");
  const html = `<div class="scale" style="--h:${span / 60}"><div class="lane hours"><span class="st"></span><div class="tr">${hours}</div></div>${radio.join("")}${tv.join("")}
    <div class="needle"><span></span></div></div>`;
  if (html !== dialHtml) {   // si ridisegna solo quando cambia un programma, senza perdere lo scorrimento
    const old = box.scrollLeft;
    box.innerHTML = dialHtml = html;
    box.scrollLeft = old;
  }
  box.style.setProperty("--now", ((now.min - from) / span).toFixed(4));
}

function renderRadio() {
  const box = document.getElementById("radio"), now = rome();
  if (!radios.length) { box.innerHTML = `<p class="hint">Palinsesti non disponibili.</p>`; return; }
  const onAirOpen = !!box.querySelector("details[open]");
  const favs = new Set(load("preferiti", []));
  const mine = [];
  for (const r of radios) for (const it of dayItems(r, now.day)) if (favs.has(r.name + "|" + it.show.name) && it.e > now.min) mine.push({ r, it });
  mine.sort((a, b) => a.it.s - b.it.s);
  const rows = mine.slice(0, 12).map(({ r, it }) => {
    const live = it.s <= now.min;
    return `<li class="${live ? "live" : ""}"><span class="when">${live ? "in onda" : hhmm(it.s)}</span>
      <span class="what"><b>${esc(it.show.name)}</b> <small>${esc(r.name)}, ${hhmm(it.s)}–${hhmm(it.e)}${live ? `, mancano ${it.e - now.min} min` : ""}</small></span></li>`;
  }).join("");
  const onAir = radios.map(r => {
    const cur = dayItems(r, now.day).find(i => i.s <= now.min && now.min < i.e);
    return cur ? `<li><span class="when">${esc(r.name)}</span><span class="what">${esc(cur.show.name)} <small>fino alle ${hhmm(cur.e)}</small></span></li>` : "";
  }).filter(Boolean).join("");
  box.innerHTML = (rows ? `<h4>I tuoi programmi di oggi</h4><ul class="list">${rows}</ul>`
      : `<p class="hint">${favs.size ? "Per oggi i tuoi programmi ★ sono finiti." : "Segna con ☆ i programmi che ti piacciono sul sito dei palinsesti: qui vedi quando vanno in onda oggi."}</p>`)
    + `<details${rows && !onAirOpen ? "" : " open"}><summary>In onda adesso su tutte le radio</summary><ul class="list compact">${onAir}</ul></details>`;
}

// --- podcast: da riprendere, coda, nuove puntate (dai dati del sito dei podcast) ---
let podcasts = [];
async function loadPodcasts() {
  const j = await fetch("../podcast/episodi.json", { cache: "no-cache" }).then(r => r.json()).catch(() => ({ podcasts: [] }));
  podcasts = j.podcasts || [];
  generated.podcast = j.generated || "";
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
  box.innerHTML = [resume.length && `<h4>Da riprendere</h4><ul class="list">${resume.join("")}</ul>`,
    queued.length && `<h4>Da ascoltare (${queue.length})</h4><ul class="list">${queued.join("")}</ul>`,
    `<h4>Nuove puntate</h4>${fresh.length ? `<ul class="list">${fresh.join("")}</ul>` : `<p class="hint">Nessuna puntata nuova negli ultimi tre giorni.</p>`}`]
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
      episode_title: e.episode_title || "", name: e.name || e.toptitle || "", weblink: e.weblink || e.path_id || "",
      ends: (e.availabilities && e.availabilities.expiration_date_iso) || "" }));
  } catch (e) { return hit ? hit.items : []; }
}
const epTitle = e => e.season && e.episode && e.episode_title ? `S${e.season} E${e.episode} · ${e.episode_title}` : e.name || "Episodio";
// "Report - Puntata del 20/12/2026" accanto al nome del programma: basta "Puntata del 20/12/2026"
const short = (name, title) => name.startsWith(title + " - ") ? name.slice(title.length + 3) : name;
const epLink = e => RAI + String(e.weblink).replace(/\.json$/, ".html").replace(/^(?!.*\.html$)(.*)$/, "$1.html");

// scadenze su RaiPlay, contate sul calendario italiano: giorni che mancano (Infinity se non si sa) e testo
const endsAt = iso => new Date(String(iso || "").replace(/([+-]\d\d)(\d\d)$/, "$1:$2"));
const daysTo = iso => endsAt(iso) > Date.now() ? Math.round((new Date(rome(endsAt(iso)).day) - new Date(rome().day)) / DAY) : Infinity;
function untilText(iso) {
  const n = daysTo(iso), day = rome(endsAt(iso)).day;
  return n === 0 ? "ultimo giorno" : n === 1 ? "fino a domani" : "fino a " + shortDay(day, rome().day)
    + (n > 6 ? " " + new Intl.DateTimeFormat("it-IT", { month: "short", timeZone: "UTC" }).format(new Date(day)) : "");
}

// il riquadro "Serie TV" ha solo le serie, quello "Programmi TV" solo i programmi (Report, Mi manda RaiTre…)
function renderSeries() { return Promise.all([renderTv("serie", "tv"), renderTv("programmi", "prog")]); }
async function renderTv(kind, boxId) {
  const box = document.getElementById(boxId);
  const follow = load("tv-follow", {}), seen = load("tv-seen", {}), known = load("tv-known", {});
  const isSeen = id => !!(seen[id] && seen[id].on);
  const ids = Object.keys(follow).filter(id => follow[id].on && catalog.titles[id] && catalog.titles[id].kind === kind).sort((a, b) => follow[b].t - follow[a].t);
  if (!ids.length) { box.innerHTML = `<p class="hint">Non segui ancora ${kind === "serie" ? "nessuna serie" : "nessun programma"}: premi <b>+ Segui</b> sul sito delle serie TV.</p>`; return; }
  const now = Date.now(), fresh = [], next = [], ending = [];
  const endDays = kind === "serie" ? 30 : 7;   // i programmi tengono spesso ogni puntata solo due settimane
  await Promise.all(ids.map(async id => {
    const t = catalog.titles[id];
    const bi = Math.max(0, t.blocks.findIndex(b => /episodi|puntate/i.test(b.name)));
    const sets = t.blocks[bi] ? (t.kind === "serie" ? t.blocks[bi].sets : t.blocks[bi].sets.slice(0, 1)) : [];
    const eps = (await Promise.all(sets.map(s => setItems(s.path)))).flat();
    for (const e of eps) if (!isSeen(e.id) && known[e.id] > 0 && now - known[e.id] < 30 * DAY) fresh.push({ id, e });
    const due = eps.filter(e => !isSeen(e.id) && daysTo(e.ends) <= endDays).sort((a, b) => daysTo(a.ends) - daysTo(b.ends));
    if (due.length) ending.push({ id, e: due[0], note: untilText(due[0].ends) + (due.length > 1 ? `, ${due.length === 2 ? (kind === "serie" ? "un altro" : "un'altra") : `${kind === "serie" ? "altri" : "altre"} ${due.length - 1}`} entro ${endDays} giorni` : "") });
    let n;
    if (t.kind === "serie") {
      let last = -1;
      eps.forEach((e, k) => { if (isSeen(e.id)) last = k; });
      n = eps.slice(last + 1).find(e => !isSeen(e.id)) || eps.find(e => !isSeen(e.id));
    } else n = eps.find(e => !isSeen(e.id));
    if (n) next.push({ id, e: n });
  }));
  const row = x => `<li><span class="when"><a href="../serie/#t=${encodeURIComponent(x.id)}">${esc(catalog.titles[x.id].title)}</a></span>
    <span class="what"><a href="${esc(epLink(x.e))}" target="_blank" rel="noopener">${esc(short(epTitle(x.e), catalog.titles[x.id].title))}</a>${x.note ? ` <small>${esc(x.note)}</small>` : ""}</span></li>`;
  ending.sort((a, b) => daysTo(a.e.ends) - daysTo(b.e.ends));
  const order = id => ids.indexOf(id);
  next.sort((a, b) => order(a.id) - order(b.id));
  box.innerHTML = (ending.length ? `<h4>Da vedere prima che scadano</h4><ul class="list">${ending.slice(0, 8).map(row).join("")}</ul>` : "")
    + (fresh.length ? `<h4>${kind === "serie" ? "Nuovi episodi" : "Nuove puntate"} (${fresh.length})</h4><ul class="list">${fresh.slice(0, 10).map(row).join("")}</ul>` : "")
    + `<h4>${kind === "serie" ? "Prossimi da vedere" : "Prossime da vedere"}</h4>${next.length ? `<ul class="list">${next.slice(0, 10).map(row).join("")}</ul>` : `<p class="hint">Hai visto tutto quello che c'è su RaiPlay.</p>`}`;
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
const newsDate = d => new Intl.DateTimeFormat("it-IT", { day: "numeric", month: "short", timeZone: "Europe/Rome" }).format(new Date(d));
function renderNews(list, following) {
  const box = document.getElementById("news"), open = !!box.querySelector("details[open]");
  document.getElementById("newsBox").hidden = !following;
  const row = n => `<li><span class="when">${esc(newsDate(n.date))}</span><span class="what"><a href="${esc(n.link)}" target="_blank" rel="noopener">${esc(n.title)}</a>
    <small>${esc(n.names.join(", "))}, da ${esc(n.source)}</small></span></li>`;
  // prima la notizia più recente di ogni titolo, poi le altre: una soap quotidiana riempirebbe l'elenco da sola
  const seen = new Set(), isFirst = n => n.names.some(x => !seen.has(x)) && (n.names.forEach(x => seen.add(x)), true);
  const first = list.filter(isFirst).slice(0, 5), rest = list.filter(n => !first.includes(n)).slice(0, 20);
  box.innerHTML = !list.length ? `<p class="hint">Nessuna notizia negli ultimi tre mesi sulle serie e sui programmi che segui o che hai tra i preferiti.</p>`
    : `<ul class="list">${first.map(row).join("")}</ul>`
      + (rest.length ? `<details${open ? " open" : ""}><summary>${rest.length === 1 ? "Un'altra notizia" : `Altre ${rest.length} notizie`}</summary><ul class="list">${rest.map(row).join("")}</ul></details>` : "");
}
function renderUpcoming() {
  const box = document.getElementById("next"), today = rome().day;
  const follow = load("tv-follow", {}), fav = load("tv-fav", {});
  const mine = id => id && ((follow[id] && follow[id].on) || (fav[id] && fav[id].on));
  const prime = (upcoming.prime || []).filter(e => e.date >= today);
  // film: riconosciuti dalla guida (e.film) o dal titolo nel catalogo dei film italiani di RaiPlay (con la scheda)
  const filmCat = filmsLoaded ? filmsLoaded.films : {};
  const filmByTitle = new Map(Object.entries(filmCat).map(([id, m]) => [fold(m.title).replace(/[^a-z0-9]/g, ""), id]));
  const filmId = e => filmByTitle.get(fold(e.name).replace(/[^a-z0-9]/g, "")) || null;
  const isFilmEv = e => !!e.film || !!filmId(e);
  const line = e => {
    const fid = filmId(e);
    if (isFilmEv(e)) {
      const name = fid ? `<a href="../film/#f=${encodeURIComponent(fid)}">${esc(e.name)}</a>`
                 : e.link ? `<a href="${esc(e.link)}" target="_blank" rel="noopener">${esc(e.name)}</a>` : esc(e.name);
      return `<li><span class="when">${esc(e.channel)} ${esc(e.hour)}</span>
        <span class="what">${name} <small>Film${e.minutes ? " di " + e.minutes + " minuti" : ""}${fid ? ", italiano, anche su RaiPlay" : ""}</small></span></li>`;
    }
    const what = e.episode && !/^puntata del/i.test(e.episode) && e.episode !== e.name ? ` <small>${esc(e.episode)}</small>` : "";
    const name = e.program && catalog.titles[e.program] ? `<a href="../serie/#t=${encodeURIComponent(e.program)}">${esc(e.name)}</a>`
               : e.link ? `<a href="${esc(e.link)}" target="_blank" rel="noopener">${esc(e.name)}</a>` : esc(e.name);
    return `<li><span class="when">${esc(e.channel)} ${esc(e.hour)}</span>
      <span class="what">${mine(e.program) ? `<span class="st1">★</span> ` : ""}${name}${what}</span></li>`;
  };
  // in cima, se ci sono, le serie e i programmi che segui o che hai tra i preferiti
  // la prossima messa in onda di ognuno, a qualsiasi ora, e quante altre ce ne sono in settimana
  const now = rome(), yours = new Map();
  for (const a of [...(upcoming.airings || [])].sort((x, y) => (x.date + x.hour).localeCompare(y.date + y.hour))) {
    const s = mins(a.hour), end = s + (a.minutes || 30);
    if (!mine(a.id) || !catalog.titles[a.id] || a.date < today || (a.date === today && end <= now.min)) continue;
    if (!yours.has(a.id)) yours.set(a.id, { ...a, live: a.date === today && s <= now.min, more: 0, last: a.date + a.episode });
    else if (yours.get(a.id).last !== a.date + a.episode) {   // la stessa puntata spezzata dal telegiornale conta una volta
      yours.get(a.id).more++;
      yours.get(a.id).last = a.date + a.episode;
    }
  }
  const mineLine = a => `<li class="${a.live ? "live" : ""}"><span class="when">${esc(a.channel)} ${a.live ? "in onda" : esc(shortDay(a.date, today) + " " + a.hour)}</span>
    <span class="what"><span class="st1">★</span> <a href="../serie/#t=${encodeURIComponent(a.id)}">${esc(catalog.titles[a.id].title)}</a>
    <small>${esc([a.episode, a.more ? (a.more === 1 ? "un'altra volta" : `altre ${a.more} volte`) + " in settimana" : ""].filter(Boolean).join("; "))}</small></span></li>`;
  // le notizie sui titoli che segui; le altre restano sotto "Notizie sulle fiction"
  const about = (upcoming.about || []).map(n => ({ ...n, names: n.ids.filter(id => mine(id) && catalog.titles[id]).map(id => catalog.titles[id].title) })).filter(n => n.names.length);
  renderNews(about, Object.keys(catalog.titles).some(mine));
  const shown = new Set(about.map(n => n.link));
  const filmsWeek = prime.filter(isFilmEv);
  const days = [...new Set(prime.map(e => e.date))].slice(0, 4);
  const dayList = d => `<h4>${esc(dayName(d, today))}</h4><ul class="list">${prime.filter(e => e.date === d).map(line).join("")}</ul>`;
  const daysOpen = !!box.querySelector("details[open]");
  const news = (upcoming.news || []).filter(n => !shown.has(n.link)).slice(0, 5).map(n => `<li><span class="when">${n.date ? esc(new Intl.DateTimeFormat("it-IT", { day: "numeric", month: "short" }).format(new Date(n.date))) : ""}</span>
    <span class="what"><a href="${esc(n.link)}" target="_blank" rel="noopener">${esc(n.title)}</a></span></li>`).join("");
  const withDay = e => ({ ...e, hour: shortDay(e.date, today) + " " + e.hour });
  box.innerHTML = (yours.size ? `<h4>Le tue serie e i tuoi programmi, a tutte le ore</h4><ul class="list">${[...yours.values()].map(mineLine).join("")}</ul>` : "")
    + (filmsWeek.length ? `<h4>I film della settimana</h4><ul class="list">${filmsWeek.map(e => line(withDay(e))).join("")}</ul>` : "")
    + (days.length ? days.slice(0, 2).map(dayList).join("") + (days.length > 2 ? `<details${daysOpen ? " open" : ""}><summary>I giorni dopo</summary>${days.slice(2).map(dayList).join("")}</details>` : "")
                   : `<p class="hint">Guida TV non disponibile.</p>`)
    + (news ? `<h4>Notizie sulle fiction, da TV Sorrisi e Canzoni</h4><ul class="list">${news}</ul>` : "");
}

// --- film: i preferiti ancora da vedere e quelli appena arrivati su RaiPlay (dal sito dei film) ---
async function renderFilms() {
  const box = document.getElementById("film"), { films: F, added } = await loadFilms();
  if (!Object.keys(F).length) { box.innerHTML = `<p class="hint">Catalogo dei film non disponibile.</p>`; return; }
  const fav = load("fm-fav", {}), seen = load("fm-seen", {});
  const isSeen = id => !!(seen[id] && seen[id].on);
  const row = (id, note) => `<li><span class="when">${esc(note)}</span><span class="what"><a href="../film/#f=${encodeURIComponent(id)}">${esc(F[id].title)}</a>
    <small>${esc([F[id].year, F[id].minutes ? F[id].minutes + " min" : "", F[id].genres && F[id].genres[0]].filter(Boolean).join(", "))}</small></span></li>`;
  // preferiti che lasciano RaiPlay nei prossimi 30 giorni, contati sul calendario italiano
  const left = id => daysTo(F[id].ends), until = id => untilText(F[id].ends);
  const wanted = Object.keys(fav).filter(id => fav[id].on && F[id] && !isSeen(id));
  const ending = wanted.filter(id => left(id) <= 30).sort((a, b) => left(a) - left(b));
  const todo = wanted.filter(id => left(id) > 30).sort((a, b) => fav[b].t - fav[a].t);
  const today = new Date(rome().day + "T00:00:00Z");
  const ago = id => Math.round((today - new Date(added[id] + "T00:00:00Z")) / DAY);
  const fresh = Object.keys(F).filter(id => added[id] && ago(id) < 7 && !isSeen(id))
    .sort((a, b) => added[b].localeCompare(added[a]) || F[a].title.localeCompare(F[b].title, "it"));
  const when = id => { const d = ago(id); return d <= 0 ? "arrivato oggi" : d === 1 ? "ieri" : `${d} giorni fa`; };
  // film arrivati negli ultimi 30 giorni dei registi e attori che segui sul sito dei film
  const pkey = t => fold(t).replace(/[^a-z0-9 ]+/g, " ").replace(/\s+/g, " ").trim();
  const people = Object.entries(load("fm-people", {})).filter(([, v]) => v && v.on).map(([k, v]) => ({ words: k.split(" "), name: v.name || k }));
  const theirs = people.length ? Object.keys(F).filter(id => added[id] && ago(id) < 30 && !isSeen(id)).map(id => {
    const hay = " " + pkey(F[id].direction + " , " + F[id].actors) + " ";
    return { id, who: people.filter(p => p.words.every(w => hay.includes(" " + w + " "))).map(p => p.name) };
  }).filter(x => x.who.length).sort((a, b) => added[b.id].localeCompare(added[a.id])) : [];
  box.innerHTML = (ending.length ? `<h4>Da vedere prima che scadano (${ending.length})</h4><ul class="list">${ending.slice(0, 8).map(id => row(id, until(id))).join("")}</ul>` : "")
    + (theirs.length ? `<h4>Dei registi e attori che segui (${theirs.length})</h4><ul class="list">${theirs.slice(0, 6).map(x => row(x.id, "con " + x.who.join(", "))).join("")}</ul>` : "")
    + `<h4>Appena arrivati su RaiPlay${fresh.length ? ` (${fresh.length})` : ""}</h4>`
    + (fresh.length ? `<ul class="list">${fresh.slice(0, 8).map(id => row(id, when(id))).join("")}</ul>` : `<p class="hint">Nessun film italiano nuovo negli ultimi sette giorni.</p>`)
    + `<h4>I tuoi preferiti da vedere${todo.length ? ` (${todo.length})` : ""}</h4>`
    + (todo.length ? `<ul class="list">${todo.slice(0, 8).map(id => row(id, "da vedere")).join("")}</ul>` : ending.length ? `<p class="hint">Quelli da vedere sono tutti in scadenza: li trovi qui sopra.</p>` : `<p class="hint">Premi ☆ su un film del sito dei film per ritrovarlo qui.</p>`);
}

// --- ricerca unica: radio e programmi, podcast e puntate, serie e programmi TV ---
const fold = t => String(t ?? "").normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase();
// il testo in cui cercare: le parole separate da spazi, così "rai" trova "Rai Radio 1" ma non "Trailer"
const hayOf = t => " " + fold(t).replace(/[^a-z0-9]+/g, " ");
const isStart = (f, i) => i === 0 || !/[a-z0-9]/.test(f[i - 1]);
const DAYS = ["lun", "mar", "mer", "gio", "ven", "sab", "dom"];
function daysText(mask) {
  if (mask === 127) return "tutti i giorni";
  if (mask === 31) return "lun–ven";
  if (mask === 96) return "sab e dom";
  return DAYS.filter((d, i) => mask & (1 << i)).join(", ");
}
// l'indice si costruisce una volta sola, quando si scrive la prima volta
let index = null, films = null, filmsLoaded = null;
// i film (catalogo grande) si leggono solo alla prima ricerca
const loadFilms = () => films || (films = fetch("../film/catalogo.json", { cache: "no-cache" }).then(r => r.json())
  .then(j => ({ films: j.films || {}, added: j.added || {}, generated: j.generated || "" })).catch(() => ({ films: {}, added: {}, generated: "" }))
  .then(c => { filmsLoaded = c; return c; }));
function buildIndex(filmMap = {}) {
  const radio = [], pod = [], tv = [], film = [];
  for (const r of radios) {
    radio.push({ hay: hayOf(r.name), title: r.name, note: "radio", q: r.name });
    if (r.rai) {
      const seen = new Map();
      for (const day of Object.keys(r.rai).sort()) for (const e of r.rai[day]) {
        if (!seen.has(e.name)) seen.set(e.name, { host: e.host || "", times: new Set() });
        seen.get(e.name).times.add(e.start);
      }
      for (const [name, x] of seen) radio.push({ hay: hayOf(name + " " + x.host), title: name,
        note: `${r.name}${x.host ? " · " + x.host : ""} · ${[...x.times].sort().slice(0, 3).join(", ")}`, q: name });
    } else {
      const merged = new Map();
      for (const sh of r.shows) {
        const m = merged.get(sh.name) || { host: sh.host || "", when: [] };
        m.when.push(`${daysText(sh.days)} ${sh.slots}`);
        merged.set(sh.name, m);
      }
      for (const [name, m] of merged) radio.push({ hay: hayOf(name + " " + m.host), title: name,
        note: `${r.name}${m.host && m.host !== name ? " · " + m.host : ""} · ${m.when.join("; ")}`, q: name });
    }
  }
  for (const p of podcasts) {
    pod.push({ hay: hayOf(p.title + " " + (p.author || "")), title: p.title, note: "podcast" + (p.author ? " · " + p.author : ""),
      href: "../podcast/#p=" + encodeURIComponent(p.id) });
    for (const e of p.episodes) pod.push({ hay: hayOf(e.title), title: e.title,
      note: p.title + (e.date ? " · " + new Intl.DateTimeFormat("it-IT", { day: "numeric", month: "short", year: "numeric" }).format(new Date(e.date)) : ""),
      href: "../podcast/#e=" + encodeURIComponent(e.id) });
  }
  for (const [id, t] of Object.entries(catalog.titles || {})) tv.push({
    hay: hayOf([t.title, t.actors, t.presenter, t.direction].join(" ")), title: t.title,
    note: [t.kind === "serie" ? "serie" : "programma", t.typology, t.year, t.presenter && "con " + t.presenter].filter(Boolean).join(" · "),
    href: "../serie/#t=" + encodeURIComponent(id) });
  for (const [id, m] of Object.entries(filmMap)) film.push({
    hay: hayOf([m.title, m.direction, m.actors].join(" ")), title: m.title,
    note: ["film", m.year, m.genres && m.genres[0], m.direction && "regia di " + m.direction].filter(Boolean).join(" · "),
    href: "../film/#f=" + encodeURIComponent(id) });
  index = { radio, pod, tv, film };
}
function mark(text, words) {
  // evidenzia le parole cercate (anche senza accenti) senza toccare l'HTML
  const f = fold(text), hits = [];
  for (const w of words) { let i = f.indexOf(w); while (i >= 0) { if (isStart(f, i)) hits.push([i, i + w.length]); i = f.indexOf(w, i + 1); } }
  if (!hits.length || f.length !== text.length) return esc(text);
  hits.sort((a, b) => a[0] - b[0]);
  let out = "", at = 0;
  for (const [a, b] of hits) { if (a < at) continue; out += esc(text.slice(at, a)) + "<mark>" + esc(text.slice(a, b)) + "</mark>"; at = b; }
  return out + esc(text.slice(at));
}
function renderFind() {
  const box = document.getElementById("found"), today = document.getElementById("today");
  const words = fold(document.getElementById("find").value).split(/\s+/).filter(w => w.length > 0);
  if (!words.length || words.join("").length < 2) { box.hidden = true; today.hidden = false; return; }
  if (!index) {
    buildIndex();
    loadFilms().then(c => { buildIndex(c.films); renderFind(); });
  }
  const pick = list => list.filter(x => words.every(w => x.hay.includes(" " + w)))
    // prima i titoli che cominciano con la parola cercata, poi quelli che la contengono
    .sort((a, b) => (fold(b.title).startsWith(words[0]) - fold(a.title).startsWith(words[0])) || (hayOf(b.title).includes(" " + words[0]) - hayOf(a.title).includes(" " + words[0])));
  const row = x => {
    const href = x.href || "../#cerca=" + encodeURIComponent(x.q);
    return `<li><span class="when">${esc(x.note.split(" · ")[0])}</span><span class="what"><a href="${esc(href)}">${mark(x.title, words)}</a>
      <small>${esc(x.note.split(" · ").slice(1).join(" · "))}</small></span></li>`;
  };
  const group = (label, list) => {
    if (!list.length) return "";
    const first = list.slice(0, 8).map(row).join(""), rest = list.slice(8, 60).map(row).join("");
    return `<h3>${label} (${list.length})</h3><ul class="list">${first}</ul>`
      + (rest ? `<details><summary>Mostra gli altri ${list.length - 8}${list.length > 60 ? " (i primi 52)" : ""}</summary><ul class="list">${rest}</ul></details>` : "");
  };
  const r = pick(index.radio), p = pick(index.pod), t = pick(index.tv), f = pick(index.film);
  box.innerHTML = `<h2>🔎 Risultati <button type="button" class="more" id="findClear">✕ chiudi</button></h2>`
    + (r.length + p.length + t.length + f.length ? group("📻 Radio e programmi", r) + group("🎧 Podcast e puntate", p) + group("📺 Serie e programmi TV", t) + group("🎬 Film italiani", f)
      : `<p class="hint">Nessun risultato. Prova con meno parole o con un nome diverso.</p>`);
  box.hidden = false; today.hidden = true;
}

// --- copia di sicurezza: i dati dei quattro siti in questo browser, in un file ---
// tutto tranne la chiave di GitHub (segreta) e le copie delle stagioni lette da RaiPlay (si rileggono da sole)
const skipKey = k => k === "gh-token" || k === "modalita-tv" || k.startsWith("tv-set:") || k.startsWith("bak-") || k.startsWith("st-");
function backupFile() {
  const data = {};
  for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); if (!skipKey(k)) data[k] = localStorage.getItem(k); }
  return { app: "RadioTray siti", version: 1, created: new Date().toISOString(), data };
}
function backupSave() {
  const file = backupFile(), data = file.data;
  const blob = new Blob([JSON.stringify(file, null, 1)], { type: "application/json" });
  const a = document.createElement("a");
  a.href = URL.createObjectURL(blob);
  a.download = `radiotray-copia-${rome().day}.json`;
  document.body.appendChild(a); a.click(); a.remove();
  setTimeout(() => URL.revokeObjectURL(a.href), 5000);
  document.getElementById("bakMsg").textContent = `Copia scaricata: ${Object.keys(data).length} voci.`;
  try { localStorage.setItem("bak-last", JSON.stringify(new Date().toISOString())); } catch (e) { /* niente */ }   // per la pagina Stato
}
async function backupLoad(fileObj) {
  const msg = document.getElementById("bakMsg");
  let file;
  try { file = JSON.parse(await fileObj.text()); } catch (e) { msg.textContent = "Il file non è una copia valida."; return; }
  backupApply(file);
}
function backupApply(file) {
  const msg = document.getElementById("bakMsg");
  if (!file || file.app !== "RadioTray siti" || typeof file.data !== "object") { msg.textContent = "Il file non è una copia di RadioTray."; return; }
  const keys = Object.keys(file.data).filter(k => !skipKey(k) && typeof file.data[k] === "string");
  const when = file.created ? new Intl.DateTimeFormat("it-IT", { dateStyle: "long", timeStyle: "short" }).format(new Date(file.created)) : "data sconosciuta";
  if (!confirm(`Ricaricare la copia del ${when} (${keys.length} voci)?\nI dati di questo browser con lo stesso nome vengono sostituiti; gli altri restano.`)) return;
  let n = 0;
  for (const k of keys) { try { localStorage.setItem(k, file.data[k]); n++; } catch (e) { /* spazio finito */ } }
  msg.textContent = `Copia ricaricata: ${n} voci. Gli altri siti la vedono alla prossima apertura.`;
  tick(); renderUpcoming(); renderSeries(); renderFilms(); renderAutoBackup();
}

// --- copia automatica nel Gist della chiave di GitHub: una volta a settimana, un file per ogni browser
// (radiotray-copia-<codice del browser>.json), così la copia di un browser non sostituisce quella di un altro ---
const AUTO_EVERY = 7 * DAY;
function deviceId() {
  let id = load("bak-device", "");
  if (!/^[a-z0-9]{6}$/.test(id)) {
    id = Math.random().toString(36).slice(2, 8).padEnd(6, "0");
    try { localStorage.setItem("bak-device", JSON.stringify(id)); } catch (e) { /* niente */ }
  }
  return id;
}
function deviceName() {
  const ua = navigator.userAgent;
  const os = /iPhone|iPad/.test(ua) ? "iPhone/iPad" : /Android/.test(ua) ? "Android" : /Mac/.test(ua) ? "Mac" : /Windows/.test(ua) ? "Windows" : /Linux/.test(ua) ? "Linux" : "computer";
  const br = /Edg\//.test(ua) ? "Edge" : /Firefox\//.test(ua) ? "Firefox" : /Chrome\//.test(ua) ? "Chrome" : /Safari\//.test(ua) ? "Safari" : "browser";
  return `${br} su ${os}`;
}
const autoFile = () => `radiotray-copia-${deviceId()}.json`;
const isCopy = name => /^radiotray-copia(-[a-z0-9]{6})?\.json$/.test(name);
async function gist(method, body) {
  const res = await fetch("https://api.github.com/gists/" + load("gh-gist", ""), { method, cache: "no-store",
    headers: { Authorization: "Bearer " + load("gh-token", ""), Accept: "application/vnd.github+json", ...(body ? { "Content-Type": "application/json" } : {}) },
    body: body ? JSON.stringify(body) : undefined });
  if (res.status === 401) throw new Error("la chiave di GitHub non è valida o è scaduta");
  if (!res.ok) throw new Error("GitHub ha risposto " + res.status);
  return res.json();
}
async function autoBackup(force = false) {
  if (!load("gh-token", "") || !load("gh-gist", "")) return;
  const last = load("bak-auto-last", "");
  if (!force && last && Date.now() - new Date(last) < AUTO_EVERY) return;
  try {
    const file = { ...backupFile(), device: { id: deviceId(), name: deviceName() } };
    await gist("PATCH", { files: { [autoFile()]: { content: JSON.stringify(file) } } });
    localStorage.setItem("bak-auto-last", JSON.stringify(new Date().toISOString()));
    localStorage.removeItem("bak-auto-error");
  } catch (e) {
    try { localStorage.setItem("bak-auto-error", JSON.stringify(e.message)); } catch (x) { /* niente */ }
  }
  renderAutoBackup();
  renderProblems();
}
// le copie nel Gist (una per browser, più quella di prima, unica): si sceglie quale ricaricare
let gistCopies = [];
async function listCopies() {
  const msg = document.getElementById("bakMsg"), box = document.getElementById("bakList");
  msg.textContent = "Leggo le copie dal Gist…";
  try {
    const g = await gist("GET");
    gistCopies = await Promise.all(Object.entries(g.files).filter(([n]) => isCopy(n)).map(async ([name, f]) => {
      const text = f.truncated && f.raw_url ? await (await fetch(f.raw_url)).text() : f.content;
      let file = null;
      try { file = JSON.parse(text); } catch (e) { /* copia rovinata */ }
      return { name, file };
    }));
    gistCopies = gistCopies.filter(c => c.file && c.file.data).sort((a, b) => String(b.file.created).localeCompare(String(a.file.created)));
    msg.textContent = "";
    if (!gistCopies.length) { box.innerHTML = `<p class="hint">Nel Gist non c'è ancora nessuna copia.</p>`; return; }
    const fmt = d => d ? new Intl.DateTimeFormat("it-IT", { day: "numeric", month: "long", hour: "2-digit", minute: "2-digit" }).format(new Date(d)) : "data sconosciuta";
    box.innerHTML = `<ul class="list">${gistCopies.map((c, i) => {
      const f = c.file, mine = f.device && f.device.id === deviceId();
      const who = f.device ? esc(f.device.name) + (mine ? " (questo browser)" : "") : "copia di prima (unica per tutti i browser)";
      return `<li><span class="when">${esc(fmt(f.created))}</span><span class="what">${who} <small>· ${Object.keys(f.data).length === 1 ? "1 voce" : Object.keys(f.data).length + " voci"}</small>
        <button type="button" data-copy="${i}">⬆ Ricarica</button></span></li>`;
    }).join("")}</ul>`;
  } catch (e) { msg.textContent = "Copie non lette: " + e.message; }
}
function renderAutoBackup() {
  const el = document.getElementById("bakAuto");
  if (!el) return;
  const on = load("gh-token", "") && load("gh-gist", ""), last = load("bak-auto-last", ""), err = load("bak-auto-error", "");
  const fmt = d => new Intl.DateTimeFormat("it-IT", { day: "numeric", month: "long", hour: "2-digit", minute: "2-digit" }).format(new Date(d));
  el.innerHTML = !on ? `Copia automatica: si attiva collegando la chiave di GitHub in <a href="../#brani">Palinsesti radio ▸ Brani ★</a>.`
    : `Copia automatica nel Gist ogni settimana, una per ogni browser (questo è «${esc(deviceName())}»)${last ? `: l'ultima di questo browser è del ${esc(fmt(last))}` : ""}${err ? ` · ⚠️ non riuscita (${esc(err)})` : ""}.
       <button type="button" id="bakNow">Fai ora</button> <button type="button" id="bakRestore">⬆ Ricarica da una copia nel Gist…</button>
       <span id="bakList"></span>`;
}

// --- avviso dei problemi: dati in ritardo, segnalazioni sui palinsesti, copie di sicurezza (i dettagli nella pagina Stato) ---
async function openIssues() {
  // le segnalazioni aperte su GitHub, rilette al massimo ogni ora
  const hit = load("st-issues", null);
  if (hit && Date.now() - hit.t < HOUR_MS) return hit.n;
  try {
    const list = await (await fetch("https://api.github.com/repos/paselsoft/radiotray-mac/issues?state=open&per_page=50", { cache: "no-store" })).json();
    const n = (Array.isArray(list) ? list : []).filter(i => !i.pull_request && /^Palinsesti da controllare/.test(i.title)).length;
    localStorage.setItem("st-issues", JSON.stringify({ t: Date.now(), n }));
    return n;
  } catch (e) { return hit ? hit.n : 0; }
}
const HOUR_MS = 3600000;
async function renderProblems() {
  const box = document.getElementById("problems"), out = [];
  const late = (iso, hours) => !iso || Date.now() - new Date(iso) > hours * HOUR_MS;
  const f = filmsLoaded || {};
  for (const [name, iso, hours] of [["guida TV", upcoming.generated, 3], ["palinsesti Rai", generated.rai, 3], ["puntate dei podcast", generated.podcast, 3],
                                    ["catalogo delle serie", catalog.generated, 30], ["catalogo dei film", f.generated, 30]])
    if (iso !== undefined && (iso || name !== "catalogo dei film" || filmsLoaded) && late(iso, hours)) out.push(`${name} in ritardo`);
  const issues = await openIssues();
  if (issues) out.push(issues === 1 ? "una segnalazione sui palinsesti" : `${issues} segnalazioni sui palinsesti`);
  const auto = load("gh-token", "") && load("gh-gist", "");
  if (auto && load("bak-auto-error", "")) out.push("copia automatica non riuscita");
  if (!auto) { const last = load("bak-last", ""); if (!last || late(last, 30 * 24)) out.push("copia di sicurezza da fare"); }
  box.hidden = !out.length;
  box.innerHTML = out.length ? `⚠️ ${out.length === 1 ? "Una cosa" : out.length + " cose"} da controllare: ${esc(out.join(", "))}. <a href="../stato/">Apri lo stato dei siti</a>` : "";
}

// --- avvio ---
function tick() {
  const now = rome();
  document.getElementById("clock").textContent = now.hhmm;
  const date = new Intl.DateTimeFormat("it-IT", { weekday: "long", day: "numeric", month: "long", timeZone: "UTC" }).format(new Date(now.day + "T12:00:00Z"));
  document.getElementById("date").textContent = date[0].toUpperCase() + date.slice(1);
  renderDial();
  renderRadio();
  renderPodcasts();
}
async function start() {
  await Promise.all([loadRadios().catch(() => {}), loadPodcasts(), loadCatalog(), loadUpcoming()]);
  tick();
  renderUpcoming();
  renderSeries();
  const filmsReady = renderFilms().then(renderUpcoming);   // con il catalogo dei film, i film della guida hanno la loro scheda
  const find = document.getElementById("find");
  find.addEventListener("input", renderFind);
  find.addEventListener("keydown", e => { if (e.key === "Escape") { find.value = ""; renderFind(); } });
  document.getElementById("found").addEventListener("click", e => { if (e.target.id === "findClear") { find.value = ""; renderFind(); find.focus(); } });
  document.getElementById("bakSave").addEventListener("click", backupSave);
  document.getElementById("copia").addEventListener("click", e => {
    if (e.target.id === "bakNow") autoBackup(true);
    if (e.target.id === "bakRestore") listCopies();
    const pick = e.target.closest("[data-copy]");
    if (pick) backupApply(gistCopies[Number(pick.dataset.copy)].file);
  });
  renderAutoBackup();
  autoBackup();
  filmsReady.then(renderProblems);
  document.getElementById("bakLoad").addEventListener("click", () => document.getElementById("bakFile").click());
  document.getElementById("bakFile").addEventListener("change", e => { if (e.target.files[0]) backupLoad(e.target.files[0]); e.target.value = ""; });
  setInterval(tick, 60000);
  setInterval(renderSeries, 30 * 60000);
  // tornando sulla pagina (per esempio dopo aver segnato qualcosa su un altro sito) si ridisegna tutto
  document.addEventListener("visibilitychange", () => { if (!document.hidden) { tick(); renderUpcoming(); renderSeries(); renderFilms(); renderProblems(); } });
  setInterval(renderUpcoming, 5 * 60000);   // "in onda" e le messe in onda già passate
  setInterval(() => loadUpcoming().then(() => { renderUpcoming(); renderDial(); }), 60 * 60000);
}
start();
