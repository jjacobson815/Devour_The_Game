"""Area 2, Abyssal Biosphere: blue-black water, cyan life, orange vents. Animals are curved and wet; the machine is hard-edged and pale."""
import math
import numpy as np
from meshlib import *

ROCK, ROCK_LIT, EMBER, FLAME = '#1c2733', '#40586a', '#ff5a14', '#ffc04a'
CYAN, PALE, DEEP = '#22d3e8', '#c9fbff', '#0c2a44'
CORAL, CORAL_LIT, FLESH = '#6b3aa0', '#d86ad0', '#4a1030'
STEEL, WHITE, WARN = '#3a4650', '#a9b6be', '#ff7a10'
BONE = '#c8ccb8'


# ---------------------------------------------------------------- creatures
def _krill(x, y, z, s, yaw, ph, col=CYAN):
    """One krill, head toward +Z: flared tail, arched body, a bright gut. 26 triangles, because a screen holds thousands."""
    p = np.array([[0, -0.03, -0.62], [0, 0.0, -0.40], [0, 0.07, 0.05], [0, 0.03, 0.34], [0, -0.03, 0.52]])
    t = tube(p, [0.14, 0.035, 0.125, 0.095, 0.015], 3, col=col, gloss=0.8, clear=0.15)
    t.v[t.v[:, 2] < -0.5, 1] *= 0.25  # the tail is a flat fan
    t.shade('#8af0f0', 0.8 * smooth(0.1, 0.5, t.v[:, 2])); t.glow = 0.05 + 0.40 * np.exp(-((t.v[:, 2] - 0.05) / 0.16) ** 2)
    t.sway = np.clip(0.45 - t.v[:, 2], 0, 1); t.phase = np.full(len(t.v), ph)
    return t.scale(s).turn(y=yaw).move(x, y, z)


def _shoal(places, col):
    m = M()
    for i, (x, y, z, s, yaw) in enumerate(places): m.add(_krill(x, y, z, s, yaw, i * 0.17 % 1, col))
    return m


def schooling_krill_a():  # arrowhead
    return _shoal([(0, 0.04, 0.52, 0.46, 0), (-0.28, 0, 0.18, 0.4, 7), (0.27, 0.06, 0.10, 0.42, -8), (-0.05, -0.05, -0.12, 0.36, 3), (0.42, -0.02, -0.34, 0.34, -10), (-0.40, 0.05, -0.36, 0.36, 9)], '#1698b4')


def schooling_krill_b():  # bending ribbon
    return _shoal([(0.20, 0, 0.62, 0.40, -24), (0.02, 0.05, 0.30, 0.44, -14), (-0.12, -0.03, -0.04, 0.42, 0), (0.12, 0.05, -0.14, 0.32, 4), (-0.08, 0, -0.42, 0.38, 16), (0.10, 0.03, -0.72, 0.32, 26)], '#1fa892')


def schooling_krill_c():  # loose pair and stragglers
    return _shoal([(-0.18, 0.05, 0.36, 0.52, 5), (0.22, -0.02, 0.22, 0.48, -6), (-0.32, 0, -0.22, 0.34, 14), (0.06, 0.05, -0.32, 0.38, -2), (0.38, 0.02, -0.46, 0.30, -14)], '#2f7fc4')


def vent_pyrite():
    r = np.random.default_rng(21); m = M()
    big = [(0, 0, 0, 0.46, (12, 20, 6)), (0.28, 0.06, 0.10, 0.32, (30, 48, 12)), (-0.26, 0.08, 0.08, 0.30, (-18, 70, 24)), (0.04, 0.24, -0.14, 0.28, (24, 10, 40)), (0.02, 0.10, 0.30, 0.26, (-30, 34, 8)), (-0.12, -0.04, -0.32, 0.24, (8, 60, 32))]
    for i, (x, y, z, s, a) in enumerate(big):
        b = box(s, s * (0.9 + 0.2 * r.random()), s, 0.07, col='#d9a83a' if i % 2 else '#b98422', gloss=1.0)
        b.shade('#ffd873', 0.5 * smooth(0.0, s * 0.5, b.v[:, 1])); m.add(b.turn(*a).move(x, y, z))
    for i in range(9):  # small cubes growing on the faces
        a = i * 2.4; q = 0.30 + 0.12 * r.random(); s = 0.07 + 0.07 * r.random()
        m.add(box(s, s, s, 0.08, col='#ffd76a', gloss=1.0, glow=0.12).turn(*(r.random(3) * 80)).move(q * math.cos(a), 0.16 * r.random() + 0.05, q * math.sin(a)))
    m.add(ico(0.20, 1, col=EMBER, glow=0.9).move(0, -0.06, 0.02), ico(0.12, 1, col=EMBER, glow=0.9).move(0.2, -0.05, -0.18))
    return m


def _vault(seed, arcs, holes):
    """Barrel vault of coral ribs tied by cross struts, so windows show from above. Both ends finish at the same height
    and depth, so copies side by side join into one wall."""
    r = np.random.default_rng(seed); m = M(); lines = []
    for hi, z in arcs:
        p = curve((-0.52, 0, z * 0.8), (-0.27, hi * 0.72, z * 1.25), (0, hi, z), (0.27, hi * 0.72, z * 0.8), (0.52, 0, z * 0.8), n=8); lines.append(p)
        t = tube(p, 0.044 + 0.014 * np.sin(np.arange(8) * 1.9 + seed + z * 9), 6, col=CORAL, gloss=0.5)
        t.shade(CORAL_LIT, 0.75 * smooth(0.0, 0.05, t.v[:, 1] - np.interp(t.v[:, 0], p[:, 0], p[:, 1]))); t.speck(0.25, 9, seed); m.add(t)
    for a, b in zip(lines, lines[1:]):
        for i in range(holes):
            k = 1 + (i * 6) // holes + (i % 2); q = min(k + int(r.integers(0, 2)), 6)
            mid = (a[k] + b[q]) / 2 + [0.03 * (-1) ** i, 0.035, 0]
            m.add(tube(np.array([a[k], mid, b[q]]), [0.040, 0.020, 0.040], 5, col='#8a48b8', gloss=0.4))
            m.add(ico(0.024 + 0.016 * r.random(), 0, col=CYAN, glow=0.95).move(a[k] + [0, 0.05, 0]))
    return m


def coral_membrane_a(): return _vault(31, [(0.30, -0.24), (0.42, 0.0), (0.28, 0.24)], 4)
def coral_membrane_b(): return _vault(47, [(0.36, -0.26), (0.26, -0.08), (0.38, 0.10), (0.22, 0.27)], 3)


def coral_membrane_c():
    m = _vault(59, [(0.26, -0.20), (0.24, 0.16)], 5)
    for x, h, s in ((-0.22, 0.34, 1), (0.06, 0.42, -1), (0.30, 0.30, 1)):  # branching tips
        m.add(tube(curve((x, 0.18, 0), (x + 0.03 * s, h * 0.8, 0.02), (x + 0.09 * s, h + 0.12, 0.05), n=5), [0.042, 0.034, 0.028, 0.022, 0.014], 5, col=CORAL_LIT, gloss=0.5),
              tube(curve((x + 0.03 * s, h * 0.72, 0.02), (x - 0.06 * s, h + 0.06, -0.04), n=4), [0.028, 0.022, 0.018, 0.012], 5, col=CORAL_LIT, gloss=0.5), ico(0.022, 0, col=PALE, glow=1).move(x + 0.09 * s, h + 0.12, 0.05))
    return m


def armored_isopod():
    m = M(); n = 8
    for i in range(n):  # overlapping plates, widest at the middle, each with a lit back edge
        k = i / (n - 1); z = 0.34 - k * 0.72; w = 0.27 * math.sin(math.pi * (0.18 + 0.70 * k)) ** 0.7 + 0.03
        p = ball((w, w * 0.62, 0.085), 10, 5, col='#5c5278', gloss=0.75)
        p.v[:, 1] = np.maximum(p.v[:, 1], -w * 0.16); p.v[:, 2] -= 0.05 * np.abs(p.v[:, 0]) / w
        p.shade('#a494c0', smooth(w * 0.25, w * 0.6, p.v[:, 1])); p.shade('#3a2c58', smooth(0.02, 0.07, p.v[:, 2]))
        m.add(p.move(0, 0.10, z))
    h = ball((0.135, 0.10, 0.09), 8, 4, col='#7a6a9a', gloss=0.8).move(0, 0.08, 0.41); m.add(h)
    for s in (-1, 1):
        m.add(ico((0.036, 0.028, 0.05), 0, col=WARN, glow=0.95).move(0.09 * s, 0.13, 0.45))
        a = tube(curve((0.05 * s, 0.11, 0.48), (0.16 * s, 0.17, 0.62), (0.32 * s, 0.12, 0.66), n=4), [0.013, 0.010, 0.007, 0.004], 3, col='#e8d8f0'); a.sway = a.phase * 0.5; m.add(a)
        m.add(box(0.05, 0.02, 0.18, 0.2, col='#5c5278', gloss=0.6).turn(y=20 * s).move(0.07 * s, 0.07, -0.47))
        for i in range(6):
            z = 0.28 - i * 0.115; reach = 0.40 - 0.04 * abs(i - 2.5)
            l = tube(curve((0.16 * s, 0.06, z), (reach * 0.85 * s, 0.11, z + 0.03), (reach * s, -0.10, z - 0.03 + 0.05 * (2.5 - i) * 0.5), n=4), [0.028, 0.024, 0.016, 0.006], 4, col='#8a7aa4', gloss=0.5)
            l.sway = l.phase ** 1.3; l.phase[:] = (i / 6 + (0.5 if s > 0 else 0)) % 1; m.add(l)
    return m


def stinging_siphonophore():
    m = M()
    bell = lathe([(0.205, 0.0), (0.23, 0.05), (0.215, 0.13), (0.16, 0.20), (0.08, 0.235), (0.012, 0.245)], 32, col='#ff4a68', gloss=0.8, clear=0.10)
    # Dark wedges like a compass jellyfish: the one striped thing in the water, so it warns without colour too.
    stripe = (np.arange(len(bell.v)) % 32 % 4 < 2) * smooth(0.02, 0.07, np.linalg.norm(bell.v[:, [0, 2]], axis=1))
    bell.shade('#26030f', 0.95 * stripe)
    bell.glow = 0.40 * (1 - stripe); m.add(bell.move(0, 0.03, 0.34))
    m.add(ico((0.09, 0.075, 0.09), 1, col='#ff9ad8', glow=0.95).move(0, 0.13, 0.34))
    for i in range(16):  # frill around the rim
        a = TAU * i / 16; m.add(spike(0.018, 0.075, 3, col=PALE, glow=0.8).turn(aim((math.cos(a), -0.5, math.sin(a)))).move(0.21 * math.cos(a), 0.04, 0.34 + 0.21 * math.sin(a)))
    stem = tube(curve((0, 0.06, 0.24), (0.05, 0.05, 0.0), (-0.05, 0.04, -0.3), (0.03, 0.03, -0.62), n=12), np.linspace(0.028, 0.010, 12), 5, col=PALE, glow=0.6); stem.sway = stem.phase * 0.6; m.add(stem)
    for i in range(7):  # smaller swimming bells strung along the stem
        z = 0.18 - i * 0.085; s = 1 if i % 2 else -1; q = 0.075 - 0.006 * i
        b = lathe([(q, 0), (q * 0.95, q * 0.6), (q * 0.45, q * 1.1), (0.006, q * 1.2)], 8, col='#7a8cff', gloss=0.9, clear=0.45).turn(aim((s, 0.55, 0.2))).move(0.035 * s, 0.05, z); b.sway[:] = (0.24 - z) * 0.5; b.phase[:] = (0.24 - z); m.add(b)
    r = np.random.default_rng(9)
    for i in range(11):  # tendrils: long, glowing beads at intervals, spread wide enough to read as danger
        a = (i / 10 - 0.5) * 1.5; L = 0.62 + 0.38 * r.random(); x0 = 0.18 * math.sin(a * 1.4)
        p = curve((x0, 0.03, 0.26), (x0 + 0.25 * math.sin(a), 0.01, -0.08), (x0 + 0.24 * math.sin(a) + 0.07 * (-1) ** i, 0.0, -0.4 * L), (x0 + 0.46 * math.sin(a), 0.0, 0.2 - L), n=11)
        t = tube(p, np.linspace(0.012, 0.004, 11), 4, col='#ff7ad0' if i % 3 == 0 else CYAN, glow=0.75); t.sway = 0.25 + 0.75 * t.phase; m.add(t)
        for k in (4, 7, 10): b = ico(0.017, 0, col=PALE, glow=1).move(p[k]); b.sway[:] = 0.25 + 0.075 * k; b.phase[:] = k / 10; m.add(b)
    return m


# ---------------------------------------------------------------- boss
def abyssal_behemoth():
    """Seen from above it is a maw first: a ring of hooked teeth in a swollen body, eight arms uncoiling out of it."""
    parts = {}
    b = ball((0.225, 0.15, 0.225), 40, 16, col=FLESH, gloss=0.65)
    ang = np.arctan2(b.v[:, 2], b.v[:, 0]); rad = np.linalg.norm(b.v[:, [0, 2]], axis=1)
    b.v[:, [0, 2]] *= (1 + 0.10 * np.cos(ang * 8) * smooth(0.10, 0.22, rad))[:, None]  # eight shoulders
    top = b.v[:, 1] > 0; dip = smooth(0.125, 0.05, rad); b.v[:, 1] -= np.where(top, dip * 0.20, 0)  # gullet
    b.push(0.012 * fbm(b.v, 14, 3)); b.shade('#2a1040', smooth(0.10, -0.08, b.v[:, 1]))
    b.shade('#a82a58', 0.55 * smooth(0.10, 0.16, rad) * smooth(0.05, 0.12, b.v[:, 1])); d1, d2 = cells(b.v, 16, 5)
    b.shade('#c8406e', 0.5 * smooth(0.10, 0.0, d2 - d1) * top)
    b.shade('#ff2a5a', np.where(top, dip, 0)); b.glow = np.where(top, 0.85 * dip, 0) + 0.25 * smooth(0.08, 0.0, d2 - d1) * top; b.sway = 0.5 * smooth(0.05, 0.2, rad); b.phase = (ang / TAU) % 1
    body = M().add(b, ring(0.128, 0.034, 0.034, 40, bev=0.4, col='#6a1c40', gloss=0.8).move(0, 0.118, 0))
    for i in range(16):  # eyes between the shoulders, looking outward
        a = TAU * (i // 2 + 0.5) / 8 + (0.10 if i % 2 else -0.10); q = 0.196
        body.add(ico(0.0195, 1, col='#ffe27a', glow=0.95).move(q * math.cos(a), 0.075, q * math.sin(a)), ico((0.007, 0.012, 0.007), 0, col='#120008').move((q + 0.013) * math.cos(a), 0.087, (q + 0.013) * math.sin(a)))
    parts['body'] = (body, (0, 0, 0))
    for i in range(10):  # hooked teeth that open and shut over the gullet
        a = TAU * i / 10; o = np.array([0.125 * math.cos(a), 0.125, 0.125 * math.sin(a)])
        t = tube(curve(o, o + [0, 0.05, 0], [0.085 * math.cos(a), 0.195, 0.085 * math.sin(a)], [0.035 * math.cos(a), 0.17, 0.035 * math.sin(a)], n=8), np.linspace(0.022, 0.002, 8), 8, col=BONE, gloss=0.8); t.shade('#8a3050', smooth(0.35, 0.0, t.phase)); parts[f'jaw_{i}'] = (t, tuple(o))
    for i in range(8):
        a = TAU * i / 8; r = np.random.default_rng(100 + i); s = 1; L = 0.88 + 0.20 * r.random()
        def at(q, off, y): return (q * math.cos(a + off), y, q * math.sin(a + off))
        p = curve(at(0.17, 0, 0.01), at(0.28, 0.10 * s, 0.05), at(0.38 * L, 0.02 * s, 0.0), at(0.47 * L, 0.20 * s, -0.01), at(0.50 * L, 0.42 * s, 0.03), at(0.43 * L, 0.50 * s, 0.05), at(0.40 * L, 0.40 * s, 0.05), n=30)
        w = np.linspace(1, 0, 30) ** 0.75 * 0.062 + 0.004
        t = tube(p, w, 10, 0.8, col='#571a3c', gloss=0.7); up = t.v[:, 1] - np.repeat(p[:, 1], 10)[:len(t.v)]
        t.shade('#2c1246', smooth(0.0, -0.03, up)); t.shade('#b84a78', 0.45 * smooth(0.02, 0.055, up)); t.speck(0.25, 26, i); t.glow = 0.55 * smooth(0.72, 1, t.phase); t.shade(CYAN, smooth(0.70, 1, t.phase)); t.sway = 0.5 * t.phase ** 1.5
        arm = M().add(t)
        for k in range(3, 28):  # sucker rows along one edge, small lights along the spine
            d = p[k + 1] - p[k - 1]; d /= np.linalg.norm(d); side = np.array([-d[2], 0, d[0]]) * s
            if k % 2:  # every other step, a little larger: the row still reads and costs a third as much
                u = lathe([(w[k] * 0.52, 0), (w[k] * 0.50, w[k] * 0.26), (w[k] * 0.16, w[k] * 0.10)], 6, col='#b87a8c', gloss=0.6).turn(aim(side + [0, 0.55, 0])).move(p[k] + side * w[k] * 0.86 + [0, w[k] * 0.36, 0]); u.sway[:] = 0.5 * (k / 29) ** 1.5; u.phase[:] = k / 29; arm.add(u)
            if k % 3 == 0: e = ico(w[k] * 0.17 + 0.002, 0, col=CYAN, glow=1).move(p[k] + [0, w[k] * 0.82, 0]); e.sway[:] = 0.5 * (k / 29) ** 1.5; e.phase[:] = k / 29; arm.add(e)
        parts[f'tent_{i}'] = (arm, tuple(p[0]))
    return parts


def behemoth_tentacle():
    """A loose limb for the eight bodies that circle the boss: thick at the root, curling to a lit tip along +Z."""
    p = curve((0, 0, -0.5), (0.12, 0.10, -0.25), (-0.08, 0.04, 0.05), (0.06, 0.02, 0.32), (0.24, 0.05, 0.40), (0.22, 0.08, 0.24), n=18); w = np.linspace(1, 0, 18) ** 0.8 * 0.105 + 0.010
    m = tube(p, w, 9, 0.85, col='#571a3c', gloss=0.7); up = m.v[:, 1] - np.repeat(p[:, 1], 9)
    m.shade('#2c1246', smooth(0.0, -0.05, up)); m.shade('#b84a78', 0.45 * smooth(0.03, 0.09, up)); m.speck(0.25, 14, 3); m.shade(CYAN, smooth(0.72, 1, m.phase)); m.glow = 0.6 * smooth(0.75, 1, m.phase); m.sway = 0.8 * m.phase ** 1.5
    m.shade('#ff3a62', smooth(0.05, 0, m.phase))
    for k in range(1, 16):
        d = p[k + 1] - p[k - 1]; d /= np.linalg.norm(d); side = np.array([d[2], 0, -d[0]])
        u = lathe([(w[k] * 0.45, 0), (w[k] * 0.45, w[k] * 0.25), (w[k] * 0.12, w[k] * 0.08)], 6, col='#b87a8c', gloss=0.6).turn(aim(side + [0, 0.6, 0])).move(p[k] + side * w[k] * 0.84 + [0, w[k] * 0.38, 0]); u.sway[:] = 0.8 * (k / 17) ** 1.5; u.phase[:] = k / 17; m.add(u)
    return m


def containment_drone():
    """Everything the animal is not: straight, pale, symmetrical, silent. One lens looking up at the player."""
    parts = {}
    c = M().add(lathe([(0.05, -0.13), (0.115, -0.09), (0.135, -0.03), (0.135, 0.03), (0.115, 0.075), (0.085, 0.09)], 24, col=STEEL, gloss=0.9),
                lathe([(0.082, 0.085), (0.082, 0.098), (0.06, 0.098), (0.055, 0.088)], 24, col=WHITE, gloss=1), ball((0.056, 0.030, 0.056), 20, 8, col='#36e6ff', glow=1).move(0, 0.082, 0), ball((0.020, 0.016, 0.020), 10, 6, col='#04121c').move(0, 0.106, 0))
    for i in range(12):
        a = 30 * i; c.add(box(0.014, 0.085, 0.022, 0.15, col=WHITE if i % 3 else WARN, glow=0 if i % 3 else 0.8, gloss=0.8).move(0.136, 0, 0).turn(y=a))
    parts['core'] = (c, (0, 0, 0))
    def toothed(r, w, h, n, col, glow_col, teeth):
        m = ring(r, w, h, 56, bev=0.25, col=col, gloss=0.9); m.add(ring(r, w * 0.28, h * 1.16, 56, bev=0.1, col=glow_col, glow=0.95))
        for i in range(n): m.add(box(teeth, h * 1.7, w * 1.25, 0.18, col=STEEL, gloss=0.8).move(0, 0, r).turn(y=360 * i / n))
        return m
    parts['ring_0'] = (toothed(0.20, 0.026, 0.026, 12, WHITE, CYAN, 0.022), (0, 0, 0))
    parts['gimbal_1'] = (toothed(0.165, 0.014, 0.018, 8, STEEL, WARN, 0.014), (0, 0, 0))
    for i in range(6):  # armour plates: the closing cage
        a = math.radians(60 * i); m = M()
        m.add(ring(0.335, 0.115, 0.050, 10, -25, 25, 0.22, col=WHITE, gloss=0.85), ring(0.335, 0.050, 0.066, 8, -20, 20, 0.2, col=STEEL, gloss=0.7), ring(0.396, 0.010, 0.040, 10, -24, 24, 0.1, col=CYAN, glow=1))
        for q in (-16, 0, 16): m.add(box(0.022, 0.018, 0.034, 0.2, col=WARN, glow=0.75).move(0.335, 0.038, 0).turn(y=q))
        for q in (-22, 22): m.add(box(0.10, 0.085, 0.022, 0.2, col='#8fa0ac', gloss=0.8).move(0.335, 0, 0).turn(y=q))
        m.add(box(0.09, 0.022, 0.030, 0.2, col=STEEL, gloss=0.7).move(0.262, 0, 0)); m.turn(y=-60 * i)
        parts[f'seg_{i}'] = (m, (0.335 * math.cos(a), 0, 0.335 * math.sin(a)))
    for i in range(3):  # grapple arms with three-jointed claws
        a = 120 * i + 30; m = M(); pts = np.array([[0.13, -0.05, 0], [0.24, 0.085, 0], [0.40, 0.095, 0], [0.485, -0.02, 0]])
        for j in range(3):
            d = pts[j + 1] - pts[j]; L = np.linalg.norm(d); m.add(box(0.032 - 0.006 * j, L, 0.036 - 0.006 * j, 0.2, col=WHITE if j == 1 else STEEL, gloss=0.8).move(0, L / 2, 0).turn(aim(d)).move(pts[j]))
            m.add(ball(0.027 - 0.004 * j, 10, 6, col=WARN, glow=0.5).move(pts[j + 1]))
        for q in (-1, 1): m.add(tube(curve(pts[3], pts[3] + [0.025, -0.035, 0.04 * q], pts[3] + [-0.02, -0.075, 0.018 * q], n=5), [0.014, 0.013, 0.010, 0.007, 0.002], 5, col=WHITE, gloss=0.9))
        parts[f'jaw_{i}'] = (m.turn(y=-a), (0.13 * math.cos(math.radians(a)), -0.05, 0.13 * math.sin(math.radians(a))))
    return parts


# ---------------------------------------------------------------- scenery
def _rock(profile, seg, seed, rough=0.05, freq=5, crack=0.0):
    m = lathe(profile, seg, cap=False, col=ROCK, gloss=0.25)
    m.push(rough * fbm(m.v, freq, seed)); d1, d2 = cells(m.v * [1, 0.45, 1], freq * 1.1, seed); edge = d2 - d1
    m.shade(ROCK_LIT, 0.7 * smooth(0.2, 0.7, d1)); m.speck(0.2, freq * 2, seed)
    if crack: w = smooth(0.085, 0.01, edge) * crack; m.shade(EMBER, w); m.glow = 0.9 * w
    return m


def _chimney(h, r, seg, seed, crack):
    """A black smoker: flared foot, waisted neck, ragged lip, and a throat you can see down into."""
    prof = [(r * 1.55, 0), (r * 1.22, h * 0.10), (r * 0.95, h * 0.28), (r * 0.74, h * 0.48), (r * 0.62, h * 0.68), (r * 0.58, h * 0.84), (r * 0.66, h * 0.96), (r * 0.60, h)]
    m = _rock(prof, seg, seed, r * 0.30, 2.2 / r * 0.5, crack); y = m.v[:, 1]
    lip = y > h * 0.9; m.v[lip, 1] += r * 0.28 * noise(m.v[lip], 3 / r, seed + 4)
    throat = lathe([(r * 0.60, h * 0.99), (r * 0.44, h * 1.01), (r * 0.36, h * 0.86), (r * 0.05, h * 0.82)], seg, cap=False, col=EMBER, glow=0.55); throat.f = [q[::-1] for q in throat.f] if throat.normals()[seg * 2 + 1][1] < 0 else throat.f
    throat.shade('#5a1408', smooth(r * 0.5, r * 0.36, np.linalg.norm(throat.v[:, [0, 2]], axis=1)) * 0.8); throat.shade(FLAME, smooth(r * 0.3, 0, np.linalg.norm(throat.v[:, [0, 2]], axis=1))); return m.add(throat, ball((r * 0.36, r * 0.10, r * 0.36), 12, 4, col='#ff8a24', glow=0.8).move(0, h * 0.80, 0))


def vent_smoker():
    m = _chimney(0.95, 0.17, 22, 3, 0.95); m.add(_chimney(0.52, 0.10, 14, 8, 0.7).move(0.27, 0, 0.12), _chimney(0.36, 0.08, 12, 12, 0.6).move(-0.24, 0, 0.18), _chimney(0.28, 0.07, 10, 17, 0.5).move(0.05, 0, 0.32))
    for i in range(11):
        a = i * 2.4; q = 0.34 + 0.05 * (i % 3); m.add(_rock([(0.085, 0), (0.09, 0.03), (0.05, 0.06), (0.002, 0.065)], 7, 40 + i, 0.02, 9).move(q * math.cos(a), 0, q * math.sin(a)))
    for i in range(14):  # tube worms crowd the warm foot
        a = i * 2.4 + 0.7; q = 0.27 + 0.02 * (i % 4); h = 0.11 + 0.05 * (i % 3); t = tube(curve((q * math.cos(a), 0, q * math.sin(a)), (q * 1.06 * math.cos(a), h * 0.6, q * 1.06 * math.sin(a)), (q * 1.18 * math.cos(a), h, q * 1.18 * math.sin(a)), n=4), 0.012, 5, col='#d8e4dc'); m.add(t, ico((0.018, 0.028, 0.018), 0, col='#ff4a5a', glow=0.6).move(q * 1.18 * math.cos(a), h + 0.012, q * 1.18 * math.sin(a)))
    return m


def prop_whale_bone_arch():
    m = M(); spine = curve((0, 0.0, -0.52), (0, 0.05, -0.2), (0, 0.06, 0.2), (0, 0.03, 0.5), n=11)
    for i, p in enumerate(spine): m.add(box(0.075, 0.05, 0.072, 0.3, col=BONE, gloss=0.3).move(p), spike(0.02, 0.07, 4, col=BONE).move(p + [0, 0.02, 0]))
    for i in range(6):
        z = -0.40 + 0.155 * i; h = 0.30 + 0.12 * math.sin(math.pi * (i + 0.6) / 6)
        for s in (-1, 1):
            if (i, s) in ((4, 1),): continue  # one rib has fallen
            t = tube(curve((0.04 * s, 0.05, z), (0.24 * s, 0.10 + h * 0.30, z + 0.01), (0.27 * s, h * 0.8, z + 0.02), (0.10 * s, h * 1.12, z + 0.03), n=8), [0.026, 0.028, 0.027, 0.025, 0.023, 0.02, 0.016, 0.007], 5, col=BONE, gloss=0.3); t.shade('#5a7078', 0.6 * smooth(0.18, 0.0, t.v[:, 1])); t.speck(0.18, 14, i); m.add(t)
    m.add(tube(curve((0.26, 0.02, 0.18), (0.36, 0.03, 0.30), (0.34, 0.02, 0.46), n=5), [0.012, 0.024, 0.026, 0.022, 0.008], 5, col=BONE))
    for i in range(6): m.add(ico(0.014 + 0.004 * (i % 3), 0, col=CYAN, glow=0.9).move(0.05 * (-1) ** i, 0.09, -0.42 + 0.16 * i))
    return m


def prop_crinoid_garden():
    m = M(); r = np.random.default_rng(6)
    for i, (x, z, h, c) in enumerate(((0, 0, 0.66, CORAL_LIT), (0.26, 0.10, 0.46, CYAN), (-0.25, 0.06, 0.52, '#ff9a5a'), (0.04, 0.28, 0.36, CORAL_LIT), (-0.10, -0.25, 0.42, CYAN))):
        lean = 0.10 * (r.random() - 0.5); s = tube(curve((x, 0, z), (x + lean, h * 0.6, z), (x + lean * 0.4, h, z), n=5), 0.013, 4, col='#8fa8a0'); s.sway = s.phase * 0.7; m.add(s)
        for k in range(9):  # feather arms, open like a bowl
            a = TAU * k / 9 + i; q = 0.15; o = np.array([x + lean * 0.4, h, z]); d = np.array([math.cos(a), 0, math.sin(a)])
            t = tube(curve(o, o + d * q * 0.6 + [0, 0.03, 0], o + d * q * 1.05 + [0, 0.12, 0], n=4), [0.012, 0.020, 0.015, 0.003], 4, 0.4, col=c); t.glow = 0.55 * t.phase; t.shade(PALE, 0.5 * t.phase); t.sway = 0.7 + 0.3 * t.phase; t.phase[:] = k / 9; m.add(t)
    for i in range(5): a = i * 1.3; m.add(_rock([(0.10, 0), (0.09, 0.035), (0.04, 0.06), (0.002, 0.063)], 7, i, 0.02, 8).move(0.20 * math.cos(a), 0, 0.20 * math.sin(a)))
    return m


def prop_brine_fall():
    """Heavy brine pouring off a ledge into a still pool: glows because of what lives in it."""
    m = M(); ledge = slab([(-0.42, -0.42), (0.40, -0.44), (0.46, -0.16), (0.22, -0.06), (-0.18, -0.05), (-0.46, -0.18)], 0, 0.36, 0.05, col=ROCK, gloss=0.3); m.add(ledge.shade(ROCK_LIT, 0.6 * smooth(0.30, 0.36, ledge.v[:, 1])))
    n, k = 13, 8; v = []; f = []
    for j in range(k):
        t = j / (k - 1); y = 0.40 - 0.365 * smooth(0.30, 1, t); z = -0.30 + 0.31 * smooth(0, 0.36, t) + 0.10 * t * t
        for i in range(n): x = (i / (n - 1) - 0.5); v.append([x * (0.42 + 0.10 * t), float(y), float(z) + 0.016 * math.sin(i * 2.1 + j * 0.5)])
    for j in range(k - 1):
        for i in range(n - 1): a = j * n + i; f.append((a, a + n, a + 1 + n, a + 1))
    fall = M(v, f, col='#1ab6c8', gloss=1.0, glow=0.35); fall.shade(PALE, 0.6 * (0.5 + 0.5 * np.sin(fall.v[:, 0] * 55))); fall.sway = np.repeat(np.linspace(0, 0.4, k), n); fall.phase = np.repeat(np.linspace(0, 1, k), n)
    if fall.normals()[n * 3 + 5][2] < 0: fall.f = [q[::-1] for q in fall.f]
    pool = lathe([(0.36, 0), (0.37, 0.018), (0.33, 0.030), (0.02, 0.032)], 20, col='#0f7f98', glow=0.35, gloss=1).scale(1, 1, 0.72); pool.shade(PALE, 0.5 * smooth(0.30, 0.36, np.linalg.norm(pool.v[:, [0, 2]] / [1, 0.72], axis=1)))
    m.add(fall, pool.move(0, 0, 0.18))
    for i in range(9): a = i * 0.72 - 0.2; m.add(_rock([(0.07, 0), (0.075, 0.03), (0.03, 0.06), (0.002, 0.063)], 6, i + 3, 0.02, 9).move(0.40 * math.cos(a), 0, 0.18 + 0.29 * math.sin(a)))
    return m


def prop_barnacle_cluster():
    m = _rock([(0.46, 0), (0.42, 0.08), (0.28, 0.17), (0.08, 0.20), (0.002, 0.20)], 14, 2, 0.05, 4)
    r = np.random.default_rng(14); pts = []
    for i in range(160):
        a, q = r.random() * TAU, 0.38 * math.sqrt(r.random()); s = 0.060 + 0.055 * r.random()
        if all(math.hypot(q * math.cos(a) - x, q * math.sin(a) - z) > (s + t) * 0.72 for x, z, t in pts): pts.append((q * math.cos(a), q * math.sin(a), s))
        if len(pts) == 17: break
    for x, z, s in pts:
        y = 0.19 * (1 - (math.hypot(x, z) / 0.46) ** 2); b = lathe([(s, 0), (s * 0.72, s * 0.9), (s * 0.48, s * 1.35), (s * 0.34, s * 1.2), (s * 0.05, s * 0.7)], 7, col='#a8b4b0', gloss=0.4)
        b.shade('#4a5a66', smooth(s * 0.7, 0, b.v[:, 1])); inner = (np.linalg.norm(b.v[:, [0, 2]], axis=1) < s * 0.36); b.shade(CYAN, inner * 1.0); b.glow = inner * 0.85; m.add(b.turn(aim((x * 0.9, 1, z * 0.9))).move(x, y, z))
    return m


def prop_basalt_columns():
    m = M(); r = np.random.default_rng(4); d = 0.108
    for i in range(-4, 5):
        for j in range(-4, 5):
            x = d * (i + j * 0.5) * 1.0; z = d * j * 0.866; q = math.hypot(x, z)
            if q > 0.36: continue
            h = max(0.06, 0.62 - q * 1.15 + 0.20 * (r.random() - 0.5)); hexa = [(x + d * 0.56 * math.cos(math.radians(60 * k + 30)), z + d * 0.56 * math.sin(math.radians(60 * k + 30))) for k in range(6)]
            c = slab(hexa, 0, h, 0.012, col=ROCK, gloss=0.35); c.shade(ROCK_LIT, 0.85 * smooth(h - 0.03, h, c.v[:, 1])); c.col *= 0.85 + 0.3 * r.random(); m.add(c)
            if r.random() < 0.22: m.add(ico(0.018, 0, col=CYAN, glow=0.9).move(x, h + 0.005, z))
    return m


def prop_ammonite_steps():
    m = M()
    for sx, x, z, tilt in ((1.0, -0.16, -0.10, -10), (0.66, 0.27, 0.10, 8), (0.46, 0.05, 0.34, -6)):  # three fossils, climbing in size
        n = 34; t = np.linspace(0, 1, n); a = t * TAU * 2.4; R = 0.30 * np.exp(-1.55 * t); p = np.stack([R * np.cos(a), 0.02 + 0.10 * t, R * np.sin(a)], 1)
        s = tube(p, 0.34 * R * (1 + 0.13 * np.cos(np.arange(n) * math.pi)), 6, 0.8, col='#7d8a80', gloss=0.4); s.shade('#d8c490', 0.7 * smooth(0.02, 0.09, s.v[:, 1])); s.speck(0.25, 18, 3)
        m.add(M().add(s, ico(0.022, 0, col=CYAN, glow=1).move(0, 0.12, 0)).turn(z=tilt).scale(sx).move(x, 0.05 * sx, z))
    return m


def prop_sunken_probe():
    """Man-made, long dead, and pale like the machine to come: the first hint that someone was here before."""
    m = M(); hull = lathe([(0.03, -0.42), (0.11, -0.38), (0.13, -0.30), (0.13, 0.10), (0.145, 0.12), (0.145, 0.17), (0.12, 0.20), (0.085, 0.31), (0.05, 0.34)], 18, col=WHITE, gloss=0.7); hull.shade('#5a6a50', 0.75 * smooth(-0.05, 0.5, fbm(hull.v, 6, 2))); m.add(hull)
    m.add(ring(0.133, 0.016, 0.05, 18, col=WARN).move(0, -0.18, 0), ring(0.133, 0.014, 0.03, 18, col=STEEL).move(0, -0.05, 0), ball((0.05, 0.03, 0.05), 12, 6, col='#36e6ff', glow=0.8).move(0, 0.335, 0))
    for s in (-1, 1):  # solar wings, one snapped
        w = 0.34 if s < 0 else 0.17; p = box(w, 0.012, 0.17, 0.2, col='#1d3f78', gloss=1).move(s * (0.15 + w / 2), 0, 0); m.add(p, tube([(s * 0.12, 0, 0), (s * (0.15 + w), 0, 0)], 0.010, 5, col=STEEL))
        for k in range(1, int(w / 0.055)): m.add(box(0.005, 0.018, 0.17, 0.1, col=STEEL).move(s * (0.15 + 0.055 * k), 0, 0))
    m.add(lathe([(0.02, 0), (0.07, 0.025), (0.10, 0.06), (0.094, 0.062), (0.05, 0.028), (0.01, 0.018)], 14, col='#b8c4c8', gloss=0.6).turn(x=70).move(0, -0.30, 0.13), tube([(0, -0.30, 0.13), (0, -0.28, 0.24)], 0.008, 4, col=WARN, glow=0.5))
    m.turn(x=72, z=16).turn(y=28); m.move(0, -m.v[:, 1].min() - 0.07, 0)
    for i in range(12): a = i * 2.4; q = 0.16 + 0.017 * i; m.add(_rock([(0.09, 0), (0.08, 0.04), (0.03, 0.07), (0.002, 0.073)], 7, i + 60, 0.03, 8).move(q * math.cos(a), -0.02, q * math.sin(a)))
    return m


def _wall(seed, crack=0.0, ends=0.0):
    """Basalt columns overgrown by coral vault. X runs along the wall and both ends match, so copies join."""
    m = M(); r = np.random.default_rng(seed); n = 8
    for row, z in ((0, -0.085), (1, 0.085)):
        for i in range(n):
            x = -0.5 + (i + 0.5 + 0.0 * row) / n; h = (0.36 + 0.11 * math.sin(i * 1.9 + seed + row)) * (0.86 + 0.28 * r.random()); q = 0.080
            c = slab([(x + q * math.cos(math.radians(60 * k + 30)), z + q * 1.28 * math.sin(math.radians(60 * k + 30))) for k in range(6)], 0, h, 0.016, col=ROCK, gloss=0.35)
            c.shade(ROCK_LIT, 0.8 * smooth(h - 0.04, h, c.v[:, 1])); c.col *= 0.85 + 0.3 * r.random()
            if crack and r.random() < crack: c.shade(EMBER, 0.9 * smooth(h * 0.55, 0.0, c.v[:, 1])); c.glow = 0.75 * smooth(h * 0.5, 0.0, c.v[:, 1])
            m.add(c)
    for s in (-1, 1):
        p = curve((-0.5, 0.26, 0.16 * s), (-0.25, 0.40 + 0.05 * s, 0.13 * s), (0.02, 0.24, 0.18 * s), (0.27, 0.42, 0.12 * s), (0.5, 0.26, 0.16 * s), n=13); t = tube(p, 0.030 + 0.008 * np.sin(np.arange(13) * 2.3 + seed), 6, col=CORAL, gloss=0.5); t.shade(CORAL_LIT, 0.45 * (0.5 + 0.5 * noise(t.v, 12, seed))); m.add(t)
        for i in range(4): x = -0.36 + 0.24 * i; m.add(tube(curve((x, 0.0, 0.19 * s), (x + 0.04, 0.16, 0.20 * s), (x + 0.02, 0.33, 0.14 * s), n=5), [0.034, 0.022, 0.018, 0.02, 0.028], 3, col='#56308a', gloss=0.4))
    m.f = [q for q in m.f if any(m.v[i][1] > 1e-6 for i in q)]  # nobody sees the undersides
    for i in range(8): m.add(ico(0.012 + 0.012 * r.random(), 0, col=EMBER if crack and i % 2 else CYAN, glow=0.95).move(-0.46 + 0.92 * r.random(), 0.10 + 0.28 * r.random(), 0.20 * (1 if i % 2 else -1)))
    return m


def wall_a(): return _wall(2)
def wall_b(): return _wall(11)
def wall_weak(): return _wall(5, 0.7)


P = dict(base=True)
ASSETS = {
    'schooling_krill_a': ('food', schooling_krill_a, dict(ao=False)), 'schooling_krill_b': ('food', schooling_krill_b, dict(ao=False)), 'schooling_krill_c': ('food', schooling_krill_c, dict(ao=False)),
    'vent_pyrite': ('normal', vent_pyrite, {}),
    'coral_membrane_a': ('normal', coral_membrane_a, P), 'coral_membrane_b': ('normal', coral_membrane_b, P), 'coral_membrane_c': ('normal', coral_membrane_c, P),
    'armored_isopod': ('normal', armored_isopod, {}), 'stinging_siphonophore': ('hazard', stinging_siphonophore, {}),
    'abyssal_behemoth': ('boss', abyssal_behemoth, {}), 'containment_drone': ('boss', containment_drone, {}), 'behemoth_tentacle': ('normal', behemoth_tentacle, {}),
    'vent_smoker': ('landmark', vent_smoker, P),
    'prop_whale_bone_arch': ('landmark', prop_whale_bone_arch, P), 'prop_crinoid_garden': ('landmark', prop_crinoid_garden, P), 'prop_brine_fall': ('landmark', prop_brine_fall, P),
    'prop_barnacle_cluster': ('landmark', prop_barnacle_cluster, P), 'prop_basalt_columns': ('landmark', prop_basalt_columns, P), 'prop_ammonite_steps': ('landmark', prop_ammonite_steps, P),
    'prop_sunken_probe': ('landmark', prop_sunken_probe, P), 'wall_a': ('landmark', wall_a, P), 'wall_b': ('landmark', wall_b, P), 'wall_weak': ('landmark', wall_weak, P),
}
