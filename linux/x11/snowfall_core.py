"""Snowfall core: pure simulation, no GTK/X11 imports (testable headless).

Coordinates are screen pixels, Y grows DOWN. A window's top edge is y = win.y.
Port of the JS core used by the GNOME Shell extension.
"""
import math
import random

BUCKET = 3.0        # width of one drift column, px
MAX_PILE = 13.0     # drift height at which a section starts to slide
REPOSE = 1.6        # max height difference of neighbouring columns
LUMP_VOL = 30.0     # "volume" of one falling lump
MAX_FLAKES = 700
RAIN_K = 6          # rain drops spawned per snow flake

# flakes per second per 1000 px of width, wind amplitude px/s
INTENSITIES = [
    (5, 10),    # light
    (11, 18),   # normal
    (26, 30),   # heavy
    (60, 85),   # blizzard
]


def _taper(d):
    t = min(1.0, max(0.0, d / 16.0))
    return t * t * (3 - 2 * t)


class Win(object):
    __slots__ = ("id", "x", "y", "w", "h", "fullscreen")

    def __init__(self, id, x, y, w, h, fullscreen=False):
        self.id, self.x, self.y, self.w, self.h, self.fullscreen = id, x, y, w, h, fullscreen


class Flake(object):
    __slots__ = ("x", "y", "vx", "vy", "size", "alpha", "phase", "sway_amp",
                 "sway_freq", "z", "lump", "ignore_id", "volume", "rain")


class Pile(object):
    def __init__(self, win, now):
        self.x, self.y, self.w = win.x, win.y, win.w
        self.h = [0.0] * self.count(win.w)
        self.slides = []
        self.edge_l = 0.0
        self.edge_r = 0.0
        self.move_accum = 0.0
        self.shake_cooldown = 0.0
        self.last_seen = now
        self.visible = True
        self.active = False   # has snow (skip physics when empty)

    @staticmethod
    def count(w):
        return max(1, int(math.ceil(w / BUCKET)))

    def resize(self, win):
        self.x, self.y, self.w = win.x, win.y, win.w
        n = self.count(win.w)
        if n > len(self.h):
            self.h.extend([0.0] * (n - len(self.h)))
        elif n < len(self.h):
            del self.h[n:]

    def height(self, gx):
        lx = gx - self.x
        if lx < 0 or lx >= self.w or not self.h:
            return 0.0
        i = min(len(self.h) - 1, int(lx / BUCKET))
        return self.h[i] * _taper(min(lx, self.w - lx))

    def add(self, volume, gx, radius):
        n = len(self.h)
        c = int((gx - self.x) // BUCKET)
        total = 0.0
        for k in range(-radius, radius + 1):
            total += radius + 1 - abs(k)
        for k in range(-radius, radius + 1):
            i = c + k
            if 0 <= i < n:
                self.h[i] += (volume / BUCKET) * (radius + 1 - abs(k)) / total
        self.active = True

    def total_volume(self):
        return sum(self.h) * BUCKET


class World(object):
    def __init__(self, monitors):
        """monitors: list of (x, y, width, height)"""
        self.monitors = monitors
        self.intensity = 1
        self.accumulate = True
        self.flakes = []
        self.piles = {}
        self.wins = []          # front-to-back
        self.platforms = []     # (id, y, x0, x1)
        self.time = 0.0
        self.spawn_acc = 0.0
        self.rain = False       # weather mode: rain instead of snow

    def set_rain(self, rain):
        """Switch snow <-> rain (clears the air and refills it with the other kind)."""
        if rain != self.rain:
            self.rain = rain
            self.flakes = []
            self.prefill()

    @property
    def total_width(self):
        return sum(m[2] for m in self.monitors)

    def prefill(self):
        # raindrops fall fast: more of them, but they stay in the air ~1.5 s instead of ~9 s
        n = min(450, int(INTENSITIES[self.intensity][0] * (RAIN_K if self.rain else 1) * self.total_width / 1000 * (1.5 if self.rain else 9)))
        for _ in range(n):
            self.spawn_flake(True)

    def spawn_flake(self, prefill):
        if not self.monitors:
            return
        r = random.uniform(0, self.total_width)
        m = self.monitors[0]
        for mm in self.monitors:
            if r < mm[2]:
                m = mm
                break
            r -= mm[2]
        z = random.random()
        f = Flake()
        f.rain = False
        if self.rain:
            f.x = random.uniform(m[0] - 80, m[0] + m[2] + 80)
            f.y = random.uniform(m[1], m[1] + m[3]) if prefill else m[1] - 24
            f.vx, f.vy = 0.0, 520 + 380 * z
            f.size, f.alpha = 8 + 14 * z, 0.30 + 0.35 * z      # size = streak length
            f.phase = f.sway_amp = f.sway_freq = 0.0
            f.z, f.lump, f.ignore_id, f.volume, f.rain = z, False, 0, 0.0, True
            self.flakes.append(f)
            return
        size = 1.6 + 4.0 * z * z
        f.x = random.uniform(m[0] - 60, m[0] + m[2] + 60)
        f.y = random.uniform(m[1], m[1] + m[3]) if prefill else m[1] - 8
        f.vx, f.vy = 0.0, 45 + 120 * z
        f.size, f.alpha = size, 0.55 + 0.45 * z
        f.phase = random.uniform(0, 2 * math.pi)
        f.sway_amp, f.sway_freq = random.uniform(4, 16), random.uniform(0.6, 1.8)
        f.z, f.lump, f.ignore_id, f.volume = z, False, 0, 0.4 * size * size
        self.flakes.append(f)

    def spawn_lump(self, x, y, vx, vy, volume, ignore_id):
        if len(self.flakes) >= MAX_FLAKES + 300:
            return
        f = Flake()
        f.x, f.y, f.vx, f.vy = x, y, vx, vy
        f.size, f.alpha = min(math.sqrt(volume) * 0.95, 9.0), 1.0
        f.phase = f.sway_amp = f.sway_freq = 0.0
        f.z, f.lump, f.ignore_id, f.volume, f.rain = 1.0, True, ignore_id, volume, False
        self.flakes.append(f)

    def wind(self):
        return INTENSITIES[self.intensity][1] * (
            0.6 * math.sin(self.time * 0.23) + 0.4 * math.sin(self.time * 0.61 + 1.3))

    def step(self, dt):
        if not self.monitors:
            return
        self.time += dt
        self.spawn_acc += INTENSITIES[self.intensity][0] * (RAIN_K if self.rain else 1) * self.total_width / 1000.0 * dt
        while self.spawn_acc >= 1:
            self.spawn_acc -= 1
            if len(self.flakes) < MAX_FLAKES:
                self.spawn_flake(False)

        wind = self.wind()
        max_y = max(m[1] + m[3] for m in self.monitors) + 30
        min_x = min(m[0] for m in self.monitors) - 80
        max_x = max(m[0] + m[2] for m in self.monitors) + 80
        platforms = self.platforms
        piles = self.piles
        accumulate = self.accumulate
        sin = math.sin

        flakes = self.flakes
        i = 0
        while i < len(flakes):
            f = flakes[i]
            prev_y = f.y
            if f.lump:
                f.vy = min(f.vy + 1000 * dt, 1100.0)
                f.vx *= (1 - 0.6 * dt)
            elif f.rain:
                f.vx += (wind * 2.5 - f.vx) * min(1.0, dt * 3)     # slightly slanted rain
            else:
                f.phase += f.sway_freq * dt
                target = wind * (0.4 + 0.8 * f.z) + sin(f.phase) * f.sway_amp
                f.vx += (target - f.vx) * min(1.0, dt * 2)
            f.x += f.vx * dt
            f.y += f.vy * dt

            if f.ignore_id:
                p = piles.get(f.ignore_id)
                if p is None or f.y > p.y + 30:
                    f.ignore_id = 0

            remove = False
            if f.y > prev_y:
                best_surf = float("inf")
                best_pile = None
                fx, fy = f.x, f.y
                for pid, py, x0, x1 in platforms:
                    if fx < x0 or fx > x1 or prev_y > py or fy <= py - 24 or pid == f.ignore_id:
                        continue
                    pile = piles.get(pid)
                    if pile is None:
                        continue
                    surf = py - pile.height(fx)
                    if prev_y <= surf < best_surf and fy > surf:
                        best_surf, best_pile = surf, pile
                if best_pile is not None:
                    if accumulate and not f.rain:
                        best_pile.add(f.volume, fx, 3 + int(math.sqrt(f.volume) / 2) if f.lump else 3)
                    remove = True

            if f.y > max_y:
                remove = True
            if f.x < min_x:
                if f.lump:
                    remove = True
                else:
                    f.x = max_x
            elif f.x > max_x:
                if f.lump:
                    remove = True
                else:
                    f.x = min_x

            if remove:
                flakes[i] = flakes[-1]
                flakes.pop()
            else:
                i += 1

    def set_windows(self, wins, now):
        """wins: list of Win, front-to-back"""
        self.wins = wins
        seen = set()
        for w in wins:
            if w.fullscreen:
                continue
            seen.add(w.id)
            p = self.piles.get(w.id)
            if p is not None:
                dtp = max(0.0, now - p.last_seen)
                dist = abs(w.x - p.x) + abs(w.y - p.y)
                p.move_accum = p.move_accum * (0.85 ** (dtp * 30)) + dist
                p.resize(w)
                p.last_seen = now
                p.visible = True
                if p.move_accum > 90 and now > p.shake_cooldown and p.active:
                    p.shake_cooldown = now + 1.5
                    p.move_accum = 0.0
                    p.slides = [dict(center=len(p.h) // 2, half=len(p.h), ticks=12, acc=0.0, lump_vol=LUMP_VOL * 3)]
            else:
                self.piles[w.id] = Pile(w, now)
        for wid in list(self.piles.keys()):
            if wid not in seen:
                p = self.piles[wid]
                p.visible = False
                if now - p.last_seen > 300:
                    del self.piles[wid]
        self._compute_platforms()

    def _compute_platforms(self):
        out = []
        wins = self.wins
        for i, w in enumerate(wins):
            if w.fullscreen:
                continue
            y = w.y
            cx = w.x + w.w / 2.0
            if any(y <= m[1] + 1 and m[0] <= cx <= m[0] + m[2] for m in self.monitors):
                continue
            segs = [(w.x + 6, w.x + w.w - 6)]
            for j in range(i):
                if not segs:
                    break
                r = wins[j]
                if r.y < y < r.y + r.h:
                    nxt = []
                    for s0, s1 in segs:
                        if r.x + r.w <= s0 or r.x >= s1:
                            nxt.append((s0, s1))
                            continue
                        if r.x > s0:
                            nxt.append((s0, r.x))
                        if r.x + r.w < s1:
                            nxt.append((r.x + r.w, s1))
                    segs = nxt
            for s0, s1 in segs:
                if s1 - s0 > 6:
                    out.append((w.id, y, s0, s1))
        self.platforms = out

    def tick_piles(self, dt=1 / 20.0):
        for pid, pile in list(self.piles.items()):
            if not pile.visible or not pile.active:
                continue
            h = pile.h
            n = len(h)
            if n < 3:
                continue

            if self.rain:       # drifts melt in the rain
                for i in range(n):
                    h[i] = max(0.0, h[i] - (0.08 + 0.05 * h[i]) * dt)

            for _ in range(2):
                for i in range(n - 1):
                    d = h[i] - h[i + 1]
                    if d > REPOSE:
                        t = (d - REPOSE) * 0.3
                        h[i] -= t
                        h[i + 1] += t
                    elif d < -REPOSE:
                        t = (-d - REPOSE) * 0.3
                        h[i] += t
                        h[i + 1] -= t
            s = h[:]
            for i in range(1, n - 1):
                s[i] = h[i] + 0.08 * (h[i - 1] + h[i + 1] - 2 * h[i])
            h[:] = s

            lim = 1.0
            if h[0] > lim:
                d = (h[0] - lim) * 0.5
                h[0] -= d
                pile.edge_l += d * BUCKET
            if h[n - 1] > lim:
                d = (h[n - 1] - lim) * 0.5
                h[n - 1] -= d
                pile.edge_r += d * BUCKET
            top_y = pile.y
            while pile.edge_l >= 6:
                pile.edge_l -= 6
                self.spawn_lump(pile.x - 1, top_y - 1, -random.uniform(8, 30), 0.0, 6.0, 0)
            while pile.edge_r >= 6:
                pile.edge_r -= 6
                self.spawn_lump(pile.x + pile.w + 1, top_y - 1, random.uniform(8, 30), 0.0, 6.0, 0)

            if not pile.slides:
                mi = max(range(n), key=h.__getitem__)
                if h[mi] > MAX_PILE:
                    pile.slides.append(dict(center=mi, half=random.randint(8, 24), ticks=22, acc=0.0, lump_vol=LUMP_VOL))

            k = 0
            while k < len(pile.slides):
                sl = pile.slides[k]
                lo = max(0, sl["center"] - sl["half"])
                hi = min(n - 1, sl["center"] + sl["half"])
                for i in range(lo, hi + 1):
                    u = abs(i - sl["center"]) / (sl["half"] + 1.0)
                    w = 0.35 + 0.65 * (1 - u * u)
                    r = min(h[i], (h[i] * 0.12 + 0.12) * w)
                    h[i] -= r
                    sl["acc"] += r * BUCKET
                while sl["acc"] >= sl["lump_vol"]:
                    sl["acc"] -= sl["lump_vol"]
                    if lo <= hi:
                        bi = random.randint(lo, hi)
                        self.spawn_lump(pile.x + (bi + random.random()) * BUCKET, top_y - h[bi] * 0.6,
                                        random.uniform(-14, 14), random.uniform(0, 40), sl["lump_vol"], pid)
                sl["ticks"] -= 1
                if sl["ticks"] <= 0:
                    pile.slides.pop(k)
                else:
                    k += 1
            if max(h) < 0.02 and not pile.slides:
                pile.active = False

    def shake_all(self):
        for p in self.piles.values():
            if p.active:
                p.slides = [dict(center=len(p.h) // 2, half=len(p.h), ticks=14, acc=0.0, lump_vol=LUMP_VOL * 4)]

    def runs_for(self, index):
        """Drift outline of window #index: list of (x0, x1, [(x, height), ...]) in window-local x."""
        w = self.wins[index]
        pile = self.piles.get(w.id)
        if pile is None or w.fullscreen or not pile.active:
            return []
        h = pile.h
        n = len(h)
        y_test = w.y - 1.5
        cover = [(r.x, r.x + r.w) for r in self.wins[:index] if r.y < y_test < r.y + r.h]
        hs = [0.0] * n
        for i in range(n):
            a, b, c = h[max(0, i - 1)], h[i], h[min(n - 1, i + 1)]
            dl = i * BUCKET + BUCKET / 2
            hs[i] = (a + 2 * b + c) / 4 * _taper(min(dl, w.w - dl))

        def vis(i):
            if hs[i] < 0.3:
                return False
            gx = w.x + (i + 0.5) * BUCKET
            for c0, c1 in cover:
                if c0 <= gx <= c1:
                    return False
            return True

        runs = []
        i = 0
        while i < n:
            if not vis(i):
                i += 1
                continue
            j = i
            while j + 1 < n and vis(j + 1):
                j += 1
            runs.append((i * BUCKET, (j + 1) * BUCKET, [((k + 0.5) * BUCKET, hs[k]) for k in range(i, j + 1)]))
            i = j + 1
        return runs
