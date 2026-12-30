# Builds the page inside the Android app: a finished page (wide.py, then sound/page.py) with three.js written into it, so that it needs no internet.
# Usage: python web/android/page.py out.html in.html three.min.js [phone]   phone: it says itself that it is an app (THE APP in src.html). The Windows program says so from outside
#    three.min.js: node_modules/three/build/three.min.js of three@0.128.0
import hashlib, re, sys
out, page, lib = sys.argv[1:4]
THREE = '9274bbcec8d96168626c732b5d31c775aa8cfb7eaa0599bec0c175908a2c1ce2' # three@0.128.0 (r128), the same release that the page loads by itself
b = open(lib, 'rb').read(); assert hashlib.sha256(b).hexdigest() == THREE, 'not the three.min.js of three@0.128.0'
s = open(page, encoding='utf-8').read(); js = b.decode('utf-8'); assert '</script' not in js
tag = '<script src="https://cdnjs.cloudflare.com/ajax/libs/three.js/r128/three.min.js"></script>'
assert s.count(tag) == 1, 'not the finished page: three.js is not loaded where it should be'
for part in ('id="glCanvas"', '  // Boot\n', '  requestAnimationFrame(loop);\n})();'): assert s.count(part) == 1, 'not the whole game, this is missing: ' + part
s = s.replace(tag, '<script>' + js + '</script>')
assert not re.search(r'<(?:script|link|img|audio|iframe)[^>]+(?:src|href)="(?:https?:)?//', s), 'the page still loads something from the internet'
if sys.argv[4:] == ['phone']: s = s.replace('<head>', '<head>\n<script>window.accretionApp = {};</script>', 1); assert 'window.accretionApp = {};</script>' in s
open(out, 'w', encoding='utf-8', newline='\n').write(s); print(len(s))
