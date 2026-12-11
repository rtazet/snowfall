"""Headless test of the simulation: python3 test_core.py"""
import sys
import time
from snowfall_core import World, Win, MAX_PILE

world = World([(0, 0, 1920, 1080)])
world.intensity = 2
world.prefill()
A = Win(1, 100, 200, 800, 400)
B = Win(2, 300, 700, 900, 300)
C = Win(3, 0, 0, 1920, 1080, True)

now = 0.0
dt = 1 / 30.0
max_h = lumps_seen = 0
t0 = time.time()
for f in range(30 * 240):
    now += dt
    world.set_windows([C, A, B] if f > 30 * 230 else [A, B], now)
    world.step(dt)
    world.tick_piles(dt)
    if f % 60 == 0:
        lumps_seen = max(lumps_seen, sum(1 for x in world.flakes if x.lump))
        for p in world.piles.values():
            max_h = max(max_h, max(p.h))
    if f % (30 * 40) == 0:
        print("t=%3ds flakes=%d %s" % (f / 30, len(world.flakes), "  ".join(
            "#%d vol=%.0f" % (k, p.total_volume()) for k, p in world.piles.items())))
world.set_windows([A, B], now + dt)
runs = world.runs_for(0)
fail = []
if not max_h > 5: fail.append("drifts did not grow")
if not max_h < MAX_PILE * 2: fail.append("drift unbounded %.1f" % max_h)
if not lumps_seen > 0: fail.append("no avalanche lumps")
if not runs: fail.append("no drift outline for window A")
print("maxH=%.1f lumps=%d runs(A)=%d cpu=%.1fs for 240 sim-seconds" % (max_h, lumps_seen, len(runs), time.time() - t0))
if fail:
    print("FAIL:", "; ".join(fail))
    sys.exit(1)
print("OK")

# --- rain mode: drops fall, never build drifts, and melt the existing ones
world.set_rain(True)
before = sum(p.total_volume() for p in world.piles.values())
rain_drops = sum(1 for f in world.flakes if f.rain)
for f in range(30 * 120):
    now += dt
    world.set_windows([A, B], now)
    world.step(dt)
    world.tick_piles(dt)
after = sum(p.total_volume() for p in world.piles.values())
print("rain: drops=%d, drift volume %.0f -> %.0f after 120 s" % (sum(1 for f in world.flakes if f.rain), before, after))
if not (rain_drops > 50 and after < before * 0.2):
    print("FAIL: rain mode")
    sys.exit(1)
world.set_rain(False)
print("OK (rain)")
