#!/usr/bin/env python3
"""Controllo automatico dei palinsesti: rilegge i siti delle radio e segnala quello che è cambiato.

  python3 palinsesti/controlla.py impronte-precedenti.json impronte-nuove.json rapporto.md

Per ogni radio con un palinsesto in questa cartella:
- scarica la pagina del palinsesto (tutti i giorni della settimana quando il sito ha una pagina per giorno);
- cerca i nomi dei programmi del file .json: quelli che da questa settimana non compaiono più sul sito sono forse stati
  tolti o rinominati;
- tiene l'"impronta" del palinsesto del sito (le righe con un orario, senza date e scritte che cambiano ogni giorno) e la
  confronta con quella della settimana prima: se è cambiata, il rapporto mostra le righe tolte e aggiunte.
Le pagine che si caricano solo nel browser (meno di metà dei programmi nel testo) non si possono controllare così: per
quelle si segnala solo se smettono di rispondere. Il rapporto (in Markdown) è vuoto se non è cambiato niente.
Non modifica i palinsesti: li aggiorna una persona.
"""
import difflib
import glob
import html
import json
import os
import re
import sys
import time
import unicodedata
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
UA = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120 Safari/537.36"
DAYS = ["lunedi", "martedi", "mercoledi", "giovedi", "venerdi", "sabato", "domenica"]
# siti con una pagina per giorno anche se la fonte indica la pagina generale
PER_DAY = {"https://www.m2o.it/palinsesto/": "https://www.m2o.it/palinsesto/{day}/"}


def get(url):
    req = urllib.request.Request(url, headers={"User-Agent": UA, "Accept-Language": "it-IT,it;q=0.9"})
    with urllib.request.urlopen(req, timeout=30) as r:
        return r.read().decode("utf-8", "replace")


def fold(text):
    t = unicodedata.normalize("NFD", text or "")
    t = "".join(c for c in t if not unicodedata.combining(c)).lower()
    return re.sub(r"[^a-z0-9]+", " ", t).strip()


def page_text(raw):
    """Il testo della pagina, una riga per blocco, senza script, stili e marcature."""
    raw = re.sub(r"(?is)<(script|style|noscript|svg)\b.*?</\1>", " ", raw)
    raw = re.sub(r"(?i)<br\s*/?>|</(p|div|li|h\d|tr|td|span|a|article|section|time)>", "\n", raw)
    text = html.unescape(re.sub(r"<[^>]+>", " ", raw))
    return [re.sub(r"\s+", " ", line).strip() for line in text.split("\n") if line.strip()]


def pages_of(source):
    if source in PER_DAY:
        return [PER_DAY[source].format(day=d) for d in DAYS]
    if "/lunedi/" in source:
        return [source.replace("/lunedi/", "/%s/" % d) for d in DAYS]
    return [source]


TIME = re.compile(r"\b([01]?\d|2[0-4])[:.][0-5]\d\b")
NOISE = re.compile(r"\b\d{1,2}/\d{1,2}(/\d{2,4})?\b|\b\d{4}-\d{2}-\d{2}\b|in onda|adesso|ora in diretta|live now", re.I)


def fingerprint(lines):
    """Le righe del palinsesto: quelle con un orario e la riga successiva (di solito il nome del programma)."""
    out = []
    for i, line in enumerate(lines):
        if TIME.search(line) and len(line) < 200:
            pair = line if len(line) > 12 else line + " " + (lines[i + 1] if i + 1 < len(lines) else "")
            pair = NOISE.sub("", pair).strip()
            if pair and pair not in out:
                out.append(pair)
    return out


def check(radio):
    texts, errors = [], []
    for url in pages_of(radio["source"]):
        try:
            texts.append(page_text(get(url)))
        except Exception as ex:  # noqa: BLE001 - una pagina che non risponde finisce nel rapporto
            errors.append("%s: %s" % (url, ex))
        time.sleep(1)
    lines = [l for t in texts for l in t]
    hay = " " + fold(" ".join(lines)) + " "
    missing = sorted({s["name"] for s in radio.get("shows") or [] if " " + fold(s["name"]) + " " not in hay}) if lines else []
    return {"lines": fingerprint(lines), "missing": missing, "errors": errors, "readable": bool(lines)}


def main():
    prev_path, new_path, report_path = sys.argv[1:4]
    try:
        with open(prev_path, encoding="utf-8") as f:
            prev = json.load(f)
    except Exception:  # noqa: BLE001 - prima volta: nessun confronto
        prev = {}
    now, report = {}, []
    for path in sorted(glob.glob(os.path.join(HERE, "*.json"))):
        with open(path, encoding="utf-8") as f:
            radio = json.load(f)
        if not radio.get("shows") or not str(radio.get("source", "")).startswith("http"):
            continue
        name, file = radio["name"], os.path.basename(path)
        r = check(radio)
        # pagina leggibile: almeno metà dei programmi del file si trova nel testo (altrimenti il sito si carica solo nel
        # browser e i nomi mancanti non vogliono dire niente)
        readable = r["readable"] and len(r["missing"]) * 2 < len(radio["shows"])
        now[file] = {"lines": r["lines"], "missing": r["missing"], "readable": readable}
        old = prev.get(file) or {}
        notes = []
        if r["errors"] and not r["readable"]:
            notes.append("- il sito non risponde: " + "; ".join(r["errors"][:2]))
        elif old.get("readable") and not readable:
            notes.append("- la pagina non si legge più come prima: forse il sito è cambiato")
        if readable:
            fresh = [m for m in r["missing"] if m not in (old.get("missing") or [])] if old else r["missing"]
            if fresh and old:
                notes.append("- programmi del file che non compaiono più sul sito: " + ", ".join(fresh))
            old_lines = old.get("lines")
            if old_lines and r["lines"] and old_lines != r["lines"]:
                diff = [d for d in difflib.unified_diff(old_lines, r["lines"], lineterm="", n=0) if d[:1] in "+-" and d[:3] not in ("---", "+++")]
                if diff:
                    notes.append("- il palinsesto del sito è cambiato (%d righe):\n\n```diff\n%s\n```" % (len(diff), "\n".join(diff[:40])
                                 + ("\n… altre %d righe" % (len(diff) - 40) if len(diff) > 40 else "")))
        if notes:
            report.append("### %s (`%s`)\n\nFonte: %s\n\n%s\n" % (name, file, radio["source"], "\n".join(notes)))
        print("%s: %s, %d righe, %d programmi non trovati%s" % (name, "leggibile" if readable else "NON leggibile", len(r["lines"]),
                                                                 len(r["missing"]), ", errori" if r["errors"] else ""))
    with open(new_path, "w", encoding="utf-8") as f:
        json.dump(now, f, ensure_ascii=False, indent=1)
    with open(report_path, "w", encoding="utf-8") as f:
        if report:
            f.write("Il controllo settimanale ha trovato differenze fra i siti delle radio e i palinsesti di RadioTray.\n"
                    "Basta chiedere a Claude di aggiornare i palinsesti indicati (i file `.json` in `palinsesti/`).\n\n"
                    + "\n".join(report))


if __name__ == "__main__":
    main()
