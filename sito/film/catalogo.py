#!/usr/bin/env python3
"""Catalogo dei film italiani di RaiPlay per il sito (https://paselsoft.github.io/radiotray-mac/film/).

  python3 sito/film/catalogo.py _site/film/catalogo.json [catalogo precedente (indirizzo o file)]

Legge la pagina "Film" di RaiPlay (in JSON, con le sue fasce: Novità, Da non perdere, Top 10, …), gli elenchi dalla A
alla Z delle pagine dei generi (Commedia, Drammatico, …) e la scheda di ogni titolo, e tiene solo i film con l'Italia
tra i paesi di produzione. Scrive
{"generated", "fasce": [{"name", "ids"}], "films": {id: {...}}, "added": {id: "AAAA-MM-GG"}}. Il film si guarda solo
su RaiPlay. "added" è il giorno in cui il film è comparso per la prima volta nel catalogo: si ricava dal catalogo
precedente (quello pubblicato) e tiene anche i film usciti da RaiPlay, così uno che torna non risulta nuovo.
"""
import concurrent.futures
import datetime
import json
import re
import sys
import time
import urllib.request

BASE = "https://www.raiplay.it"
PAGE = "/tipologia/film/index.json"
UA = "RadioTray-Film (https://github.com/paselsoft/radiotray-mac)"
PROGRAM_ITEM = "RaiPlay Programma Item"
PUBLISHED = "https://paselsoft.github.io/radiotray-mac/film/catalogo.json"


def get(path):
    req = urllib.request.Request(BASE + path, headers={"User-Agent": UA, "Accept": "application/json"})
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.loads(r.read().decode("utf-8"))


def clean(text, limit=None):
    s = re.sub(r"\s+", " ", str(text or "")).strip().strip(",").strip()
    if limit and len(s) > limit:
        s = s[:limit].rsplit(" ", 1)[0] + "…"
    return s


def slug(path_id):
    """"/programmi/iosonobabbonatale.json" → "iosonobabbonatale"."""
    m = re.match(r"^/programmi/([^/]+)\.json$", path_id or "")
    return m.group(1) if m else None


def image(images, *keys):
    for k in keys:
        v = (images or {}).get(k) or ""
        if v.startswith("/dl/"):
            return v
    return None


def minutes(info, d):
    """Durata in minuti: dai dettagli ("94 min") o dalla durata del video ("01:34:53")."""
    for x in info.get("details") or []:
        if x.get("key") == "duration_in_minutes":
            m = re.search(r"\d+", str(x.get("value") or ""))
            if m:
                return int(m.group())
    m = re.match(r"^(\d+):(\d+):(\d+)$", d.get("first_item_duration") or "")
    return int(m.group(1)) * 60 + int(m.group(2)) if m else None


ENDS = {}   # scadenze del catalogo precedente: valgono se il video non risponde


def expiry(sid, video):
    """Fino a quando il film resta su RaiPlay ("2026-12-29T22:59Z"), dai dati del video; "" se RaiPlay non lo dice."""
    if not video.startswith("/video/"):
        return ""
    for attempt in range(2):
        try:
            text = (get(re.sub(r"\.html$", ".json", video)).get("availabilities") or {}).get("expiration_date_iso") or ""
            if not text:
                return ""
            t = datetime.datetime.strptime(text, "%Y-%m-%dT%H:%M:%S%z").astimezone(datetime.timezone.utc)
            return t.strftime("%Y-%m-%dT%H:%MZ")
        except Exception as ex:  # noqa: BLE001 - senza la scadenza il film resta comunque nel catalogo
            if attempt:
                print("scadenza di %s: %s" % (sid, ex))
            time.sleep(1)
    return ENDS.get(sid, "")


def film(sid):
    d = get("/programmi/%s.json" % sid)
    info = d.get("program_info") or {}
    countries = [clean(c) for c in re.split(r"[,/]", info.get("country") or "") if clean(c)]
    if "Italia" not in countries or clean(info.get("typology")) not in ("Film", ""):
        return None
    names = lambda key: [clean(g.get("name")) for g in info.get(key) or [] if isinstance(g, dict) and g.get("name")]
    video = d.get("first_item_path") or ""
    year = clean(info.get("year"))
    return {
        "title": clean(info.get("name") or d.get("name")),
        "year": int(year) if year.isdigit() else None,
        "countries": countries,
        "genres": names("genres"),
        "subgenres": names("subgenres"),
        "direction": clean(info.get("direction"), 160),
        "actors": clean(info.get("actors"), 260),
        "label": clean(info.get("label"), 120),
        "vanity": clean(info.get("vanity"), 220),
        "description": clean(info.get("description"), 900),
        "image": image(info.get("images"), "landscape", "landscape43", "square"),
        "minutes": minutes(info, d),
        "video": video.replace(".json", ".html") if video.startswith("/video/") else "",
        "link": clean(info.get("weblink")) or "/programmi/" + sid,
        "ends": expiry(sid, video),
    }


def previous_added(source):
    """Le date di arrivo del catalogo precedente; None se non si legge (allora nessun film risulta nuovo)."""
    try:
        if source.startswith("https://"):
            req = urllib.request.Request(source, headers={"User-Agent": UA})
            with urllib.request.urlopen(req, timeout=30) as r:
                old = json.loads(r.read().decode("utf-8"))
        else:
            with open(source, encoding="utf-8") as f:
                old = json.load(f)
    except Exception as ex:  # noqa: BLE001
        print("catalogo precedente non letto: %s" % ex)
        return None
    ENDS.update({i: f["ends"] for i, f in (old.get("films") or {}).items() if f.get("ends")})
    added = dict(old.get("added") or {})
    if not added:   # catalogo di prima delle date di arrivo: i suoi film c'erano già
        added = {i: "" for i in old.get("films") or {}}
    return added


def main():
    dest = sys.argv[1]
    before = previous_added(sys.argv[2] if len(sys.argv) > 2 else PUBLISHED)
    page = get(PAGE)
    fasce = []
    for block in page.get("contents") or []:
        ids = [slug(it.get("path_id")) for it in block.get("contents") or [] if it.get("type") == PROGRAM_ITEM]
        ids = [i for i in dict.fromkeys(ids) if i]
        name = clean(block.get("name"))
        if ids and name and "Hero" not in name and "Sidekick" not in name:
            fasce.append({"name": name, "ids": ids})
    # le pagine dei generi hanno l'elenco completo dalla A alla Z ({"A": [...], "B": [...]}): ci sono anche i film che
    # non stanno in nessuna fascia (le pagine non dei film, come "Drammatico", contengono anche serie: le toglie la scheda)
    extra = []
    for g in dict.fromkeys(re.findall(r'"(/genere/[^"]+\.json)"', json.dumps(page))):
        try:
            letters = get(g).get("contents") or {}
        except Exception as ex:  # noqa: BLE001 - un genere che non risponde non ferma gli altri
            print("%s: %s" % (g, ex))
            continue
        if isinstance(letters, dict):
            extra += [slug(it.get("path_id")) for items in letters.values() for it in items or [] if it.get("type") == PROGRAM_ITEM]
    wanted = list(dict.fromkeys([i for f in fasce for i in f["ids"]] + [i for i in extra if i]))
    films = {}

    def one(sid):
        for attempt in range(2):
            try:
                return sid, film(sid)
            except Exception as ex:  # noqa: BLE001 - una scheda che non risponde non ferma le altre
                if attempt:
                    print("%s: %s" % (sid, ex))
                time.sleep(2)
        return sid, None

    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
        for sid, f in pool.map(one, wanted):
            if f and f["title"]:
                films[sid] = f
    fasce = [dict(f, ids=[i for i in f["ids"] if i in films]) for f in fasce]
    fasce = [f for f in fasce if f["ids"]]
    print("film letti: %d, italiani: %d, fasce: %d" % (len(wanted), len(films), len(fasce)))
    if len(films) < 20:
        raise SystemExit("troppo pochi film: RaiPlay non risponde come previsto")
    # giorno di arrivo: quello già noto, oggi per i film mai visti; senza il catalogo precedente nessuno è "nuovo"
    today = datetime.date.today().isoformat()
    added = dict(before or {})
    for sid in films:
        if sid not in added:
            added[sid] = today if before is not None else ""
    print("film con una scadenza: %d" % sum(1 for f in films.values() if f["ends"]))
    print("film arrivati oggi: %d" % sum(1 for sid in films if added.get(sid) == today))
    with open(dest, "w", encoding="utf-8") as f:
        json.dump({"generated": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%MZ"),
                   "fasce": fasce, "films": films, "added": added}, f, ensure_ascii=False, separators=(",", ":"))


if __name__ == "__main__":
    main()
