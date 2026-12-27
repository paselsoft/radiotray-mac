// Palinsesti radio: legge palinsesti.json (palinsesti già pronti di RadioTray) e rai.json (Rai, scaricato dal workflow)
// e mostra cosa va in onda, il palinsesto del giorno, la settimana di una radio e la ricerca. Orari sempre italiani.
"use strict";

const DAYS = ["Lunedì", "Martedì", "Mercoledì", "Giovedì", "Venerdì", "Sabato", "Domenica"];
const SHORT = ["Lun", "Mar", "Mer", "Gio", "Ven", "Sab", "Dom"];
const PLACES = { "RM-città": "Roma (città)", "RM": "Provincia di Roma", "SI-città": "Siena (città)", "SI": "Provincia di Siena" };
let radios = [];
let generated = "";

// --- archivio del browser (facoltativo: senza, il sito funziona lo stesso) ---
function load(key, fallback) {
  try { const v = localStorage.getItem(key); return v === null ? fallback : JSON.parse(v); } catch (e) { return fallback; }
}
function save(key, value) {
  try { localStorage.setItem(key, JSON.stringify(value)); } catch (e) { /* niente */ }
}
let favorites = new Set(load("preferiti", []));
const favKey = (radio, name) => radio + "|" + name;
function toggleFav(radio, name) {
  const k = favKey(radio, name);
  if (favorites.has(k)) favorites.delete(k); else favorites.add(k);
  save("preferiti", [...favorites]);
  renderAll();
}

// --- ore italiane ---
function rome(date = new Date()) {
  const parts = {};
  for (const p of new Intl.DateTimeFormat("en-GB", {
    timeZone: "Europe/Rome", year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit", hourCycle: "h23",
  }).formatToParts(date)) parts[p.type] = p.value;
  const day = `${parts.year}-${parts.month}-${parts.day}`;
  return { day, min: Number(parts.hour) * 60 + Number(parts.minute), hhmm: `${parts.hour}:${parts.minute}` };
}
function addDays(day, k) {
  const d = new Date(day + "T12:00:00Z");
  d.setUTCDate(d.getUTCDate() + k);
  return d.toISOString().slice(0, 10);
}
const dowOf = day => (new Date(day + "T12:00:00Z").getUTCDay() + 6) % 7;   // lunedì = 0
function dayLabel(day, today) {
  if (day === today) return "Oggi";
  if (day === addDays(today, 1)) return "Domani";
  const [y, m, d] = day.split("-");
  return `${DAYS[dowOf(day)]} ${Number(d)}/${Number(m)}`;
}
const mins = t => { const [h, m] = t.split(":").map(Number); return h * 60 + m; };
const hhmm = m => m >= 1440 ? "24:00" : `${String(Math.floor(m / 60)).padStart(2, "0")}:${String(m % 60).padStart(2, "0")}`;
function slots(text) {
  return (text || "").split(/[,;]/).map(s => s.trim()).filter(Boolean).map(s => {
    const [a, b] = s.split(/[-–]/).map(x => mins(x.trim().replace(".", ":")));
    return [a, b];
  });
}
function describeDays(bits) {
  if (bits === 127) return "Tutti i giorni";
  if (bits === 31) return "Lun–Ven";
  if (bits === 96) return "Sab–Dom";
  return SHORT.filter((_, i) => bits & (1 << i)).join(", ");
}

// --- programmi di un giorno ---
function dayItems(radio, day) {
  const out = [];
  if (radio.rai) {
    for (const e of radio.rai[day] || []) {
      const s = mins(e.start); let en = mins(e.end); if (en <= s) en = 1440;
      out.push({ s, e: en, show: { name: e.name, host: e.host || "", cover: e.cover } });
    }
  } else {
    const dow = dowOf(day), prev = (dow + 6) % 7;
    for (const show of radio.shows) {
      for (const [a, b] of slots(show.slots)) {
        if (show.days & (1 << dow)) out.push({ s: a, e: b > a ? b : 1440, show });
        if (b <= a && b > 0 && (show.days & (1 << prev))) out.push({ s: 0, e: b, show });
      }
    }
  }
  return out.sort((x, y) => x.s - y.s);
}
function onAir(radio, now) {
  const items = dayItems(radio, now.day);
  const cur = items.find(i => i.s <= now.min && now.min < i.e) || null;
  let next = null, nextDay = now.day;
  if (cur) next = items.find(i => i.s >= cur.e && i.show.name !== cur.show.name) || null;
  else next = items.find(i => i.s > now.min) || null;
  if (!next) { nextDay = addDays(now.day, 1); next = dayItems(radio, nextDay).find(i => !cur || i.show.name !== cur.show.name) || null; }
  return { cur, next, nextDay };
}
function fmFor(radio) {
  const place = load("fm", "");
  if (!place || !radio.fm) return "";
  const alt = place.endsWith("-città") ? place.slice(0, -6) : place + "-città";
  const f = (radio.fm[place] && radio.fm[place].length) ? radio.fm[place] : radio.fm[alt];
  return f && f.length ? "FM " + f[0] : "";
}

// --- disegno ---
const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const hasData = r => r.rai ? Object.keys(r.rai).length > 0 : r.shows.length > 0;

// brano in onda di una radio: quello del lettore se la stai ascoltando, altrimenti l'ultimo letto in sottofondo
function songLine(r) {
  const t = player.radio === r.name ? player.track : cardTracks.get(r.name);
  return t ? `<div class="song" title="${esc(t.title + (t.artist ? " — " + t.artist : ""))}">♪ ${esc(t.title)}${t.artist ? " — " + esc(t.artist) : ""}</div>` : "";
}

function songCover(r) {
  const t = player.radio === r.name ? player.track : cardTracks.get(r.name);
  return t && t.cover ? t.cover : null;
}
// immagine della scheda: se non si carica (per esempio le copertine di m2o, che il suo sito non trova) al suo posto il logo
// della radio, e se manca anche quello il segnaposto
function picHtml(url, r, placeholder = "📻") {
  const logo = r.logo || "";
  if (!url && !logo) return `<div class="pic empty">${placeholder}</div>`;
  const fallback = logo && url ? `this.onerror=null;this.className='pic logo';this.src='${esc(logo)}'` : `this.outerHTML='<div class=&quot;pic empty&quot;>${placeholder}</div>'`;
  return `<img class="pic${url ? "" : " logo"}" src="${esc(url || logo)}" alt="" loading="lazy" referrerpolicy="no-referrer" onerror="${fallback}">`;
}
const emptyPic = r => picHtml(songCover(r), r);

function renderCards() {
  const now = rome();
  const html = radios.map(r => {
    const fm = fmFor(r);
    const radioLine = `<div class="radio"><span>${esc(r.name)}</span>${fm ? `<span class="freq">${esc(fm)}</span>` : ""}</div>`;
    const listen = listenButton(r) + songLine(r);
    const playing = player.radio === r.name ? " playing" : "";
    if (!hasData(r)) {
      return `<article class="card off${playing}">${emptyPic(r)}<div class="body">${radioLine}
        <div class="host">${r.rai ? "Palinsesto di RaiPlay Sound non disponibile" : "Nessun palinsesto"}</div>${listen}</div></article>`;
    }
    const { cur, next, nextDay } = onAir(r, now);
    const nextText = next ? `A seguire${nextDay !== now.day ? " (" + dayLabel(nextDay, now.day).toLowerCase() + ")" : ""} alle ${hhmm(next.s)}: ${esc(next.show.name)}` : "";
    if (!cur) {
      return `<article class="card off${playing}">${emptyPic(r)}<div class="body">${radioLine}
        <div class="host">Solo musica</div>${listen}<div class="next">${nextText}</div></div></article>`;
    }
    const s = cur.show, fav = favorites.has(favKey(r.name, s.name));
    const pct = Math.max(0, Math.min(100, (now.min - cur.s) / (cur.e - cur.s) * 100));
    // la foto del programma; se il palinsesto non l'ha (RDS), la copertina del brano in onda
    const picUrl = s.cover || songCover(r);
    const pic = picHtml(picUrl, r, "🎙️");
    return `<article class="card${fav ? " fav" : ""}${playing}">${pic}<div class="body">${radioLine}
      <div class="show"><span>${esc(s.name)}</span><button class="star${fav ? " on" : ""}" data-radio="${esc(r.name)}" data-name="${esc(s.name)}" title="Segna il programma" aria-label="Segna ${esc(s.name)}">${fav ? "★" : "☆"}</button></div>
      ${s.host ? `<div class="host">con ${esc(s.host)}</div>` : ""}
      <div class="time">${hhmm(cur.s)}–${hhmm(cur.e)}, mancano ${cur.e - now.min} min</div>
      <div class="bar"><span style="width:${pct.toFixed(1)}%"></span></div>
      ${listen}${episodesOf(r.name, s.name).length ? `<button class="replay" data-radio="${esc(r.name)}" data-day="${now.day}" data-s="${cur.s}">⟲ Riascolta le puntate</button>` : ""}
      <div class="next">${nextText}</div></div></article>`;
  }).join("");
  document.getElementById("cards").innerHTML = html;
}

function renderGrid() {
  const now = rome();
  const sel = document.getElementById("giorno");
  const day = sel.value || now.day;
  const scale = Array.from({ length: 24 }, (_, h) => `<span style="left:${h / 24 * 100}%">${h}</span>`).join("");
  let html = `<div class="hours"><div class="name"></div><div class="scale">${scale}</div></div>`;
  for (const r of radios.filter(hasData)) {
    const fm = fmFor(r);
    const blocks = dayItems(r, day).map(i => {
      const isNow = day === now.day && i.s <= now.min && now.min < i.e;
      const fav = favorites.has(favKey(r.name, i.show.name));
      const brief = i.e - i.s < 20;   // sotto i 20 minuti il nome non ci sta: resta una tacca
      return `<button class="blk${brief ? " brief" : ""}${isNow ? " now" : ""}${fav ? " fav" : ""}" style="left:${i.s / 1440 * 100}%;width:calc(${(i.e - i.s) / 1440 * 100}% - 2px)"
        data-radio="${esc(r.name)}" data-day="${day}" data-s="${i.s}" title="${esc(i.show.name)} ${hhmm(i.s)}–${hhmm(i.e)}"${brief ? ` aria-label="${esc(i.show.name)} ${hhmm(i.s)}"` : ""}>
        ${brief ? "" : `<b>${fav ? "★ " : ""}${esc(i.show.name)}</b><i>${hhmm(i.s)}${i.show.host ? ", " + esc(i.show.host) : ""}</i>`}</button>`;
    }).join("");
    html += `<div class="row"><div class="name">${esc(r.name)}${fm ? `<small>${esc(fm)}</small>` : ""}</div><div class="lane">${blocks}</div></div>`;
  }
  const grid = document.getElementById("grid");
  grid.innerHTML = html;
  if (day === now.day) {
    const line = document.createElement("div");
    line.className = "nowline";
    const lane = grid.querySelector(".lane");
    if (lane) {
      line.style.left = `calc(${lane.offsetLeft}px + ${now.min / 1440} * (100% - ${lane.offsetLeft}px))`;
      grid.appendChild(line);
    }
  }
}

function renderWeek() {
  const now = rome();
  const sel = document.getElementById("radio");
  const r = radios.find(x => x.name === sel.value) || radios.find(hasData);
  if (!r) return;
  let html = "";
  for (let k = 0; k < 7; k++) {
    const day = addDays(now.day, k);
    const items = dayItems(r, day);
    html += `<div class="day${k === 0 ? " today" : ""}"><h3>${esc(dayLabel(day, now.day))}${k > 1 ? "" : ", " + DAYS[dowOf(day)].toLowerCase()}</h3><ul>` +
      (items.length ? items.map(i => {
        const isNow = k === 0 && i.s <= now.min && now.min < i.e;
        return `<li class="${isNow ? "now" : ""}"><span class="t">${hhmm(i.s)}–${hhmm(i.e)}</span><span>${esc(i.show.name)}${i.show.host ? `<br><small class="host">${esc(i.show.host)}</small>` : ""}</span></li>`;
      }).join("") : `<li><span></span><span class="empty-note">Nessun programma</span></li>`) + "</ul></div>";
  }
  document.getElementById("week").innerHTML = html;
}

function renderSearch() {
  const q = document.getElementById("q").value.trim().toLowerCase();
  const out = document.getElementById("results");
  if (q.length < 2) { out.innerHTML = `<p class="empty-note">Scrivi almeno due lettere.</p>`; return; }
  const now = rome();
  const rows = [];
  for (const r of radios) {
    if (r.rai) {
      const seen = new Map();
      for (let k = 0; k < 7; k++) {
        const day = addDays(now.day, k);
        for (const i of dayItems(r, day)) {
          if (!(i.show.name + " " + i.show.host).toLowerCase().includes(q)) continue;
          const key = i.show.name;
          if (!seen.has(key)) seen.set(key, { r: r.name, n: i.show.name, h: i.show.host, w: [] });
          const w = seen.get(key).w;
          if (w.length < 4) w.push(`${dayLabel(day, now.day)} ${hhmm(i.s)}`);
        }
      }
      rows.push(...seen.values());
    } else {
      for (const s of r.shows) {
        if (!(s.name + " " + (s.host || "")).toLowerCase().includes(q)) continue;
        rows.push({ r: r.name, n: s.name, h: s.host, w: [`${describeDays(s.days)} ${s.slots.replace(/-/g, "–")}`] });
      }
    }
  }
  out.innerHTML = rows.length ? rows.map(x => `<div class="result"><div class="r">${esc(x.r)}</div><div class="n">${esc(x.n)}</div>
    ${x.h ? `<div class="host">con ${esc(x.h)}</div>` : ""}<div class="w">${esc(x.w.join(" · "))}</div></div>`).join("")
    : `<p class="empty-note">Nessun programma trovato.</p>`;
}

function renderAll() {
  const now = rome();
  updatePlayerInfo();
  document.getElementById("clock").textContent = now.hhmm;
  document.getElementById("date").textContent = DAYS[dowOf(now.day)] + " "
    + new Intl.DateTimeFormat("it-IT", { day: "numeric", month: "long", timeZone: "UTC" }).format(new Date(now.day + "T12:00:00Z"));
  renderCards();
  if (!document.getElementById("oggi").hidden) renderGrid();
  if (!document.getElementById("settimana").hidden) renderWeek();
  if (!document.getElementById("cerca").hidden) renderSearch();
  if (!document.getElementById("brani").hidden) renderTracks();
}

function showDetails(radioName, day, s) {
  const r = radios.find(x => x.name === radioName);
  const item = r && dayItems(r, day).find(i => i.s === s);
  if (!item) return;
  const sh = item.show, fm = fmFor(r), fav = favorites.has(favKey(r.name, sh.name));
  document.getElementById("detailsBody").innerHTML =
    `${sh.cover ? `<img src="${esc(sh.cover)}" alt="" referrerpolicy="no-referrer">` : ""}
     <h2>${esc(sh.name)}</h2>${sh.host ? `<p>con ${esc(sh.host)}</p>` : ""}
     <p>${esc(r.name)}${fm ? " · " + esc(fm) : ""}<br>${esc(dayLabel(day, rome().day))}, ${hhmm(item.s)}–${hhmm(item.e)}</p>
     <button type="button" class="star${fav ? " on" : ""}" data-radio="${esc(r.name)}" data-name="${esc(sh.name)}">${fav ? "★ Segnato" : "☆ Segna"}</button>
     ${day === rome().day && item.s <= rome().min && rome().min < item.e ? listenButton(r) : ""}
     ${episodesHtml(r.name, sh.name)}`;
  document.getElementById("details").showModal();
}


// --- 6. riascolta: le ultime puntate dei podcast (puntate.json, preparato dal workflow ogni 3 ore) ---
let replays = {};
const episodesOf = (radio, show) => (replays[radio] || {})[show] || [];
function episodesHtml(radio, show) {
  const list = episodesOf(radio, show);
  if (!list.length) return "";
  const fmt = new Intl.DateTimeFormat("it-IT", { timeZone: "Europe/Rome", weekday: "short", day: "numeric", month: "short" });
  return `<h3 class="eph">Riascolta le ultime puntate</h3><div class="eplist">` + list.map((e, i) => {
    const pos = load("pos:" + e.url, 0);
    return `<button type="button" class="ep" data-radio="${esc(radio)}" data-show="${esc(show)}" data-i="${i}">
      <span class="epd">${e.date ? esc(fmt.format(new Date(e.date))) : ""}</span><span class="ept">${esc(e.title)}</span>
      ${pos > 30 ? `<span class="epr">riprendi da ${clock(pos)}</span>` : ""}</button>`;
  }).join("") + "</div>";
}
const clock = sec => { sec = Math.max(0, Math.floor(sec)); const h = Math.floor(sec / 3600), m = Math.floor(sec / 60) % 60, s = sec % 60;
  return (h ? h + ":" + String(m).padStart(2, "0") : m) + ":" + String(s).padStart(2, "0"); };

async function playEpisode(radio, show, i) {
  const ep = episodesOf(radio, show)[i];
  if (!ep) return;
  stopAudio();
  player.radio = null;
  player.episode = { radio, show, ...ep };
  document.getElementById("player").hidden = false;
  document.body.classList.add("with-player");
  document.getElementById("player").classList.add("episode");
  const audio = document.getElementById("audio");
  applyVolume(stationVolume(radio));
  audio.src = ep.url;
  const resume = load("pos:" + ep.url, 0);
  audio.addEventListener("loadedmetadata", () => {
    // riprende da dove eri (se non eri alla fine)
    if (resume > 30 && (!audio.duration || resume < audio.duration - 30)) audio.currentTime = resume;
  }, { once: true });
  updatePlayerInfo("Caricamento…");
  try { await audio.play(); } catch (e) { showError(e.name === "NotAllowedError" ? "premi ▶ per ascoltare" : "puntata non disponibile"); }
  renderAll();
}
function seekBy(sec) {
  const audio = document.getElementById("audio");
  if (!player.episode) return;
  audio.currentTime = Math.max(0, Math.min((audio.duration || 1e9) - 1, audio.currentTime + sec));
}

// --- 7. copertine grandi dal catalogo di Apple per i brani che arrivano senza ---
const coverCache = new Map();
async function findCover(t) {
  const key = (t.artist + "|" + t.title).toLowerCase();
  if (coverCache.has(key)) return coverCache.get(key);
  let found = null;
  try {
    const core = t.title.replace(/\s*[([].*?[)\]]/g, "").trim();
    const q = encodeURIComponent((t.artist.split(/,| feat\.| & | x /i)[0] + " " + core).trim());
    const j = await (await fetch(`https://itunes.apple.com/search?term=${q}&media=music&entity=song&country=it&limit=10`)).json();
    const norm = s => (s || "").normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().replace(/[^a-z0-9]/g, "");
    const a = norm(t.artist.split(/,| feat\.| & | x /i)[0]);
    const hit = (j.results || []).find(x => a && (norm(x.artistName).includes(a) || a.includes(norm(x.artistName))) && norm(x.trackName).startsWith(norm(core).slice(0, 6)));
    if (hit && hit.artworkUrl100) found = hit.artworkUrl100.replace("100x100bb", "600x600bb");
  } catch (e) { /* nessuna copertina */ }
  coverCache.set(key, found);
  return found;
}

// --- ascolto della diretta ---
const HLS_URL = "https://cdn.jsdelivr.net/npm/hls.js@1.5.17/dist/hls.min.js";
const player = { radio: null, hls: null, track: null, pending: [], icy: null };
let hlsLoading = null;

function listenButton(r) {
  if (!r.stream) return "";
  const on = player.radio === r.name;
  return `<button class="listen${on ? " on" : ""}" data-radio="${esc(r.name)}">${on ? "⏸ In ascolto" : "▶ Ascolta"}</button>`;
}

function loadHls() {
  if (window.Hls) return Promise.resolve(window.Hls);
  if (!hlsLoading) hlsLoading = new Promise((resolve, reject) => {
    const s = document.createElement("script");
    s.src = HLS_URL; s.onload = () => resolve(window.Hls); s.onerror = () => reject(new Error("hls.js non caricato"));
    document.head.appendChild(s);
  });
  return hlsLoading;
}

function stopAudio() {
  const audio = document.getElementById("audio");
  setTrack(null);
  player.pending = [];
  player.episode = null;
  document.getElementById("player").classList.remove("episode");
  if (player.icy) { player.icy.stop(); player.icy = null; }
  if (player.hls) { player.hls.destroy(); player.hls = null; }
  audio.pause();
  audio.removeAttribute("src");
  audio.load();
}

async function listenTo(name) {
  if (player.radio === name) { togglePause(); return; }
  const r = radios.find(x => x.name === name);
  if (!r || !r.stream) return;
  stopAudio();
  player.radio = name;
  if (!document.getElementById("pHistory").hidden) renderHistory();
  document.getElementById("player").hidden = false;
  document.body.classList.add("with-player");
  updatePlayerInfo("Connessione…");
  const audio = document.getElementById("audio");
  applyVolume(stationVolume(name));
  const isHls = /\.m3u8(\?|$)/i.test(r.stream);
  try {
    // HLS: hls.js dove c'è (legge anche i titoli dentro lo stream); il lettore del browser su Safari e iPhone,
    // che dà i titoli come tracce di metadati e continua a suonare a schermo spento
    const safari = /^((?!chrome|chromium|android|crios|fxios|edg).)*safari/i.test(navigator.userAgent);
    if (isHls && (!audio.canPlayType("application/vnd.apple.mpegurl") || (!safari && "MediaSource" in window))) {
      await playWithHlsJs(name, r.stream);
    } else {
      audio.src = r.stream;
      try { await audio.play(); }
      catch (e) {
        // HLS che il browser dice di saper leggere ma non legge (alcuni Chrome): si riprova con hls.js
        if (!isHls || e.name === "NotAllowedError" || player.radio !== name) throw e;
        await playWithHlsJs(name, r.stream);
      }
    }
  } catch (e) {
    if (player.radio === name) showError(e.name === "NotAllowedError" ? "premi ▶ per ascoltare" : (e.message || "diretta non disponibile"));
  }
  if (player.radio === name && TITLE_SERVICES[name]) startService(name, TITLE_SERVICES[name]);
  else if (player.radio === name && !isHls) startIcy(name, r.stream);
  renderAll();
}

async function playWithHlsJs(name, url) {
  const audio = document.getElementById("audio");
  const Hls = await loadHls();
  if (player.radio !== name) return;
  if (!Hls.isSupported()) throw new Error("questo browser non legge lo stream HLS");
  audio.removeAttribute("src");
  player.hls = new Hls({ lowLatencyMode: false });
  player.hls.on(Hls.Events.ERROR, (_, data) => { if (data.fatal) showError("diretta non disponibile"); });
  // titoli dentro lo stream (ID3): si mostrano quando l'audio arriva a quel punto
  player.hls.on(Hls.Events.FRAG_PARSING_METADATA, (_, data) => {
    for (const s of data.samples || []) {
      const t = trackFromFrames(id3Frames(s.data));
      if (t !== undefined) player.pending.push({ at: typeof s.pts === "number" ? s.pts : 0, track: t });
    }
  });
  player.hls.loadSource(url);
  player.hls.attachMedia(audio);
  await audio.play();
}

function togglePause() {
  const audio = document.getElementById("audio");
  if (player.episode) { if (audio.paused) audio.play().catch(() => showError("puntata non disponibile")); else audio.pause(); return; }
  if (!player.radio) return;
  if (audio.paused) {
    if (!audio.src && !player.hls) { const n = player.radio; player.radio = null; listenTo(n); return; }
    audio.play().catch(() => showError("diretta non disponibile"));
  } else audio.pause();
}

function closePlayer() {
  stopAudio();
  player.radio = null;
  document.getElementById("player").hidden = true;
  document.getElementById("pHistory").hidden = true;
  document.body.classList.remove("with-player");
  if ("mediaSession" in navigator) navigator.mediaSession.metadata = null;
  renderAll();
}

function showError(text) {
  const el = document.getElementById("pShow");
  el.textContent = "Non si sente: " + text;
  el.classList.add("err");
}

// nome della radio, programma in onda e foto (anche per la schermata di blocco dell'iPhone)
function updatePlayerInfo(status) {
  if (player.episode) return updateEpisodeInfo(status);
  if (!player.radio) return;
  const r = radios.find(x => x.name === player.radio);
  const cur = r && hasData(r) ? onAir(r, rome()).cur : null;
  const show = cur ? cur.show : null;
  const track = player.track;
  // con un brano: il programma va nella riga piccola, titolo e cantante in quella grande
  document.getElementById("pRadio").textContent = r ? r.name + (fmFor(r) ? " · " + fmFor(r) : "") + (track && show ? " · " + show.name : "") : "";
  const el = document.getElementById("pShow");
  if (status || !el.classList.contains("err")) {
    el.classList.remove("err");
    el.textContent = status || (track ? "♪ " + track.title + (track.artist ? " — " + track.artist : "")
                                      : show ? show.name + (show.host ? " · con " + show.host : "") : "Diretta");
  }
  const fav = document.getElementById("pFav");
  fav.hidden = !track || !!status;
  if (track) {
    const on = isFavoriteTrack(track);
    fav.textContent = on ? "★" : "☆";
    fav.classList.toggle("on", on);
    fav.setAttribute("aria-label", on ? "Togli dai brani preferiti" : "Aggiungi ai brani preferiti");
    fav.title = fav.getAttribute("aria-label");
  }
  const pic = document.getElementById("pPic");
  const cover = track && track.cover ? track.cover : show && show.cover ? show.cover : null;
  if (cover) { if (pic.getAttribute("src") !== cover) pic.src = cover; pic.hidden = false; } else pic.hidden = true;
  const audio = document.getElementById("audio");
  document.getElementById("pToggle").textContent = audio.paused ? "▶" : "⏸";
  document.getElementById("pToggle").setAttribute("aria-label", audio.paused ? "Ascolta" : "Pausa");
  if ("mediaSession" in navigator && window.MediaMetadata) {
    navigator.mediaSession.metadata = new MediaMetadata({
      title: track ? track.title : show ? show.name : (r ? r.name : ""),
      artist: track ? track.artist || (r ? r.name : "") : r ? r.name : "",
      album: track ? (r ? r.name : "") + (show ? " · " + show.name : "") : show && show.host ? "con " + show.host : "",
      artwork: cover ? [{ src: cover, sizes: "512x512" }] : [{ src: "icona.png", sizes: "256x256", type: "image/png" }],
    });
  }
}

function updateEpisodeInfo(status) {
  const ep = player.episode, audio = document.getElementById("audio");
  const fmt = new Intl.DateTimeFormat("it-IT", { timeZone: "Europe/Rome", day: "numeric", month: "short" });
  document.getElementById("pRadio").textContent = `Riascolta · ${ep.radio} · ${ep.show}${ep.date ? " · " + fmt.format(new Date(ep.date)) : ""}`;
  const el = document.getElementById("pShow");
  if (status || !el.classList.contains("err")) { el.classList.remove("err"); el.textContent = status || ep.title; }
  document.getElementById("pFav").hidden = true;
  document.getElementById("pTime").textContent = audio.duration ? `${clock(audio.currentTime)} / ${clock(audio.duration)}` : clock(audio.currentTime);
  const pic = document.getElementById("pPic");
  const r = radios.find(x => x.name === ep.radio);
  const sh = r && r.shows.find(s => s.name === ep.show);
  const cover = ep.image || (sh && sh.cover) || null;
  if (cover) { if (pic.getAttribute("src") !== cover) pic.src = cover; pic.hidden = false; } else pic.hidden = true;
  document.getElementById("pToggle").textContent = audio.paused ? "▶" : "⏸";
  if ("mediaSession" in navigator && window.MediaMetadata) {
    navigator.mediaSession.metadata = new MediaMetadata({ title: ep.title, artist: ep.show, album: ep.radio,
      artwork: cover ? [{ src: cover, sizes: "512x512" }] : [{ src: "icona.png", sizes: "256x256", type: "image/png" }] });
  }
}

function setupPlayer() {
  const audio = document.getElementById("audio");
  const vol = document.getElementById("pVol");
  const pct = document.getElementById("pVolPct");
  applyVolume(load("volume", 80));
  vol.addEventListener("input", () => {
    applyVolume(Number(vol.value));
    save("volume", Number(vol.value));   // anche per le radio mai ascoltate
    if (player.radio) { const all = load("volumi", {}); all[player.radio] = Number(vol.value); save("volumi", all); }
  });
  document.getElementById("pFav").addEventListener("click", () => { if (player.track) toggleFavoriteTrack(player.track, player.radio); });
  document.getElementById("pHist").addEventListener("click", toggleHistory);
  document.getElementById("pBack").addEventListener("click", () => seekBy(-30));
  document.getElementById("pFwd").addEventListener("click", () => seekBy(30));
  // la posizione della puntata, per riprendere da dove eri
  let lastSave = 0;
  audio.addEventListener("timeupdate", () => {
    if (!player.episode) return;
    document.getElementById("pTime").textContent = audio.duration ? `${clock(audio.currentTime)} / ${clock(audio.duration)}` : clock(audio.currentTime);
    if (Date.now() - lastSave > 5000) { lastSave = Date.now(); save("pos:" + player.episode.url, audio.duration && audio.currentTime > audio.duration - 30 ? 0 : audio.currentTime); }
  });
  audio.addEventListener("ended", () => { if (player.episode) { save("pos:" + player.episode.url, 0); updatePlayerInfo("Puntata finita"); } });
  if ("mediaSession" in navigator) {
    try {
      navigator.mediaSession.setActionHandler("seekbackward", () => player.episode || !window.RADIOTRAY_TV ? seekBy(-30) : stepRadio(-1));
      navigator.mediaSession.setActionHandler("seekforward", () => player.episode || !window.RADIOTRAY_TV ? seekBy(30) : stepRadio(1));
    } catch (e) { /* non tutti i browser */ }
  }
  document.getElementById("pSleep").addEventListener("click", cycleSleep);
  document.getElementById("pHistory").addEventListener("click", e => {
    const b = e.target.closest(".hfav");
    if (!b) return;
    const t = (played[player.radio] || [])[Number(b.dataset.i)];
    if (t) { toggleFavoriteTrack(t, player.radio); renderHistory(); }
  });
  sleepTick();
  pollCards();
  setInterval(pollCards, 60000);
  document.addEventListener("visibilitychange", () => { if (!document.hidden) pollCards(); });
  // ID3 dentro l'HLS: il brano cambia quando l'audio arriva al punto in cui il titolo è stato mandato
  audio.addEventListener("timeupdate", () => {
    let next;
    while (player.pending.length && player.pending[0].at <= audio.currentTime + 0.5) next = player.pending.shift();
    if (next) setTrack(next.track);
  });
  // lettore HLS del browser (Safari, iPhone): i titoli arrivano come tracce di metadati
  audio.textTracks.addEventListener("addtrack", e => {
    const tt = e.track;
    if (tt.kind !== "metadata") return;
    tt.mode = "hidden";
    tt.addEventListener("cuechange", () => {
      const frames = [];
      for (const c of tt.activeCues || []) if (c.value) frames.push({ id: c.value.key, desc: c.value.info || "", text: typeof c.value.data === "string" ? c.value.data : "" });
      const t = trackFromFrames(frames);
      if (t !== undefined) setTrack(t);
    });
  });
  document.getElementById("pToggle").addEventListener("click", togglePause);
  document.getElementById("pClose").addEventListener("click", closePlayer);
  for (const ev of ["play", "pause", "playing"]) audio.addEventListener(ev, () => { updatePlayerInfo(); renderCards(); });
  audio.addEventListener("error", () => {
    // un HLS che fallisce con il lettore del browser viene ripreso da hls.js in listenTo: lì l'errore non si mostra
    const r = radios.find(x => x.name === player.radio);
    if (player.radio && !player.hls && !(r && /\.m3u8(\?|$)/i.test(r.stream))) showError("diretta non disponibile");
  });
  if ("mediaSession" in navigator) {
    navigator.mediaSession.setActionHandler("play", togglePause);
    navigator.mediaSession.setActionHandler("pause", togglePause);
    try { navigator.mediaSession.setActionHandler("stop", closePlayer); } catch (e) { /* non tutti i browser */ }
  }
}

// --- volume di ogni radio ---
function stationVolume(name) {
  const all = load("volumi", {});
  return typeof all[name] === "number" ? all[name] : load("volume", 80);
}
function applyVolume(v) {
  document.getElementById("audio").volume = v / 100;
  document.getElementById("pVol").value = v;
  document.getElementById("pVolPct").textContent = v + "%";
}

// --- titolo e cantante del brano in onda ---
function setTrack(t) {
  const same = (a, b) => (!a && !b) || (a && b && a.title === b.title && a.artist === b.artist);
  if (same(player.track, t)) return;
  player.track = t;
  if (t && !t.cover && t.artist) findCover(t).then(c => { if (c && player.track === t) { t.cover = c; addHistory(player.radio, t); updatePlayerInfo(); } });
  if (t && player.radio) addHistory(player.radio, t);
  updatePlayerInfo();
  renderCards();
}

// --- 1. ultimi brani passati (per ogni radio, in questo browser) ---
let played = load("storia", {});
function addHistory(radio, t) {
  const list = (played[radio] || []).filter(x => trackKey(x) !== trackKey(t));
  list.unshift({ title: t.title, artist: t.artist, cover: t.cover || null, at: new Date().toISOString() });
  played[radio] = list.slice(0, 10);
  save("storia", played);
  if (!document.getElementById("pHistory").hidden) renderHistory();
}
function renderHistory() {
  const el = document.getElementById("pHistory");
  const list = played[player.radio] || [];
  const fmt = new Intl.DateTimeFormat("it-IT", { timeZone: "Europe/Rome", hour: "2-digit", minute: "2-digit" });
  el.innerHTML = `<div class="hhead">Ultimi brani su ${esc(player.radio || "")}</div>` + (list.length
    ? list.map((t, i) => `<div class="hrow"><span class="ht">${esc(fmt.format(new Date(t.at)))}</span>
        <span class="hn">${esc(t.title)}${t.artist ? " — " + esc(t.artist) : ""}</span>
        <button class="hfav${isFavoriteTrack(t) ? " on" : ""}" data-i="${i}" aria-label="Brano preferito">${isFavoriteTrack(t) ? "★" : "☆"}</button></div>`).join("")
    : `<div class="hrow empty-note">Nessun brano ancora: compaiono qui mentre ascolti.</div>`);
}
function toggleHistory() {
  const el = document.getElementById("pHistory");
  el.hidden = !el.hidden;
  if (!el.hidden) renderHistory();
}

// --- 3. timer di spegnimento ---
const SLEEP_STEPS = [0, 15, 30, 60, 90];
const sleep = { minutes: 0, until: 0, timer: null };
function cycleSleep() {
  const i = SLEEP_STEPS.indexOf(sleep.minutes);
  sleep.minutes = SLEEP_STEPS[(i + 1) % SLEEP_STEPS.length];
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
  if (left <= 0) {
    sleep.minutes = 0; sleep.until = 0; clearInterval(sleep.timer);
    const audio = document.getElementById("audio");
    if (!audio.paused) audio.pause();
    sleepTick();
    return;
  }
  b.textContent = SLEEP_ICON + " " + left + "′";
  b.classList.add("on");
  b.title = `Si spegne tra ${left} minuti (clic: cambia, dopo ${SLEEP_STEPS[SLEEP_STEPS.length - 1]} si toglie)`;
}

// --- 2. brani in onda sulle schede: ogni minuto, per le radio con una fonte leggibile ---
const cardTracks = new Map();
const HLS_ID3 = ["RDS 100% Grandi Successi", "RTL 102.5", "Radiofreccia"];   // titoli dentro i segmenti dello stream
function abs(u, base) { return new URL(u, base).href; }
async function firstBytes(url, max) {
  const res = await fetch(url, { cache: "no-store" });
  const reader = res.body.getReader();
  const parts = []; let n = 0;
  while (n < max) { const { value, done } = await reader.read(); if (done) break; parts.push(value); n += value.length; }
  reader.cancel().catch(() => {});
  const out = new Uint8Array(n); let o = 0;
  for (const p of parts) { out.set(p, o); o += p.length; }
  return out;
}
async function trackFromHls(stream) {
  let url = stream, text = await (await fetch(url, { cache: "no-store" })).text();
  if (/#EXT-X-STREAM-INF/.test(text)) {
    const v = text.split("\n").map(l => l.trim()).find(l => l && !l.startsWith("#"));
    url = abs(v, url); text = await (await fetch(url, { cache: "no-store" })).text();
  }
  const segs = text.split("\n").map(l => l.trim()).filter(l => l && !l.startsWith("#"));
  if (!segs.length) return undefined;
  return trackFromFrames(id3Frames(await firstBytes(abs(segs[segs.length - 1], url), 32768)));
}
async function pollCards() {
  if (document.hidden || document.getElementById("ora").hidden) return;
  const jobs = radios.filter(r => r.name !== player.radio).map(async r => {
    try {
      let t;
      if (TITLE_SERVICES[r.name]) t = TITLE_SERVICES[r.name].pick(await (await fetch(TITLE_SERVICES[r.name].url, { cache: "no-store" })).json());
      else if (HLS_ID3.includes(r.name) && r.stream) t = await trackFromHls(r.stream);
      else return;
      if (t === undefined) return;
      if (t && !t.cover && t.artist) t.cover = await findCover(t);
      if (t) cardTracks.set(r.name, t); else cardTracks.delete(r.name);
    } catch (e) { /* fonte non raggiungibile: niente brano sulla scheda */ }
  });
  await Promise.all(jobs);
  renderCards();
}

// frame ID3 (v2.3 / v2.4) di un tag: [{id, desc, text}] (solo testo: TIT2, TPE1, TXXX…)
function id3Frames(bytes) {
  const out = [];
  if (!bytes) return out;
  const b = bytes instanceof Uint8Array ? bytes : new Uint8Array(bytes);
  let p = 0;
  while (p + 10 <= b.length && b[p] === 0x49 && b[p + 1] === 0x44 && b[p + 2] === 0x33) {
    const v = b[p + 3];
    const size = (b[p + 6] << 21) | (b[p + 7] << 14) | (b[p + 8] << 7) | b[p + 9];
    let q = p + 10;
    const end = Math.min(b.length, q + size);
    while (q + 10 <= end) {
      const id = String.fromCharCode(b[q], b[q + 1], b[q + 2], b[q + 3]);
      if (!/^[A-Z0-9]{4}$/.test(id)) break;
      const fs = v === 4 ? (b[q + 4] << 21) | (b[q + 5] << 14) | (b[q + 6] << 7) | b[q + 7]
                         : ((b[q + 4] << 24) >>> 0) + (b[q + 5] << 16) + (b[q + 6] << 8) + b[q + 7];
      const body = b.subarray(q + 10, Math.min(end, q + 10 + fs));
      if ((id[0] === "T") && body.length) {
        const parts = decodeText(body[0], body.subarray(1)).split("\u0000");
        if (id === "TXXX") out.push({ id, desc: parts[0] || "", text: parts.slice(1).join("") });
        else out.push({ id, desc: "", text: parts.join(" ").trim() });
      }
      q += 10 + fs;
    }
    p = end;
  }
  return out;
}
function decodeText(enc, bytes) {
  const label = enc === 0 ? "latin1" : enc === 1 ? "utf-16" : enc === 2 ? "utf-16be" : "utf-8";
  try { return new TextDecoder(label).decode(bytes); } catch (e) { return ""; }
}

// il brano dai frame: {title, artist, cover} se è una canzone, null se in onda c'è altro (pubblicità, parlato),
// undefined se i frame non dicono niente
function trackFromFrames(frames) {
  if (!frames.length) return undefined;
  // RTL 102.5 e Radiofreccia: {"songInfo": {"present": {"class": "Music", "mus_sng_title", "mus_art_name"…}}}
  const info = frames.map(f => { try { return f.text.trim().startsWith("{") ? JSON.parse(f.text) : null; } catch (e) { return null; } })
                     .find(j => j && j.songInfo);
  if (info) {
    const p = info.songInfo.present;
    if (!p || p.class !== "Music") return null;
    return cleanTrack(p.mus_sng_title, p.mus_art_name, /^https:/.test(p.mus_sng_itunescoverbig || "") ? p.mus_sng_itunescoverbig : null);
  }
  const json = frames.find(f => f.id === "TXXX" && f.text.trim().startsWith("{"));
  if (json) {
    // RDS: {"type": "song", "titolo", "sottotitolo", "cover"…}
    try {
      const j = JSON.parse(json.text);
      if (j.type && j.type !== "song") return null;
      const title = j.titolo || j.traccia || j.title, artist = j.sottotitolo || j.artista || j.artist;
      if (title) return cleanTrack(title, artist, /^https:/.test(j.cover || "") ? j.cover : null);
    } catch (e) { /* non è JSON */ }
  }
  const tit = (frames.find(f => f.id === "TIT2") || {}).text || "", art = (frames.find(f => f.id === "TPE1") || {}).text || "";
  if (!tit) return undefined;
  if (art) return cleanTrack(tit, art, null);
  const star = tit.split(" * ");   // "Titolo * Cantante * codice"
  if (star.length >= 2) return /^link$/i.test(star[0].trim()) ? null : cleanTrack(star[0], star[1], null);
  return fromStreamTitle(tit);
}
// "Cantante - Titolo" delle web radio; null se è solo il nome della radio o uno slogan
function fromStreamTitle(text) {
  const t = (text || "").trim();
  const i = t.indexOf(" - ");
  if (i <= 0) return null;
  const artist = t.slice(0, i).trim(), title = t.slice(i + 3).trim();
  const r = radios.find(x => x.name === player.radio);
  const norm = s => s.toLowerCase().replace(/[^a-z0-9]/g, "");
  if (!title || (r && norm(artist).includes(norm(r.name).replace(/^radio/, "")))) return null;
  return cleanTrack(title, artist, null);
}
function cleanTrack(title, artist, cover) {
  title = String(title || "").trim(); artist = String(artist || "").trim();
  return title ? { title, artist, cover } : null;
}

// servizi "in onda" che il browser può leggere (gli altri siti non lo permettono): ogni 20 secondi
const TITLE_SERVICES = {
  "Radio Subasio": {
    url: "https://meta1.xdevel.com/song/group/radiosubasio",
    pick: j => {
      const s = j && j.result && j.result["radio-subasio"];
      if (!s || !s.title || !s.artist || /subasio/i.test(s.artist)) return null;
      const cover = /^https:/.test(s.artworkLarge || "") && !/\/radio-subasio\.jpg$/.test(s.artworkLarge) ? s.artworkLarge : null;
      return cleanTrack(s.title, s.artist, cover);
    },
  },
};
// le altre attraverso il ponte (cartella ponte-titoli, su Cloudflare Workers): se non risponde, niente titolo
const BRIDGE = "https://radiotray-titoli.paselsoft.workers.dev/?radio=";
const fromBridge = j => j && j.track && j.track.title ? cleanTrack(j.track.title, j.track.artist, j.track.cover) : null;
for (const [name, key] of [["Radio Monte Carlo", "rmc"], ["Virgin Radio", "virgin"], ["Radio 105", "105"], ["R101", "r101"],
                           ["Radio Italia", "radioitalia"], ["Radio Deejay", "deejay"], ["Radio Capital", "capital"], ["Radio m2o", "m2o"]])
  TITLE_SERVICES[name] = { url: BRIDGE + key, pick: fromBridge };

function startService(name, service) {
  let stopped = false, timer = null;
  const tick = async () => {
    try {
      const j = await (await fetch(service.url, { cache: "no-store" })).json();
      if (!stopped && player.radio === name) setTrack(service.pick(j));
    } catch (e) { /* riprova al prossimo giro */ }
    if (!stopped) timer = setTimeout(tick, 20000);
  };
  player.icy = { stop() { stopped = true; clearTimeout(timer); } };
  tick();
}

// titoli ICY delle web radio classiche: una connessione breve ogni 20 secondi che legge solo il titolo.
// Molti server non lo permettono al browser: in quel caso si smette subito, senza errori in vista.
const icyRefused = new Set();
function startIcy(name, url) {
  if (icyRefused.has(url)) return;
  let stopped = false, timer = null, ctrl = null;
  const tick = async () => {
    ctrl = new AbortController();
    try {
      const res = await fetch(url, { headers: { "Icy-MetaData": "1" }, signal: ctrl.signal, cache: "no-store" });
      const reader = res.body.getReader();
      let seen = 0, text = "";
      while (seen < 200000) {
        const { value, done } = await reader.read();
        if (done) break;
        seen += value.length;
        text = (text + new TextDecoder("latin1").decode(value)).slice(-4000);
        const m = /StreamTitle='(.*?)';/.exec(text);
        if (m) {
          let title = m[1];
          try { title = decodeURIComponent(escape(title)); } catch (e) { /* era già latin1 */ }
          if (!stopped && player.radio === name) setTrack(fromStreamTitle(title));
          break;
        }
      }
      ctrl.abort();
    } catch (e) {
      if (!stopped) { icyRefused.add(url); return; }
    }
    if (!stopped) timer = setTimeout(tick, 20000);
  };
  player.icy = { stop() { stopped = true; clearTimeout(timer); if (ctrl) ctrl.abort(); } };
  tick();
}

// --- brani preferiti (in questo browser) ---
let tracks = load("brani", []);
const trackKey = t => (t.title + "|" + t.artist).toLowerCase();
function isFavoriteTrack(t) { return tracks.some(x => trackKey(x) === trackKey(t)); }
function toggleFavoriteTrack(t, radio) {
  if (isFavoriteTrack(t)) tracks = tracks.filter(x => trackKey(x) !== trackKey(t));
  else tracks.unshift({ title: t.title, artist: t.artist, cover: t.cover || null, radio: radio || "", at: new Date().toISOString() });
  save("brani", tracks);
  scheduleSync();
  updatePlayerInfo();
  if (!document.getElementById("brani").hidden) renderTracks();
}
function renderTracks() {
  const el = document.getElementById("tracks");
  if (!tracks.length) {
    el.innerHTML = `<p class="empty-note">Nessun brano. Mentre ascolti, quando nel lettore in basso compare il titolo, premi ☆.</p>`;
    return;
  }
  const fmt = new Intl.DateTimeFormat("it-IT", { timeZone: "Europe/Rome", day: "numeric", month: "short", year: "numeric" });
  el.innerHTML = tracks.map((t, i) => {
    const q = encodeURIComponent(t.artist + " " + t.title);
    return `<div class="result track">
      <div><div class="n">${esc(t.title)}</div><div class="w">${esc(t.artist)}</div>
        <div class="r">${esc(t.radio)}${t.at ? " · " + esc(fmt.format(new Date(t.at))) : ""}</div></div>
      <div class="tlinks"><a href="https://music.youtube.com/search?q=${q}" target="_blank" rel="noopener">YouTube Music</a>
        <a href="https://open.spotify.com/search/${q}" target="_blank" rel="noopener">Spotify</a>
        <button class="tdel" data-i="${i}" aria-label="Togli dai preferiti">✕</button></div></div>`;
  }).join("");
}

// --- 4. tastiera: spazio pausa, ↑ ↓ volume, ← → radio precedente / successiva ---
function setupKeys() {
  document.addEventListener("keydown", e => {
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    if (window.RADIOTRAY_TV && e.key.startsWith("Arrow")) return;   // sulla TV le frecce spostano la selezione
    if (e.target.closest("select, textarea, [contenteditable]") || (e.target.closest("input") && e.target.id !== "pVol")) return;
    if (e.target.closest("button") && e.key === " ") return;   // lo spazio su un pulsante lo preme
    const audio = document.getElementById("audio");
    if (e.key === " ") {
      if (!player.radio && !player.episode) return;
      e.preventDefault(); togglePause();
    } else if (e.key === "ArrowUp" || e.key === "ArrowDown") {
      if (!player.radio && !player.episode) return;
      e.preventDefault();
      const v = Math.max(0, Math.min(100, Math.round(audio.volume * 100) + (e.key === "ArrowUp" ? 5 : -5)));
      const vol = document.getElementById("pVol");
      vol.value = v; vol.dispatchEvent(new Event("input"));
    } else if ((e.key === "ArrowLeft" || e.key === "ArrowRight") && player.episode) {
      e.preventDefault(); seekBy(e.key === "ArrowRight" ? 30 : -30);
    } else if (e.key === "ArrowLeft" || e.key === "ArrowRight") {
      if (stepRadio(e.key === "ArrowRight" ? 1 : -1)) e.preventDefault();
    }
  });
}
// radio successiva (1) o precedente (-1)
function stepRadio(dir) {
  const list = radios.filter(r => r.stream);
  if (!list.length) return false;
  const i = list.findIndex(r => r.name === player.radio);
  listenTo(list[i < 0 ? (dir > 0 ? 0 : list.length - 1) : (i + dir + list.length) % list.length].name);
  return true;
}

// --- 5. avvisi dei programmi segnati con ★ (notifiche del browser, con il sito aperto) ---
const alerted = new Set();
function setupAlerts() {
  const sel = document.getElementById("alerts");
  const canNotify = "Notification" in window;
  sel.value = canNotify && Notification.permission === "granted" ? load("avvisi", "") : "";
  sel.addEventListener("change", async () => {
    if (sel.value === "") { save("avvisi", ""); return; }
    if (!canNotify) {
      sel.value = "";
      alert("Questo browser non manda notifiche. Sull'iPhone funzionano solo con il sito aggiunto alla schermata Home (Condividi ▸ Aggiungi alla schermata Home).");
      return;
    }
    let p = Notification.permission;
    if (p === "default") p = await Notification.requestPermission();
    if (p !== "granted") {
      sel.value = "";
      alert("Le notifiche sono bloccate per questo sito: si sbloccano dalle impostazioni del browser (icona a sinistra dell'indirizzo).");
      return;
    }
    save("avvisi", sel.value);
    checkAlerts();
  });
  setInterval(checkAlerts, 30000);
}
function checkAlerts() {
  const lead = load("avvisi", "");
  if (lead === "" || !("Notification" in window) || Notification.permission !== "granted" || !favorites.size) return;
  const now = rome(), ahead = Number(lead);
  for (const r of radios) {
    for (const it of dayItems(r, now.day)) {
      if (!favorites.has(favKey(r.name, it.show.name))) continue;
      const before = it.s - now.min;
      if (before < 0 || before > ahead || (it.s === 0 && now.min > 0)) continue;
      const key = now.day + "|" + r.name + "|" + it.show.name + "|" + it.s;
      if (alerted.has(key)) continue;
      alerted.add(key);
      const text = before === 0 ? `Inizia adesso su ${r.name}` : `Tra ${before} minut${before === 1 ? "o" : "i"} su ${r.name} (alle ${hhmm(it.s)})`;
      try {
        const n = new Notification("🎙 " + it.show.name, { body: text + (r.stream ? " · clic per ascoltare" : ""), icon: it.show.cover || "icona.png", tag: key });
        n.onclick = () => { window.focus(); if (r.stream && player.radio !== r.name) listenTo(r.name); n.close(); };
      } catch (e) { /* alcuni browser vogliono il service worker: niente avviso */ }
    }
  }
}

// --- 8. brani preferiti condivisi con l'app: stesso Gist segreto della sincronizzazione delle stazioni ---
// file "radiotray-brani.json": [{"title", "artist", "station", "added"}]; unione a tre vie come nell'app
// (restano le aggiunte di entrambe le parti, un brano tolto da una parte sparisce ovunque)
const GIST_TRACKS = "radiotray-brani.json", GIST_STATIONS = "radiotray-bookmarks.json";
const NEW_TOKEN_URL = "https://github.com/settings/tokens/new?scopes=gist&description=RadioTray%20-%20sincronizzazione%20stazioni";
const sync = { busy: false, timer: null, status: "", error: "" };
const ghToken = () => load("gh-token", "");
async function gh(method, path, body) {
  const res = await fetch("https://api.github.com" + path, {
    method, cache: "no-store",
    headers: { Authorization: "Bearer " + ghToken(), Accept: "application/vnd.github+json", ...(body ? { "Content-Type": "application/json" } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  });
  if (res.status === 401) throw new Error("la chiave di GitHub non è valida o è scaduta");
  if (res.status === 403 || res.status === 429) {
    let message = "";
    try { message = (await res.json()).message || ""; } catch (e) { /* niente */ }
    if (res.status === 429 || /rate limit/i.test(message)) throw new Error("GitHub chiede una pausa: riprova tra qualche minuto");
    if (/personal access token/i.test(message))   // chiave valida, ma "fine-grained" senza i Gist (per esempio quella del ponte)
      throw new Error(`questa chiave di GitHub non può usare i Gist. Ne serve una di tipo "classic" (comincia con ghp_) con il permesso "gist": in Palinsesti radio ▸ Brani ★ premi Scollega e incolla quella giusta`);
    throw new Error(`GitHub rifiuta la richiesta (403${message ? ": " + message : ""}). Controlla che la chiave abbia il permesso "gist"`);
  }
  if (!res.ok) throw new Error("GitHub ha risposto " + res.status);
  return res.json();
}
const isoNow = d => (d ? new Date(d) : new Date()).toISOString().replace(/\.\d{3}Z$/, "Z");
function scheduleSync() {
  if (!ghToken()) return;
  clearTimeout(sync.timer);
  sync.timer = setTimeout(() => syncTracks(false), 3000);
}
async function syncTracks(manual) {
  if (!ghToken() || sync.busy) return;
  sync.busy = true; sync.error = ""; renderSync();
  try {
    let id = load("gh-gist", ""), gist = null;
    if (id) { try { gist = await gh("GET", "/gists/" + id); } catch (e) { if (/401|chiave/.test(e.message)) throw e; gist = null; } }
    if (!gist) {
      const list = await gh("GET", "/gists?per_page=100");
      const found = list.find(g => g.files && g.files[GIST_STATIONS]) || list.find(g => g.files && g.files[GIST_TRACKS]);
      if (found) gist = await gh("GET", "/gists/" + found.id);
    }
    const mine = tracks.map(t => ({ title: t.title, artist: t.artist || "", station: t.radio || "", added: isoNow(t.at) }));
    if (!gist) {
      // l'app non ha ancora sincronizzato: si crea il Gist segreto con i brani di qui (l'app lo troverà)
      gist = await gh("POST", "/gists", { description: "RadioTray: elenco delle stazioni (sincronizzazione fra i computer)", public: false,
                                          files: { [GIST_TRACKS]: { content: JSON.stringify(mine, null, 1) } } });
      save("gh-gist", gist.id); save("brani-base", mine.map(trackKey));
      sync.status = "Brani salvati su GitHub: attiva la sincronizzazione nell'app con la stessa chiave";
      return;
    }
    save("gh-gist", gist.id);
    const file = gist.files[GIST_TRACKS];
    let remote = [];
    if (file) {
      let text = file.content;
      if (file.truncated && file.raw_url) text = await (await fetch(file.raw_url)).text();
      try { remote = JSON.parse(text || "[]"); } catch (e) { remote = []; }
      if (!Array.isArray(remote)) remote = [];
    }
    remote = remote.filter(t => t && (t.title || t.artist)).map(t => ({ title: String(t.title || t.artist).trim(), artist: t.title ? String(t.artist || "").trim() : "",
                                                                         radio: String(t.station || ""), at: t.added || null, cover: null }));
    const base = new Set(file ? load("brani-base", []) : []);
    const localKeys = new Set(tracks.map(trackKey)), remoteKeys = new Set(remote.map(trackKey));
    const merged = [], seen = new Set();
    for (const t of [...tracks, ...remote]) {
      const k = trackKey(t);
      if (seen.has(k)) continue;
      seen.add(k);
      if ((localKeys.has(k) && remoteKeys.has(k)) || !base.has(k)) merged.push(t);
    }
    const mergedKeys = merged.map(trackKey);
    const same = (a, b) => a.length === b.size && a.every(k => b.has(k));
    if (!file || !same(mergedKeys, remoteKeys)) {
      const out = merged.map(t => ({ added: isoNow(t.at), artist: t.artist || "", station: t.radio || "", title: t.title }));
      await gh("PATCH", "/gists/" + gist.id, { files: { [GIST_TRACKS]: { content: JSON.stringify(out, null, 1) } } });
    }
    const added = merged.filter(t => !localKeys.has(trackKey(t))).length, removed = tracks.filter(t => !mergedKeys.includes(trackKey(t))).length;
    tracks = merged;
    save("brani", tracks);
    save("brani-base", mergedKeys);
    const fmt = new Intl.DateTimeFormat("it-IT", { hour: "2-digit", minute: "2-digit" });
    sync.status = `Sincronizzati con l'app alle ${fmt.format(new Date())}` +
      (added || removed ? ` · ${added ? added + " arrivati" : ""}${added && removed ? ", " : ""}${removed ? removed + " tolti" : ""}` : "");
  } catch (e) {
    sync.error = "Sincronizzazione non riuscita: " + e.message;
  } finally {
    sync.busy = false;
    renderSync();
    if (!document.getElementById("brani").hidden) renderTracks();
    updatePlayerInfo();
  }
}
function renderSync() {
  const el = document.getElementById("sync");
  if (!el) return;
  if (!ghToken()) {
    el.innerHTML = `<details><summary>🔄 Sincronizza con l'app RadioTray</summary>
      <p>I brani preferiti del sito e quelli dell'app (Mac e Windows) diventano un elenco solo, attraverso lo stesso Gist
      segreto di GitHub che l'app usa per le stazioni. Incolla la stessa chiave di GitHub che hai messo nell'app
      (oppure <a href="${NEW_TOKEN_URL}" target="_blank" rel="noopener">creane una</a>, con il permesso "gist").</p>
      <p class="hint">La chiave resta salvata in questo browser: non usarla su un computer condiviso.</p>
      <form id="syncForm" class="syncform"><input id="syncToken" type="password" placeholder="ghp_… oppure github_pat_…" autocomplete="off">
      <button type="submit">Collega</button></form></details>`;
    document.getElementById("syncForm").addEventListener("submit", e => {
      e.preventDefault();
      const v = document.getElementById("syncToken").value.trim();
      if (!v) return;
      save("gh-token", v);
      syncTracks(true);
    });
    return;
  }
  el.innerHTML = `<span class="${sync.error ? "syncerr" : "hint"}">${esc(sync.busy ? "Sincronizzazione in corso…" : sync.error || sync.status || "Collegato all'app RadioTray")}</span>
    <button type="button" id="syncNow" ${sync.busy ? "disabled" : ""}>Sincronizza adesso</button>
    <button type="button" id="syncOff">Scollega</button>`;
  document.getElementById("syncNow").addEventListener("click", () => syncTracks(true));
  document.getElementById("syncOff").addEventListener("click", () => {
    if (!confirm("Scollegare il sito dall'app? I brani di questo browser restano; la chiave di GitHub viene cancellata da qui.")) return;
    for (const k of ["gh-token", "gh-gist", "brani-base"]) { try { localStorage.removeItem(k); } catch (e) { /* niente */ } }
    sync.status = ""; sync.error = ""; renderSync();
  });
}

// --- avvio ---
function select(view) {
  for (const b of document.querySelectorAll(".tabs button")) b.setAttribute("aria-selected", String(b.dataset.view === view));
  for (const v of document.querySelectorAll(".view")) v.hidden = v.id !== view;
  save("vista", view);
  renderAll();
  if (view === "oggi") {
    const wrap = document.getElementById("gridWrap");
    wrap.scrollLeft = Math.max(0, rome().min / 1440 * wrap.scrollWidth - wrap.clientWidth / 2);
  }
}

// logo della radio: l'icona del suo sito (dall'indirizzo del palinsesto), quando non c'è né la foto del programma né la copertina
function logoOf(r) {
  try { return "https://www.google.com/s2/favicons?sz=128&domain=" + new URL(r.source).hostname; } catch (e) { return ""; }
}

async function start() {
  const [pal, rai] = await Promise.all([
    fetch("palinsesti.json", { cache: "no-cache" }).then(r => r.json()),
    fetch("rai.json", { cache: "no-cache" }).then(r => r.ok ? r.json() : { radios: [] }).catch(() => ({ radios: [] })),
    fetch("puntate.json", { cache: "no-cache" }).then(r => r.ok ? r.json() : { radios: {} }).catch(() => ({ radios: {} }))
      .then(j => { replays = j.radios || {}; }),
  ]);
  const raiByName = new Map((rai.radios || []).map(x => [x.name, x.days || {}]));
  radios = (pal.radios || []).map(r => ({
    name: r.name, fm: r.fm || null, shows: r.shows || [], stream: r.stream || null, logo: logoOf(r),
    rai: raiByName.has(r.name) ? raiByName.get(r.name) : (r.name.startsWith("Rai ") ? {} : null),
  }));
  // prima quelle con il palinsesto, in ordine; in fondo quelle senza
  radios.sort((a, b) => Number(hasData(b)) - Number(hasData(a)));
  if (rai.generated) document.getElementById("generated").textContent = `Rai aggiornata: ${rai.generated.replace("T", " ").replace("Z", " UTC")}.`;

  const now = rome();
  const giorno = document.getElementById("giorno");
  giorno.innerHTML = Array.from({ length: 7 }, (_, k) => addDays(now.day, k)).map(d => `<option value="${d}">${esc(dayLabel(d, now.day))}</option>`).join("");
  const radioSel = document.getElementById("radio");
  radioSel.innerHTML = radios.filter(hasData).map(r => `<option>${esc(r.name)}</option>`).join("");
  const fm = document.getElementById("fm");
  fm.value = load("fm", "");

  giorno.addEventListener("change", renderGrid);
  radioSel.addEventListener("change", renderWeek);
  fm.addEventListener("change", () => { save("fm", fm.value); renderAll(); });
  document.getElementById("q").addEventListener("input", renderSearch);
  for (const b of document.querySelectorAll(".tabs button")) b.addEventListener("click", () => select(b.dataset.view));
  document.addEventListener("click", e => {
    const lb = e.target.closest(".listen");
    if (lb) { listenTo(lb.dataset.radio); if (document.getElementById("details").open) document.getElementById("details").close(); return; }
    const star = e.target.closest(".star");
    if (star) { toggleFav(star.dataset.radio, star.dataset.name); if (document.getElementById("details").open) document.getElementById("details").close(); return; }
    const rp = e.target.closest(".replay");
    if (rp) { showDetails(rp.dataset.radio, rp.dataset.day, Number(rp.dataset.s)); return; }
    const epb = e.target.closest(".ep");
    if (epb) { playEpisode(epb.dataset.radio, epb.dataset.show, Number(epb.dataset.i)); document.getElementById("details").close(); return; }
    const del = e.target.closest(".tdel");
    if (del) { tracks.splice(Number(del.dataset.i), 1); save("brani", tracks); renderTracks(); updatePlayerInfo(); scheduleSync(); return; }
    const blk = e.target.closest(".blk");
    if (blk) showDetails(blk.dataset.radio, blk.dataset.day, Number(blk.dataset.s));
  });
  setupPlayer();
  setupKeys();
  setupAlerts();
  renderSync();
  syncTracks(false);
  document.addEventListener("visibilitychange", () => { if (!document.hidden) syncTracks(false); });
  // dalla pagina Oggi: #cerca=<testo> apre Cerca con il testo già scritto
  const askQ = /^#cerca=(.*)$/.exec(location.hash);
  if (askQ) {
    select("cerca");
    document.getElementById("q").value = decodeURIComponent(askQ[1]);
    renderSearch();
    history.replaceState(null, "", location.pathname + location.search);
  } else select(location.hash === "#brani" ? "brani" : load("vista", "ora"));
  setInterval(renderAll, 30000);
}

start().catch(err => {
  document.getElementById("cards").innerHTML = `<p class="empty-note">Palinsesti non disponibili (${esc(err.message)}). Riprova tra poco.</p>`;
});
