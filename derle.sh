#!/bin/bash
# Paketleri cikti/ klasörüne üretir (.NET 10 SDK; Windows paketleri için NSIS, .deb için dpkg-deb gerekir).
#   ./derle.sh                       testler ve dört paketin hepsi
#   ./derle.sh windows x64|arm64     yalnızca biri
#   ./derle.sh linux x64|arm64
set -e
cd "$(dirname "$0")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 AVALONIA_TELEMETRY_OPTOUT=1
surum=$(grep -oP '(?<=<Version>)[^<]+' src/Kada/Kada.csproj)
mkdir -p cikti
notlar() { cp -r LICENSE THIRD-PARTY-NOTICES.md lisanslar "$1/"; }

windows() {
  rm -rf cikti/uygulama cikti/mod
  dotnet publish src/Kada -c Release -r "win-$1" --self-contained true -p:SelfContained=true -o cikti/uygulama -p:DebugType=none -p:GenerateDocumentationFile=false
  if [ "$1" = x64 ]; then # Excalibur dizüstüler x64'tür.
    dotnet publish src/KadaMod -c Release -r win-x64 --self-contained true -p:SelfContained=true -o cikti/mod -p:DebugType=none
    cp -n cikti/mod/* cikti/uygulama/ 2>/dev/null || true
  fi
  rm -rf cikti/mod cikti/uygulama/*.xml cikti/uygulama/*.pdb cikti/uygulama/runtimes # WebView2Loader ana klasörde de var
  notlar cikti/uygulama
  # Kaldırıcı yalnızca kurulan dosyaları siler.
  (cd cikti/uygulama; find . -type f | sed 's|^\./||' | while read -r f; do echo "Delete \"\$INSTDIR\\${f//\//\\}\""; done; find . -mindepth 1 -type d | sort -r | sed 's|^\./||' | while read -r d; do echo "RMDir \"\$INSTDIR\\${d//\//\\}\""; done) > cikti/sil.nsh
  local arm=; [ "$1" = arm64 ] && arm=-DARM64
  makensis -V2 -INPUTCHARSET UTF8 -DSURUM="$surum" -DCIKTI="KADA-Windows-$1.exe" $arm installer/kada.nsi
}

linux() {
  local ad="KADA-Linux-$1" deb=amd64 p=cikti/deb
  [ "$1" = arm64 ] && deb=arm64
  rm -rf cikti/linux "$p" "cikti/$ad"
  dotnet publish src/Kada.Linux -c Release -r "linux-$1" --self-contained true -o cikti/linux -p:DebugType=none -p:GenerateDocumentationFile=false
  rm -f cikti/linux/*.xml cikti/linux/*.pdb
  notlar cikti/linux
  find cikti/linux -type f -exec chmod 644 {} +; chmod 755 cikti/linux/kada
  # Her dağıtım için: aç, ./kur.sh çalıştır (yönetici izni istemez).
  mkdir -p "cikti/$ad"; cp -r cikti/linux "cikti/$ad/uygulama"
  cp src/Kada.Linux/paket/{kur.sh,kaldir.sh,kada.desktop,kada.png} "cikti/$ad/"; chmod 755 "cikti/$ad"/*.sh
  tar -C cikti --owner=0 --group=0 --numeric-owner -czf "cikti/$ad.tar.gz" "$ad"
  # Debian, Ubuntu, Mint, Pop!_OS...
  mkdir -p "$p"/DEBIAN "$p"/usr/{bin,lib,share/applications,share/icons/hicolor/256x256/apps}
  cp -r cikti/linux "$p/usr/lib/kada"; ln -s ../lib/kada/kada "$p/usr/bin/kada"
  cp src/Kada.Linux/paket/kada.desktop "$p/usr/share/applications/"; cp src/Kada.Linux/paket/kada.png "$p/usr/share/icons/hicolor/256x256/apps/"
  sed "s/@SURUM@/$surum/; s/@MIMARI@/$deb/; s/@BOY@/$(du -sk "$p/usr" | cut -f1)/" src/Kada.Linux/paket/control > "$p/DEBIAN/control"
  find "$p" -type d -exec chmod 755 {} +
  dpkg-deb --root-owner-group -Zxz -b "$p" "cikti/$ad.deb"
  rm -rf "$p" cikti/linux "cikti/$ad"
}

case "${1:-hepsi}" in
  windows) windows "${2:-x64}" ;;
  linux) linux "${2:-x64}" ;;
  hepsi) dotnet test tests/Kada.Tests -v q; for m in x64 arm64; do windows $m; linux $m; done; rm -rf cikti/uygulama cikti/sil.nsh; (cd cikti; sha256sum KADA-* > SHA256SUMS) ;;
  *) echo "Bilinmeyen: $1"; exit 1 ;;
esac
