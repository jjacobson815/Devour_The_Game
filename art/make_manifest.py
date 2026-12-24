"""python art/make_manifest.py  Rewrites art/MANIFEST.md from the built files."""
import importlib, json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); ROOT = os.path.dirname(HERE)
import manifest_data as D
tri = os.path.join(HERE, 'triangles.json'); tri = json.load(open(tri)) if os.path.exists(tri) else {}
rows = []
for a in D.AREAS:
    if not os.path.exists(os.path.join(HERE, f'area{a}.py')): continue
    for name, (kind, fn, _) in importlib.import_module(f'area{a}').ASSETS.items():
        ident = next((f'`{n}` {i}' for k, (n, i) in D.IDS.get(a, {}).items() if name == k or name.startswith(k + '_') and len(name) == len(k) + 2), 'scenery')
        done = os.path.exists(os.path.join(ROOT, 'Game', 'assets', f'tier{a}', 'models', name + '.glb'))
        rows.append((name, a, ident, tri.get(f'tier{a}/{name}', '-'), 'Blender', f'`art/area{a}.py` {fn.__name__}()', 'in game' if done else 'to build'))
for a, scene, why in D.TARGETS:
    rows.append((f'area{a}_targets/target.png', a, 'style target', '-', 'Flow (Nano Banana 3)', f'"{scene}." + shared style text below', 'chosen: ' + why))
rows += [(n, a, i, '-', s, p, st) for n, a, i, s, p, st in D.PICTURES]
done = sum(r[6] != 'to build' for r in rows)
with open(os.path.join(HERE, 'MANIFEST.md'), 'w', encoding='utf-8', newline='\n') as f:
    f.write(f'# Art manifest\n\n{done} of {len(rows)} listed assets done. Written by `art/make_manifest.py`; edit `art/manifest_data.py`, not this file.\n\n')
    f.write('Models: `blender --background --factory-startup --python art/build_assets.py`. "Blender" rows are shapes written in code, with no generated content. "Flow" rows were made with Google\'s image model and belong in the Steam AI disclosure.\n\n')
    if D.NEXT_STEP: f.write(f'**Next step:** {D.NEXT_STEP}\n\n')
    f.write('| Name | Area | Id | Triangles | Source | Prompt or script | Status |\n|---|---|---|---|---|---|---|\n')
    for r in rows: f.write('| ' + ' | '.join(str(c) for c in r) + ' |\n')
    f.write(f'\nShared style text for the targets: {D.STYLE}\n')
print(done, 'of', len(rows))
