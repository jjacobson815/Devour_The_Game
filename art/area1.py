"""Area 1, Cellular Matrix. Palette: teal, magenta, violet, gold."""
import math
import numpy as np
from meshlib import *

TEAL, MAG, VIO, GOLD = '#1fb8a8', '#d83aa8', '#6a3cc8', '#f2b03c'
DEEP, PALE, INK = '#142a48', '#bff4ea', '#1a1030'


# ------------------------------------------------------------- creatures
def viral_capsid():
    m = M()
    head = ico((0.34, 0.42, 0.34), 1, col=VIO, gloss=0.8).move(y=0.44)
    head.shade('#b58cff', lambda v: smooth(0.35, 0.8, v[:, 1]))
    m.add(head)
    for i, p in enumerate(ico(1, 0).v):  # glowing vertex caps make the facets read as a geodesic shell
        m.add(ico(0.065, 0, col=GOLD, glow=0.9).move(p * [0.34, 0.42, 0.34] + [0, 0.44, 0]))
    m.add(lathe([(0.13, 0.05), (0.17, 0.08), (0.17, 0.12), (0.09, 0.15)], 6, col=GOLD, gloss=0.7))
    m.add(lathe([(0.08, -0.25), (0.11, -0.18), (0.08, -0.12), (0.11, -0.06), (0.08, 0.0), (0.1, 0.06)], 8, col=MAG, gloss=0.6))
    m.add(lathe([(0.02, -0.38), (0.17, -0.27), (0.17, -0.22), (0.06, -0.2)], 6, col=DEEP))
    def leg(i, a):
        t = tube(curve((0.12, -0.23, 0), (0.44, 0.1, 0), (0.66, -0.02, 0), (0.82, -0.42, 0), n=8), [0.05, 0.05, 0.045, 0.05, 0.04, 0.035, 0.03, 0.02], 5, col='#3ad0c4', gloss=0.5)
        t.sway = t.phase * 0.5; t.phase[:] = i / 6
        k = ball(0.065, 6, 4, col=PALE, glow=0.6).move(0.52, 0.09)
        return [t.turn(y=a), k.turn(y=a)]
    m.add(around(6, leg, 30))
    return m


def lysosome():
    b = ico(0.42, 3, col='#c8742a', gloss=0.7)
    n = fbm(b.v, 3.2, 4); d1, _ = cells(b.v, 3.4, 9)
    b.push(0.10 * n + 0.10 * (0.55 - d1)); b.scale(1, 0.8, 1.12)
    b.col = mix(rgb('#7a2468'), rgb(GOLD), smooth(0.15, 0.6, d1)); b.glow = 0.25 * smooth(0.45, 0.8, d1); b.sway = 0.35 * n; b.phase = (b.v[:, 0] + 0.5) % 1
    m = M().add(b)
    r = np.random.default_rng(11)
    for i in range(11):
        a = i * 2.39996; y = 0.12 + 0.62 * r.random(); q = math.sqrt(max(0, 1 - y * y))
        p = np.array([q * math.cos(a) * 0.44, y * 0.38, q * math.sin(a) * 0.5]); s = 0.06 + 0.09 * r.random()
        k = ball(s, 8, 6, col='#d8f25a', glow=0.55, gloss=1).move(p); k.clear[:] = 0.8; k.sway[:] = 0.5; k.phase[:] = r.random(); m.add(k)
    return m


def nutrient_vesicle():
    b = ball((0.5, 0.42, 0.5), 12, 8, col='#5fe8dc', gloss=1.0, clear=1.0)
    b.warp(lambda v: v * (1 + 0.10 * np.clip(-v[:, 2:3], 0, 1))); b.push(0.03 * noise(b.v, 3, 2)); b.sway[:] = 0.3; b.phase = (b.v[:, 0] + b.v[:, 2]) * 0.5 % 1
    return M().add(b, ico(0.1, 0, col='#fff2b0', glow=1).move(0.18, 0.36, 0.14), ico(0.06, 0, col='#fff2b0', glow=1).move(-0.2, 0.33, -0.12))


def mitochondrion():
    bend = lambda v: np.stack([v[:, 0] + 0.42 * (v[:, 2] ** 2) - 0.08, v[:, 1], v[:, 2]], 1)
    b = ball((0.27, 0.23, 0.52), 18, 14, col='#b8406a', gloss=0.6)
    b.turn(x=90); b.scale(1, 1, 1)
    b = ball(1, 18, 14, col='#a02f78', gloss=0.6).turn(x=90).scale(0.27, 0.23, 0.52)
    open_ = smooth(0.09, 0.15, b.v[:, 1]) * smooth(0.46, 0.38, np.abs(b.v[:, 2]))
    b.v[:, 1] -= open_ * 0.13; b.shade('#3a0f3c', open_); b.shade(GOLD, smooth(0.02, 0.1, b.v[:, 1]) * (1 - open_) * 0.7)
    m = M().add(b)
    n = 9
    for i in range(n):  # cristae: alternating folds seen through the open membrane
        z = -0.36 + 0.72 * i / (n - 1); w = 0.2 * math.sqrt(1 - (z / 0.5) ** 2); s = 1 if i % 2 else -1
        t = tube(curve((-w * s, 0.05, z), (-w * 0.2 * s, 0.15, z + 0.02), (w * 0.62 * s, 0.15, z - 0.02), n=6), [0.045, 0.045, 0.042, 0.04, 0.038, 0.03], 6, flat=1.5, col='#ffb648', glow=0.7)
        m.add(t)
    m.warp(bend); m.sway = 0.25 * np.sin(m.v[:, 2] * 6); m.phase = np.clip(m.v[:, 2] + 0.5, 0, 1)
    return m


def _leg(side, z, reach, fwd, col, i, thick=0.05, n=6):
    t = tube(curve((0.16 * side, 0, z), (0.36 * side * reach, 0.17, z + fwd * 0.4), (0.52 * side * reach, 0.02, z + fwd * 0.8), (0.62 * side * reach, -0.2, z + fwd), n=n),
             np.linspace(thick, thick * 0.35, n), 4, col=col, gloss=0.5)
    t.shade(PALE, t.phase * 0.7); t.sway = t.phase.copy(); t.phase[:] = (i * 0.37 + (0.5 if side > 0 else 0)) % 1
    return t


def _shell(seg, zs, rx, ry, col_a, col_b, glow_line=0.7):
    """Overlapping back plates, front to back."""
    m = M()
    for i, z in enumerate(zs):
        k = math.sin(math.pi * (0.2 + 0.68 * i / max(len(zs) - 1, 1)))
        p = ball((rx * k, ry * k, 0.17), seg, 5, col=col_a, gloss=0.8); p.v[:, 1] = np.maximum(p.v[:, 1], -0.03)
        p.turn(x=-16).move(0, 0.06, z); p.shade(col_b, smooth(0.0, 0.14, p.v[:, 2] - z)); p.glow = glow_line * smooth(0.10, 0.15, p.v[:, 2] - z); m.add(p)
    return m


def crawling_mite_a():
    m = M().add(ball((0.27, 0.14, 0.4), 12, 7, col=DEEP), _shell(12, np.linspace(-0.3, 0.24, 4), 0.31, 0.2, '#1c8f94', PALE))
    m.add(ball((0.13, 0.1, 0.13), 8, 6, col='#2a5a88').move(z=0.42))
    for s in (-1, 1):
        m.add(ico(0.05, 0, col=GOLD, glow=1).move(0.08 * s, 0.07, 0.5))
        m.add(tube(curve((0.07 * s, 0, 0.5), (0.15 * s, 0.02, 0.62), (0.03 * s, 0, 0.7), n=5), [0.035, 0.035, 0.03, 0.02, 0.008], 5, col=MAG))
        for i, z in enumerate((0.26, 0.08, -0.1, -0.26)): m.add(_leg(s, z, 1.0, (0.24, 0.08, -0.08, -0.24)[i], '#2aa7a2', i))
    return m


def crawling_mite_b():
    m = M().add(ball((0.34, 0.15, 0.3), 12, 7, col=INK), _shell(12, (-0.16, 0.04, 0.2), 0.4, 0.22, '#7a3fb0', '#ff9ae0'))
    r = np.random.default_rng(3)
    for i in range(7):
        a = math.pi * (0.1 + 0.8 * i / 6); m.add(spike(0.05, 0.26, 4, col='#ff9ae0', glow=0.35).turn(x=-68).turn(y=math.degrees(a) - 90).move(math.cos(a) * -0.3, 0.12, -0.12 - 0.12 * math.sin(a)))
    m.add(ball((0.15, 0.1, 0.12), 8, 6, col='#45256e').move(z=0.33))
    for s in (-1, 1):
        m.add(ico(0.05, 0, col=GOLD, glow=1).move(0.09 * s, 0.08, 0.41))
        c = tube(curve((0.2 * s, 0.03, 0.26), (0.46 * s, 0.1, 0.42), (0.36 * s, 0.05, 0.66), (0.14 * s, 0.02, 0.72), n=8), [0.05, 0.06, 0.07, 0.085, 0.08, 0.06, 0.035, 0.008], 6, col='#b04ad0', gloss=0.8); m.add(c)
        for i, z in enumerate((0.1, -0.04, -0.18)): m.add(_leg(s, z, 1.05, (0.1, -0.08, -0.26)[i], '#9a58d8', i))
    return m


def _flagellum(x, y, z, length, amp, col, ph, r=0.03, n=12):
    z0 = np.linspace(0, 1, n)
    t = tube(np.stack([x + amp * np.sin(z0 * 7 + ph * 6), y + 0 * z0, z - length * z0], 1), r * (1 - 0.8 * z0) + 0.004, 4, col=col, glow=0.35)
    t.sway = t.phase * 0.9; t.phase = (t.phase + ph) % 1.0; t.shade(PALE, t.sway); return t


def flagellate_swimmer_a():
    b = ball(1, 12, 10, col='#5fc03a', gloss=0.8).turn(x=90).scale(0.17, 0.15, 0.3)
    b.warp(lambda v: v * np.stack([1 - 0.9 * (v[:, 2] - 0.05) * (v[:, 2] > 0.05), np.ones(len(v)), np.ones(len(v))], 1))
    b.shade('#d8ff7a', smooth(0.02, 0.14, b.v[:, 1])); b.shade('#17603f', smooth(-0.12, -0.3, b.v[:, 2]))
    m = M().add(b, ico(0.07, 1, col=GOLD, glow=1).move(0, 0.11, 0.05), ring(0.13, 0.05, 0.05, 10, col='#d8ff7a', glow=0.5).turn(x=90).move(z=-0.2))
    m.add(_flagellum(0.05, 0, -0.24, 0.6, 0.1, '#7fc832', 0, 0.036), _flagellum(-0.06, 0.01, -0.22, 0.52, 0.11, '#7fc832', 0.4, 0.036)); return m


def flagellate_swimmer_b():
    z = np.linspace(0, 1, 18)  # corkscrew body
    p = np.stack([0.13 * np.cos(z * 11), 0.09 * np.sin(z * 11), 0.36 - 0.72 * z], 1)
    b = tube(p, 0.085 * np.sin(np.pi * np.clip(z * 0.85 + 0.12, 0, 1)) + 0.02, 7, col='#22b7b0', gloss=0.9)
    b.shade('#c4fff2', smooth(-0.02, 0.14, b.v[:, 1])); b.glow = 0.4 * smooth(0.05, 0.16, b.v[:, 1]); b.sway = 0.35 * b.phase
    m = M().add(b, ico((0.11, 0.09, 0.12), 1, col=MAG, glow=0.35).move(0.12, 0, 0.38))
    for i in range(3): m.add(_flagellum(0.05 * (i - 1), 0.02 * (i - 1), -0.34, 0.5, 0.05, '#54e0d0', i * 0.33, 0.024, 10))
    return m


# ------------------------------------------------------------- props
def dna_root_coil():
    m = M(); n = 24; t = np.linspace(0, 1, n)
    base = curve((-0.5, 0, 0.1), (-0.3, 0.34, 0), (0.05, 0.46, 0.05), (0.32, 0.3, 0), (0.5, 0, -0.1), n=n)
    for s, c in ((0, TEAL), (math.pi, MAG)):
        p = base + np.stack([0 * t, 0.075 * np.cos(t * 17 + s), 0.09 * np.sin(t * 17 + s)], 1); m.add(tube(p, 0.032, 6, col=c, gloss=0.8))
    for i in range(1, n - 1):
        a = np.array([0, 0.075 * math.cos(t[i] * 17), 0.09 * math.sin(t[i] * 17)]); m.add(tube([base[i] - a, base[i] + a], 0.014, 4, col=GOLD, glow=0.8))
    for x, z in ((-0.5, 0.1), (0.5, -0.1)): m.add(_mound(0.15).move(x, 0, z))
    return m


def cilia_tuft():
    r = np.random.default_rng(5); m = M().add(ball((0.3, 0.09, 0.26), 12, 6, col=INK))
    for i in range(20):
        a = i * 2.4; q = 0.055 * math.sqrt(i); x, z = q * math.cos(a), q * math.sin(a); h = 0.45 + 0.4 * r.random() - q * 0.5
        t = tube(curve((x, 0, z), (x * 1.4, h * 0.6, z * 1.4), (x * 2.2, h, z * 2.0), n=6), np.linspace(0.026, 0.01, 6), 5, col=TEAL); t.shade('#c8fff4', t.phase); t.glow = 0.7 * t.phase ** 3; t.sway = t.phase ** 2 * 0.8; t.phase[:] = r.random(); m.add(t)
    return m


def atp_cluster():
    r = np.random.default_rng(8); m = M(); pts = [(0, 0.2, 0, 0.21), (0.27, 0.15, 0.08, 0.16), (-0.24, 0.14, 0.12, 0.15), (0.02, 0.13, -0.27, 0.14), (0.13, 0.41, 0.03, 0.12), (-0.14, 0.36, -0.08, 0.1), (0.25, 0.12, -0.18, 0.09)]
    for i, (x, y, z, s) in enumerate(pts): m.add(ico(s, 1, col=GOLD, glow=0.35, gloss=1).speck(0.2, 6, i).move(x, y, z))
    for i in range(3): m.add(tube([(0.1, 0.4, 0.03), (0.2 + 0.1 * i, 0.55 + 0.08 * i, 0.05 * i)], 0.02, 5, col=MAG), ico(0.055, 1, col='#ff7ad0', glow=0.8).move(0.2 + 0.1 * i, 0.55 + 0.08 * i, 0.05 * i))
    return m


def pore_gate():
    m = M().add(ring(0.38, 0.2, 0.16, 24, col='#2a2558', gloss=0.6).move(y=0.08), ring(0.27, 0.04, 0.05, 24, col=TEAL, glow=0.9).move(y=0.17))
    m.add(lathe([(0.27, 0.02), (0.0, 0.0)], 16, cap=False, col='#06101c'))
    for i in range(8):
        a = i * 45; g = tube(curve((0.4, 0.12, 0), (0.42, 0.3, 0), (0.27, 0.38, 0), (0.14, 0.27, 0), n=7), [0.075, 0.07, 0.065, 0.06, 0.05, 0.04, 0.02], 6, col=VIO, gloss=0.7); g.shade('#ff8ad8', g.phase); g.glow = 0.5 * g.phase ** 2; m.add(g.turn(y=a))
    return m


def collagen_bundle():
    m = M(); r = np.random.default_rng(6); t = np.linspace(0, 1, 12)
    for i in range(7):
        a = i * TAU / 7
        p = np.stack([-0.5 + t, 0.13 + 0.07 * np.cos(a + t * 5) + 0.05 * np.sin(t * 3.1), 0.09 * np.sin(a + t * 5) + 0.05 * np.sin(t * 6)], 1)
        k = tube(p, 0.045 + 0.02 * np.abs(t - 0.5), 6, col=['#b06a9c', '#8a4a94', '#d08aa8'][i % 3], gloss=0.5); k.col *= (0.8 + 0.2 * np.cos(k.phase * 60))[:, None]; m.add(k)
    for x in (-0.22, 0.2): m.add(ring(0.17, 0.05, 0.08, 14, col=GOLD, glow=0.3).turn(z=90).move(x, 0.15, 0))
    return m


def fibril_bridge():
    m = M(); n = 13
    for s in (-1, 1):
        m.add(tube(curve((-0.5, 0.02, 0.13 * s), (0, 0.2, 0.11 * s), (0.5, 0.02, 0.13 * s), n=n), 0.035, 6, col=TEAL, gloss=0.6))
    top = curve((-0.5, 0.02, 0), (0, 0.2, 0), (0.5, 0.02, 0), n=n)
    for i in range(1, n - 1):
        m.add(tube(curve(top[i] + [0, 0, -0.13], top[i] + [0, 0.035, 0], top[i] + [0, 0, 0.13], n=4), 0.024, 5, col='#8f6ad8'))
        if i % 3 == 0:
            for s in (-1, 1): m.add(tube([top[i] + [0, 0, 0.12 * s], top[i] + [0.02, -0.12, 0.2 * s]], [0.02, 0.006], 4, col=TEAL), ico(0.03, 0, col=GOLD, glow=1).move(top[i] + [0, 0.03, 0.125 * s]))
    return m


def _mound(r, col='#4a3f78'):
    """Swollen tissue where a prop grows out of the floor, close to the floor's own colour."""
    t = ball((r, r * 0.45, r), 10, 5, col=col, gloss=0.3); t.shade('#8a6cc0', 0.5 * smooth(0, r * 0.45, t.v[:, 1])); return t


def membrane_curtain():
    """A ruffled frill: narrow root, wide rippling lip, so the camera above sees the ruffle and not an edge."""
    n, k = 40, 6; v = []; f = []
    for side in (0, 1):
        for j in range(k):
            y = j / (k - 1)
            for i in range(n):
                x = i / (n - 1) - 0.5; wave = math.sin(x * 17)
                v.append([x * (0.8 + 0.2 * y), 0.36 * math.sin(y * 1.9) + 0.03 * y * math.cos(x * 51) - side * 0.016, 0.06 * math.sin(x * 6) + 0.10 * wave * (0.35 + 0.65 * y) + 0.30 * y ** 2.2])
    for j in range(k - 1):
        for i in range(n - 1):
            a = j * n + i; b = n * k; f += [(a, a + 1, a + 1 + n, a + n), (a + b, a + n + b, a + 1 + n + b, a + 1 + b)]
    m = M(v, f, col=MAG, gloss=0.6, clear=0.35); y = np.tile(np.repeat(np.linspace(0, 1, k), n), 2)
    m.shade('#3c1a70', smooth(0.65, 0.0, y)); m.shade('#c878c0', smooth(0.7, 1, y)); m.glow = 0.25 * smooth(0.8, 1, y); m.sway = 0.4 * y; m.phase = m.v[:, 0] + 0.5
    for i in range(5): m.add(_mound(0.10).move(-0.4 + i * 0.2, 0, 0.06 * math.sin((-0.4 + i * 0.2) * 6)))
    return m


def bone_lattice_arch():
    m = M(); bone = '#c8b8d8'
    a = curve((-0.46, 0, 0), (-0.36, 0.4, 0), (0, 0.62, 0), (0.36, 0.4, 0), (0.46, 0, 0), n=13)
    for dz in (-0.1, 0.1):
        t = tube(a + [0, 0, dz], 0.05 + 0.012 * np.sin(np.arange(13) * 1.7), 7, col=bone, gloss=0.4); t.shade(VIO, 0.6 * smooth(0.25, 0, t.v[:, 1])); m.add(t)
    for i in range(12): m.add(tube([a[i] + [0, 0, -0.1 if i % 2 else 0.1], a[i + 1] + [0, 0, 0.1 if i % 2 else -0.1]], [0.036, 0.024], 5, col='#a892c0'))
    for x in (-0.46, 0.46): m.add(ico((0.13, 0.08, 0.17), 1, col='#55407a').move(x, 0.02, 0))
    for i in (3, 6, 9): m.add(ico(0.035, 1, col=TEAL, glow=1).move(a[i] + [0, 0.05, 0]))
    return m


def spore_pod():
    m = M()
    for k, (x, z, s, a) in enumerate(((0, 0, 1, 0), (0.33, 0.1, 0.62, 40), (-0.25, 0.22, 0.5, 200))):
        p = M().add(ico((0.12, 0.1, 0.12), 1, col='#ffcf5a', glow=0.9).move(y=0.3))
        for i in range(6):
            q = tube(curve((0.05, 0, 0), (0.22, 0.16, 0), (0.19, 0.4, 0), (0.1, 0.52, 0), n=6), [0.05, 0.1, 0.105, 0.08, 0.05, 0.008], 6, flat=0.45, col='#8a2f86', gloss=0.6); q.shade('#ff9ad8', q.phase ** 2); m_ = q.turn(y=i * 60 + a); p.add(m_)
        m.add(p.scale(s).move(x, 0, z))
    return m


def broken_cell_husk():
    b = ico(0.45, 3, col='#6a4a9a', gloss=0.6); b.push(0.05 * fbm(b.v, 3, 2))
    keep = [q for q in b.f if b.v[list(q)].mean(0)[1] + 0.28 * noise(b.v[list(q)].mean(0), 4, 3)[0] < 0.12]
    rim = M(b.v, None); inner = b.copy(); inner.f = [q[::-1] for q in keep]; b.f = keep; inner.v = inner.v * 0.9; inner.set(col='#2a0f3a', gloss=0.8); inner.shade('#d84aa0', 0.5 * smooth(-0.1, 0.15, inner.v[:, 1])); inner.glow = 0.5 * smooth(0.0, 0.16, inner.v[:, 1])
    m = M().add(b, inner); m.v[:, 1] = np.maximum(m.v[:, 1], -0.3)
    for i in range(5):
        a = i * 1.35; m.add(ico((0.08, 0.02, 0.06), 1, col='#8a68b8').turn(z=20 * i).move(0.52 * math.cos(a), -0.27, 0.52 * math.sin(a)))
    return m.add(ico(0.11, 1, col=GOLD, glow=0.6).move(0.05, -0.18, 0))


def stalked_anemone():
    m = M().add(lathe([(0.17, 0), (0.1, 0.06), (0.07, 0.2), (0.08, 0.36), (0.14, 0.46), (0.17, 0.5), (0.1, 0.52)], 10, col='#4a2a8a', gloss=0.6))
    m.shade(TEAL, smooth(0.1, 0.5, m.v[:, 1])); m.sway = 0.25 * m.v[:, 1]
    m.add(ico((0.1, 0.05, 0.1), 1, col=GOLD, glow=0.9).move(y=0.53))
    for i in range(14):
        a = i * 360 / 14; l = 1 if i % 2 else 0.75
        t = tube(curve((0.12, 0.5, 0), (0.28 * l, 0.68, 0), (0.42 * l, 0.62, 0), (0.48 * l, 0.48, 0), n=7), np.linspace(0.034, 0.012, 7), 5, col=MAG); t.shade('#ffd0f0', t.phase); t.glow = 0.7 * t.phase ** 2; t.sway = 0.2 + 0.7 * t.phase; t.phase[:] = i / 14; m.add(t.turn(y=a))
    return m


def floating_debris():
    r = np.random.default_rng(21); m = M()
    for i in range(6):
        p = ico((0.11 + 0.1 * r.random(), 0.05 + 0.05 * r.random(), 0.1 + 0.08 * r.random()), 1, col=[VIO, '#38507a', '#7a3a78'][i % 3], gloss=0.6); p.push(0.05 * noise(p.v, 7, i)); a = i * 1.05
        m.add(p.turn(x=40 * r.random(), y=360 * r.random(), z=60 * r.random()).move(0.33 * math.cos(a) * (i > 0), 0.25 * (r.random() - 0.5), 0.33 * math.sin(a) * (i > 0)))
    for i in range(4): m.add(ico(0.03, 0, col=TEAL, glow=1).move(r.uniform(-0.4, 0.4), r.uniform(-0.1, 0.2), r.uniform(-0.4, 0.4)))
    return m


P = dict(base=True)
ASSETS = {
    'viral_capsid': ('hazard', viral_capsid, dict(smooth=20)), 'lysosome': ('hazard', lysosome, {}), 'nutrient_vesicle': ('food', nutrient_vesicle, dict(smooth=80, ao=False)),
    'mitochondrion': ('normal', mitochondrion, {}), 'crawling_mite_a': ('normal', crawling_mite_a, {}), 'crawling_mite_b': ('normal', crawling_mite_b, {}),
    'flagellate_swimmer_a': ('normal', flagellate_swimmer_a, dict(smooth=60)), 'flagellate_swimmer_b': ('normal', flagellate_swimmer_b, dict(smooth=60)),
    'prop_dna_root_coil': ('landmark', dna_root_coil, P), 'prop_cilia_tuft': ('landmark', cilia_tuft, P), 'prop_atp_cluster': ('prop', atp_cluster, dict(base=True, smooth=20)), 'prop_pore_gate': ('landmark', pore_gate, P),
    'prop_collagen_bundle': ('landmark', collagen_bundle, P), 'prop_fibril_bridge': ('landmark', fibril_bridge, P), 'prop_membrane_curtain': ('landmark', membrane_curtain, P), 'prop_bone_lattice_arch': ('landmark', bone_lattice_arch, P),
    'prop_spore_pod': ('landmark', spore_pod, P), 'prop_broken_cell_husk': ('landmark', broken_cell_husk, P), 'prop_stalked_anemone': ('landmark', stalked_anemone, P), 'prop_floating_debris': ('landmark', floating_debris, dict(smooth=20)),
}
