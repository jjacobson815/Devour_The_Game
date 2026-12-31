// Proves that click-to-move and keys have not changed (the joystick has its own checks below): replays fixed clicks, holds, drags and keys at 1/60 s steps in an emptied level
// and compares the hole's position at every step with movement.fixture.json, recorded from the game at e4f16ec.
// Usage: node web/tests/movement.cjs [page.html]          compare, then check that turning the camera changes no path
//        node web/tests/movement.cjs page.html --save     record the fixture again (only from a build whose steering is approved)
// Needs the same Playwright as play.cjs, and the network for three.js: the camera only exists when WebGL is on.
const { did, finish } = require('./finish.cjs');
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
  [880, 'down', 3, 500, 200], [900, 'move', 3, 560, 160], [960, 'up', 3, 560, 160], // another pointer
  [1040, 'press', 'KeyA'], [1300, 'release', 'KeyA'],                      // into the edge of the board
  [1310, 'tap', 1, 700, 300]
];

(async () => {
  const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found, update movement.cjs: ' + a.slice(0, 50)); return s.replace(a, () => b); };
  let html = fs.readFileSync(file, 'utf8');
  html = swap(swap(html, 'WIDE_HOST: true,', 'WIDE_HOST: false,'), 'WIDE_TIDE: true,', 'WIDE_TIDE: false,');
  html = swap(html, 'WIDE_DEEP: true,', 'WIDE_DEEP: false,'); // measured on the usual map, where no current carries the hole off
  html = swap(html, '  // Boot\n  resize();', `  window.N = { get s() { return state }, drawn: Boolean(gfx), input, update, restartGame, T: TUNING, canvas, orbit: typeof orbit === 'undefined' ? null : orbit, project: typeof project === 'undefined' ? null : project, get travel() { return travel }, hands, stick, set mouse(on) { mouseStick = on } };\n  // Boot\n  resize();`);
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
      N.mouse = false; // click to move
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
        s.objects.length = s.mucusPatches.length = 0; s.boss.state = 'eaten'; s.schools = s.garden = null; // no power-ups without schools, and no garden wall that falls down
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
    console.log('Recorded', Object.keys(now).length, 'paths of', STEPS, 'steps from', file); did();
  } else {
    const was = JSON.parse(fs.readFileSync(fixture, 'utf8'));
    for (const [how, got] of [['with WebGL', now], ['without WebGL', flat]]) for (const k in was) {
      const d = worst(was[k], got[k]), ok = d <= TOLERANCE; did(); console.log(`${ok ? 'same' : 'DIFFERENT'}  ${k}, ${how}: largest difference ${d.toExponential(1)}`);
      if (!ok) problems.push(`${k}, ${how}: moved by ${d}`);
    }
  }
  if (!save) {
    const check = (what, ok, got = '') => { did(); console.log(`${ok ? 'ok  ' : 'BAD '}  ${what}${got === '' ? '' : ': ' + got}`); if (!ok) problems.push(`${what}: ${got}`); };
    // 1) Turning, tilting and zooming must not change where the hole goes, whatever is steering it
    await drawn.evaluate(() => {
      window.LOOKS = {
        keys: () => i => { if (i === 10) key('keydown', 'KeyQ'); if (i === 110) key('keyup', 'KeyQ'); if (i > 20 && i < 40) N.canvas.dispatchEvent(new WheelEvent('wheel', { deltaY: 90, cancelable: true })); },
        // with the left button held, the right one goes down and up as a pointermove
        drag: held => i => {
          if (i === 10) held ? point('pointermove', 1, 1000, 250, { button: 2, buttons: 3 }) : point('pointerdown', 1, 1000, 250, { button: 2, buttons: 2 });
          if (i > 10 && i < 100) point('pointermove', 1, 1000 - 5 * (i - 10), 250 + 2 * (i - 10), { buttons: held ? 3 : 2 });
          if (i === 100) held ? point('pointermove', 1, 555, 428, { button: 2, buttons: 1 }) : point('pointerup', 1, 555, 428, { button: 2, buttons: 0 });
        }
      };
      window.HOMEVIEW = () => ({ turn: N.orbit.to.turn, tilt: N.orbit.to.tilt, zoom: N.orbit.to.zoom });
      window.home = () => { key('keydown', 'Home'); for (let i = 0; i < 200; i++) N.update(1 / 60); };
    });
    const CASES = {
      'a click-glide': [[5, 'tap', 1, 1000, 250]], 'a held button': [[5, 'down', 1, 1000, 250], [200, 'up', 1, 1000, 250]],
      'a held key': [[5, 'press', 'KeyD'], [200, 'release', 'KeyD']], 'two held keys': [[5, 'press', 'KeyD'], [6, 'press', 'KeyS'], [200, 'release', 'KeyS'], [200, 'release', 'KeyD']]
    };
    for (const what in CASES) for (const look of ['keys', 'drag']) {
      const [still, turned, by] = await drawn.evaluate(([script, look, held]) => {
        empty('reef', 2); home(); const a = replay(script, 200);
        act.release('KeyD'); act.release('KeyS'); act.up(1, 0, 0); empty('reef', 2); home(); const b = replay(script, 200, LOOKS[look](held)), by = Math.abs(N.orbit.turn - Math.PI / 4) / Math.PI * 180;
        act.release('KeyD'); act.release('KeyS'); act.up(1, 0, 0); return [a, b, by];
      }, [CASES[what], look, what === 'a held button']);
      const d = worst(still, turned), far = Math.hypot(still.at(-2) - still[0], still.at(-1) - still[1]);
      check(`${what}, camera turned ${by.toFixed(0)} degrees by ${look}: same path`, d <= TOLERANCE && by > 45 && far > 100, `largest difference ${d.toExponential(1)} over ${far.toFixed(0)} units`);
    }
    // 2) What the controls do, at an odd angle
    const got = await drawn.evaluate(() => {
      const run = n => { for (let i = 0; i < n; i++) N.update(1 / 60); }, p = () => N.s.player, out = {}, dir = f => { const x = p().x, y = p().y; f(); run(40); const a = N.project(x, y), b = N.project(p().x, p().y), h = Math.hypot(b.x - a.x, b.y - a.y); return [(b.x - a.x) / h, (b.y - a.y) / h]; };
      const drag = (dx, dy) => { point('pointerdown', 1, 600, 300, { button: 2, buttons: 2 }); point('pointermove', 1, 600 + dx, 300 + dy, { buttons: 2 }); point('pointerup', 1, 600 + dx, 300 + dy, { button: 2, buttons: 0 }); run(120); }, deg = x => x * 180 / Math.PI;
      empty('reef', 2); home(); drag(-400, 60); out.turned = [deg(N.orbit.turn), deg(N.orbit.tilt)]; out.rightClickSteers = N.input.targetWorld;
      const goal = { x: -60, y: 90 }, q = N.project(goal.x, goal.y); act.tap(1, q.x, q.y); out.clickOff = Math.hypot(N.input.targetWorld.x - goal.x, N.input.targetWorld.y - goal.y); run(400); out.clickMissedBy = Math.hypot(p().x - goal.x, p().y - goal.y);
      out.right = dir(() => act.press('KeyD')); act.release('KeyD'); run(60); out.up = dir(() => act.press('ArrowUp')); act.release('ArrowUp'); run(60);
      act.touch(7, 700, 300); run(30); act.move(7, 760, 300); const t = JSON.stringify(N.stick.to); act.touch(8, 200, 600); act.move(8, 250, 500); act.up(8, 250, 500); out.secondFinger = N.stick.to !== null && t === JSON.stringify(N.stick.to); act.up(7, 760, 300); run(60);
      drag(0, 2000); out.high = deg(N.orbit.tilt); drag(0, -2000); out.low = deg(N.orbit.tilt);
      const wheel = d => { for (let i = 0; i < 40; i++) N.canvas.dispatchEvent(new WheelEvent('wheel', { deltaY: d, cancelable: true })); run(120); }; wheel(100); out.far = N.orbit.zoom; wheel(-100); out.near = N.orbit.zoom;
      drag(-3000, 0); home(); out.home = [deg(N.orbit.turn), deg(N.orbit.tilt), N.orbit.zoom];
      // the trip out: the view must be normal before it starts, ignore the camera on the way, and be normal if skipped
      drag(-500, 100); N.s.status = 'won'; let n = 0; while (!N.travel && n++ < 600) N.update(1 / 60); const normal = () => Math.abs(N.orbit.turn - Math.PI / 4) + Math.abs(N.orbit.tilt - Math.PI / 6) + Math.abs(N.orbit.zoom - 1) < 1e-12;
      out.tripWait = n / 60; out.tripStart = normal(); drag(200, 50); key('keydown', 'KeyE'); run(5); out.tripStays = normal() && Boolean(N.travel); key('keyup', 'KeyE'); act.tap(1, 600, 300); out.skipped = !N.travel && normal() && N.s.level === 'deep';
      return out;
    });
    const near = (a, b, e = 1e-3) => Math.abs(a - b) < e, list = a => a.map(x => x.toFixed(3)).join(', ');
    check('right-drag turns and tilts', near(got.turned[0], 185, .1) && near(got.turned[1], 51, .1), list(got.turned));
    check('a right click does not steer', got.rightClickSteers === null);
    check('a click in a turned, tilted view sends the hole there', got.clickOff < 1e-9 && got.clickMissedBy < 8, `aimed ${got.clickOff.toExponential(1)} off, came to rest ${got.clickMissedBy.toFixed(1)} units away (it has always glided a little past)`);
    check('D goes right on screen', near(got.right[0], 1) && near(got.right[1], 0, .01), list(got.right));
    check('Up goes up on screen', near(got.up[1], -1) && near(got.up[0], 0, .01), list(got.up));
    check('a second finger does not disturb steering', got.secondFinger);
    check('tilt stops at 20 and 70 degrees', near(got.low, 20) && near(got.high, 70), list([got.low, got.high]));
    check('zoom stops at 0.75 and 1.6', near(got.far, .75) && near(got.near, 1.6), list([got.far, got.near]));
    check('Home goes back to the normal view', got.home[0] === 45 && near(got.home[1], 30, 1e-9) && got.home[2] === 1, list(got.home));
    check('the trip waits for the normal view, keeps it, and has it when skipped', got.tripStart && got.tripStays && got.skipped, `started after ${got.tripWait.toFixed(2)} s`);
    // A hand kept down through the trip steers in the next place without landing anew, as a held key does; one that lifts on the way steers nothing
    const kept = await drawn.evaluate(() => {
      const run = n => { for (let i = 0; i < n; i++) N.update(1 / 60); }, out = {};
      for (const how of ['thumb', 'joystick mouse', 'clicking mouse']) for (const what of ['held', 'moved', 'lifted on the way', 'lifted before it', 'pressed after the win']) {
        N.mouse = how === 'joystick mouse'; const id = how === 'thumb' ? 7 : 1; empty('reef', 4); home(); if (what !== 'pressed after the win') { act.down(id, 600, 300); act.move(id, 660, 300); run(10); }
        N.s.status = 'won'; if (what === 'lifted before it') act.up(id, 660, 300); run(5); if (what === 'pressed after the win') { act.down(id, 600, 300); act.move(id, 660, 300); }
        let n = 0; while (!N.travel && n++ < 600) run(1); run(60); act.move(id, 640, 320); if (what === 'lifted on the way') act.up(id, 640, 320); n = 0; while (N.travel && n++ < 600) run(1);
        const s = N.s, p = s.player; s.objects.length = s.mucusPatches.length = 0; s.schools = s.garden = null; s.streams = []; const x = p.x, y = p.y;
        if (what === 'moved') act.move(id, 560, 300); else if (what.startsWith('lifted')) act.move(id, 560, 300); run(30); const a = N.project(x, y), b = N.project(p.x, p.y);
        out[how + ', ' + what] = [s.level, Math.round(Math.hypot(p.x - x, p.y - y)), Math.round(b.x - a.x)]; act.up(id, 560, 300);
      }
      N.mouse = false; return out;
    });
    for (const how of ['thumb', 'joystick mouse', 'clicking mouse']) {
      const of = what => kept[how + ', ' + what];
      check(`${how}: kept down through the trip, it steers on within half a second, also when it is moved the other way or was pressed just after the win`, ['held', 'moved', 'pressed after the win'].every(w => of(w)[0] === 'deep' && of(w)[1] > 15) && of('moved')[2] < -5, ['held', 'moved', 'pressed after the win'].map(of).join(' | '));
      check(`${how}: lifted before the trip or on the way, it steers nothing`, ['lifted on the way', 'lifted before it'].every(w => of(w)[0] === 'deep' && of(w)[1] < 1));
    }
    // Two hands on the way: two mouse buttons let go again steer nothing; a second finger that skips the trip leaves the first one's course alone
    const both = await drawn.evaluate(() => {
      const run = n => { for (let i = 0; i < n; i++) N.update(1 / 60); }, out = {}, trip = () => { N.s.status = 'won'; let n = 0; while (!N.travel && n++ < 600) run(1); return Boolean(N.travel); }, way = () => N.stick.to && [N.stick.to.x, N.stick.to.y].map(v => +v.toFixed(3)).join();
      const button = (b, buttons, x, y) => point('pointermove', 1, x, y, { button: b, buttons }), end = () => { let n = 0; while (N.travel && n++ < 600) run(1); };
      const moved = () => { const s = N.s, p = s.player; s.objects.length = s.mucusPatches.length = 0; s.schools = s.garden = null; s.streams = []; const x = p.x, y = p.y; run(30); return Math.round(Math.hypot(p.x - x, p.y - y)); };
      for (const stick of [true, false]) for (const first of ['right', 'left']) {
        N.mouse = stick; empty('reef', 4); home(); const went = trip(); run(20); point('pointerdown', 1, 600, 300, { button: 2, buttons: 2 }); button(0, 3, 600, 300); run(5); point('pointermove', 1, 700, 340, { buttons: 3 });
        if (first === 'left') { button(0, 2, 700, 340); run(5); point('pointerup', 1, 700, 340, { button: 2, buttons: 0 }); } else { button(2, 1, 700, 340); run(5); point('pointerup', 1, 700, 340, { button: 0, buttons: 0 }); }
        const on = Boolean(N.travel); end(); out[(stick ? 'joystick' : 'clicking') + ', ' + first + ' first'] = [went && on, N.input.targetWorld === null && N.stick.to === null, moved()];
      }
      N.mouse = false;
      // held for a while, then the second finger lands on the way
      empty('reef', 4); home(); act.touch(7, 600, 300); act.move(7, 660, 300); run(60); const before = way(), went = trip(); run(30); act.move(7, 540, 300); act.touch(8, 900, 500); const skipped = went && !N.travel, after = way(), far = moved(); act.up(8, 900, 500); act.move(7, 540.001, 300); const left = way(); act.up(7, 540, 300);
      out.held = [skipped, before, after, left, far];
      // both land as good as together
      empty('reef', 4); home(); trip(); run(30); act.touch(7, 600, 300); act.move(7, 620, 300); run(3); const one = way(); act.touch(8, 900, 500); out.landing = [Boolean(one), way(), moved()]; act.up(8, 900, 500); act.up(7, 620, 300);
      // the left button held, the mouse moved to the other side while the right one looks around, then the trip: it goes where the pointer is by then
      empty('reef', 4); home(); act.down(1, 1150, 340); run(5); button(2, 3, 1150, 340); point('pointermove', 1, 150, 340, { buttons: 3 }); run(5); const gone = trip(); end(); const p = N.s.player, x = p.x, y = p.y, far2 = moved(), a = N.project(x, y), b = N.project(p.x, p.y); out.look = [gone, far2, Math.round(b.x - a.x)]; act.up(1, 150, 340);
      return out;
    });
    const chords = Object.keys(both).filter(k => k.includes('first'));
    check('two mouse buttons pressed and let go on the way steer nothing, whichever goes first, as a joystick or clicking', chords.length === 4 && chords.every(k => both[k][0] && both[k][1] && both[k][2] < 1), JSON.stringify(chords.map(k => both[k])));
    check('a second finger that skips the trip leaves the course of the one held for long alone, also when it lifts again', both.held[0] && both.held[1] && both.held[2] && both.held[2] !== both.held[1] && both.held[3] === both.held[2] && both.held[4] > 15, JSON.stringify(both.held));
    check('two fingers that land as good as together on the way steer nothing', both.landing[0] && both.landing[1] === null && both.landing[2] < 10, // (it rolls out)
       JSON.stringify(both.landing));
    check('a mouse that looked around with the left button held heads for the spot under it after the trip', both.look[0] && both.look[1] > 15 && both.look[2] < -5, JSON.stringify(both.look));
    // 3) Two fingers belong to the camera: the hole keeps the course it had, down to the last digit, whatever they do
    const pair = { // steps after the first finger has been steering for a while; both report in the same frame, one after the other
      'pinch': i => [[7, 1000 + 3 * i, 250], [8, 700 - 3 * i, 400]], 'twist': i => { const a = .02 * i; return [[7, 850 + 150 * Math.cos(a), 325 + 150 * Math.sin(a)], [8, 850 - 150 * Math.cos(a), 325 - 150 * Math.sin(a)]]; },
      'slide down': i => [[7, 1000, 250 + 2 * i], [8, 700, 260 + 2 * i]] };
    for (const what in pair) {
      const steps = Array.from({ length: 51 }, (_, i) => pair[what](i)), moves = steps.flatMap((q, i) => i ? q.map(m => [60 + i, 'move', ...m]) : []), [first, second] = steps[0];
      const got = await drawn.evaluate(([first, second, moves]) => {
        empty('reef', 2); home(); const plain = [[5, 'touch', 7, 1000, 250], [30, 'move', 7, first[1], first[2]]], a = replay([...plain, [150, 'up', 7, first[1], first[2]]], 260);
        const was = { ...HOMEVIEW() }; empty('reef', 2); home(); const b = replay([...plain, [60, 'touch', 8, second[1], second[2]], ...moves, [120, 'up', 8, moves.at(-1)[3], moves.at(-1)[4]], [150, 'up', 7, moves.at(-2)[3], moves.at(-2)[4]]], 260), v = HOMEVIEW();
        return { a, b, turn: v.turn - was.turn, tilt: v.tilt - was.tilt, zoom: v.zoom / was.zoom, left: N.hands.at.size };
      }, [first, second, moves]);
      const d = worst(got.a, got.b), only = [Math.abs(got.turn) > .3, Math.abs(got.tilt) > .3, Math.abs(Math.log(got.zoom)) > .2], still = [got.turn === 0, got.tilt === 0, got.zoom === 1], want = { twist: 0, 'slide down': 1, pinch: 2 }[what];
      check(`two fingers, ${what}, during a drag: same path, and only that moves the camera`, d <= TOLERANCE && got.left === 0 && only.every((x, i) => i === want ? x : still[i]), `path ${d.toExponential(1)}; turn ${(got.turn * 57.3).toFixed(1)} degrees, tilt ${(got.tilt * 57.3).toFixed(1)}, zoom x${got.zoom.toFixed(2)}`);
    }
    const hand = await drawn.evaluate(() => {
      const run = n => { for (let i = 0; i < n; i++) N.update(1 / 60); }, p = () => N.s.player, to = () => N.stick.to && { ...N.stick.to }, gap = (a, b) => Math.hypot(a.x - b.x, a.y - b.y), out = {}, fresh = () => { for (const id of [1, 7, 8, 9]) act.up(id, 0, 0); empty('reef', 2); home(); };
      const heading = n => { const x = p().x, y = p().y; run(n); const a = N.project(x, y), b = N.project(p().x, p().y); return Math.atan2(b.y - a.y, b.x - a.x) * 180 / Math.PI; }, pace = () => Math.hypot(p().vx, p().vy);
      // the hole goes the way the finger slid from where it landed, wherever that was, and also in a turned view; the mouse the same
      out.off = 0;
      for (const [id, press] of [[7, 'touch'], [1, 'down']]) for (const [x, y] of [[150, 650], [1200, 80]]) for (const turned of [0, 300]) for (const way of [0, 45, 100, 200, 290]) {
        fresh(); N.mouse = true; if (turned) { point('pointerdown', 2, 600, 300, { button: 2, buttons: 2 }); point('pointermove', 2, 600 - turned, 380, { buttons: 2 }); point('pointerup', 2, 600 - turned, 380, { button: 2, buttons: 0 }); run(200); }
        act[press](id, x, y); act.move(id, x + 60 * Math.cos(way * Math.PI / 180), y + 60 * Math.sin(way * Math.PI / 180)); run(30); const d = ((heading(20) - way) % 360 + 540) % 360 - 180; out.off = Math.max(out.off, Math.abs(d)); act.up(id, 0, 0); N.mouse = false;
      }
      // landing or tapping moves nothing, a short slide is slower, and lifting stops the hole
      fresh(); const x0 = p().x, y0 = p().y; act.touch(7, 150, 600); run(30); act.up(7, 150, 600); run(30); out.tap = Math.hypot(p().x - x0, p().y - y0);
      act.touch(7, 150, 600); act.move(7, 173, 600); run(90); out.half = pace(); act.move(7, 210, 600); run(90); out.full = pace(); act.up(7, 210, 600); run(60); out.stop = pace();
      // after a long slide the way back is short
      act.touch(7, 150, 600); act.move(7, 650, 600); const right = to(); act.move(7, 650 - 80 - 40, 600); const back = to(); out.back = Math.hypot(right.x + back.x, right.y + back.y); act.up(7, 0, 0);
      // two fingers landing a moment apart steer nothing, and a glide begun with a click goes on
      fresh(); act.tap(1, 900, 250); run(10); const spot = { ...N.input.targetWorld }; act.touch(7, 300, 600); act.move(7, 320, 600); act.touch(8, 500, 600); run(5); act.up(7, 300, 600); act.move(8, 503, 602); run(1); act.up(8, 503, 602); out.landing = N.stick.to === null && N.input.targetWorld ? gap(N.input.targetWorld, spot) : 1;
      // whichever finger lifts, the other is the joystick without a jump, also when the camera was turned; then it steers
      out.jumps = [];
      for (const [gone, left] of [[8, 7], [7, 8]]) for (const twist of [0, 1]) {
        fresh(); act.touch(7, 900, 250); act.move(7, 925, 230); run(30); act.touch(8, 400, 560); const was = to(), at = { 7: [925, 230], 8: [400, 560] };
        if (twist) { for (let i = 1; i <= 40; i++) { act.move(7, 925, 230 + 6 * i); act.move(8, 400, 560 - 6 * i); run(1); } at[7][1] += 240; at[8][1] -= 240; run(200); }
        act.up(gone, ...at[gone]); act.move(left, at[left][0] + .001, at[left][1]); out.jumps.push(gap(to(), was)); act.move(left, at[left][0], at[left][1] + 200); run(40); out.jumps.push(Math.abs(heading(20) - 90) < 25 ? 0 : 9); act.up(left, 0, 0); if (N.stick.to || N.stick.id !== null) out.jumps.push(99);
      }
      // the mouse: looking around with the right button in the middle of a drag keeps the course
      fresh(); N.mouse = true; act.down(1, 200, 500); act.move(1, 230, 480); const m = to(); point('pointermove', 1, 230, 480, { button: 2, buttons: 3 }); point('pointermove', 1, 100, 520, { buttons: 3 }); run(200); point('pointermove', 1, 100, 520, { button: 2, buttons: 1 }); act.move(1, 100.001, 520); out.look = gap(to(), m); act.up(1, 100, 520); out.look += N.stick.to ? 9 : 0; N.mouse = false;
      // a third finger does nothing
      fresh(); act.touch(7, 900, 250); act.move(7, 950, 250); run(30); act.touch(8, 400, 560); const t3 = to(); act.touch(9, 100, 100); run(3); act.move(9, 300, 300); act.up(9, 300, 300); run(3); out.third = gap(to(), t3) === 0 && N.orbit.turn === Math.PI / 4 && N.hands.at.size === 2; act.up(7, 0, 0); act.up(8, 0, 0);
      // starting again under a held thumb: the hole waits until the thumb lands anew
      fresh(); act.touch(7, 900, 250); act.move(7, 950, 250); N.restartGame(false, 'reef'); act.move(7, 990, 250); out.again = N.stick.to === null; act.up(7, 0, 0);
      // a double tap with two fingers goes back to the normal view and leaves a click's course alone; a single one does not
      const goal = () => ({ ...N.input.targetWorld }), both = () => { act.touch(7, 600, 300); act.touch(8, 700, 300); run(2); act.up(7, 600, 300); act.up(8, 700, 300); run(2); }, off = () => Math.abs(N.orbit.turn - Math.PI / 4) + Math.abs(N.orbit.tilt - Math.PI / 6) + Math.abs(N.orbit.zoom - 1);
      fresh(); act.tap(1, 900, 250); point('pointerdown', 1, 600, 300, { button: 2, buttons: 2 }); point('pointermove', 1, 300, 350, { buttons: 2 }); point('pointerup', 1, 300, 350, { button: 2, buttons: 0 }); run(100); const g0 = goal(), v0 = off();
      N.hands.tapped = -1e9; both(); run(100); out.oneTap = Math.abs(off() - v0) < 1e-6 && v0 > .5; N.hands.tapped = -1e9; both(); both(); out.course = N.input.targetWorld ? gap(goal(), g0) : 0; run(200); out.home = off();
      return out;
    });
    check('joystick: the hole goes the way the finger or mouse slid, wherever it landed and however the view is turned', hand.off < 3, `at most ${hand.off.toFixed(2)} degrees off`);
    check('joystick: a tap moves nothing, a short slide is half speed, lifting stops', hand.tap === 0 && near(hand.half / hand.full, .5, .01) && hand.full > 200 && hand.stop < .1, list([hand.tap, hand.half, hand.full, hand.stop]));
    check('joystick: after a long slide, 120 pixels back is full speed the other way', hand.back < 1e-9, hand.back.toExponential(1));
    check('two fingers landing a moment apart steer nothing', hand.landing === 0);
    check('the finger left over is the joystick, without a jump', hand.jumps.length === 8 && hand.jumps.every(j => j < .01), list(hand.jumps));
    check('right-drag in the middle of a mouse joystick drag keeps the course', hand.look < .01, hand.look.toExponential(1));
    check('a third finger does nothing', hand.third);
    check('a restart under a held thumb waits for it to land anew', hand.again);
    check('a double tap with two fingers eases back to the normal view, a single one does not', hand.oneTap && hand.home === 0 && hand.course === 0, list([hand.home, hand.course]));
    const fixed = await plain.evaluate(() => { N.restartGame(false, 'reef'); point('pointerdown', 1, 600, 300, { button: 2, buttons: 2 }); point('pointermove', 1, 200, 500, { buttons: 2 }); point('pointerup', 1, 200, 500, { button: 2, buttons: 0 }); key('keydown', 'KeyQ'); N.canvas.dispatchEvent(new WheelEvent('wheel', { deltaY: 500, cancelable: true })); for (let i = 0; i < 60; i++) N.update(1 / 60); return N.orbit.turn === Math.PI / 4 && N.orbit.zoom === 1 && N.input.targetWorld === null; });
    check('without WebGL the camera stays fixed', fixed);
  }
  await browser.close();
  if (problems.length) console.error('Failed', problems); else if (!save) console.log('Steering is unchanged, and the camera leaves it alone.');
  finish(problems);
})();
