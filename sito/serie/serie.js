// Serie TV: le serie italiane e i programmi di RaiPlay. Il catalogo (catalogo.json) lo prepara GitHub una volta al
// giorno; stagioni ed episodi si leggono da RaiPlay quando si apre una scheda. Il video si guarda su RaiPlay.
"use strict";

const RAI = "https://www.raiplay.it";
let catalog = { fasce: [], titles: {} };
const FASCE_SHOWN = 12;   // titoli per fascia prima di "Mostra tutti"

const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
// immagini di RaiPlay rimpicciolite dal suo servizio (gli originali sono di 2048 pixel)
const img = (path, width = 400) => path ? `${RAI}/resizegd/${width}x-${path}` : "";
function load(key, fallback) { try { const v = localStorage.getItem(key); return v === null ? fallback : JSON.parse(v); } catch (e) { return fallback; } }
function save(key, value) { try { localStorage.setItem(key, JSON.stringify(value)); } catch (e) { /* niente */ } }

// --- stato: serie seguite ed episodi visti ({id: {on, t}}: per ogni voce vince la modifica più recente) ---
const state = { follow: load("tv-follow", {}), seen: load("tv-seen", {}), fav: load("tv-fav", {}) };
const isFav = id => !!(state.fav[id] && state.fav[id].on);
const known = load("tv-known", {});       // id dell'episodio → quando è comparso la prima volta (0 = c'era già)
const checked = load("tv-checked", {});   // serie seguite già controllate almeno una volta su questo dispositivo
const following = id => !!(state.follow[id] && state.follow[id].on);
const isSeen = epId => !!(state.seen[epId] && state.seen[epId].on);
function setFlag(map, key, on) { map[key] = { on, t: Date.now() }; saveState(); }
function saveState() {
  save("tv-follow", state.follow); save("tv-seen", state.seen); save("tv-fav", state.fav);
  scheduleSync(4000);
}
const epId = e => String(e.id || e.path_id || "").replace(/^ContentItem-/, "");

// episodi di una stagione: da RaiPlay, tenuti un'ora in questo browser (solo i campi che servono)
const setCache = new Map();
async function episodesOf(path, maxAge = 3600000) {
  const hit = setCache.get(path) || load("tv-set:" + path, null);
  if (hit && Date.now() - hit.t < maxAge) { setCache.set(path, hit); return hit.items; }
  const res = await fetch(RAI + path);
  if (!res.ok) throw new Error("RaiPlay ha risposto " + res.status);
  const items = ((await res.json()).items || []).map(e => ({
    id: epId(e), season: e.season || "", episode: e.episode || "", episode_title: e.episode_title || "", name: e.name || e.toptitle || "",
    duration_in_minutes: e.duration_in_minutes || "", forma: e.forma || "", description: String(e.description || "").slice(0, 400),
    weblink: e.weblink || e.path_id || "", image: (e.images && (e.images.landscape || e.images.landscape43)) || "",
    ends: (e.availabilities && e.availabilities.expiration_date_iso) || "",
    login_required: e.login_required === true || e.login_required === "True" }));
  const entry = { t: Date.now(), items };
  setCache.set(path, entry);
  save("tv-set:" + path, entry);
  return items;
}

// --- scadenza: fino a quando un episodio resta su RaiPlay (la dà solo per alcuni). I giorni si contano sul calendario italiano ---
const END_DAYS = 30, END_SOON = 7, END_ALERT = 3;
const endDate = e => new Date(String(e.ends || "").replace(/([+-]\d\d)(\d\d)$/, "$1:$2"));   // "+0000" non piace a tutti i browser
const romeDay = d => new Intl.DateTimeFormat("en-CA", { timeZone: "Europe/Rome", year: "numeric", month: "2-digit", day: "2-digit" }).format(d);
function daysLeft(e) {
  const d = endDate(e);
  if (!(d > Date.now())) return Infinity;
  return Math.round((new Date(romeDay(d)) - new Date(romeDay(new Date()))) / 86400000);
}
function endText(e) {
  const n = daysLeft(e), f = o => new Intl.DateTimeFormat("it-IT", { timeZone: "Europe/Rome", ...o }).format(endDate(e));
  return n === 0 ? "ultimo giorno" : n === 1 ? "fino a domani" : n < 7 ? "fino a " + f({ weekday: "long", day: "numeric" })
    : ("fino al " + f({ day: "numeric", month: "long" })).replace(/al 1 /, "al 1° ").replace(/al (8|11) /, "all'$1 ");
}
// gli episodi non visti che stanno per scadere, uno per titolo (il primo che scade) con quanti altri lo seguono: molti programmi
// tengono ogni puntata solo due settimane, quindi per loro si guardano i prossimi 7 giorni e per le serie 30
function endingByTitle(eps) {
  const out = new Map();
  for (const e of eps) {
    const t = catalog.titles[e.title], n = daysLeft(e);
    if (!t || isSeen(e.id) || n > (t.kind === "serie" ? END_DAYS : END_SOON)) continue;
    const x = out.get(e.title);
    if (!x) out.set(e.title, { e, more: 0 });
    else { x.more++; if (n < daysLeft(x.e)) x.e = e; }
  }
  return [...out.values()].sort((a, b) => daysLeft(a.e) - daysLeft(b.e));
}
function moreText(x) {
  const serie = catalog.titles[x.e.title].kind === "serie";
  return !x.more ? "" : (x.more === 1 ? (serie ? "un altro" : "un'altra") : `${serie ? "altri" : "altre"} ${x.more}`) + ` in scadenza entro ${serie ? END_DAYS : END_SOON} giorni`;
}

// gli episodi da seguire di un titolo: per le serie tutte le stagioni (in ordine), per i programmi le puntate più recenti
async function followedEpisodes(id, maxAge) {
  const t = catalog.titles[id];
  if (!t || !t.blocks.length) return [];
  const [bi] = defaultSet(t);
  const sets = t.kind === "serie" ? t.blocks[bi].sets : t.blocks[bi].sets.slice(0, 1);
  // per le serie le stagioni vecchie non cambiano: si rilegge spesso solo l'ultima
  const lists = await Promise.all(sets.map((s, i) => episodesOf(s.path, i === sets.length - 1 || t.kind !== "serie" ? maxAge : undefined).catch(() => [])));
  const items = lists.flat().map(e => ({ ...e, title: id }));
  // episodi mai visti prima su questo dispositivo: "nuovi" se arrivati dopo il primo controllo della serie
  const now = Date.now();
  for (const e of items) if (!(e.id in known)) known[e.id] = checked[id] ? now : 0;
  checked[id] = true;
  save("tv-known", known); save("tv-checked", checked);
  return items;
}

// --- anni: quelli in cui un titolo (o una stagione) ha avuto episodi pubblicati su RaiPlay ---
const THIS_YEAR = new Date().getFullYear();
const OLD = 2015;   // "Prima del 2015"
const yearsText = ys => !ys || !ys.length ? "" : ys[0] === ys[ys.length - 1] ? String(ys[0]) : `${ys[0]}–${ys[ys.length - 1]}`;
// il valore del filtro ("", "2026", "old") → l'anno da cercare, oppure null per "tutti"
// "now" = l'anno in corso: dal 1° gennaio diventa da solo il nuovo anno
function yearMatch(ys, value) {
  if (!value) return true;
  if (value === "old") return (ys || []).some(y => y < OLD);
  return (ys || []).includes(value === "now" ? THIS_YEAR : Number(value));
}
const yearFilterOf = kind => { const v = load("tv-year-" + kind, ""); return v === String(THIS_YEAR) ? "now" : v; };
const yearLabel = v => v === "old" ? `prima del ${OLD}` : v === "now" ? `in onda nel ${THIS_YEAR}` : v;

// --- elenchi ---
// --- a che punto sei: visti / episodi, per i titoli che segui o di cui hai visto almeno un episodio ---
const progress = new Map();   // id → {seen, total}
let progressStale = true, progressLoading = null;
// episodio → titolo, dalle stagioni già lette in questo browser (tv-set:/programmi/<id>/…)
function episodeTitles() {
  const map = new Map();
  try {
    for (let i = 0; i < localStorage.length; i++) {
      const k = localStorage.key(i), m = /^tv-set:\/programmi\/([^/]+)\//.exec(k || "");
      const v = m && load(k, null);
      if (v && v.items) for (const e of v.items) map.set(e.id, m[1]);
    }
  } catch (e) { /* niente */ }
  return map;
}
function computeProgress() {
  if (!progressStale) return Promise.resolve();
  if (progressLoading) return progressLoading;
  progressLoading = (async () => {
    const owner = episodeTitles(), ids = new Set(Object.keys(state.follow).filter(following));
    for (const [ep, f] of Object.entries(state.seen)) if (f && f.on && owner.has(ep)) ids.add(owner.get(ep));
    const fresh = new Map();
    await Promise.all([...ids].filter(id => catalog.titles[id]).map(async id => {
      const t = catalog.titles[id], [bi] = defaultSet(t), block = t.blocks[bi];
      if (!block) return;
      const eps = (await Promise.all(block.sets.map(s => episodesOf(s.path).catch(() => [])))).flat();
      if (eps.length) fresh.set(id, { seen: eps.filter(e => isSeen(e.id)).length, total: eps.length });
    }));
    progress.clear();
    for (const [k, v] of fresh) progress.set(k, v);
    progressStale = false;
    progressLoading = null;
  })();
  return progressLoading;
}
// "new" (mai iniziata), "started" (a metà), "done" (vista tutta)
function watchStatus(id) {
  const p = progress.get(id);
  return !p || !p.seen ? "new" : p.seen >= p.total ? "done" : "started";
}
const watchOf = kind => load("tv-watch-" + kind, "");
const WATCH_NAMES = { todo: "da vedere o da finire", started: "iniziate, da finire", done: "già viste" };
function watchMatch(id, value) {
  if (!value) return true;
  const s = watchStatus(id);
  return value === "todo" ? s !== "done" : s === value;
}

function card(id) {
  const t = catalog.titles[id];
  if (!t) return "";
  const meta = [yearsText(t.years) || t.year, t.seasons > 1 ? `${t.seasons} stagioni` : "", t.channel, t.genres[0]].filter(Boolean).join(" · ");
  const p = progress.get(id), status = watchStatus(id);
  const badge = status === "done" ? `<span class="wbadge done">✓ vista</span>` : status === "started" ? `<span class="wbadge">visti ${p.seen} di ${p.total}</span>` : "";
  return `<a class="card${status === "done" ? " watched" : ""}" href="#t=${encodeURIComponent(id)}">${starHtml(id)}
    ${t.image ? `<img src="${esc(img(t.image))}" alt="" loading="lazy" referrerpolicy="no-referrer">` : `<span class="noimg">📺</span>`}
    <b>${esc(t.title)}</b><small>${esc(meta)}</small>${badge}</a>`;
}

// ☆/★ sulla locandina: un clic aggiunge o toglie dai preferiti (senza aprire la scheda)
const starHtml = id => `<button type="button" class="star${isFav(id) ? " on" : ""}" data-fav="${esc(id)}" title="${isFav(id) ? "Togli dai preferiti" : "Aggiungi ai preferiti"}"
  aria-label="${isFav(id) ? "Togli dai preferiti" : "Aggiungi ai preferiti"}">${isFav(id) ? "★" : "☆"}</button>`;
const favOnly = where => load("tv-favonly-" + where, false);
const favIds = kind => Object.keys(state.fav).filter(id => isFav(id) && catalog.titles[id] && (!kind || catalog.titles[id].kind === kind))
  .sort((a, b) => catalog.titles[a].title.localeCompare(catalog.titles[b].title, "it"));

function genresOf(kind) {
  const count = new Map();
  for (const t of Object.values(catalog.titles)) if (t.kind === kind) for (const g of t.genres) count.set(g, (count.get(g) || 0) + 1);
  return [...count.keys()].sort((a, b) => a.localeCompare(b, "it"));
}

// ordinamento: "fasce" (come RaiPlay), "recenti" (episodio più recente), "az", "stagioni"
const sortOf = kind => load("tv-sort-" + kind, "fasce");
function sortIds(ids, how) {
  const T = catalog.titles, byTitle = (a, b) => T[a].title.localeCompare(T[b].title, "it");
  const lastOf = t => t.last || (t.years && t.years.length ? t.years[t.years.length - 1] + "-00" : "");
  if (how === "recenti") return ids.sort((a, b) => lastOf(T[b]).localeCompare(lastOf(T[a])) || byTitle(a, b));
  if (how === "stagioni") return ids.sort((a, b) => (T[b].seasons || 0) - (T[a].seasons || 0) || byTitle(a, b));
  return ids.sort(byTitle);
}
const SORT_NAMES = { recenti: "usciti di recente", az: "dalla A alla Z", stagioni: "più stagioni" };

function renderKind(kind) {
  const list = document.getElementById(kind + "List"), select = document.getElementById(kind === "serie" ? "genreSerie" : "genreProgrammi");
  const genre = select.value, year = yearFilterOf(kind), onlyFav = favOnly(kind), sort = sortOf(kind), watch = watchOf(kind);
  if (watch && progressStale) {   // prima si guarda a che punto sei (dalle stagioni, quasi sempre già nel browser)
    list.innerHTML = `<p class="hint">Controllo gli episodi che hai visto…</p>`;
    computeProgress().then(() => renderKind(kind));
    return;
  }
  if (genre || year || onlyFav || sort !== "fasce" || watch) {
    // genere e/o anno: tutti i titoli che corrispondono; con un anno, prima quelli usciti più di recente
    const ids = Object.keys(catalog.titles).filter(id => {
      const t = catalog.titles[id];
      return t.kind === kind && (!genre || t.genres.includes(genre)) && yearMatch(t.years, year) && (!onlyFav || isFav(id)) && watchMatch(id, watch);
    });
    sortIds(ids, sort === "fasce" ? "az" : sort);
    const label = [onlyFav ? "Preferiti" : "", genre, yearLabel(year), WATCH_NAMES[watch] || ""].filter(Boolean).join(" · ")
      || (kind === "serie" ? "Tutte le serie" : "Tutti i programmi");
    const sortLabel = sort !== "fasce" && sort !== "az" ? ` · ${SORT_NAMES[sort]}` : "";
    list.innerHTML = `<section class="fascia"><h2>${esc(label)} (${ids.length})${esc(sortLabel)}</h2>${ids.length ? `<div class="cards">${ids.map(card).join("")}</div>`
      : `<p class="hint">${onlyFav && !favIds(kind).length ? "Nessun preferito: premi ☆ su una locandina o nella scheda." : "Nessun titolo."}</p>`}</section>`;
    return;
  }
  // le fasce di RaiPlay (Top 10, Da non perdere, …), poi tutti i titoli dalla A alla Z
  const all = Object.keys(catalog.titles).filter(id => catalog.titles[id].kind === kind)
    .sort((a, b) => catalog.titles[a].title.localeCompare(catalog.titles[b].title, "it"));
  const favs = favIds(kind);
  const fasce = (favs.length ? [{ name: `I tuoi preferiti (${favs.length})`, ids: favs, all: true }] : [])
    .concat(catalog.fasce.filter(f => f.kind === kind), [{ name: `Tutti dalla A alla Z (${all.length})`, ids: all, all: true }]);
  list.innerHTML = fasce.map((f, i) => `<section class="fascia"><h2>${esc(f.name)}</h2>
    <div class="cards">${f.ids.slice(0, f.all ? 1e9 : FASCE_SHOWN).map(card).join("")}</div>
    ${!f.all && f.ids.length > FASCE_SHOWN ? `<button class="more" data-more="${kind}:${i}">Mostra tutti (${f.ids.length})</button>` : ""}</section>`).join("");
}

function fillGenres() {
  for (const [kind, id] of [["serie", "genreSerie"], ["programmi", "genreProgrammi"]]) {
    const select = document.getElementById(id);
    select.innerHTML = `<option value="">tutti</option>` + genresOf(kind).map(g => `<option>${esc(g)}</option>`).join("");
    select.value = load("tv-genre-" + kind, "");
    if (select.selectedIndex < 0) select.value = "";
    select.addEventListener("change", () => { save("tv-genre-" + kind, select.value); renderKind(kind); });
    // anno: quest'anno in cima, poi gli anni in cui c'è almeno un titolo, fino al 2015, poi "prima"
    const yearSel = document.getElementById(kind === "serie" ? "yearSerie" : "yearProgrammi");
    const years = new Set();
    for (const t of Object.values(catalog.titles)) if (t.kind === kind) for (const y of t.years || []) if (y >= OLD && y <= THIS_YEAR) years.add(y);
    yearSel.innerHTML = `<option value="">tutti</option><option value="now">in onda quest'anno (${THIS_YEAR})</option>`
      + [...years].filter(y => y !== THIS_YEAR).sort((a, b) => b - a).map(y => `<option>${y}</option>`).join("")
      + `<option value="old">prima del ${OLD}</option>`;
    yearSel.value = yearFilterOf(kind);
    if (yearSel.selectedIndex < 0) yearSel.value = "";
    yearSel.addEventListener("change", () => { save("tv-year-" + kind, yearSel.value); renderKind(kind); });
    const sortSel = document.getElementById(kind === "serie" ? "sortSerie" : "sortProgrammi");
    sortSel.value = sortOf(kind);
    if (sortSel.selectedIndex < 0) sortSel.value = "fasce";
    sortSel.addEventListener("change", () => { localStorage.setItem("tv-sort-" + kind, JSON.stringify(sortSel.value)); renderKind(kind); });
    const watchSel = document.getElementById(kind === "serie" ? "watchSerie" : "watchProgrammi");
    watchSel.value = watchOf(kind);
    if (watchSel.selectedIndex < 0) watchSel.value = "";
    watchSel.addEventListener("change", () => { localStorage.setItem("tv-watch-" + kind, JSON.stringify(watchSel.value)); renderKind(kind); });
    const favBox = document.getElementById(kind === "serie" ? "favSerie" : "favProgrammi");
    favBox.checked = favOnly(kind);
    favBox.addEventListener("change", () => { save("tv-favonly-" + kind, favBox.checked); renderKind(kind); });
  }
}

function renderSearch() {
  const q = document.getElementById("q").value.trim().toLowerCase();
  const out = document.getElementById("results"), onlyFav = favOnly("cerca");
  if (q.length < 2 && !onlyFav) { out.innerHTML = `<p class="hint">Scrivi almeno due lettere.</p>`; return; }
  if (q.length < 2) {   // solo preferiti, senza testo: tutti i preferiti
    const ids = favIds("");
    out.innerHTML = ids.length ? ids.map(card).join("") : `<p class="hint">Nessun preferito: premi ☆ su una locandina o nella scheda.</p>`;
    return;
  }
  const words = q.split(/\s+/);
  const ids = Object.keys(catalog.titles).filter(id => {
    const t = catalog.titles[id];
    if (onlyFav && !isFav(id)) return false;
    const text = [t.title, t.actors, t.presenter, t.direction, t.genres.join(" "), t.description, t.vanity].join(" ").toLowerCase();
    return words.every(w => text.includes(w));
  }).sort((a, b) => {
    const ta = catalog.titles[a].title.toLowerCase().includes(q) ? 0 : 1, tb = catalog.titles[b].title.toLowerCase().includes(q) ? 0 : 1;
    return ta - tb || catalog.titles[a].title.localeCompare(catalog.titles[b].title, "it");
  });
  out.innerHTML = ids.length ? ids.slice(0, 120).map(card).join("") : `<p class="hint">Nessun titolo trovato.</p>`;
}

// --- scheda ---
let lastView = "serie";
let openedHere = false;   // scheda aperta da un elenco di questa pagina (Indietro = torna all'elenco)
function defaultSet(t) {
  // il blocco degli episodi o delle puntate se c'è; per le serie l'ultima stagione, per i programmi la più recente (la prima)
  const bi = Math.max(0, t.blocks.findIndex(b => /episodi|puntate/i.test(b.name)));
  const sets = (t.blocks[bi] || { sets: [] }).sets;
  const si = t.kind === "serie" ? Math.max(0, sets.length - 1) : 0;
  // con il filtro su un anno: la stagione di quell'anno (prima nel blocco degli episodi, poi negli altri)
  const year = yearFilterOf(t.kind);
  if (year) {
    for (const b of [bi, ...t.blocks.map((x, i) => i).filter(i => i !== bi)]) {
      const hits = t.blocks[b].sets.map((s, i) => i).filter(i => yearMatch(t.blocks[b].sets[i].years, year));
      if (hits.length) return [b, t.kind === "serie" ? hits[hits.length - 1] : hits[0]];
    }
  }
  return [bi, si];
}

function renderTitle(id, bi, si) {
  const t = catalog.titles[id], box = document.getElementById("scheda");
  if (!t) { box.innerHTML = `<button class="back" data-back="1">← Indietro</button><p class="hint">Titolo non trovato nel catalogo.</p>`; return; }
  if (bi === undefined) [bi, si] = defaultSet(t);
  const block = t.blocks[bi], set = block && block.sets[si];
  const meta = [t.typology, yearsText(t.years) || t.year, t.channel, t.seasons ? `${t.seasons} stagioni` : ""].filter(Boolean).join(" · ");
  const year = yearFilterOf(t.kind), onlyYear = !!year && load("tv-only-year", false);
  const yearName = year === "old" ? `prima del ${OLD}` : `del ${year === "now" ? THIS_YEAR : year}`;
  const showSet = s => !onlyYear || yearMatch(s.years, year);
  const credits = [t.presenter && `Con ${t.presenter}`, t.actors && `Interpreti: ${t.actors}`, t.direction && `Regia: ${t.direction}`].filter(Boolean);
  box.innerHTML = `<button class="back" data-back="1">← ${lastView === "programmi" ? "Programmi" : lastView === "cerca" ? "Cerca" : "Serie italiane"}</button>
    <div class="head">
      ${t.image ? `<img src="${esc(img(t.image, 800))}" alt="" referrerpolicy="no-referrer">` : ""}
      <div><h2>${esc(t.title)}</h2><div class="meta">${esc(meta)}${t.genres.length ? " · " + esc(t.genres.join(", ")) : ""}</div>
        ${t.vanity ? `<p class="vanity">${esc(t.vanity)}</p>` : ""}
        ${t.description ? `<p>${esc(t.description)}</p>` : ""}
        ${credits.map(c => `<p class="credits">${esc(c)}</p>`).join("")}
        <div class="headact"><button type="button" class="follow${following(id) ? " on" : ""}" data-follow="${esc(id)}">${following(id) ? "✓ La segui" : "+ Segui"}</button>
        <button type="button" class="favbtn${isFav(id) ? " on" : ""}" data-fav="${esc(id)}">${isFav(id) ? "★ Preferita" : "☆ Preferita"}</button>
        <a class="raiplay" href="${RAI}/programmi/${encodeURIComponent(id)}" target="_blank" rel="noopener">Apri su RaiPlay</a></div></div>
    </div>
    ${t.blocks.length ? `<div class="blocks">${t.blocks.length > 1 ? `<select id="blockSel" aria-label="Sezione">${t.blocks.map((b, i) =>
        `<option value="${i}"${i === bi ? " selected" : ""}>${esc(b.name)}${b.sets.every(x => x.fresh) ? " · nuova" : ""}</option>`).join("")}</select>` : `<b>${esc(block.name)}</b>`}
      ${year ? `<label class="hint onlyyear"><input type="checkbox" id="onlyYear"${onlyYear ? " checked" : ""}> Solo le stagioni ${esc(yearName)}</label>` : ""}
      <div class="sets">${block.sets.map((s, i) => showSet(s) || i === si ? `<button data-set="${i}" aria-pressed="${i === si}"${yearMatch(s.years, year) && year ? ' class="inyear"' : ""}>${esc(s.name)}${
        s.years && s.years.length && !/\d{4}/.test(s.name) ? ` · ${esc(yearsText(s.years))}` : ""}${s.count ? ` (${s.count})` : ""}${s.fresh ? ` <span class="newset">nuova</span>` : ""}</button>` : "").join("")}</div></div>
    <div id="eps" class="eps"><p class="hint">Caricamento degli episodi da RaiPlay…</p></div>`
    : `<p class="hint">Nessun episodio su RaiPlay.</p>`}`;
  box.dataset.id = id;
  box.dataset.block = bi;
  box.dataset.set = si;
  const sel = document.getElementById("blockSel");
  if (sel) sel.addEventListener("change", () => renderTitle(id, Number(sel.value), defaultSetIn(t, Number(sel.value))));
  const only = document.getElementById("onlyYear");
  if (only) only.addEventListener("change", () => { save("tv-only-year", only.checked); renderTitle(id, bi, si); });
  if (set) loadSet(set.path);
}
// le sezioni (stagioni, speciali…) si rileggono da RaiPlay all'apertura della scheda: una sezione aggiunta dopo il
// catalogo del giorno compare subito (senza gli anni, che arrivano con il catalogo del giorno dopo)
const liveChecked = new Set();
async function refreshBlocks(id) {
  const t = catalog.titles[id];
  if (!t || liveChecked.has(id)) return;
  liveChecked.add(id);
  let d;
  try {
    const res = await fetch(`${RAI}/programmi/${encodeURIComponent(id)}.json`);
    if (!res.ok) return;
    d = await res.json();
  } catch (e) { return; }
  const known = new Map();
  for (const b of t.blocks) for (const s of b.sets) known.set(s.path, s);
  const blocks = (d.blocks || []).map(b => ({ name: String(b.name || "Video").trim(), sets: (b.sets || [])
    .filter(s => String(s.path_id || "").startsWith("/programmi/"))
    .map(s => {
      const old = known.get(s.path_id), count = (s.episode_size && s.episode_size.number) || 0;
      return old ? { ...old, count: count || old.count } : { name: String(s.name || "Video").trim(), path: s.path_id, count, years: [], fresh: true };
    }) })).filter(b => b.sets.length);
  const shape = bs => JSON.stringify(bs.map(b => [b.name, b.sets.map(s => [s.path, s.count])]));
  if (!blocks.length || shape(blocks) === shape(t.blocks)) return;
  // la sezione aperta resta aperta (cercata per indirizzo), se c'è ancora
  const box = document.getElementById("scheda");
  const open = box.dataset.id === id && t.blocks[box.dataset.block] && t.blocks[box.dataset.block].sets[box.dataset.set];
  t.blocks = blocks;
  if (box.hidden || box.dataset.id !== id) return;
  let bi, si;
  if (open) blocks.forEach((b, i) => b.sets.forEach((x, j) => { if (x.path === open.path) { bi = i; si = j; } }));
  renderTitle(id, bi, si);
}
const defaultSetIn = (t, bi) => t.kind === "serie" ? Math.max(0, t.blocks[bi].sets.length - 1) : 0;

let setToken = 0;
async function loadSet(path) {
  const token = ++setToken, out = document.getElementById("eps");
  let items;
  try {
    items = await episodesOf(path);
  } catch (e) {
    if (token === setToken) out.innerHTML = `<p class="hint">Episodi non letti (${esc(e.message)}). <a href="${RAI}${esc(path.replace(/\.json$/, ""))}" target="_blank" rel="noopener">Apri su RaiPlay</a></p>`;
    return;
  }
  if (token !== setToken) return;
  if (!items.length) { out.innerHTML = `<p class="hint">Nessun episodio in questa sezione.</p>`; return; }
  const id = document.getElementById("scheda").dataset.id;
  const allSeen = items.every(e => isSeen(e.id));
  out.innerHTML = `<div class="setact"><button type="button" class="seenbtn" data-seenall="${allSeen ? "0" : "1"}">${allSeen ? "↺ Segna tutta la sezione da vedere" : "✓ Segna tutta la sezione come vista"}</button></div>`
    + items.map(e => episodeHtml({ ...e, title: id })).join("");
  out.dataset.path = path;
}

function epTitle(e) {
  const se = e.season && e.episode ? `S${e.season} E${e.episode} · ` : "";
  return e.episode_title && se ? se + e.episode_title : e.name || "Episodio";
}
const epLink = e => RAI + String(e.weblink || "").replace(/\.json$/, ".html").replace(/^(?!.*\.html$)(.*)$/, "$1.html");

/** withTitle: il nome della serie sopra l'episodio (nelle liste di "Le mie serie") */
function episodeHtml(e, withTitle = false, note = "") {
  const meta = [e.duration_in_minutes, e.forma && e.forma !== "Integrale" ? e.forma : ""].filter(Boolean).join(" · ");
  const seen = isSeen(e.id), t = catalog.titles[e.title];
  const fresh = !seen && known[e.id] > 0 && Date.now() - known[e.id] < 30 * 86400000;
  return `<article class="ep${seen ? " seen" : ""}" data-ep="${esc(e.id)}">
    ${e.image ? `<img src="${esc(img(e.image, 400))}" alt="" loading="lazy" referrerpolicy="no-referrer">` : `<span></span>`}
    <div>${withTitle && t ? `<a class="eshow" href="#t=${encodeURIComponent(e.title)}">${esc(t.title)}</a>` : ""}
      <div class="etitle">${fresh ? `<span class="new">● nuovo</span> ` : ""}${esc(epTitle(e))}</div>
      <div class="emeta">${esc(meta)}${seen ? " · ✓ visto" : ""}${!seen && daysLeft(e) <= END_DAYS ? `${meta ? " · " : ""}<span class="ending">${esc(endText(e))}</span>` : ""}${note ? ` · ${esc(note)}` : ""}</div>
      ${e.description ? `<p class="edesc">${esc(e.description)}</p>` : ""}
      <div class="eact"><a class="watch" href="${esc(epLink(e))}" target="_blank" rel="noopener">▶ Guarda su RaiPlay</a>
        <button type="button" class="seenbtn${seen ? " on" : ""}" data-seen="${esc(e.id)}">${seen ? "↺ Da vedere" : "✓ Visto"}</button>${e.login_required
        ? `<span class="lock" title="RaiPlay chiede l'accesso con il tuo account">🔒 con accesso</span>` : ""}</div></div></article>`;
}

// --- Le mie serie: nuovi episodi e prossimo episodio di ogni serie seguita ---
let mineToken = 0;
async function renderMine() {
  const box = document.getElementById("mineList"), token = ++mineToken;
  const ids = Object.keys(state.follow).filter(id => following(id) && catalog.titles[id])
    .sort((a, b) => state.follow[b].t - state.follow[a].t);
  renderSync();
  if (!ids.length) {
    box.innerHTML = `<p class="hint">Non segui ancora niente: apri una serie o un programma e premi <b>+ Segui</b>.</p>`;
    return;
  }
  if (!box.innerHTML.trim()) box.innerHTML = `<p class="hint">Controllo gli episodi su RaiPlay…</p>`;
  const all = await Promise.all(ids.map(id => followedEpisodes(id).catch(() => [])));
  if (token !== mineToken) return;
  const now = Date.now();
  const fresh = all.flat().filter(e => !isSeen(e.id) && known[e.id] > 0 && now - known[e.id] < 30 * 86400000)
    .sort((a, b) => known[b.id] - known[a.id]);
  const hideDone = load("tv-hide-done", false), compact = load("tv-compact", false), only = load("tv-mine-kind", "");
  const hidden = { serie: 0, programmi: 0 }, rows = { serie: [], programmi: [] };
  ids.forEach((id, i) => {
    const t = catalog.titles[id], eps = all[i];
    const seenCount = eps.filter(e => isSeen(e.id)).length;
    let next;
    if (t.kind === "serie") {
      // dopo l'ultimo visto; se non ne hai visto nessuno, il primo
      let last = -1;
      eps.forEach((e, k) => { if (isSeen(e.id)) last = k; });
      next = eps.slice(last + 1).find(e => !isSeen(e.id)) || eps.find(e => !isSeen(e.id));
    } else next = eps.find(e => !isSeen(e.id));   // programmi: la puntata più recente non vista
    if (hideDone && eps.length && !next) { hidden[t.kind]++; return; }   // viste tutte: nascoste se richiesto
    const head = `<a class="minehead" href="#t=${encodeURIComponent(id)}">${t.image ? `<img src="${esc(img(t.image, 400))}" alt="" loading="lazy" referrerpolicy="no-referrer">` : ""}
        <span><b>${esc(t.title)}</b><small>${eps.length ? `visti ${seenCount} di ${eps.length}` : "episodi non letti"}</small></span></a>`;
    const label = t.kind === "serie" ? "Prossimo episodio" : "Ultima puntata da vedere";
    if (compact) {
      // una riga per titolo: copertina piccola, nome, prossimo episodio e i due pulsanti
      rows[t.kind].push(`<section class="mine compact">${head}
        ${next ? `<div class="cnext" data-ep="${esc(next.id)}"><span class="hint">${label}:</span> <b>${esc(epTitle(next))}</b>
          <span class="eact"><a class="watch" href="${esc(epLink(next))}" target="_blank" rel="noopener">▶ Guarda</a>
          <button type="button" class="seenbtn" data-seen="${esc(next.id)}">✓ Visto</button></span></div>`
          : `<div class="cnext hint">${eps.length ? "✓ Visto tutto" : ""}</div>`}</section>`);
      return;
    }
    rows[t.kind].push(`<section class="mine">${head}
      ${next ? `<div class="minenext"><div class="hint">${label}</div>${episodeHtml(next)}</div>`
             : `<p class="hint">${eps.length ? "✓ Hai visto tutto quello che c'è su RaiPlay." : ""}</p>`}</section>`);
  });
  // serie e programmi in due gruppi; un gruppo senza titoli seguiti non compare
  const group = (kind, title) => {
    const n = rows[kind].length, h = hidden[kind];
    if (!n && !h) return "";
    const hideNote = h ? ` · ${h === 1 ? `1 nascost${kind === "serie" ? "a" : "o"} perché vist${kind === "serie" ? "a" : "o"} tutt${kind === "serie" ? "a" : "o"}`
                                       : `${h} nascost${kind === "serie" ? "e" : "i"} perché vist${kind === "serie" ? "e" : "i"} tutt${kind === "serie" ? "e" : "i"}`}` : "";
    return `<h2 class="sub">${title} (${n}${hideNote})</h2>${rows[kind].join("") || `<p class="hint">Tutti visti.</p>`}`;
  };
  // in cima: Tutto / Serie / Programmi (con quanti ne segui) e la vista compatta
  const count = k => rows[k].length + hidden[k];
  const seg = (v, text) => `<button type="button" data-minekind="${v}" aria-pressed="${only === v}">${text}</button>`;
  const bar = `<div class="minebar"><div class="seg" role="group" aria-label="Mostra">${seg("", `Tutto (${count("serie") + count("programmi")})`)}${
    seg("serie", `Serie (${count("serie")})`)}${seg("programmi", `Programmi (${count("programmi")})`)}</div>
    <label class="hint favonly"><input type="checkbox" id="compactBox"${compact ? " checked" : ""}> Vista compatta</label></div>`;
  const ofKind = e => !only || (catalog.titles[e.title] || {}).kind === only;
  const ending = endingByTitle(all.flat().filter(ofKind));
  const shownFresh = fresh.filter(ofKind);
  box.innerHTML = bar + (ending.length ? `<h2 class="sub">Da vedere prima che scadano</h2><div class="eps">${ending.map(x =>
      episodeHtml(x.e, true, moreText(x))).join("")}</div>` : "")
    + (shownFresh.length ? `<h2 class="sub">Nuovi episodi (${shownFresh.length})</h2><div class="eps">${shownFresh.slice(0, 20).map(e => episodeHtml(e, true)).join("")}</div>` : "")
    + (only !== "programmi" ? group("serie", "Le mie serie") : "") + (only !== "serie" ? group("programmi", "I miei programmi") : "");
  document.getElementById("compactBox").addEventListener("change", e => { save("tv-compact", e.target.checked); renderMine(); });
}

// --- avvisi: una notifica del browser per ogni episodio nuovo delle serie seguite (con il sito aperto) ---
const ALERT_EVERY = 30 * 60000;   // ogni mezz'ora si guarda su RaiPlay
const notified = new Set(load("tv-notified", []));
const alertsOn = () => load("tv-alerts", false) && "Notification" in window && Notification.permission === "granted";
const freshEpisodes = eps => eps.filter(e => !isSeen(e.id) && known[e.id] > 0 && Date.now() - known[e.id] < 30 * 86400000);

// serie seguite (non i programmi, che scadono di continuo) con un episodio non visto che scade entro tre giorni: un avviso a settimana per serie
function checkEnding(eps) {
  const told = load("tv-endnotified", {}), now = Date.now();
  const due = endingByTitle(eps).filter(({ e }) => catalog.titles[e.title].kind === "serie" && daysLeft(e) <= END_ALERT && !(now - (told[e.title] || 0) < 7 * 86400000));
  for (const { e } of due) {
    told[e.title] = now;
    const n = new Notification("In scadenza: " + catalog.titles[e.title].title, { body: `${epTitle(e)}, su RaiPlay ${daysLeft(e) ? endText(e) : "solo fino a stasera"}`,
      tag: "tv-end-" + e.title, icon: e.image ? img(e.image, 200) : undefined });
    n.onclick = () => { window.focus(); location.hash = "#t=" + encodeURIComponent(e.title); n.close(); };
  }
  if (due.length) save("tv-endnotified", told);
}
async function checkNew(quiet = false) {
  const ids = Object.keys(state.follow).filter(id => following(id) && catalog.titles[id]);
  if (!ids.length) { updateBadge(0); return; }
  const all = (await Promise.all(ids.map(id => followedEpisodes(id, ALERT_EVERY - 60000).catch(() => [])))).flat();
  const fresh = freshEpisodes(all);
  updateBadge(fresh.length);
  const todo = fresh.filter(e => !notified.has(e.id));
  for (const e of todo) notified.add(e.id);
  save("tv-notified", [...notified].slice(-500));
  if (!quiet && alertsOn()) checkEnding(all);
  if (quiet || !alertsOn() || !todo.length) return;
  // al massimo tre notifiche alla volta; le altre in una sola
  for (const e of todo.slice(0, 3)) {
    const t = catalog.titles[e.title];
    const n = new Notification("Nuovo episodio: " + (t ? t.title : "serie seguita"), { body: epTitle(e), tag: "tv-" + e.id,
      icon: e.image ? img(e.image, 200) : undefined });
    n.onclick = () => { window.focus(); location.hash = "#t=" + encodeURIComponent(e.title); n.close(); };
  }
  if (todo.length > 3) {
    const n = new Notification(`Altri ${todo.length - 3} episodi nuovi`, { body: "Delle serie e dei programmi che segui", tag: "tv-altri" });
    n.onclick = () => { window.focus(); history.pushState(null, "", location.pathname); select("mie"); n.close(); };
  }
  if (!document.getElementById("mie").hidden) renderMine();
}

// il numero degli episodi nuovi nel titolo della scheda del browser e sulla scheda "Le mie serie"
function updateBadge(n) {
  document.title = n ? `(${n}) Serie TV` : "Serie TV";
  const tab = document.querySelector('.tabs button[data-view="mie"]');
  if (tab) tab.innerHTML = "Le mie serie" + (n ? ` <span class="badge">${n}</span>` : "");
}

function renderAlerts() {
  const el = document.getElementById("alerts");
  if (!el) return;
  if (!("Notification" in window)) { el.innerHTML = `<span class="hint">Questo browser non mostra notifiche</span>`; return; }
  const denied = Notification.permission === "denied";
  el.innerHTML = `<label class="hint" title="Con il sito aperto (anche in un'altra scheda) si controlla RaiPlay ogni mezz'ora">
    <input type="checkbox" id="alertBox"${alertsOn() ? " checked" : ""}${denied ? " disabled" : ""}> 🔔 Avvisami dei nuovi episodi e delle serie in scadenza</label>
    ${denied ? `<span class="hint">(notifiche bloccate nelle impostazioni del browser per questo sito)</span>` : ""}`;
  const box = document.getElementById("alertBox");
  if (box) box.addEventListener("change", async () => {
    if (box.checked && Notification.permission === "default") await Notification.requestPermission();
    save("tv-alerts", box.checked && Notification.permission === "granted");
    if (alertsOn()) {
      await checkNew(true);   // gli episodi nuovi di adesso si vedono già nella pagina: niente notifiche per quelli
      new Notification("Avvisi attivi", { body: "Ti avviso quando esce un episodio nuovo e quando una serie che segui sta per scadere (con il sito aperto).", tag: "tv-on" });
    }
    renderAlerts();
  });
}

// --- sincronizzazione nel Gist della chiave di GitHub (la stessa dei palinsesti e dei podcast) ---
const GIST_FILE = "radiotray-serie.json", FAV_FILE = "radiotray-serie-preferiti.json", GIST_STATIONS = "radiotray-bookmarks.json";
const sync = { busy: false, timer: null, due: 0, last: 0, status: "", error: "" };
const ghToken = () => load("gh-token", "");
async function gh(method, path, body) {
  const res = await fetch("https://api.github.com" + path, { method, cache: "no-store",
    headers: { Authorization: "Bearer " + ghToken(), Accept: "application/vnd.github+json", ...(body ? { "Content-Type": "application/json" } : {}) },
    body: body ? JSON.stringify(body) : undefined });
  if (res.status === 401) throw new Error("la chiave di GitHub non è valida o è scaduta");
  if (res.status === 403 || res.status === 429) {
    let message = "";
    try { message = (await res.json()).message || ""; } catch (e) { /* niente */ }
    if (res.status === 429 || /rate limit/i.test(message) || res.headers.get("x-ratelimit-remaining") === "0") {
      sync.pauseUntil = Date.now() + 5 * 60000;
      throw new Error("GitHub chiede una pausa, riprovo tra 5 minuti");
    }
    if (/personal access token/i.test(message))   // chiave valida, ma "fine-grained" senza i Gist (per esempio quella del ponte)
      throw new Error(`questa chiave di GitHub non può usare i Gist. Ne serve una di tipo "classic" (comincia con ghp_) con il permesso "gist": in Palinsesti radio ▸ Brani ★ premi Scollega e incolla quella giusta`);
    throw new Error(`GitHub rifiuta la richiesta (403${message ? ": " + message : ""}). Controlla che la chiave abbia il permesso "gist"`);
  }
  if (!res.ok) throw new Error("GitHub ha risposto " + res.status);
  return res.json();
}
function scheduleSync(delay = 4000) {
  if (!ghToken()) return;
  const due = Math.max(Date.now() + delay, sync.last + 30000, sync.pauseUntil || 0);
  if (sync.timer && sync.due && sync.due <= due) return;
  clearTimeout(sync.timer);
  sync.due = due;
  sync.timer = setTimeout(() => { sync.timer = null; sync.due = 0; syncNow(); }, due - Date.now());
}
function mergeFlags(a, b) {
  const out = { ...a };
  for (const [k, v] of Object.entries(b || {})) if (v && (!out[k] || (v.t || 0) > (out[k].t || 0))) out[k] = v;
  return out;
}
async function syncNow() {
  if (!ghToken() || sync.busy) return;
  if (sync.pauseUntil && Date.now() < sync.pauseUntil) { scheduleSync(sync.pauseUntil - Date.now()); return; }
  sync.busy = true; sync.error = ""; sync.last = Date.now(); renderSync();
  try {
    let id = load("gh-gist", ""), gist = null;
    if (id) { try { gist = await gh("GET", "/gists/" + id); } catch (e) { if (/chiave/.test(e.message)) throw e; } }
    if (!gist) {
      const list = await gh("GET", "/gists?per_page=100");
      const found = list.find(g => g.files && g.files[GIST_STATIONS]) || list.find(g => g.files && Object.keys(g.files).some(f => f.startsWith("radiotray-")));
      if (found) gist = await gh("GET", "/gists/" + found.id);
    }
    const body = () => JSON.stringify({ follow: state.follow, seen: state.seen });
    const favBody = () => JSON.stringify({ fav: state.fav });
    if (!gist) {
      gist = await gh("POST", "/gists", { description: "RadioTray: elenco delle stazioni (sincronizzazione fra i computer)", public: false,
                                          files: { [GIST_FILE]: { content: body() }, [FAV_FILE]: { content: favBody() } } });
    } else {
      // preferiti: in un file a parte (le app leggono il file delle serie ma non conoscono i preferiti)
      const ffile = gist.files[FAV_FILE];
      let fremote = {};
      if (ffile) {
        let text = ffile.content;
        if (ffile.truncated && ffile.raw_url) text = await (await fetch(ffile.raw_url)).text();
        try { fremote = JSON.parse(text || "{}"); } catch (e) { fremote = {}; }
      }
      const favBefore = favBody();
      state.fav = mergeFlags(state.fav, fremote.fav);
      save("tv-fav", state.fav);
      const favChanged = !ffile || favBody() !== JSON.stringify({ fav: mergeFlags({}, fremote.fav) });
      if (favChanged && Object.keys(state.fav).length) await gh("PATCH", "/gists/" + gist.id, { files: { [FAV_FILE]: { content: favBody() } } });
      if (favBefore !== favBody()) updateFavs();
      const file = gist.files[GIST_FILE];
      let remote = {};
      if (file) {
        let text = file.content;
        if (file.truncated && file.raw_url) text = await (await fetch(file.raw_url)).text();
        try { remote = JSON.parse(text || "{}"); } catch (e) { remote = {}; }
      }
      const before = body();
      state.follow = mergeFlags(state.follow, remote.follow);
      state.seen = mergeFlags(state.seen, remote.seen);
      save("tv-follow", state.follow); save("tv-seen", state.seen);
      const remoteBody = JSON.stringify({ follow: mergeFlags({}, remote.follow), seen: mergeFlags({}, remote.seen) });
      if (!file || body() !== remoteBody) await gh("PATCH", "/gists/" + gist.id, { files: { [GIST_FILE]: { content: body() } } });
      if (before !== body()) refresh();
    }
    save("gh-gist", gist.id);
    sync.status = "Sincronizzato alle " + new Intl.DateTimeFormat("it-IT", { hour: "2-digit", minute: "2-digit" }).format(new Date());
  } catch (e) {
    sync.error = "Sincronizzazione non riuscita: " + e.message;
  } finally {
    sync.busy = false; renderSync();
  }
}
function renderSync() {
  const el = document.getElementById("sync");
  if (!el) return;
  if (!ghToken()) {
    el.innerHTML = `<a class="hint" href="../#brani" title="Collega il sito con la chiave di GitHub in Palinsesti radio ▸ Brani ★">🔄 Sincronizza fra i dispositivi</a>`;
    return;
  }
  el.innerHTML = `<span class="hint${sync.error ? " syncerr" : ""}">${esc(sync.busy ? "Sincronizzazione…" : sync.error || sync.status || "Sincronizzazione attiva")}</span>`;
}

// preferiti cambiati: stelline, scheda aperta ed elenchi
function updateFavs() {
  for (const b of document.querySelectorAll("[data-fav]")) {
    const on = isFav(b.dataset.fav);
    b.classList.toggle("on", on);
    b.textContent = b.classList.contains("favbtn") ? (on ? "★ Preferita" : "☆ Preferita") : (on ? "★" : "☆");
    b.title = on ? "Togli dai preferiti" : "Aggiungi ai preferiti";
    if (!b.classList.contains("favbtn")) b.setAttribute("aria-label", b.title);
  }
  // gli elenchi nascosti si ridisegnano subito; quello visibile solo se mostra i preferiti (per non far saltare la pagina)
  for (const kind of ["serie", "programmi"]) {
    const hidden = document.getElementById(kind).hidden;
    if (hidden || favOnly(kind)) renderKind(kind);
  }
  if (!document.getElementById("cerca").hidden && favOnly("cerca")) renderSearch();
}

// dopo un cambio (qui o da un altro dispositivo): si ridisegna quello che si vede
function refresh() {
  // visti cambiati: a che punto sei va ricalcolato; si ridisegnano gli elenchi nascosti e quelli filtrati per "Visione"
  progressStale = true;
  computeProgress().then(() => {
    for (const kind of ["serie", "programmi"]) if (document.getElementById(kind).hidden || watchOf(kind)) renderKind(kind);
  });
  const box = document.getElementById("scheda");
  if (!box.hidden && box.dataset.id) {
    const id = box.dataset.id, follow = box.querySelector("[data-follow]"), eps = document.getElementById("eps");
    if (follow) { follow.classList.toggle("on", following(id)); follow.textContent = following(id) ? "✓ La segui" : "+ Segui"; }
    if (eps && eps.dataset.path) loadSet(eps.dataset.path);   // dalla memoria: si ridisegna senza scaricare di nuovo
  }
  if (!document.getElementById("mie").hidden) renderMine();  checkNew(true);   // il numero dei nuovi (titolo e scheda) dopo un "visto"
}

// --- viste e indirizzo (#t=marefuori apre la scheda) ---
function select(view) {
  if (view !== "scheda") { lastView = view; save("tv-view", view); }
  for (const s of document.querySelectorAll(".view")) s.hidden = s.id !== view;
  for (const b of document.querySelectorAll(".tabs button")) b.setAttribute("aria-selected", String(b.dataset.view === view));
  if (view === "cerca") { renderSearch(); document.getElementById("q").focus(); }
  if (view === "mie") renderMine();
}

function route() {
  const m = /^#t=([^&]+)/.exec(location.hash);
  if (m) { const id = decodeURIComponent(m[1]); renderTitle(id); select("scheda"); window.scrollTo(0, 0); refreshBlocks(id); }
  else select(lastView);
}

async function start() {
  try {
    const res = await fetch("catalogo.json", { cache: "no-cache" });
    catalog = await res.json();
  } catch (e) {
    document.getElementById("serieList").innerHTML = `<p class="hint">Catalogo non disponibile, riprova tra poco.</p>`;
    return;
  }
  if (catalog.generated) document.getElementById("generated").textContent =
    "Catalogo del " + new Intl.DateTimeFormat("it-IT", { day: "numeric", month: "long", hour: "2-digit", minute: "2-digit" }).format(new Date(catalog.generated)) + ".";
  fillGenres();
  renderKind("serie");
  renderKind("programmi");
  // a che punto sei (per i segni "✓ vista" sulle locandine): in sottofondo, poi si ridisegnano gli elenchi
  computeProgress().then(() => { renderKind("serie"); renderKind("programmi"); });
  lastView = load("tv-view", Object.values(state.follow).some(f => f.on) ? "mie" : "serie");
  for (const b of document.querySelectorAll(".tabs button")) b.addEventListener("click", () => {
    if (location.hash) history.pushState(null, "", location.pathname + location.search);
    select(b.dataset.view);
  });
  document.getElementById("q").addEventListener("input", renderSearch);
  const favCerca = document.getElementById("favCerca");
  favCerca.checked = favOnly("cerca");
  favCerca.addEventListener("change", () => { save("tv-favonly-cerca", favCerca.checked); renderSearch(); });
  document.addEventListener("click", e => {
    const more = e.target.closest("[data-more]");
    if (more) {
      const [kind, i] = more.dataset.more.split(":");
      const f = catalog.fasce.filter(x => x.kind === kind)[Number(i)];
      more.previousElementSibling.innerHTML = f.ids.map(card).join("");
      more.remove();
      return;
    }
    if (e.target.closest("[data-back]")) {
      if (openedHere) history.back();   // si torna all'elenco, nello stesso punto
      else { history.pushState(null, "", location.pathname); select(lastView); }
      return;
    }
    const fav = e.target.closest("[data-fav]");
    if (fav) {
      e.preventDefault();   // la stellina è dentro la locandina: non si apre la scheda
      const id = fav.dataset.fav;
      setFlag(state.fav, id, !isFav(id));
      updateFavs();
      return;
    }
    const mk = e.target.closest("[data-minekind]");
    if (mk) { save("tv-mine-kind", mk.dataset.minekind); renderMine(); return; }
    const follow = e.target.closest("[data-follow]");
    if (follow) {
      const id = follow.dataset.follow, on = !following(id);
      setFlag(state.follow, id, on);
      follow.classList.toggle("on", on);
      follow.textContent = on ? "✓ La segui" : "+ Segui";
      if (on) followedEpisodes(id).catch(() => {});   // gli episodi di adesso non contano come "nuovi"
      return;
    }
    const seen = e.target.closest("[data-seen]");
    if (seen) {
      setFlag(state.seen, seen.dataset.seen, !isSeen(seen.dataset.seen));
      refresh();
      return;
    }
    const all = e.target.closest("[data-seenall]");
    if (all) {
      const on = all.dataset.seenall === "1", now = Date.now();
      for (const el of document.querySelectorAll("#eps [data-ep]")) state.seen[el.dataset.ep] = { on, t: now };
      saveState();
      refresh();
      return;
    }
    // (solo i pulsanti delle stagioni: anche la scheda ha data-set, la stagione aperta)
    const set = e.target.closest("button[data-set]");
    if (set) {
      const box = document.getElementById("scheda");
      renderTitle(box.dataset.id, Number(box.dataset.block), Number(set.dataset.set));
    }
  });
  window.addEventListener("hashchange", () => { openedHere = /^#t=/.test(location.hash); route(); });
  // sincronizzazione: all'apertura, tornando sulla pagina e ogni 2 minuti con la pagina visibile
  syncNow();
  document.addEventListener("visibilitychange", () => { if (!document.hidden) scheduleSync(0); });
  setInterval(() => { if (!document.hidden && !sync.timer) scheduleSync(0); }, 120000);
  // nuovi episodi: subito (senza notifiche per quelli già noti) e poi ogni mezz'ora, anche con la scheda in secondo piano
  renderAlerts();
  const hideDone = document.getElementById("hideDone");
  hideDone.checked = load("tv-hide-done", false);
  hideDone.addEventListener("change", () => { save("tv-hide-done", hideDone.checked); renderMine(); });
  checkNew(false);   // gli episodi arrivati mentre il sito era chiuso: avvisati una volta sola (si ricordano)
  setInterval(() => checkNew(false), ALERT_EVERY);
  route();
}

start();
