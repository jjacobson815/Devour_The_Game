# Builds every endgame model in Blender (pip install bpy; no window needed) and a preview picture.
# Usage: python web/endgame/tools/make_models.py [preview.png]
# Vertex colour: rgb = paint, alpha = how much it glows by itself. All models fit a sphere of radius 1 round the origin, Y up in the .glb.
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, noise
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'art', 'models')
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
mix = lambda a, b, t: tuple(x + (y - x) * t for x, y in zip(a, b))
soft = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(max(0, min(1, (x - a) / (b - a))))
fbm = lambda p, k=4: sum(noise.noise(p * 2 ** i) / 2 ** i for i in range(k))
def finish(bm, name, paint, smooth=True):
    me = bpy.data.meshes.new(name); bmesh.ops.triangulate(bm, faces=bm.faces); bm.normal_update(); bm.to_mesh(me); bm.free(); me.validate()
    a = me.color_attributes.new('Col', 'FLOAT_COLOR', 'CORNER')
    for f in me.polygons:
        f.use_smooth = smooth if isinstance(smooth, bool) else smooth(f)
        for l in f.loop_indices: a.data[l].color = paint(me.vertices[me.loops[l].vertex_index].co, f)
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob); me.materials.append(MAT); return ob
MAT = bpy.data.materials.new('paint'); MAT.use_nodes = True
nt = MAT.node_tree; b = nt.nodes['Principled BSDF']; c = nt.nodes.new('ShaderNodeVertexColor'); c.layer_name = 'Col'
nt.links.new(c.outputs[0], b.inputs['Base Color']); nt.links.new(c.outputs[0], b.inputs['Emission Color']); nt.links.new(c.outputs[1], b.inputs['Emission Strength']); b.inputs['Roughness'].default_value = .7
def ball(sub=4, r=1):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r); return bm

def ocean_world(): # the whole Deep Sea level as one marble: cracked ice over dark water, vents glowing up through the cracks
    bm = ball(6)
    def crack(p): d = noise.voronoi(p * 2.3 + Vector((noise.noise(p * 3), noise.noise(p * 3 + Vector((7, 0, 0))), 0)) * .35)[0]; return d[1] - d[0]
    def ice(p): return soft(.02, .10, crack(p)) * soft(-.28, .0, fbm(p * 1.3 + Vector((3, 1, 4))) + abs(p.z) * .35)
    for v in bm.verts: n = v.co.normalized(); v.co = n * (.955 + .035 * ice(n) + .008 * fbm(n * 5) * ice(n))
    def paint(p, f):
        n = p.normalized(); i = ice(n); hot = (1 - soft(.0, .07, crack(n))) * soft(-.05, .3, fbm(n * 1.7))
        c = mix((.012, .07, .16), (.55, .78, .86), i); c = mix(c, (.10, .95, .78), hot * .9); return (*c, .9 * hot)
    return [finish(bm, 'ocean_world', paint)]

def broken_planet(n=13): # a rocky planet already cut into pieces that fit together; the game pushes them apart along their own centres
    random.seed(5); seeds = []
    while len(seeds) < n:
        p = Vector([random.uniform(-1, 1) for _ in range(3)])
        if .25 < p.length < .9 and all((p - q).length > .48 for q in seeds): seeds.append(p)
    obs = []
    for i, s in enumerate(seeds):
        bm = ball(4)
        for v in bm.verts: d = v.co.normalized(); v.co = d * (.97 + .05 * fbm(d * 2.2) )
        for j, t in enumerate(seeds):
            if i == j: continue
            g = bm.verts[:] + bm.edges[:] + bm.faces[:]
            r = bmesh.ops.bisect_plane(bm, geom=g, plane_co=(s + t) / 2, plane_no=(t - s).normalized(), clear_outer=True)
            e = [x for x in r['geom_cut'] if isinstance(x, bmesh.types.BMEdge)]
            if e: bmesh.ops.contextual_create(bm, geom=e)
        inner = [f for f in bm.faces if f.calc_center_median().length < .84 or abs(f.normal.dot(f.calc_center_median().normalized())) < .5]
        bmesh.ops.triangulate(bm, faces=inner); inner = [f for f in bm.faces if abs(f.normal.dot(f.calc_center_median().normalized())) < .6]
        for _ in range(2): bmesh.ops.subdivide_edges(bm, edges=list({e for f in inner if f.is_valid for e in f.edges}), cuts=1, use_grid_fill=False); inner = [f for f in bm.faces if abs(f.normal.dot(f.calc_center_median().normalized())) < .6]
        cen = Vector((0, 0, 0)); [cen.__iadd__(v.co) for v in bm.verts]; cen /= len(bm.verts)
        for v in bm.verts: v.co -= cen
        def paint(p, f, cen=cen):
            w = p + cen; r = w.length; flat = abs(f.normal.dot(w.normalized())) if r > .01 else 0
            if r > .9 and flat > .6:
                h = fbm(w * 2.2); c = mix((.16, .10, .09), (.62, .40, .27), soft(-.4, .5, h)); return (*mix(c, (.75, .68, .60), soft(.35, .6, h)), 0)
            t = 1 - soft(.35, .98, r); return (*mix((.75, .10, .02), (1, .78, .30), t), .25 + .75 * t)
        ob = finish(bm, f'piece_{i:02d}', paint, smooth=False); ob.location = cen; obs.append(ob)
    return obs

def comet(): # a dirty lump of ice, long axis along the way it flies (+X)
    bm = ball(4)
    def dent(d): return fbm(d * 1.6 + Vector((9, 2, 5)), 5)
    for v in bm.verts: d = v.co.normalized(); r = .60 + .13 * dent(d) - .09 * (1 - soft(.05, .4, noise.voronoi(d * 2.6)[0][0])); v.co = Vector((d.x * r * 1.5, d.y * r * (.86 + .18 * d.x), d.z * r * (.9 + .16 * d.x)))
    def paint(p, f): h = dent(p.normalized() ); ice = soft(-.05, .35, h + noise.noise(p * 7) * .25); return (*mix((.10, .10, .13), (.80, .93, 1), ice), .12 * ice)
    return [finish(bm, 'comet', paint, smooth=False)]

def ring_world(): # somebody lived here: a habitat ring that goes round a star, a few segments torn loose
    random.seed(11); obs = []; bm = bmesh.new(); lay = bm.faces.layers.int.new('part'); N = 40; gone = {6, 7, 8, 23}; loose = {5, 9, 22, 24}
    from mathutils import Matrix
    def box(m, sx, sy, sz, part):
        r = bmesh.ops.create_cube(bm, size=1, matrix=m @ Matrix.Diagonal((sx, sy, sz, 1)))
        for f in {f for v in r['verts'] for f in v.link_faces}: f[lay] = part
    for i in range(N):
        if i in gone: continue
        a = i / N * math.tau; m = Matrix.Rotation(a, 4, 'Z') @ Matrix.Translation((.9, 0, 0))
        if i in loose: m = m @ Matrix.Translation((.05, random.uniform(-.03, .03), random.uniform(-.09, .09))) @ Matrix.Rotation(random.uniform(-.5, .5), 4, 'Y') @ Matrix.Rotation(random.uniform(-.3, .3), 4, 'X')
        box(m, .035, .134, .17, 0)                                             # deck
        box(m @ Matrix.Translation((-.024, 0, 0)), .012, .118, .13, 1)          # land and lights on the side that faces the star
        for z in (-.092, .092): box(m @ Matrix.Translation((-.03, 0, z)), .07, .134, .014, 2) # walls
        if i % 5 == 0: box(m @ Matrix.Translation((.05, 0, 0)), .07, .04, .24, 2); box(m @ Matrix.Translation((.075, 0, 0)), .02, .02, .30, 3)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    me_ids = [f[lay] for f in bm.faces]
    def paint(p, f):
        k = me_ids[f.index]
        if k == 1: g = noise.noise(p * 14); return (*(mix((.05, .30, .24), (.10, .45, .55), soft(-.2, .3, g))), .55) if noise.noise(p * 40) < .25 else (1, .85, .5, 1)
        return {0: (.34, .33, .38, 0), 2: (.52, .47, .46, 0), 3: (1, .45, .18, 1)}[k]
    return [finish(bm, 'ring_world', paint, smooth=False)]

def giant_rings(): # only the rings; the planet itself is a sphere wearing planet-gas-giant.jpg at 0.5 radius
    bm = bmesh.new(); A = 96; rs = [.62 + .38 * i / 18 for i in range(19)]; V = [[bm.verts.new((math.cos(a / A * math.tau) * r, math.sin(a / A * math.tau) * r, 0)) for a in range(A)] for r in rs]
    for i in range(18):
        r = rs[i]
        if .80 < r < .845: continue
        for a in range(A): bm.faces.new((V[i][a], V[i + 1][a], V[i + 1][(a + 1) % A], V[i][(a + 1) % A]))
    def paint(p, f): r = f.center.length; n = noise.noise(Vector((r * 31, 0, 0))); return (*mix((.42, .33, .36), (.93, .82, .70), soft(-.4, .5, n)), .10)
    return [finish(bm, 'giant_rings', paint)]

ALL = [ocean_world, broken_planet, comet, ring_world, giant_rings]; made = []
for k, make in enumerate(ALL):
    obs = make(); bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, make.__name__ + '.glb'), use_selection=True, export_vertex_color='ACTIVE', export_all_vertex_colors=False, export_materials='NONE', export_texcoords=False, export_animations=False)
    print(make.__name__, len(obs), 'objects', sum(len(o.data.polygons) for o in obs), 'triangles'); made.append(obs)
if len(sys.argv) > 1:
    for k, obs in enumerate(made):
        for o in obs:
            if made[k] is obs and len(obs) > 1: o.location *= 1.22
            o.location.x += (k - 2) * 2.35
    s = bpy.context.scene; s.render.engine = 'CYCLES'; s.cycles.samples = 24; s.cycles.use_denoising = False; s.render.resolution_x, s.render.resolution_y = 1500, 420; s.view_settings.view_transform = 'Standard'
    cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); cam.data.type = 'ORTHO'; cam.data.ortho_scale = 12; cam.location = (0, -10, 6); cam.rotation_euler = (math.radians(59), 0, 0); s.collection.objects.link(cam); s.camera = cam
    sun = bpy.data.objects.new('s', bpy.data.lights.new('s', 'SUN')); sun.data.energy = 3.2; sun.rotation_euler = (math.radians(50), math.radians(-35), 0); s.collection.objects.link(sun)
    s.world = bpy.data.worlds.new('w'); s.world.color = (.012, .012, .03); s.render.filepath = os.path.abspath(sys.argv[1]); bpy.ops.render.render(write_still=True)
