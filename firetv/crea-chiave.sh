#!/bin/sh
# Crea la chiave di firma dell'app per Fire TV, fuori dal repository. Si fa una volta sola, sul proprio computer.
set -eu
dir="$HOME/.radiotray-firetv"; chiave="$dir/firetv.jks"
[ -e "$chiave" ] && { echo "La chiave c'è già: $chiave"; exit 1; }
umask 077
mkdir -p "$dir"
FIRETV_PASSWORD=$(openssl rand -hex 24); export FIRETV_PASSWORD
java_home=${JAVA_HOME:-$(/usr/libexec/java_home -v 17)}
"$java_home/bin/keytool" -genkeypair -keystore "$chiave" -alias radiotray -keyalg RSA -keysize 3072 -validity 20000 \
  -dname "CN=RadioTray Fire TV" -storepass:env FIRETV_PASSWORD
printf '%s' "$FIRETV_PASSWORD" > "$dir/password.txt"
echo "Chiave e password create in $dir: fanne una copia in un posto sicuro."
