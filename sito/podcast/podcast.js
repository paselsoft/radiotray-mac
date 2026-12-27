// Sito dei podcast: legge episodi.json (preparato ogni ora dal workflow dai feed RSS) e mostra le nuove puntate,
// i podcast, la coda e la ricerca; lettore con −15/+30 secondi, velocità, riprendi da dove eri.
// Posizioni, puntate ascoltate e coda restano nel browser e, con la chiave di GitHub del sito dei palinsesti,
// si sincronizzano fra i dispositivi nel Gist segreto di RadioTray (file radiotray-podcast.json).
"use strict";

let podcasts = [];
const byId = new Map();   // id della puntata → { ep, pod }

// --- archivio del browser ---
function load(key, fallback) {
  try { const v = localStorage.getItem(key); return v === null ? fallback : JSON.parse(v); } catch (e) { return fallback; }
}
function save(key, value) {
  try { localStorage.setItem(key, JSON.stringify(value)); } catch (e) { /* niente */ }
}
// stato: posizioni {id: {s: secondi, t: quando}}, ascoltate {id: quando}, coda [id] con la data dell'ultima modifica
const state = {
  pos: load("pc-pos", {}),
  done: load("pc-done", {}),
  queue: load("pc-queue", []),
  queueAt: load("pc-queue-at", 0),
  added: load("pc-added", []),          // podcast aggiunti da Scopri: {key, source, id, title, author, image, feed}
  addedAt: load("pc-added-at", 0),
};
// importante: coda, ascoltate, podcast aggiunti → sincronizzazione dopo pochi secondi;
// la posizione durante l'ascolto → al massimo ogni 2 minuti (GitHub limita gli aggiornamenti troppo fitti)
function saveState(important = true) {
  saveLocalOnly();
  scheduleSync(important ? 4000 : 120000);
}

const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const clock = sec => { sec = Math.max(0, Math.floor(sec || 0)); const h = Math.floor(sec / 3600), m = Math.floor(sec / 60) % 60, s = sec % 60;
  return (h ? h + ":" + String(m).padStart(2, "0") : m) + ":" + String(s).padStart(2, "0"); };
const minutes = sec => sec >= 3600 ? `${Math.floor(sec / 3600)} h ${Math.round(sec % 3600 / 60)} min` : `${Math.max(1, Math.round(sec / 60))} min`;
const dateFmt = new Intl.DateTimeFormat("it-IT", { timeZone: "Europe/Rome", weekday: "short", day: "numeric", month: "short" });
const yearFmt = new Intl.DateTimeFormat("it-IT", { timeZone: "Europe/Rome", day: "numeric", month: "short", year: "numeric" });
function when(iso) {
  if (!iso) return "";
  const d = new Date(iso), days = (Date.now() - d) / 86400000;
  if (days < 1 && new Date().toDateString() === d.toDateString()) return "oggi";
  return days < 300 ? dateFmt.format(d) : yearFmt.format(d);
}
const audioUrl = u => u.replace(/^http:\/\//i, "https://");   // il sito è in https: l'audio http non si sentirebbe

// --- elenchi di puntate ---
function episodeHtml(id, showPod = true) {
  const x = byId.get(id);
  if (!x) return "";
  const { ep, pod } = x;
  const p = state.pos[id], done = state.done[id], queued = state.queue.includes(id), playing = player.id === id;
  const dur = ep.duration || (p && p.d) || 0;
  const pct = p && dur ? Math.min(100, p.s / dur * 100) : 0;
  const isNew = !done && !p && ep.date && Date.now() - new Date(ep.date) < 3 * 86400000;
  return `<article class="ep${done ? " done" : ""}${playing ? " playing" : ""}" data-id="${id}">
    <img class="epic" src="${esc(ep.image || pod.image || "../icona.png")}" alt="" loading="lazy" referrerpolicy="no-referrer">
    <div>
      ${showPod ? `<div class="epod">${esc(pod.title)}</div>` : ""}
      <div class="etitle">${esc(ep.title)}</div>
      <div class="emeta">${isNew ? `<span class="new">● nuova</span>` : ""}<span>${esc(when(ep.date))}</span>
        ${dur ? `<span>${minutes(dur)}</span>` : ""}${p ? `<span>riprendi da ${clock(p.s)}</span>` : ""}${done ? `<span>✓ ascoltata</span>` : ""}</div>
      ${pct ? `<div class="ebar"><span style="width:${pct.toFixed(1)}%"></span></div>` : ""}
      <div class="eact">
        <button type="button" class="eplay" data-act="play">${playing && !audio().paused ? "⏸ In ascolto" : p ? "▶ Riprendi" : "▶ Ascolta"}</button>
        <button type="button" data-act="queue" class="${queued ? "on" : ""}">${queued ? "✓ In coda" : "+ In coda"}</button>
        <button type="button" data-act="done" class="${done ? "on" : ""}">${done ? "↺ Da ascoltare" : "✓ Ascoltata"}</button>
      </div>
      ${ep.notes || ep.html ? `<details><summary>Note della puntata</summary>${trButton(ep.notes)}<div class="notes rich trtext">${notesHtml(ep)}</div>
        ${ep.link ? `<a href="${esc(ep.link)}" target="_blank" rel="noopener">Pagina della puntata</a>` : ""}</details>` : ""}
    </div></article>`;
}

// --- note delle puntate: link, indirizzi e capitoli cliccabili ---
const PICTO = "\\p{Extended_Pictographic}";
const TIME = "\\[?\\d{1,2}:\\d{2}(?::\\d{2})?\\]?";
// testo scritto tutto di seguito (per esempio "…puntata:00:00 Introduzione03:32 Fedora…• Blog: https://…"):
// a capo prima di ogni capitolo, di ogni "•" e dei simboli che aprono una sezione (🎧 🌐 ⚖️ …)
function formatPlain(t) {
  t = String(t || "").replace(/(\p{L}):(?=\d{1,2}:\d{2}\b)/gu, "$1:\n");   // "Capitoli della puntata:00:00"
  const chap = new RegExp(`(?<!:\\d*)(${TIME})(?=\\s*[-–—]?\\s*\\p{L})`, "gu");
  if ((t.match(chap) || []).length >= 3) t = t.replace(chap, (m, x, i) => (i && t[i - 1] !== "\n" ? "\n" : "") + m);
  t = t.replace(/([^\n\s])\s*•/gu, "$1\n•");
  t = t.replace(/([^\n\s#])\s*(#[\p{L}\d_]+(?:\s+#[\p{L}\d_]+)+)/gu, "$1\n$2");   // gli hashtag in fondo, su una riga loro
  t = t.replace(new RegExp(`([^\\n\\s${PICTO}\\u200d\\ufe0f])\\s*(${PICTO})`, "gu"), "$1\n$2");
  return t;
}
const NOTE_TAGS = new Set(["P", "BR", "UL", "OL", "LI", "B", "STRONG", "I", "EM", "BLOCKQUOTE"]);
const DROP = new Set(["SCRIPT", "STYLE", "IFRAME", "OBJECT", "NOSCRIPT", "SVG", "TEMPLATE", "HEAD", "TITLE"]);
// copia solo paragrafi, elenchi, grassetto, corsivo e link http(s)/mailto (niente script, immagini, stili)
function cleanInto(src, dst) {
  for (const n of src.childNodes) {
    if (n.nodeType === 3) { dst.append(n.textContent); continue; }
    if (n.nodeType !== 1) continue;
    const tag = n.tagName.toUpperCase();
    if (DROP.has(tag)) continue;
    let el = null;
    if (tag === "A") {
      const h = (n.getAttribute("href") || "").trim();
      if (/^(https?:|mailto:)/i.test(h)) { el = document.createElement("a"); el.href = h; }
    } else if (/^H[1-6]$/.test(tag)) {
      el = document.createElement("p"); const b = document.createElement("strong"); el.append(b); cleanInto(n, b); dst.append(el); continue;
    } else if (NOTE_TAGS.has(tag)) el = document.createElement(tag.toLowerCase());
    if (el) { cleanInto(n, el); dst.append(el); } else cleanInto(n, dst);
  }
}
const URLS = new RegExp(`https?:\\/\\/[^\\s<>"•➜${PICTO}]*[^\\s<>"•➜.,;:!?)\\]'${PICTO}]`, "u");
// nel testo fuori dai link: indirizzi web, email e (se ci sono almeno due capitoli) orari → link e pulsanti
function linkify(root, duration) {
  const times = (root.textContent.match(new RegExp(TIME, "g")) || []).length >= 2;
  const re = new RegExp(`(${URLS.source})|([\\w.+-]+@[\\w-]+(?:\\.[\\w-]+)*\\.[a-z]{2,})${times ? `|(?<![\\d:])(${TIME})(?![\\d:])` : ""}`, "giu");
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  const nodes = [];
  while (walker.nextNode()) if (!walker.currentNode.parentElement.closest("a")) nodes.push(walker.currentNode);
  for (const node of nodes) {
    const t = node.textContent; re.lastIndex = 0;
    if (!re.test(t)) continue;
    re.lastIndex = 0;
    const frag = document.createDocumentFragment(); let last = 0, m;
    while ((m = re.exec(t))) {
      let el = null;
      if (m[1]) { el = document.createElement("a"); el.href = m[1]; el.textContent = m[1].replace(/^https?:\/\/(www\.)?/, ""); }
      else if (m[2]) { el = document.createElement("a"); el.href = "mailto:" + m[2]; el.textContent = m[2]; }
      else if (m[3]) {
        const sec = m[3].replace(/[\[\]]/g, "").split(":").reduce((a, b) => a * 60 + Number(b), 0);
        if (!duration || sec < duration) { el = document.createElement("button"); el.type = "button"; el.className = "chap"; el.dataset.seek = sec; el.title = "Ascolta da qui"; el.textContent = "▶ " + m[3].replace(/[\[\]]/g, ""); }
      }
      if (!el) continue;
      frag.append(t.slice(last, m.index), el); last = m.index + m[0].length;
    }
    frag.append(t.slice(last));
    node.replaceWith(frag);
  }
  for (const a of root.querySelectorAll("a")) { a.target = "_blank"; a.rel = "noopener noreferrer"; }
}
const notesCache = new WeakMap();
function notesHtml(ep) {
  if (notesCache.has(ep)) return notesCache.get(ep);
  const box = document.createElement("div");
  const src = ep.html || esc(formatPlain(ep.notes)).replace(/\n/g, "<br>");
  cleanInto(new DOMParser().parseFromString(src, "text/html").body, box);
  if (ep.html && box.querySelectorAll("p, li, br").length < 4) {   // HTML con tutto in un paragrafo: si va a capo come nel testo
    const walker = document.createTreeWalker(box, NodeFilter.SHOW_TEXT), nodes = [];
    while (walker.nextNode()) if (!walker.currentNode.parentElement.closest("a")) nodes.push(walker.currentNode);
    for (const node of nodes) {
      const lines = formatPlain(node.textContent).split("\n");
      if (lines.length < 2) continue;
      const frag = document.createDocumentFragment();
      lines.forEach((l, i) => { if (i) frag.append(document.createElement("br")); frag.append(l); });
      node.replaceWith(frag);
    }
  }
  linkify(box, ep.duration || 0);
  const out = box.innerHTML;
  notesCache.set(ep, out);
  return out;
}
// descrizioni dei podcast: solo gli indirizzi diventano link
function textHtml(t) {
  const box = document.createElement("div");
  box.textContent = t || "";
  linkify(box, 0);
  return box.innerHTML;
}

// --- traduzione in italiano delle descrizioni in inglese ---
const EN = /\b(the|and|this|that|with|you|your|our|we|is|are|for|of|on|what|how|about|episode|week)\b/gi;
const IT = /\b(il|lo|la|gli|le|di|che|e|è|per|con|una|uno|del|della|non|sono|questo|puntata)\b/gi;
function looksEnglish(text) {
  const t = (text || "").slice(0, 1500);
  return t.length > 40 && (t.match(EN) || []).length > 2 * (t.match(IT) || []).length + 3;
}
function trButton(text) {
  return looksEnglish(text) ? `<button type="button" class="trbtn" data-tr="1">🌐 Traduci in italiano</button>` : "";
}
const BRIDGE_TRANSLATE = "https://radiotray-titoli.paselsoft.workers.dev/translate";
// traduzione su due colonne: a sinistra l'originale, a destra l'italiano. Prima il traduttore di Chrome (sul
// computer), poi il ponte su Cloudflare (Workers AI, gratuito), infine un collegamento a Google Traduttore
// traduzioni già fatte: restano in questo browser (le ultime 60), così riaprendo una puntata sono subito pronte
const TR_CACHE = "pc-tr";
function trKey(text) { let h = 0; for (let i = 0; i < text.length; i++) h = (h * 31 + text.charCodeAt(i)) | 0; return text.length + ":" + h; }
function trCacheGet(text) {
  try { const c = JSON.parse(localStorage.getItem(TR_CACHE) || "{}"); return c[trKey(text)] ?? null; } catch (e) { return null; }
}
function trCachePut(text, italian) {
  try {
    const c = JSON.parse(localStorage.getItem(TR_CACHE) || "{}"); const k = trKey(text); delete c[k]; c[k] = italian;
    const keys = Object.keys(c); for (const old of keys.slice(0, Math.max(0, keys.length - 60))) delete c[old];
    localStorage.setItem(TR_CACHE, JSON.stringify(c));
  } catch (e) { /* spazio pieno o non disponibile: pazienza */ }
}
// le parti da tradurre: le righe di testo (fuori dai pulsanti dei capitoli) con almeno tre parole; i nomi brevi, i link
// di una o due parole e l'impaginazione restano come sono, così la traduzione ha la stessa forma dell'originale
function trUnits(root) {
  const units = [], walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  while (walker.nextNode()) {
    const node = walker.currentNode;
    if (node.parentElement.closest(".chap")) continue;
    node.textContent.split("\n").forEach((line, i) => {
      // la punteggiatura all'inizio (": AI-powered…" dopo un link) resta fuori: il traduttore la toglierebbe
      const pre = /^[\s:;,.!?)\]\-–—•|]*/.exec(line)[0];
      const core = line.slice(pre.length).replace(/\s+/g, " ").trim();
      if (/[A-Za-z]{2}/.test(core) && core.split(" ").length >= 3) units.push({ node, i, core, pre });
    });
  }
  return units;
}
async function translateIn(btn) {
  const next = btn.nextElementSibling;
  if (next && next.classList.contains("trpair")) {   // di nuovo: torna al solo originale
    const orig = next.querySelector(".trorig");
    orig.classList.remove("trorig"); next.replaceWith(orig); btn.textContent = "🌐 Traduci in italiano"; return;
  }
  const el = next;
  if (!el || !el.classList.contains("trtext")) return;
  const copy = el.cloneNode(true);
  const units = trUnits(copy);
  if (!units.length) return;
  const text = units.map(u => u.core).join("\n");
  btn.disabled = true;
  btn.textContent = "Traduzione…";
  let italian = trCacheGet(text);
  if (italian === null && "Translator" in self) {
    try {
      const opts = { sourceLanguage: "en", targetLanguage: "it" };
      const avail = await Translator.availability(opts);
      if (avail !== "unavailable") {
        const tr = await Translator.create({ ...opts, monitor(m) {
          m.addEventListener("downloadprogress", e => { btn.textContent = `Scarico il traduttore: ${Math.round(e.loaded * 100)}%`; });
        } });
        btn.textContent = "Traduzione…";
        italian = (await Promise.all(units.map(u => tr.translate(u.core)))).join("\n");
      }
    } catch (e) { italian = null; }
  }
  if (italian === null) {
    try {
      const r = await fetch(BRIDGE_TRANSLATE, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ text: text.slice(0, 6000) }) });
      const j = await r.json();
      if (r.ok && j.text) italian = j.text;
    } catch (e) { italian = null; }
  }
  btn.disabled = false;
  const lines = italian === null ? null : italian.split("\n");
  if (lines && lines.length !== units.length) italian = null;   // risposta che non corrisponde riga per riga
  if (italian !== null) trCachePut(text, italian);
  if (italian === null) {   // nessun traduttore: un collegamento (una finestra aperta da sola verrebbe bloccata)
    btn.outerHTML = `<a class="trbtn" href="https://translate.google.com/?sl=en&tl=it&op=translate&text=${encodeURIComponent(text.slice(0, 4500))}"
      target="_blank" rel="noopener">🌐 Apri la traduzione in Google Traduttore</a>`;
    return;
  }
  // ogni riga tradotta torna al suo posto nella copia: stessi paragrafi, elenchi, link e capitoli dell'originale
  const byNode = new Map();
  units.forEach((u, k) => { if (!byNode.has(u.node)) byNode.set(u.node, new Map()); byNode.get(u.node).set(u.i, u.pre + lines[k].trim()); });
  for (const [node, map] of byNode) {
    node.textContent = node.textContent.split("\n").map((line, i) => {
      if (!map.has(i)) return line;
      return map.get(i) + /\s*$/.exec(line)[0];
    }).join("\n");
  }
  const wrap = document.createElement("div");
  wrap.className = "trpair";
  el.replaceWith(wrap);
  el.classList.add("trorig");
  copy.classList.remove("trtext");
  copy.classList.add("trit");
  wrap.append(el, copy);
  btn.textContent = "↩ Solo il testo originale";
}

function allEpisodes() {
  return [...byId.keys()].sort((a, b) => (byId.get(b).ep.date || "").localeCompare(byId.get(a).ep.date || ""));
}

function renderNew() {
  const hide = document.getElementById("hideDone").checked;
  const ids = allEpisodes().filter(id => !hide || !state.done[id]).slice(0, 80);
  document.getElementById("newList").innerHTML = ids.map(id => episodeHtml(id)).join("") || `<p class="empty-note">Nessuna puntata.</p>`;
}

function renderShows() {
  const detail = document.getElementById("showDetail");
  const open = load("pc-show", "");
  const pod = podcasts.find(p => p.id === open);
  document.getElementById("shows").hidden = !!pod;
  detail.hidden = !pod;
  if (pod) {
    detail.innerHTML = `<button class="back" data-back="1">← Tutti i podcast</button>
      <div class="showhead">${pod.image ? `<img src="${esc(pod.image)}" alt="" referrerpolicy="no-referrer">` : ""}
        <div><h2>${esc(pod.title)}</h2>${pod.author ? `<p>${esc(pod.author)}</p>` : ""}${trButton(pod.description)}<p class="trtext">${textHtml(pod.description)}</p>
        ${pod.site ? `<a href="${esc(pod.site)}" target="_blank" rel="noopener">Sito del podcast</a>` : ""}
        ${pod.error ? `<p class="syncerr">Feed non letto: ${esc(pod.error)}</p>` : ""}
        ${pod.added ? `<p><button class="back" data-remove="${esc(pod.id)}">✕ Togli dai miei podcast</button></p>` : ""}</div></div>
      <div class="eps">${pod.episodes.map(e => episodeHtml(e.id, false)).join("")}</div>`;
    return;
  }
  document.getElementById("shows").innerHTML = podcasts.map(p => {
    const unheard = p.episodes.filter(e => !state.done[e.id] && !state.pos[e.id]).length;
    return `<button class="showcard" data-show="${p.id}">${p.image ? `<img src="${esc(p.image)}" alt="" loading="lazy" referrerpolicy="no-referrer">` : `<div class="noimg">🎧</div>`}
      <b>${esc(p.title)}</b>${p.added ? `<span class="tag">aggiunto da Scopri</span><br>` : ""}<small>${p.episodes[0] ? "ultima: " + esc(when(p.episodes[0].date)) : "nessuna puntata"}${unheard ? ` · ${unheard} da ascoltare` : ""}</small></button>`;
  }).join("");
}

function renderQueue() {
  state.queue = state.queue.filter(id => byId.has(id));
  document.getElementById("queueCount").textContent = state.queue.length || "";
  document.getElementById("queueList").innerHTML = state.queue.map(id => episodeHtml(id)).join("") ||
    `<p class="empty-note">La coda è vuota: aggiungi le puntate con "+ In coda".</p>`;
}

function renderSearch() {
  const q = document.getElementById("q").value.trim().toLowerCase();
  const el = document.getElementById("results");
  if (q.length < 2) { el.innerHTML = `<p class="empty-note">Scrivi almeno due lettere.</p>`; return; }
  const ids = allEpisodes().filter(id => { const { ep, pod } = byId.get(id); return (ep.title + " " + ep.notes + " " + pod.title).toLowerCase().includes(q); });
  el.innerHTML = ids.slice(0, 60).map(id => episodeHtml(id)).join("") || `<p class="empty-note">Nessuna puntata trovata.</p>`;
}

function renderAll() {
  const open = new Set([...document.querySelectorAll("[data-id] details[open]")].map(d => d.closest("[data-id]").dataset.id));
  renderAllLists();
  for (const d of document.querySelectorAll("[data-id] details")) if (open.has(d.closest("[data-id]").dataset.id)) d.open = true;
}
function renderAllLists() {
  renderQueue();
  if (!document.getElementById("nuove").hidden) renderNew();
  if (!document.getElementById("podcast").hidden) renderShows();
  if (!document.getElementById("coda").hidden) renderQueue();
  if (!document.getElementById("cerca").hidden) renderSearch();
}

// --- Scopri: ricerca di nuovi podcast (Apple Podcasts e Spreaker, entrambi leggibili dal browser) ---
const norm = s => (s || "").toLowerCase().replace(/^https?:\/\//, "").replace(/\/+$/, "");
let fixedFeeds = new Set();
let lastFound = [];
async function discover() {
  const q = document.getElementById("dq").value.trim();
  const el = document.getElementById("found");
  if (q.length < 2) { el.innerHTML = ""; return; }
  el.innerHTML = `<p class="hint">Ricerca…</p>`;
  const [apple, spreaker] = await Promise.all([
    fetch(`https://itunes.apple.com/search?term=${encodeURIComponent(q)}&media=podcast&entity=podcast&country=it&limit=15`).then(r => r.json())
      .then(j => (j.results || []).filter(r => r.feedUrl).map(r => ({ key: "a" + r.collectionId, source: "apple", id: r.collectionId, title: r.collectionName,
        author: r.artistName || "", image: r.artworkUrl600 || r.artworkUrl100 || null, feed: r.feedUrl,
        info: { genre: (r.genres || []).filter(g => g !== "Podcasts" && g !== "Podcast").join(", ") || r.primaryGenreName || "", count: r.trackCount || 0,
                last: r.releaseDate || null, page: r.collectionViewUrl || null, explicit: r.collectionExplicitness === "explicit" } }))).catch(() => []),
    fetch(`https://api.spreaker.com/v2/search?type=shows&q=${encodeURIComponent(q)}&limit=10`).then(r => r.json())
      .then(j => ((j.response || {}).items || []).map(s => ({ key: "s" + s.show_id, source: "spreaker", id: s.show_id, title: s.title,
        author: "Spreaker", image: s.image_original_url || s.image_url || null, feed: `https://www.spreaker.com/show/${s.show_id}/episodes/feed` }))).catch(() => []),
  ]);
  if (document.getElementById("dq").value.trim() !== q) return;   // nel frattempo si è scritto altro
  lastFound = [...apple, ...spreaker];
  const row = h => {
    const fixed = fixedFeeds.has(norm(h.feed)), added = state.added.some(a => a.key === h.key || norm(a.feed) === norm(h.feed));
    return `<div class="hit" data-info="${esc(h.key)}" title="Informazioni sul podcast">${h.image ? `<img src="${esc(h.image)}" alt="" loading="lazy" referrerpolicy="no-referrer">` : `<div></div>`}
      <div><div class="ht">${esc(h.title)}</div><div class="ha">${esc(h.author)}</div></div>
      ${fixed ? `<button disabled>Già fra i tuoi</button>` : `<button data-add="${esc(h.key)}" class="${added ? "on" : ""}">${added ? "✓ Aggiunto" : "+ Aggiungi"}</button>`}</div>`;
  };
  el.innerHTML = (apple.length ? `<h3>Apple Podcasts</h3>` + apple.map(row).join("") : "") +
                 (spreaker.length ? `<h3>Spreaker</h3>` + spreaker.map(row).join("") : "") ||
                 `<p class="empty-note">Nessun podcast trovato.</p>`;
}

// scheda del podcast prima di iscriversi: descrizione, genere, puntate, collegamenti e le ultime puntate da ascoltare
async function openInfo(key) {
  const h = lastFound.find(x => x.key === key);
  if (!h) return;
  const body = document.getElementById("podInfoBody"), dlg = document.getElementById("podInfo");
  const added = () => state.added.some(a => a.key === h.key || norm(a.feed) === norm(h.feed));
  const fixed = fixedFeeds.has(norm(h.feed));
  const head = (extra = {}) => {
    const i = { ...(h.info || {}), ...extra };
    const facts = [i.genre, i.count ? i.count + " puntate" : "", i.last ? "ultima: " + when(i.last) : "", i.language, i.explicit ? "contenuti espliciti" : ""].filter(Boolean);
    const links = [i.site ? `<a href="${esc(i.site)}" target="_blank" rel="noopener">Sito del podcast</a>` : "",
                   i.page ? `<a href="${esc(i.page)}" target="_blank" rel="noopener">${h.source === "apple" ? "Pagina su Apple Podcasts" : "Pagina su Spreaker"}</a>` : "",
                   `<a href="${esc(h.feed)}" target="_blank" rel="noopener">Feed RSS</a>`].filter(Boolean);
    return `<div class="showhead">${h.image ? `<img src="${esc(h.image)}" alt="" referrerpolicy="no-referrer">` : ""}
      <div><h2>${esc(h.title)}</h2><p>${esc(h.author)}</p><p class="facts">${esc(facts.join(" · "))}</p>
      <p class="links">${links.join(" · ")}</p>
      ${fixed ? `<button type="button" disabled class="addbig">Già fra i tuoi</button>`
              : `<button type="button" class="addbig${added() ? " on" : ""}" data-add="${esc(h.key)}">${added() ? "✓ Aggiunto (clic: togli)" : "+ Aggiungi ai miei podcast"}</button>`}</div></div>
      ${i.description ? `${trButton(i.description)}<p class="pdesc trtext">${textHtml(i.description)}</p>` : ""}`;
  };
  body.innerHTML = head() + `<p class="hint">Caricamento delle ultime puntate…</p>`;
  if (!dlg.open) dlg.showModal();
  // descrizione e sito: Spreaker li dà; per Apple si prova il feed (non tutti i server lo lasciano leggere)
  const extra = {};
  try {
    if (h.source === "spreaker") {
      const s = (await (await fetch(`https://api.spreaker.com/v2/shows/${h.id}`)).json()).response.show;
      Object.assign(extra, { description: (s.description || "").trim(), site: s.website_url || null, page: s.site_url || null,
                             genre: [s.category, s.category_2].filter(Boolean).map(c => c.name || c).join(", "), language: s.language === "it" ? "italiano" : s.language, last: s.last_episode_at ? s.last_episode_at.replace(" ", "T") + "Z" : null });
    } else {
      const ctl = new AbortController(); const t = setTimeout(() => ctl.abort(), 6000);
      const xml = new DOMParser().parseFromString(await (await fetch(h.feed, { signal: ctl.signal })).text(), "text/xml");
      clearTimeout(t);
      const ch = xml.querySelector("channel");
      const d = ch && (ch.querySelector(":scope > description") || [...ch.children].find(e => e.localName === "summary"));
      const link = ch && ch.querySelector(":scope > link");
      if (d) extra.description = new DOMParser().parseFromString(d.textContent, "text/html").body.textContent.trim().slice(0, 1200);
      if (link && /^https?:/.test(link.textContent.trim())) extra.site = link.textContent.trim();
    }
  } catch (e) { /* senza descrizione: restano genere, puntate e collegamenti */ }
  let episodes = [];
  try { episodes = (await addedEpisodes(h)).sort((x, y) => (y.date || "").localeCompare(x.date || "")).slice(0, 5); } catch (e) { /* niente */ }
  if (!dlg.open || lastFound.find(x => x.key === key) !== h) return;
  // le puntate di prova si possono ascoltare subito, anche senza aggiungere il podcast
  const pod = { id: h.key, title: h.title, author: h.author, image: h.image, episodes };
  for (const ep of episodes) if (!byId.has(ep.id)) byId.set(ep.id, { ep, pod });
  body.innerHTML = head(extra) + (episodes.length ? `<h3 class="eph">Ultime puntate</h3><div class="eps">${episodes.map(e => episodeHtml(e.id, false)).join("")}</div>`
                                                  : `<p class="hint">Puntate non disponibili.</p>`);
}

function toggleAdded(key) {
  const i = state.added.findIndex(a => a.key === key);
  if (i >= 0) state.added.splice(i, 1);
  else { const h = lastFound.find(x => x.key === key); if (!h) return; state.added.push(h); }
  state.addedAt = Date.now();
  saveState();
  loadAdded();
  discover();
}

// testo semplice da HTML, con un a capo per ogni paragrafo, riga, voce di elenco o titolo (così i link di un elenco
// non finiscono attaccati: "keyboardRaycast")
function htmlToText(h) {
  const doc = new DOMParser().parseFromString(String(h || "").replace(/<br\s*\/?>/gi, "\n"), "text/html");
  for (const li of doc.querySelectorAll("li")) li.prepend("• ");
  for (const b of doc.querySelectorAll("p, li, div, h1, h2, h3, h4, h5, h6, tr, blockquote, ul, ol")) b.append("\n");
  return doc.body.textContent.replace(/[ \t\r\f\v]+/g, " ").replace(/ *\n */g, "\n").replace(/\n{3,}/g, "\n\n").trim();
}
// note delle puntate prese dal feed del podcast (Apple le dà senza a capo); per indirizzo dell'audio e per titolo
async function feedNotes(url) {
  const ctl = new AbortController(); const t = setTimeout(() => ctl.abort(), 8000);
  try {
    const xml = new DOMParser().parseFromString(await (await fetch(url, { signal: ctl.signal })).text(), "text/xml");
    const map = new Map();
    for (const it of xml.querySelectorAll("item")) {
      const kids = [...it.children];
      const html = (kids.find(e => e.localName === "encoded") || kids.find(e => e.localName === "description") || {}).textContent;
      if (!html) continue;
      const notes = { text: htmlToText(html), html };
      const enc = it.querySelector("enclosure"), title = kids.find(e => e.localName === "title");
      if (enc && enc.getAttribute("url")) map.set(enc.getAttribute("url").split("?")[0], notes);
      if (title) map.set("t:" + title.textContent.trim(), notes);
    }
    return map;
  } finally { clearTimeout(t); }
}
// puntate dei podcast aggiunti, lette dal browser: Apple (lookup con le puntate) o Spreaker
async function addedEpisodes(a) {
  if (a.source === "apple") {
    const [j, notes] = await Promise.all([
      fetch(`https://itunes.apple.com/lookup?id=${a.id}&entity=podcastEpisode&limit=30&country=it`).then(r => r.json()),
      a.feed ? feedNotes(a.feed).catch(() => null) : null]);
    return (j.results || []).filter(r => r.wrapperType === "podcastEpisode" && r.episodeUrl).map(r => ({
      id: "a" + r.trackId, title: r.trackName || "Puntata", date: r.releaseDate || null, duration: Math.round((r.trackTimeMillis || 0) / 1000),
      url: r.episodeUrl, image: r.artworkUrl600 || null, link: r.trackViewUrl || null,
      ...(n => n ? { notes: n.text, html: n.html } : { notes: (r.description || "").trim() })(notes && (notes.get(r.episodeUrl.split("?")[0]) || notes.get("t:" + (r.trackName || "").trim()))) }));
  }
  const j = await (await fetch(`https://api.spreaker.com/v2/shows/${a.id}/episodes?limit=30`)).json();
  return ((j.response || {}).items || []).map(e => ({
    id: "s" + e.episode_id, title: e.title, date: e.published_at ? e.published_at.replace(" ", "T") + "Z" : null,
    duration: Math.round((e.duration || 0) / 1000), url: e.playback_url, image: e.image_original_url || e.image_url || null, link: e.site_url || null, notes: "" }));
}
let fixedPodcasts = [];
async function loadAdded() {
  const extra = await Promise.all(state.added.map(async a => {
    let episodes = [], error;
    try { episodes = (await addedEpisodes(a)).sort((x, y) => (y.date || "").localeCompare(x.date || "")); } catch (e) { error = "puntate non lette"; }
    return { id: a.key, title: a.title, author: a.author, image: a.image, site: "", description: "Aggiunto da Scopri (" + (a.source === "apple" ? "Apple Podcasts" : "Spreaker") + ")",
             feed: a.feed, episodes, added: true, error };
  }));
  podcasts = [...fixedPodcasts, ...extra];
  byId.clear();
  for (const pod of podcasts) for (const ep of pod.episodes) byId.set(ep.id, { ep, pod });
  renderAll();
}

// --- lettore ---
const player = { id: null, lastSave: 0 };
const audio = () => document.getElementById("audio");

function play(id) {
  const x = byId.get(id);
  if (!x) return;
  const a = audio();
  if (player.id === id) { a.paused ? a.play().catch(() => {}) : a.pause(); return; }
  savePosition(true);
  player.id = id;
  a.src = audioUrl(x.ep.url);
  a.playbackRate = load("pc-speed", 1);
  const resume = state.pos[id] ? state.pos[id].s : 0;
  a.addEventListener("loadedmetadata", () => { if (resume > 5 && (!a.duration || resume < a.duration - 15)) a.currentTime = resume; }, { once: true });
  document.getElementById("player").hidden = false;
  document.body.classList.add("with-player");
  updatePlayer();
  a.play().catch(e => { document.getElementById("pTitle").textContent = e.name === "NotAllowedError" ? "Premi ▶ per ascoltare" : "Puntata non disponibile"; });
  renderAll();
}

// capitolo delle note: la puntata parte (o salta) da quel punto
function seekEpisode(id, sec) {
  const a = audio();
  if (player.id === id) { a.currentTime = sec; if (a.paused) a.play().catch(() => {}); savePosition(true); return; }
  play(id);
  a.addEventListener("loadedmetadata", () => { a.currentTime = sec; }, { once: true });
}

function savePosition(force) {
  const a = audio();
  if (!player.id || !a.currentTime) return;
  if (!force && Date.now() - player.lastSave < 5000) return;
  player.lastSave = Date.now();
  const d = a.duration || 0;
  if (d && a.currentTime > d - 30) { delete state.pos[player.id]; state.done[player.id] = Date.now(); }   // quasi finita: ascoltata
  else if (a.currentTime > 5) state.pos[player.id] = { s: Math.floor(a.currentTime), t: Date.now(), d: Math.floor(d) || undefined };
  saveState(false);
}

function updatePlayer() {
  const x = byId.get(player.id), a = audio();
  if (!x) return;
  document.getElementById("pPod").textContent = `${x.pod.title} · ${when(x.ep.date)}`;
  document.getElementById("pTitle").textContent = x.ep.title;
  const pic = document.getElementById("pPic");
  pic.src = x.ep.image || x.pod.image || "../icona.png"; pic.hidden = false;
  document.getElementById("pToggle").textContent = a.paused ? "▶" : "⏸";
  document.getElementById("pSpeed").textContent = String(a.playbackRate).replace(".", ",") + "×";
  updateTime();
  if ("mediaSession" in navigator && window.MediaMetadata) {
    const img = x.ep.image || x.pod.image;
    navigator.mediaSession.metadata = new MediaMetadata({ title: x.ep.title, artist: x.pod.title, album: x.pod.author || "Podcast",
      artwork: img ? [{ src: img, sizes: "512x512" }] : [{ src: "../icona.png", sizes: "256x256", type: "image/png" }] });
  }
}
function updateTime() {
  const a = audio(), d = a.duration || byId.get(player.id)?.ep.duration || 0;
  document.getElementById("pPos").textContent = clock(a.currentTime);
  document.getElementById("pDur").textContent = d ? clock(d) : "";
  const seek = document.getElementById("pSeek");
  if (!seek.matches(":active")) seek.value = d ? Math.round(a.currentTime / d * 1000) : 0;
  if ("mediaSession" in navigator && navigator.mediaSession.setPositionState && a.duration && isFinite(a.duration)) {
    try { navigator.mediaSession.setPositionState({ duration: a.duration, position: Math.min(a.currentTime, a.duration), playbackRate: a.playbackRate }); } catch (e) { /* niente */ }
  }
}
function seekBy(sec) {
  const a = audio();
  if (!player.id) return;
  a.currentTime = Math.max(0, Math.min((a.duration || 1e9) - 1, a.currentTime + sec));
  savePosition(true);
}
function closePlayer() {
  savePosition(true);
  const a = audio();
  a.pause(); a.removeAttribute("src"); a.load();
  player.id = null;
  document.getElementById("player").hidden = true;
  document.body.classList.remove("with-player");
  if ("mediaSession" in navigator) navigator.mediaSession.metadata = null;
  renderAll();
}

const SPEEDS = [0.8, 1, 1.2, 1.5, 2];
const SLEEP_STEPS = [0, 15, 30, 60, 90];
const sleep = { minutes: 0, until: 0, timer: null };
function cycleSleep() {
  sleep.minutes = SLEEP_STEPS[(SLEEP_STEPS.indexOf(sleep.minutes) + 1) % SLEEP_STEPS.length];
  clearInterval(sleep.timer);
  sleep.until = sleep.minutes ? Date.now() + sleep.minutes * 60000 : 0;
  if (sleep.minutes) sleep.timer = setInterval(sleepTick, 15000);
  sleepTick();
}
const SLEEP_ICON = window.RADIOTRAY_TV ? "🌙" : "⏾";   // la Fire TV non ha il disegno di ⏾
function sleepTick() {
  const b = document.getElementById("pSleep");
  if (!sleep.until) { b.textContent = SLEEP_ICON; b.classList.remove("on"); b.title = "Timer di spegnimento: spento (clic: 15 minuti)"; return; }
  const left = Math.ceil((sleep.until - Date.now()) / 60000);
  if (left <= 0) { sleep.minutes = 0; sleep.until = 0; clearInterval(sleep.timer); audio().pause(); sleepTick(); return; }
  b.textContent = SLEEP_ICON + " " + left + "′"; b.classList.add("on"); b.title = `Si spegne tra ${left} minuti`;
}

function setupPlayer() {
  const a = audio();
  document.getElementById("pToggle").addEventListener("click", () => { if (player.id) a.paused ? a.play().catch(() => {}) : a.pause(); });
  document.getElementById("pBack").addEventListener("click", () => seekBy(-15));
  document.getElementById("pFwd").addEventListener("click", () => seekBy(30));
  document.getElementById("pClose").addEventListener("click", closePlayer);
  document.getElementById("pSleep").addEventListener("click", cycleSleep);
  // volume (ricordato in questo browser; sul telefono si usano i tasti del volume)
  const vol = document.getElementById("pVol"), pct = document.getElementById("pVolPct");
  const setVol = v => { a.volume = v / 100; vol.value = v; pct.textContent = v + "%"; };
  setVol(load("pc-volume", 80));
  vol.addEventListener("input", () => { setVol(Number(vol.value)); save("pc-volume", Number(vol.value)); });
  document.getElementById("pSpeed").addEventListener("click", () => {
    const next = SPEEDS[(SPEEDS.indexOf(a.playbackRate) + 1) % SPEEDS.length] || 1;
    a.playbackRate = next; save("pc-speed", next); updatePlayer();
  });
  document.getElementById("pSeek").addEventListener("input", e => { if (a.duration) a.currentTime = e.target.value / 1000 * a.duration; });
  document.getElementById("pSeek").addEventListener("change", () => savePosition(true));
  a.addEventListener("timeupdate", () => { updateTime(); savePosition(false); });
  for (const ev of ["play", "pause"]) a.addEventListener(ev, () => { updatePlayer(); savePosition(true); renderAll(); });
  a.addEventListener("pause", () => scheduleSync(4000));   // in pausa: la posizione arriva presto sugli altri dispositivi
  a.addEventListener("ended", () => {
    const id = player.id;
    delete state.pos[id]; state.done[id] = Date.now();
    const i = state.queue.indexOf(id);
    if (i >= 0) { state.queue.splice(i, 1); state.queueAt = Date.now(); }
    saveState();
    const next = state.queue[0];
    if (next) play(next); else { updatePlayer(); renderAll(); }
  });
  a.addEventListener("error", () => { if (player.id) document.getElementById("pTitle").textContent = "Puntata non disponibile (il server non risponde)"; });
  if ("mediaSession" in navigator) {
    const set = (k, f) => { try { navigator.mediaSession.setActionHandler(k, f); } catch (e) { /* non tutti i browser */ } };
    set("play", () => a.play()); set("pause", () => a.pause());
    set("seekbackward", () => seekBy(-15)); set("seekforward", () => seekBy(30));
    set("seekto", d => { a.currentTime = d.seekTime; savePosition(true); });
  }
  document.addEventListener("keydown", e => {
    if (window.RADIOTRAY_TV && e.key.startsWith("Arrow")) return;   // sulla TV le frecce spostano la selezione
    if (e.ctrlKey || e.metaKey || e.altKey || e.target.closest("input, select, textarea") || !player.id) return;
    if (e.key === " " && !e.target.closest("button")) { e.preventDefault(); a.paused ? a.play().catch(() => {}) : a.pause(); }
    else if (e.key === "ArrowLeft") { e.preventDefault(); seekBy(-15); }
    else if (e.key === "ArrowRight") { e.preventDefault(); seekBy(30); }
    else if (e.key === "ArrowUp" || e.key === "ArrowDown") {
      e.preventDefault();
      const v = document.getElementById("pVol");
      v.value = Math.max(0, Math.min(100, Number(v.value) + (e.key === "ArrowUp" ? 5 : -5)));
      v.dispatchEvent(new Event("input"));
    }
  });
  window.addEventListener("pagehide", () => savePosition(true));
  sleepTick();
}

// --- sincronizzazione (stesso Gist e stessa chiave del sito dei palinsesti) ---
const GIST_FILE = "radiotray-podcast.json", GIST_STATIONS = "radiotray-bookmarks.json", GIST_TRACKS = "radiotray-brani.json";
const sync = { busy: false, timer: null, status: "", error: "" };
const ghToken = () => load("gh-token", "");
async function gh(method, path, body) {
  const res = await fetch("https://api.github.com" + path, { method, cache: "no-store",
    headers: { Authorization: "Bearer " + ghToken(), Accept: "application/vnd.github+json", ...(body ? { "Content-Type": "application/json" } : {}) },
    body: body ? JSON.stringify(body) : undefined });
  if (res.status === 401) throw new Error("la chiave di GitHub non è valida o è scaduta");
  if (res.status === 403 || res.status === 429) {
    let message = "";
    try { message = (await res.json()).message || ""; } catch (e) { /* niente */ }
    const limited = res.status === 429 || /rate limit/i.test(message) || res.headers.get("x-ratelimit-remaining") === "0";
    if (limited) {
      // troppe richieste: GitHub chiede di aspettare
      const wait = Number(res.headers.get("retry-after")) || 0;
      const reset = res.headers.get("x-ratelimit-remaining") === "0" ? Number(res.headers.get("x-ratelimit-reset")) || 0 : 0;
      sync.pauseUntil = Math.max(Date.now() + 5 * 60000, wait ? Date.now() + wait * 1000 : 0, reset ? reset * 1000 : 0);
      throw new Error("GitHub chiede una pausa, riprovo alle " + new Intl.DateTimeFormat("it-IT", { hour: "2-digit", minute: "2-digit" }).format(new Date(sync.pauseUntil)));
    }
    // non è un limite: di solito la chiave non ha il permesso "gist" (o, se è "fine-grained", quello sui Gist)
    if (/personal access token/i.test(message))   // chiave valida, ma "fine-grained" senza i Gist (per esempio quella del ponte)
      throw new Error(`questa chiave di GitHub non può usare i Gist. Ne serve una di tipo "classic" (comincia con ghp_) con il permesso "gist": in Palinsesti radio ▸ Brani ★ premi Scollega e incolla quella giusta`);
    throw new Error(`GitHub rifiuta la richiesta (403${message ? ": " + message : ""}). Controlla che la chiave abbia il permesso "gist"`);
  }
  if (!res.ok) throw new Error("GitHub ha risposto " + res.status);
  return res.json();
}
// al massimo una sincronizzazione ogni 30 secondi; i cambi di posizione aspettano di più (vedi saveState)
function scheduleSync(delay = 4000) {
  if (!ghToken()) return;
  const due = Math.max(Date.now() + delay, (sync.last || 0) + 30000, sync.pauseUntil || 0);
  if (sync.timer && sync.due && sync.due <= due) return;   // ce n'è già una prima
  clearTimeout(sync.timer);
  sync.due = due;
  sync.timer = setTimeout(() => { sync.timer = null; sync.due = 0; syncNow(); }, due - Date.now());
}
// unione: per ogni puntata vince la posizione più recente; ascoltate: tutte; coda: quella modificata per ultima
function merge(remote) {
  const out = { pos: { ...state.pos }, done: { ...state.done }, queue: state.queue, queueAt: state.queueAt };
  for (const [id, p] of Object.entries(remote.pos || {})) if (!out.pos[id] || (p.t || 0) > (out.pos[id].t || 0)) out.pos[id] = p;
  for (const [id, t] of Object.entries(remote.done || {})) if (!out.done[id] || t > out.done[id]) out.done[id] = t;
  for (const id of Object.keys(out.done)) if (out.pos[id] && out.pos[id].t > out.done[id]) delete out.done[id]; else if (out.pos[id]) delete out.pos[id];
  if ((remote.queueAt || 0) > (state.queueAt || 0)) { out.queue = remote.queue || []; out.queueAt = remote.queueAt; }
  out.added = state.added; out.addedAt = state.addedAt;
  if ((remote.addedAt || 0) > (state.addedAt || 0)) { out.added = remote.added || []; out.addedAt = remote.addedAt; }
  // si tengono solo le puntate degli ultimi mesi (gli id che non sono più nei feed si perdono dopo un po')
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
      const found = list.find(g => g.files && g.files[GIST_STATIONS]) || list.find(g => g.files && (g.files[GIST_TRACKS] || g.files[GIST_FILE]));
      if (found) gist = await gh("GET", "/gists/" + found.id);
    }
    const body = () => JSON.stringify({ pos: state.pos, done: state.done, queue: state.queue, queueAt: state.queueAt, added: state.added, addedAt: state.addedAt });
    if (!gist) {
      gist = await gh("POST", "/gists", { description: "RadioTray: elenco delle stazioni (sincronizzazione fra i computer)", public: false,
                                          files: { [GIST_FILE]: { content: body() } } });
      save("gh-gist", gist.id);
    } else {
      save("gh-gist", gist.id);
      const file = gist.files[GIST_FILE];
      let remote = {};
      if (file) {
        let t = file.content;
        if (file.truncated && file.raw_url) t = await (await fetch(file.raw_url)).text();
        try { remote = JSON.parse(t || "{}"); } catch (e) { remote = {}; }
      }
      const before = body(), addedBefore = JSON.stringify(state.added);
      Object.assign(state, merge(remote));
      saveLocalOnly();
      if (!file || body() !== JSON.stringify({ pos: remote.pos || {}, done: remote.done || {}, queue: remote.queue || [], queueAt: remote.queueAt || 0,
                                               added: remote.added || [], addedAt: remote.addedAt || 0 }))
        await gh("PATCH", "/gists/" + gist.id, { files: { [GIST_FILE]: { content: body() } } });
      if (JSON.stringify(state.added) !== addedBefore) loadAdded();
      else if (before !== body()) renderAll();
    }
    const fmt = new Intl.DateTimeFormat("it-IT", { hour: "2-digit", minute: "2-digit" });
    sync.status = "Sincronizzato alle " + fmt.format(new Date());
  } catch (e) {
    sync.error = "Sincronizzazione non riuscita: " + e.message;
  } finally {
    sync.busy = false; renderSync();
  }
}
function saveLocalOnly() {
  save("pc-pos", state.pos); save("pc-done", state.done); save("pc-queue", state.queue); save("pc-queue-at", state.queueAt);
  save("pc-added", state.added); save("pc-added-at", state.addedAt);
}
function renderSync() {
  const el = document.getElementById("sync");
  if (!ghToken()) {
    el.innerHTML = `<a class="hint" href="../#brani" title="Collega il sito con la chiave di GitHub in Palinsesti radio ▸ Brani ★">🔄 Sincronizza fra i dispositivi</a>`;
    return;
  }
  el.innerHTML = `<span class="${sync.error ? "syncerr" : "hint"}">${esc(sync.busy ? "Sincronizzazione…" : sync.error || sync.status || "Sincronizzazione attiva")}</span>`;
}

// --- avvio ---
function select(view) {
  for (const b of document.querySelectorAll(".tabs button")) b.setAttribute("aria-selected", String(b.dataset.view === view));
  for (const v of document.querySelectorAll(".view")) v.hidden = v.id !== view;
  save("pc-view", view);
  renderAll();
}

/** #p=id del podcast o #e=id della puntata: apre la pagina del podcast (e mette in evidenza la puntata). Vero se trovato. */
function openFromHash() {
  const m = /^#([pe])=(.+)$/.exec(location.hash);
  if (!m) return true;
  const id = decodeURIComponent(m[2]);
  const x = m[1] === "e" ? byId.get(id) : null;
  const pod = m[1] === "p" ? podcasts.find(p => p.id === id) : x && x.pod;
  if (!pod || !podcasts.includes(pod)) return false;
  save("pc-show", pod.id);
  history.replaceState(null, "", location.pathname + location.search);   // ricaricando la pagina non si salta di nuovo
  select("podcast");
  if (x) {
    const el = document.querySelector(`#showDetail [data-id="${CSS.escape(id)}"]`);
    if (el) {
      el.classList.add("target");
      const notes = el.querySelector("details");
      if (notes) notes.open = true;
      el.scrollIntoView({ block: "center" });
    }
  } else window.scrollTo(0, 0);
  return true;
}

async function start() {
  const data = await (await fetch("episodi.json", { cache: "no-cache" })).json();
  fixedPodcasts = data.podcasts || [];
  fixedFeeds = new Set(fixedPodcasts.map(p => norm(p.feed)));
  podcasts = [...fixedPodcasts];
  for (const pod of podcasts) for (const ep of pod.episodes) byId.set(ep.id, { ep, pod });
  let dt = null;
  document.getElementById("dq").addEventListener("input", () => { clearTimeout(dt); dt = setTimeout(discover, 400); });
  if (data.generated) document.getElementById("generated").textContent = `Aggiornato: ${data.generated.replace("T", " ").replace("Z", " UTC")}.`;
  document.getElementById("hideDone").checked = load("pc-hide", false);
  document.getElementById("hideDone").addEventListener("change", e => { save("pc-hide", e.target.checked); renderNew(); });
  document.getElementById("q").addEventListener("input", renderSearch);
  for (const b of document.querySelectorAll(".tabs button")) b.addEventListener("click", () => { if (b.dataset.view === "podcast") save("pc-show", ""); select(b.dataset.view); });
  document.addEventListener("click", e => {
    const show = e.target.closest("[data-show]");
    if (show) { save("pc-show", show.dataset.show); renderShows(); window.scrollTo(0, 0); return; }
    if (e.target.closest("[data-back]")) { save("pc-show", ""); renderShows(); return; }
    const sk = e.target.closest("[data-seek]");
    if (sk) { seekEpisode(sk.closest("[data-id]").dataset.id, Number(sk.dataset.seek)); return; }
    const tr = e.target.closest("[data-tr]");
    if (tr) { translateIn(tr); return; }
    const add = e.target.closest("[data-add]");
    if (add) { const inInfo = !!add.closest("#podInfo"); toggleAdded(add.dataset.add); if (inInfo) setTimeout(() => openInfo(add.dataset.add), 0); return; }
    const info = e.target.closest("[data-info]");
    if (info) { openInfo(info.dataset.info); return; }
    const rm = e.target.closest("[data-remove]");
    if (rm) { toggleAdded(rm.dataset.remove); save("pc-show", ""); renderShows(); return; }
    const btn = e.target.closest("[data-act]");
    if (!btn) return;
    const id = btn.closest("[data-id]").dataset.id;
    if (btn.dataset.act === "play") play(id);
    else if (btn.dataset.act === "queue") {
      const i = state.queue.indexOf(id);
      if (i >= 0) state.queue.splice(i, 1); else state.queue.push(id);
      state.queueAt = Date.now(); saveState(); renderAll();
    } else if (btn.dataset.act === "done") {
      if (state.done[id]) delete state.done[id]; else { state.done[id] = Date.now(); delete state.pos[id]; }
      saveState(); renderAll();
    }
  });
  setupPlayer();
  renderSync();
  const added = state.added.length ? loadAdded() : Promise.resolve();
  select(load("pc-view", "nuove"));
  // collegamenti diretti (dalla pagina Oggi): #p=podcast apre il podcast, #e=puntata la mostra nella pagina del podcast
  if (!openFromHash()) added.then(openFromHash);   // una puntata dei podcast di Scopri arriva dopo
  window.addEventListener("hashchange", openFromHash);
  syncNow();
  document.addEventListener("visibilitychange", () => { if (document.hidden) { savePosition(true); scheduleSync(0); } else scheduleSync(0); });
  // con la pagina aperta e visibile si guarda ogni minuto se l'app (o un altro dispositivo) ha cambiato qualcosa
  setInterval(() => { if (!document.hidden && !sync.timer) scheduleSync(0); }, 60000);
}

start().catch(err => {
  document.getElementById("newList").innerHTML = `<p class="empty-note">Puntate non disponibili (${esc(err.message)}). Riprova tra poco.</p>`;
});
