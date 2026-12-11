#!/bin/bash
# Remove the Snowfall GNOME Shell extension.
UUID="snowfall@snowfall.local"
gnome-extensions disable "$UUID" 2>/dev/null || true
rm -rf "$HOME/.local/share/gnome-shell/extensions/$UUID" "$HOME/.config/snowfall-gnome.json"
echo "Removed."
