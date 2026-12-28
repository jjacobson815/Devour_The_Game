# Builds the trial page of the wide maps from web/index.html (run pack.py first): the whole game with The Host and The Last Tide on wide maps
# as well, and a button that changes between the wide maps and the usual ones. Usage: python web/wide.py out.html
import os, re, sys
s = open(os.path.dirname(os.path.abspath(__file__)) + '/index.html', encoding='utf-8').read()
def swap(a, b):
    global s
    assert s.count(a) == 1, (a[:70], s.count(a)); s = s.replace(a, b)
swap('WIDE_HOST: false,', 'WIDE_HOST: true, ')
swap('WIDE_TIDE: false,', 'WIDE_TIDE: true, ')
swap('    <button class="btn" id="btnMouse"', '    <button class="btn" id="btnMap" type="button" title="Change between the wide maps and the usual ones">Map: Wide</button>\n    <button class="btn" id="btnMouse"')
swap("build: 'main, three places',", "build: s.places ? 'wide maps' : 'usual maps',")
swap("  // Boot\n", """  document.getElementById('btnMap').addEventListener('click', e => {
    wideHost = wideTide = wideDeep = !wideDeep; e.target.textContent = wideDeep ? 'Map: Wide' : 'Map: Usual'; sound.unlock(); travel = null; restartGame(true); showToast(wideDeep ? 'The wide maps' : 'The usual maps');
  });

  // Boot
""")
s, n = re.subn(r'<title>[^<]*</title>', '<title>Accretion: wide maps test</title>', s, count=1); assert n == 1
open(sys.argv[1], 'w', encoding='utf-8', newline='\n').write(s); print(len(s))
