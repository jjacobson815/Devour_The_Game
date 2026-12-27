# The Last Tide's kit: about 20 small parts, made by script in Blender (think tank decision D-11, method picked by Jerry). The game snaps them together (web/src.html, "built").
# Every corner carries its colour, darkened where other faces of the part stand close, so there are no picture textures. A face painted 1, 2 or 3 gets its colour in the game.
# Usage: python parts.py parts.json   (needs bpy: pip install bpy). In Blender x is forward and z is up; in the game y is up.
import bpy, bmesh, math, json, base64, sys, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
RED, CREAM, WOOD, CHARCOAL, LAMP, STEEL, STONE = '#e5301f', '#fff4e2', '#c98a55', '#2e3440', '#ffd27a', '#8b97a5', '#d9cdbb'
rad, PI = math.radians, math.pi
NOW = []; OUT = {}

def add(ob, paint, glow=0, gloss=.5, smooth=40):
    for p in ob.data.polygons: p.use_smooth = True
    ob.data.set_sharp_from_angle(angle=rad(smooth)) if ob.type == 'MESH' else None
    NOW.append((ob, paint, glow, gloss)); return ob
def bevel(ob, w, n=2):
    if w: m = ob.modifiers.new('b', 'BEVEL'); m.width = w; m.segments = n; m.limit_method = 'ANGLE'; m.angle_limit = rad(40)
    return ob
def box(x, y, z, a, b, c, paint, r=.03, n=2, glow=0, gloss=.5, rot=(0, 0, 0), taper=1):
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x, y, z), rotation=rot); ob = bpy.context.object
    for v in ob.data.vertices:
        k = taper if v.co.z > 0 else 1; v.co = (v.co.x * a * k, v.co.y * b * k, v.co.z * c)
    return add(bevel(ob, r, n), paint, glow, gloss)
def rod(x, y, z, r, h, paint, n=12, b=.015, glow=0, gloss=.5, rot=(0, 0, 0), top=None):
    bpy.ops.mesh.primitive_cone_add(vertices=n, radius1=r, radius2=r if top is None else top, depth=h, location=(x, y, z), rotation=rot); return add(bevel(bpy.context.object, b, 1), paint, glow, gloss)
def ball(x, y, z, r, paint, n=10, glow=0, gloss=.5, flat=1):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=n, ring_count=max(5, n * 2 // 3), radius=r, location=(x, y, z)); ob = bpy.context.object; ob.scale = (1, 1, flat); bpy.ops.object.transform_apply(location=False, rotation=False); return add(ob, paint, glow, gloss, 180)
def torus(x, y, z, r, t, paint, n=16, m=6, glow=0, gloss=.5, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_torus_add(major_segments=n, minor_segments=m, major_radius=r, minor_radius=t, location=(x, y, z), rotation=rot); return add(bpy.context.object, paint, glow, gloss, 180)
def mesh(verts, faces, paint, glow=0, gloss=.5, smooth=40, both=False):
    me = bpy.data.meshes.new('m'); me.from_pydata(verts, [], faces); ob = bpy.data.objects.new('m', me); bpy.context.collection.objects.link(ob); bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
    if both: m = ob.modifiers.new('s', 'SOLIDIFY'); m.thickness = both; m.offset = 0
    return add(ob, paint, glow, gloss, smooth)
def rope(points, r, paint, closed=False, glow=0, gloss=.5):
    c = bpy.data.curves.new('c', 'CURVE'); c.dimensions = '3D'; c.bevel_depth = r; c.bevel_resolution = 1; s = c.splines.new('POLY'); s.points.add(len(points) - 1)
    for q, p in zip(s.points, points): q.co = (*p, 1)
    s.use_cyclic_u = closed; ob = bpy.data.objects.new('c', c); bpy.context.collection.objects.link(ob); bpy.context.view_layer.objects.active = ob; ob.select_set(True); me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get())); bpy.data.objects.remove(ob)
    ob = bpy.data.objects.new('r', me); bpy.context.collection.objects.link(ob); return add(ob, paint, glow, gloss, 180)

def done(name, reach=.3, dark=.45, rays=40, ground=False):
    dep = bpy.context.evaluated_depsgraph_get(); dep.update(); tris = []
    for ob, paint, glow, gloss in NOW:
        me = ob.evaluated_get(dep).to_mesh(); me.transform(ob.matrix_world); me.calc_loop_triangles(); N = me.corner_normals
        for t in me.loop_triangles:
            if t.area > 1e-7: pts = [Vector(me.vertices[v].co) for v in t.vertices]; tris.append((pts, [Vector(N[l].vector) for l in t.loops], paint(sum(pts, Vector()) / 3) if callable(paint) else paint, glow, gloss))
    V = [p for t in tris for p in t[0]]; F = [(i, i + 1, i + 2) for i in range(0, len(V), 3)]
    if ground: b = len(V); V += [Vector((x, y, -.01)) for x, y in ((-9, -9), (9, -9), (9, 9), (-9, 9))]; F += [(b, b + 1, b + 2, b + 3)]
    tree = BVHTree.FromPolygons(V, F); dirs = []; g = PI * (3 - math.sqrt(5))
    for i in range(rays): z = (i + .5) / rays; r = math.sqrt(1 - z * z); dirs.append(Vector((math.cos(i * g) * r, math.sin(i * g) * r, z)))
    seen, P, NN, K, X, S, I = {}, [], [], [], [], [], []
    for pts, ns, c, glow, gloss in tris:
        slot = c if isinstance(c, int) else 0; rgb = [1, 1, 1] if slot else [int(c[i:i + 2], 16) / 255 for i in (1, 3, 5)]
        for p, n in zip(pts, ns):
            key = (*[round(v, 3) for v in p], *[round(v, 1) for v in n], c, glow)
            if key not in seen:
                q = n.to_track_quat('Z', 'Y'); hit = sum((1 - h[3] / reach) * d.z * 2 / rays for d in dirs for h in [tree.ray_cast(p + n * .004, q @ d, reach)] if h[0] is not None)
                k = 1 if glow > .5 else 1 - dark * min(1, hit * 1.6); seen[key] = len(P); P.append((p.x, p.z, -p.y)); NN.append((n.x, n.z, -n.y)); K.append((*[v * k for v in rgb], glow)); X.append((gloss, 0, .5, .3)); S.append(slot)
            I.append(seen[key])
    P = np.array(P); m = float(np.abs(P).max()); e = lambda a: base64.b64encode(a.tobytes()).decode()
    OUT[name] = dict(m=round(m, 5), p=e(np.round(P / m * 32767).astype('<i2')), n=e(np.round(np.clip(NN, -1, 1) * 127).astype('i1')), k=e(np.round(np.clip(K, 0, 1) * 255).astype('u1')), x=e(np.array([round(q[0] * 255) for q in X]).astype('u1')), s=e(np.array(S).astype('u1')), i=e(np.array(I).astype('<u2')))
    print(f'{name:10} {len(tris):5} triangles {len(json.dumps(OUT[name])) / 1024:6.1f} KB'); NOW.clear()
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)

# --- HULLS. Red up to the waterline (z = 0), a stripe, then colour 1. Round and full, like bath toys. `long` and `wide` are half sizes
def hull(long, wide, deep, side, sheer, nx, ny, blunt=2.4, stern=.84, open_=False):
    width = lambda t: wide * (1 - max(0, (t - .45) / .55) ** blunt) * (stern + (1 - stern) * min(1, t / .25)) + .012
    rail = lambda t: side + sheer * max(0, (t - .35) / .65) ** 2 + .1 * side * (1 - t) ** 3
    keel = lambda t: -deep + .8 * deep * max(0, (t - .72) / .28) ** 2 + .24 * deep * (1 - min(1, t / .12))
    def section(t):
        out = []
        for j in range(-ny, ny + 1):
            u = abs(j) / ny; w = width(t) * (1 - (1 - u) ** 2.6) ** .62 * (.93 + .07 * u); out.append((-long + 2 * long * t + .1 * u * max(0, t - .5) * 2, math.copysign(w, j) if j else 0, keel(t) + (rail(t) - keel(t)) * u ** 1.45))
        return out
    rows = [section(i / nx) for i in range(nx + 1)]; W = 2 * ny + 1; V = [p for r in rows for p in r]; F = [(i * W + j, i * W + j + 1, (i + 1) * W + j + 1, (i + 1) * W + j) for i in range(nx) for j in range(W - 1)] + [tuple(range(W))]
    line = .18 * side; ob = mesh(V, F, lambda c: RED if c.z < .03 else 2 if c.z < .03 + line else 1, .12, .85, 50); bm = bmesh.new(); bm.from_mesh(ob.data)
    for h in (.03, .03 + line): bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, h), plane_no=(0, 0, 1))
    bm.to_mesh(ob.data); bm.free(); a = [r[-1] for r in rows]; b = [r[0] for r in rows]; low = .55 * side if open_ else .1
    mesh([(x, y * .97, z - low * (1 if not open_ else 1)) for x, y, z in a] + [(x, y * .97, z - low) for x, y, z in b], [(i, i + 1, nx + 2 + i, nx + 1 + i) for i in range(nx)], WOOD, .05, .35)
    if open_: # the inner side of the planks
        for e in (a, b): mesh([(x, y * .95, z) for x, y, z in e] + [(x, y * .9, z - low) for x, y, z in e], [(i, i + 1, nx + 2 + i, nx + 1 + i) for i in range(nx)], WOOD, .05, .35)
    rope(a + b[::-1], .05 if not open_ else .045, 2, True, .15, .8)
hull(1.0, .52, .26, .30, .16, 12, 6, open_=True); box(-.25, 0, .22, .2, .86, .05, WOOD, .015, 1); box(.28, 0, .24, .18, .82, .05, WOOD, .015, 1); done('hull_s')
hull(1.28, .60, .42, .40, .30, 16, 8); done('hull_m')
hull(1.36, .46, .34, .36, .26, 16, 8, 3.2, .9); done('hull_l')

# --- WHAT STANDS ON THEM (standing on z = 0)
box(0, 0, .30, .80, .66, .62, 1, .08, 2, .2, .7); box(.03, 0, .66, 1.0, .82, .11, 2, .045, 2, .15, .75); box(.405, 0, .40, .03, .44, .24, LAMP, 0, 1, 1, .9)
for y in (-.335, .335):
    for x in (-.2, .18): rod(x, y, .38, .115, .03, LAMP, 14, 0, 1, .9, (PI / 2, 0, 0))
done('cabin')
box(0, 0, .22, .44, .74, .44, 1, .04, 2, .2, .7); box(.02, 0, .60, .38, .84, .32, 1, .04, 2, .2, .7); box(.215, 0, .62, .02, .72, .12, LAMP, 0, 1, 1, .9); box(0, 0, .79, .46, .9, .06, 2, .025, 1, .15, .7)
for y in (-.2, .2): box(.225, y, .24, .02, .13, .12, LAMP, 0, 1, 1, .9)
done('bridge')
rod(0, 0, .22, .15, .44, 1, 14, .02, .2, .8); rod(0, 0, .42, .16, .12, CHARCOAL, 14, .02, 0, .6); done('funnel')
rod(0, 0, .52, .032, 1.04, CHARCOAL, 7, 0); rod(-.22, 0, .74, .02, .62, CHARCOAL, 6, 0, 0, .5, (0, rad(62), 0)); ball(0, 0, 1.08, .085, LAMP, 10, 1, .9); done('mast')
rod(0, 0, 1.12, .035, 2.24, CREAM, 7, 0); rod(-.5, 0, .26, .025, 1.05, CREAM, 6, 0, 0, .5, (0, PI / 2, 0))
def sail(a, b, c, paint): # a triangle that bellies out
    n = 6; V, F, at = [], [], {}
    for i in range(n + 1):
        for j in range(n + 1 - i):
            u, v = i / n, j / n; w = 1 - u - v; at[i, j] = len(V); V.append((a[0] * w + b[0] * u + c[0] * v, .27 * (max(0, u * v * w) * 27) ** .5 * .8, a[2] * w + b[2] * u + c[2] * v))
    for i in range(n):
        for j in range(n - i):
            F.append((at[i, j], at[i + 1, j], at[i, j + 1]))
            if j < n - i - 1: F.append((at[i + 1, j], at[i + 1, j + 1], at[i, j + 1]))
    mesh(V, F, paint, .4, .4, 180, .02)
sail((-.06, 0, .32), (-1.02, 0, .32), (-.06, 0, 2.16), 1); sail((.95, 0, .22), (.1, 0, .34), (.08, 0, 1.95), 2); done('sail')
for y in (-.16, .16):
    for x in (-.16, .16): box(x, y, .6, .06, .06, 1.2, 1, 0, 1, .2, .6)
for z in (.4, .8): box(0, 0, z, .40, .40, .05, 1, 0, 1, .2, .6)
box(0, 0, 1.28, .48, .44, .2, 1, .03, 1, .2, .6); box(.52, 0, 1.44, 1.75, .13, .13, 1, .02, 1, .2, .6); box(-.42, 0, 1.38, .22, .3, .24, CHARCOAL, .02, 1); box(.12, .24, 1.26, .18, .14, .2, CREAM, .02, 1, .2); box(.215, .24, 1.28, .01, .1, .12, LAMP, 0, 1, 1); rod(1.2, 0, 1.12, .015, .6, CHARCOAL, 5, 0); box(1.2, 0, .8, .1, .1, .1, CHARCOAL, .02, 1); ball(1.38, 0, 1.55, .055, LAMP, 8, 1, .9); done('crane')
box(0, 0, .13, .26, .26, .26, 1, .025, 1, .1, .4)
for z in (.06, .2): box(0, 0, z, .275, .275, .035, 2, .0, 1, .05, .4)
done('crate')
box(0, 0, .17, .62, .32, .32, 1, .02, 1, .15, .5)
for i in range(7):
    for y in (-.162, .162): box(-.24 + i * .08, y, .17, .025, .012, .26, 1, 0, 1, .15, .5)
done('container')
torus(0, 0, 0, .105, .042, CHARCOAL, 12, 5, .02, .4, (PI / 2, 0, 0)); done('tyre')

# --- ON SHORE
box(0, 0, .26, .72, .52, .52, 1, .02, 1, .15, .5); mesh([(-.42, -.33, .5), (.42, -.33, .5), (.42, .33, .5), (-.42, .33, .5), (-.42, 0, .88), (.42, 0, .88)], [(0, 1, 5, 4), (2, 3, 4, 5), (0, 4, 3), (1, 2, 5), (0, 3, 2, 1)], 2, .1, .5, 20); box(.22, .1, .82, .11, .11, .3, STONE, .01, 1)
for x in (-.2, .2):
    for y in (-.265, .265): box(x, y, .3, .13, .02, .15, LAMP, 0, 1, 1, .9)
box(0, -.265, .17, .13, .025, .3, CHARCOAL, 0, 1); box(.365, 0, .3, .02, .14, .15, LAMP, 0, 1, 1, .9); done('house', ground=True)
box(0, 0, .5, .34, .34, 1.0, 1, .035, 2, .2, .8, taper=.88); box(0, 0, 1.02, .24, .24, .08, 2, .02, 1, .2, .7)
for z in (.2, .4, .6, .8):
    k = .345 * (1 - .12 * z)
    for a in range(4): box(math.cos(a * PI / 2) * k / 2, math.sin(a * PI / 2) * k / 2, z, .012, .2, .07, LAMP, 0, 1, .9, .9, (0, 0, a * PI / 2))
done('block', ground=True)
box(0, 0, .36, 1.9, .40, 1.0, CHARCOAL, .03, 1, .05, .5, taper=.94); box(0, 0, .90, 1.92, .56, .12, STEEL, .03, 2, .1, .6)
for x in (-.62, 0, .62): box(x, -.24, .3, .2, .14, .9, CHARCOAL, .03, 1, .05, .4, taper=.8)
box(0, 0, 1.0, .07, .07, .16, CHARCOAL, 0, 1); ball(0, 0, 1.13, .085, LAMP, 8, 1, .9); done('wall', ground=True)
rod(0, 0, -.10, 1, .42, RED, 28, .06, .1, .8, top=1.0); rod(0, 0, .15, 1.03, .16, 1, 28, .03, .15, .7); rod(0, 0, .25, .97, .05, 2, 28, 0, .1, .4); done('float_round')
box(0, 0, -.12, 1.9, 1.5, .36, RED, .07, 2, .1, .8); box(0, 0, .13, 1.96, 1.56, .16, 1, .03, 1, .15, .6); box(0, 0, .22, 1.82, 1.42, .04, STEEL, 0, 1, .06, .3)
for x in (-.93, .93):
    for y in (-.4, .4): torus(x * 1.055, y, .1, .09, .035, CHARCOAL, 10, 5, .02, .4, (0, PI / 2, 0))
done('float_square')
rod(0, 0, .2, .02, .4, CHARCOAL, 6, 0); ball(0, 0, .43, .06, LAMP, 8, 1, .9); done('lamp')

# --- THE THREE CROWNS, one for each floating city
R = .62; torus(0, 0, .82, R, .045, 1, 24, 6, .5, .8, (PI / 2, 0, 0)); torus(0, 0, .82, R * .8, .02, 1, 24, 4, .5, .8, (PI / 2, 0, 0)); rod(0, 0, .82, .09, .24, 2, 10, .01, .2, .7, (PI / 2, 0, 0))
for i in range(8): a = i * PI / 4; rod(math.cos(a) * R / 2, 0, .82 + math.sin(a) * R / 2, .018, R, CREAM, 5, 0, .2, .5, (0, PI / 2 - a, 0)); box(math.cos(a) * R, 0, .82 + math.sin(a) * R - .08, .13, .16, .13, LAMP if i % 2 else 2, .03, 1, .9 if i % 2 else .2, .8)
for y in (-.17, .17):
    for x in (-.3, .3): rod(x / 2, y, .41, .03, .88, CREAM, 6, 0, .2, .5, (0, -math.atan2(x, .82), 0))
done('crown_wheel')
for i, (x, h) in enumerate(((-.34, .95), (0, 1.35), (.34, .8))): # tall shells like sails in the wind
    n = 7; V = [(x + .30 * math.sin(u / n * PI) * .5 * (1 - v / n) - .1 * v / n, (.34 - .30 * (v / n) ** 1.5) * math.cos(u / n * PI), h * math.sin(v / n * PI / 2)) for v in range(n + 1) for u in range(n + 1)]
    mesh(V, [(v * 8 + u, v * 8 + u + 1, v * 8 + u + 9, v * 8 + u + 8) for v in range(n) for u in range(n)], 1 if i != 1 else 2, .4, .6, 180, .03)
done('crown_sails')
n = 16; prof = [(.40, .0), (.37, .07), (.28, .17), (.23, .36), (.16, .48), (.0, .52)]; V = [(math.cos(a * 2 * PI / n) * r, math.sin(a * 2 * PI / n) * r, .52 + z) for r, z in prof for a in range(n)]
mesh(V, [(j * n + a, j * n + (a + 1) % n, (j + 1) * n + (a + 1) % n, (j + 1) * n + a) for j in range(5) for a in range(n)], 1, .45, 1, 60); ball(0, 0, .52, .09, 2, 8, .3, .8)
for x in (-.5, .5): box(x, 0, .62, .1, .12, 1.24, CREAM, .02, 1, .15, .6)
box(0, 0, 1.22, 1.2, .16, .12, 2, .03, 1, .15, .6); mesh([(-.66, -.2, 1.27), (.66, -.2, 1.27), (.66, .2, 1.27), (-.66, .2, 1.27), (-.4, 0, 1.52), (.4, 0, 1.52)], [(0, 1, 5, 4), (2, 3, 4, 5), (0, 4, 3), (1, 2, 5), (0, 3, 2, 1)], 2, .15, .6, 20); done('crown_bell')
json.dump(OUT, open(sys.argv[1], 'w'), separators=(',', ':')); print(len(OUT), 'parts', round(len(json.dumps(OUT)) / 1024), 'KB')
