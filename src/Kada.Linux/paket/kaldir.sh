#!/bin/sh
# KADA'yı, ayarlarını ve kayıtlı API anahtarlarını siler. / Removes KADA, its settings and saved API keys.
veri="${XDG_DATA_HOME:-$HOME/.local/share}"; ayar="${XDG_CONFIG_HOME:-$HOME/.config}"
[ -x "$veri/kada/kada" ] && { "$veri/kada/kada" --kapat; sleep 1; }
rm -f "$HOME/.local/bin/kada" "$veri/applications/kada.desktop" "$veri/icons/hicolor/256x256/apps/kada.png" "$ayar/autostart/kada.desktop"
rm -rf "$veri/kada" "$ayar/Kada"
echo "KADA kaldırıldı. / KADA was removed."
