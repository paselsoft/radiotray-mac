#!/bin/bash
# Prova del pacchetto appena installato, senza schermo né audio: l'app parte, risponde ai comandi, suona e si chiude pulita.
# Servono Xvfb e dbus.
set -uo pipefail
export HOME=$(mktemp -d) DISPLAY=:91 XDG_SESSION_TYPE=x11
export XDG_RUNTIME_DIR="$HOME/run" RADIOTRAY_MPV_OPTIONS="--ao=null ${RADIOTRAY_MPV_OPTIONS:-}" LANG=C.UTF-8
mkdir -m 700 "$XDG_RUNTIME_DIR"
errors=0
check() { if [ "$2" = "$3" ]; then echo "ok      $1"; else echo "ERRORE  $1: \"$2\" invece di \"$3\""; errors=$((errors + 1)); fi; }
has() { case "$2" in *"$3"*) echo "ok      $1";; *) echo "ERRORE  $1: \"$2\" senza \"$3\""; errors=$((errors + 1));; esac; }

Xvfb $DISPLAY -screen 0 800x600x24 >/dev/null 2>&1 & xvfb=$!
sleep 1
eval "$(dbus-launch --sh-syntax)"
mkdir -p "$HOME/.config/RadioTray"
# tre radio: basta che ne risponda una
cat > "$HOME/.config/RadioTray/bookmarks.json" <<'J'
[{"group": "Prove", "stations": [{"name": "Groove", "url": "https://ice1.somafm.com/groovesalad-128-mp3",
  "mirrors": ["https://stream.radioparadise.com/aac-128", "https://stream.srg-ssr.ch/m/rsj/mp3_128"]},
  {"name": "Rotta", "url": "https://paselsoft.github.io/non-esiste.mp3"}]}]
J
has "versione" "$(radiotray --version)" "RadioTray"
radiotray status >/dev/null 2>&1; check "comando ad app chiusa" "$?" "1"
radiotray > "$HOME/uscita.txt" 2>&1 & app=$!
for _ in $(seq 40); do radiotray status >/dev/null 2>&1 && break; sleep .5; done
has "stato iniziale" "$(radiotray status)" "Groove: spenta, volume 80%"
has "seconda copia" "$(radiotray)" "già in esecuzione"
radiotray play >/dev/null
for _ in $(seq 60); do case "$(radiotray status)" in *"in onda"*) break;; esac; sleep .5; done
has "suona" "$(radiotray status)" "in onda"
has "volume" "$(radiotray volume-up)" "volume 85%"
radiotray next >/dev/null
for _ in $(seq 60); do case "$(radiotray status)" in *"spenta"*) break;; esac; sleep .5; done
has "radio che non risponde" "$(radiotray status)" "Rotta: spenta"
radiotray previous >/dev/null; sleep 1
kill -TERM $app
for _ in $(seq 20); do kill -0 $app 2>/dev/null || break; sleep .25; done
kill -0 $app 2>/dev/null; check "si chiude" "$?" "1"
sleep .5; pgrep -x mpv >/dev/null; check "mpv non resta acceso" "$?" "1"
if [ -s "$HOME/uscita.txt" ]; then echo "--- messaggi"; cat "$HOME/uscita.txt"; fi
echo "--- registro"; cat "$HOME/.config/RadioTray/radiotray.log"
kill $xvfb "$DBUS_SESSION_BUS_PID" 2>/dev/null
[ $errors = 0 ] && echo "pacchetto: tutto bene" || { echo "$errors errori"; exit 1; }
