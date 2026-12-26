# Joins src/*.js, hud.css and art/ into one file that opens by itself: web/endgame/index.html. Needs numpy.
# Usage: python web/endgame/pack.py [output.html]
import base64, glob, json, os, struct, sys
import numpy as np
H = os.path.dirname(os.path.abspath(__file__)) + '/'
read = lambda f: open(f, encoding='utf-8').read()
b64 = lambda b: base64.b64encode(b).decode()
def model(f):
    b = open(f, 'rb').read(); n = struct.unpack('<I', b[12:16])[0]; j = json.loads(b[20:20 + n]); B = b[28 + n:]; out = []
    def acc(i):
        a = j['accessors'][i]; v = j['bufferViews'][a['bufferView']]; T = {5126: '<f4', 5123: '<u2', 5121: 'u1', 5125: '<u4'}[a['componentType']]; c = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[a['type']]
        q = np.frombuffer(B, T, a['count'] * c, v.get('byteOffset', 0) + a.get('byteOffset', 0)).reshape(-1, c).astype(float)
        return q / np.iinfo(T).max if a.get('normalized') else q
    for d in j['nodes']:
        if 'mesh' not in d: continue
        for p in j['meshes'][d['mesh']]['primitives']:
            A = p['attributes']; P = acc(A['POSITION']); N = acc(A['NORMAL']); C = acc(A['COLOR_0']); m = float(np.abs(P).max()); assert len(P) < 65536, f
            C = C if C.shape[1] == 4 else np.c_[C, np.zeros(len(C))]
            C[:, :3] = np.where(C[:, :3] <= .0031308, C[:, :3] * 12.92, 1.055 * np.clip(C[:, :3], 0, 1) ** (1 / 2.4) - .055) # Blender paints in linear light, the page in screen colours
            out.append(dict(m=round(m, 5), at=[round(x, 4) for x in d.get('translation', [0, 0, 0])], p=b64(np.round(P / m * 32767).astype('<i2').tobytes()), n=b64(np.round(np.c_[N, np.zeros(len(N))] * 127).astype('i1').tobytes()), k=b64(np.round(np.clip(C, 0, 1) * 255).astype('u1').tobytes()), i=b64(acc(p['indices']).astype('<u2').tobytes())))
    return out
name = lambda f: os.path.splitext(os.path.basename(f))[0]
art = dict(pictures={name(f): 'data:image/jpeg;base64,' + b64(open(f, 'rb').read()) for f in sorted(glob.glob(H + 'art/*.jpg'))}, models={name(f): model(f) for f in sorted(glob.glob(H + 'art/models/*.glb'))})
page = read(H + 'page.html').replace('/*CSS*/', read(H + 'hud.css')).replace('/*ART*/', 'window.EG_ART=' + json.dumps(art, separators=(',', ':')) + ';')
page = page.replace('/*PARTS*/', '\n'.join(f'<script>\n// ===== {os.path.basename(f)}\n{read(f)}</script>' for f in sorted(glob.glob(H + 'src/*.js'))))
out = sys.argv[1] if len(sys.argv) > 1 else H + 'index.html'
open(out, 'w', encoding='utf-8', newline='\n').write(page); print(out, round(len(page) / 1e6, 2), 'MB')
