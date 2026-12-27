# Boat (b): "boat-tug-a" from Kenney's Watercraft Kit 2.1 (CC0, see kenney/License.txt), put through Blender by script: cut at the waterline, its small
# picture turned into plain colours of our palette, edges rounded a little, the same shading as boat (c). Usage: python boat_kenney.py out.json   (needs bpy)
import sys, os; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
from kit import *
import bmesh
from mathutils import Matrix
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=HERE + '/kenney/boat-tug-a.glb')
src = next(o for o in bpy.data.objects if o.type == 'MESH'); im = bpy.data.images[0]; W, H = im.size; px = list(im.pixels)
RED, WHITE, MUSTARD, WOOD, TEAL, CHARCOAL, LAMP = '#e5301f', '#fff4e2', '#f4ae2c', '#c98a55', '#2f8f9d', '#2e3440', '#ffd27a'
WATER = .50 # how deep it sits, in the model's own units
bm = bmesh.new(); bm.from_mesh(src.data); bm.transform(Matrix.Translation((0, 0, -WATER)) @ Matrix.Rotation(math.pi / 2, 4, 'Z') @ src.matrix_world); uv = bm.loops.layers.uv.active
def was(f):
    u = sum(l[uv].uv.x for l in f.loops) / len(f.loops); v = sum(l[uv].uv.y for l in f.loops) / len(f.loops); i = (int(v % 1 * H) % H * W + int(u % 1 * W) % W) * 4; return px[i:i + 3]
layer = bm.faces.layers.int.new('kind')
for f in bm.faces: # what each face is, by the colour it had
    r, g, b = was(f); z = f.calc_center_median().z + WATER
    f[layer] = 1 if r > g * 1.6 and z > 1.35 else 2 if r > g * 1.6 else 6 if b > .93 and b - r > .15 else 5 if r < .4 else 4 if r < .55 and z > 1.7 else 7 if r < .55 else 3 # 1 roof 2 rail 3 pale 4 funnel 5 dark 6 glass 7 deck
for h in (.0, .10):
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, h), plane_no=(0, 0, 1))
bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=.0005)
look = {1: (TEAL, .15, .75), 2: (RED, .15, .8), 3: (WHITE, .2, .75), 4: (MUSTARD, .2, .8), 5: (CHARCOAL, .02, .6), 6: (LAMP, 1, .9), 7: (WOOD, .05, .35), 8: (RED, .12, .85), 9: (MUSTARD, .12, .85)}
for f in bm.faces:
    z = f.calc_center_median().z
    if f[layer] in (2, 3) and z < 0: f[layer] = 8
    elif f[layer] in (2, 3) and z < .10: f[layer] = 9
bpy.data.objects.remove(src)
for k, (c, glow, gloss) in look.items():
    b2 = bm.copy(); l2 = b2.faces.layers.int['kind']; bmesh.ops.delete(b2, geom=[f for f in b2.faces if f[l2] != k], context='FACES')
    if not b2.faces: continue
    me = bpy.data.meshes.new(str(k)); b2.to_mesh(me); ob = bpy.data.objects.new(str(k), me); bpy.context.collection.objects.link(ob); bpy.context.view_layer.objects.active = ob; ob.select_set(True)
    bpy.ops.object.shade_auto_smooth(angle=math.radians(38)); part(ob, c, glow, gloss)
save(sys.argv[1], pack(size=1.3, reach=.4))
