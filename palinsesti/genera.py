#!/usr/bin/env python3
"""Palinsesti già pronti di RadioTray.

Ogni radio ha il suo file in questa cartella (radio24.json, radio-105.json…). Questo programma:
  - controlla i file (orari validi, giorni, nessuna sovrapposizione nello stesso giorno, foto in https);
  - scrive per ogni radio la tabella leggibile <nome>.md;
  - scrive il file unico ../resources/palinsesti.json, che va dentro l'app e che l'app scarica da GitHub
    una volta al giorno per avere i palinsesti aggiornati senza una nuova versione.

  python3 palinsesti/genera.py          rigenera i file
  python3 palinsesti/genera.py --check  controlla soltanto (errore se qualcosa non va o non è aggiornato)
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "resources", "palinsesti.json")
PROVINCES = {"RM": "Roma", "SI": "Siena"}
DAYS = ["Lunedì", "Martedì", "Mercoledì", "Giovedì", "Venerdì", "Sabato", "Domenica"]
NOTE = ("Palinsesti delle radio che non mandano né titoli né nome del programma. File generato da palinsesti/genera.py "
        "con i file della cartella palinsesti/ (uno per radio): si modificano quelli. Ogni radio si riconosce da una parte "
        "dell'indirizzo dello stream (match). days: lunedì = 1, martedì = 2, mercoledì = 4, giovedì = 8, venerdì = 16, "
        "sabato = 32, domenica = 64 (lun-ven = 31, tutti i giorni = 127). slots: \"HH:MM-HH:MM\", più fasce separate da "
        "virgole; una fascia che passa la mezzanotte vale anche nelle prime ore del giorno dopo. podcasts (facoltativo): "
        "nome dell'editore su Apple Podcasts, per le copertine dei programmi; podcast (facoltativo, per programma): nome "
        "del podcast se diverso dal programma, \"-\" se non c'è. cover (facoltativo, per programma): indirizzo della foto "
        "del programma, al posto della copertina del podcast. fm (facoltativo): frequenze FM per provincia (\"RM\") e per "
        "città (\"RM-città\"), la prima è la principale.")


def minutes(text):
    h, m = text.strip().replace(".", ":").split(":")
    h, m = int(h), int(m)
    if not (0 <= h <= 24 and 0 <= m < 60) or (h == 24 and m):
        raise ValueError(text)
    return h * 60 + m


def slots(text):
    out = []
    for part in text.split(","):
        part = part.strip()
        if not part:
            continue
        a, b = part.replace("–", "-").split("-")
        a, b = minutes(a), minutes(b)
        if a == b or a >= 1440:
            raise ValueError(part)
        out.append((a, b))
    if not out:
        raise ValueError("nessuna fascia")
    return out


def hhmm(m):
    return "%02d:%02d" % (m // 60, m % 60)


def intervals(show):
    """(giorno 0-6, inizio, fine) in minuti; una fascia che passa la mezzanotte continua il giorno dopo."""
    for day in range(7):
        if not show["days"] & (1 << day):
            continue
        for a, b in slots(show["slots"]):
            if b > a:
                yield day, a, b
            else:
                yield day, a, 1440
                yield (day + 1) % 7, 0, b


def check(radio, path):
    errors = []
    for key in ("name", "match", "shows"):
        if key not in radio:
            errors.append("manca \"%s\"" % key)
    if errors:
        return errors
    if not all(isinstance(m, str) and len(m.rstrip("$")) >= 4 and m == m.lower() for m in radio["match"]):
        errors.append("match: ognuno almeno 4 caratteri, minuscolo (con $ alla fine: l'indirizzo finisce cosi)")
    if "stream" in radio and not str(radio["stream"]).startswith("https://"):
        errors.append("stream: la diretta deve essere https (il sito non può riprodurre http)")
    for place, freqs in radio.get("fm", {}).items():
        import re
        if not re.fullmatch(r"[A-Z]{2}(-città)?", place):
            errors.append("fm: luogo non valido %s (sigla della provincia, per esempio RM, oppure RM-città)" % place)
        for f in freqs:
            try:
                if not 87.5 <= float(f) <= 108.0:
                    raise ValueError
            except ValueError:
                errors.append("fm %s: frequenza non valida %s" % (place, f))
    busy = {}
    for show in radio["shows"]:
        name = show.get("name", "")
        if not name:
            errors.append("programma senza nome")
            continue
        if not isinstance(show.get("days"), int) or not 0 < show["days"] < 128:
            errors.append("%s: days non valido" % name)
            continue
        try:
            parts = list(intervals(show))
        except ValueError as e:
            errors.append("%s: fascia non valida (%s)" % (name, e))
            continue
        cover = show.get("cover")
        if cover is not None and not cover.startswith("https://"):
            errors.append("%s: cover deve cominciare con https://" % name)
        for day, a, b in parts:
            for (a2, b2, other) in busy.get(day, []):
                if a < b2 and a2 < b:
                    errors.append("%s: %s %s-%s si sovrappone a %s" % (name, DAYS[day], hhmm(a), hhmm(b), other))
            busy.setdefault(day, []).append((a, b, name))
    return errors


def table(radio):
    lines = ["# Palinsesto di %s" % radio["name"], ""]
    if radio.get("source"):
        lines.append("Fonte: [%s](%s)" % (radio["source"], radio["source"]) + (" · aggiornato: %s" % radio["updated"] if radio.get("updated") else ""))
        lines.append("")
    if radio.get("note"):
        lines += [radio["note"], ""]
    lines += ["Si riconosce dall'indirizzo dello stream che contiene: " + ", ".join("`%s`" % m for m in radio["match"]), "",
              "File generato da `genera.py`: si modifica `%s`." % radio["_file"], ""]
    if radio.get("fm"):
        lines += ["## Frequenze FM", "", "| Dove | MHz |", "|---|---|"]
        for place in sorted(radio["fm"]):
            where = ("Provincia di %s" if not place.endswith("-città") else "%s (città)") % PROVINCES.get(place[:2], place[:2])
            lines.append("| %s | %s |" % (where, ", ".join(radio["fm"][place])))
        lines.append("")
        if radio.get("fm_source"):
            lines += ["Fonte delle frequenze: " + radio["fm_source"] + (" — " + radio["fm_note"] if radio.get("fm_note") else ""), ""]
    if not radio["shows"]:
        return "\n".join(lines)
    for day in range(7):
        rows = []
        for show in radio["shows"]:
            for d, a, b in intervals(show):
                if d == day:
                    rows.append((a, b, show))
        rows.sort(key=lambda r: r[0])
        lines += ["## " + DAYS[day], "", "| Orario | Programma | Conduttori |", "|---|---|---|"]
        if not rows:
            lines.append("| | (nessun programma) | |")
        for a, b, show in rows:
            lines.append("| %s–%s | %s | %s |" % (hhmm(a), hhmm(b), show["name"].replace("|", "/"), show.get("host", "").replace("|", "/")))
        lines.append("")
    return "\n".join(lines)


def main():
    only_check = "--check" in sys.argv
    files = sorted(f for f in os.listdir(HERE) if f.endswith(".json"))
    radios, problems, outputs = [], [], {}
    for f in files:
        with open(os.path.join(HERE, f), encoding="utf-8") as h:
            radio = json.load(h)
        for e in check(radio, f):
            problems.append("%s: %s" % (f, e))
        radio["_file"] = f
        radios.append(radio)
    if problems:
        print("\n".join(problems))
        sys.exit(1)
    radios.sort(key=lambda r: (r.get("order", 99), r["name"]))
    for r in radios:
        outputs[os.path.join(HERE, r["_file"][:-5] + ".md")] = table(r) + "\n"
    clean = [{k: v for k, v in r.items() if not k.startswith("_") and k != "order"} for r in radios]
    outputs[OUT] = json.dumps({"version": 1, "note": NOTE, "radios": clean}, ensure_ascii=False, indent=3) + "\n"
    stale = []
    for path, text in outputs.items():
        old = open(path, encoding="utf-8").read() if os.path.exists(path) else None
        if old != text:
            stale.append(os.path.relpath(path, os.path.join(HERE, "..")))
            if not only_check:
                with open(path, "w", encoding="utf-8") as h:
                    h.write(text)
    if only_check and stale:
        print("Da rigenerare con python3 palinsesti/genera.py: " + ", ".join(stale))
        sys.exit(1)
    print("%d radio, %d programmi%s" % (len(radios), sum(len(r["shows"]) for r in radios),
                                        "" if only_check else (" — aggiornati: " + ", ".join(stale) if stale else " — niente da cambiare")))


if __name__ == "__main__":
    main()
