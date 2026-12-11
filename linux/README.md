# Snowfall for Linux

[Русская версия: README-RU.md](README-RU.md)

The same pre-New-Year snow as the macOS app: it falls over all windows, settles in drifts on the top
edges of open windows and slides off down onto the windows below. Two variants, depending on your session:

| Variant | For | Folder |
|---|---|---|
| **X11 app** (Python + GTK) | Arch Linux with Cinnamon on X11 (and other X11 desktops with a compositor: MATE, XFCE, KDE/X11) | [`x11/`](x11/) |
| **GNOME Shell extension** | GNOME on Wayland or X11 (e.g. Oracle Linux 10, GNOME 45–49) | [`gnome-shell/`](gnome-shell/) |

On Wayland a normal application cannot see where other windows are, which is why GNOME needs an extension.

## Features (both variants)

- Falling flakes with depth, sway and gusts of wind; click-through — the snow never blocks the mouse.
- Drifts on the top edge of each open window; only the visible part of an edge collects snow
  (windows in front hide the edges behind them). Fullscreen windows are skipped.
- Drifts grow up to ~13 px, then a section avalanches: lumps fall and land on lower windows; snow also trickles off window sides.
- Dragging a window shakes its snow off.
- Tray / top-bar icon menu: countdown to New Year (days, hours, minutes), intensity
  (light / normal / heavy / blizzard), drifts on/off, shake snow off, pause, language
  (English by default; Russian, Belarusian, Ukrainian).

## X11 app (Arch + Cinnamon)

```bash
sudo pacman -S --needed python-gobject gtk3 libwnck3 python-cairo python-xlib xapp
./x11/install.sh
snowfall
```

- `python-xlib` is optional: it lets the app read `_GTK_FRAME_EXTENTS`, so drifts sit on the *visible* top edge
  of GTK client-side-decorated windows instead of on their invisible shadow.
- `xapp` provides the Cinnamon tray icon (falls back to the old `Gtk.StatusIcon` without it).
- Needs a compositing window manager (Cinnamon's Muffin is one) for the transparent overlay.
- Autostart: tray menu → "Launch at login". Settings: `~/.config/snowfall/settings.json`. Uninstall: `./x11/uninstall.sh`.
- Run from a terminal to see messages: `python3 x11/snowfall.py`.
- If clicks ever get stuck on the snow (windows can't be dragged/switched): press `Ctrl+Alt+T` and run `pkill -f snowfall.py`, then run the app from a terminal and send me the messages starting with `snowfall:`. The overlay is made click-through twice (GTK widget input region + X SHAPE extension, which needs `python-xlib`), so keep `python-xlib` installed.

## GNOME Shell extension

```bash
./gnome-shell/install.sh
```

On Wayland a newly installed extension is picked up only after you log out and log in, then
`gnome-extensions enable snowfall@snowfall.local`. Uninstall: `./gnome-shell/uninstall.sh`.
Log: `journalctl -f -o cat /usr/bin/gnome-shell`.

## Weather mode (optional)

Off by default. Turn it on from the tray menu: **Weather mode (rain above +2 °C)** → enter your city
(the **City…** item). Then the app asks a weather service for the current temperature:
**above +2 °C → rain, +2 °C or below → snow**. Raindrops fall fast and slanted with the wind, they never build
drifts, and existing drifts **melt** in the rain. The menu shows the last reading, e.g. `Minsk: -3.2 °C → snow`.

- Data source: [Open-Meteo](https://open-meteo.com) — a free service (no API key) that combines international
  forecast models (ECMWF, NOAA GFS, DWD ICON and others).
- Privacy: only the city name you typed (to find its coordinates) and then the coordinates are sent, over HTTPS,
  and **only while the mode is on**. Nothing else leaves your computer.
- Light on the network: one reading every 30 minutes; after an error it retries once a minute. If the service is
  unreachable the last known weather is kept (and with no data at all it simply snows).
- Cyrillic and other city names work (Минск, Київ, …). The first match of the search is used.

## Status — please read

The simulation cores are tested headlessly (`python3 x11/test_core.py`, `node gnome-shell/test/sim.mjs`):
drifts grow, avalanche, lumps land on lower windows. The GTK/Wnck app and the GNOME glue were written on
macOS. The **X11 version (Arch + Cinnamon) has been run on a real desktop and works**; the **GNOME Shell extension
has not been run yet**, so expect to need a small fix on its first launch; send the error text and it is usually a one-liner.

Known limits: HiDPI is handled with the first monitor's scale factor only; the X11 overlay is one window
over all monitors; CPU use is a few percent (drifts and snow are drawn with Cairo).
