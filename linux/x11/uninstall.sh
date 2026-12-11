#!/bin/bash
pkill -f "snowfall/snowfall.py" 2>/dev/null || true
rm -rf "$HOME/.local/share/snowfall" "$HOME/.local/bin/snowfall" \
       "$HOME/.local/share/applications/snowfall.desktop" "$HOME/.config/autostart/snowfall.desktop" \
       "$HOME/.config/snowfall"
echo "Removed."
