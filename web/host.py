# Builds The Host on its own, a page that ends after the first chapter (decision D-17), from web/index.html (run pack.py first).
# Usage: python web/host.py out.html [--chase]   --chase: with the new chase and the bent vein (TUNING.CHASE_KINDS), as in the test copy
import base64, json, os, re, sys
TITLE = 'The Host'      # the game's name everywhere on this page. Change it here and nowhere else
FULL_GAME = ''          # the full game's page. While this is empty the last card has no "See the full game"
HERE = os.path.dirname(os.path.abspath(__file__)); read = lambda f: open(HERE + '/' + f, encoding='utf-8').read()
named = lambda t: t.replace('/*TITLE*/', TITLE).replace('/*FULL_GAME*/', FULL_GAME)
s = read('index.html')
def swap(a, b):
    global s
    assert s.count(a) == 1, (a[:70], s.count(a)); s = s.replace(a, b)
if '--chase' not in sys.argv: swap('CHASE_KINDS: true,', 'CHASE_KINDS: false,')
swap("build: 'main, six places',", "build: 'the host alone',")
s, n = re.subn(r'<title>[^<]*</title>', '<title>' + TITLE + '</title>', s, count=1); assert n == 1
swap('Back to The Host', 'Back'); swap("name: 'The Host', boss:", 'name: ' + json.dumps(TITLE) + ', boss:')
swap('aria-label="Accretion Isometric Playfield"', 'aria-label="The playing field"'); s = re.sub(r'<meta name="claude:search"[^>]*>\n', '', s, count=1)
s, n = re.subn(r"  try \{ if \(window\.claude && window\.claude\.use\).*\n", '', s, count=1); assert n == 1 # no play is sent anywhere: this page is for strangers
swap('KEEP_PLACE = true,', 'KEEP_PLACE = false,') # there is only one place here
# the page: no other places to go to, a title page, and the words at the end
s, n = re.subn(r'    <span class="places".*?</span>\n(?=    <span class="timer-pill")', '', s, count=1, flags=re.S); assert n == 1
swap('</style>\n</head>', named(read('host-only/page.css')) + '</style>\n</head>')
swap('<div class="overlay" id="endOverlay"', named(read('host-only/page.html')) + '<div class="overlay" id="endOverlay"')
# the rules
swap('  // =========================================================================\n  // FROM ONE PLACE OUT TO THE NEXT', named(read('host-only/ending.js')) + '\n  // =========================================================================\n  // FROM ONE PLACE OUT TO THE NEXT')
swap('const TRAVEL_SECONDS = 4.6,', 'const TRAVEL_SECONDS = SOLO.PULL_BACK,')
swap("if (!gfx) return;\n    travel = { t: 0, from, to: state };", "stageEnd(state); if (!gfx) { beginOutro(); return; }\n    travel = { t: 0, from, to: state };")
swap("    showToast(LEVELS[state.level].name);\n  }", "    beginOutro();\n  }")
swap("out = mix(half * 1.5 + r * 1.4, d / K, e)", "near = half * 1.5 + r * 1.4, out = near * Math.pow(d / K / near, e)") # the place never leaves the picture on the way out
swap("const lean = Math.max(0, Math.min(.5, room / wide, 1 - .38 * canvasW / wide)) * (1 - smooth(.8, 1, t));", "const lean = Math.min(.5, room / Math.max(1, Math.abs(gap.x) * zoom), (canvasH * .5 - 150) / Math.max(1, Math.abs(gap.y) * zoom)) * smooth(0, .3, t);")
swap("s.boss = b === s.boss ? s.twin : s.boss; s.twin = null; s.eatenCount++;", "s.boss = b === s.boss ? s.twin : s.boss; s.twin = null; s.eatenCount++; lightSpots(s);")
swap("        s.status = 'won';\n", "        if (s.level === 'reef') { tearWall(s); break; }\n        s.status = 'won';\n")
swap("    if (travel) { stepTravel(dt); return; }", "    if (outro) { stepOutro(s, dt); return; }\n    if (intro) return;\n    if (travel) { stepTravel(dt); return; }")
swap("    stepSplit(s, dt);\n", "    stepSplit(s, dt); if (s.exit) stepExit(s);\n")
swap("level = state ? state.level : 'reef', travel_ = false) {", "level = 'reef', travel_ = false) { leaveEnd();")
swap("    let close = 0; for (const o of s.objects) if (fits(o)", "    if (s.exit) return { to: s.exit, name: 'The way out', more: 'Steer through the tear', color: '#8ff0ff' };\n    let close = 0; for (const o of s.objects) if (fits(o)")
swap("    if (ripe(s) || s.boss.state === 'vulnerable' && p.tier >= 4) {", "    if (!s.exit && (ripe(s) || s.boss.state === 'vulnerable' && p.tier >= 4)) {")
swap("    if (!to || to.to !== s.boss) {", "    if (!s.exit && (!to || to.to !== s.boss)) {")
swap("`Swallow the ${L.boss}!`", "s.exit ? 'Steer out through the tear' : `Swallow the ${L.boss}!`")
# the looks
swap("cam.position.set(v.cx, 0, v.cy).addScaledVector(dir, 2000);", "const off = 2000 + 2 * Math.hypot(v.cx - v.x, v.cy - v.y); cam.far = off * 2 + 1000; cam.updateProjectionMatrix(); cam.position.set(v.cx, 0, v.cy).addScaledVector(dir, off);") # on a tall screen the view leads far ahead of the hole
swap("      const drawLife = (s, v) => {\n", read('host-only/looks.js') + "      const drawLife = (s, v) => {\n        drawWayOut(s);\n")
swap("if (deep) { const o = s.objects.find(o => o.kind === 'reef'); if (o &&", "if (deep && !travel) { const o = s.objects.find(o => o.kind === 'reef'); if (o &&")
# The recordings of the two places it shows. The audio stays out of the repository, which is public (see sound/page.py)
M = HERE + '/sound/music/'
if os.path.exists(M + 'tracks.json'):
    T = {k: t for k, t in json.load(open(M + 'tracks.json')).items() if k in ('reef', 'deep') and all(os.path.exists(M + q['file']) for q in t['layers'])}; print('recordings:', ', '.join(T) or 'none')
    for t in T.values():
        for q in t['layers']: q['data'] = base64.b64encode(open(M + q.pop('file'), 'rb').read()).decode()
    swap('{/*TRACKS*/}', json.dumps(T, separators=(',', ':')))
open(sys.argv[1], 'w', encoding='utf-8', newline='\n').write(s); print(len(s))
