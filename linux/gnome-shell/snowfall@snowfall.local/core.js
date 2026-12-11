// Snowfall core: pure simulation (no GNOME imports) so it can be tested with plain node.
// Coordinates: stage coordinates, Y grows DOWN. A window's top edge is y = win.y.

export const BUCKET = 3;          // width of one drift column, px
export const MAX_PILE = 13;       // drift height at which a section starts to slide
export const REPOSE = 1.6;        // max height difference of neighbouring columns
export const LUMP_VOL = 30;       // "volume" of one falling lump
export const MAX_FLAKES = 1000;

// flakes per second per 1000 px of width; wind amplitude, px/s
export const INTENSITIES = [
    {rate: 6, wind: 10},    // light
    {rate: 14, wind: 18},   // normal
    {rate: 32, wind: 30},   // heavy
    {rate: 70, wind: 85},   // blizzard
];

const rnd = (a, b) => a + Math.random() * (b - a);
const taper = d => {
    const t = Math.min(1, Math.max(0, d / 16));
    return t * t * (3 - 2 * t);
};

export class Pile {
    constructor(rect, now) {
        this.rect = {...rect};
        this.h = new Float64Array(Pile.count(rect.w));
        this.slides = [];
        this.edgeL = 0;
        this.edgeR = 0;
        this.moveAccum = 0;
        this.shakeCooldown = 0;
        this.lastSeen = now;
        this.visible = true;
    }

    static count(w) {
        return Math.max(1, Math.ceil(w / BUCKET));
    }

    resize(rect) {
        this.rect = {...rect};
        const n = Pile.count(rect.w);
        if (n !== this.h.length) {
            const nh = new Float64Array(n);
            nh.set(this.h.subarray(0, Math.min(n, this.h.length)));
            this.h = nh;
        }
    }

    /** Drift height above the window's top edge at global x */
    height(gx) {
        const lx = gx - this.rect.x;
        if (lx < 0 || lx >= this.rect.w || this.h.length === 0)
            return 0;
        const i = Math.min(this.h.length - 1, Math.floor(lx / BUCKET));
        return this.h[i] * taper(Math.min(lx, this.rect.w - lx));
    }

    add(volume, gx, radius) {
        const n = this.h.length;
        const c = Math.floor((gx - this.rect.x) / BUCKET);
        let total = 0;
        for (let k = -radius; k <= radius; k++)
            total += radius + 1 - Math.abs(k);
        for (let k = -radius; k <= radius; k++) {
            const i = c + k;
            if (i < 0 || i >= n)
                continue;
            this.h[i] += (volume / BUCKET) * (radius + 1 - Math.abs(k)) / total;
        }
    }

    totalVolume() {
        let s = 0;
        for (const v of this.h)
            s += v;
        return s * BUCKET;
    }
}

export class World {
    /**
     * @param {{x:number,y:number,width:number,height:number}[]} monitors
     */
    constructor(monitors) {
        this.monitors = monitors;
        this.intensity = 1;
        this.accumulate = true;
        this.flakes = [];
        this.piles = new Map();
        this.wins = [];           // front-to-back: {id,x,y,w,h,fullscreen}
        this.platforms = [];      // visible top-edge segments: {id,y,x0,x1}
        this.time = 0;
        this.spawnAcc = 0;
        this.onRemove = null;     // callback(flake) when a flake dies
    }

    get totalWidth() {
        return this.monitors.reduce((s, m) => s + m.width, 0);
    }

    prefill() {
        const n = Math.min(700, Math.floor(INTENSITIES[this.intensity].rate * this.totalWidth / 1000 * 9));
        for (let i = 0; i < n; i++)
            this.spawnFlake(true);
    }

    spawnFlake(prefill) {
        if (this.monitors.length === 0)
            return;
        let r = rnd(0, this.totalWidth);
        let m = this.monitors[0];
        for (const mm of this.monitors) {
            if (r < mm.width) {
                m = mm;
                break;
            }
            r -= mm.width;
        }
        const z = Math.random();
        const size = 1.6 + 4.2 * z * z;
        this.flakes.push({
            x: rnd(m.x - 60, m.x + m.width + 60),
            y: prefill ? rnd(m.y, m.y + m.height) : m.y - 8,
            vx: 0, vy: 45 + 120 * z,
            size, alpha: 0.55 + 0.45 * z,
            phase: rnd(0, 2 * Math.PI), swayAmp: rnd(4, 16), swayFreq: rnd(0.6, 1.8),
            z, lump: false, ignoreID: 0, volume: 0.4 * size * size, actor: null,
        });
    }

    spawnLump(x, y, vx, vy, volume, ignoreID) {
        if (this.flakes.length >= MAX_FLAKES + 300)
            return;
        const size = Math.min(Math.sqrt(volume) * 0.95, 9);
        this.flakes.push({
            x, y, vx, vy, size, alpha: 1, phase: 0, swayAmp: 0, swayFreq: 0,
            z: 1, lump: true, ignoreID, volume, actor: null,
        });
    }

    wind() {
        return INTENSITIES[this.intensity].wind *
            (0.6 * Math.sin(this.time * 0.23) + 0.4 * Math.sin(this.time * 0.61 + 1.3));
    }

    /** Move flakes one step (call every frame) */
    step(dt) {
        if (this.monitors.length === 0)
            return;
        this.time += dt;
        this.spawnAcc += INTENSITIES[this.intensity].rate * this.totalWidth / 1000 * dt;
        while (this.spawnAcc >= 1) {
            this.spawnAcc -= 1;
            if (this.flakes.length < MAX_FLAKES)
                this.spawnFlake(false);
        }

        const wind = this.wind();
        const maxY = Math.max(...this.monitors.map(m => m.y + m.height)) + 30;
        const minX = Math.min(...this.monitors.map(m => m.x)) - 80;
        const maxX = Math.max(...this.monitors.map(m => m.x + m.width)) + 80;

        let i = 0;
        while (i < this.flakes.length) {
            const f = this.flakes[i];
            const prevY = f.y;
            if (f.lump) {
                f.vy = Math.min(f.vy + 1000 * dt, 1100);
                f.vx *= (1 - 0.6 * dt);
            } else {
                f.phase += f.swayFreq * dt;
                const target = wind * (0.4 + 0.8 * f.z) + Math.sin(f.phase) * f.swayAmp;
                f.vx += (target - f.vx) * Math.min(1, dt * 2);
            }
            f.x += f.vx * dt;
            f.y += f.vy * dt;

            if (f.ignoreID !== 0) {
                const p = this.piles.get(f.ignoreID);
                if (!p || f.y > p.rect.y + 30)
                    f.ignoreID = 0;
            }

            let remove = false;
            // landing on a drift / window top edge
            if (f.y > prevY) {
                let bestSurf = Infinity;
                let bestPile = null;
                for (const p of this.platforms) {
                    if (f.x < p.x0 || f.x > p.x1 || p.id === f.ignoreID)
                        continue;
                    if (prevY > p.y || f.y <= p.y - 24)
                        continue;
                    const pile = this.piles.get(p.id);
                    if (!pile)
                        continue;
                    const surf = p.y - pile.height(f.x);
                    if (prevY <= surf && f.y > surf && surf < bestSurf) {
                        bestSurf = surf;
                        bestPile = pile;
                    }
                }
                if (bestPile) {
                    if (this.accumulate)
                        bestPile.add(f.volume, f.x, f.lump ? 3 + Math.floor(Math.sqrt(f.volume) / 2) : 3);
                    remove = true;
                }
            }

            if (f.y > maxY)
                remove = true;
            if (f.x < minX) {
                if (f.lump) remove = true; else f.x = maxX;
            } else if (f.x > maxX) {
                if (f.lump) remove = true; else f.x = minX;
            }

            if (remove) {
                if (this.onRemove)
                    this.onRemove(f);
                this.flakes[i] = this.flakes[this.flakes.length - 1];
                this.flakes.pop();
            } else {
                i++;
            }
        }
    }

    /** Feed current windows, front-to-back */
    setWindows(list, now) {
        this.wins = list;
        const seen = new Set();
        for (const w of list) {
            if (w.fullscreen)
                continue;
            seen.add(w.id);
            const rect = {x: w.x, y: w.y, w: w.w, h: w.h};
            let p = this.piles.get(w.id);
            if (p) {
                const dtp = Math.max(0, now - p.lastSeen);
                const dist = Math.abs(rect.x - p.rect.x) + Math.abs(rect.y - p.rect.y);
                p.moveAccum = p.moveAccum * Math.pow(0.85, dtp * 30) + dist;
                p.resize(rect);
                p.lastSeen = now;
                p.visible = true;
                // window is being dragged: shake the snow off
                if (p.moveAccum > 90 && now > p.shakeCooldown && p.h.some(v => v > 1)) {
                    p.shakeCooldown = now + 1.5;
                    p.moveAccum = 0;
                    p.slides = [{center: p.h.length >> 1, half: p.h.length, ticks: 12, acc: 0, lumpVol: LUMP_VOL * 3}];
                }
            } else {
                this.piles.set(w.id, new Pile(rect, now));
            }
        }
        for (const [id, p] of this.piles) {
            if (!seen.has(id)) {
                p.visible = false;
                if (now - p.lastSeen > 300)
                    this.piles.delete(id);
            }
        }
        this._computePlatforms();
    }

    _computePlatforms() {
        const out = [];
        const wins = this.wins;
        for (let i = 0; i < wins.length; i++) {
            const w = wins[i];
            if (w.fullscreen)
                continue;
            const y = w.y;
            const cx = w.x + w.w / 2;
            // window touching the top of the monitor: its drift would be off-screen
            if (this.monitors.some(m => y <= m.y + 1 && cx >= m.x && cx <= m.x + m.width))
                continue;
            let segs = [[w.x + 6, w.x + w.w - 6]];
            for (let j = 0; j < i && segs.length > 0; j++) {
                const r = wins[j];
                if (r.y < y && r.y + r.h > y) {
                    const next = [];
                    for (const s of segs) {
                        if (r.x + r.w <= s[0] || r.x >= s[1]) {
                            next.push(s);
                            continue;
                        }
                        if (r.x > s[0]) next.push([s[0], r.x]);
                        if (r.x + r.w < s[1]) next.push([r.x + r.w, s[1]]);
                    }
                    segs = next;
                }
            }
            for (const s of segs) {
                if (s[1] - s[0] > 6)
                    out.push({id: w.id, y, x0: s[0], x1: s[1]});
            }
        }
        this.platforms = out;
    }

    /** Drift physics: slopes, edges, avalanches (call ~30 times a second) */
    tickPiles() {
        for (const [pid, pile] of this.piles) {
            if (!pile.visible)
                continue;
            const n = pile.h.length;
            if (n < 3)
                continue;
            const h = Float64Array.from(pile.h);

            // angle of repose: too steep snow slides down
            for (let pass = 0; pass < 2; pass++) {
                for (let i = 0; i < n - 1; i++) {
                    const d = h[i] - h[i + 1];
                    if (Math.abs(d) > REPOSE) {
                        const t = (Math.abs(d) - REPOSE) * 0.3;
                        if (d > 0) { h[i] -= t; h[i + 1] += t; } else { h[i] += t; h[i + 1] -= t; }
                    }
                }
            }
            const s = Float64Array.from(h);
            for (let i = 1; i < n - 1; i++)
                s[i] = h[i] + 0.08 * (h[i - 1] + h[i + 1] - 2 * h[i]);
            h.set(s);

            // snow trickles off the window edges
            const lim = 1.0;
            if (h[0] > lim) { const d = (h[0] - lim) * 0.5; h[0] -= d; pile.edgeL += d * BUCKET; }
            if (h[n - 1] > lim) { const d = (h[n - 1] - lim) * 0.5; h[n - 1] -= d; pile.edgeR += d * BUCKET; }
            const topY = pile.rect.y;
            while (pile.edgeL >= 6) {
                pile.edgeL -= 6;
                this.spawnLump(pile.rect.x - 1, topY - 1, -rnd(8, 30), 0, 6, 0);
            }
            while (pile.edgeR >= 6) {
                pile.edgeR -= 6;
                this.spawnLump(pile.rect.x + pile.rect.w + 1, topY - 1, rnd(8, 30), 0, 6, 0);
            }

            // drift too high: avalanche
            if (pile.slides.length === 0) {
                let mi = 0;
                for (let i = 1; i < n; i++)
                    if (h[i] > h[mi]) mi = i;
                if (h[mi] > MAX_PILE) {
                    pile.slides.push({center: mi, half: Math.floor(rnd(8, 25)), ticks: 22, acc: 0, lumpVol: LUMP_VOL});
                }
            }

            // process avalanches: snow leaves the drift and falls as lumps
            let k = 0;
            while (k < pile.slides.length) {
                const sl = pile.slides[k];
                const lo = Math.max(0, sl.center - sl.half);
                const hi = Math.min(n - 1, sl.center + sl.half);
                for (let i = lo; i <= hi; i++) {
                    const u = Math.abs(i - sl.center) / (sl.half + 1);
                    const w = 0.35 + 0.65 * (1 - u * u);
                    const r = Math.min(h[i], (h[i] * 0.12 + 0.12) * w);
                    h[i] -= r;
                    sl.acc += r * BUCKET;
                }
                while (sl.acc >= sl.lumpVol) {
                    sl.acc -= sl.lumpVol;
                    if (lo <= hi) {
                        const bi = lo + Math.floor(Math.random() * (hi - lo + 1));
                        this.spawnLump(pile.rect.x + (bi + Math.random()) * BUCKET, topY - h[bi] * 0.6,
                            rnd(-14, 14), rnd(0, 40), sl.lumpVol, pid);
                    }
                }
                sl.ticks--;
                if (sl.ticks <= 0) pile.slides.splice(k, 1); else k++;
            }
            pile.h = h;
        }
    }

    /** Make all drifts slide off */
    shakeAll() {
        for (const p of this.piles.values())
            p.slides = [{center: p.h.length >> 1, half: p.h.length, ticks: 14, acc: 0, lumpVol: LUMP_VOL * 4}];
    }

    /**
     * Drift outline for window #index in this.wins: array of runs,
     * each run = {x0, pts: [[x, height], ...], x1} in window-local x.
     * Columns covered by windows in front are skipped.
     */
    runsFor(index) {
        const w = this.wins[index];
        const pile = this.piles.get(w.id);
        if (!pile || w.fullscreen)
            return [];
        const n = pile.h.length;
        const yTest = w.y - 1.5;
        const cover = [];
        for (let j = 0; j < index; j++) {
            const r = this.wins[j];
            if (r.y < yTest && r.y + r.h > yTest)
                cover.push(r);
        }
        const hs = new Float64Array(n);
        for (let i = 0; i < n; i++) {
            const a = pile.h[Math.max(0, i - 1)], b = pile.h[i], c = pile.h[Math.min(n - 1, i + 1)];
            const dl = i * BUCKET + BUCKET / 2;
            hs[i] = (a + 2 * b + c) / 4 * taper(Math.min(dl, w.w - dl));
        }
        const vis = i => {
            if (hs[i] < 0.3)
                return false;
            const gx = w.x + (i + 0.5) * BUCKET;
            for (const r of cover)
                if (gx >= r.x && gx <= r.x + r.w)
                    return false;
            return true;
        };
        const runs = [];
        let i = 0;
        while (i < n) {
            if (!vis(i)) { i++; continue; }
            let j = i;
            while (j + 1 < n && vis(j + 1)) j++;
            const pts = [];
            for (let k = i; k <= j; k++)
                pts.push([(k + 0.5) * BUCKET, hs[k]]);
            runs.push({x0: i * BUCKET, x1: (j + 1) * BUCKET, pts});
            i = j + 1;
        }
        return runs;
    }
}
