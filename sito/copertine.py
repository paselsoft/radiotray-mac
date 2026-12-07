#!/usr/bin/env python3
"""Foto dei programmi per il sito: ai programmi senza "cover" delle radio con l'editore su Apple Podcasts (campo
"podcasts", per ora Radio 24) mette la copertina del loro podcast, come fanno le app.

  python3 sito/copertine.py _site/palinsesti.json

Modifica il file in posto. Si accetta solo un podcast con lo stesso nome e lo stesso editore (a parte maiuscole,
accenti e punteggiatura), per non mostrare la copertina di un altro programma. Se Apple non risponde il file resta com'è.
"""
import json
import sys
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


def artwork(name, publisher):
    url = "https://itunes.apple.com/search?" + urllib.parse.urlencode(
        {"term": name, "media": "podcast", "entity": "podcast", "country": "it", "limit": 15})
    req = urllib.request.Request(url, headers={"User-Agent": "RadioTray (https://github.com/paselsoft/radiotray-mac)"})
    with urllib.request.urlopen(req, timeout=20) as r:
        results = json.loads(r.read().decode("utf-8")).get("results", [])
    for item in results:
        if normalized(item.get("collectionName")) == normalized(name) and normalized(item.get("artistName")) == normalized(publisher):
            big = item.get("artworkUrl600") or (item.get("artworkUrl100") or "").replace("100x100", "600x600")
            if big.startswith("https://"):
                return big
    return None


def main():
    path = sys.argv[1]
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    found = 0
    for radio in data.get("radios", []):
        publisher = radio.get("podcasts")
        if not publisher:
            continue
        cache = {}
        for show in radio.get("shows", []):
            if show.get("cover"):
                continue
            name = podcast_name(show)
            if not name:
                continue
            if name not in cache:
                try:
                    cache[name] = artwork(name, publisher)
                except Exception as e:  # noqa: BLE001 - senza copertina il sito funziona lo stesso
                    print("%s: %s" % (name, e))
                    cache[name] = None
                time.sleep(0.5)   # Apple limita le ricerche troppo fitte
            if cache[name]:
                show["cover"] = cache[name]
                found += 1
        print("%s: %d copertine su %d programmi" % (radio["name"], sum(1 for v in cache.values() if v), len(cache)))
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False)
    print("copertine aggiunte: %d" % found)


if __name__ == "__main__":
    main()
