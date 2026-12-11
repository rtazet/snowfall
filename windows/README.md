# Snowfall for Windows 11

[Русская версия: README-RU.md](README-RU.md)

The same pre-New-Year snow as the macOS/Linux versions: it falls over all windows, settles in drifts on the
top edges of open windows and slides off down onto the windows below. Built to be **cheap on resources**.

## Build and run (no SDK needed)

The source is plain C# 5, compiled with the `csc.exe` that is already part of Windows (.NET Framework 4.x).

```bat
build.bat
Snowfall.exe
```

In PowerShell use `.\build.bat` and `.\Snowfall.exe` (PowerShell does not run programs from the current folder without `.\`).

### Install (optional, recommended)

```bat
install.bat
```

Per-user, no admin rights: copies `Snowfall.exe` (+ `.config`) to `%LOCALAPPDATA%\Snowfall`, adds a **Start menu**
shortcut "Snowfall", offers to start it at login, and launches it (builds the exe first if missing). Run it again
to update; `uninstall.bat` removes everything (settings in `%APPDATA%\Snowfall` are kept unless you say so).
"Launch at login" always points to the exe that is currently running, so use it from the installed copy.

A snowflake icon appears in the tray (check the hidden-icons arrow `^`). Right-click for the menu:
countdown to New Year, intensity (light / normal / heavy / blizzard), drifts on/off, shake snow off, pause,
launch at login, language (English by default; Russian, Belarusian, Ukrainian, Kazakh), quit.
Settings: `%APPDATA%\Snowfall\settings.ini`.

## How it keeps CPU and memory low

- **Costs nothing when you don't see it.** The frame timer is stopped (0% CPU) while the PC is locked, asleep,
  paused from the menu, or a **full-screen game / video / presentation** is running
  (`SHQueryUserNotificationState`). It resumes by itself.
- **Low priority:** process priority `BelowNormal` plus Windows **EcoQoS** (efficiency mode), so the scheduler
  keeps it on efficient cores and never competes with your apps.
- **Frame cap 30 fps** and a simple software renderer that draws straight into one bitmap
  (no GDI+ in the frame loop, no per-frame allocations, at most 500 flakes in the air).
- **Self-governor:** it measures its own frame time. If a frame costs more than ~3.5 ms it automatically drops
  to 24 → 20 → 15 fps and fewer flakes; it climbs back only after 30 s of cheap frames.
- **Eco mode** (starts one level lower): on battery, and in remote sessions (RDP / Hyper-V enhanced session).
- **Window scan only 15 times a second**, not every frame; invisible, minimized, cloaked (other virtual desktop)
  and title-less helper windows are skipped.
- **Memory guard:** working set is trimmed after start and every 5 minutes; if private memory ever exceeds
  100 MB it forces a GC and trim, and if it still exceeds 250 MB the app **exits by itself** and writes
  `%APPDATA%\Snowfall\error.log`.
- If anything throws in the frame loop it stops drawing, logs and tells you once — it never loops on errors.
- The overlay covers only each monitor's **work area**, never the taskbar or Start button, and does not keep re-raising itself, so it cannot disturb the taskbar.
- Click-through (`WS_EX_TRANSPARENT`), not in Alt+Tab or the taskbar, never takes focus.

## Measure it yourself (important in a VM)

```bat
Snowfall.exe --stats
```

writes a line every 10 s to `%APPDATA%\Snowfall\stats.log`: `quality` (0 = full … 3 = lowest), `frameMs`,
flakes, windows, private memory and working set. Also compare in Task Manager → Details (CPU, "Memory (private working set)").

Honest expectations (**not a benchmark: seen so far only in a Windows 11 VM, in Task Manager — roughly 6–11 MB and ~0% CPU for the process; real hardware not measured yet**):
a few percent of one core at most and a few tens of MB. In a VM **without GPU acceleration**
the desktop compositor itself runs on the CPU, so a full-screen transparent window costs noticeably more;
the governor will then lower quality automatically (watch `quality` in the log). If it is still too heavy, pick
"Light snowfall" or pause.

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

Written on macOS without a C# compiler. It has since been **compiled and run on Windows 11 (VirtualBox VM)**: snow,
drifts on window tops, tray menu, languages, weather mode and `install.bat` work there. Not yet tested on real
hardware, with several monitors, or over long periods; if something breaks, send the compiler/`error.log` text.
The simulation logic mirrors the macOS/Linux versions, whose cores were tested headlessly.

Known limits: the top edge of a window is taken from the DWM visible frame (rounded corners are approximated
by tapering the drift); snow over the taskbar/Start menu is not drawn; one overlay window per monitor.

## Files

`Core.cs` simulation · `Render.cs` software renderer · `Native.cs` Win32 interop · `App.cs` tray, overlay, governor ·
`app.manifest` (per-monitor DPI) · `Snowfall.exe.config` (lean GC) · `build.bat` · `snowfall.ico`.

## Translations

The Kazakh menu text was written and proof-read with AI only (no native speaker has reviewed it yet) — corrections are welcome.
Weather data by [Open-Meteo.com](https://open-meteo.com). License: [MIT](../LICENSE).
