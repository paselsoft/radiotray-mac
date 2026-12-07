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

function renderCards() {
  const now = rome();
  const html = radios.map(r => {
    const fm = fmFor(r);
    const radioLine = `<div class="radio"><span>${esc(r.name)}</span>${fm ? `<span class="freq">${esc(fm)}</span>` : ""}</div>`;
    const listen = listenButton(r);
    const playing = player.radio === r.name ? " playing" : "";
    if (!hasData(r)) {
      return `<article class="card off${playing}"><div class="pic empty">📻</div><div class="body">${radioLine}
        <div class="host">${r.rai ? "Palinsesto di RaiPlay Sound non disponibile" : "Nessun palinsesto"}</div>${listen}</div></article>`;
    }
    const { cur, next, nextDay } = onAir(r, now);
    const nextText = next ? `A seguire${nextDay !== now.day ? " (" + dayLabel(nextDay, now.day).toLowerCase() + ")" : ""} alle ${hhmm(next.s)}: ${esc(next.show.name)}` : "";
    if (!cur) {
      return `<article class="card off${playing}"><div class="pic empty">📻</div><div class="body">${radioLine}
        <div class="host">Solo musica</div>${listen}<div class="next">${nextText}</div></div></article>`;
    }
    const s = cur.show, fav = favorites.has(favKey(r.name, s.name));
    const pct = Math.max(0, Math.min(100, (now.min - cur.s) / (cur.e - cur.s) * 100));
    const pic = s.cover ? `<img class="pic" src="${esc(s.cover)}" alt="" loading="lazy" referrerpolicy="no-referrer">` : `<div class="pic empty">🎙️</div>`;
    return `<article class="card${fav ? " fav" : ""}${playing}">${pic}<div class="body">${radioLine}
      <div class="show"><span>${esc(s.name)}</span><button class="star${fav ? " on" : ""}" data-radio="${esc(r.name)}" data-name="${esc(s.name)}" title="Segna il programma" aria-label="Segna ${esc(s.name)}">${fav ? "★" : "☆"}</button></div>
      ${s.host ? `<div class="host">con ${esc(s.host)}</div>` : ""}
      <div class="time">${hhmm(cur.s)}–${hhmm(cur.e)} · mancano ${cur.e - now.min} min</div>
      <div class="bar"><span style="width:${pct.toFixed(1)}%"></span></div>
      ${listen}<div class="next">${nextText}</div></div></article>`;
  }).join("");
  document.getElementById("cards").innerHTML = html;
}

function renderGrid() {
  const now = rome();
  const sel = document.getElementById("giorno");
  const day = sel.value || now.day;
  const scale = Array.from({ length: 25 }, (_, h) => `<span style="left:${h / 24 * 100}%">${h % 24}</span>`).join("");
  let html = `<div class="hours"><div class="name"></div><div class="scale">${scale}</div></div>`;
  for (const r of radios.filter(hasData)) {
    const fm = fmFor(r);
    const blocks = dayItems(r, day).map(i => {
      const isNow = day === now.day && i.s <= now.min && now.min < i.e;
      const fav = favorites.has(favKey(r.name, i.show.name));
      return `<button class="blk${isNow ? " now" : ""}${fav ? " fav" : ""}" style="left:${i.s / 1440 * 100}%;width:calc(${(i.e - i.s) / 1440 * 100}% - 2px)"
        data-radio="${esc(r.name)}" data-day="${day}" data-s="${i.s}" title="${esc(i.show.name)} ${hhmm(i.s)}–${hhmm(i.e)}">
        <b>${esc(i.show.name)}</b><i>${hhmm(i.s)}${i.show.host ? " · " + esc(i.show.host) : ""}</i></button>`;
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
    html += `<div class="day${k === 0 ? " today" : ""}"><h3>${esc(dayLabel(day, now.day))}${k > 1 ? "" : " · " + DAYS[dowOf(day)]}</h3><ul>` +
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
  document.getElementById("clock").textContent = `${DAYS[dowOf(now.day)]} ${now.hhmm}`;
  renderCards();
  if (!document.getElementById("oggi").hidden) renderGrid();
  if (!document.getElementById("settimana").hidden) renderWeek();
  if (!document.getElementById("cerca").hidden) renderSearch();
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
     ${day === rome().day && item.s <= rome().min && rome().min < item.e ? listenButton(r) : ""}`;
  document.getElementById("details").showModal();
}


// --- ascolto della diretta ---
const HLS_URL = "https://cdn.jsdelivr.net/npm/hls.js@1.5.17/dist/hls.min.js";
const player = { radio: null, hls: null };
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
  document.getElementById("player").hidden = false;
  document.body.classList.add("with-player");
  updatePlayerInfo("Connessione…");
  const audio = document.getElementById("audio");
  audio.volume = load("volume", 80) / 100;
  const isHls = /\.m3u8(\?|$)/i.test(r.stream);
  try {
    if (isHls && !audio.canPlayType("application/vnd.apple.mpegurl")) {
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
  player.hls.loadSource(url);
  player.hls.attachMedia(audio);
  await audio.play();
}

function togglePause() {
  const audio = document.getElementById("audio");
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
  if (!player.radio) return;
  const r = radios.find(x => x.name === player.radio);
  const cur = r && hasData(r) ? onAir(r, rome()).cur : null;
  const show = cur ? cur.show : null;
  document.getElementById("pRadio").textContent = r ? r.name + (fmFor(r) ? " · " + fmFor(r) : "") : "";
  const el = document.getElementById("pShow");
  if (status || !el.classList.contains("err")) {
    el.classList.remove("err");
    el.textContent = status || (show ? show.name + (show.host ? " · con " + show.host : "") : "Diretta");
  }
  const pic = document.getElementById("pPic");
  if (show && show.cover) { pic.src = show.cover; pic.hidden = false; } else pic.hidden = true;
  const audio = document.getElementById("audio");
  document.getElementById("pToggle").textContent = audio.paused ? "▶" : "⏸";
  document.getElementById("pToggle").setAttribute("aria-label", audio.paused ? "Ascolta" : "Pausa");
  if ("mediaSession" in navigator && window.MediaMetadata) {
    navigator.mediaSession.metadata = new MediaMetadata({
      title: show ? show.name : (r ? r.name : ""), artist: r ? r.name : "", album: show && show.host ? "con " + show.host : "",
      artwork: show && show.cover ? [{ src: show.cover, sizes: "512x512" }] : [{ src: "icona.png", sizes: "256x256", type: "image/png" }],
    });
  }
}

function setupPlayer() {
  const audio = document.getElementById("audio");
  const vol = document.getElementById("pVol");
  const pct = document.getElementById("pVolPct");
  vol.value = load("volume", 80);
  pct.textContent = vol.value + "%";
  vol.addEventListener("input", () => {
    audio.volume = vol.value / 100; pct.textContent = vol.value + "%"; save("volume", Number(vol.value));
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

async function start() {
  const [pal, rai] = await Promise.all([
    fetch("palinsesti.json", { cache: "no-cache" }).then(r => r.json()),
    fetch("rai.json", { cache: "no-cache" }).then(r => r.ok ? r.json() : { radios: [] }).catch(() => ({ radios: [] })),
  ]);
  const raiByName = new Map((rai.radios || []).map(x => [x.name, x.days || {}]));
  radios = (pal.radios || []).map(r => ({
    name: r.name, fm: r.fm || null, shows: r.shows || [], stream: r.stream || null,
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
    const blk = e.target.closest(".blk");
    if (blk) showDetails(blk.dataset.radio, blk.dataset.day, Number(blk.dataset.s));
  });
  setupPlayer();
  select(load("vista", "ora"));
  setInterval(renderAll, 30000);
}

start().catch(err => {
  document.getElementById("cards").innerHTML = `<p class="empty-note">Palinsesti non disponibili (${esc(err.message)}). Riprova tra poco.</p>`;
});
