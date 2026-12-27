// Builds web/playable/10-boat-trial.html: one boat made in several ways, side by side in the game, stranding and floating again by itself (think tank decision D-11, points 4 and 12).
// boat_code.js: made in the game's code. boat_blender.py: made by script in Blender. boat_kenney.py: a free Kenney model put through Blender, if its file is there.
// Usage: node web/last-tide-level/build.cjs && node web/boat-trial/build.cjs
const fs = require('fs'), path = require('path'), at = (...p) => path.join(__dirname, ...p), read = f => fs.readFileSync(f, 'utf8');
let html = read(at('..', 'playable', '09-last-tide.html'));
const swap = (a, b) => { const n = html.split(a).length - 1; if (n !== 1) throw new Error(`Found ${n} times, update build.cjs: ${a.slice(0, 70)}`); html = html.split(a).join(b); };
const kenney = fs.existsSync(at('boat_kenney.json')), kinds = kenney ? ['boatB', 'boatA', 'boatC'] : ['boatC', 'boatA'], load = f => { const m = JSON.parse(read(at(f))); delete m.tris; return JSON.stringify(m); };
swap("if (level === 'tide') return buildTide(timerEnabled);", "if (level === 'tide') return boatTrial(buildTide(timerEnabled));");
swap('  function buildLevel(level, timerEnabled) {\n', `  const TRIAL = { kinds: ${JSON.stringify(kinds)}, zoom: .88, sea: [-215, -90], bar: [12, -90], secs: 14 };
  function boatTrial(s) {
    const rest = s.objects.filter(o => o.scenery || o.wall !== undefined), boat = s.objects.find(o => o.kind === 'boat'); TIDE.DRIFT = 0; TIDE.TILT = .72; s.schools = null; s.boss.state = 'eaten'; s.boss.x = s.boss.y = 5e4;
    s.objects = [...TRIAL.kinds.map((kind, i) => ({ ...boat, ...onCoast(108, -90 + (i - (TRIAL.kinds.length - 1) / 2) * 92), id: i, kind, trial: 'ABC'[i], phase: Math.PI / 4 + .22 })), ...rest]; s.tide.said = 4;
    Object.assign(s.player, onCoast(...TRIAL.sea), { tier: 2, mass: 90, radius: 37, targetRadius: 37 }); Object.assign(s.camera, onCoast(62, -90)); s.steps = [0, 80, 1e6, 2e6, 3e6]; return s;
  }
  function stepTrial(s) { // the hole goes to the sandbar and back, over and over
    const t = s.timeElapsed % TRIAL.secs, k = soft01((t - 2.5) / 2.2) - soft01((t - 9.5) / 2.2), q = onCoast(TRIAL.sea[0] + (TRIAL.bar[0] - TRIAL.sea[0]) * k, -90); Object.assign(s.player, q, { vx: 0, vy: 0 }); input.targetWorld = null; stick.to = null; input.keyDir = null;
    Object.assign(s.camera, onCoast(TRIAL.zoom > 1.2 ? 100 : 62, -90)); s.camera.zoom += (TRIAL.zoom - s.camera.zoom) * .08;
  }
  function buildLevel(level, timerEnabled) {
`);
swap("    if (s.level === 'tide') stepTide(s, dt); else", "    if (s.level === 'tide') { stepTrial(s); stepTide(s, dt); } else");
swap("if (s.level === 'tide') {", "if (s.level === 'tide') {"); // (still one place)
// the boats' own models, and a stranded boat that lies over away from the viewer, so that its underside shows
swap("        // The creature this all is inside of:", read(at('boat_code.js')) + "        // The creature this all is inside of:");
html = html.replace('const ART={', () => `const ART={"boatC":${load('boat_blender.json')},${kenney ? `"boatB":${load('boat_kenney.json')},` : ''}`);
swap("boat: [['boat', .95]],", "boat: [['boat', .95]], boatA: [['boatA', 1]], boatB: [['boatB', 1]], boatC: [['boatC', 1]],");
swap("a = o.phase; return [Math.sin(a), Math.cos(a), k];", "a = o.phase; return [-Math.sin(a), -Math.cos(a), k];");
// only letters over the boats, and two buttons
swap("for (const draw of [drawSurge, drawTideSign,", `for (const draw of [(s, c) => { c.textAlign = 'center'; c.font = '800 26px sans-serif'; c.lineWidth = 6; c.strokeStyle = 'rgba(8,16,28,.85)'; c.fillStyle = '#fff'; for (const o of s.objects) if (o.trial) { const q = project(o.x, o.y, 0); const y = q.y - 74 * viewZoom() - 8; c.strokeText(o.trial, q.x, y); c.fillText(o.trial, q.x, y); } return true; }, drawSurge, drawTideSign,`);
swap('</style>\n</head>', `  .hud-top, .hint-pill, #toast { display: none !important; } #trial { position: fixed; left: 0; right: 0; bottom: max(18px, env(safe-area-inset-bottom)); display: flex; gap: 10px; justify-content: center; z-index: 20; }
  #trial button { font: 700 15px sans-serif; padding: 12px 18px; border-radius: 12px; border: 1px solid #8fd0ff66; background: #0c1c2ce6; color: #eaf6ff; } #trial button[aria-pressed=true] { background: #8fd0ff; color: #0c1c2c; }
</style>\n</head>`);
swap("restartGame(false, 'tide');\n  requestAnimationFrame", `restartGame(false, 'tide');
  const bar = document.createElement('div'); bar.id = 'trial'; const close = () => Math.min(2.3, innerWidth / 330);
  for (const [name, zoom] of [['As big as in the game', () => .88], ['Close up', close]]) { const b = document.createElement('button'); b.type = 'button'; b.textContent = name; b.setAttribute('aria-pressed', name[0] === 'A'); b.addEventListener('click', () => { TRIAL.zoom = zoom(); for (const q of bar.children) q.setAttribute('aria-pressed', q === b); }); bar.append(b); } document.body.append(bar);
  requestAnimationFrame`);
swap('<title>Accretion: The Last Tide</title>', '<title>Accretion: which boat?</title>');
html = html.replace(/<meta name="claude:search"[^>]*>/, '<meta name="claude:search" content="A private comparison for the browser game Accretion: one toy boat made in different ways, stranding and floating again.">');
html = html.replace("'accretion-last-tide-plays'", "'accretion-boat-trial'");
fs.writeFileSync(at('..', 'playable', '10-boat-trial.html'), html); console.log('web/playable/10-boat-trial.html', kinds.join(' '), html.length);
