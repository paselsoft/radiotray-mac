#!/bin/bash
# Compila l'app e prepara in build/linux: la cartella da installare (radice/), il pacchetto .deb e i file per makepkg.
#   linux/pacchetti/crea.sh
set -euo pipefail
cd "$(dirname "$0")/../.."
out=build/linux
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' linux/RadioTray/RadioTray.csproj)
rm -rf "$out"; mkdir -p "$out"
root="$out/radice"
dotnet publish linux/RadioTray/RadioTray.csproj -c Release -o "$root/usr/lib/radiotray" --nologo -v quiet
rm -f "$root"/usr/lib/radiotray/*.pdb "$root/usr/lib/radiotray/createdump"
find "$root/usr/lib/radiotray" -type f -exec chmod 644 {} +
chmod 755 "$root/usr/lib/radiotray/radiotray"
mkdir -p "$root/usr/bin"
ln -s ../lib/radiotray/radiotray "$root/usr/bin/radiotray"
install -Dm644 linux/pacchetti/radiotray.desktop "$root/usr/share/applications/radiotray.desktop"
install -Dm644 linux/RadioTray/radiotray.png "$root/usr/share/icons/hicolor/256x256/apps/radiotray.png"
install -Dm644 linux/LEGGIMI.md "$root/usr/share/doc/radiotray-paselsoft/LEGGIMI.md"
install -Dm644 linux/RadioTray/Caratteri/OFL.txt "$root/usr/share/doc/radiotray-paselsoft/Barlow-Condensed-OFL.txt"
echo "$version" > "$out/versione"

# Arch: makepkg impacchetta la cartella già pronta
tar -C "$root" -czf "$out/radice.tar.gz" usr
sed "s/@VERSIONE@/$version/" linux/pacchetti/PKGBUILD > "$out/PKGBUILD"

# Debian, Ubuntu, Mint
deb="$out/deb"
mkdir -p "$deb/DEBIAN"
cp -a "$root/usr" "$deb/"
sed -e "s/@VERSIONE@/$version/" -e "s/@DIMENSIONE@/$(du -sk "$root" | cut -f1)/" linux/pacchetti/control > "$deb/DEBIAN/control"
dpkg-deb --root-owner-group -Zxz --build "$deb" "$out/radiotray-paselsoft_${version}_amd64.deb"
rm -rf "$deb"
