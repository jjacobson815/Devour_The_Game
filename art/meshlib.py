"""Small deterministic mesh toolkit for Accretion's models.

Shapes are authored in Godot's axes (Y up, +Z forward). Every vertex carries:
  col   base colour (sRGB)            -> COLOR.rgb
  glow  0..1 self-illumination        -> COLOR.a
  gloss 0..1 highlight strength       -> UV.x
  clear 0..1 fake translucency        -> UV.y
  sway  signed movement amount        -> UV2.x (stored as sway * 0.5 + 0.5)
  phase 0..1 movement offset          -> UV2.y
"""
import math
import numpy as np

TAU = math.tau


def rgb(h):
    h = h.lstrip('#')
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])


def mix(a, b, t):
    a = np.asarray(a, float); b = np.asarray(b, float)
    t = np.asarray(t, float)
    if t.ndim: t = t[:, None]
    return a * (1 - t) + b * t


def smooth(e0, e1, x):
    t = np.clip((np.asarray(x, float) - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- noise
def _hash(ix, iy, iz, seed):
    n = (ix * 374761393 + iy * 668265263 + iz * 2147483647 + seed * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 16)) * 2246822519) & 0xFFFFFFFF
    return ((n ^ (n >> 15)) & 0xFFFFFF) / 0xFFFFFF


def noise(p, freq=1.0, seed=0):
    """Value noise in -1..1."""
    p = np.atleast_2d(np.asarray(p, float)) * freq + 100.0
    i = np.floor(p).astype(np.int64); f = p - i
    u = f * f * (3 - 2 * f)
    out = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (u[:, 0] if dx else 1 - u[:, 0]) * (u[:, 1] if dy else 1 - u[:, 1]) * (u[:, 2] if dz else 1 - u[:, 2])
                out = out + w * _hash(i[:, 0] + dx, i[:, 1] + dy, i[:, 2] + dz, seed)
    return out * 2 - 1


def fbm(p, freq=1.0, seed=0, octaves=3):
    p = np.atleast_2d(np.asarray(p, float))
    return sum(noise(p, freq * 2 ** o, seed + o * 17) * 0.5 ** o for o in range(octaves)) / 1.75


def cells(p, freq=1.0, seed=0):
    """Worley distances (nearest, second nearest) for cracks, craters and cobbles."""
    p = np.atleast_2d(np.asarray(p, float)) * freq + 100.0
    i = np.floor(p).astype(np.int64); f = p - i
    d1 = np.full(len(p), 9.0); d2 = d1.copy()
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            for dz in (-1, 0, 1):
                g = i + [dx, dy, dz]
                pt = np.stack([_hash(g[:, 0], g[:, 1], g[:, 2], seed + k) for k in (0, 7, 13)], 1) + [dx, dy, dz]
                d = np.linalg.norm(pt - f, axis=1)
                d2 = np.where(d < d1, d1, np.minimum(d2, d)); d1 = np.minimum(d1, d)
    return d1, d2


# ---------------------------------------------------------------- transforms
def rot(x=0, y=0, z=0):
    """Degrees, applied X then Y then Z."""
    x, y, z = map(math.radians, (x, y, z))
    cx, sx, cy, sy, cz, sz = math.cos(x), math.sin(x), math.cos(y), math.sin(y), math.cos(z), math.sin(z)
    rx = np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])
    ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    rz = np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    return rz @ ry @ rx


def aim(d, up=(0, 1, 0)):
    """Rotation taking +Y onto direction d."""
    d = np.asarray(d, float); d = d / np.linalg.norm(d)
    a = np.asarray(up, float)
    if abs(np.dot(a, d)) > 0.95: a = np.array([0, 0, 1.0])
    x = np.cross(d, a); x /= np.linalg.norm(x)
    return np.stack([x, d, np.cross(x, d)], 1)


class M:
    """Mesh with per-vertex attributes. Methods return self so calls chain."""

    def __init__(s, v=None, f=None, col='#888888', glow=0.0, gloss=0.25, clear=0.0):
        s.v = np.zeros((0, 3)) if v is None else np.asarray(v, float).reshape(-1, 3)
        s.f = [] if f is None else [tuple(int(i) for i in q) for q in f]
        n = len(s.v)
        s.col = np.tile(rgb(col) if isinstance(col, str) else np.asarray(col, float), (n, 1))
        s.glow = np.full(n, float(glow)); s.gloss = np.full(n, float(gloss)); s.clear = np.full(n, float(clear))
        s.sway = np.zeros(n); s.phase = np.zeros(n)
        if s.f and s.volume() < 0: s.f = [q[::-1] for q in s.f]  # primitives always face outward

    def volume(s):
        c = s.v.mean(0)
        return sum(np.dot(s.v[q[0]] - c, np.cross(s.v[q[i]] - c, s.v[q[i + 1]] - c)) for q in s.f for i in range(1, len(q) - 1))

    ATTR = ('col', 'glow', 'gloss', 'clear', 'sway', 'phase')

    def add(s, *others):
        for o in others:
            if isinstance(o, (list, tuple)):
                s.add(*o); continue
            n = len(s.v)
            s.v = np.concatenate([s.v, o.v]); s.f += [tuple(i + n for i in q) for q in o.f]
            for a in s.ATTR: setattr(s, a, np.concatenate([getattr(s, a), getattr(o, a)]))
        return s

    def copy(s):
        o = M(); o.v = s.v.copy(); o.f = list(s.f)
        for a in s.ATTR: setattr(o, a, getattr(s, a).copy())
        return o

    def move(s, x=0, y=0, z=0):
        s.v = s.v + (np.asarray(x, float) if np.ndim(x) else [x, y, z]); return s

    def scale(s, x, y=None, z=None):
        k = np.array([x, x if y is None else y, x if z is None else z], float)
        s.v = s.v * k
        if np.prod(k) < 0: s.f = [q[::-1] for q in s.f]
        return s

    def turn(s, x=0, y=0, z=0):
        s.v = s.v @ (rot(x, y, z).T if np.ndim(x) == 0 else np.asarray(x).T); return s

    def warp(s, fn):
        s.v = fn(s.v); return s

    def push(s, amount):
        """Displace along the direction from each vertex's own normal."""
        s.v = s.v + s.normals() * np.asarray(amount)[:, None]; return s

    def normals(s):
        n = np.zeros_like(s.v)
        for q in s.f:
            a, b, c = s.v[q[0]], s.v[q[1]], s.v[q[-1]]
            k = np.cross(b - a, c - a)
            for i in q: n[i] += k
        return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)

    def set(s, **kw):
        for k, val in kw.items():
            if callable(val): val = val(s.v)
            if k == 'col':
                s.col = np.tile(rgb(val), (len(s.v), 1)) if isinstance(val, str) else np.broadcast_to(np.asarray(val, float), (len(s.v), 3)).copy()
            else:
                setattr(s, k, np.broadcast_to(np.asarray(val, float), (len(s.v),)).copy())
        return s

    def shade(s, other, t):
        """Blend colour toward `other` by weight t (array or fn of verts)."""
        t = t(s.v) if callable(t) else t
        s.col = mix(s.col, rgb(other) if isinstance(other, str) else other, np.broadcast_to(np.asarray(t, float), (len(s.v),))); return s

    def speck(s, amount=0.12, freq=4, seed=1):
        s.col = np.clip(s.col * (1 + amount * noise(s.v, freq, seed))[:, None], 0, 1); return s

    def tris(s):
        return sum(len(q) - 2 for q in s.f)


# ---------------------------------------------------------------- primitives
def _grid(rows, cols, wrap=True, flip=False):
    f = []
    for r in range(rows - 1):
        for c in range(cols if wrap else cols - 1):
            a = r * cols + c; b = r * cols + (c + 1) % cols
            q = (a, b, b + cols, a + cols)
            f.append(q[::-1] if flip else q)
    return f


def ball(r=1.0, seg=12, rings=8, **kw):
    """UV ellipsoid, poles on Y. r may be a scalar or (x, y, z)."""
    r = np.broadcast_to(np.asarray(r, float), (3,))
    v = [[0, -1, 0]]
    for i in range(1, rings):
        a = math.pi * i / rings
        for j in range(seg):
            t = TAU * j / seg
            v.append([math.sin(a) * math.cos(t), -math.cos(a), math.sin(a) * math.sin(t)])
    v.append([0, 1, 0])
    f = []
    for j in range(seg): f.append((0, 1 + j, 1 + (j + 1) % seg))
    for q in _grid(rings - 1, seg, flip=True): f.append(tuple(i + 1 for i in q))
    top = len(v) - 1; b = top - seg
    for j in range(seg): f.append((b + (j + 1) % seg, b + j, top))
    return M(np.array(v) * r, f, **kw)


def ico(r=1.0, sub=1, **kw):
    t = (1 + 5 ** 0.5) / 2
    v = [(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t), (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]
    v = [np.array(p) / np.linalg.norm(p) for p in v]
    f = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
         (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]
    for _ in range(sub):
        cache = {}; nf = []
        def mid(a, b):
            k = (min(a, b), max(a, b))
            if k not in cache:
                p = v[a] + v[b]; v.append(p / np.linalg.norm(p)); cache[k] = len(v) - 1
            return cache[k]
        for a, b, c in f:
            x, y, z = mid(a, b), mid(b, c), mid(c, a)
            nf += [(a, x, z), (b, y, x), (c, z, y), (x, y, z)]
        f = nf
    return M(np.array(v) * np.broadcast_to(np.asarray(r, float), (3,)), f, **kw)


def lathe(profile, seg=12, cap=True, **kw):
    """Spin (radius, y) points, listed bottom to top, around Y."""
    v = []
    for r, y in profile:
        for j in range(seg):
            t = TAU * j / seg; v.append([r * math.cos(t), y, r * math.sin(t)])
    f = _grid(len(profile), seg, flip=True)
    if cap:
        f.append(tuple(range(seg)))
        n = (len(profile) - 1) * seg; f.append(tuple(n + j for j in range(seg))[::-1])
    return M(v, f, **kw)


def tube(path, radius, seg=6, flat=1.0, cap=True, up=(0, 1, 0), **kw):
    """Sweep a circle (squashed by `flat` across its second axis) along a path. Phase runs 0..1 along it."""
    p = np.asarray(path, float); n = len(p)
    r = np.broadcast_to(np.asarray(radius, float), (n,))
    d = np.gradient(p, axis=0); d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9)
    a = np.asarray(up, float)
    if abs(np.dot(a, d[0])) > 0.9: a = np.array([1.0, 0, 0])
    x = np.cross(a, d[0]); x /= np.linalg.norm(x)
    v = []; ph = []
    for i in range(n):
        x = x - d[i] * np.dot(x, d[i]); x /= np.linalg.norm(x); y = np.cross(d[i], x)
        for j in range(seg):
            t = TAU * j / seg
            v.append(p[i] + r[i] * (math.cos(t) * x + math.sin(t) * flat * y)); ph.append(i / (n - 1))
    f = _grid(n, seg)
    if cap:
        f.append(tuple(range(seg))[::-1]); f.append(tuple((n - 1) * seg + j for j in range(seg)))
    m = M(v, f, **kw); m.phase = np.array(ph); return m


def box(x=1, y=1, z=1, bev=0.08, **kw):
    """Box with chamfered edges (bev is a fraction of the smallest side)."""
    h = np.array([x, y, z], float) / 2; b = min(x, y, z) * bev
    idx = {}; v = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                for ax in range(3):
                    p = h - b; p = p.copy(); p[ax] = h[ax]
                    idx[(sx, sy, sz, ax)] = len(v); v.append(p * [sx, sy, sz])
    f = []
    def face(q):
        a = np.array([v[i] for i in q]); n = np.cross(a[1] - a[0], a[2] - a[0])
        f.append(tuple(q) if np.dot(n, a.mean(0)) > 0 else tuple(q[::-1]))
    loop = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for ax in range(3):
        o = [i for i in range(3) if i != ax]
        for s in (-1, 1):
            q = []
            for a, b2 in loop:
                k = [0, 0, 0]; k[ax] = s; k[o[0]] = a; k[o[1]] = b2; q.append(idx[(*k, ax)])
            face(q)
        for a, b2 in loop:
            k0 = [0, 0, 0]; k1 = [0, 0, 0]
            k0[ax] = -1; k1[ax] = 1
            for k in (k0, k1): k[o[0]] = a; k[o[1]] = b2
            face([idx[(*k0, o[0])], idx[(*k1, o[0])], idx[(*k1, o[1])], idx[(*k0, o[1])]])
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1): face([idx[(sx, sy, sz, a)] for a in range(3)])
    return M(v, f, **kw)


def ring(r=1.0, w=0.2, h=0.2, seg=24, a0=0.0, a1=360.0, bev=0.25, **kw):
    """Flat ring or arc in the XZ plane with a chamfered rectangular section."""
    full = abs(a1 - a0) >= 359.9; n = seg if full else seg + 1
    b = min(w, h) * bev; W, H = w / 2, h / 2
    sec = [(-W + b, -H), (W - b, -H), (W, -H + b), (W, H - b), (W - b, H), (-W + b, H), (-W, H - b), (-W, -H + b)]
    v = []; ph = []
    for i in range(n):
        t = math.radians(a0 + (a1 - a0) * i / seg)
        for dr, y in sec: v.append([(r + dr) * math.cos(t), y, (r + dr) * math.sin(t)]); ph.append(i / seg)
    k = 8; f = []
    for i in range(seg):
        a = i * k; c = ((i + 1) % n) * k
        for j in range(k): f.append((a + j, c + j, c + (j + 1) % k, a + (j + 1) % k)[::-1])
    if not full:
        f.append(tuple(range(k))); f.append(tuple((n - 1) * k + j for j in range(k))[::-1])
    m = M(v, f, **kw); m.phase = np.array(ph) % 1.0; return m


def slab(poly, y0, y1, bev=0.0, **kw):
    """Extrude an XZ polygon (counter-clockwise seen from above or not) from y0 to y1 with a chamfered top."""
    p = np.asarray(poly, float); n = len(p); c = p.mean(0)
    area = sum(p[i][0] * p[(i + 1) % n][1] - p[(i + 1) % n][0] * p[i][1] for i in range(n))
    if area > 0: p = p[::-1]
    rows = [(1.0, y0), (1.0, y1 - bev), (1.0 - bev / max(np.linalg.norm(p - c, axis=1).mean(), 1e-6), y1)] if bev else [(1.0, y0), (1.0, y1)]
    v = [[c[0] + (q[0] - c[0]) * k, y, c[1] + (q[1] - c[1]) * k] for k, y in rows for q in p]
    f = _grid(len(rows), n)
    f.append(tuple(range(n))[::-1]); m = (len(rows) - 1) * n; f.append(tuple(m + i for i in range(n)))
    return M(v, f, **kw)


def spike(r=0.2, h=1.0, seg=5, bend=0.0, rows=1, **kw):
    """Tapered thorn from the origin up +Y, optionally curving toward +Z."""
    pts = np.array([[0, h * i / (rows + 1), bend * (i / (rows + 1)) ** 2] for i in range(rows + 1)])
    v = []; f = []
    for i, c in enumerate(pts):
        k = r * (1 - i / (rows + 1)) ** 0.85
        for j in range(seg): t = TAU * j / seg; v.append(c + [k * math.cos(t), 0, k * math.sin(t)])
    f = _grid(rows + 1, seg, flip=True); tip = len(v); v.append([0, h, bend])
    b = rows * seg
    for j in range(seg): f.append((b + (j + 1) % seg, b + j, tip))
    f.append(tuple(range(seg)))
    m = M(v, f, **kw); m.phase = np.clip(m.v[:, 1] / h, 0, 1); return m


def curve(*pts, n=8):
    """Catmull-Rom through control points."""
    p = np.asarray(pts, float); p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = []
    segs = len(p) - 3
    for t in np.linspace(0, segs, n):
        i = min(int(t), segs - 1); u = t - i
        a, b, c, d = p[i:i + 4]
        out.append(0.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u ** 3))
    return np.array(out)


def around(n, fn, start=0.0):
    """fn(i, angle_degrees) placed n times around Y."""
    return [fn(i, start + 360.0 * i / n) for i in range(n)]
