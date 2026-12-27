# The Last Tide's artificial moon: a plated ball, and the ring and an arm from the unused Orbital Grid model orbital_core_reactor, recoloured. The game sets six arms round the ball.
# Usage: git show origin/art/phase-3-orbital-grid:Game/assets/tier3/models/orbital_core_reactor.glb > ring.glb && python moon.py ring.glb moon.json
import sys, os; RING, TO = sys.argv[1:3]
exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'parts.py')).read().split('# --- HULLS')[0])

# The ball: a football's plates with a gap between them
bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3, radius=1); ob = bpy.context.object; bm = bmesh.new(); bm.from_mesh(ob.data)
ball12 = bmesh.new(); plate = bmesh.ops.create_icosphere(ball12, subdivisions=1, radius=1)['verts']; mid = [v.co.normalized() for v in plate]
which = {f: max(range(len(mid)), key=lambda i: f.calc_center_median().dot(mid[i])) for f in bm.faces}; groups = [[f for f in bm.faces if which[f] == i] for i in range(len(mid))]
for g in groups:
    if g: bmesh.ops.inset_region(bm, faces=g, thickness=.035, depth=.03, use_even_offset=True)
bm.to_mesh(ob.data); bm.free(); add(ob, '#efe8f0', .22, .7, 30)
ball(0, 0, 0, 1.012, LAMP, 24, .9, .6) # light between the plates
for d in ((.5, -.62, .6), (-.35, -.8, -.2), (.75, .1, -.4), (-.7, .3, .6), (.1, .9, .3)): # landing pits
    d = Vector(d).normalized(); r = d.to_track_quat('Z', 'Y').to_euler(); p = d * 1.03; torus(*p, .17, .035, STEEL, 16, 6, .1, .7, tuple(r)); rod(*(d * 1.0), .15, .06, CHARCOAL, 14, 0, .05, .4, tuple(r))
done('moonball', reach=.25)

# Its ring and one of its six arms, from the Orbital Grid model, sorted into the kit's colours
def take(names, name):
    bpy.ops.import_scene.gltf(filepath=RING); sort = {}
    for o in [o for o in bpy.data.objects if o.name in names]:
        me = o.data; col = me.color_attributes[0].data
        for p in me.polygons:
            r, g, b = (sum(col[l].color[i] for l in p.loop_indices) / len(p.loop_indices) for i in range(3)); c = (LAMP, .95) if b > r * 1.35 and b > .4 else (RED, .9) if r > g * 2.2 and r > .35 else (CHARCOAL, .03) if max(r, g, b) < .3 else ('#e9a94f', .15) if r > b * 1.6 else (CREAM, .22)
            sort.setdefault(c, []).append([tuple(o.matrix_world @ me.vertices[v].co / .2) for v in p.vertices])
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    for (c, glow), faces in sort.items(): V = [v for f in faces for v in f]; n = iter(range(len(V))); mesh(V, [tuple(next(n) for _ in f) for f in faces], c, glow, .6, 40)
    done(name, reach=.25)
take(['gimbal_2'], 'moonring'); take(['seg_0'], 'moonarm'); json.dump(OUT, open(TO, 'w'), separators=(',', ':'))
