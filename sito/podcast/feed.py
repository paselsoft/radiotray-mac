#!/usr/bin/env python3
"""Puntate dei podcast per il sito (https://paselsoft.github.io/radiotray-mac/podcast/).

  python3 sito/podcast/feed.py sito/podcast/podcast.json _site/podcast/episodi.json

Legge i feed RSS dei podcast dell'elenco (il browser non può leggerli tutti: molti server non lo permettono) e scrive
{"generated", "podcasts": [{"id", "title", "author", "image", "site", "description", "feed",
"episodes": [{"id", "title", "date", "duration", "url", "image", "link", "notes", "html"?}]}]} ("html": le note con i link), dalla puntata più recente.
Un feed che non risponde non ferma gli altri: quel podcast resta senza puntate nuove.
"""
import datetime
import email.utils
import hashlib
import html
from html.parser import HTMLParser
import json
import re
import sys
import urllib.parse
import urllib.request
import xml.etree.ElementTree as ET

ITUNES = "{http://www.itunes.com/dtds/podcast-1.0.dtd}"
CONTENT = "{http://purl.org/rss/1.0/modules/content/}"
MAX_EPISODES = 30
UA = "RadioTray-Podcast (https://github.com/paselsoft/radiotray-mac)"


def text(html_text, limit=None):
    """Testo semplice da una descrizione HTML: paragrafi e righe a capo, niente tag."""
    s = re.sub(r"(?i)<br\s*/?>|</p>|</li>|</h\d>|</div>|</tr>|</blockquote>|</?[uo]l[^>]*>", "\n", html_text or "")
    s = re.sub(r"(?i)<li[^>]*>", "• ", s)
    s = re.sub(r"<[^>]+>", "", s)
    s = html.unescape(s)
    s = re.sub(r"[ \t\r\f\v]+", " ", s)
    s = re.sub(r"\n\s*\n+", "\n\n", s).strip()
    if limit and len(s) > limit:
        s = s[:limit].rsplit(" ", 1)[0] + "…"
    return s


KEEP_TAGS = {"p", "br", "ul", "ol", "li", "b", "strong", "i", "em", "a", "h1", "h2", "h3", "h4", "h5", "h6", "blockquote"}
DROP_WITH_CONTENT = {"script", "style", "iframe", "object", "noscript", "svg", "template"}


def no_utm(url):
    """Toglie i parametri di tracciamento utm_… da un indirizzo."""
    parts = urllib.parse.urlsplit(url)
    if "utm_" not in parts.query:
        return url
    q = [kv for kv in parts.query.split("&") if not kv.lower().startswith("utm_")]
    return urllib.parse.urlunsplit(parts._replace(query="&".join(q)))


class _Clean(HTMLParser):
    """HTML ridotto all'osso: paragrafi, elenchi, grassetto, corsivo e link http(s)/mailto, senza altri attributi."""

    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.out, self.skip, self.open_a = [], 0, 0

    def handle_starttag(self, tag, attrs):
        if tag in DROP_WITH_CONTENT:
            self.skip += 1
        if self.skip or tag not in KEEP_TAGS:
            return
        if tag == "a":
            href = (dict(attrs).get("href") or "").strip()
            if not re.match(r"(?i)^(https?:|mailto:)", href):
                return
            href = no_utm(href)
            self.open_a += 1
            self.out.append('<a href="%s">' % html.escape(href, quote=True))
        else:
            self.out.append("<%s>" % tag)

    def handle_startendtag(self, tag, attrs):
        if tag == "br" and not self.skip:
            self.out.append("<br>")

    def handle_endtag(self, tag):
        if tag in DROP_WITH_CONTENT:
            self.skip = max(0, self.skip - 1)
            return
        if self.skip or tag not in KEEP_TAGS or tag == "br":
            return
        if tag == "a":
            if not self.open_a:
                return
            self.open_a -= 1
        self.out.append("</%s>" % tag)

    def handle_data(self, data):
        if not self.skip:
            self.out.append(html.escape(data, quote=False))


def rich(html_text, limit=12000):
    """Note in HTML semplice (con i link), solo se la descrizione ha dei tag; None altrimenti."""
    if not html_text or not re.search(r"<(a|p|br|li)\b", html_text, re.I):
        return None
    c = _Clean()
    try:
        c.feed(html_text)
        c.close()
    except Exception:  # noqa: BLE001 - HTML illeggibile: restano le note in testo semplice
        return None
    out = re.sub(r"\s+", " ", "".join(c.out)).strip()
    return out if len(out) <= limit else None


def duration(value):
    """"01:03:41", "63:41" o "3821" → secondi (0 se non si capisce)."""
    parts = (value or "").strip().split(":")
    total = 0
    try:
        for p in parts:
            total = total * 60 + float(p)
    except ValueError:
        return 0
    return int(total) if 0 < len(parts) <= 3 else 0


def https(url):
    """Solo indirizzi https (il sito è in https); quelli http si provano in https, come fanno i browser."""
    if url and url.startswith("http://"):
        url = "https://" + url[7:]
    return url if url and url.startswith("https://") else None


def podcast(entry):
    req = urllib.request.Request(entry["feed"], headers={"User-Agent": UA})
    with urllib.request.urlopen(req, timeout=30) as r:
        root = ET.fromstring(r.read())
    channel = root.find("channel")
    if channel is None:
        raise ValueError("non è un feed RSS")
    img = channel.find(ITUNES + "image")
    image = img.get("href") if img is not None else channel.findtext("image/url")
    out = {
        "id": hashlib.sha1(entry["feed"].encode()).hexdigest()[:10],
        "title": entry.get("title") or (channel.findtext("title") or "").strip(),
        "author": (channel.findtext(ITUNES + "author") or "").strip(),
        "image": https(image),
        "site": entry.get("site") or (channel.findtext("link") or "").strip(),
        "description": text(channel.findtext("description") or channel.findtext(ITUNES + "summary"), 600),
        "feed": entry["feed"],
        "episodes": [],
    }
    for item in channel.iter("item"):
        enc = item.find("enclosure")
        url = (enc.get("url") if enc is not None else "") or ""
        kind = (enc.get("type") if enc is not None else "") or ""
        if not url.startswith("http") or (kind and not kind.startswith("audio/")):
            continue
        date = None
        try:
            date = email.utils.parsedate_to_datetime(item.findtext("pubDate") or "").astimezone(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        except (TypeError, ValueError):
            pass
        guid = (item.findtext("guid") or url).strip()
        eimg = item.find(ITUNES + "image")
        notes = item.findtext(CONTENT + "encoded") or item.findtext("description") or item.findtext(ITUNES + "summary")
        out["episodes"].append({
            "id": hashlib.sha1(guid.encode()).hexdigest()[:12],
            "title": re.sub(r"\s+", " ", item.findtext("title") or "").strip() or "Puntata",
            "date": date,
            "duration": duration(item.findtext(ITUNES + "duration")),
            "url": url,
            "image": https(eimg.get("href")) if eimg is not None else None,
            "link": (item.findtext("link") or "").strip() or None,
            "notes": text(notes, 3000),
        })
        h = rich(notes)
        if h:
            out["episodes"][-1]["html"] = h
    out["episodes"].sort(key=lambda e: e["date"] or "", reverse=True)
    out["episodes"] = out["episodes"][:MAX_EPISODES]
    return out


def main():
    src, dest = sys.argv[1], sys.argv[2]
    with open(src, encoding="utf-8") as f:
        entries = json.load(f)["podcasts"]
    result = []
    for e in entries:
        try:
            p = podcast(e)
            print("%s: %d puntate" % (p["title"], len(p["episodes"])))
        except Exception as ex:  # noqa: BLE001 - un feed che non va non ferma gli altri
            print("%s: %s" % (e.get("title"), ex))
            p = {"id": hashlib.sha1(e["feed"].encode()).hexdigest()[:10], "title": e.get("title"), "author": "", "image": None,
                 "site": e.get("site", ""), "description": "", "feed": e["feed"], "episodes": [], "error": str(ex)[:200]}
        result.append(p)
    with open(dest, "w", encoding="utf-8") as f:
        json.dump({"generated": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%MZ"), "podcasts": result},
                  f, ensure_ascii=False)


if __name__ == "__main__":
    main()
