#!/usr/bin/env python3
"""In arrivo, per la pagina Oggi (https://paselsoft.github.io/radiotray-mac/oggi/).

  python3 sito/oggi/inarrivo.py _site/oggi/inarrivo.json [_site/serie/catalogo.json]

- la prima serata dei prossimi 7 giorni su Rai 1, Rai 2 e Rai 3, dalla guida TV ufficiale di RaiPlay
  (/palinsesto/app/<canale>/<gg-mm-aaaa>.json);
- le ultime notizie sulle fiction di TV Sorrisi e Canzoni (feed RSS della sezione fiction);
- con il catalogo delle serie: quando vanno in onda nella settimana le serie e i programmi del catalogo, a qualsiasi ora, e
  le notizie che li riguardano degli ultimi 90 giorni (Sorrisi, TVBlog, DavideMaggio). Quelle già pubblicate si conservano,
  perché i feed ne tengono poche. Valgono per tutte le serie: è la pagina a scegliere quelle seguite, che restano nel browser.
Scrive {"generated", "prime": [{"date", "hour", "channel", "name", "episode", "program", "typology", "minutes", "film",
"link", "image"}],
"news": [{"title", "link", "date"}],
"airings": [{"date", "hour", "channel", "id", "episode", "minutes"}], "about": [{"title", "link", "date", "source", "ids"}]}. Una fonte che non risponde non ferma l'altra.
"""
import datetime
import email.utils
import json
import re
import sys
import unicodedata
import urllib.request
import xml.etree.ElementTree as ET

RAI = "https://www.raiplay.it"
CHANNELS = ["rai-1", "rai-2", "rai-3"]
NEWS_FEED = "https://www.sorrisi.com/tv/fiction/feed/"
PUBLISHED = "https://paselsoft.github.io/radiotray-mac/oggi/inarrivo.json"
ABOUT_FEEDS = [("TV Sorrisi e Canzoni", "https://www.sorrisi.com/tv/%s/feed/?paged=%d" % (s, p)) for s in ("fiction", "programmi") for p in (1, 2, 3)] + [
    ("TV Sorrisi e Canzoni", "https://www.sorrisi.com/tv/feed/"),
    ("TVBlog", "https://www.tvblog.it/feed"),
    ("DavideMaggio.it", "https://www.davidemaggio.it/feed")]
ABOUT_DAYS = 90
NOT_NEWS = re.compile(r"\bascolti\b|\bshare\b|total audience|\bauditel\b", re.I)   # gli ascolti di ieri non sono novità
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


def prime_time(today, titles):
    """La prima serata e, per i titoli del catalogo, tutte le messe in onda."""
    out, airings = [], []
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
            for e in events:
                m = re.match(r"^/programmi/([^/]+)\.json$", (e.get("program") or {}).get("path_id") or "")
                if m and m.group(1) in titles and re.match(r"^\d\d:\d\d$", e.get("hour") or ""):
                    episode = re.sub(r"\s+", " ", e.get("episode_title") or "").strip()
                    if e.get("season") and e.get("episode") and len(str(e["season"])) < 3 and not episode.startswith("Puntata del"):
                        episode = "S%s E%s" % (e["season"], e["episode"]) + (", " + episode if episode else "")
                    airings.append({"date": day.isoformat(), "hour": e["hour"], "channel": e.get("channel") or ch, "id": m.group(1),
                                    "episode": episode, "minutes": duration(e)})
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
    return out, airings


def feed(url):
    root = ET.fromstring(get(url))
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
    return items


def words(text):
    text = "".join(c for c in unicodedata.normalize("NFD", text.lower()) if not unicodedata.combining(c))
    return " ".join(re.findall(r"[a-z0-9]+", text))


def about(headline, titles):
    """I titoli del catalogo di cui parla una notizia. Quelli lunghi basta che ci siano; quelli corti o fatti di parole comuni
    ("Libera", "Noi", "Il caso") devono essere tra virgolette o all'inizio, da soli o con il numero della stagione."""
    whole = " " + words(headline) + " "
    parts = re.findall("[\u201c\"]([^\u201c\u201d\"]+)[\u201d\"]", headline) + [headline]
    alone = {re.sub(r" \d+$", "", words(re.split(r"\s[\u2013-]\s|[,:!?|(]", p)[0])) for p in parts}
    out = []
    for tid, name in titles.items():
        if name and (name in alone or (len(name) >= 12 and name.count(" ") >= 2 and " " + name + " " in whole)):
            out.append(tid)
    return out


def about_news(titles, now):
    since = (now - datetime.timedelta(days=ABOUT_DAYS)).strftime("%Y-%m-%dT%H:%M:%SZ")
    found = {}
    try:
        for n in json.loads(get(PUBLISHED)).get("about") or []:
            found[n["link"]] = dict(n, ids=[])
    except Exception as ex:  # noqa: BLE001 - la prima volta non c'è ancora
        print("notizie già pubblicate: %s" % ex)
    for source, url in ABOUT_FEEDS:
        try:
            for n in feed(url):
                found[n["link"]] = dict(n, source=source)
        except Exception as ex:  # noqa: BLE001
            print("%s: %s" % (url, ex))
    out = []
    for n in found.values():
        ids = [] if NOT_NEWS.search(n["title"]) else about(n["title"], titles)
        if ids and n.get("date") and n["date"] >= since:
            out.append(dict(n, ids=ids))
    return sorted(out, key=lambda n: n["date"], reverse=True)[:300]


def main():
    dest = sys.argv[1]
    titles = {}
    if len(sys.argv) > 2:
        try:
            with open(sys.argv[2], encoding="utf-8") as f:
                titles = {tid: words(t["title"]) for tid, t in json.load(f)["titles"].items()}
        except Exception as ex:  # noqa: BLE001 - senza catalogo restano la prima serata e le notizie
            print("catalogo delle serie: %s" % ex)
    today = datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=1))).date()
    result = {"generated": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%MZ"), "prime": [], "news": [], "airings": [], "about": []}
    try:
        result["prime"], result["airings"] = prime_time(today, titles)
    except Exception as ex:  # noqa: BLE001
        print("guida TV: %s" % ex)
    try:
        result["news"] = feed(NEWS_FEED)[:8]
    except Exception as ex:  # noqa: BLE001
        print("notizie: %s" % ex)
    if titles:
        result["about"] = about_news(titles, datetime.datetime.now(datetime.timezone.utc))
    print("prima serata: %d, notizie: %d, messe in onda: %d, notizie sulle serie: %d"
          % tuple(len(result[k]) for k in ("prime", "news", "airings", "about")))
    with open(dest, "w", encoding="utf-8") as f:
        json.dump(result, f, ensure_ascii=False, separators=(",", ":"))


if __name__ == "__main__":
    main()
