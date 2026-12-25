"""Area 3, Orbital Grid: worn titanium above a planet's night side. Blue is power, orange is a warning, gold belongs to the defence ring."""
import math
import numpy as np
from meshlib import *

DARK, STEEL, PALE, HULL = '#171c24', '#4a5562', '#c4ced6', '#7d8996'
CELL, CELL_LIT, FOIL = '#2456b8', '#7fb4ff', '#e8b64a'
POWER, WHITE, CITY = '#38a8ff', '#e8f6ff', '#ffb450'
WARN, BLACK, RED = '#ff7a1a', '#0c0d10', '#ff2a2a'
GOLD, GOLD_LIT, BRONZE = '#b07c22', '#ffd878', '#4c3414'


def _rect(w, d, x=0.0, z=0.0):
    return [(x - w / 2, z - d / 2), (x + w / 2, z - d / 2), (x + w / 2, z + d / 2), (x - w / 2, z + d / 2)]


def _poly(n, r, turn=0.0, x=0.0, z=0.0):
    return [(x + r * math.cos(TAU * i / n + turn), z + r * math.sin(TAU * i / n + turn)) for i in range(n)]


def _bar(a, b, r=0.01, seg=4, **kw):
    return tube([a, b], r, seg, **kw)


def _truss(a, b, w, bays, r=0.008, **kw):
    """Three-rail lattice girder from a to b with a zigzag between the rails."""
    a, b = np.asarray(a, float), np.asarray(b, float); d = b - a; d = d / np.linalg.norm(d)
    s = np.cross(d, [0, 1, 0]); s /= np.linalg.norm(s); u = np.cross(s, d); m = M()
    rails = [s * w * 0.5, -s * w * 0.5, u * w * 0.8]
    for q in rails: m.add(_bar(a + q, b + q, r, 4, **kw))
    for i in range(bays):
        p, q = a + (b - a) * i / bays, a + (b - a) * (i + 1) / bays
        for j in range(3): m.add(_bar(p + rails[j], q + rails[(j + 1) % 3], r * 0.7, 3, **kw))
    return m


# ---------------------------------------------------------------- creatures: food
def _panel(w, d, x, z, tilt=0):
    """Solar wing, two cells deep. Paler along the outer edge so it glints when it tumbles."""
    m = slab(_rect(w, d), -0.012, 0.012, col=CELL, gloss=1.0, glow=0.10)
    m.shade(CELL_LIT, 0.8 * (m.v[:, 0] * (1 if x > 0 else -1) > 0))
    return m.turn(z=tilt).move(x, 0, z)


def orbital_satellite_a():  # whole: foil body, two wings, dish
    m = M().add(slab(_poly(6, 0.13), -0.10, 0.12, col=FOIL, gloss=0.9), _panel(0.34, 0.24, 0.31, 0), _panel(0.34, 0.24, -0.31, 0))
    return m.add(lathe([(0.03, 0.12), (0.11, 0.20)], 7, col=PALE, gloss=0.7), _bar((0, 0.12, 0), (0, 0.30, 0), 0.012, 3, col=WHITE, glow=0.6))


def orbital_satellite_b():  # long bus with a pair of wings at one end
    m = M().add(slab(_rect(0.13, 0.52), -0.06, 0.06, col=HULL, gloss=0.8), _panel(0.40, 0.28, 0.27, -0.14, 8), _panel(0.40, 0.28, -0.27, -0.14, -8))
    return m.add(slab(_poly(5, 0.10, z=0.36), -0.06, 0.06, col=FOIL, gloss=0.9), ico(0.05, 0, col=POWER, glow=0.9).move(0, 0.10, 0.16))


def orbital_satellite_c():  # wreck: one snapped wing and a bent boom
    m = M().add(slab(_poly(5, 0.15), -0.09, 0.11, col=FOIL, gloss=0.9), _panel(0.44, 0.26, 0.36, 0.02, 14))
    return m.add(tube(np.array([[-0.10, 0, 0], [-0.30, 0.05, 0.06], [-0.42, 0.0, 0.24]]), 0.018, 3, col=PALE), slab(_rect(0.13, 0.15), -0.012, 0.012, col=CELL_LIT, gloss=1).turn(x=24, z=-30).move(-0.44, 0, 0.32))


def capacitor_cluster():
    m = M().add(slab(_poly(6, 0.30), -0.05, 0.02, col=STEEL, gloss=0.6))
    for i, (x, z, h) in enumerate(((0, 0, 0.44), (0.21, 0.02, 0.32), (-0.12, 0.18, 0.36), (-0.10, -0.19, 0.30))):
        m.add(lathe([(0.095, 0.0), (0.095, h * 0.8), (0.055, h)], 6, col=PALE, gloss=0.8).move(x, 0, z))
        m.add(lathe([(0.102, h * 0.32), (0.102, h * 0.56)], 6, cap=False, col=POWER, glow=1.0).move(x, 0, z))
    return m


# ---------------------------------------------------------------- creatures: tethered
def _tile(seed):
    """Torn armour deck: a stack of three plates with seams, a cut corner and a powered crack. Ends match, so nodes read as one shelf."""
    r = np.random.default_rng(seed); m = M()
    out = [(-0.50, -0.30), (0.50, -0.30), (0.50, 0.24), (0.36, 0.34), (-0.40, 0.34), (-0.50, 0.26)]
    m.add(slab(out, 0, 0.10, 0.02, col=DARK, gloss=0.4))
    for i in range(4):
        for j in range(2):
            if (i, j) == (int(r.integers(0, 4)), 1): continue
            x, z = -0.375 + 0.25 * i, -0.15 + 0.31 * j; h = 0.13 + 0.05 * r.random()
            p = slab(_rect(0.225, 0.265, x, z), 0.09, h, 0.018, col=STEEL, gloss=0.55); p.shade(HULL, 0.8 * smooth(h - 0.03, h, p.v[:, 1])); p.col *= 0.82 + 0.3 * r.random(); m.add(p)
            if r.random() < 0.6: m.add(box(0.10, 0.05, 0.06, 0.2, col=HULL, gloss=0.6).move(x + 0.04, h + 0.02, z - 0.05))
    m.add(tube(curve((-0.5, 0.115, 0.0), (-0.2, 0.12, 0.02 * (-1) ** seed), (0.15, 0.115, -0.02), (0.5, 0.115, 0.0), n=6), 0.014, 4, col=POWER, glow=0.95))
    for x in (-0.38, 0.38): m.add(_bar((x, 0.02, -0.29), (x, -0.16, -0.24), 0.022, 5, col=HULL))
    return m


def tectonic_plate_a(): return _tile(4)
def tectonic_plate_b(): return _tile(11)


def magnetic_pylon():
    """Three claws round a live column. The tallest thing on a deck, so its beam always has an obvious source."""
    m = M().add(lathe([(0.27, 0), (0.27, 0.05), (0.20, 0.09), (0.15, 0.10)], 12, col=DARK, gloss=0.5), lathe([(0.205, 0.085), (0.205, 0.105)], 12, cap=False, col=WARN, glow=0.5))
    m.add(tube([(0, 0.10, 0), (0, 0.45, 0), (0, 0.84, 0)], [0.060, 0.042, 0.022], 7, col=POWER, glow=0.95), ico(0.062, 1, col=WHITE, glow=1).move(0, 0.90, 0))
    for i in range(3):
        c = tube(np.array([[0.20, 0.06, 0], [0.165, 0.34, 0], [0.125, 0.66, 0], [0.060, 0.98, 0]]), [0.055, 0.045, 0.034, 0.012], 5, col=HULL, gloss=0.7)
        c.shade(PALE, 0.7 * smooth(0.4, 1.0, c.v[:, 1])); m.add(c.turn(y=120 * i))
        m.add(box(0.13, 0.10, 0.09, 0.2, col=STEEL, gloss=0.6).move(0.24, 0.05, 0).turn(y=120 * i))
    for y, q in ((0.30, 0.125), (0.50, 0.105), (0.68, 0.082)): m.add(ring(q, 0.022, 0.030, 14, bev=0.2, col='#c47a3a', gloss=0.9).move(0, y, 0))
    return m


# ---------------------------------------------------------------- creatures: dangerous
def fleet_interceptor():
    """Delta fighter, nose +Z. Wings carry black and orange chevrons: striped means dangerous, with or without colour."""
    m = M(); hull = lathe([(0.012, -0.44), (0.085, -0.40), (0.10, -0.12), (0.080, 0.16), (0.045, 0.38), (0.008, 0.52)], 12, col=PALE, gloss=0.8).turn(x=90).scale(1, 0.75, 1)
    if hull.v[np.argmax(np.abs(hull.v[:, 2])), 2] < 0: hull.scale(1, 1, -1)
    hull.shade(STEEL, smooth(0.01, -0.05, hull.v[:, 1])); m.add(hull)
    for s in (-1, 1):
        n = 6
        for i in range(n):  # swept strips from root to tip
            a, b = i / n, (i + 1) / n
            def edge(k): return 0.07 + 0.43 * k, 0.16 - 0.44 * k, -0.34 - 0.10 * k  # x, leading z, trailing z
            (xa, la, ta), (xb, lb, tb) = edge(a), edge(b)
            w = slab([(xa, ta), (xb, tb), (xb, lb), (xa, la)], -0.022 * (1.2 - a), 0.022 * (1.2 - a), 0.004, col=WARN if i % 2 == 0 else BLACK, gloss=0.6, glow=0.30 if i % 2 == 0 else 0)
            m.add(w.scale(s, 1, 1))
        m.add(slab([(0.0, -0.44), (0.012, -0.44), (0.012, -0.24), (0.0, -0.24)], 0, 0.17, col=WARN, gloss=0.6, glow=0.2).turn(z=-18 * s).move(0.10 * s, 0.05, 0))
        e = lathe([(0.052, -0.47), (0.062, -0.42), (0.060, -0.18), (0.034, -0.10)], 10, col=STEEL, gloss=0.7).turn(x=90); e.v[:, 2] = np.where(e.v[:, 2] > 0, -e.v[:, 2], e.v[:, 2]); e.f = e.f if e.volume() > 0 else [q[::-1] for q in e.f]
        m.add(e.move(0.115 * s, 0.0, 0)); m.add(ico((0.046, 0.046, 0.030), 1, col='#ffd08a', glow=1).move(0.115 * s, 0, -0.475))
        fl = spike(0.040, 0.26, 7, col=WARN, glow=1).turn(x=-90).move(0.115 * s, 0, -0.48); fl.shade('#fff0c0', smooth(-0.56, -0.48, fl.v[:, 2])); m.add(fl)
        m.add(_bar((0.30 * s, -0.03, -0.10), (0.30 * s, -0.03, 0.18), 0.012, 5, col=STEEL))
    m.add(ball((0.045, 0.042, 0.11), 10, 6, col='#0b2338', gloss=1).move(0, 0.065, 0.14), box(0.03, 0.03, 0.16, 0.2, col=RED, glow=0.8).move(0, 0.085, -0.14))
    return m


def emp_mine():
    """Banded sphere with contact horns. Bands and horns both say keep away; the red eye is the fuse."""
    m = M(); seg = 24; b = ball(0.27, seg, 12, col=BLACK, gloss=0.8); a = np.arctan2(b.v[:, 2], b.v[:, 0]); lat = np.abs(b.v[:, 1])
    band = (np.floor((a / TAU + 1) * 12 + 0.25 + b.v[:, 1] * 6) % 2 < 1) * (lat < 0.17); b.shade(WARN, band * 1.0); b.glow = band * 0.45; m.add(b)
    m.add(ring(0.30, 0.050, 0.060, 24, bev=0.3, col=STEEL, gloss=0.7), ring(0.327, 0.010, 0.026, 24, col=POWER, glow=1))
    m.add(lathe([(0.115, 0.235), (0.115, 0.285), (0.085, 0.295)], 12, col=PALE, gloss=0.8), ball((0.075, 0.045, 0.075), 12, 5, col=RED, glow=1).move(0, 0.292, 0))
    dirs = [(math.cos(TAU * i / 8), 0.0, math.sin(TAU * i / 8)) for i in range(8)] + [(0.62 * math.cos(TAU * (i + 0.5) / 5), 0.78 * s, 0.62 * math.sin(TAU * (i + 0.5) / 5)) for i in range(5) for s in (-1, 1)]
    for d in dirs:
        d = np.array(d) / np.linalg.norm(d); base = d * (0.31 if abs(d[1]) < 0.1 else 0.25)
        m.add(lathe([(0.038, 0), (0.030, 0.05), (0.016, 0.07), (0.013, 0.14)], 6, col=HULL, gloss=0.7).turn(aim(d)).move(base), ico(0.026, 0, col=RED, glow=0.95).move(base + d * 0.155))
    return m


# ---------------------------------------------------------------- boss
def planetary_aegis_grid():
    """The gold ring of the target picture: eight armoured arcs that close on the core as it weakens."""
    parts = {}
    c = M().add(lathe([(0.07, -0.10), (0.125, -0.07), (0.135, 0.0), (0.12, 0.05), (0.085, 0.075)], 24, col=BRONZE, gloss=0.8), lathe([(0.088, 0.070), (0.088, 0.090), (0.062, 0.092), (0.055, 0.078)], 24, col=GOLD_LIT, gloss=1), ball((0.060, 0.038, 0.060), 20, 8, col='#fff0b8', glow=1).move(0, 0.078, 0))
    for i in range(12): c.add(box(0.016, 0.075, 0.030, 0.2, col=GOLD, gloss=0.9).move(0.134, -0.01, 0).turn(y=30 * i), box(0.006, 0.050, 0.012, 0.2, col=POWER, glow=1).move(0.137, -0.01, 0).turn(y=30 * i + 15))
    parts['core'] = (c, (0, 0, 0))
    g = ring(0.205, 0.030, 0.026, 64, bev=0.25, col=GOLD, gloss=0.95); g.add(ring(0.205, 0.008, 0.030, 64, bev=0.1, col=POWER, glow=1))
    for i in range(16): g.add(box(0.044, 0.036, 0.016, 0.2, col=BRONZE, gloss=0.7).move(0.205, 0, 0).turn(y=22.5 * i))
    parts['ring_0'] = (g, (0, 0, 0))
    h = ring(0.168, 0.012, 0.016, 48, bev=0.2, col=GOLD_LIT, gloss=1)
    for i in range(6): h.add(ico(0.014, 0, col=WHITE, glow=1).move(0.168, 0, 0).turn(y=60 * i))
    parts['gimbal_1'] = (h, (0, 0, 0))
    for i in range(8):
        a = math.radians(45 * i); m = M()
        m.add(ring(0.40, 0.105, 0.070, 10, -19.5, 19.5, 0.28, col=GOLD, gloss=0.95), ring(0.40, 0.046, 0.084, 10, -17, 17, 0.15, col=BRONZE, gloss=0.6), ring(0.350, 0.008, 0.050, 10, -18, 18, 0.1, col=POWER, glow=0.9))
        for k, q in enumerate((-13, -6.5, 0, 6.5, 13)):  # ribs over lit machinery
            m.add(box(0.112, 0.020, 0.012, 0.2, col=GOLD_LIT, gloss=1).move(0.40, 0.040, 0).turn(y=q))
            if k < 4: m.add(box(0.028, 0.010, 0.018, 0.2, col=POWER if k % 2 else CITY, glow=0.95).move(0.40, 0.044, 0).turn(y=q + 3.25))
        for q in (-18, 18): m.add(box(0.130, 0.105, 0.030, 0.2, col=GOLD, gloss=0.9).move(0.40, 0, 0).turn(y=q))
        m.add(lathe([(0.030, 0), (0.034, 0.022), (0.020, 0.030)], 12, col=BRONZE, gloss=0.8).move(0.40, 0.045, 0), ball((0.019, 0.012, 0.019), 10, 5, col='#fff0b8', glow=1).move(0.40, 0.076, 0))
        for z in (-0.045, 0.045): m.add(_bar((0.452, 0.0, z), (0.53, 0.0, z * 1.2), 0.009, 6, col=PALE, gloss=0.8))  # guns
        m.add(_bar((0.30, 0, 0), (0.35, 0, 0), 0.012, 5, col=BRONZE)); m.turn(y=-45 * i)
        parts[f'seg_{i}'] = (m, (0.40 * math.cos(a), 0, 0.40 * math.sin(a)))
    return parts


def orbital_core_reactor():
    """What the ring was guarding: a white-blue heart in three spinning cages, with vanes that glow at the root."""
    parts = {}
    k = ico(0.115, 3, col=POWER, glow=0.95); d1, d2 = cells(k.v, 17, 5); k.shade(WHITE, smooth(0.35, 0.0, d1)); k.shade('#0a3a80', 0.8 * smooth(0.09, 0.0, d2 - d1)); k.sway[:] = 0.6; k.phase[:] = np.clip(d1, 0, 1)
    parts['core'] = (k, (0, 0, 0))
    for i, (r, w) in enumerate(((0.165, 0.020), (0.200, 0.017), (0.236, 0.022))):
        g = ring(r, w, w * 1.5, 48, bev=0.25, col=PALE if i != 1 else STEEL, gloss=0.9); g.add(ring(r, w * 0.3, w * 1.7, 48, bev=0.1, col=POWER, glow=1))
        for j in range(4): g.add(box(w * 2.2, w * 2.4, w * 1.8, 0.2, col=GOLD, gloss=0.9).move(r, 0, 0).turn(y=90 * j + 20 * i))
        parts[f'gimbal_{i}' if i else 'ring_0'] = (g, (0, 0, 0))
    for i in range(6):
        a = math.radians(60 * i); m = M()
        v = slab([(0.27, -0.045), (0.36, -0.075), (0.50, -0.030), (0.50, 0.030), (0.36, 0.075), (0.27, 0.045)], -0.022, 0.022, 0.012, col=HULL, gloss=0.8); v.shade(PALE, smooth(0.30, 0.5, v.v[:, 0])); m.add(v)
        m.add(slab([(0.29, -0.018), (0.45, -0.010), (0.45, 0.010), (0.29, 0.018)], -0.030, 0.030, col=POWER, glow=1), box(0.05, 0.075, 0.12, 0.2, col=GOLD, gloss=0.9).move(0.275, 0, 0))
        for z in (-0.050, 0.050): m.add(box(0.075, 0.056, 0.012, 0.2, col=STEEL, gloss=0.7).move(0.37, 0, z))
        m.add(ico(0.017, 0, col=RED, glow=1).move(0.505, 0, 0)); m.turn(y=-60 * i)
        parts[f'seg_{i}'] = (m, (0.36 * math.cos(a), 0, 0.36 * math.sin(a)))
    for i in range(3):
        a = math.radians(120 * i + 30); o = (0.315 * math.cos(a), 0.09, 0.315 * math.sin(a))
        parts[f'orbit_{i}'] = (M().add(ico(0.026, 1, col=WHITE, glow=1), ring(0.040, 0.010, 0.014, 16, col=GOLD, gloss=0.9)).move(*o), o)
    return parts


# ---------------------------------------------------------------- scenery
def prop_solar_array():
    """Broken station wing: a lattice boom, six panels, one torn away."""
    m = _truss((-0.5, 0.20, 0), (0.5, 0.26, 0), 0.05, 9, 0.007, col=HULL)
    for i, x in enumerate((-0.36, -0.10, 0.16)):
        for s in (-1, 1):
            if (i, s) == (2, 1): continue
            p = slab(_rect(0.20, 0.30), -0.006, 0.006, col=DARK, gloss=1); m.add(p.turn(x=10 * s).move(x, 0.22 + 0.015 * i, 0.20 * s))
            for k in range(2):
                for q in range(3): m.add(slab(_rect(0.088, 0.088, -0.048 + 0.096 * k, -0.097 + 0.097 * q), 0.006, 0.012, col=CELL if (k + q) % 2 else '#2f63c4', gloss=1).turn(x=10 * s).move(x, 0.22 + 0.015 * i, 0.20 * s))
    m.add(slab([(-0.09, -0.12), (0.10, -0.10), (0.04, 0.02), (0.09, 0.12), (-0.08, 0.10)], -0.006, 0.006, col=CELL, gloss=1).turn(x=38, z=22).move(0.30, 0.10, 0.25))
    m.add(lathe([(0.07, 0), (0.06, 0.05), (0.025, 0.08), (0.02, 0.22)], 8, col=STEEL, gloss=0.6).move(-0.02, 0, 0), ico(0.02, 0, col=CITY, glow=1).move(0.5, 0.28, 0))
    return m


def prop_control_tower():
    m = M().add(lathe([(0.20, 0), (0.18, 0.06), (0.10, 0.10), (0.09, 0.52), (0.15, 0.60)], 8, col=STEEL, gloss=0.5), lathe([(0.21, 0.60), (0.24, 0.66), (0.24, 0.74), (0.19, 0.80)], 8, col=HULL, gloss=0.6))
    for i in range(8):
        for k in (-1, 1): m.add(box(0.012, 0.045, 0.060, 0.1, col=CITY, glow=0.95).move(0.224, 0.70, 0.040 * k).turn(y=45 * i + 22.5))
        if i % 2 == 0: m.add(box(0.03, 0.50, 0.03, 0.2, col=DARK).move(0.105, 0.32, 0).turn(y=45 * i + 22.5))
    m.add(lathe([(0.06, 0.80), (0.05, 0.86)], 8, col=STEEL), _bar((0, 0.85, 0), (0, 1.0, 0), 0.008, 4, col=PALE), ico(0.03, 0, col=RED, glow=1).move(0, 1.0, 0), slab(_poly(8, 0.15), 0.79, 0.806, col=CITY, glow=0.7), slab(_poly(8, 0.125), 0.79, 0.815, col=HULL), _bar((0.09, 0.80, 0.05), (0.09, 0.92, 0.05), 0.006, 3, col=PALE))
    return m


def prop_city_block():
    """Roofs and lit streets of a deck town, seen from orbit height."""
    m = M().add(slab(_rect(1.0, 1.0), 0, 0.03, 0.01, col=STEEL, gloss=0.3)); r = np.random.default_rng(12)
    for i in range(5):
        for j in range(5):
            x, z = -0.38 + 0.19 * i, -0.38 + 0.19 * j; h = 0.06 + 0.30 * r.random() ** 2 * (1.2 - math.hypot(x, z)); w = 0.10 + 0.045 * r.random()
            b = slab(_rect(w, 0.14, x, z), 0.02, 0.03 + h, 0.01, col=PALE if r.random() < 0.35 else HULL, gloss=0.4); b.col *= 0.7 + 0.4 * r.random(); m.add(b)
            if r.random() < 0.7: m.add(slab(_rect(w * 0.35, 0.05, x - w * 0.15, z + 0.03), 0.03 + h, 0.045 + h, col=CITY, glow=0.9 * (0.5 + 0.5 * r.random())))
    for q in (-0.285, -0.095, 0.095, 0.285): m.add(slab(_rect(0.96, 0.010, 0, q), 0.03, 0.036, col=CITY, glow=0.8), slab(_rect(0.010, 0.96, q, 0), 0.03, 0.036, col=CITY, glow=0.6))
    return m


def prop_pipe_run():
    m = M()
    for i, (z, r, c) in enumerate(((-0.14, 0.055, STEEL), (0.0, 0.075, HULL), (0.15, 0.045, '#8a5a34'))):
        m.add(tube([(-0.5, 0.11, z), (0.5, 0.11, z)], r, 9, col=c, gloss=0.6))
        for x in (-0.34, 0.0, 0.34): m.add(tube([(x - 0.022, 0.11, z), (x + 0.022, 0.11, z)], r * 1.25, 9, col=DARK, gloss=0.6))
        if i == 1: m.add(*[box(0.05, 0.02, 0.03, 0.2, col=POWER, glow=0.9).move(x, 0.185, 0) for x in (-0.17, 0.17)])
    for x in (-0.42, 0.18): m.add(box(0.06, 0.09, 0.44, 0.15, col=DARK).move(x, 0.045, 0))
    return m.add(lathe([(0.035, 0), (0.035, 0.03), (0.065, 0.03), (0.065, 0.045)], 10, col=WARN, gloss=0.6).move(0.34, 0.18, 0))


def prop_antenna_farm():
    m = M().add(slab(_poly(8, 0.40), 0, 0.05, 0.015, col=STEEL, gloss=0.4))
    for x, z, s, t in ((0.0, -0.02, 1.0, 14), (0.26, 0.16, 0.6, 24), (-0.25, 0.18, 0.55, 10)):
        d = lathe([(0.02, 0), (0.11, 0.03), (0.19, 0.09), (0.23, 0.16), (0.222, 0.162), (0.18, 0.10), (0.10, 0.043), (0.01, 0.018)], 16, col=PALE, gloss=0.6); d.add(_bar((0, 0.02, 0), (0, 0.20, 0), 0.008, 4, col=STEEL), ico(0.020, 0, col=POWER, glow=1).move(0, 0.21, 0))
        m.add(d.scale(s).turn(x=t).move(x, 0.05 + 0.22 * s, z), _bar((x, 0.04, z), (x, 0.06 + 0.22 * s, z), 0.028 * s, 6, col=HULL))
    for i in range(6): a = TAU * i / 6; m.add(_bar((0.33 * math.cos(a), 0.05, 0.33 * math.sin(a)), (0.33 * math.cos(a), 0.17 + 0.05 * (i % 3), 0.33 * math.sin(a)), 0.007, 3, col=PALE))
    return m


def prop_docking_arm():
    m = M().add(slab(_poly(8, 0.17, x=-0.34), 0, 0.12, 0.02, col=STEEL, gloss=0.5), lathe([(0.10, 0.12), (0.10, 0.20), (0.07, 0.22)], 12, col=HULL, gloss=0.7).move(-0.34, 0, 0))
    m.add(_truss((-0.30, 0.22, 0), (0.12, 0.38, 0), 0.075, 5, 0.010, col=HULL), ball(0.055, 12, 8, col=WARN, gloss=0.7).move(0.12, 0.40, 0), _truss((0.14, 0.38, 0), (0.42, 0.16, 0), 0.055, 4, 0.009, col=HULL))
    for s in (-1, 1): m.add(tube(curve((0.42, 0.16, 0.02 * s), (0.50, 0.13, 0.09 * s), (0.52, 0.03, 0.05 * s), n=5), [0.022, 0.020, 0.016, 0.012, 0.004], 5, col=PALE, gloss=0.8))
    for i in range(8): m.add(slab(_rect(0.034, 0.05), 0, 0.006, col=WARN if i % 2 else BLACK, glow=0.2 if i % 2 else 0).move(0.155, 0.118, 0).turn(y=45 * i).move(-0.34, 0, 0))
    return m


def prop_shuttle_wreck():
    """Civil shuttle, split across the middle, cabin lights still on."""
    m = M(); prof = [(0.05, -0.44), (0.12, -0.40), (0.135, -0.22), (0.13, -0.04)]
    aft = lathe(prof, 14, col=PALE, gloss=0.6); fore = lathe([(0.13, 0.0), (0.13, 0.18), (0.10, 0.32), (0.04, 0.42)], 14, col=PALE, gloss=0.6)
    for p in (aft, fore): p.shade('#3a3f48', 0.7 * smooth(0.0, 0.5, fbm(p.v, 7, 3))); p.turn(x=90)
    aft.add(slab([(0.10, -0.10), (0.42, 0.20), (0.42, 0.34), (0.10, 0.30)], -0.012, 0.012, col=HULL, gloss=0.6), slab([(-0.10, -0.02), (-0.30, 0.16), (-0.24, 0.30), (-0.10, 0.30)], -0.012, 0.012, col=HULL, gloss=0.6))
    m.add(aft.turn(z=9).move(-0.04, 0.12, 0), fore.turn(y=24, z=-14).move(0.09, 0.09, -0.02))
    for i in range(4): m.add(ico(0.014, 0, col=CITY, glow=1).move(0.10 + 0.03 * i, 0.20 - 0.01 * i, 0.08 + 0.06 * i))
    r = np.random.default_rng(3)
    for i in range(12): a, q = TAU * r.random(), 0.16 + 0.28 * r.random(); m.add(box(0.05 * r.random() + 0.02, 0.012, 0.05, 0.2, col=HULL if i % 3 else WARN).turn(*(r.random(3) * 60)).move(q * math.cos(a), 0.02, q * math.sin(a)))
    return m


def _bulwark(seed, crack=0.0):
    """Ship-hull wall. X runs along it and both ends match, so copies join. A weak one glows orange through burst plates."""
    m = M(); r = np.random.default_rng(seed); n = 5
    m.add(slab(_rect(1.0, 0.26), 0, 0.34, 0.02, col=DARK, gloss=0.4), slab(_rect(1.0, 0.13), 0.33, 0.40, 0.02, col=STEEL, gloss=0.6))
    for s in (-1, 1):
        for i in range(n):
            x = -0.4 + 0.2 * i; burst = crack and r.random() < crack; h = 0.27 + 0.03 * r.random()
            p = box(0.180, h, 0.050, 0.25, col=HULL if (i + seed) % 2 else STEEL, gloss=0.6); p.col *= 0.8 + 0.3 * r.random()
            if burst: p.turn(x=-16 * s, z=float(r.integers(-9, 9))); m.add(slab(_rect(0.15, 0.04, x, 0.128 * s), 0.05, 0.31, col=WARN, glow=0.95))
            m.add(p.move(x, 0.165, (0.150 + 0.03 * bool(burst)) * s))
            if not burst and i % 2: m.add(box(0.09, 0.022, 0.012, 0.2, col=CITY if s > 0 else POWER, glow=0.95).move(x, 0.24, 0.178 * s))
    for i in range(4): m.add(box(0.045, 0.40, 0.36, 0.2, col=DARK, gloss=0.5).move(-0.3 + 0.2 * i, 0.20, 0))
    m.add(slab(_rect(1.0, 0.030), 0.40, 0.415, col=WARN if crack else POWER, glow=0.9))
    for x in (-0.2, 0.2): m.add(lathe([(0.04, 0.40), (0.04, 0.45), (0.025, 0.46)], 8, col=HULL).move(x, 0, 0.03))
    return m


def wall_a(): return _bulwark(2)
def wall_b(): return _bulwark(7)
def wall_weak(): return _bulwark(5, 0.6)


P = dict(base=True)
ASSETS = {
    'orbital_satellite_a': ('food', orbital_satellite_a, dict(ao=False)), 'orbital_satellite_b': ('food', orbital_satellite_b, dict(ao=False)), 'orbital_satellite_c': ('food', orbital_satellite_c, dict(ao=False)),
    'capacitor_cluster': ('food', capacitor_cluster, {}),
    'tectonic_plate_a': ('normal', tectonic_plate_a, P), 'tectonic_plate_b': ('normal', tectonic_plate_b, P), 'magnetic_pylon': ('normal', magnetic_pylon, P),
    'fleet_interceptor': ('hazard', fleet_interceptor, {}), 'emp_mine': ('hazard', emp_mine, {}),
    'planetary_aegis_grid': ('boss', planetary_aegis_grid, {}), 'orbital_core_reactor': ('boss', orbital_core_reactor, {}),
    'prop_solar_array': ('landmark', prop_solar_array, P), 'prop_control_tower': ('landmark', prop_control_tower, P), 'prop_city_block': ('landmark', prop_city_block, P),
    'prop_pipe_run': ('landmark', prop_pipe_run, P), 'prop_antenna_farm': ('landmark', prop_antenna_farm, P), 'prop_docking_arm': ('landmark', prop_docking_arm, P),
    'prop_shuttle_wreck': ('landmark', prop_shuttle_wreck, P), 'wall_a': ('landmark', wall_a, P), 'wall_b': ('landmark', wall_b, P), 'wall_weak': ('landmark', wall_weak, P),
}
