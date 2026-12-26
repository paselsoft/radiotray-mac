#!/usr/bin/env python3
"""In arrivo, per la pagina Oggi (https://paselsoft.github.io/radiotray-mac/oggi/).

  python3 sito/oggi/inarrivo.py _site/oggi/inarrivo.json

- la prima serata dei prossimi 7 giorni su Rai 1, Rai 2 e Rai 3, dalla guida TV ufficiale di RaiPlay
  (/palinsesto/app/<canale>/<gg-mm-aaaa>.json);
- le ultime notizie sulle fiction di TV Sorrisi e Canzoni (feed RSS della sezione fiction).
Scrive {"generated", "prime": [{"date", "hour", "channel", "name", "episode", "program", "typology", "minutes", "film",
"link", "image"}],
"news": [{"title", "link", "date"}]}. Una fonte che non risponde non ferma l'altra.
"""
import datetime
import email.utils
import json
import re
import sys
import urllib.request
import xml.etree.ElementTree as ET

RAI = "https://www.raiplay.it"
CHANNELS = ["rai-1", "rai-2", "rai-3"]
NEWS_FEED = "https://www.sorrisi.com/tv/fiction/feed/"
UA = "RadioTray-Oggi (https://github.com/paselsoft/radiotray-mac)"
SKIP = re.compile(r"^(tg\d?|telegiornale|tg1|tg2|tg3|meteo|rai news|che tempo fa)\b", re.I)


def get(url):
    req = urllib.request.Request(url, headers={"User-Agent": UA})
    with urllib.request.urlopen(req, timeout=30) as r:
        return r.read()


def duration(e):
    m = re.match(r"\d+", e.get("duration_in_minutes") or "")
    return int(m.group()) if m else 0


def is_film(e, name, typology, prog, minutes):
    """La guida non dice quali sono film: lo è un evento lungo (almeno 75 minuti) senza tipologia, senza scheda del
    programma e senza episodio o puntata (così restano fuori concerti, dirette e programmi a puntate)."""
    return (minutes >= 75 and not typology and not prog.get("path_id") and not (e.get("episode_title") or "").strip()
            and not e.get("season") and not re.search(r"puntata|\d{2}/\d{2}/\d{4}|live", name, re.I))


def prime_time(today):
    out = []
    for k in range(7):
        day = today + datetime.timedelta(days=k)
        for ch in CHANNELS:
            try:
                data = json.loads(get("%s/palinsesto/app/%s/%s.json" % (RAI, ch, day.strftime("%d-%m-%Y"))))
            except Exception as ex:  # noqa: BLE001 - un giorno o un canale che non risponde non ferma gli altri
                print("%s %s: %s" % (ch, day, ex))
                continue
            # la prima serata: il primo programma di almeno 45 minuti che comincia tra le 21:00 e le 21:59 (dopo quiz,
            # telegiornali, cartoni e strisce); se non ce n'è nessuno, il primo e basta
            events = data.get("events") or []
            for e in [x for x in events if duration(x) >= 45] + events:
                hour = e.get("hour") or ""
                name = (e.get("name") or "").strip()
                if not ("21:00" <= hour <= "21:59") or not name or SKIP.match(name):
                    continue
                prog = e.get("program") or {}
                m = re.match(r"^/programmi/([^/]+)\.json$", prog.get("path_id") or "")
                link = e.get("weblink") or e.get("event_weblink") or prog.get("weblink") or ""
                image = e.get("image") or ""
                typology = (e.get("dfp") or {}).get("escaped_typology_name") or ""
                minutes = duration(e)
                out.append({
                    "date": day.isoformat(), "hour": hour, "channel": e.get("channel") or ch,
                    "name": re.sub(r"\s+", " ", prog.get("name") or name).strip(),
                    "episode": re.sub(r"\s+", " ", e.get("episode_title") or "").strip(),
                    "season": e.get("season") or "", "number": e.get("episode") or "",
                    "program": m.group(1) if m else None,
                    "typology": typology,
                    "minutes": minutes,
                    "film": is_film(e, name, typology, prog, minutes),
                    "link": RAI + link if link.startswith("/") else None,
                    "image": image if image.startswith("/dl/") else None,
                })
                break
    return out


def news():
    root = ET.fromstring(get(NEWS_FEED))
    items = []
    for it in root.iter("item"):
        title = re.sub(r"\s+", " ", it.findtext("title") or "").strip()
        link = (it.findtext("link") or "").strip()
        if not title or not link.startswith("https://"):
            continue
        date = None
        try:
            date = email.utils.parsedate_to_datetime(it.findtext("pubDate") or "").astimezone(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        except (TypeError, ValueError):
            pass
        items.append({"title": title, "link": link, "date": date})
    return items[:8]


def main():
    dest = sys.argv[1]
    today = datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=1))).date()
    result = {"generated": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%MZ"), "prime": [], "news": []}
    try:
        result["prime"] = prime_time(today)
    except Exception as ex:  # noqa: BLE001
        print("guida TV: %s" % ex)
    try:
        result["news"] = news()
    except Exception as ex:  # noqa: BLE001
        print("notizie: %s" % ex)
    print("prima serata: %d, notizie: %d" % (len(result["prime"]), len(result["news"])))
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(result, f, ensure_ascii=False, separators=(",", ":"))


if __name__ == "__main__":
    main()
