#!/usr/bin/env python3
"""Catalogo delle serie italiane e dei programmi di RaiPlay per il sito (https://paselsoft.github.io/radiotray-mac/serie/).

  python3 sito/serie/catalogo.py _site/serie/catalogo.json

Legge le pagine "Serie italiane" e "Programmi" di RaiPlay (le stesse del sito, in JSON) e la scheda di ogni titolo, e
scrive {"generated", "fasce": [{"kind", "name", "ids"}], "titles": {id: {...}}}. Gli episodi non ci sono: il sito li
legge da RaiPlay quando si apre una stagione (RaiPlay lo permette). Il video si guarda solo su RaiPlay.
"""
import concurrent.futures
import datetime
import json
import re
import sys
import time
import urllib.request

BASE = "https://www.raiplay.it"
PAGES = {"serie": "/tipologia/serieitaliane/index.json", "programmi": "/tipologia/programmi/index.json"}
UA = "RadioTray-Serie (https://github.com/paselsoft/radiotray-mac)"
PROGRAM_ITEM = "RaiPlay Programma Item"


def get(path):
    req = urllib.request.Request(BASE + path, headers={"User-Agent": UA, "Accept": "application/json"})
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.loads(r.read().decode("utf-8"))


def clean(text, limit=None):
    s = re.sub(r"\s+", " ", str(text or "")).strip()
    if limit and len(s) > limit:
        s = s[:limit].rsplit(" ", 1)[0] + "…"
    return s


def slug(path_id):
    """"/programmi/marefuori.json" → "marefuori"."""
    m = re.match(r"^/programmi/([^/]+)\.json$", path_id or "")
    return m.group(1) if m else None


def image(images, *keys):
    for k in keys:
        v = (images or {}).get(k) or ""
        if v.startswith("/dl/"):
            return v
    return None


def fasce(kind, page):
    """Le fasce della pagina (Top 10, Da non perdere, …) con i titoli che contengono, nell'ordine di RaiPlay."""
    out = []
    for block in page.get("contents") or []:
        ids = [slug(it.get("path_id")) for it in block.get("contents") or [] if it.get("type") == PROGRAM_ITEM]
        ids = [i for i in dict.fromkeys(ids) if i]
        name = clean(block.get("name"))
        if ids and name and "Hero" not in name:
            out.append({"kind": kind, "name": name, "ids": ids})
    return out


def set_years(path):
    """Gli anni degli episodi di una stagione, dalla data di pubblicazione su RaiPlay nel loro indirizzo (/video/2026/02/…)."""
    try:
        items = get(path).get("items") or []
    except Exception:  # noqa: BLE001 - una stagione che non risponde resta senza anni
        return [], ""
    years, months = set(), set()
    for it in items:
        m = re.search(r"/video/(\d{4})/(\d{2})/", it.get("path_id") or it.get("weblink") or "")
        if m:
            years.add(int(m.group(1)))
            months.add(m.group(1) + "-" + m.group(2))
    return sorted(years), max(months) if months else ""


def title(kind, sid):
    d = get("/programmi/%s.json" % sid)
    info = d.get("program_info") or {}
    blocks = []
    for b in d.get("blocks") or []:
        sets = [{"name": clean(s.get("name")) or "Video", "path": s.get("path_id"),
                 "count": ((s.get("episode_size") or {}).get("number") or 0)}
                for s in b.get("sets") or [] if (s.get("path_id") or "").startswith("/programmi/")]
        if sets:
            blocks.append({"name": clean(b.get("name")) or "Video", "sets": sets})
    # anni di ogni stagione (per il filtro "Anno" del sito) e, per il titolo, tutti gli anni in cui ha avuto episodi
    all_years, last = set(), ""
    for b in blocks:
        for s in b["sets"]:
            s["years"], s_last = set_years(s["path"])
            all_years.update(s["years"])
            last = max(last, s_last)
    genres = [clean(g.get("name")) for g in info.get("genres") or [] if isinstance(g, dict) and g.get("name")]
    return {
        "kind": kind,
        "title": clean(info.get("name") or d.get("name")),
        "year": clean(info.get("year")),
        "channel": clean(info.get("channel")),
        "typology": clean(info.get("typology")),
        "genres": genres,
        "actors": clean(info.get("actors"), 220),
        "presenter": clean(info.get("presenter"), 160),
        "direction": clean(info.get("direction"), 160),
        "vanity": clean(info.get("vanity"), 200),
        "description": clean(info.get("description"), 700),
        "image": image(info.get("images"), "landscape", "landscape43", "square"),
        "seasons": info.get("seasons_number") or None,
        "years": sorted(all_years),
        "last": last,   # mese dell'episodio più recente ("2026-12"), per l'ordinamento "Usciti di recente"
        "blocks": blocks,
    }


def main():
    dest = sys.argv[1]
    all_fasce, wanted = [], {}
    for kind, path in PAGES.items():
        page = get(path)
        for f in fasce(kind, page):
            all_fasce.append(f)
            for sid in f["ids"]:
                wanted.setdefault(sid, kind)   # un titolo in tutte e due le pagine resta nella prima (serie)
    titles = {}

    def one(item):
        sid, kind = item
        for attempt in range(2):
            try:
                return sid, title(kind, sid)
            except Exception as ex:  # noqa: BLE001 - una scheda che non risponde non ferma le altre
                if attempt:
                    print("%s: %s" % (sid, ex))
                time.sleep(2)
        return sid, None

    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
        for sid, t in pool.map(one, wanted.items()):
            if t and t["title"]:
                titles[sid] = t
    all_fasce = [dict(f, ids=[i for i in f["ids"] if i in titles]) for f in all_fasce]
    all_fasce = [f for f in all_fasce if f["ids"]]
    print("serie: %d, programmi: %d, fasce: %d" % (sum(1 for t in titles.values() if t["kind"] == "serie"),
                                                   sum(1 for t in titles.values() if t["kind"] == "programmi"), len(all_fasce)))
    if len(titles) < 20:
        raise SystemExit("troppo pochi titoli: RaiPlay non risponde come previsto")
    with open(dest, "w", encoding="utf-8") as f:
        json.dump({"generated": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%MZ"),
                   "fasce": all_fasce, "titles": titles}, f, ensure_ascii=False, separators=(",", ":"))


if __name__ == "__main__":
    main()
