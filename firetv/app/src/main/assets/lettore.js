// Dentro l'app per Fire TV l'elemento <audio> delle pagine non suona da sé: passa i comandi al lettore dell'app
// (MainActivity.Bridge), che continua anche dalla Home. Caricato da tutte le pagine subito dopo tv.js.
"use strict";
(() => {
  const app = window.RadioTrayApp;
  if (!app) return;
  delete window.MediaSource;            // le dirette HLS vanno date al lettore, non a hls.js
  delete window.ManagedMediaSource;
  let st = { url: "", wants: false, playing: false, ready: false, ended: false, pos: 0, dur: 0, rate: 1, volume: 1, error: "", ...JSON.parse(app.state()) };
  let src = "", at = performance.now(), waiting = [], announced = false;
  const audio = () => document.getElementById("audio");
  const fire = name => { const a = audio(); if (a) a.dispatchEvent(new Event(name)); };
  const settle = err => { const w = waiting; waiting = []; for (const p of w) err ? p.no(err) : p.ok(); };

  window.__lettore = next => {
    const old = st;
    st = next; at = performance.now();
    if (!src || st.url !== src) return;                 // la pagina non sta comandando questo audio
    if (st.error && !old.error) { settle(new Error("non disponibile")); fire("error"); fire("pause"); return; }
    if (st.ready && !announced) { announced = true; fire("durationchange"); fire("loadedmetadata"); fire("canplay"); }
    if (st.playing) settle();
    if (st.wants !== old.wants) fire(st.wants ? "play" : "pause");
    if (st.playing && !old.playing) fire("playing");
    if (st.ended && !old.ended) fire("ended");
    if (st.playing) fire("timeupdate");
  };
  const prop = (name, get, set) => Object.defineProperty(HTMLMediaElement.prototype, name, { configurable: true, get, set });
  prop("src", () => src, v => { src = String(v); announced = false; settle(new DOMException("cambiato", "AbortError")); });
  prop("paused", () => !src || st.url !== src || !st.wants);
  prop("ended", () => st.ended);
  prop("duration", () => st.dur || NaN);
  prop("currentTime", () => src && st.url === src ? st.pos + (st.playing ? (performance.now() - at) / 1000 * st.rate : 0) : 0,
    v => { st.pos = v; at = performance.now(); app.seek(v); fire("timeupdate"); });
  prop("playbackRate", () => st.rate, v => { st.rate = v; app.rate(v); });
  prop("volume", () => st.volume, v => { st.volume = v; app.volume(v); });
  const P = HTMLMediaElement.prototype;
  P.canPlayType = () => "maybe";
  P.load = () => {};
  P.pause = () => { if (src && st.url === src) { st.wants = false; app.pause(); fire("pause"); } };
  P.play = () => new Promise((ok, no) => {
    if (!src) { no(new Error("nessun audio")); return; }
    if (st.url !== src) { st = { ...st, url: src, pos: 0, dur: 0, ready: false, ended: false, playing: false, error: "" }; app.load(src, ...about()); }
    st.wants = true; st.error = "";
    waiting.push({ ok, no });
    app.play();
  });
  const removeAttribute = Element.prototype.removeAttribute;
  P.removeAttribute = function (name) {
    if (name !== "src") return removeAttribute.call(this, name);
    if (src && st.url === src) { st.url = ""; st.wants = st.playing = false; app.stop(); }
    src = "";
  };

  // titolo per la notifica e la Home: quello che la pagina scrive nel suo lettore
  const text = id => (document.getElementById(id) || {}).textContent || "";
  const about = () => [text("pShow") || text("pTitle") || "RadioTray", text("pRadio") || text("pPod")];
  document.addEventListener("DOMContentLoaded", () => {
    const box = document.querySelector(".player .pinfo");
    let last = "";
    if (box) new MutationObserver(() => {
      const now = about();
      if (src && st.url === src && now.join() !== last && !/…$/.test(now[0])) { last = now.join(); app.about(...now); }
    }).observe(box, { childList: true, subtree: true, characterData: true });
  });

  // tasti multimediali del telecomando
  window.__lettore.tasto = what => {
    const a = audio();
    if (what === "pausa") {
      if (src && st.url === src) { if (a.paused) a.play().catch(() => {}); else a.pause(); }
      else if (st.url) { if (st.wants) app.pause(); else app.play(); }      // audio partito da un'altra pagina
      return;
    }
    const dir = what === "avanti" ? 1 : -1;
    const episode = typeof player !== "undefined" && (player.episode || player.id);
    if (episode) seekBy(dir > 0 ? 30 : player.id ? -15 : -30);
    else if (typeof stepRadio === "function") stepRadio(dir);
  };

  // tornando su una pagina mentre l'audio continua: il lettore in basso ricompare al suo posto
  let tries = 0;
  const resume = setInterval(() => {
    if (++tries > 40 || src || !st.url) { clearInterval(resume); return; }
    if (typeof player === "undefined") return;
    const show = () => { clearInterval(resume); src = st.url; announced = true;
      document.getElementById("player").hidden = false; document.body.classList.add("with-player"); };
    if (typeof radios !== "undefined") {
      const r = radios.find(x => x.stream === st.url);
      if (r) { show(); player.radio = r.name; updatePlayerInfo(); renderAll(); }
    } else if (typeof byId !== "undefined") {
      for (const [id, x] of byId) if (audioUrl(x.ep.url) === st.url) { show(); player.id = id; updatePlayer(); renderAll(); break; }
    }
  }, 250);
})();
