# Shared by the boat scripts: turns Blender objects into one model in the form web/src.html draws (see modelpack.py: position, normal, colour + glow, gloss).
# Every corner's colour is darkened where other parts stand close to it, worked out with rays, so that no picture textures are needed.
import bpy, math, json, base64, sys, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

def srgb(h): return [int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)]

def fresh():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)

def part(ob, colour, glow=0, gloss=.5):
    """colour: '#rrggbb', or a function of the middle of a face (game space) that gives one"""
    ob['i'] = len(PARTS); PARTS.append((ob, colour, glow, gloss)); return ob
PARTS = []

def bevel(ob, width, segments=2):
    m = ob.modifiers.new('b', 'BEVEL'); m.width = width; m.segments = segments; m.limit_method = 'ANGLE'; m.angle_limit = math.radians(40); m.harden_normals = False; return ob

def pack(size=1.35, reach=.32, rays=48, dark=.42):
    """All parts as one model. Blender's x, y, z become the game's x, -z, y (up)."""
    dep = bpy.context.evaluated_depsgraph_get(); dep.update(); tris = []
    for ob, colour, glow, gloss in PARTS:
        me = ob.evaluated_get(dep).to_mesh(); me.transform(ob.matrix_world); me.calc_loop_triangles(); N = me.corner_normals
        for t in me.loop_triangles:
            pts = [Vector(me.vertices[v].co) for v in t.vertices]
            if t.area < 1e-7: continue
            c = colour(sum(pts, Vector()) / 3) if callable(colour) else colour
            tris.append((pts, [Vector(N[l].vector) for l in t.loops], srgb(c), glow, gloss))
    verts = [p for t in tris for p in t[0]]; tree = BVHTree.FromPolygons(verts, [(i, i + 1, i + 2) for i in range(0, len(verts), 3)])
    dirs = []; g = math.pi * (3 - math.sqrt(5))
    for i in range(rays): z = (i + .5) / rays; r = math.sqrt(1 - z * z); dirs.append(Vector((math.cos(i * g) * r, math.sin(i * g) * r, z)))
    seen, P, NN, K, F, I = {}, [], [], [], [], []
    for pts, ns, c, glow, gloss in tris:
        for p, n in zip(pts, ns):
            key = (*[round(v, 4) for v in p], *[round(v, 2) for v in n], *c, glow)
            if key not in seen:
                q = n.to_track_quat('Z', 'Y'); hit = 0
                for d in dirs:
                    h = tree.ray_cast(p + n * .004, q @ d, reach)
                    if h[0] is not None: hit += (1 - h[3] / reach) * d.z * 2 / rays * 1
                k = 1 if glow > .5 else 1 - dark * min(1, hit * 1.6)
                seen[key] = len(P); P.append((p.x, p.z, -p.y)); NN.append((n.x, n.z, -n.y)); K.append((*[v * k for v in c], glow)); F.append((gloss, 0, .5, .3))
            I.append(seen[key])
    P = np.array(P); wide = (P[:, 0].max() - P[:, 0].min()) / 2; P *= size / wide; m = float(np.abs(P).max()); e = lambda a: base64.b64encode(a.tobytes()).decode()
    return dict(tris=len(tris), m=round(m, 5), c=[0, 0, 0], p=e(np.round(P / m * 32767).astype('<i2')), n=e(np.round(np.clip(NN, -1, 1) * 127).astype('i1')), k=e(np.round(np.clip(K, 0, 1) * 255).astype('u1')), u=e(np.round(np.array(F) * 255).astype('u1')), i=e(np.array(I).astype('<u2')))

def save(path, model): json.dump(model, open(path, 'w'), separators=(',', ':')); print(path, model.pop('tris'), 'triangles')
