// Plays The Last Tide, the third place, with scripted players, without its picture, at 60 steps a second, and checks its rules. About a minute.
// Usage: node web/tests/tide.cjs [--usual] [seed ...]   --usual: on the smaller map, TUNING.WIDE_TIDE off   (needs playwright)
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8');
  const swap = (a, b) => { if (!html.includes(a)) throw new Error('Hook not found, update tests/tide.cjs: ' + a.slice(0, 50)); html = html.replace(a, () => b); };
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, inland, across, onCoast, onMap, moonAt, TIDE, COAST, T: TUNING, usePower };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  if (process.argv.includes('--usual')) swap('WIDE_TIDE: true,', 'WIDE_TIDE: false,');
  const browser = await chromium.launch(), bad = [];
  const player = () => {
    const far = (a, b) => Math.hypot(a.x - b.x, a.y - b.y), at = (d, v) => N.onCoast(d, v);
    const depth = (s, q) => N.onMap(s.tide, s.tide.level, q.x, q.y) - N.onMap(s.tide, s.tide.land, q.x, q.y);
    // seed 0 takes the best food at every moment; others start elsewhere and steer less well. `lazy` never does more than glide at the nearest thing that fits
    window.playTide = (seed, lazy) => {
      N.restartGame(false, 'tide'); const s = N.s, p = s.player, b = s.boss, sizes = [], byKind = {}, stuck = [], stay = 0; let r = seed * 7919 + 1, aim = null, idle = 0, last = 0, was = 0, lead = null, ripe = null;
      const rnd = () => (r = (r * 16807) % 2147483647) / 2147483647, v = () => N.T.BASE_MOVE_SPEED + (p.tier - 1) * N.T.SPEED_PER_TIER_BONUS; for (let i = 0; i < 9; i++) rnd();
      if (seed) { p.x += (rnd() - .5) * 200; p.y += (rnd() - .5) * 200; for (let i = rnd() * 600; i > 0; i--) N.update(1 / 60); }
      const t0 = s.timeElapsed, eaten = new Set();
      for (let i = 0; i < 60 * (lazy ? 200 : 420) && s.status === 'playing'; i++) {
        sizes[p.tier - 1] ??= +(s.timeElapsed - t0).toFixed(1); const can = o => o.state === 'idle' && !o.shut && !(o.wild && o.quiet) && o.tier <= p.tier + (p.over || 0);
        if (b.state === 'vulnerable') { ripe ??= +(s.timeElapsed - t0).toFixed(1); // to where the moon will be by the time the hole gets there
          let to = b; if (!lazy) for (let t = 0; t < 14; t += .2) { const q = N.moonAt(b.round + b.pace * t / 620); if (far(q, p) < v() * t) { to = q; break; } } N.input.targetWorld = { x: to.x, y: to.y };
        } else if (i % 15 === 0) {
          let best = null, most = 0; for (const o of s.objects) if (can(o)) { const w = lazy ? 1 / (far(o, p) + 1) : o.mass / (far(o, p) / v() + (o.alive ? 2 : .5)) * (o === aim ? 1.3 : 1); if (w > most) { most = w; best = o; } }
          aim = best; let to = best;
          if (!lazy) { // bring water to what lies stranded, when that promises more
            const L = N.COAST.lagoons.map((q, k) => ({ k, spot: at(18, q.at[1] + 10), left: s.objects.filter(o => o.kind === 'boat' && o.fleet === k && o.state === 'idle') })).filter(q => q.left.length), I = N.COAST.inlets.map((path, k) => ({ path, left: s.objects.filter(o => o.inlet === k && o.state === 'idle') })).filter(q => q.left.length);
            const go = []; if (p.tier >= 2) for (const q of L) if (q.left.every(o => o.shut)) go.push({ spot: q.spot, worth: q.left.reduce((m, o) => m + o.mass, 0) / (far(q.spot, p) / v() + 5) });
            if (p.tier >= 3) for (const q of I) if (q.left.some(o => o.shut)) { let spot = null; for (let t = 0; t <= 1; t += .04) { const n = q.path.length - 1, j = Math.min(n - 1, Math.floor(t * n)), f = t * n - j, w = at(q.path[j][0] + (q.path[j + 1][0] - q.path[j][0]) * f, q.path[j][1] + (q.path[j + 1][1] - q.path[j][1]) * f); if (!spot || depth(s, w) > 1) spot = w; else break; } go.push({ spot, worth: q.left.reduce((m, o) => m + o.mass, 0) / (far(spot, p) / v() + 8) }); }
            if (p.tier >= 4) for (const m of s.tide.mouths) if (!m.open && m.o.state === 'idle') { const spot = at(...m.at(-20)); go.push({ spot, worth: !s.tide.freed && p.mass >= s.steps[4] ? 1e9 / (far(spot, p) + 1) : m.o.mass / (far(spot, p) / v() + 3) }); } // draw its sea over the sill to a city on the sand
            for (const g of go) if (g.worth > most) { most = g.worth; to = g.spot; }
          }
          if (to) { const e = seed ? (rnd() - .5) * .35 : 0, dx = to.x - p.x, dy = to.y - p.y; N.input.targetWorld = { x: p.x + dx - dy * e, y: p.y + dy + dx * e }; }
        }
        for (const k in s.bank) N.usePower(s, k); N.update(1 / 60); for (const o of s.objects) if (o.state === 'eaten' && !eaten.has(o)) { eaten.add(o); (byKind[p.tier] ||= {})[o.kind] = (byKind[p.tier][o.kind] || 0) + 1; }
        if (s.eatenCount !== was) { was = s.eatenCount; last = s.timeElapsed; } idle = Math.max(idle, s.timeElapsed - last);
        for (const o of s.objects) if (o.state === 'idle' && !(Math.max(Math.abs(o.x), Math.abs(o.y)) < N.TIDE.HALF)) throw new Error(o.kind + ' left the board');
      }
      const end = +(s.timeElapsed - t0).toFixed(1); return { seed, lazy, status: s.status, seconds: end, starts: sizes, ripe, mass: Math.round(p.mass), eaten: s.eatenCount, longestWithoutFood: +idle.toFixed(1), powers: (s.remnants || []).map(q => q.key + (q.taken !== undefined ? '+' : '')).join(' '), byKind };
    };
  };
  // A school follows the flood over a sandbar; when the hole draws off, it is cut off in the pool behind, and can be scooped up
  const trap = () => {
    N.restartGame(false, 'tide'); const s = N.s, p = s.player, go = (d, v, sec) => { for (let i = 0; i < sec * 60; i++) { N.input.targetWorld = N.onCoast(d, v); N.update(1 / 60); } }, fish = s.objects.filter(o => o.kind === 'sprat' && N.across(o.x, o.y) > -250 && N.across(o.x, o.y) < 100);
    Object.assign(p, N.onCoast(-230, -190), { tier: 2, mass: 120, radius: N.T.HOLE_RADIUS_BY_TIER[1], targetRadius: N.T.HOLE_RADIUS_BY_TIER[1] }); s.boss.round = 1.5; go(20, -150, 2); go(25, -150, 4); go(-160, -90, 3);
    const cut = fish.filter(o => o.cut > 0).length, before = fish.filter(o => o.state !== 'idle').length; for (let i = 0; i < 300; i++) { const left = fish.filter(o => o.state === 'idle' && o.cut > 0).sort((a, b) => Math.hypot(a.x - p.x, a.y - p.y) - Math.hypot(b.x - p.x, b.y - p.y))[0]; if (left) N.input.targetWorld = { x: left.x, y: left.y }; N.update(1 / 60); } /* five seconds, always at the nearest one that is cut off */ return { trap: true, school: fish.length, cut, scooped: fish.filter(o => o.state !== 'idle').length - before };
  };
  // The river mouths: an ordinary drag, from the sea up to its shore and back, sets each city afloat, twice in a row, without a power-up; it stays afloat when the hole has left; and until
  // one floats the moon is out of reach, however much the hole has eaten
  const mouths = () => {
    const start = full => { N.restartGame(false, 'tide'); const s = N.s, p = s.player, r = N.T.HOLE_RADIUS_BY_TIER[3]; Object.assign(p, { tier: 4, mass: full ? s.steps[4] + 5 : s.steps[3] + 20, radius: r, targetRadius: r }); s.remnants = []; return s; };
    const go = (s, q, sec) => { for (let i = 0; i < 60 * sec; i++) { s.remnants = []; N.input.targetWorld = q; N.update(1 / 60); } }, spot = (m, far, side) => { const q = m.at(far); return N.onCoast(q[0] - m.u[1] * side, q[1] + m.u[0] * side); }, deep = (s, q) => N.onMap(s.tide, s.tide.level, q.x, q.y) - N.onMap(s.tide, s.tide.land, q.x, q.y);
    const count = start().tide.mouths.length, freed = [], stays = [];
    for (let i = 0; i < count; i++) for (const side of [-50, 50]) { const s = start(), m = s.tide.mouths[i]; Object.assign(s.player, spot(m, -110, 0)); const before = m.o.afloat || !m.o.shut; go(s, spot(m, -20, side), 1.6); freed.push(!before && s.tide.freed === 1 && m.o.afloat); }
    for (let i = 0; i < count; i++) { const s = start(), m = s.tide.mouths[i]; m.o.tier = 9; /* too big to come along */ Object.assign(s.player, spot(m, -60, 0)); go(s, spot(m, -60, 0), 2.5); Object.assign(s.player, N.onCoast(-1300, 0)); go(s, N.onCoast(-1300, 0), 25); stays.push([m.o.afloat, +deep(s, N.onCoast(...m.sill)).toFixed(1), +deep(s, N.onCoast(...m.city)).toFixed(1)]); }
    const s = start(true); s.objects.length = 0; Object.assign(s.player, N.onCoast(-900, 0)); go(s, N.onCoast(-900, 0), 5); const aloft = s.boss.state, m = s.tide.mouths[0]; go(s, { x: s.boss.x, y: s.boss.y }, 8); const still = s.boss.state + ' ' + s.status;
    const z = start(true), k = z.tide.mouths[0]; Object.assign(z.player, spot(k, -110, 0)); go(z, spot(k, -20, 0), 2); return { count, freed, stays, aloft, still, then: z.boss.state };
  };
  const run = async (what, ...args) => { const page = await browser.newPage(); page.on('pageerror', e => bad.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html); await page.evaluate(player); await page.evaluate(`window.trap = ${trap}; window.mouths = ${mouths}`); const got = await page.evaluate(([w, a]) => window[w](...a), [what, args]); await page.close(); return got; };
  const seeds = process.argv.slice(2).filter(a => a !== '--usual').map(Number), list = seeds.length ? seeds.map(q => [q, false]) : [[0, false], [1, false], [2, false], [0, true]];
  for (const r of await Promise.all(list.map(([q, lazy]) => run('playTide', q, lazy)))) { did(); console.log(JSON.stringify(r)); if (r.lazy ? r.starts.length < 3 : r.status !== 'won') bad.push(`seed ${r.seed}${r.lazy ? ' lazy' : ''} did not get far enough`); } // whoever never moves the water stays at Size 3: that is what this place is about
  const tries = await Promise.all(Array.from({ length: 10 }, () => run('trap'))), mean = k => tries.reduce((n, q) => n + q[k], 0) / tries.length, t = { trap: 'mean of 10', cut: mean('cut'), scooped: mean('scooped'), each: tries.map(q => q.cut + '/' + q.scooped).join(' ') }; did(); console.log(JSON.stringify(t)); if (t.cut < 3 || t.scooped < 3 || tries.some(q => !q.scooped)) bad.push('draining a pool does not catch the school');
  if (!process.argv.includes('--usual')) { const m = await run('mouths'), say = (what, ok) => { did(); console.log(ok ? 'ok  ' : 'BAD ', what); if (!ok) bad.push(what); }; console.log(JSON.stringify(m));
    say('an ordinary drag sets the city of each river mouth afloat, twice in a row', m.count === 3 && m.freed.length === 6 && m.freed.every(Boolean)); say('it stays afloat, and the way through the sill stays open, when the hole has long gone', m.stays.length === 3 && m.stays.every(q => q[0] && q[1] > 6 && q[2] > 9));
    say('with a full bar and no city afloat the moon stays out of reach', m.aloft === 'aloft' && m.still === 'aloft playing'); say('and comes into reach with the first city', m.then === 'vulnerable'); }
  await browser.close(); console.log(bad.length ? 'Failed: ' + bad.join('; ') : 'All good'); finish(bad);
})();
