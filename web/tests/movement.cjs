// Proves that steering has not changed: replays fixed clicks, holds, drags and keys at 1/60 s steps in an emptied level
// and compares the hole's position at every step with movement.fixture.json, recorded from the game at e4f16ec.
// Usage: node web/tests/movement.cjs [page.html]          compare, then check that turning the camera changes no path
//        node web/tests/movement.cjs page.html --save     record the fixture again (only from a build whose steering is approved)
// Needs the same Playwright as play.cjs, and the network for three.js: the camera only exists when WebGL is on.
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const save = process.argv.includes('--save'), given = process.argv.slice(2).find(a => !a.startsWith('--'));
const file = path.resolve(given || path.join(__dirname, '..', 'index.html')), fixture = path.join(__dirname, 'movement.fixture.json');
const STEPS = 1500, TOLERANCE = 1e-9;

// [step, event, ...]: down/move/up take a pointer id and a place on a 1280 x 720 screen; tap is down and up at once
const SCRIPT = [
  [0, 'tap', 1, 900, 300], [70, 'tap', 1, 340, 520],                       // a click, then another before arriving
  [330, 'down', 1, 820, 180], [350, 'move', 1, 760, 240], [351, 'move', 1, 700, 300], [380, 'move', 1, 420, 330], [430, 'up', 1, 420, 330], // hold and drag
  [520, 'press', 'KeyW'], [560, 'press', 'KeyD'], [600, 'release', 'KeyW'], [640, 'release', 'KeyD'],
  [650, 'press', 'ArrowLeft'], [690, 'press', 'ArrowDown'], [720, 'press', 'ArrowRight'], [735, 'release', 'ArrowLeft'], [760, 'release', 'ArrowDown'], [780, 'release', 'ArrowRight'],
  [800, 'tap', 1, 1100, 420], [830, 'press', 'KeyS'], [850, 'release', 'KeyS'], // a key cancels a click
  [880, 'touch', 7, 500, 200], [900, 'move', 7, 560, 160], [960, 'up', 7, 560, 160], // one finger
  [1040, 'press', 'KeyA'], [1300, 'release', 'KeyA'],                      // into the edge of the board
  [1310, 'tap', 1, 700, 300]
];

(async () => {
  const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found, update movement.cjs: ' + a.slice(0, 50)); return s.replace(a, () => b); };
  let html = fs.readFileSync(file, 'utf8');
  html = swap(html, '  // Boot\n  resize();', `  window.N = { get s() { return state }, drawn: Boolean(gfx), input, update, restartGame, T: TUNING, canvas, orbit: typeof orbit === 'undefined' ? null : orbit };\n  // Boot\n  resize();`);
  html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch({ args: ['--enable-unsafe-swiftshader'] }), problems = [];
  const open = async drawing => {
    const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
    page.on('pageerror', e => problems.push(e.message));
    page.on('console', m => { if (m.type() === 'error' && drawing || /3D art is off/.test(m.text())) problems.push(m.text()); });
    if (!drawing) await page.route('**/three.min.js', r => r.abort());
    await page.setContent(html, { waitUntil: 'load' });
    if (await page.evaluate(() => N.drawn) !== drawing) throw new Error(drawing ? 'WebGL or three.js did not load' : 'expected no WebGL');
    await page.evaluate(() => {
      const point = (type, id, x, y, o = {}) => N.canvas.dispatchEvent(new PointerEvent(type, { pointerId: id, clientX: x, clientY: y, button: -1, buttons: 1, pointerType: id > 4 ? 'touch' : 'mouse', bubbles: true, cancelable: true, ...o }));
      const key = (type, code) => window.dispatchEvent(new KeyboardEvent(type, { code, bubbles: true }));
      window.point = point; window.key = key;
      window.act = {
        down: (id, x, y) => point('pointerdown', id, x, y, { button: 0 }), touch: (id, x, y) => point('pointerdown', id, x, y, { button: 0 }),
        move: (id, x, y) => point('pointermove', id, x, y), up: (id, x, y) => point('pointerup', id, x, y, { button: 0, buttons: 0 }),
        tap: (id, x, y) => { act.down(id, x, y); act.up(id, x, y); }, press: code => key('keydown', code), release: code => key('keyup', code)
      };
      // An empty board at one size, with the zoom settled
      window.empty = (level, size) => {
        N.restartGame(false, level); const s = N.s, p = s.player;
        s.objects.length = s.mucusPatches.length = 0; s.boss.state = 'eaten';
        p.mass = N.T.TIER_MASS_THRESHOLDS[size - 1]; p.tier = size; p.radius = p.targetRadius = N.T.HOLE_RADIUS_BY_TIER[size - 1];
        for (let i = 0; i < 300; i++) N.update(1 / 60);
        return s;
      };
      // Plays a script and gives back x, y after every step; extra(i) runs before each step
      window.replay = (script, steps, extra) => {
        const p = N.s.player, out = []; let k = 0;
        for (let i = 0; i < steps; i++) { while (k < script.length && script[k][0] === i) { const [, what, ...a] = script[k++]; act[what](...a); } if (extra) extra(i); N.update(1 / 60); out.push(p.x, p.y); }
        return out;
      };
    });
    return page;
  };
  const record = async page => {
    const out = {};
    for (const [level, size] of [['reef', 1], ['reef', 2], ['reef', 3], ['reef', 4], ['deep', 1]])
      out[`${level} size ${size}`] = await page.evaluate(([level, size, script, steps]) => { empty(level, size); return replay(script, steps); }, [level, size, SCRIPT, STEPS]);
    return out;
  };
  const worst = (a, b) => { if (a.length !== b.length) return Infinity; let m = 0; for (let i = 0; i < a.length; i++) { const d = Math.abs(a[i] - b[i]); if (!(d <= m)) m = d; } return m; };

  const drawn = await open(true), plain = await open(false), now = await record(drawn), flat = await record(plain);
  if (save) {
    for (const k in now) if (worst(now[k], flat[k]) > 1e-12) problems.push(k + ' differs with and without WebGL');
    if (!problems.length) fs.writeFileSync(fixture, '{\n' + Object.entries(now).map(([k, v]) => `"${k}":[${v.map(x => +x.toFixed(11)).join(',')}]`).join(',\n') + '\n}\n');
    console.log('Recorded', Object.keys(now).length, 'paths of', STEPS, 'steps from', file);
  } else {
    const was = JSON.parse(fs.readFileSync(fixture, 'utf8'));
    for (const [how, got] of [['with WebGL', now], ['without WebGL', flat]]) for (const k in was) {
      const d = worst(was[k], got[k]), ok = d <= TOLERANCE; console.log(`${ok ? 'same' : 'DIFFERENT'}  ${k}, ${how}: largest difference ${d.toExponential(1)}`);
      if (!ok) problems.push(`${k}, ${how}: moved by ${d}`);
    }
  }
  await browser.close();
  if (problems.length) { console.error('Failed', problems); process.exit(1); }
  if (!save) console.log('Steering is unchanged.');
})();
