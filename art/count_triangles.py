"""python art/count_triangles.py [area ...]  Lists triangles against limits without starting Blender."""
import importlib, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from meshlib import M
LIMIT = dict(food=300, normal=1200, hazard=3000, landmark=6000, prop=1200, boss=25000)
bad = 0
for a in sys.argv[1:] or '12345':
    for name, (kind, fn, _) in importlib.import_module(f'area{a}').ASSETS.items():
        p = fn(); t = p.tris() if isinstance(p, M) else sum(q.tris() for q, _ in p.values())
        over = t > LIMIT[kind]; bad += over
        print(f"{'OVER' if over else 'ok  '} {a} {name:28} {kind:9} {t}")
sys.exit(bad > 0)
