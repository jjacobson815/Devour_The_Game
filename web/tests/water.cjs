// The Last Tide works only on the squares of its water that have something to do. This plays the level with scripted players and does the same water once more
// in the plain way, every square at every step: the same squares must be wet after every step. It also counts how many squares are worked on for one picture.
// Usage: node web/tests/water.cjs [seed ...]      (needs playwright; the players come from restless/)
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const MOST = 161013 * .6; // at commit 0ccafb42 every square was worked on: at most 161,822, 161,744 and 161,013 for one picture in these three games (seeds 7, 21 and 8), water step and packing of the shore together. The smallest of them counts
let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8'); const bad = [];
const swap = (a, b) => { if (html.split(a).length !== 2) throw new Error('Hook not found, update tests/water.cjs: ' + a.slice(0, 60)); html = html.replace(a, () => b); };
swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, threadSpot, at, onCoast, onMap, moonAt, COAST, TIDE, T: TUNING, usePower, SLOTS, soft01 }; window.squares = 0;\n  // Boot\n  resize();');
swap('requestAnimationFrame(loop);\n})();', '})();');
swap('  function stepWater(s, dt) {', '  function stepWater(s, dt) { plain(s, dt); stepWater_(s, dt); same(s); }\n  function stepWater_(s, dt) {');
swap('goal = Math.max(a < 6', 'goal = (squares++, 0) || Math.max(a < 6'); swap('i++) if (seen[j * n + i]) {', 'i++) if (squares++, seen[j * n + i]) {');
swap('    for (const q of edge) spread(q);', '    squares += edge.length + old.length; for (const q of edge) spread(q);');

const inside = () => {
  let own = null, of = null; window.found = { steps: 0, wrong: 0, first: null, high: 0, damp: 0 };
  // As it was before: every square, three times over
  window.plain = (s, dt) => {
    const t = s.tide, { n, cell, land, calm } = t, TIDE = N.TIDE, soft01 = N.soft01; if (of !== t) { of = t; own = { wet: t.wet.slice(), level: t.level.slice(), damp: t.damp.slice(), seen: new Uint8Array(n * n), pull: t.pull, line: [] }; }
    const { wet, level, damp, seen, line } = own, p = s.player, b = s.boss, over_ = s.status === 'won', held = t.hold; seen.fill(0); line.length = 0;
    for (let q = 0; q < n * n; q++) if (calm[q] && wet[q]) { seen[q] = 1; line.push(q); }
    let near = 1e9;
    for (let k = 0; k < line.length; k++) {
      const q = line[k], i = q % n, dx = i * cell - TIDE.HALF - p.x, dy = (q - i) / n * cell - TIDE.HALF - p.y, e = dx * dx + dy * dy; if (e < near) near = e;
      for (const [ok, r] of [[i, q - 1], [i < n - 1, q + 1], [q >= n, q - n], [q < n * n - n, q + n]]) if (ok && wet[r] && !seen[r]) { seen[r] = 1; line.push(r); }
    }
    let want = over_ ? 0 : TIDE.PULL[p.tier - 1] * (1 - soft01((Math.sqrt(near) - TIDE.WATER_NEAR) / (TIDE.WATER_FAR - TIDE.WATER_NEAR))); if (s.power && s.power.key === 'surge') want *= 1.25; own.pull += (want - own.pull) * (1 - Math.exp(-6 * dt));
    const moon = b.state === 'eaten' || over_ ? 0 : TIDE.MOON_PULL * (b.state === 'tipping' ? 1 - b.tipProgress : 1), up = 1 - Math.exp(-TIDE.RISE * dt), down = 1 - Math.exp(-TIDE.FALL * (over_ ? 2 : 1 - held) * dt), over = 1 - Math.exp(-TIDE.SPREAD * dt), dry = Math.exp(-dt / 9), R = TIDE.REACH[p.tier - 1] ** 2, M = TIDE.MOON_REACH * TIDE.MOON_REACH;
    for (let j = 0, q = 0; j < n; j++) for (let i = 0; i < n; i++, q++) {
      const x = i * cell - TIDE.HALF, y = j * cell - TIDE.HALF, a = ((x - p.x) ** 2 + (y - p.y) ** 2) / R, m = ((x - b.x) ** 2 + (y - b.y) ** 2) / M, goal = Math.max(a < 6 ? own.pull * Math.exp(-a) : 0, m < 6 ? moon * Math.exp(-m) : 0);
      if (wet[q]) {
        if (seen[q]) level[q] += (goal - level[q]) * (goal > level[q] ? up : down); else if (level[q] > TIDE.POOL) level[q] -= TIDE.SEEP * (1 - held) * dt;
        if (level[q] <= land[q]) wet[q] = 0;
      } else {
        let most = -1e9; for (const [ok, r] of [[i, q - 1], [i < n - 1, q + 1], [j, q - n], [j < n - 1, q + n]]) if (ok && seen[r] && level[r] > most) most = level[r];
        if (most < -1e8) level[q] += (land[q] - TIDE.STEP_UP - level[q]) * over; else { level[q] += (Math.min(most, goal) - level[q]) * over; if (level[q] > land[q]) wet[q] = 1; }
      }
      damp[q] = wet[q] ? 1 : damp[q] * dry;
    }
  };
  window.same = s => { const t = s.tide, f = found; f.steps++; let wrong = Math.abs(t.pull - own.pull) > 1e-9;
    for (let q = 0; q < t.n * t.n; q++) { if (t.wet[q] !== own.wet[q] || t.seen[q] !== own.seen[q]) { wrong = true; f.first ??= { step: f.steps, at: +s.timeElapsed.toFixed(2), square: q, wet: [own.wet[q], t.wet[q]], seen: [own.seen[q], t.seen[q]], level: [own.level[q], t.level[q]], land: t.land[q] }; } f.high = Math.max(f.high, Math.abs(t.level[q] - own.level[q])); f.damp = Math.max(f.damp, Math.abs(t.damp[q] - own.damp[q])); } f.wrong += wrong; };
  window.play = seed => {
    let r = seed; Math.random = () => (r = Math.imul(1664525, r) + 1013904223 >>> 0) / 4294967296; N.restartGame(false, 'tide'); const s = N.s, t = s.tide, drive = steer(s), wants = seed % 2 ? [...N.SLOTS] : []; let worst = 0, sum = 0, pictures = 0, after = 0; Object.assign(found, { steps: 0, wrong: 0, first: null, high: 0, damp: 0 });
    for (let i = 1; i < 60 * 300 && after < 240; i++) {
      if (s.status === 'playing') drive(s, i); else after++;
      if (s.player.tier >= 2 && wants.length && !s.power && i % 300 === 0) { s.bank[wants[0]] = 1; if (N.usePower(s, wants[0])) wants.shift(); }
      squares = 0; N.update(1 / 60); if (squares) squares += t.line.length;
      for (let z = 0; z < t.stale.length; z++) if (t.stale[z]) { squares += Math.min(8, t.n - z % t.strips * 8); t.stale[z] = 0; } // what drawShore packs for this picture
      worst = Math.max(worst, squares); sum += squares; pictures++;
    }
    return { seed, status: s.status, seconds: Math.round(s.timeElapsed), worst, mean: Math.round(sum / pictures), powers: 3 - wants.length, ...found };
  };
};

(async () => {
  const browser = await chromium.launch(), seeds = process.argv.length > 2 ? process.argv.slice(2).map(Number) : [7, 21, 8];
  const one = async () => { for (let seed; (seed = seeds.shift()) !== undefined;) {
    const page = await browser.newPage(); page.on('pageerror', e => bad.push(e.message)); await page.route('**/*', r => r.abort()); await page.setContent(html); await page.evaluate(inside); await page.addScriptTag({ content: require('./players.cjs') + '\n' + fs.readFileSync(path.join(__dirname, 'restless', 'steer.js'), 'utf8') });
    const g = await page.evaluate(seed => play(seed), seed); await page.close();
    const check = (what, ok, more) => { did(); console.log(ok ? 'ok  ' : 'BAD ', `seed ${seed}: ${what}`, JSON.stringify(more)); if (!ok) bad.push(what); };
    check('the same squares are wet after every step as when every square is worked on', g.status === 'won' && g.steps > 1500 && !g.wrong, { status: g.status, seconds: g.seconds, steps: g.steps, wrong: g.wrong, first: g.first, heightsDifferBy: g.high, dampBy: g.damp });
    check('at most 60% of the squares it took before are worked on for one picture', g.worst <= MOST, { most: g.worst, onAverage: g.mean, allowed: Math.floor(MOST) });
  } };
  await Promise.all([one(), one(), one()]); await browser.close(); console.log(bad.length ? 'Failed: ' + bad.join('; ') : 'All good'); finish(bad);
})();
