#!/bin/bash
# Install Snowfall (X11 version) for the current user: ~/.local/share/snowfall + launcher + menu entry.
set -e
cd "$(dirname "$0")"
DEST="$HOME/.local/share/snowfall"

if ! python3 -c "import gi; gi.require_version('Wnck','3.0'); gi.require_version('Gtk','3.0'); import cairo" 2>/dev/null; then
    echo "Missing dependencies. On Arch run:"
    echo "  sudo pacman -S --needed python-gobject gtk3 libwnck3 python-cairo python-xlib xapp"
    exit 1
fi

mkdir -p "$DEST" "$HOME/.local/bin" "$HOME/.local/share/applications"
cp snowfall.py snowfall_core.py weather.py snowfall.png "$DEST"/
chmod +x "$DEST/snowfall.py"
ln -sf "$DEST/snowfall.py" "$HOME/.local/bin/snowfall"
cat > "$HOME/.local/share/applications/snowfall.desktop" <<DESK
[Desktop Entry]
Type=Application
Name=Snowfall
Comment=Pre-New-Year snow over your windows
Exec=$DEST/snowfall.py
Icon=$DEST/snowfall.png
Categories=Utility;
DESK
echo "Installed. Run: snowfall   (or find 'Snowfall' in the application menu)"
echo "Autostart: tray icon menu -> Launch at login"
