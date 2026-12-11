# Snowfall

[Русская версия: README-RU.md](README-RU.md)

A pre-New-Year macOS app: snow falls over all your windows, settles in drifts on the top edges
of open windows, and slides off down onto the windows below (or off the bottom of the screen).

## Features

- Transparent, click-through overlay on every screen, above all windows (also over full-screen apps).
- Flakes with depth (size, speed, opacity), sway and gusts of wind.
- Snow lands on the top edge of each open window; only the visible part of an edge collects snow
  (windows in front hide the edges behind them).
- Drifts grow up to ~13 px, then a section avalanches: lumps of snow fall down and land on lower windows.
- Snow also trickles off the left/right edges of windows.
- Dragging a window shakes its snow off.
- Countdown to New Year (days, hours, minutes) under the greeting in the menu.
- Interface language: English by default; Russian, Belarusian and Ukrainian available from the menu
  (Language submenu, remembered between launches).
- Menu bar icon (snowflake): intensity (light / normal / heavy / blizzard), drifts on/off,
  "shake snow off windows", pause, launch at login, quit.
- No Screen Recording permission needed — only window frames are read.

## Build and run

Requires Xcode Command Line Tools (Swift) and macOS 13+.

```bash
./build.sh              # builds ~/Applications/Snowfall.app (override with SNOWFALL_OUT=dir)
open ~/Applications/Snowfall.app
```

For "Launch at login", keep `Snowfall.app` in `~/Applications` (or move it to `/Applications`) first. If it doesn't register,
add it manually: System Settings → General → Login Items.

## Debugging

```bash
SNOW_DEBUG=1 ~/Applications/Snowfall.app/Contents/MacOS/Snowfall
```

Prints stats to stderr every 3 s (flakes, lumps, windows, platforms, drift volume, avalanches).

## Layout

- `Sources/main.swift` — the whole app (simulation, overlay rendering via Core Animation layers, menu).
- `build.sh` — compiles, builds the `.app` bundle, ad-hoc signs it.

## Windows

A Windows 11 version (C#, tray app, built to be light on CPU/memory) lives in [`windows/`](windows/README.md). Built and run on Windows 11 (in a VM); see its README for status.

## Linux

Linux versions live in [`linux/`](linux/README.md): an X11 app for Arch + Cinnamon and a GNOME Shell extension (both written on macOS, not yet run on a real Linux desktop).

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

## License and credits

[MIT](LICENSE) — use it, change it, share it.

Personal hobby project, not affiliated with any employer.

- Weather mode uses the free [Open-Meteo](https://open-meteo.com) API (no key). Weather data by Open-Meteo.com — please check
  [their terms](https://open-meteo.com/en/terms) (free for non-commercial use with attribution; **commercial use requires one of their subscription plans**; bug reports and feature
  requests for Open-Meteo go to [their GitHub repository](https://github.com/open-meteo/open-meteo)) before building anything bigger on it.
- Translations: English is the source. Russian, Belarusian and Ukrainian were written for this project; the Kazakh
  translation (Windows version) was written and proof-read with AI only — corrections from native speakers are very welcome (pull requests or issues).
