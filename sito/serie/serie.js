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

// --- elenchi ---
function card(id) {
  const t = catalog.titles[id];
  if (!t) return "";
  const meta = [t.year, t.channel, t.genres[0]].filter(Boolean).join(" · ");
  return `<a class="card" href="#t=${encodeURIComponent(id)}">
    ${t.image ? `<img src="${esc(img(t.image))}" alt="" loading="lazy" referrerpolicy="no-referrer">` : `<span class="noimg">📺</span>`}
    <b>${esc(t.title)}</b><small>${esc(meta)}</small></a>`;
}

function genresOf(kind) {
  const count = new Map();
  for (const t of Object.values(catalog.titles)) if (t.kind === kind) for (const g of t.genres) count.set(g, (count.get(g) || 0) + 1);
  return [...count.keys()].sort((a, b) => a.localeCompare(b, "it"));
}

function renderKind(kind) {
  const list = document.getElementById(kind + "List"), select = document.getElementById(kind === "serie" ? "genreSerie" : "genreProgrammi");
  const genre = select.value;
  if (genre) {
    // un genere: tutti i titoli di quel genere, in ordine alfabetico
    const ids = Object.keys(catalog.titles).filter(id => catalog.titles[id].kind === kind && catalog.titles[id].genres.includes(genre))
      .sort((a, b) => catalog.titles[a].title.localeCompare(catalog.titles[b].title, "it"));
    list.innerHTML = `<section class="fascia"><h2>${esc(genre)} (${ids.length})</h2><div class="cards">${ids.map(card).join("")}</div></section>`;
    return;
  }
  // le fasce di RaiPlay (Top 10, Da non perdere, …), poi tutti i titoli dalla A alla Z
  const all = Object.keys(catalog.titles).filter(id => catalog.titles[id].kind === kind)
    .sort((a, b) => catalog.titles[a].title.localeCompare(catalog.titles[b].title, "it"));
  const fasce = catalog.fasce.filter(f => f.kind === kind).concat([{ name: `Tutti dalla A alla Z (${all.length})`, ids: all, all: true }]);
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
  }
}

function renderSearch() {
  const q = document.getElementById("q").value.trim().toLowerCase();
  const out = document.getElementById("results");
  if (q.length < 2) { out.innerHTML = `<p class="hint">Scrivi almeno due lettere.</p>`; return; }
  const words = q.split(/\s+/);
  const ids = Object.keys(catalog.titles).filter(id => {
    const t = catalog.titles[id];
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
  return [bi, si];
}

function renderTitle(id, bi, si) {
  const t = catalog.titles[id], box = document.getElementById("scheda");
  if (!t) { box.innerHTML = `<button class="back" data-back="1">← Indietro</button><p class="hint">Titolo non trovato nel catalogo.</p>`; return; }
  if (bi === undefined) [bi, si] = defaultSet(t);
  const block = t.blocks[bi], set = block && block.sets[si];
  const meta = [t.typology, t.year, t.channel, t.seasons ? `${t.seasons} stagioni` : ""].filter(Boolean).join(" · ");
  const credits = [t.presenter && `Con ${t.presenter}`, t.actors && `Interpreti: ${t.actors}`, t.direction && `Regia: ${t.direction}`].filter(Boolean);
  box.innerHTML = `<button class="back" data-back="1">← ${lastView === "programmi" ? "Programmi" : lastView === "cerca" ? "Cerca" : "Serie italiane"}</button>
    <div class="head">
      ${t.image ? `<img src="${esc(img(t.image, 800))}" alt="" referrerpolicy="no-referrer">` : ""}
      <div><h2>${esc(t.title)}</h2><div class="meta">${esc(meta)}${t.genres.length ? " · " + esc(t.genres.join(", ")) : ""}</div>
        ${t.vanity ? `<p class="vanity">${esc(t.vanity)}</p>` : ""}
        ${t.description ? `<p>${esc(t.description)}</p>` : ""}
        ${credits.map(c => `<p class="credits">${esc(c)}</p>`).join("")}
        <a class="raiplay" href="${RAI}/programmi/${encodeURIComponent(id)}" target="_blank" rel="noopener">Apri su RaiPlay ↗</a></div>
    </div>
    ${t.blocks.length ? `<div class="blocks">${t.blocks.length > 1 ? `<select id="blockSel" aria-label="Sezione">${t.blocks.map((b, i) =>
        `<option value="${i}"${i === bi ? " selected" : ""}>${esc(b.name)}</option>`).join("")}</select>` : `<b>${esc(block.name)}</b>`}
      <div class="sets">${block.sets.map((s, i) => `<button data-set="${i}" aria-pressed="${i === si}">${esc(s.name)}${s.count ? ` (${s.count})` : ""}</button>`).join("")}</div></div>
    <div id="eps" class="eps"><p class="hint">Caricamento degli episodi da RaiPlay…</p></div>`
    : `<p class="hint">Nessun episodio su RaiPlay.</p>`}`;
  box.dataset.id = id;
  box.dataset.block = bi;
  const sel = document.getElementById("blockSel");
  if (sel) sel.addEventListener("change", () => renderTitle(id, Number(sel.value), defaultSetIn(t, Number(sel.value))));
  if (set) loadSet(set.path);
}
const defaultSetIn = (t, bi) => t.kind === "serie" ? Math.max(0, t.blocks[bi].sets.length - 1) : 0;

let setToken = 0;
async function loadSet(path) {
  const token = ++setToken, out = document.getElementById("eps");
  let items;
  try {
    const res = await fetch(RAI + path);
    if (!res.ok) throw new Error("RaiPlay ha risposto " + res.status);
    items = (await res.json()).items || [];
  } catch (e) {
    if (token === setToken) out.innerHTML = `<p class="hint">Episodi non letti (${esc(e.message)}). <a href="${RAI}${esc(path.replace(/\.json$/, ""))}" target="_blank" rel="noopener">Apri su RaiPlay</a></p>`;
    return;
  }
  if (token !== setToken) return;
  if (!items.length) { out.innerHTML = `<p class="hint">Nessun episodio in questa sezione.</p>`; return; }
  out.innerHTML = items.map(episodeHtml).join("");
}

function episodeHtml(e) {
  const se = e.season && e.episode ? `S${e.season} E${e.episode} · ` : "";
  const title = e.episode_title && se ? se + e.episode_title : e.name || e.toptitle || "Episodio";
  const link = RAI + String(e.weblink || e.path_id || "").replace(/\.json$/, ".html").replace(/^(?!.*\.html$)(.*)$/, "$1.html");
  const meta = [e.duration_in_minutes, e.forma && e.forma !== "Integrale" ? e.forma : ""].filter(Boolean).join(" · ");
  const pic = e.images && (e.images.landscape || e.images.landscape43);
  return `<article class="ep">
    ${pic ? `<img src="${esc(img(pic, 400))}" alt="" loading="lazy" referrerpolicy="no-referrer">` : `<span></span>`}
    <div><div class="etitle">${esc(title)}</div>
      <div class="emeta">${esc(meta)}</div>
      ${e.description ? `<p class="edesc">${esc(e.description)}</p>` : ""}
      <a class="watch" href="${esc(link)}" target="_blank" rel="noopener">▶ Guarda su RaiPlay</a>${e.login_required === true || e.login_required === "True"
        ? `<span class="lock" title="RaiPlay chiede l'accesso con il tuo account">🔒 con accesso</span>` : ""}</div></article>`;
}

// --- viste e indirizzo (#t=marefuori apre la scheda) ---
function select(view) {
  if (view !== "scheda") { lastView = view; save("tv-view", view); }
  for (const s of document.querySelectorAll(".view")) s.hidden = s.id !== view;
  for (const b of document.querySelectorAll(".tabs button")) b.setAttribute("aria-selected", String(b.dataset.view === view));
  if (view === "cerca") { renderSearch(); document.getElementById("q").focus(); }
}

function route() {
  const m = /^#t=([^&]+)/.exec(location.hash);
  if (m) { renderTitle(decodeURIComponent(m[1])); select("scheda"); window.scrollTo(0, 0); }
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
  lastView = load("tv-view", "serie");
  for (const b of document.querySelectorAll(".tabs button")) b.addEventListener("click", () => {
    if (location.hash) history.pushState(null, "", location.pathname + location.search);
    select(b.dataset.view);
  });
  document.getElementById("q").addEventListener("input", renderSearch);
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
    const set = e.target.closest("[data-set]");
    if (set) {
      const box = document.getElementById("scheda");
      renderTitle(box.dataset.id, Number(box.dataset.block), Number(set.dataset.set));
    }
  });
  window.addEventListener("hashchange", () => { openedHere = /^#t=/.test(location.hash); route(); });
  route();
}

start();
