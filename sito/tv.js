// Modalità TV: per il browser Silk della Fire TV (riconosciuto da solo), o su qualsiasi browser con ?tv=1 (?tv=0 la spegne).
// Con la "Navigazione spaziale" di Silk le frecce del telecomando spostano la selezione da sole: qui si tiene la selezione
// quando la pagina si ridisegna, e i collegamenti a RaiPlay aprono l'app. Lo stile è in fondo a style.css (html.tv).
// Va caricato prima degli altri script, che leggono window.RADIOTRAY_TV per lasciare libere le frecce.
"use strict";
(() => {
  const KEY = "modalita-tv";
  const fireTv = /\bAFT[A-Z0-9]*\b/.test(navigator.userAgent);
  let choice = new URLSearchParams(location.search).get("tv");
  try {
    if (choice === "1" || choice === "0") localStorage.setItem(KEY, JSON.stringify(choice === "1"));
    else { const v = localStorage.getItem(KEY); choice = v === null ? null : JSON.parse(v) ? "1" : "0"; }
  } catch (e) { /* senza archivio vale solo per questa pagina */ }
  window.RADIOTRAY_TV = choice === "1" || (choice !== "0" && fireTv);
  if (!window.RADIOTRAY_TV) return;
  document.documentElement.classList.add("tv");

  // --- selezione: le liste si ridisegnano da sole (programmi, titoli dei brani) e l'elemento selezionato sparisce ---
  const recent = [];        // gli ultimi elementi selezionati, dal più nuovo
  let byKeys = false;       // ultimo comando dai tasti (true) o dal cursore di Silk (false)
  const visible = el => el.isConnected && el.getClientRects().length > 0 && !el.disabled;
  const keyOf = el => el.id ? "#" + el.id
    : el.tagName + "|" + (el.getAttribute("href") || "") + "|" + el.classList[0] + "|" + JSON.stringify({ ...el.dataset });
  const twins = (tag, key) => [...document.getElementsByTagName(tag)].filter(el => keyOf(el) === key);

  document.addEventListener("focusin", e => {
    const el = e.target, key = keyOf(el);
    const old = recent.findIndex(r => r.key === key);
    if (old >= 0) recent.splice(old, 1);
    recent.unshift({ el, key, tag: el.tagName, index: twins(el.tagName, key).indexOf(el) });
    recent.length = Math.min(recent.length, 12);
  });
  function again(r) {
    if (visible(r.el)) return r.el;
    const same = twins(r.tag, r.key).filter(visible);
    return same[Math.min(Math.max(r.index, 0), same.length - 1)] || null;
  }
  function restore() {
    waiting = false;
    watchDialogs();
    for (const el of document.querySelectorAll(".hit:not([tabindex])")) el.tabIndex = 0;   // schede cliccabili che non sono pulsanti
    for (const el of document.querySelectorAll("a.card .star:not([tabindex])")) el.tabIndex = -1;   // il preferito è anche nella scheda
    const a = document.activeElement;
    if (!recent.length || (a && a !== document.body && visible(a))) return;
    const same = again(recent[0]);
    if (same) { same.focus({ preventScroll: true }); return; }
    // cambiata vista: "Indietro" di una scheda appena aperta, altrimenti dov'eri prima, altrimenti la scheda in alto
    const back = [...document.querySelectorAll(".back")].find(visible);
    let next = back && recent[0].key !== keyOf(back) ? back : null;
    for (const r of recent.slice(1)) next = next || again(r);
    next = next || [...document.querySelectorAll('.tabs [aria-selected="true"], .brand a')].find(visible);
    if (next) next.focus({ preventScroll: !byKeys });
  }
  let waiting = false;
  const later = () => { if (!waiting) { waiting = true; requestAnimationFrame(restore); } };

  document.addEventListener("keydown", e => {
    byKeys = true;
    if (e.key === "Enter" && e.target.matches(".hit")) { e.preventDefault(); e.target.click(); }
  });
  document.addEventListener("pointerdown", () => { byKeys = false; });

  // --- lettore: è fermo in basso e fermerebbe ↓ a metà lista. Ci si arriva con → dal bordo destro o con ↓ a fine pagina;
  // da lì ↑ e ↓ riportano dov'eri ---
  document.addEventListener("keydown", e => {
    const box = document.getElementById("player"), a = e.target;
    if (!box || box.hidden || !/^Arrow/.test(e.key) || a.closest("dialog, input, select, textarea")) return;
    if (box.contains(a)) {
      const history = document.getElementById("pHistory");
      if ((history && !history.hidden) || !/Up|Down/.test(e.key)) return;
      const out = recent.filter(r => !box.contains(r.el)).map(again).find(el => el && !box.contains(el));
      if (out) { e.preventDefault(); out.focus(); }
      return;
    }
    const wide = a.closest(".grid-wrap");
    const atEnd = e.key === "ArrowRight" ? !wide || wide.scrollLeft + wide.clientWidth >= wide.scrollWidth - 2
      : e.key === "ArrowDown" && scrollY + innerHeight >= document.documentElement.scrollHeight - 2;
    box.inert = true;   // solo mentre Silk cerca il prossimo elemento
    setTimeout(() => {
      box.inert = false;
      if (atEnd && document.activeElement === a && a !== document.body) document.getElementById("pToggle").focus();
    }, 0);
  });

  // --- tasto Indietro: con una finestra aperta chiude quella, invece di lasciare la pagina ---
  let pushed = false;
  function watchDialogs() {
    const open = document.querySelector("dialog[open]");
    if (open && !pushed) { pushed = true; history.pushState({ finestra: true }, ""); }
    else if (!open && pushed) { pushed = false; history.back(); }
  }
  window.addEventListener("popstate", () => {
    const open = document.querySelector("dialog[open]");
    if (open && pushed) { pushed = false; open.close(); }
  });

  // --- RaiPlay: apre l'app della TV; se manca, il browser torna alla pagina web ---
  document.addEventListener("click", e => {
    const a = e.target.closest('a[href^="https://www.raiplay.it/"]');
    if (!a || !fireTv) return;
    e.preventDefault();
    location.href = `intent://${a.href.slice("https://".length)}#Intent;scheme=https;package=it.rainet.androidtv;`
      + `S.browser_fallback_url=${encodeURIComponent(a.href)};end`;
  });

  document.addEventListener("DOMContentLoaded", () => {
    // le barre a scorrimento userebbero ← e →: per spostarsi nella puntata ci sono i pulsanti
    for (const el of document.querySelectorAll('input[type="range"]')) el.tabIndex = -1;
    for (const el of document.querySelectorAll(".brand a")) el.textContent = el.textContent.replace("🩺", "🔧");   // disegno che la Fire TV non ha
    new MutationObserver(later).observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ["hidden", "open"] });
    later();
  });
})();
