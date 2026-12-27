# Builds the trial page of the wide deep sea from web/index.html (run pack.py first): Deep Sea alone, with a button that changes between
# the wide map and the usual one. The game itself keeps the usual map while TUNING.WIDE_DEEP is false.
# Usage: python web/wide.py out.html
import sys, os
here = os.path.dirname(os.path.abspath(__file__))
s = open(here + '/index.html', encoding='utf-8').read()
def swap(a, b):
    global s
    assert s.count(a) == 1, (a[:70], s.count(a)); s = s.replace(a, b)
swap('    WIDE_DEEP: false,', '    WIDE_DEEP: true, ')
swap('>The Host</button>\n      <button class="btn" id="btnDeep"', ' style="display:none">The Host</button>\n      <button class="btn active-mode" id="btnMap" type="button" title="Change between the wide map and the usual one">Map: Wide</button>\n      <button class="btn" style="display:none" id="btnDeep"')
swap('id="btnTide" type="button"', 'id="btnTide" style="display:none" type="button"')
swap("NEXT = { reef: 'deep', deep: 'tide' }", 'NEXT = {}') # it ends here, with its times
swap("btnBackToReef.style.display = won && s.level !== 'reef' ? 'inline-flex' : 'none';", "btnBackToReef.style.display = 'none';")
swap("build: 'main, three places',", "build: s.places ? 'wide deep sea' : 'usual deep sea',")
swap("  restartGame(false, 'reef');\n  requestAnimationFrame(loop);", """  document.getElementById('btnMap').addEventListener('click', e => {
    wideDeep = !wideDeep; e.target.textContent = wideDeep ? 'Map: Wide' : 'Map: Usual'; sound.unlock(); restartGame(true, 'deep'); showToast(wideDeep ? 'The wide map' : 'The usual map');
  });
  restartGame(false, 'deep');
  requestAnimationFrame(loop);""")
import re
s, n = re.subn(r'<title>[^<]*</title>', '<title>Wide Deep Sea test</title>\n<meta name="claude:search" content="A trial map for the game Accretion: a small black hole swims through a dark deep sea, eats creatures of its own size, grows, and swallows a giant siphonophore at the far end. A button changes between the wide map and the usual one.">', s, count=1)
assert n == 1
open(sys.argv[1], 'w', encoding='utf-8', newline='\n').write(s); print(len(s))
