# Builds the page to listen to: the whole game with SOUND_MIX 'score' (run pack.py first). Usage: python web/sound/page.py out.html
import os, re, sys
s = open(os.path.dirname(os.path.abspath(__file__)) + '/../index.html', encoding='utf-8').read()
def swap(a, b):
    global s
    assert s.count(a) == 1, (a, s.count(a)); s = s.replace(a, b)
swap("SOUND_MIX: 'today',", "SOUND_MIX: 'score',")
swap("build: 'main, three places',", "build: 'new sound',")
s, n = re.subn(r'<title>[^<]*</title>', '<title>Accretion: new sound and music</title>', s, count=1); assert n == 1
open(sys.argv[1], 'w', encoding='utf-8', newline='\n').write(s); print(len(s))
