// Film italiani di RaiPlay: catalogo (letto ogni giorno da catalogo.py), preferiti e film visti, ricerca.
// I film si guardano su RaiPlay. Preferiti e visti restano nel browser e si sincronizzano nel Gist della chiave di GitHub.
"use strict";

const RAI = "https://www.raiplay.it";
let catalog = { fasce: [], films: {} };
const FASCE_SHOWN = 12;   // film per fascia prima di "Mostra tutti"
const PAGE = 60;          // film per volta negli elenchi lunghi

const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const img = (path, width = 400) => path ? `${RAI}/resizegd/${width}x-${path}` : "";
function load(key, fallback) { try { const v = localStorage.getItem(key); return v === null ? fallback : JSON.parse(v); } catch (e) { return fallback; } }
function save(key, value) { try { localStorage.setItem(key, JSON.stringify(value)); } catch (e) { /* niente */ } }
const fold = t => String(t ?? "").normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();
const byTitle = (a, b) => catalog.films[a].title.localeCompare(catalog.films[b].title, "it");
// arrivati di recente: il giorno in cui il film è comparso nel catalogo ("" = c'era già quando si è cominciato a contare)
const NEW_DAYS = 7;
const addedOf = id => (catalog.added || {})[id] || "";
const isNew = id => { const a = addedOf(id); return !!a && (Date.now() - new Date(a + "T00:00:00Z")) / 86400000 < NEW_DAYS; };
const newIds = () => Object.keys(catalog.films).filter(isNew).sort((a, b) => addedOf(b).localeCompare(addedOf(a)) || byTitle(a, b));

// scadenza: fino a quando il film resta su RaiPlay (per molti film RaiPlay non lo dice). I giorni si contano sul calendario italiano
const END_DAYS = 30, END_SOON = 7, END_ALERT = 3;
const romeDay = d => new Intl.DateTimeFormat("en-CA", { timeZone: "Europe/Rome", year: "numeric", month: "2-digit", day: "2-digit" }).format(d);
function daysLeft(id) {
  const ends = (catalog.films[id] || {}).ends;
  if (!ends || new Date(ends) < Date.now()) return Infinity;
  return Math.round((new Date(romeDay(new Date(ends))) - new Date(romeDay(new Date()))) / 86400000);
}
const isEnding = (id, days = END_DAYS) => daysLeft(id) <= days;
const byEnd = (a, b) => (daysLeft(a) - daysLeft(b)) || byTitle(a, b);
function endText(id) {
  const n = daysLeft(id), d = new Date(catalog.films[id].ends), f = o => new Intl.DateTimeFormat("it-IT", { timeZone: "Europe/Rome", ...o }).format(d);
  return n === 0 ? "ultimo giorno" : n === 1 ? "fino a domani" : n < 7 ? "fino a " + f({ weekday: "long", day: "numeric" })
    : ("fino al " + f({ day: "numeric", month: "long", ...(n > 300 ? { year: "numeric" } : {}) })).replace(/al 1 /, "al 1° ").replace(/al (8|11) /, "all'$1 ");
}

// --- stato: {id: {on, t}} come sul sito delle serie (t = quando è cambiato, per unire i dispositivi) ---
const state = { fav: load("fm-fav", {}), seen: load("fm-seen", {}), people: load("fm-people", {}) };
const isFav = id => !!(state.fav[id] && state.fav[id].on);
const isSeen = id => !!(state.seen[id] && state.seen[id].on);
function setFlag(map, key, on) {
  map[key] = { on, t: Date.now() };
  save("fm-fav", state.fav); save("fm-seen", state.seen); save("fm-people", state.people);
  scheduleSync();
}

// --- registi e attori che segui: i loro film nuovi in "I miei film" e, se vuoi, una notifica ---
// (la chiave è il nome in minuscolo e senza accenti, il valore tiene anche il nome da mostrare)
const personKey = n => fold(n).replace(/[^a-z0-9 ]+/g, " ").replace(/\s+/g, " ").trim();
const followedPeople = () => Object.entries(state.people).filter(([, v]) => v && v.on).map(([k, v]) => ({ key: k, name: v.name || k }));
const isPerson = n => !!(state.people[personKey(n)] && state.people[personKey(n)].on);
const namesOf = text => String(text || "").split(/,|\be con\b|\be\b(?=\s+[A-ZÀ-Ý])/).map(x => x.replace(/^\s*(con|e)\s+/i, "").trim()).filter(x => x.length > 2);
// i film di una persona: il suo nome (tutte le parole) tra regia e attori
function filmsOf(key) {
  const words = key.split(" ");
  return Object.keys(catalog.films).filter(id => {
    const m = catalog.films[id], hay = " " + personKey(m.direction + " , " + m.actors) + " ";
    return words.every(w => hay.includes(" " + w + " "));
  });
}
function followPerson(name, on) {
  const key = personKey(name);
  if (!key) return;
  state.people[key] = { on, t: Date.now(), name: name.trim() };
  // i film che ci sono già non sono "nuovi": niente notifiche per quelli
  if (on) { for (const id of filmsOf(key)) notified.add(id); save("fm-notified", [...notified]); }
  save("fm-people", state.people);
  scheduleSync();
}
// film nuovi (arrivati negli ultimi 30 giorni) delle persone che segui, non ancora visti
function peopleFresh() {
  const out = new Map();
  for (const p of followedPeople()) for (const id of filmsOf(p.key)) {
    const a = addedOf(id);
    if (a && (Date.now() - new Date(a + "T00:00:00Z")) / 86400000 < 30 && !isSeen(id)) out.set(id, (out.get(id) || []).concat(p.name));
  }
  return [...out.entries()].sort((a, b) => addedOf(b[0]).localeCompare(addedOf(a[0])));
}
const notified = new Set(load("fm-notified", []));
const alertsOn = () => load("fm-alerts", false) && "Notification" in window && Notification.permission === "granted";
function checkPeopleAlerts() {
  const fresh = peopleFresh().filter(([id]) => !notified.has(id));
  for (const [id, who] of fresh) {
    notified.add(id);
    if (alertsOn()) {
      const m = catalog.films[id];
      const n = new Notification(`🎬 ${m.title}`, { body: `Nuovo su RaiPlay, con ${who.join(", ")}`, tag: "fm-" + id });
      n.onclick = () => { window.focus(); location.hash = "#f=" + encodeURIComponent(id); n.close(); };
    }
  }
  if (fresh.length) save("fm-notified", [...notified]);
}

// --- preferiti ancora da vedere che stanno per scadere: un avviso solo per ognuno, tre giorni prima ---
const endNotified = new Set(load("fm-endnotified", []));
const endAlertsOn = () => load("fm-endalerts", false) && "Notification" in window && Notification.permission === "granted";
function checkEndAlerts() {
  if (!endAlertsOn()) return;
  const key = id => id + "|" + catalog.films[id].ends;   // se RaiPlay proroga il film, la nuova scadenza si avvisa di nuovo
  const due = Object.keys(catalog.films).filter(id => isFav(id) && !isSeen(id) && isEnding(id, END_ALERT) && !endNotified.has(key(id))).sort(byEnd);
  const show = (title, body, tag, hash) => {
    const n = new Notification(title, { body, tag });
    n.onclick = () => { window.focus(); location.hash = hash; n.close(); };
  };
  for (const id of due.slice(0, 3)) show("🎬 " + catalog.films[id].title, "Su RaiPlay " + (daysLeft(id) ? endText(id) : "solo fino a stasera"), "fm-end-" + id, "#f=" + encodeURIComponent(id));
  if (due.length > 3) show(due.length === 4 ? "🎬 Un altro preferito in scadenza" : `🎬 Altri ${due.length - 3} preferiti in scadenza`, "Sono tutti in «I miei film»", "fm-end-altri", "");
  if (!due.length) return;
  for (const id of due) endNotified.add(key(id));
  save("fm-endnotified", [...endNotified].slice(-500));
}

// --- filtri ---
const THIS_YEAR = new Date().getFullYear();
const filters = () => ({ genre: load("fm-genre", ""), decade: load("fm-decade", ""), length: load("fm-length", ""),
  sort: load("fm-sort", "fasce"), watch: load("fm-watch", ""), favOnly: load("fm-favonly", false) });
function decadeOf(y) { return !y ? "" : y < 1950 ? "old" : String(Math.floor(y / 10) * 10); }
const decadeLabel = d => d === "now" ? `usciti nel ${THIS_YEAR}` : d === "old" ? "prima del 1950" : d ? `anni ${d}` : "";
function match(id, f) {
  const m = catalog.films[id];
  return (!f.genre || m.genres.includes(f.genre)) && (!f.decade || (f.decade === "now" ? m.year === THIS_YEAR : decadeOf(m.year) === f.decade))
    && (!f.length || (f.length === "short" ? m.minutes && m.minutes < 60 : !m.minutes || m.minutes >= 60))
    && (!f.watch || (f.watch === "done" ? isSeen(id) : !isSeen(id))) && (!f.favOnly || isFav(id));
}
function sortIds(ids, how) {
  const F = catalog.films;
  if (how === "new") return ids.sort((a, b) => (F[b].year || 0) - (F[a].year || 0) || byTitle(a, b));
  if (how === "old") return ids.sort((a, b) => (F[a].year || 9999) - (F[b].year || 9999) || byTitle(a, b));
  if (how === "added") return ids.sort((a, b) => addedOf(b).localeCompare(addedOf(a)) || (F[b].year || 0) - (F[a].year || 0) || byTitle(a, b));
  if (how === "ending") return ids.sort(byEnd);
  if (how === "short") return ids.sort((a, b) => (F[a].minutes || 999) - (F[b].minutes || 999) || byTitle(a, b));
  return ids.sort(byTitle);
}
const SORT_NAMES = { ending: "in scadenza", added: "arrivati di recente", new: "dal più recente", old: "dal più vecchio", short: "dal più corto" };
const WATCH_NAMES = { todo: "da vedere", done: "già visti" };

// --- locandine ---
const arrivedText = id => {
  const days = Math.floor((Date.now() - new Date(addedOf(id) + "T00:00:00Z")) / 86400000);
  return days <= 0 ? "oggi" : days === 1 ? "ieri" : `${days} giorni fa`;
};
const meta = m => [m.year, m.minutes ? m.minutes + " min" : "", m.genres[0]].filter(Boolean).join(" · ");
const starHtml = id => `<button type="button" class="star${isFav(id) ? " on" : ""}" data-fav="${esc(id)}" title="${isFav(id) ? "Togli dai preferiti" : "Aggiungi ai preferiti"}"
  aria-label="${isFav(id) ? "Togli dai preferiti" : "Aggiungi ai preferiti"}">${isFav(id) ? "★" : "☆"}</button>`;
function card(id) {
  const m = catalog.films[id];
  if (!m) return "";
  return `<a class="card${isSeen(id) ? " watched" : ""}" href="#f=${encodeURIComponent(id)}">${starHtml(id)}
    ${m.image ? `<img src="${esc(img(m.image))}" alt="" loading="lazy" referrerpolicy="no-referrer">` : `<span class="noimg">🎬</span>`}
    <b>${esc(m.title)}</b><small>${esc(meta(m))}</small>${isSeen(id) ? `<span class="wbadge done">✓ visto</span>` : isEnding(id) ? `<span class="wbadge ending">${esc(endText(id))}</span>` : isNew(id) ? `<span class="wbadge">arrivato ${esc(arrivedText(id))}</span>` : ""}</a>`;
}
// un elenco lungo si mostra a pezzi: "Mostra altri 60"
const lists = new Map();
function cardsHtml(key, ids, shown = PAGE) {
  lists.set(key, ids);
  return `<div class="cards">${ids.slice(0, shown).map(card).join("")}</div>`
    + (ids.length > shown ? `<button class="more" data-more="${esc(key)}" data-shown="${shown}">Mostra altri ${Math.min(PAGE, ids.length - shown)} (di ${ids.length})</button>` : "");
}

function renderFilms() {
  const list = document.getElementById("filmList"), f = filters();
  const all = Object.keys(catalog.films);
  if (f.genre || f.decade || f.length || f.watch || f.favOnly || f.sort !== "fasce") {
    const ids = sortIds(all.filter(id => match(id, f)), f.sort === "fasce" ? "az" : f.sort);
    const label = [f.favOnly ? "Preferiti" : "", f.genre, decadeLabel(f.decade), f.length === "short" ? "cortometraggi" : f.length ? "lungometraggi" : "",
      WATCH_NAMES[f.watch] || ""].filter(Boolean).join(" · ") || "Tutti i film";
    // anche con i filtri, in cima i film appena arrivati che li rispettano (tranne se l'ordine è già "arrivati di recente")
    const fresh = f.sort === "added" || f.sort === "ending" ? [] : newIds().filter(id => match(id, f));
    list.innerHTML = (fresh.length ? `<section class="fascia"><h2>Appena arrivati su RaiPlay (${fresh.length}, ultimi ${NEW_DAYS} giorni)</h2>
      ${cardsHtml("filtro-nuovi", fresh, FASCE_SHOWN)}</section>` : "")
      + `<section class="fascia"><h2>${esc(label)} (${ids.length})${SORT_NAMES[f.sort] ? " · " + SORT_NAMES[f.sort] : ""}</h2>
      ${ids.length ? cardsHtml("filtro", ids) : `<p class="hint">${f.favOnly && !Object.keys(state.fav).some(isFav) ? "Nessun preferito: premi ☆ su una locandina o nella scheda." : "Nessun film."}</p>`}</section>`;
    return;
  }
  // le fasce di RaiPlay (Novità, Top 10, …), poi tutti i film dalla A alla Z
  const favs = all.filter(isFav).sort(byTitle);
  const fresh = newIds();
  const ending = all.filter(id => isEnding(id, END_SOON) && !isSeen(id)).sort((a, b) => (isFav(b) - isFav(a)) || byEnd(a, b));   // prima i preferiti
  const fasce = (favs.length ? [{ name: `I tuoi preferiti (${favs.length})`, ids: favs, all: true }] : [])
    .concat(ending.length ? [{ name: `Ultimi giorni su RaiPlay (${ending.length}, entro una settimana)`, ids: ending }] : [])
    .concat(fresh.length ? [{ name: `Appena arrivati su RaiPlay (${fresh.length}, ultimi ${NEW_DAYS} giorni)`, ids: fresh }] : [])
    .concat(catalog.fasce, [{ name: `Tutti dalla A alla Z (${all.length})`, ids: all.sort(byTitle), all: true }]);
  list.innerHTML = fasce.map((x, i) => `<section class="fascia"><h2>${esc(x.name)}</h2>
    ${cardsHtml("fascia" + i, x.ids, x.all ? PAGE : FASCE_SHOWN)}</section>`).join("");
}

function fillFilters() {
  const count = new Map(), decades = new Set();
  for (const m of Object.values(catalog.films)) {
    for (const g of m.genres) count.set(g, (count.get(g) || 0) + 1);
    if (m.year) decades.add(decadeOf(m.year));
  }
  const genre = document.getElementById("genre");
  genre.innerHTML = `<option value="">tutti</option>` + [...count.keys()].sort((a, b) => a.localeCompare(b, "it"))
    .map(g => `<option value="${esc(g)}">${esc(g)} (${count.get(g)})</option>`).join("");
  const decade = document.getElementById("decade");
  // "quest'anno" segue il calendario: dal 1° gennaio diventa da solo l'anno nuovo
  const thisYear = Object.values(catalog.films).filter(m => m.year === THIS_YEAR).length;
  decade.innerHTML = `<option value="">tutti</option><option value="now">solo quest'anno (${THIS_YEAR}, ${thisYear} film)</option>` + [...decades].filter(d => d !== "old").sort((a, b) => b - a)
    .map(d => `<option value="${d}">anni ${d}${Number(d) + 9 >= THIS_YEAR ? ` (fino al ${THIS_YEAR})` : ""}</option>`).join("")
    + (decades.has("old") ? `<option value="old">prima del 1950</option>` : "");
  const f = filters();
  for (const [id, key, value] of [["genre", "fm-genre", f.genre], ["decade", "fm-decade", f.decade], ["length", "fm-length", f.length],
                                  ["sort", "fm-sort", f.sort], ["watch", "fm-watch", f.watch]]) {
    const sel = document.getElementById(id);
    sel.value = value;
    if (sel.selectedIndex < 0) sel.value = id === "sort" ? "fasce" : "";
    sel.addEventListener("change", () => { save(key, sel.value); renderFilms(); });
  }
  const fav = document.getElementById("favOnly");
  fav.checked = f.favOnly;
  fav.addEventListener("change", () => { save("fm-favonly", fav.checked); renderFilms(); });
}

// --- cerca ---
function renderSearch() {
  const out = document.getElementById("results"), onlyFav = load("fm-favonly-cerca", false);
  const words = fold(document.getElementById("q").value).split(/\s+/).filter(Boolean);
  if (words.join("").length < 2) {
    const ids = onlyFav ? Object.keys(catalog.films).filter(isFav).sort(byTitle) : [];
    out.innerHTML = onlyFav ? (ids.length ? cardsHtml("cerca", ids) : `<p class="hint">Nessun preferito: premi ☆ su una locandina o nella scheda.</p>`)
      : `<p class="hint">Scrivi almeno due lettere.</p>`;
    return;
  }
  const ids = Object.keys(catalog.films).filter(id => {
    const m = catalog.films[id];
    if (onlyFav && !isFav(id)) return false;
    const text = fold([m.title, m.direction, m.actors, m.label, m.genres.join(" "), m.subgenres.join(" "), m.vanity, m.description, m.year].join(" "));
    return words.every(w => text.includes(w));
  }).sort((a, b) => (fold(catalog.films[b].title).includes(words[0]) - fold(catalog.films[a].title).includes(words[0])) || byTitle(a, b));
  out.innerHTML = ids.length ? `<p class="hint">${ids.length} film</p>` + cardsHtml("cerca", ids) : `<p class="hint">Nessun film trovato.</p>`;
}

// --- scheda ---
let lastView = "film", openedHere = false;
function renderFilm(id) {
  const box = document.getElementById("scheda"), m = catalog.films[id];
  box.dataset.id = id;
  if (!m) { box.innerHTML = `<button class="back" data-back>← Indietro</button><p class="hint">Film non trovato: forse non è più su RaiPlay.</p>`; return; }
  const watch = RAI + (m.video || m.link);
  box.innerHTML = `<button class="back" data-back>← Indietro</button>
    <div class="head">${m.image ? `<img src="${esc(img(m.image, 800))}" alt="" referrerpolicy="no-referrer">` : ""}
      <div><h2>${esc(m.title)}</h2>
        <div class="meta">${esc([m.year, m.minutes ? m.minutes + " min" : "", m.countries.join(", ")].filter(Boolean).join(" · "))}</div>
        ${daysLeft(id) < 730 ? `<div class="meta${isEnding(id) ? " ending" : ""}">Su RaiPlay ${esc(endText(id))}</div>` : ""}
        <div class="tags">${m.genres.concat(m.subgenres).map(g => `<span>${esc(g)}</span>`).join("")}</div>
        ${m.vanity ? `<p class="vanity">${esc(m.vanity)}</p>` : ""}
        ${m.description ? `<p>${esc(m.description)}</p>` : ""}
        <p class="credits">${m.direction ? `<b>Regia:</b> ${peopleHtml(m.direction)}<br>` : ""}${m.actors ? `<b>Con:</b> ${peopleHtml(m.actors)}` : ""}</p>
        <p class="hint">Premi ☆ accanto a un nome per seguire quella persona: i suoi film nuovi ti aspettano in "I miei film".</p>
        <div class="headact">
          <a class="raiplay" href="${esc(watch)}" target="_blank" rel="noopener">▶ Guarda su RaiPlay</a>
          <button type="button" class="favbtn${isFav(id) ? " on" : ""}" data-fav="${esc(id)}">${isFav(id) ? "★ Preferito" : "☆ Preferito"}</button>
          <button type="button" class="seenfilm${isSeen(id) ? " on" : ""}" data-seen="${esc(id)}">${isSeen(id) ? "✓ Visto" : "Segna come visto"}</button>
        </div></div></div>`;
}

const personBtn = n => `<button type="button" class="person${isPerson(n) ? " on" : ""}" data-person="${esc(n)}" title="${isPerson(n) ? "Smetti di seguire" : "Segui"} ${esc(n)}">${esc(n)} ${isPerson(n) ? "★" : "☆"}</button>`;
const peopleHtml = text => namesOf(text).map(personBtn).join(" ");

// --- i miei film: preferiti da vedere, poi i film visti (i più recenti prima) ---
function renderMine() {
  const box = document.getElementById("mineList");
  const ids = Object.keys(catalog.films);
  const wanted = ids.filter(id => isFav(id) && !isSeen(id));
  const ending = wanted.filter(id => isEnding(id)).sort(byEnd);
  const todo = wanted.filter(id => !isEnding(id)).sort((a, b) => state.fav[b].t - state.fav[a].t);
  const endBox = !wanted.length ? "" : `<section class="fascia"><h2>Da vedere prima che scadano (${ending.length})</h2>
    <div class="peoplebar"><label class="hint favonly"><input type="checkbox" id="endAlerts"${load("fm-endalerts", false) ? " checked" : ""}> Avvisami tre giorni prima (con il sito aperto)</label></div>
    ${ending.length ? cardsHtml("mine-ending", ending) : `<p class="hint">Nessun preferito in scadenza nei prossimi ${END_DAYS} giorni, per quello che dice RaiPlay.</p>`}</section>`;
  const done = ids.filter(isSeen).sort((a, b) => state.seen[b].t - state.seen[a].t);
  const gone = Object.keys(state.fav).filter(id => isFav(id) && !catalog.films[id]).length;
  const people = followedPeople().sort((a, b) => a.name.localeCompare(b.name, "it"));
  const fresh = peopleFresh();
  const peopleBox = `<section class="fascia"><h2>Registi e attori che segui (${people.length})</h2>
    <div class="peoplebar">${people.map(p => `<button type="button" class="person on" data-person="${esc(p.name)}" title="Smetti di seguire ${esc(p.name)}">${esc(p.name)} ✕</button>`).join(" ")}
      <form id="addPerson" class="addperson"><input id="personName" type="text" placeholder="Aggiungi un nome (per esempio Paola Cortellesi)" autocomplete="off">
      <button type="submit">+ Segui</button></form>
      <label class="hint favonly"><input type="checkbox" id="peopleAlerts"${load("fm-alerts", false) ? " checked" : ""}> Avvisami dei loro nuovi film</label></div>
    ${people.length ? (fresh.length ? `<h2 class="sub">I loro film arrivati su RaiPlay (ultimi 30 giorni)</h2>${cardsHtml("mine-people", fresh.map(([id]) => id), FASCE_SHOWN)}`
        : `<p class="hint">Nessun loro film nuovo negli ultimi 30 giorni. Quando ne arriva uno lo trovi qui${load("fm-alerts", false) ? " e ricevi un avviso" : ""}.</p>`)
      : `<p class="hint">Apri un film e premi ☆ accanto al nome del regista o di un attore, oppure scrivi un nome qui sopra.</p>`}</section>`;
  box.innerHTML = endBox + peopleBox + `<section class="fascia"><h2>Da vedere (${todo.length})</h2>${todo.length ? cardsHtml("mine-todo", todo)
      : `<p class="hint">Premi ☆ su un film per ritrovarlo qui.</p>`}</section>`
    + (done.length ? `<section class="fascia"><h2>Già visti (${done.length})</h2>${cardsHtml("mine-done", done, 24)}</section>` : "")
    + (gone ? `<p class="hint">${gone === 1 ? "Un preferito non è più" : gone + " preferiti non sono più"} nel catalogo di RaiPlay.</p>` : "");
}

// --- sincronizzazione nel Gist della chiave di GitHub (la stessa degli altri siti), file radiotray-film.json ---
const GIST_FILE = "radiotray-film.json", GIST_STATIONS = "radiotray-bookmarks.json";
const sync = { busy: false, timer: null, due: 0, last: 0, status: "", error: "", pauseUntil: 0 };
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
    const body = () => JSON.stringify({ fav: state.fav, seen: state.seen, people: state.people });
    if (!gist) {
      gist = await gh("POST", "/gists", { description: "RadioTray: elenco delle stazioni (sincronizzazione fra i computer)", public: false,
                                          files: { [GIST_FILE]: { content: body() } } });
    } else {
      const file = gist.files[GIST_FILE];
      let remote = {};
      if (file) {
        let text = file.content;
        if (file.truncated && file.raw_url) text = await (await fetch(file.raw_url)).text();
        try { remote = JSON.parse(text || "{}"); } catch (e) { remote = {}; }
      }
      const before = body();
      state.fav = mergeFlags(state.fav, remote.fav);
      state.seen = mergeFlags(state.seen, remote.seen);
      state.people = mergeFlags(state.people, remote.people);
      save("fm-fav", state.fav); save("fm-seen", state.seen); save("fm-people", state.people);
      const remoteBody = JSON.stringify({ fav: mergeFlags({}, remote.fav), seen: mergeFlags({}, remote.seen), people: mergeFlags({}, remote.people) });
      if ((!file && (Object.keys(state.fav).length || Object.keys(state.seen).length)) || (file && body() !== remoteBody))
        await gh("PATCH", "/gists/" + gist.id, { files: { [GIST_FILE]: { content: body() } } });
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
  if (!ghToken()) {
    el.innerHTML = `<a class="hint" href="../#brani" title="Collega il sito con la chiave di GitHub in Palinsesti radio ▸ Brani ★">🔄 Sincronizza fra i dispositivi</a>`;
    return;
  }
  el.innerHTML = `<span class="hint${sync.error ? " syncerr" : ""}">${esc(sync.busy ? "Sincronizzazione…" : sync.error || sync.status || "Sincronizzazione attiva")}</span>`;
}

// dopo un cambio (qui o da un altro dispositivo): stelline e segni sulle locandine, poi gli elenchi che ne dipendono
function refresh() {
  for (const b of document.querySelectorAll("[data-fav]")) {
    const on = isFav(b.dataset.fav);
    b.classList.toggle("on", on);
    b.textContent = b.classList.contains("favbtn") ? (on ? "★ Preferito" : "☆ Preferito") : (on ? "★" : "☆");
    b.title = on ? "Togli dai preferiti" : "Aggiungi ai preferiti";
  }
  for (const b of document.querySelectorAll("[data-seen]")) {
    const on = isSeen(b.dataset.seen);
    b.classList.toggle("on", on);
    b.textContent = on ? "✓ Visto" : "Segna come visto";
  }
  // l'elenco visibile si ridisegna solo se filtra per preferiti o visione (per non far saltare la pagina)
  const f = filters();
  if (document.getElementById("film").hidden || f.favOnly || f.watch) renderFilms();
  if (!document.getElementById("miei").hidden) renderMine();
  if (!document.getElementById("cerca").hidden && load("fm-favonly-cerca", false)) renderSearch();
}

// --- viste e indirizzo (#f=iosonobabbonatale apre la scheda) ---
function select(view) {
  if (view !== "scheda") { lastView = view; save("fm-view", view); }
  for (const s of document.querySelectorAll(".view")) s.hidden = s.id !== view;
  for (const b of document.querySelectorAll(".tabs button")) b.setAttribute("aria-selected", String(b.dataset.view === view));
  if (view === "cerca") { renderSearch(); document.getElementById("q").focus(); }
  if (view === "miei") renderMine();
  if (view === "film") renderFilms();
}
function route() {
  const m = /^#f=([^&]+)/.exec(location.hash);
  if (m) { renderFilm(decodeURIComponent(m[1])); select("scheda"); window.scrollTo(0, 0); }
  else select(lastView);
}

async function start() {
  try {
    catalog = await (await fetch("catalogo.json", { cache: "no-cache" })).json();
  } catch (e) {
    document.getElementById("filmList").innerHTML = `<p class="hint">Catalogo non disponibile, riprova tra poco.</p>`;
    return;
  }
  if (catalog.generated) document.getElementById("generated").textContent = `Catalogo del ${new Intl.DateTimeFormat("it-IT",
    { day: "numeric", month: "long", hour: "2-digit", minute: "2-digit" }).format(new Date(catalog.generated))}: ${Object.keys(catalog.films).length} film.`;
  fillFilters();
  lastView = load("fm-view", "film");
  for (const b of document.querySelectorAll(".tabs button")) b.addEventListener("click", () => {
    if (location.hash) history.pushState(null, "", location.pathname + location.search);
    select(b.dataset.view);
  });
  document.getElementById("q").addEventListener("input", renderSearch);
  const favCerca = document.getElementById("favCerca");
  favCerca.checked = load("fm-favonly-cerca", false);
  favCerca.addEventListener("change", () => { save("fm-favonly-cerca", favCerca.checked); renderSearch(); });
  document.addEventListener("click", e => {
    const more = e.target.closest("[data-more]");
    if (more) {
      const ids = lists.get(more.dataset.more) || [], shown = Number(more.dataset.shown), next = shown + PAGE;
      more.previousElementSibling.insertAdjacentHTML("beforeend", ids.slice(shown, next).map(card).join(""));
      if (next >= ids.length) more.remove();
      else { more.dataset.shown = next; more.textContent = `Mostra altri ${Math.min(PAGE, ids.length - next)} (di ${ids.length})`; }
      return;
    }
    if (e.target.closest("[data-back]")) {
      if (openedHere) history.back();
      else { history.pushState(null, "", location.pathname); select(lastView); }
      return;
    }
    const fav = e.target.closest("[data-fav]");
    if (fav) { e.preventDefault(); setFlag(state.fav, fav.dataset.fav, !isFav(fav.dataset.fav)); refresh(); return; }
    const person = e.target.closest("[data-person]");
    if (person) {
      const n = person.dataset.person;
      followPerson(n, !isPerson(n));
      for (const b of document.querySelectorAll("#scheda [data-person]")) b.outerHTML = personBtn(b.dataset.person);
      if (!document.getElementById("miei").hidden) renderMine();
      return;
    }
    const seen = e.target.closest("[data-seen]");
    if (seen) { setFlag(state.seen, seen.dataset.seen, !isSeen(seen.dataset.seen)); refresh(); }
  });
  window.addEventListener("hashchange", () => { openedHere = /^#f=/.test(location.hash); route(); });
  document.addEventListener("submit", e => {
    if (e.target.id !== "addPerson") return;
    e.preventDefault();
    const n = document.getElementById("personName").value.trim();
    if (n.length > 2) { followPerson(n, true); renderMine(); }
  });
  document.addEventListener("change", async e => {
    const key = { peopleAlerts: "fm-alerts", endAlerts: "fm-endalerts" }[e.target.id];
    if (!key) return;
    const wanted = e.target.checked;
    let on = wanted && "Notification" in window;
    if (on && Notification.permission !== "granted") on = (await Notification.requestPermission()) === "granted";
    e.target.checked = on;
    save(key, on);
    if (on && key === "fm-endalerts") checkEndAlerts();
    if (wanted && !on) alert("Le notifiche sono bloccate per questo sito: si sbloccano dal lucchetto accanto all'indirizzo.");
  });
  checkPeopleAlerts();
  checkEndAlerts();
  setInterval(checkEndAlerts, 60 * 60000);
  renderSync();
  syncNow();
  document.addEventListener("visibilitychange", () => { if (!document.hidden) scheduleSync(0); });
  setInterval(() => { if (!document.hidden && !sync.timer) scheduleSync(0); }, 120000);
  route();
}

start();
