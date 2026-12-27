# Boat (c): a toy fishing boat made wholly by script in Blender. Usage: python boat_blender.py out.json   (needs bpy)
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from kit import *
import bmesh
fresh()
RED, WHITE, MUSTARD, WOOD, TEAL, CHARCOAL, LAMP = '#e5301f', '#fff4e2', '#f4ae2c', '#c98a55', '#2f8f9d', '#2e3440', '#ffd27a'
def mesh(name, verts, faces, smooth=True):
    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces); me.update(); ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    for p in me.polygons: p.use_smooth = smooth
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free(); return ob
def box(x, y, z, a, b, c, r=.05, turn=0):
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x, y, z), rotation=(0, turn, 0)); ob = bpy.context.object; ob.scale = (a, b, c); bpy.ops.object.transform_apply(location=False, rotation=False, scale=True); bevel(ob, r); bpy.ops.object.shade_auto_smooth(angle=math.radians(50)); return ob
def rod(x, y, z, r, h, n=16, b=.02, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cylinder_add(vertices=n, radius=r, depth=h, location=(x, y, z), rotation=rot); ob = bpy.context.object
    if b: bevel(ob, b)
    bpy.ops.object.shade_auto_smooth(angle=math.radians(50)); return ob
# the hull: cross sections from stern (0) to bow (1), full and round like a bath toy
NX, NY = 22, 12
def width(t): return .60 * (1 - max(0, (t - .45) / .55) ** 2.4) * (.84 + .16 * min(1, t / .25)) + .012
def rail(t): return .40 + .30 * max(0, (t - .35) / .65) ** 2 + .05 * (1 - t) ** 3
def keel(t): return -.42 + .34 * max(0, (t - .72) / .28) ** 2 + .10 * (1 - min(1, t / .12))
levels = [0] + [(j / NY) for j in range(1, NY + 1)]
def section(t, inset=0, top=None):
    x = -1.28 + 2.56 * t + .16 * max(0, t - .6); out = []
    for j in range(-NY, NY + 1):
        u = abs(j) / NY; z = keel(t) + (rail(t) - keel(t)) * u ** 1.45; w = (width(t) - inset) * (1 - (1 - u) ** 2.6) ** .62 * (.93 + .07 * u); out.append((x + .10 * u * max(0, t - .5) * 2, math.copysign(max(w, 0), j) if j else 0, z))
    return out
rows = [section(i / NX) for i in range(NX + 1)]; W = 2 * NY + 1; v = [p for r in rows for p in r]; f = [(i * W + j, i * W + j + 1, (i + 1) * W + j + 1, (i + 1) * W + j) for i in range(NX) for j in range(W - 1)]; f.append(tuple(range(W)))
def paint(c): return RED if c.z < .02 else WHITE if c.z < .02 else '#fff4e2'
hull = mesh('hull', v, f)
# a clean waterline: the hull is cut there, so that the red ends in one straight line
bm = bmesh.new(); bm.from_mesh(hull.data); bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, .05), plane_no=(0, 0, 1)); bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, .13), plane_no=(0, 0, 1)); bm.to_mesh(hull.data); bm.free()
part(hull, lambda c: RED if c.z < .05 else MUSTARD if c.z < .13 else WHITE, .12, .85)
# deck, and a thick rounded rail round it
edge = [section(i / NX)[-1] for i in range(NX + 1)]; left = [section(i / NX)[0] for i in range(NX + 1)]
part(mesh('deck', [(x, y * .97, z - .10) for x, y, z in edge] + [(x, y * .97, z - .10) for x, y, z in left], [(i, i + 1, NX + 2 + i, NX + 1 + i) for i in range(NX)], False), WOOD, .05, .35)
c = bpy.data.curves.new('rail', 'CURVE'); c.dimensions = '3D'; c.bevel_depth = .055; c.bevel_resolution = 2; s = c.splines.new('POLY'); loop = edge + left[::-1]; s.points.add(len(loop) - 1)
for q, p in zip(s.points, loop): q.co = (*p, 1)
s.use_cyclic_u = True; ob = bpy.data.objects.new('rail', c); bpy.context.collection.objects.link(ob); s.use_smooth = True; part(ob, RED, .15, .8)
# the house, its roof, windows, funnel, mast, lamp, and what lies about
part(box(-.30, 0, .72, .82, .66, .66, .09), WHITE, .22, .7); part(box(-.27, 0, 1.09, 1.02, .82, .11, .05), TEAL, .15, .75)
part(box(.115, 0, .84, .03, .44, .24, .012), LAMP, 1, .9)
for y in (-.335, .335):
    for x in (-.52, -.12): part(rod(x, y, .82, .115, .03, 18, 0, (math.pi / 2, 0, 0)), LAMP, 1, .9)
part(rod(-.48, 0, 1.36, .15, .50, 20, .03), MUSTARD, .2, .8); part(rod(-.48, 0, 1.55, .158, .12, 20, .02), CHARCOAL, 0, .6)
part(rod(.62, 0, .98, .032, 1.05, 10, 0), CHARCOAL, .05, .5); part(rod(.40, 0, 1.28, .022, .62, 8, 0, (0, math.radians(62), 0)), CHARCOAL, .05, .5)
bpy.ops.mesh.primitive_uv_sphere_add(segments=14, ring_count=8, radius=.085, location=(.62, 0, 1.54)); bpy.ops.object.shade_smooth(); part(bpy.context.object, LAMP, 1, .9)
part(box(.55, .20, .50, .26, .26, .24, .03), MUSTARD, .1, .4); part(box(.42, -.20, .47, .22, .24, .18, .03), TEAL, .1, .4)
for x in (-.62, -.05, .5):
    for y in (-1, 1):
        t = (x + 1.28) / 2.56; bpy.ops.mesh.primitive_torus_add(major_segments=14, minor_segments=6, major_radius=.105, minor_radius=.042, location=(x, y * (width(t) + .01), .24), rotation=(math.pi / 2, 0, 0)); bpy.ops.object.shade_smooth(); part(bpy.context.object, CHARCOAL, .02, .4)
save(sys.argv[1], pack())
