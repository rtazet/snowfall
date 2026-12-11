// Snowfall — GNOME Shell extension (GNOME 45+). Snow over all windows, drifts on window tops.
import GObject from 'gi://GObject';
import GLib from 'gi://GLib';
import Gio from 'gi://Gio';
import St from 'gi://St';
import Clutter from 'gi://Clutter';
import Meta from 'gi://Meta';

import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';
import * as Main from 'resource:///org/gnome/shell/ui/main.js';
import * as PanelMenu from 'resource:///org/gnome/shell/ui/panelMenu.js';
import * as PopupMenu from 'resource:///org/gnome/shell/ui/popupMenu.js';

import {World, INTENSITIES} from './core.js';

// ---------------------------------------------------------------- i18n (English is the main language)

const LANGS = [
    ['en', 'English'],
    ['ru', 'Русский'],
    ['be', 'Беларуская'],
    ['uk', 'Українська'],
];

// key = English text; order of translations: ru, be, uk
const T = {
    'Light snowfall': ['Лёгкий снегопад', 'Лёгкі снегапад', 'Легкий снігопад'],
    'Normal snowfall': ['Обычный снегопад', 'Звычайны снегапад', 'Звичайний снігопад'],
    'Heavy snowfall': ['Сильный снегопад', 'Моцны снегапад', 'Сильний снігопад'],
    'Blizzard': ['Метель', 'Завея', 'Завірюха'],
    '🎄 Happy New Year!': ['🎄 С наступающим!', '🎄 З надыходзячым!', '🎄 З наступаючим!'],
    'Until New Year': ['До Нового года', 'Да Новага года', 'До Нового року'],
    'Snow drifts on windows': ['Сугробы на окнах', 'Гурбы на вокнах', 'Кучугури на вікнах'],
    'Shake snow off windows': ['Стряхнуть снег с окон', 'Страсці снег з вокнаў', 'Струсити сніг з вікон'],
    'Pause': ['Пауза', 'Паўза', 'Пауза'],
    'Resume': ['Продолжить', 'Працягнуць', 'Продовжити'],
    'Language': ['Язык', 'Мова', 'Мова'],
};
const UNITS = {
    en: ['d', 'h', 'min'],
    ru: ['дн.', 'ч', 'мин'],
    be: ['дз.', 'гадз.', 'хв'],
    uk: ['дн.', 'год.', 'хв'],
};
const INTENSITY_NAMES = ['Light snowfall', 'Normal snowfall', 'Heavy snowfall', 'Blizzard'];

// ---------------------------------------------------------------- settings (JSON file, no GSettings schema needed)

const SETTINGS_PATH = GLib.build_filenamev([GLib.get_user_config_dir(), 'snowfall-gnome.json']);

function loadSettings() {
    const def = {lang: 'en', intensity: 1, accumulate: true};
    try {
        const [ok, bytes] = GLib.file_get_contents(SETTINGS_PATH);
        if (ok)
            return {...def, ...JSON.parse(new TextDecoder().decode(bytes))};
    } catch (e) { /* first run */ }
    return def;
}

function saveSettings(s) {
    try {
        GLib.file_set_contents(SETTINGS_PATH, JSON.stringify(s));
    } catch (e) {
        console.error(`Snowfall: cannot save settings: ${e}`);
    }
}

// ---------------------------------------------------------------- extension

const DRIFT_AREA_H = 32;   // height of the drawing area above a window's top edge

export default class SnowfallExtension extends Extension {
    enable() {
        this._s = loadSettings();
        this._running = true;
        this._flakeActors = [];
        this._freeActors = [];
        this._areas = new Map();
        this._tickAcc = 0;
        this._paintAcc = 0;

        this._root = new Clutter.Actor({reactive: false});
        this._pileLayer = new Clutter.Actor({reactive: false});
        this._flakeLayer = new Clutter.Actor({reactive: false});
        this._root.add_child(this._pileLayer);
        this._root.add_child(this._flakeLayer);
        Main.uiGroup.add_child(this._root);

        this._world = new World(this._monitors());
        this._world.intensity = this._s.intensity;
        this._world.accumulate = this._s.accumulate;
        this._world.onRemove = f => this._releaseActor(f);
        this._world.prefill();

        this._monitorsId = Main.layoutManager.connect('monitors-changed', () => {
            this._world.monitors = this._monitors();
            this._resizeRoot();
        });
        this._overviewIds = [
            Main.overview.connect('showing', () => this._root.hide()),
            Main.overview.connect('hidden', () => { if (this._running) this._root.show(); }),
        ];
        this._resizeRoot();

        this._buildButton();
        this._startLoop();
    }

    disable() {
        this._stopLoop();
        if (this._monitorsId) Main.layoutManager.disconnect(this._monitorsId);
        this._monitorsId = null;
        for (const id of this._overviewIds ?? []) Main.overview.disconnect(id);
        this._overviewIds = null;

        this._button?.destroy();
        this._button = null;
        this._root?.destroy();
        this._root = null;
        this._areas = null;
        this._flakeActors = null;
        this._freeActors = null;
        this._world = null;
        this._s = null;
    }

    // ------------------------------------------------------------ helpers

    _(s) {
        const i = ['ru', 'be', 'uk'].indexOf(this._s.lang);
        return i < 0 || !T[s] ? s : T[s][i];
    }

    _monitors() {
        return Main.layoutManager.monitors.map(m => ({x: m.x, y: m.y, width: m.width, height: m.height}));
    }

    _resizeRoot() {
        this._root.set_position(0, 0);
        this._root.set_size(global.stage.width, global.stage.height);
    }

    _countdown() {
        const now = new Date();
        const year = now.getFullYear() + 1;
        const mins = Math.max(0, Math.floor((new Date(year, 0, 1) - now) / 60000));
        const u = UNITS[this._s.lang];
        return `${this._('Until New Year')} ${year}: ${Math.floor(mins / 1440)} ${u[0]} ${Math.floor(mins / 60) % 24} ${u[1]} ${mins % 60} ${u[2]}`;
    }

    // ------------------------------------------------------------ panel menu

    _buildButton() {
        this._button = new PanelMenu.Button(0.0, 'Snowfall', false);
        this._button.add_child(new St.Icon({
            icon_name: 'weather-snow-symbolic',
            style_class: 'system-status-icon',
        }));
        this._button.menu.connect('open-state-changed', (_m, open) => {
            if (open && this._countdownItem)
                this._countdownItem.label.text = this._countdown();
        });
        this._fillMenu();
        Main.panel.addToStatusArea(this.uuid, this._button);
    }

    _fillMenu() {
        const menu = this._button.menu;
        menu.removeAll();

        const head = new PopupMenu.PopupMenuItem(this._('🎄 Happy New Year!'), {reactive: false, can_focus: false});
        menu.addMenuItem(head);
        this._countdownItem = new PopupMenu.PopupMenuItem(this._countdown(), {reactive: false, can_focus: false});
        menu.addMenuItem(this._countdownItem);
        menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());

        INTENSITY_NAMES.forEach((name, i) => {
            const it = new PopupMenu.PopupMenuItem(this._(name));
            it.setOrnament(i === this._s.intensity ? PopupMenu.Ornament.DOT : PopupMenu.Ornament.NONE);
            it.connect('activate', () => {
                this._s.intensity = i;
                this._world.intensity = i;
                saveSettings(this._s);
                this._refreshMenu();
            });
            menu.addMenuItem(it);
        });
        menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());

        const drifts = new PopupMenu.PopupSwitchMenuItem(this._('Snow drifts on windows'), this._s.accumulate);
        drifts.connect('toggled', (_i, state) => {
            this._s.accumulate = state;
            this._world.accumulate = state;
            saveSettings(this._s);
        });
        menu.addMenuItem(drifts);

        const shake = new PopupMenu.PopupMenuItem(this._('Shake snow off windows'));
        shake.connect('activate', () => this._world.shakeAll());
        menu.addMenuItem(shake);
        menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());

        const pause = new PopupMenu.PopupMenuItem(this._(this._running ? 'Pause' : 'Resume'));
        pause.connect('activate', () => this._togglePause());
        menu.addMenuItem(pause);

        const lang = new PopupMenu.PopupSubMenuMenuItem(this._('Language'));
        for (const [code, name] of LANGS) {
            const it = new PopupMenu.PopupMenuItem(name);
            it.setOrnament(code === this._s.lang ? PopupMenu.Ornament.DOT : PopupMenu.Ornament.NONE);
            it.connect('activate', () => {
                this._s.lang = code;
                saveSettings(this._s);
                this._refreshMenu();
            });
            lang.menu.addMenuItem(it);
        }
        menu.addMenuItem(lang);
    }

    /** Rebuild the menu after the current click is handled, then keep it open */
    _refreshMenu() {
        GLib.idle_add(GLib.PRIORITY_DEFAULT, () => {
            if (this._button) {
                this._fillMenu();
                this._button.menu.open(false);
            }
            return GLib.SOURCE_REMOVE;
        });
    }

    _togglePause() {
        this._running = !this._running;
        if (this._running) {
            this._root.show();
            this._startLoop();
        } else {
            this._stopLoop();
            this._root.hide();
        }
        this._refreshMenu();
    }

    // ------------------------------------------------------------ main loop

    _startLoop() {
        if (this._loopId)
            return;
        this._last = GLib.get_monotonic_time() / 1e6;
        this._loopId = GLib.timeout_add(GLib.PRIORITY_DEFAULT, 16, () => {
            this._frame();
            return GLib.SOURCE_CONTINUE;
        });
    }

    _stopLoop() {
        if (this._loopId)
            GLib.source_remove(this._loopId);
        this._loopId = 0;
    }

    _frame() {
        const now = GLib.get_monotonic_time() / 1e6;
        const dt = Math.min(now - this._last, 0.05);
        this._last = now;

        this._world.setWindows(this._readWindows(), now);
        this._world.step(dt);
        this._tickAcc += dt;
        if (this._tickAcc >= 1 / 30) {
            this._tickAcc = 0;
            this._world.tickPiles();
            this._paintAcc++;
        }
        this._updateFlakes();
        this._updateDrifts(this._paintAcc % 2 === 0);
    }

    _readWindows() {
        const ws = global.workspace_manager.get_active_workspace();
        let list = global.get_window_actors().map(a => a.meta_window).filter(w => w);
        try {
            list = global.display.sort_windows_by_stacking(list);   // bottom -> top
        } catch (e) { /* keep compositor order */ }
        const out = [];
        for (let i = list.length - 1; i >= 0; i--) {                // front -> back
            const w = list[i];
            if (w.minimized || !w.located_on_workspace(ws) || !w.showing_on_its_workspace())
                continue;
            const t = w.get_window_type();
            if (t !== Meta.WindowType.NORMAL && t !== Meta.WindowType.DIALOG && t !== Meta.WindowType.MODAL_DIALOG)
                continue;
            const r = w.get_frame_rect();
            if (r.width < 140 || r.height < 80)
                continue;
            out.push({id: w.get_id(), x: r.x, y: r.y, w: r.width, h: r.height, fullscreen: w.is_fullscreen()});
        }
        return out;
    }

    // ------------------------------------------------------------ flakes

    _acquireActor(f) {
        const big = f.lump || f.size >= 4;
        let a = this._freeActors.pop();
        if (!a) {
            a = new St.Widget({reactive: false});
            this._flakeLayer.add_child(a);
        }
        a.style_class = big ? 'snowfall-flake-big' : 'snowfall-flake';
        a.set_size(Math.ceil(f.size), Math.ceil(f.size));
        a.opacity = Math.round(f.alpha * 255);
        a.show();
        f.actor = a;
    }

    _releaseActor(f) {
        if (f.actor) {
            f.actor.hide();
            this._freeActors.push(f.actor);
            f.actor = null;
        }
    }

    _updateFlakes() {
        for (const f of this._world.flakes) {
            if (!f.actor)
                this._acquireActor(f);
            f.actor.set_position(Math.round(f.x - f.size / 2), Math.round(f.y - f.size / 2));
        }
    }

    // ------------------------------------------------------------ drifts (Cairo, one area per window)

    _updateDrifts(repaint) {
        const seen = new Set();
        const wins = this._world.wins;
        for (let i = 0; i < wins.length; i++) {
            const w = wins[i];
            if (w.fullscreen)
                continue;
            const pile = this._world.piles.get(w.id);
            if (!pile)
                continue;
            let area = this._areas.get(w.id);
            if (repaint || !area) {
                const runs = this._world.runsFor(i);
                if (runs.length === 0) {
                    if (area)
                        area.hide();
                    continue;
                }
                if (!area) {
                    area = new St.DrawingArea({reactive: false});
                    area.connect('repaint', a => this._paintDrift(a));
                    this._pileLayer.add_child(area);
                    this._areas.set(w.id, area);
                }
                area._runs = runs;
                area.show();
                area.queue_repaint();
            }
            if (area) {
                seen.add(w.id);
                area.set_position(w.x, w.y - DRIFT_AREA_H);
                area.set_size(w.w, DRIFT_AREA_H + 2);
            }
        }
        for (const [id, area] of this._areas) {
            if (!seen.has(id) && !wins.some(w => w.id === id)) {
                area.destroy();
                this._areas.delete(id);
            } else if (!seen.has(id)) {
                area.hide();
            }
        }
    }

    _paintDrift(area) {
        const runs = area._runs;
        if (!runs)
            return;
        const cr = area.get_context();
        const base = DRIFT_AREA_H + 0.5;           // local y of the window's top edge
        const path = () => {
            for (const run of runs) {
                cr.moveTo(run.x0, base);
                for (const [x, h] of run.pts)
                    cr.lineTo(x, base - Math.min(h, DRIFT_AREA_H - 2));
                cr.lineTo(run.x1, base);
                cr.closePath();
            }
        };
        // soft shadow so the drift is visible on light windows too
        cr.save();
        cr.translate(0, -1.2);
        path();
        cr.setSourceRGBA(0.25, 0.35, 0.55, 0.28);
        cr.setLineWidth(3);
        cr.setLineJoin(1);
        cr.strokePreserve();
        cr.fill();
        cr.restore();
        // the snow itself
        path();
        cr.setSourceRGBA(0.97, 0.985, 1.0, 1);
        cr.setLineWidth(1.6);
        cr.setLineJoin(1);
        cr.strokePreserve();
        cr.fill();
        cr.$dispose();
    }
}
