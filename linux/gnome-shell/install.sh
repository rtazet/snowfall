#!/bin/bash
# Install the Snowfall GNOME Shell extension for the current user.
set -e
cd "$(dirname "$0")"
UUID="snowfall@snowfall.local"
DEST="$HOME/.local/share/gnome-shell/extensions/$UUID"

mkdir -p "$DEST"
cp "$UUID"/metadata.json "$UUID"/extension.js "$UUID"/core.js "$UUID"/stylesheet.css "$DEST"/
echo "Installed to $DEST"

if gnome-extensions enable "$UUID" 2>/dev/null; then
    echo "Enabled. If the snow does not appear, log out and log in again (Wayland loads new extensions only at login)."
else
    echo "Log out and log in again (Wayland loads new extensions only at login), then run:"
    echo "  gnome-extensions enable $UUID"
fi
