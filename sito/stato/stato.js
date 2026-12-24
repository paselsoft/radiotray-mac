// Stato dei siti: quando sono stati aggiornati i dati, come sono andati i lavori automatici su GitHub, se la
// sincronizzazione con la chiave di GitHub funziona e cosa c'è in questo browser.
"use strict";

const REPO = "paselsoft/radiotray-mac";
const HOUR = 3600000;
const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
function load(key, fallback) { try { const v = localStorage.getItem(key); return v === null ? fallback : JSON.parse(v); } catch (e) { return fallback; } }

const when = iso => {
  if (!iso) return "data sconosciuta";
  const d = new Date(iso), mins = Math.round((Date.now() - d) / 60000);
  const abs = new Intl.DateTimeFormat("it-IT", { weekday: "short", day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" }).format(d);
  const rel = mins < 1 ? "adesso" : mins < 60 ? `${mins} min fa` : mins < 48 * 60 ? `${Math.round(mins / 60)} ore fa` : `${Math.round(mins / 1440)} giorni fa`;
  return `${abs} (${rel})`;
};
const item = (icon, title, text) => `<li><span>${icon}</span><span class="what"><b>${title}</b><small>${text}</small></span></li>`;
const list = rows => `<ul class="checks">${rows.join("")}</ul>`;

// --- dati dei siti: il campo "generated" di ogni file e quanto può essere vecchio prima di essere in ritardo ---
const FILES = [
  { name: "Guida TV e notizie (pagina Oggi)", url: "../oggi/inarrivo.json", max: 3, count: j => `${(j.prime || []).length} prime serate, ${(j.news || []).length} notizie` },
  { name: "Palinsesti Rai (Radio 1, 2, 3)", url: "../rai.json", max: 3, count: j => `${(j.radios || []).length} radio` },
  { name: "Puntate dei podcast", url: "../podcast/episodi.json", max: 3, count: j => `${(j.podcasts || []).length} podcast, ${(j.podcasts || []).reduce((n, p) => n + (p.episodes || []).length, 0)} puntate` },
  { name: "Catalogo delle serie e dei programmi", url: "../serie/catalogo.json", max: 30, count: j => `${Object.keys(j.titles || {}).length} titoli` },
  { name: "Catalogo dei film italiani", url: "../film/catalogo.json", max: 30, count: j => `${Object.keys(j.films || {}).length} film` },
];
async function checkData() {
  const rows = await Promise.all(FILES.map(async f => {
    try {
      const res = await fetch(f.url, { cache: "no-cache" });
      if (!res.ok) throw new Error("risposta " + res.status);
      const j = await res.json(), age = j.generated ? (Date.now() - new Date(j.generated)) / HOUR : Infinity;
      const icon = age <= f.max ? "✅" : age <= f.max * 3 ? "⚠️" : "❌";
      return item(icon, esc(f.name), `aggiornato ${esc(when(j.generated))} · ${esc(f.count(j))}${age > f.max ? ` · dovrebbe aggiornarsi ogni ${f.max <= 3 ? "ora" : "giorno"}` : ""}`);
    } catch (e) {
      return item("❌", esc(f.name), "non letto: " + esc(e.message));
    }
  }));
  // i palinsesti delle radio private cambiano a mano: la data dell'ultima modifica nel repository
  try {
    const c = await (await fetch(`https://api.github.com/repos/${REPO}/commits?path=palinsesti&per_page=1`)).json();
    const d = c[0] && c[0].commit.committer.date;
    const pal = await (await fetch("../palinsesti.json", { cache: "no-cache" })).json();
    rows.push(item("✅", "Palinsesti delle radio private", `ultima modifica ${esc(when(d))} · ${(pal.radios || []).length} radio, ${(pal.radios || []).reduce((n, r) => n + (r.shows || []).length, 0)} programmi`));
  } catch (e) {
    rows.push(item("⚠️", "Palinsesti delle radio private", "data dell'ultima modifica non letta"));
  }
  document.getElementById("data").innerHTML = list(rows);
}

// --- lavori su GitHub: l'aggiornamento del sito, il controllo dei palinsesti, le segnalazioni aperte, l'ultima versione ---
const gh = path => fetch("https://api.github.com/repos/" + REPO + path, { cache: "no-store" }).then(r => { if (!r.ok) throw new Error("GitHub " + r.status); return r.json(); });
const runRow = (title, run, maxHours) => {
  if (!run) return item("⚠️", title, "nessuna esecuzione");
  const age = (Date.now() - new Date(run.created_at)) / HOUR;
  const ok = run.conclusion === "success", going = run.status !== "completed";
  const icon = going ? "⏳" : !ok ? "❌" : age > maxHours ? "⚠️" : "✅";
  return item(icon, title, `<a href="${esc(run.html_url)}" target="_blank" rel="noopener">${going ? "in corso" : ok ? "riuscito" : "non riuscito"}</a> ${esc(when(run.created_at))}`);
};
async function checkGitHub() {
  const rows = [];
  try {
    const [site, pal, issues, rel] = await Promise.all([
      gh("/actions/workflows/pages.yml/runs?per_page=1").then(j => j.workflow_runs[0]),
      gh("/actions/workflows/palinsesti-controllo.yml/runs?per_page=1").then(j => j.workflow_runs[0]).catch(() => null),
      gh("/issues?state=open&per_page=50").catch(() => []),
      gh("/releases/latest").catch(() => null),
    ]);
    rows.push(runRow("Aggiornamento del sito (ogni ora)", site, 3));
    rows.push(runRow("Controllo dei palinsesti (ogni lunedì)", pal, 8 * 24));
    const open = (issues || []).filter(i => !i.pull_request && /^Palinsesti da controllare/.test(i.title));
    rows.push(open.length
      ? item("⚠️", "Segnalazioni sui palinsesti", open.map(i => `<a href="${esc(i.html_url)}" target="_blank" rel="noopener">${esc(i.title)}</a>`).join(", ") + " · da guardare")
      : item("✅", "Segnalazioni sui palinsesti", "nessuna aperta"));
    if (rel) rows.push(item("ℹ️", "Ultima versione delle app", `<a href="${esc(rel.html_url)}" target="_blank" rel="noopener">${esc(rel.tag_name)}</a> del ${esc(when(rel.published_at))}`));
  } catch (e) {
    rows.push(item("⚠️", "GitHub", "non raggiungibile (" + esc(e.message) + "): riprova tra poco"));
  }
  document.getElementById("gh").innerHTML = list(rows);
}

// --- sincronizzazione: la chiave di GitHub di questo browser e i file nel Gist ---
const GIST_FILES = { "radiotray-bookmarks.json": "stazioni (app)", "radiotray-brani.json": "brani ★", "radiotray-podcast.json": "podcast",
  "radiotray-serie.json": "serie seguite e viste", "radiotray-serie-preferiti.json": "serie preferite", "radiotray-film.json": "film, registi e attori" };
async function checkSync() {
  const box = document.getElementById("sync"), token = load("gh-token", "");
  if (!token) {
    box.innerHTML = list([item("⚠️", "Non attiva in questo browser", `Collega la chiave di GitHub in <a href="../#brani">Palinsesti radio ▸ Brani ★</a> per avere gli stessi dati su tutti i dispositivi.`)]);
    return;
  }
  const id = load("gh-gist", "");
  try {
    if (!id) throw new Error("il Gist non è ancora stato creato: apri uno dei siti e attendi un minuto");
    const res = await fetch("https://api.github.com/gists/" + id, { cache: "no-store", headers: { Authorization: "Bearer " + token, Accept: "application/vnd.github+json" } });
    if (res.status === 401) throw new Error("la chiave non è valida o è scaduta: creane una nuova");
    if (!res.ok) throw new Error("GitHub ha risposto " + res.status);
    const g = await res.json();
    const rows = [item("✅", "Chiave di GitHub valida", `Gist aggiornato ${esc(when(g.updated_at))}`)];
    for (const [file, what] of Object.entries(GIST_FILES)) {
      const f = g.files[file];
      rows.push(f ? item("✅", esc(what), `${esc(file)} · ${Math.max(1, Math.round((f.size || 0) / 1024))} KB`)
                  : item("➖", esc(what), `${esc(file)} non ancora presente (si crea al primo uso)`));
    }
    // copie di sicurezza automatiche: una per browser (radiotray-copia-<codice>.json), più quella unica di prima
    const mine = load("bak-device", "");
    const copies = Object.entries(g.files).filter(([n]) => /^radiotray-copia(-[a-z0-9]{6})?\.json$/.test(n));
    rows.push(copies.length
      ? item("✅", `copie di sicurezza automatiche (${copies.length})`, copies.map(([n, f]) => `${esc(n)}${n === `radiotray-copia-${mine}.json` ? " (questo browser)" : n === "radiotray-copia.json" ? " (di prima, unica)" : ""} · ${Math.max(1, Math.round((f.size || 0) / 1024))} KB`).join("<br>"))
      : item("➖", "copie di sicurezza automatiche", "nessuna ancora (si fanno aprendo la pagina Oggi)"));
    box.innerHTML = list(rows);
  } catch (e) {
    box.innerHTML = list([item("❌", "Sincronizzazione non riuscita", esc(e.message))]);
  }
}

// --- questo browser: quanto c'è salvato e quando è stata fatta l'ultima copia di sicurezza ---
function checkBrowser() {
  let keys = 0, bytes = 0;
  try { for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); keys++; bytes += k.length + (localStorage.getItem(k) || "").length; } } catch (e) { /* niente */ }
  const count = (key, f) => Object.values(load(key, {})).filter(v => v && v.on).length;
  // la copia più recente fra quella scaricata a mano e quella automatica nel Gist
  const manual = load("bak-last", ""), auto = load("bak-auto-last", "");
  const last = [manual, auto].filter(Boolean).sort().pop() || "";
  const age = last ? (Date.now() - new Date(last)) / (24 * HOUR) : Infinity;
  const notif = !("Notification" in window) ? "non disponibili" : Notification.permission === "granted" ? "permesse" : Notification.permission === "denied" ? "bloccate" : "non ancora chieste";
  document.getElementById("me").innerHTML = list([
    item("ℹ️", "Dati salvati", `${keys} voci, circa ${Math.round(bytes / 1024)} KB · ${load("preferiti", []).length} programmi radio ★, ${count("tv-follow")} serie seguite, ${count("fm-fav")} film preferiti, ${count("fm-people")} registi e attori`),
    item(age < 30 && !load("bak-auto-error", "") ? "✅" : "⚠️", "Copia di sicurezza", (last ? `l'ultima è del ${esc(when(last))}${last === auto ? " (automatica, nel Gist)" : " (scaricata)"}${age >= 30 ? " · è passato più di un mese" : ""}` : "mai fatta da questo browser")
      + (load("bak-auto-error", "") ? ` · copia automatica non riuscita: ${esc(load("bak-auto-error", ""))}` : ""))
      .replace("</small>", ` · <a href="../oggi/#copia">fai una copia</a></small>`),
    item(notif === "bloccate" ? "⚠️" : "ℹ️", "Notifiche (serie e film)", notif),
  ]);
}

function checkAll() {
  for (const id of ["data", "gh", "sync"]) document.getElementById(id).innerHTML = `<p class="hint">Controllo…</p>`;
  checkData(); checkGitHub(); checkSync(); checkBrowser();
}
document.getElementById("again").addEventListener("click", checkAll);
checkAll();
