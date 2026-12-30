#!/bin/sh
# KADA'yı yalnızca bu kullanıcı için kurar; yönetici izni gerekmez. / Installs KADA for this user only, no root needed.
set -e
cd "$(dirname "$0")"
veri="${XDG_DATA_HOME:-$HOME/.local/share}"; hedef="$veri/kada"; bin="$HOME/.local/bin"
[ -x "$hedef/kada" ] && { "$hedef/kada" --kapat || true; sleep 1; }
mkdir -p "$veri/applications" "$veri/icons/hicolor/256x256/apps" "$bin"
rm -rf "$hedef"
cp -r uygulama "$hedef"
cp kaldir.sh "$hedef/kaldir.sh"
cp kada.png "$veri/icons/hicolor/256x256/apps/kada.png"
sed "s|^Exec=kada|Exec=\"$hedef/kada\"|" kada.desktop > "$veri/applications/kada.desktop"
ln -sf "$hedef/kada" "$bin/kada"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$veri/applications" >/dev/null 2>&1 || true
command -v pactl >/dev/null 2>&1 || echo "Ses ayarı için 'pulseaudio-utils' paketi gerekir. / Volume control needs the 'pulseaudio-utils' package."
echo "Kuruldu. Uygulama menüsünden KADA'yı aç. / Installed. Open KADA from your app menu."
echo "Kaldırmak için / To remove: $hedef/kaldir.sh"
