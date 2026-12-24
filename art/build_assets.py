"""Rebuilds every Accretion model. Same seeds, same shapes, every run.

  blender --background --factory-startup --python art/build_assets.py -- [area ...] [--only name] [--sheet DIR]

--sheet also renders each model alone from the game's camera angle (-58 degrees) for review.
"""
import importlib, json, math, os, sys, time
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import meshlib
ROOT = os.path.dirname(HERE)
LIMIT = dict(food=300, normal=1200, hazard=3000, landmark=6000, prop=1200, boss=25000)


def to_blender(v):
    return np.stack([v[:, 0], -v[:, 2], v[:, 1]], 1)


def occlusion(v, n, tree, reach, rays=20):
    k = np.arange(rays) + 0.5
    ph = np.arccos(1 - k / rays); th = math.pi * (1 + 5 ** 0.5) * k
    dirs = np.stack([np.cos(th) * np.sin(ph), np.sin(th) * np.sin(ph), np.cos(ph)], 1)
    out = np.zeros(len(v))
    for i in range(len(v)):
        z = Vector(n[i]); q = Vector((0, 0, 1)).rotation_difference(z); o = Vector(v[i]) + z * reach * 0.02
        hit = 0
        for d in dirs:
            if tree.ray_cast(o, q @ Vector(d), reach)[0] is not None: hit += 1
        out[i] = 1 - hit / rays
    return out


def make_object(name, m, tree_parts, smooth, ao):
    v = to_blender(m.v)
    me = bpy.data.meshes.new(name); me.from_pydata(v.tolist(), [], m.f); me.validate(); me.update()
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    n = np.array([p.normal for p in me.vertices])
    size = float(np.ptp(v, axis=0).max())
    shade = 0.38 + 0.62 * occlusion(v, n, tree_parts, size * 0.35) ** 1.2 if ao else np.ones(len(v))
    col = np.clip(m.col * (shade * (1 - m.glow) + m.glow)[:, None], 0, 1)
    a = me.color_attributes.new('Color', 'FLOAT_COLOR', 'POINT')
    # The exporter treats this attribute as linear and writes it unchanged; the shader decodes sRGB itself.
    a.data.foreach_set('color', np.concatenate([col, np.clip(m.glow, 0, 1)[:, None]], 1).astype(np.float32).ravel())
    me.color_attributes.active_color = a; me.color_attributes.render_color_index = 0
    loops = np.array([l.vertex_index for l in me.loops])
    for lname, x, y in (('UVMap', m.gloss, m.clear), ('UV2', m.sway * 0.5 + 0.5, m.phase)):
        uv = me.uv_layers.new(name=lname)
        uv.data.foreach_set('uv', np.stack([np.clip(x, 0, 1)[loops], 1 - np.clip(y, 0, 1)[loops]], 1).astype(np.float32).ravel())
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(smooth))
    return ob


def build(area, name, kind, parts, smooth=38, base=False, ao=True):
    """parts: M or {part_name: (M, pivot)}. Normalises so the longest side is 1."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    single = isinstance(parts, meshlib.M)
    if single: parts = {name: (parts, (0, 0, 0))}
    allv = np.concatenate([p.v for p, _ in parts.values()])
    lo, hi = allv.min(0), allv.max(0); k = 1.0 / (hi - lo).max(); c = (lo + hi) / 2
    if base: c[1] = lo[1]
    if not single: c = np.zeros(3)
    whole = meshlib.M()
    for p, _ in parts.values(): p.v = (p.v - c) * k; whole.add(p)
    tris = whole.tris()
    if tris > LIMIT[kind]: raise SystemExit(f'{name}: {tris} triangles, limit {LIMIT[kind]}')
    tree = BVHTree.FromPolygons([Vector(q) for q in to_blender(whole.v)], whole.f)
    for pn, (p, piv) in parts.items():
        ob = make_object(pn, p, tree, smooth, ao)
        if not single:
            pv = to_blender(np.array([piv], float) * k)[0]
            ob.data.transform(__import__('mathutils').Matrix.Translation(-Vector(pv))); ob.location = Vector(pv)
    out = os.path.join(ROOT, 'Game', 'assets', f'tier{area}', 'models'); os.makedirs(out, exist_ok=True)
    path = os.path.join(out, name + '.glb')
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', export_yup=True, export_apply=False, export_materials='NONE',
                              export_vertex_color='ACTIVE', export_all_vertex_colors=False, export_texcoords=True, export_normals=True, export_animations=False)
    return tris


def render_sheet(name, directory):
    """Neutral review render from the game's camera angle, emission from the vertex data."""
    sc = bpy.context.scene
    mat = bpy.data.materials.new('r'); mat.use_nodes = True; nt = mat.node_tree
    bs = nt.nodes['Principled BSDF']; at = nt.nodes.new('ShaderNodeVertexColor'); at.layer_name = 'Color'
    g = nt.nodes.new('ShaderNodeGamma'); g.inputs[1].default_value = 2.2
    nt.links.new(at.outputs[0], g.inputs[0]); nt.links.new(g.outputs[0], bs.inputs['Base Color']); nt.links.new(g.outputs[0], bs.inputs['Emission Color'])
    ml = nt.nodes.new('ShaderNodeMath'); ml.operation = 'MULTIPLY'; ml.inputs[1].default_value = 2.0
    nt.links.new(at.outputs[1], ml.inputs[0]); nt.links.new(ml.outputs[0], bs.inputs['Emission Strength']); bs.inputs['Roughness'].default_value = 0.45
    zmid = []
    for ob in sc.objects:
        ob.data.materials.clear(); ob.data.materials.append(mat); zmid += [(ob.matrix_world @ v.co).z for v in ob.data.vertices]
    mid = (min(zmid) + max(zmid)) / 2
    cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 1.3
    a = math.radians(58); cam.location = (0, -5 * math.cos(a), mid + 5 * math.sin(a)); cam.rotation_euler = (math.pi / 2 - a, 0, 0)
    sun = bpy.data.objects.new('s', bpy.data.lights.new('s', 'SUN')); sc.collection.objects.link(sun); sun.data.energy = 3.2; sun.rotation_euler = (0.7, -0.6, 0.3)
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (0.05, 0.07, 0.12, 1); w.node_tree.nodes['Background'].inputs[1].default_value = 1.0
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 12; sc.cycles.use_denoising = False; sc.cycles.device = 'CPU'
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x = sc.render.resolution_y = 300; sc.render.filepath = os.path.join(directory, name + '.png'); bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    only = argv[argv.index('--only') + 1].split(',') if '--only' in argv else None
    sheet = os.path.abspath(argv[argv.index('--sheet') + 1]) if '--sheet' in argv else None
    areas = [int(a) for a in argv if a.isdigit() and len(a) == 1] or [1, 2, 3, 4, 5]
    stats = os.path.join(HERE, 'triangles.json')
    counts = json.load(open(stats)) if os.path.exists(stats) else {}
    for area in areas:
        mod = importlib.import_module(f'area{area}')
        for name, (kind, fn, opts) in mod.ASSETS.items():
            if only and not any(name.startswith(o) for o in only): continue
            t = time.time(); tris = build(area, name, kind, fn(), **opts); counts[f'tier{area}/{name}'] = tris
            if sheet: os.makedirs(sheet, exist_ok=True); render_sheet(name, sheet)
            print(f'BUILT tier{area}/{name} kind={kind} tris={tris} {time.time() - t:.1f}s', flush=True)
    json.dump(dict(sorted(counts.items())), open(stats, 'w'), indent=1)


try:
    main()
except SystemExit as e:
    print('BUILD FAILED', e, flush=True); os._exit(1)
except Exception:
    import traceback; traceback.print_exc(); print('BUILD FAILED', flush=True); os._exit(1)
