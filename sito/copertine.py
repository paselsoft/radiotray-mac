#!/usr/bin/env python3
"""Foto dei programmi per il sito: ai programmi senza "cover" delle radio con l'editore su Apple Podcasts (campo
"podcasts", per ora Radio 24) mette la copertina del loro podcast, come fanno le app.

  python3 sito/copertine.py _site/palinsesti.json [_site/puntate.json]

Con il secondo file scrive anche le ultime puntate dei podcast (Riascolta nel sito): {"generated", "radios":
{"Radio 24": {"La Zanzara": [{"title", "date", "url", "image"}]}}}; il browser non può leggere i feed da solo.

Modifica il file in posto. Si accetta solo un podcast con lo stesso nome e lo stesso editore (a parte maiuscole,
accenti e punteggiatura), per non mostrare la copertina di un altro programma. Se Apple non risponde il file resta com'è.
"""
import email.utils
import json
import re
import sys
import xml.etree.ElementTree as ET
import time
import unicodedata
import urllib.parse
import urllib.request


def normalized(text):
    d = unicodedata.normalize("NFD", text or "")
    return "".join(c.lower() for c in d if unicodedata.category(c) != "Mn" and c.isalnum())


def podcast_name(show):
    name = (show.get("podcast") or "").strip()
    if name == "-":
        return None
    if not name:
        name = show["name"].strip()
        i = name.rfind(" (")
        if i > 0 and name.endswith(")"):
            name = name[:i].strip()
    return name if normalized(name) else None


def podcast(name, publisher):
    """(copertina, feed) del podcast con lo stesso nome e lo stesso editore, oppure (None, None)."""
    url = "https://itunes.apple.com/search?" + urllib.parse.urlencode(
        {"term": name, "media": "podcast", "entity": "podcast", "country": "it", "limit": 15})
    req = urllib.request.Request(url, headers={"User-Agent": "RadioTray (https://github.com/paselsoft/radiotray-mac)"})
    with urllib.request.urlopen(req, timeout=20) as r:
        results = json.loads(r.read().decode("utf-8")).get("results", [])
    for item in results:
        if normalized(item.get("collectionName")) == normalized(name) and normalized(item.get("artistName")) == normalized(publisher):
            big = item.get("artworkUrl600") or (item.get("artworkUrl100") or "").replace("100x100", "600x600")
            feed = item.get("feedUrl") or None
            return (big if big.startswith("https://") else None), feed
    return None, None


ITUNES = "{http://www.itunes.com/dtds/podcast-1.0.dtd}"


def episodes(feed, limit=5):
    """Le ultime puntate del feed RSS (solo quelle con un audio), dalla più recente."""
    req = urllib.request.Request(feed, headers={"User-Agent": "RadioTray (https://github.com/paselsoft/radiotray-mac)"})
    with urllib.request.urlopen(req, timeout=30) as r:
        root = ET.fromstring(r.read())
    out = []
    for item in root.iter("item"):
        enc = item.find("enclosure")
        url = (enc.get("url") if enc is not None else "") or ""
        kind = (enc.get("type") if enc is not None else "") or ""
        if not url.startswith("https://") or (kind and not kind.startswith("audio/")):
            continue
        date = None
        try:
            date = email.utils.parsedate_to_datetime(item.findtext("pubDate") or "").isoformat()
        except (TypeError, ValueError):
            pass
        img = item.find(ITUNES + "image")
        out.append({"title": re.sub(r"\s+", " ", item.findtext("title") or "").strip() or "Puntata", "date": date, "url": url,
                    "image": img.get("href") if img is not None and (img.get("href") or "").startswith("https://") else None})
    out.sort(key=lambda e: e["date"] or "", reverse=True)
    return out[:limit]


def main():
    path = sys.argv[1]
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    found = 0
    replay = {}
    for radio in data.get("radios", []):
        publisher = radio.get("podcasts")
        if not publisher:
            continue
        cache, eps = {}, {}
        for show in radio.get("shows", []):
            name = podcast_name(show)
            if not name:
                continue
            if name not in cache:
                try:
                    cache[name] = podcast(name, publisher)
                except Exception as e:  # noqa: BLE001 - senza copertina il sito funziona lo stesso
                    print("%s: %s" % (name, e))
                    cache[name] = (None, None)
                time.sleep(0.5)   # Apple limita le ricerche troppo fitte
                feed = cache[name][1]
                if feed and len(sys.argv) > 2:
                    try:
                        eps[name] = episodes(feed)
                    except Exception as e:  # noqa: BLE001
                        print("%s (puntate): %s" % (name, e))
            cover = cache[name][0]
            if cover and not show.get("cover"):
                show["cover"] = cover
                found += 1
            if eps.get(name):
                replay.setdefault(radio["name"], {})[show["name"]] = eps[name]
        print("%s: %d podcast su %d programmi, puntate per %d" % (radio["name"], sum(1 for v in cache.values() if v[0]), len(cache), len(eps)))
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False)
    print("copertine aggiunte: %d" % found)
    if len(sys.argv) > 2:
        import datetime
        with open(sys.argv[2], "w", encoding="utf-8") as f:
            json.dump({"generated": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%MZ"), "radios": replay},
                      f, ensure_ascii=False)


if __name__ == "__main__":
    main()
