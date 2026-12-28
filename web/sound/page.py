# Puts the recorded music into a page, which is then ready to be played (run pack.py first). Usage: python web/sound/page.py out.html [in.html]
# Without in.html it is the main game. With the page made by web/wide.py it is the test copy, with the wide maps and the Map button.
import base64, json, os, re, sys
FROM = sys.argv[2] if len(sys.argv) > 2 else os.path.dirname(os.path.abspath(__file__)) + '/../index.html'
s = open(FROM, encoding='utf-8').read()
def swap(a, b):
    global s
    assert s.count(a) == 1, (a, s.count(a)); s = s.replace(a, b)
if len(sys.argv) > 2: swap("build: s.places ? 'wide maps' : 'usual maps',", "build: s.places ? 'test copy, wide maps' : 'test copy, usual maps',")
# The recordings: sound/music/tracks.json is { place: { layers: [{ file, from, vol }], loop, scale } }, cut with loop.py. The audio itself stays
# out of the repository, which is public; without its file a place plays its written tune.
M = os.path.dirname(os.path.abspath(__file__)) + '/music/'
if os.path.exists(M + 'tracks.json'):
    T = json.load(open(M + 'tracks.json'))
    T = {k: t for k, t in T.items() if all(os.path.exists(M + q['file']) for q in t['layers'])}; print('recordings:', ', '.join(T) or 'none')
    for t in T.values():
        for q in t['layers']: q['data'] = base64.b64encode(open(M + q.pop('file'), 'rb').read()).decode()
    swap('{/*TRACKS*/}', json.dumps(T, separators=(',', ':')))
if len(sys.argv) > 2: s, n = re.subn(r'<title>[^<]*</title>', '<title>Accretion: test copy</title>', s, count=1); assert n == 1
open(sys.argv[1], 'w', encoding='utf-8', newline='\n').write(s); print(len(s))
