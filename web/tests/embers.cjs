// Checks the embers a resting hole gives off. They are looks only, so the first thing checked is that a scripted session
// plays out exactly the same with them and without them. Then: when they start and stop, how many there are, how small and
// short-lived, what colour, that they make way for a swallow, and that what reaches the screen is where it should be.
// Usage: node web/tests/embers.cjs [page.html]
// Needs the same Playwright as play.cjs, and the network for three.js: the last checks read the picture.
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const file = path.resolve(process.argv[2] || path.join(__dirname, '..', 'index.html'));

(async () => {
  const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found, update embers.cjs: ' + a.slice(0, 50)); return s.replace(a, () => b); };
  let html = fs.readFileSync(file, 'utf8');
  html = swap(swap(html, 'WIDE_HOST: true,', 'WIDE_HOST: false,'), 'WIDE_TIDE: true,', 'WIDE_TIDE: false,');
  html = swap(html, 'WIDE_DEEP: true,', 'WIDE_DEEP: false,'); // measured on the usual map, where no current carries the hole off
  html = swap(html, '  // Boot\n  resize();', `  window.N = { get s() { return state }, drawn: Boolean(gfx), input, update, render, restartGame, T: TUNING, project, viewZoom, emberPlace, topCanvas };\n  // Boot\n  resize();`);
  html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch({ args: ['--enable-unsafe-swiftshader'] }), problems = [];
  const open = async drawing => {
    const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
    page.on('pageerror', e => problems.push(e.message));
    page.on('console', m => { if (m.type() === 'error' && drawing || /3D art is off|limit reached/.test(m.text())) problems.push(m.text()); });
    if (!drawing) await page.route('**/three.min.js', r => r.abort());
    await page.setContent(html, { waitUntil: 'load' });
    if (await page.evaluate(() => N.drawn) !== drawing) throw new Error(drawing ? 'WebGL or three.js did not load' : 'expected no WebGL');
    await page.evaluate(() => {
      window.step = n => { for (let i = 0; i < n; i++) N.update(1 / 60); };
      window.count = () => N.s.embers ? N.s.embers.list.length : 0;
      // An empty board with the hole at one size, as in movement.cjs
      window.empty = (level, size) => {
        N.restartGame(false, level); const s = N.s, p = s.player;
        s.objects.length = s.mucusPatches.length = 0; s.boss.state = 'eaten'; s.schools = s.garden = s.bubbles = null; // no power-ups without schools, and no garden wall that falls down
        p.mass = N.T.TIER_MASS_THRESHOLDS[size - 1]; p.tier = size; p.radius = p.targetRadius = N.T.HOLE_RADIUS_BY_TIER[size - 1];
        return s;
      };
    });
    return page;
  };
  const check = (what, ok, got = '') => { did(); console.log(`${ok ? 'ok  ' : 'BAD '}  ${what}${got === '' ? '' : ': ' + got}`); if (!ok) problems.push(`${what}: ${got}`); };
  const plain = await open(false), drawn = await open(true);

  // 1) Looks only. The same player, steering for four seconds and resting for three, with embers and with none:
  //    every number the rules keep must come out the same at every step.
  for (const level of ['reef', 'deep']) {
    const [on, off] = await plain.evaluate(level => {
      const play = embers => {
        const keep = N.T.EMBER_MAX; if (!embers) N.T.EMBER_MAX = 0;
        let seed = 7; Math.random = () => (seed = (seed * 16807) % 2147483647) / 2147483647; // the bursts are random, and must be the same both times
        N.restartGame(false, level); const s = N.s, trace = []; let seen = 0;
        for (let i = 0; i < 60 * 45 && s.status === 'playing'; i++) {
          const p = s.player;
          if (i % 420 >= 240) N.input.targetWorld = null;
          else if (i % 10 === 0) {
            let best = null, bd = 1e9;
            for (const o of s.objects) { if (o.state !== 'idle' || o.isBile || o.tier > p.tier) continue; const d = Math.hypot(o.x - p.x, o.y - p.y) / o.tier; if (d < bd) { bd = d; best = o; } }
            N.input.targetWorld = best ? { x: best.x, y: best.y } : null;
          }
          N.update(1 / 60); seen = Math.max(seen, count());
          trace.push(p.x, p.y, p.vx, p.vy, p.mass, p.radius, p.targetRadius, p.tier, s.eatenCount, s.timeElapsed, s.camera.x, s.camera.y, s.camera.zoom, s.ripples.length, s.particles.length, s.shaken || 0, s.boss.radius);
        }
        N.T.EMBER_MAX = keep;
        return { seen, steps: trace.length / 17, eaten: s.eatenCount, size: s.player.tier, all: JSON.stringify([trace, s.objects.map(o => [o.x, o.y, o.z, o.state])]) };
      };
      return [play(true), play(false)];
    }, level);
    check(`${level}: 45 s of play comes out the same with embers and without`, on.all === off.all && on.seen > 0 && off.seen === 0 && on.steps === 2700,
      `${on.steps} steps, ${on.eaten} eaten, size ${on.size} reached; up to ${on.seen} embers in the air against ${off.seen}`);
  }

  // 2) At rest on an empty board, at every size: when they start, how many, how long they last, where they go, and that the hole keeps its mass and size
  const T = await plain.evaluate(() => N.T);
  for (const [level, size] of [['reef', 1], ['reef', 2], ['reef', 3], ['reef', 4], ['deep', 1]]) {
    const r = await plain.evaluate(([level, size]) => {
      const s = empty(level, size), p = s.player, hole = () => JSON.stringify([p.x, p.y, p.vx, p.vy, p.mass, p.radius, p.targetRadius, p.tier]), was = hole(), seen = new Map();
      let first = null, most = 0, other = 0, fell = 0, jump = 0, pace = 0;
      for (let i = 1; i <= 60 * 9; i++) {
        N.update(1 / 60); const t = i / 60, list = s.embers.list; most = Math.max(most, list.length); other += s.particles.length + s.ripples.length;
        for (const m of list) {
          const w = N.emberPlace(m, m.age), q = N.project(w.x, w.y, w.z), far = Math.hypot(w.x - p.x, w.y - p.y);
          if (!seen.has(m)) { seen.set(m, { at: t, from: far }); if (first === null) first = t; }
          const k = seen.get(m);
          if (k.z !== undefined) { // from its second step on: how far it moved on screen, and how much that changed since the step before
            if (w.z < k.z - 1e-9) fell++;
            const vx = q.x - k.qx, vy = q.y - k.qy; pace = Math.max(pace, Math.hypot(vx, vy));
            if (k.vx !== undefined) jump = Math.max(jump, Math.hypot(vx - k.vx, vy - k.vy));
            k.vx = vx; k.vy = vy;
          }
          Object.assign(k, { till: t, z: w.z, far, qx: q.x, qy: q.y });
        }
      }
      const done = [...seen.values()].filter(k => k.till < 8.9), steady = [...seen.values()].filter(k => k.at > 2 && k.at <= 8).length / 6;
      return { first, most, other, fell, jump, pace, steady, same: was === hole(), lives: [Math.min(...done.map(k => k.till - k.at)), Math.max(...done.map(k => k.till - k.at))],
        up: Math.min(...done.map(k => k.z)) / p.radius, out: Math.min(...done.map(k => k.far - k.from)) / p.radius, radius: p.radius };
    }, [level, size]);
    const what = `${level} size ${size}`, f = x => x.toFixed(2);
    check(`${what}: the first ember comes after ${T.EMBER_REST_SEC} s of rest, not before`, r.first >= T.EMBER_REST_SEC - 1e-9 && r.first <= T.EMBER_REST_SEC + .05, `${f(r.first)} s`);
    check(`${what}: a few a second, never more than ${T.EMBER_MAX} in the air`, r.steady >= 3 && r.steady <= 7 && r.most <= T.EMBER_MAX && r.most >= 4, `${f(r.steady)} a second, at most ${r.most} at once`);
    check(`${what}: each lasts ${T.EMBER_LIFE_SEC[0]} to ${T.EMBER_LIFE_SEC[1]} s, rises all the way and drifts outward`, r.lives[0] >= T.EMBER_LIFE_SEC[0] - .04 && r.lives[1] <= T.EMBER_LIFE_SEC[1] + .02 && r.fell === 0 && r.up >= 1 && r.out >= .2,
      `${f(r.lives[0])} to ${f(r.lives[1])} s, up by at least ${f(r.up)} hole radii, out by at least ${f(r.out)}`);
    check(`${what}: no twitching, each path is smooth from step to step`, r.pace < 3 && r.jump < .3, `at most ${f(r.pace)} px a step, changing by at most ${r.jump.toFixed(3)} px`);
    check(`${what}: the hole keeps its place, mass and size, and no ripple or burst is made`, r.same && r.other === 0, `radius ${r.radius}`);
  }

  // 3) They stop as soon as the hole moves, by a click or a key, and come back after it has stopped again
  for (const how of ['a click', 'a held key']) {
    const r = await plain.evaluate(how => {
      const s = empty('reef', 2), p = s.player; step(60 * 4); const before = count(), old = new Set(s.embers.list);
      const key = (type, code) => window.dispatchEvent(new KeyboardEvent(type, { code, bubbles: true }));
      if (how === 'a click') N.input.targetWorld = { x: p.x - 320, y: p.y - 200 }; else key('keydown', 'KeyA');
      let born = 0, gone = null, x0 = p.x, y0 = p.y;
      for (let i = 1; i <= 90; i++) { N.update(1 / 60); for (const m of s.embers.list) if (!old.has(m)) born++; if (gone === null && !count()) gone = i / 60; }
      const moved = Math.hypot(p.x - x0, p.y - y0);
      if (how === 'a click') { let n = 0; while (N.input.targetWorld && n++ < 900) N.update(1 / 60); } else key('keyup', 'KeyA');
      let back = 0; while (!count() && back < 600) { N.update(1 / 60); back++; }
      return { before, born, gone, moved, back: back / 60 };
    }, how);
    check(`${how}: none are given off while the hole moves, and those in the air are out within ${T.EMBER_QUENCH_SEC} s`, r.before > 0 && r.born === 0 && r.gone !== null && r.gone <= T.EMBER_QUENCH_SEC + .04 && r.moved > 100,
      `${r.before} in the air, ${r.born} new, all out after ${r.gone === null ? 'never' : r.gone.toFixed(2) + ' s'}, hole moved ${r.moved.toFixed(0)} units`);
    check(`${how}: they come back about a second after it stops`, r.back >= T.EMBER_REST_SEC && r.back <= T.EMBER_REST_SEC + .6, `${r.back.toFixed(2)} s after letting go`);
  }

  // 4) A swallow comes first: the embers are out before its ripple and burst show, the burst is whole, and they return afterwards
  const sw = await plain.evaluate(() => {
    N.restartGame(false, 'reef'); const s = N.s, p = s.player, food = s.objects.find(o => o.tier === 1 && !o.isBile && o.state === 'idle');
    s.objects = [food]; s.mucusPatches.length = 0; s.boss.state = 'eaten'; s.schools = s.garden = s.bubbles = null; food.x = p.x + 400; food.y = p.y; step(60 * 4);
    const flowing = count(), old = new Set(s.embers.list), mass = p.mass; food.x = p.x + p.radius * .5; food.y = p.y; // it drifts on to the rim
    let born = 0, atSwallow = null, burst = null, tipping = null, out = null, together = 0, back = null;
    for (let i = 1; i <= 60 * 6; i++) {
      N.update(1 / 60); const busy = food.state === 'tipping' || s.ripples.length || s.particles.length;
      if (food.state === 'tipping' && tipping === null) tipping = i;
      if (busy) for (const m of s.embers.list) if (!old.has(m)) born++;
      if ((s.ripples.length || s.particles.length) && count()) together++;
      if (food.state === 'eaten' && atSwallow === null) { atSwallow = count(); burst = s.particles.length; }
      if (tipping !== null && out === null && !count()) out = (i - tipping) / 60;
      if (atSwallow !== null && back === null && !busy && count()) back = i / 60;
    }
    return { flowing, born, atSwallow, burst, out, together, back, grew: p.mass - mass, food: food.mass, eaten: s.eatenCount };
  });
  check('a swallow comes first: embers are out before its ripple and burst, and none is given off meanwhile', sw.flowing > 0 && sw.born === 0 && sw.atSwallow === 0 && sw.together === 0 && sw.out !== null && sw.out <= T.EMBER_QUENCH_SEC + .04,
    `${sw.flowing} in the air, out ${sw.out === null ? 'never' : sw.out.toFixed(2) + ' s'} after the food tips, ${sw.atSwallow} left at the swallow, ${sw.together} steps shared with a ripple or burst`);
  check('the swallow itself is as it was: a whole burst, the full mass, counted once', sw.burst === 5 && sw.grew === sw.food && sw.eaten === 1, `${sw.burst} burst particles, mass +${sw.grew}`);
  check('embers return once the hole is quiet again', sw.back !== null && sw.back > 1.5 && sw.back < 4, sw.back === null ? 'never' : `${sw.back.toFixed(2)} s after the food arrived`);

  // 5) Colour and size: hot orange, never gold (edible), cyan (current) or red (hazard); and far smaller than any food
  const look = await plain.evaluate(() => {
    const hue = hex => { const v = parseInt(hex.slice(1), 16), c = [v >> 16, v >> 8 & 255, v & 255], hi = Math.max(...c), lo = Math.min(...c), d = hi - lo || 1, [r, g, b] = c;
      const h = hi === r ? (g - b) / d % 6 : hi === g ? (b - r) / d + 2 : (r - g) / d + 4; return { hue: (h * 60 + 360) % 360, light: (hi + lo) / 510, lo, r, g, b }; };
    let food = 1e9; for (const level of ['reef', 'deep']) { N.restartGame(false, level); for (const o of N.s.objects) if (!o.isBile) food = Math.min(food, o.radius); }
    return { core: hue(N.T.EMBER_COLOR[0]), glow: hue(N.T.EMBER_COLOR[1]), food, foodPx: food * 1.2247449 * Math.min(...N.T.CAM_ZOOM_BY_TIER) };
  });
  const away = (h, from) => Math.min(Math.abs(h - from), 360 - Math.abs(h - from));
  check('the glow is orange, clear of gold, cyan and red', look.glow.hue >= 16 && look.glow.hue <= 30, `hue ${look.glow.hue.toFixed(0)} degrees`);
  check('the core is nearly white, tinted the same way', look.core.lo >= 200 && look.core.r >= look.core.g && look.core.g >= look.core.b, `rgb ${look.core.r}, ${look.core.g}, ${look.core.b}`);
  const biggest = T.EMBER_SIZE * Math.pow((T.HOLE_RADIUS_BY_TIER[3] + T.HOLE_EXTRA_RADIUS_IN_TIER) / T.HOLE_RADIUS_BY_TIER[0], .3);
  check('even at the biggest hole an ember is smaller than the smallest food', look.foodPx >= 1.4 * biggest, `its core is at most ${biggest.toFixed(1)} px from the middle to the edge; the smallest food is ${look.foodPx.toFixed(1)} px at the widest view`);

  // 6) What reaches the screen: on an empty board the layer above the 3D picture holds nothing but embers
  const seen = await drawn.evaluate(() => {
    const s = empty('reef', 2), p = s.player; step(60 * 6);
    const read = () => {
      N.render(); const cv = N.topCanvas, d = cv.getContext('2d').getImageData(0, 0, cv.width, cv.height).data, k = N.viewZoom(), hr = p.radius * .884, R = hr * 1.2247449 * k;
      const c = N.project(p.x, p.y), core = N.project(p.x, p.y, -hr * .12 * 1.0606602), out = { lit: 0, astray: 0, offColour: 0, inCore: 0, embers: count(), R };
      for (let y = 0; y < cv.height; y++) for (let x = 0; x < cv.width; x++) {
        const i = (y * cv.width + x) * 4, a = d[i + 3]; if (a < 24) continue; out.lit++;
        if (Math.abs(x - c.x) > 3 * R || y < c.y - 4.5 * R || y > c.y + 2 * R) out.astray++;
        if (a > 96 && (d[i] < d[i + 1] - 3 || d[i + 1] < d[i + 2] - 3)) out.offColour++; // orange has red >= green >= blue
        if (Math.hypot(x - core.x, y - core.y) < R * .56 * .8) out.inCore++;
      }
      return out;
    };
    const rest = read(); N.input.targetWorld = { x: p.x - 320, y: p.y - 200 }; step(60); const moving = read(); N.input.targetWorld = null;
    return { rest, moving };
  });
  check('at rest the embers are drawn, all of them at the hole', seen.rest.lit > 60 && seen.rest.astray === 0 && seen.rest.embers > 0, `${seen.rest.lit} lit pixels for ${seen.rest.embers} embers, ${seen.rest.astray} away from the hole`);
  check('every lit pixel is orange to white, and the black core stays black', seen.rest.offColour === 0 && seen.rest.inCore === 0, `${seen.rest.offColour} of another colour, ${seen.rest.inCore} over the core`);
  check('nothing is left on screen once the hole is moving', seen.moving.lit === 0 && seen.moving.embers === 0, `${seen.moving.lit} lit pixels`);

  await browser.close();
  if (problems.length) console.error('Failed', problems); else console.log('Embers are looks only: they start at rest, stop on moving, make way for a swallow, and change nothing in the rules.');
  finish(problems);
})();
