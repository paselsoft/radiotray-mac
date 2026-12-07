#!/usr/bin/env python3
"""Palinsesto di oggi e dei prossimi giorni delle radio Rai, per il sito (il browser non può leggerlo da RaiPlay Sound).

  python3 sito/rai.py _site/rai.json

Scrive {"generated": "...", "radios": [{"name": "Rai Radio 1", "days": {"2026-12-07": [{"start": "06:00", "end": "07:00",
"name": "...", "host": "...", "cover": "https://..."}]}}]} con gli orari in ora italiana, come li dà RaiPlay Sound.
Se RaiPlay Sound non risponde scrive comunque il file (senza quel giorno): il sito mostra le altre radio.
"""
import datetime
import json
import re
import sys
import urllib.request

CHANNELS = [("Rai Radio 1", "rai-radio-1"), ("Rai Radio 2", "rai-radio-2"), ("Rai Radio 3", "rai-radio-3")]
DAYS = 7


def get(url):
    req = urllib.request.Request(url, headers={"User-Agent": "RadioTray (https://github.com/paselsoft/radiotray-mac)"})
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.loads(r.read().decode("utf-8"))


def image(e):
    img = (e.get("images") or {}).get("square") or e.get("image") or ""
    if img.startswith("/dl/"):
        return "https://www.raiplaysound.it/cropgd/600x600" + img   # JPEG: resizegd dà AVIF, che alcuni browser bloccano
    if img.startswith("/"):
        return "https://www.raiplaysound.it" + img
    return img if img.startswith("http") else None


def host(e):
    # "Con Jodie Alivernini e Barbara Venditti. Regia di …" → "Jodie Alivernini e Barbara Venditti"
    m = re.match(r"\s*(?:Con|con|Conduce|Conducono)\s+([^.]{3,120})\.", e.get("description") or "")
    return m.group(1).strip() if m else ""


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "rai.json"
    now = datetime.datetime.now(datetime.timezone.utc)
    today = now + datetime.timedelta(hours=1)   # basta per scegliere il giorno italiano
    radios = []
    for name, channel in CHANNELS:
        days = {}
        for k in range(-1, DAYS):
            d = (today + datetime.timedelta(days=k)).date()
            try:
                data = get("https://www.raiplaysound.it/palinsesto/app/%s/%s.json" % (channel, d.strftime("%d-%m-%Y")))
            except Exception as e:   # noqa: BLE001 - un giorno che manca non ferma il sito
                print("%s %s: %s" % (name, d, e))
                continue
            shows = []
            for e in data.get("events", []):
                interval = e.get("time_interval") or ""
                m = re.match(r"(\d\d:\d\d)\s*-\s*(\d\d:\d\d)", interval)
                title = (e.get("title") or e.get("name") or "").strip()
                if not m or not title:
                    continue
                shows.append({"start": m.group(1), "end": m.group(2), "name": title, "host": host(e), "cover": image(e)})
            days[d.isoformat()] = shows
        radios.append({"name": name, "days": days})
        print("%s: %d giorni" % (name, len(days)))
    with open(out, "w", encoding="utf-8") as f:
        json.dump({"generated": now.strftime("%Y-%m-%dT%H:%MZ"), "radios": radios}, f, ensure_ascii=False)


if __name__ == "__main__":
    main()
