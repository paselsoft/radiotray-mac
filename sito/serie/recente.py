#!/usr/bin/env python3
"""Esce con 0 se il catalogo (serie o film) è stato generato meno di 20 ore fa, altrimenti con 1.

  python3 sito/serie/recente.py _site/serie/catalogo.json

Lo usa il workflow del sito: il catalogo di RaiPlay si rilegge una volta al giorno, alla prima esecuzione oraria dopo
20 ore (GitHub a volte ritarda o salta le esecuzioni programmate, quindi un'ora fissa può saltare un giorno intero).
"""
import datetime
import json
import sys

try:
    with open(sys.argv[1], encoding="utf-8") as f:
        generated = json.load(f)["generated"]
    when = datetime.datetime.strptime(generated, "%Y-%m-%dT%H:%MZ").replace(tzinfo=datetime.timezone.utc)
except Exception:  # noqa: BLE001 - catalogo illeggibile: da rifare
    sys.exit(1)
age = datetime.datetime.now(datetime.timezone.utc) - when
sys.exit(0 if age < datetime.timedelta(hours=20) else 1)
