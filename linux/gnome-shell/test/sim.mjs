// Headless test of the simulation: node linux/test/sim.mjs
import {World, MAX_PILE} from '../snowfall@snowfall.local/core.js';

const world = new World([{x: 0, y: 0, width: 1920, height: 1080}]);
world.intensity = 2;
let removed = 0;
world.onRemove = () => removed++;
world.prefill();

// A (front, upper) hangs over B (behind, lower)
const A = {id: 1, x: 100, y: 200, w: 800, h: 400, fullscreen: false};
const B = {id: 2, x: 300, y: 700, w: 900, h: 300, fullscreen: false};
const C = {id: 3, x: 0, y: 0, w: 1920, h: 1080, fullscreen: true};  // fullscreen: must be ignored for piles

let now = 0, lumpsSeen = 0, maxH = 0, slides = 0;
const dt = 1 / 60;
for (let f = 0; f < 60 * 240; f++) {
    now += dt;
    world.setWindows(f > 60 * 230 ? [C, A, B] : [A, B], now);
    world.step(dt);
    if (f % 2 === 0) world.tickPiles();
    if (f % 120 === 0) {
        const l = world.flakes.filter(x => x.lump).length;
        lumpsSeen = Math.max(lumpsSeen, l);
        for (const p of world.piles.values()) {
            maxH = Math.max(maxH, ...p.h);
            slides += p.slides.length;
        }
    }
    if (f % (60 * 40) === 0) {
        const s = [...world.piles].map(([id, p]) => `#${id} vol=${p.totalVolume().toFixed(0)} max=${Math.max(...p.h).toFixed(1)}`).join('  ');
        console.log(`t=${(f / 60).toFixed(0)}s flakes=${world.flakes.length} ${s}`);
    }
}
const runsA = world.runsFor(1);
const fail = [];
if (!(maxH > 5)) fail.push('drifts did not grow');
if (!(maxH < MAX_PILE * 2)) fail.push('drift grew unbounded: ' + maxH);
if (!(lumpsSeen > 0)) fail.push('no avalanche lumps were seen');
if (world.flakes.length > 1100) fail.push('too many flakes');
if (removed === 0) fail.push('nothing removed');
if (world.platforms.some(p => p.id === 3)) fail.push('fullscreen window has platform');
console.log(`maxH=${maxH.toFixed(1)} lumpsSeen=${lumpsSeen} slidesSeen=${slides} removed=${removed} platforms=${world.platforms.length} runs(B)=${runsA.length}`);
if (fail.length) { console.log('FAIL:', fail.join('; ')); process.exit(1); }
console.log('OK');
