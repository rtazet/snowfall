#!/usr/bin/env python3
"""Snowfall for Linux (X11: Cinnamon, MATE, XFCE, KDE/X11, ...).

Snow falls over all windows, settles in drifts on the top edges of open windows
and slides off down. Needs a compositing window manager (Cinnamon's Muffin is one).

Dependencies (Arch): python-gobject gtk3 libwnck3 python-cairo  (optional: python-xlib, xapp)
"""
import fcntl
import json
import os
import sys
import time
from datetime import datetime

os.environ.setdefault("GDK_BACKEND", "x11")   # must be set before GTK initialises

import gi
gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
gi.require_version("Wnck", "3.0")
from gi.repository import Gdk, GLib, Gtk, Wnck  # noqa: E402
import cairo  # noqa: E402

try:
    gi.require_version("GdkX11", "3.0")
    from gi.repository import GdkX11  # noqa: F401  (gives Gdk.Window.get_xid())
except (ValueError, ImportError):
    GdkX11 = None

try:
    gi.require_version("XApp", "1.0")
    from gi.repository import XApp
except (ValueError, ImportError):
    XApp = None

try:
    from Xlib import X, display as xdisplay
except ImportError:
    X = xdisplay = None

from snowfall_core import INTENSITIES, Win, World  # noqa: E402
from weather import Weather  # noqa: E402

HERE = os.path.dirname(os.path.realpath(__file__))
ICON = os.path.join(HERE, "snowfall.png")
CONFIG_DIR = os.path.join(GLib.get_user_config_dir(), "snowfall")
SETTINGS = os.path.join(CONFIG_DIR, "settings.json")
AUTOSTART = os.path.join(GLib.get_user_config_dir(), "autostart", "snowfall.desktop")
FPS_INTERVAL_MS = 33

# ---------------------------------------------------------------- i18n (English is the main language)

LANGS = [("en", "English"), ("ru", "Русский"), ("be", "Беларуская"), ("uk", "Українська")]
# key = English text; order of translations: ru, be, uk
TR = {
    "Weather mode (rain above +2 °C)": ("Режим погоды (дождь выше +2 °C)", "Рэжым надвор'я (дождж вышэй за +2 °C)", "Режим погоди (дощ вище +2 °C)"),
    "City…": ("Город…", "Горад…", "Місто…"),
    "Enter your city": ("Введите ваш город", "Увядзіце ваш горад", "Введіть ваше місто"),
    "Only used to ask a weather service (Open-Meteo) for the temperature: rain above +2 °C, snow otherwise.": (
        "Используется только для запроса температуры у сервиса погоды (Open-Meteo): выше +2 °C — дождь, иначе снег.",
        "Выкарыстоўваецца толькі для запыту тэмпературы ў сэрвісу надвор'я (Open-Meteo): вышэй за +2 °C — дождж, іначай снег.",
        "Використовується лише для запиту температури в сервісу погоди (Open-Meteo): вище +2 °C — дощ, інакше сніг."),
    "Cancel": ("Отмена", "Скасаваць", "Скасувати"),
    "City not found": ("Город не найден", "Горад не знойдзены", "Місто не знайдено"),
    "Weather: set your city": ("Погода: укажите город", "Надвор'е: пакажыце горад", "Погода: вкажіть місто"),
    "Checking weather…": ("Проверяю погоду…", "Правяраю надвор'е…", "Перевіряю погоду…"),
    "No weather data": ("Нет данных о погоде", "Няма даных пра надвор'е", "Немає даних про погоду"),
    "rain": ("дождь", "дождж", "дощ"),
    "snow": ("снег", "снег", "сніг"),
    "Light snowfall": ("Лёгкий снегопад", "Лёгкі снегапад", "Легкий снігопад"),
    "Normal snowfall": ("Обычный снегопад", "Звычайны снегапад", "Звичайний снігопад"),
    "Heavy snowfall": ("Сильный снегопад", "Моцны снегапад", "Сильний снігопад"),
    "Blizzard": ("Метель", "Завея", "Завірюха"),
    "🎄 Happy New Year!": ("🎄 С наступающим!", "🎄 З надыходзячым!", "🎄 З наступаючим!"),
    "Until New Year": ("До Нового года", "Да Новага года", "До Нового року"),
    "Snow drifts on windows": ("Сугробы на окнах", "Гурбы на вокнах", "Кучугури на вікнах"),
    "Shake snow off windows": ("Стряхнуть снег с окон", "Страсці снег з вокнаў", "Струсити сніг з вікон"),
    "Pause": ("Пауза", "Паўза", "Пауза"),
    "Resume": ("Продолжить", "Працягнуць", "Продовжити"),
    "Launch at login": ("Запускать при входе", "Запускаць пры ўваходзе", "Запускати при вході"),
    "Language": ("Язык", "Мова", "Мова"),
    "Quit": ("Выход", "Выйсці", "Вийти"),
}
UNITS = {"en": ("d", "h", "min"), "ru": ("дн.", "ч", "мин"), "be": ("дз.", "гадз.", "хв"), "uk": ("дн.", "год.", "хв")}
INTENSITY_NAMES = ["Light snowfall", "Normal snowfall", "Heavy snowfall", "Blizzard"]


def load_settings():
    s = {"lang": "en", "intensity": 1, "accumulate": True, "weather": False, "city": "", "place": None}
    try:
        with open(SETTINGS, encoding="utf-8") as f:
            s.update(json.load(f))
    except (OSError, ValueError):
        pass
    return s


def save_settings(s):
    try:
        os.makedirs(CONFIG_DIR, exist_ok=True)
        with open(SETTINGS, "w", encoding="utf-8") as f:
            json.dump(s, f)
    except OSError as e:
        print("snowfall: cannot save settings:", e, file=sys.stderr)


# ---------------------------------------------------------------- window list (Wnck + _GTK_FRAME_EXTENTS)

class WindowSource(object):
    """Visible top-level windows, front-to-back, in the same px as the overlay."""

    def __init__(self, scale):
        self.scale = scale
        Wnck.set_client_type(Wnck.ClientType.PAGER)
        self.screen = Wnck.Screen.get_default()
        self.screen.force_update()
        self.xd = None
        self.atom = None
        self.cache = {}
        if xdisplay is not None:
            try:
                self.xd = xdisplay.Display()
                self.atom = self.xd.intern_atom("_GTK_FRAME_EXTENTS")
            except Exception:
                self.xd = None

    def _extents(self, xid, now):
        """Invisible shadow margins of client-side-decorated (GTK) windows: left, right, top, bottom."""
        if self.xd is None:
            return (0, 0, 0, 0)
        c = self.cache.get(xid)
        if c and now - c[0] < 3.0:
            return c[1]
        ext = (0, 0, 0, 0)
        try:
            prop = self.xd.create_resource_object("window", xid).get_full_property(self.atom, X.AnyPropertyType)
            if prop is not None and len(prop.value) >= 4:
                ext = tuple(int(v) for v in prop.value[:4])
        except Exception:
            pass
        self.cache[xid] = (now, ext)
        if len(self.cache) > 300:
            self.cache = {k: v for k, v in self.cache.items() if now - v[0] < 3.0}
        return ext

    def read(self, now):
        ws = self.screen.get_active_workspace()
        out = []
        types = (Wnck.WindowType.NORMAL, Wnck.WindowType.DIALOG)
        for w in reversed(self.screen.get_windows_stacked()):
            try:
                if w.get_window_type() not in types or w.is_minimized():
                    continue
                if ws is not None and not w.is_visible_on_workspace(ws):
                    continue
                x, y, ww, hh = w.get_geometry()
                l, r, t, b = self._extents(w.get_xid(), now)
                x, y, ww, hh = x + l, y + t, ww - l - r, hh - t - b
                s = self.scale
                if ww / s < 140 or hh / s < 80:
                    continue
                out.append(Win(w.get_xid(), x / s, y / s, ww / s, hh / s, w.is_fullscreen()))
            except Exception:
                continue
        return out


# ---------------------------------------------------------------- overlay window

class Overlay(Gtk.Window):
    def __init__(self, world, rect):
        Gtk.Window.__init__(self, type=Gtk.WindowType.TOPLEVEL)
        self.world = world
        self.runs = {}                     # window id -> drift outline
        self.set_title("Snowfall")
        self.set_decorated(False)
        self.set_app_paintable(True)
        self.set_accept_focus(False)
        self.set_focus_on_map(False)
        self.set_skip_taskbar_hint(True)
        self.set_skip_pager_hint(True)
        self.set_type_hint(Gdk.WindowTypeHint.DOCK)
        self.set_keep_above(True)
        self.stick()
        screen = self.get_screen()
        visual = screen.get_rgba_visual()
        if visual is not None and screen.is_composited():
            self.set_visual(visual)
        else:
            print("snowfall: no compositing — the overlay will not be transparent!", file=sys.stderr)
        self.move(rect[0], rect[1])
        self.resize(rect[2], rect[3])
        self.xd = None
        self.connect("draw", self.on_draw)
        self.connect("realize", lambda _w: self.make_click_through())
        self.connect("map-event", lambda _w, _e: self.make_click_through() or False)

    def make_click_through(self):
        """Empty input region: every mouse click goes to the windows below.

        GTK resets a shape set directly on the Gdk window when the window is mapped, so it is set
        on the widget (GTK re-applies it itself) and, as a second layer, through the X SHAPE
        extension. Called again from time to time because it is cheap and must never be lost.
        """
        try:
            self.input_shape_combine_region(cairo.Region())
        except Exception as e:
            print("snowfall: widget input shape failed:", e, file=sys.stderr)
        gdk_win = self.get_window()
        if gdk_win is None:
            return
        try:
            gdk_win.input_shape_combine_region(cairo.Region(), 0, 0)
        except Exception:
            pass
        if xdisplay is None or GdkX11 is None:
            return
        try:
            from Xlib.ext import shape
            if self.xd is None:
                self.xd = xdisplay.Display()
            win = self.xd.create_resource_object("window", gdk_win.get_xid())
            win.shape_rectangles(shape.SO.Set, shape.SK.Input, X.Unsorted, 0, 0, [])
            self.xd.sync()
        except Exception as e:
            if not getattr(self, "_xshape_warned", False):
                self._xshape_warned = True
                print("snowfall: X SHAPE click-through not applied (%s); relying on GTK" % e, file=sys.stderr)

    def on_draw(self, _w, cr):
        cr.set_operator(cairo.OPERATOR_SOURCE)
        cr.set_source_rgba(0, 0, 0, 0)
        cr.paint()
        cr.set_operator(cairo.OPERATOR_OVER)
        self.draw_drifts(cr)
        self.draw_flakes(cr)
        return False

    def draw_drifts(self, cr):
        for w in self.world.wins:
            runs = self.runs.get(w.id)
            if not runs:
                continue
            cr.save()
            cr.translate(w.x, w.y)
            for dy, rgba, lw in ((-1.2, (0.25, 0.35, 0.55, 0.28), 3.0), (0.0, (0.97, 0.985, 1.0, 1.0), 1.6)):
                cr.save()
                cr.translate(0, dy)
                for x0, x1, pts in runs:
                    cr.move_to(x0, 0.5)
                    for x, h in pts:
                        cr.line_to(x, -h)
                    cr.line_to(x1, 0.5)
                    cr.close_path()
                cr.set_source_rgba(*rgba)
                cr.set_line_width(lw)
                cr.set_line_join(cairo.LINE_JOIN_ROUND)
                cr.stroke_preserve()
                cr.fill()
                cr.restore()
            cr.restore()

    def draw_rain(self, cr, flakes):
        """Raindrops = thin streaks along the velocity vector, batched by thickness."""
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        for lo, hi, width, a in ((0.0, 0.34, 1.0, 0.35), (0.34, 0.67, 1.4, 0.5), (0.67, 1.01, 1.9, 0.65)):
            cr.set_source_rgba(0.78, 0.88, 1.0, a)
            cr.set_line_width(width)
            for f in flakes:
                if f.rain and lo <= f.z < hi:
                    v = (f.vx * f.vx + f.vy * f.vy) ** 0.5 or 1.0
                    cr.move_to(f.x - f.vx / v * f.size, f.y - f.vy / v * f.size)
                    cr.line_to(f.x, f.y)
            cr.stroke()

    def draw_flakes(self, cr):
        flakes = self.world.flakes
        if not flakes:
            return
        two_pi = 6.2831853
        if self.world.rain:
            self.draw_rain(cr, flakes)
        # faint bluish halo (visible on white windows), one fill for all flakes
        cr.set_source_rgba(0.55, 0.68, 0.92, 0.30)
        for f in flakes:
            if f.rain:
                continue
            cr.new_sub_path()
            cr.arc(f.x, f.y, f.size * 0.5 + 0.9, 0, two_pi)
        cr.fill()
        # the flakes themselves, batched by opacity
        for lo, hi, a in ((0.0, 0.6, 0.55), (0.6, 0.75, 0.7), (0.75, 0.9, 0.85), (0.9, 1.01, 0.97)):
            cr.set_source_rgba(1, 1, 1, a)
            for f in flakes:
                if not f.rain and lo <= f.alpha < hi:
                    cr.new_sub_path()
                    cr.arc(f.x, f.y, f.size * 0.5, 0, two_pi)
            cr.fill()


# ---------------------------------------------------------------- application

class App(object):
    def __init__(self):
        self.s = load_settings()
        self.running = True
        display = Gdk.Display.get_default()
        n = display.get_n_monitors()
        geoms = [display.get_monitor(i).get_geometry() for i in range(n)]
        self.scale = max(1, display.get_monitor(0).get_scale_factor())
        x0 = min(g.x for g in geoms)
        y0 = min(g.y for g in geoms)
        x1 = max(g.x + g.width for g in geoms)
        y1 = max(g.y + g.height for g in geoms)
        self.rect = (x0, y0, x1 - x0, y1 - y0)

        self.world = World([(g.x, g.y, g.width, g.height) for g in geoms])
        self.world.intensity = self.s["intensity"]
        self.world.accumulate = self.s["accumulate"]
        self.weather = Weather(self.s, save_settings, post=lambda fn: GLib.idle_add(lambda: fn() and False),
                               on_change=self.on_weather_change)
        self.world.rain = self.weather.is_rain()
        self.world.prefill()
        self.source = WindowSource(self.scale)
        self.overlay = Overlay(self.world, self.rect)
        self.overlay.show_all()

        self.tray = None
        self.countdown_item = None
        self.build_tray()
        self.last = time.monotonic()
        self.tick_acc = 0.0
        self.paint_n = 0
        self.timer = GLib.timeout_add(FPS_INTERVAL_MS, self.frame)
        if self.weather.enabled:
            self.weather.refresh()
        GLib.timeout_add_seconds(60, self.weather_tick)

    def weather_tick(self):
        self.weather.maybe_refresh()
        return True

    def on_weather_change(self):
        """Weather state changed: switch snow <-> rain and refresh the menu line."""
        if hasattr(self, "world"):
            self.world.set_rain(self.weather.is_rain())
        if getattr(self, "weather_status", None) is not None:
            self.weather_status.set_label(self.weather_text())
            self.weather_status.set_visible(bool(self.weather.enabled or self.weather.city))

    def weather_text(self):
        w = self.weather
        if not w.city:
            return self._("Weather: set your city")
        if w.state == "checking":
            return self._("Checking weather…")
        if w.state == "notfound":
            return self._("City not found")
        if w.temp is None:
            return self._("No weather data")
        place = (w.place or {}).get("name", w.city)
        return "%s: %.1f °C → %s" % (place, w.temp, self._("rain" if w.is_rain() else "snow"))

    # ----- i18n helpers
    def _(self, key):
        try:
            i = ("ru", "be", "uk").index(self.s["lang"])
        except ValueError:
            return key
        return TR[key][i] if key in TR else key

    def countdown(self):
        now = datetime.now()
        year = now.year + 1
        mins = max(0, int((datetime(year, 1, 1) - now).total_seconds() // 60))
        u = UNITS[self.s["lang"]]
        return "%s %d: %d %s %d %s %d %s" % (self._("Until New Year"), year, mins // 1440, u[0],
                                             (mins // 60) % 24, u[1], mins % 60, u[2])

    # ----- main loop
    def frame(self):
        now = time.monotonic()
        dt = min(now - self.last, 0.1)
        self.last = now
        w = self.world
        w.set_windows(self.source.read(now), now)
        w.step(dt)
        self.tick_acc += dt
        if self.tick_acc >= 1 / 20.0:
            self.tick_acc = 0.0
            w.tick_piles(1 / 20.0)
            self.paint_n += 1
            if self.paint_n % 2 == 0:
                self.overlay.runs = {win.id: w.runs_for(i) for i, win in enumerate(w.wins)
                                     if not win.fullscreen and win.id in w.piles and w.piles[win.id].active}
        self.frame_n = getattr(self, "frame_n", 0) + 1
        if self.frame_n % 90 == 0:
            self.overlay.make_click_through()
        self.overlay.queue_draw()
        return True

    # ----- tray + menu
    def build_tray(self):
        menu = self.build_menu()
        if self.tray is None:
            if XApp is not None:
                self.tray = XApp.StatusIcon()
                self.tray.set_name("snowfall")
                self.tray.set_icon_name(ICON if os.path.exists(ICON) else "weather-snow")
                self.tray.set_tooltip_text(self._("🎄 Happy New Year!"))
                self.tray.set_visible(True)
                self.tray_kind = "xapp"
            else:
                self.tray = Gtk.StatusIcon()
                if os.path.exists(ICON):
                    self.tray.set_from_file(ICON)
                else:
                    self.tray.set_from_icon_name("weather-snow")
                self.tray.set_visible(True)
                self.tray.connect("popup-menu", lambda icon, button, t: self.menu.popup(
                    None, None, Gtk.StatusIcon.position_menu, icon, button, t))
                self.tray.connect("activate", lambda icon: self.menu.popup(
                    None, None, Gtk.StatusIcon.position_menu, icon, 1, Gtk.get_current_event_time()))
                self.tray_kind = "gtk"
        if self.tray_kind == "xapp":
            self.tray.set_primary_menu(menu)
            self.tray.set_secondary_menu(menu)
            self.tray.set_tooltip_text(self._("🎄 Happy New Year!"))
        self.menu = menu

    def build_menu(self):
        m = Gtk.Menu()

        def add(item):
            m.append(item)
            return item

        head = add(Gtk.MenuItem(label=self._("🎄 Happy New Year!")))
        head.set_sensitive(False)
        self.countdown_item = add(Gtk.MenuItem(label=self.countdown()))
        self.countdown_item.set_sensitive(False)
        m.connect("show", lambda _m: self.countdown_item.set_label(self.countdown()))
        add(Gtk.SeparatorMenuItem())

        group = None
        for i, name in enumerate(INTENSITY_NAMES):
            it = Gtk.RadioMenuItem.new_with_label_from_widget(group, self._(name))
            group = group or it
            it.set_active(i == self.s["intensity"])
            it.connect("toggled", self.on_intensity, i)
            add(it)
        add(Gtk.SeparatorMenuItem())

        drifts = add(Gtk.CheckMenuItem(label=self._("Snow drifts on windows")))
        drifts.set_active(self.s["accumulate"])
        drifts.connect("toggled", self.on_drifts)
        shake = add(Gtk.MenuItem(label=self._("Shake snow off windows")))
        shake.connect("activate", lambda _i: self.world.shake_all())
        add(Gtk.SeparatorMenuItem())

        wchk = add(Gtk.CheckMenuItem(label=self._("Weather mode (rain above +2 °C)")))
        wchk.set_active(self.weather.enabled)
        wchk.connect("toggled", self.on_weather_toggle)
        wcity = add(Gtk.MenuItem(label=self._("City…")))
        wcity.connect("activate", self.on_city)
        self.weather_status = add(Gtk.MenuItem(label=self.weather_text()))
        self.weather_status.set_sensitive(False)
        self.weather_status.set_no_show_all(True)
        self.weather_status.set_visible(bool(self.weather.enabled or self.weather.city))
        add(Gtk.SeparatorMenuItem())

        pause = add(Gtk.MenuItem(label=self._("Pause" if self.running else "Resume")))
        pause.connect("activate", self.on_pause)
        auto = add(Gtk.CheckMenuItem(label=self._("Launch at login")))
        auto.set_active(os.path.exists(AUTOSTART))
        auto.connect("toggled", self.on_autostart)

        lang_root = add(Gtk.MenuItem(label=self._("Language")))
        sub = Gtk.Menu()
        lgroup = None
        for code, name in LANGS:
            it = Gtk.RadioMenuItem.new_with_label_from_widget(lgroup, name)
            lgroup = lgroup or it
            it.set_active(code == self.s["lang"])
            it.connect("toggled", self.on_lang, code)
            sub.append(it)
        lang_root.set_submenu(sub)
        add(Gtk.SeparatorMenuItem())

        quit_item = add(Gtk.MenuItem(label=self._("Quit")))
        quit_item.connect("activate", lambda _i: Gtk.main_quit())
        m.show_all()
        return m

    def on_intensity(self, item, i):
        if item.get_active():
            self.s["intensity"] = i
            self.world.intensity = i
            save_settings(self.s)

    def on_weather_toggle(self, item):
        want = item.get_active()
        if want == self.weather.enabled:
            return
        if want and not self.weather.city:
            item.set_active(False)
            GLib.idle_add(self.on_city, None)
            return
        self.weather.set_enabled(want)

    def on_city(self, _item):
        dlg = Gtk.Dialog(title=self._("Enter your city"), modal=True)
        dlg.add_buttons(self._("Cancel"), Gtk.ResponseType.CANCEL, "OK", Gtk.ResponseType.OK)
        dlg.set_default_response(Gtk.ResponseType.OK)
        box = dlg.get_content_area()
        box.set_spacing(8)
        box.set_border_width(12)
        label = Gtk.Label(label=self._("Only used to ask a weather service (Open-Meteo) for the temperature: rain above +2 °C, snow otherwise."))
        label.set_line_wrap(True)
        label.set_max_width_chars(48)
        entry = Gtk.Entry()
        entry.set_text(self.weather.city)
        entry.set_activates_default(True)
        box.pack_start(label, False, False, 0)
        box.pack_start(entry, False, False, 0)
        dlg.show_all()
        ok = dlg.run() == Gtk.ResponseType.OK
        city = entry.get_text().strip()
        dlg.destroy()
        if ok and city:
            self.weather.set_city(city, self.s["lang"], self.on_city_done)
        return False

    def on_city_done(self, ok):
        if not ok:
            msg = Gtk.MessageDialog(message_type=Gtk.MessageType.WARNING, buttons=Gtk.ButtonsType.OK,
                                    text=self._("City not found" if self.weather.state == "notfound" else "No weather data"))
            msg.format_secondary_text(self.weather.city)
            msg.run()
            msg.destroy()
        GLib.idle_add(self.build_tray)

    def on_drifts(self, item):
        self.s["accumulate"] = item.get_active()
        self.world.accumulate = item.get_active()
        save_settings(self.s)

    def on_lang(self, item, code):
        if item.get_active() and code != self.s["lang"]:
            self.s["lang"] = code
            save_settings(self.s)
            GLib.idle_add(self.build_tray)

    def on_pause(self, _item):
        self.running = not self.running
        if self.running:
            self.overlay.show_all()
            self.last = time.monotonic()
            self.timer = GLib.timeout_add(FPS_INTERVAL_MS, self.frame)
        else:
            GLib.source_remove(self.timer)
            self.overlay.hide()
        GLib.idle_add(self.build_tray)

    def on_autostart(self, item):
        if item.get_active():
            os.makedirs(os.path.dirname(AUTOSTART), exist_ok=True)
            with open(AUTOSTART, "w", encoding="utf-8") as f:
                f.write("[Desktop Entry]\nType=Application\nName=Snowfall\n"
                        "Exec=%s %s\nIcon=%s\nX-GNOME-Autostart-enabled=true\n"
                        % (sys.executable, os.path.join(HERE, "snowfall.py"), ICON))
        else:
            try:
                os.remove(AUTOSTART)
            except OSError:
                pass


def main():
    # single instance
    lock = open(os.path.join(GLib.get_user_runtime_dir() or "/tmp", "snowfall.lock"), "w")
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except OSError:
        print("snowfall is already running")
        return 1
    if os.environ.get("XDG_SESSION_TYPE") == "wayland":
        print("snowfall: Wayland session detected; this app needs X11 "
              "(use the GNOME Shell extension instead).", file=sys.stderr)
    App()
    Gtk.main()
    return 0


if __name__ == "__main__":
    sys.exit(main())
