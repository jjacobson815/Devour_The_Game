// The wide Deep Sea: the hole grows five times as wide, creatures have ranks, and a lantern ray may be hunted. See RANKS and WIDE in src.html.
// Usage: node web/tests/ranks.cjs      (needs playwright)
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8'); const bad = [], check = (what, ok, more = '') => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, more === '' ? '' : JSON.stringify(more)); if (!ok) bad.push(what); };
  const swap = (a, b) => { if (html.split(a).length !== 2) throw new Error('Hook not found, update tests/ranks.cjs: ' + a.slice(0, 60)); html = html.replace(a, () => b); };
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, T: TUNING, threadSpot, usePower, RANKS, WIDE, SLOTS, rayRound };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), open = async () => { const page = await browser.newPage(); page.on('pageerror', e => bad.push(e.message)); await page.route('**/*', r => r.abort()); await page.setContent(html); await page.evaluate(require('./players.cjs')); return page; };
  const page = await open(), run = (f, a) => page.evaluate(f, a);
  await run(() => {
    window.size = (s, k) => { const p = s.player; Object.assign(p, { tier: k, mass: s.steps[k - 1] + 1, radius: s.radii[k - 1], targetRadius: s.radii[k - 1] }); s.swelled = s.timeElapsed; };
    window.stay = (s, sec) => { const at = { x: s.player.x, y: s.player.y }; for (let i = 0; i < 60 * sec; i++) { N.input.targetWorld = { ...at }; N.update(1 / 60); } };
    window.eat = (s, o) => { const p = s.player; for (let i = 0; i < 600 && o.state !== 'eaten'; i++) { p.x = o.x; p.y = o.y; N.input.targetWorld = { x: o.x, y: o.y }; N.update(1 / 60); } return o.state === 'eaten'; };
  });

  // 1) What the ranks look like in numbers: bigger within a kind, and still smaller than the next size's plain ones
  const kinds = await run(() => { N.restartGame(false, 'deep'); const o = N.s.objects.filter(o => o.shy), of = (tier, rank) => o.filter(q => q.tier === tier && q.rank === rank).map(q => [q.radius, q.mass]); return [2, 3].map(t => [of(t), of(t, 'magic'), of(t, 'rare')]); });
  check('in both kinds of herd animal some are of a higher rank, most are plain, and each rank is bigger and worth more', kinds.every(([a, b, c]) => a.length > b.length + c.length && b.length >= 2 && c.length >= 1 && b.every(q => q[0] > a[0][0] * 1.15 && q[1] > a[0][1]) && c.every(q => q[0] > b[0][0] * 1.1 && q[1] > b[0][1])), kinds.map(k => k.map(l => [l.length, +l[0][0].toFixed(1)])));
  check('and even the biggest of one size stays smaller than a plain one of the next', kinds[0][2][0][0] < kinds[1][0][0][0]);

  // 2) A new size: the hole swells, the picture waits, then it draws back
  const grow = await run(() => { N.restartGame(false, 'deep'); const s = N.s, p = s.player; stay(s, 2); const z0 = s.camera.zoom, r0 = p.radius; s.objects.length = 0; s.objects.push({ ...{ isBile: false, state: 'idle', tipProgress: 0, tipAngle: 0, tipDirX: 0, tipDirY: 0, wobblePhase: 0, wobbleAmp: 0, phase: 0, kind: 'crumb', highlight: '#fff', color: '#fff' }, id: 1, x: p.x, y: p.y, z: 0, startX: p.x, startY: p.y, radius: 10, height: 8, tier: 1, mass: s.steps[1] + 1 }); s.schools = [];
    let i = 0; for (; i < 120 && p.tier === 1; i++) stay(s, 1 / 60); stay(s, .8); const a = [p.radius / r0, s.camera.zoom / z0]; stay(s, 4); return { tier: p.tier, swelled: a, later: s.camera.zoom / z0 }; });
  check('on a new size the hole swells first while the picture holds still, and only then the picture draws back', grow.tier === 2 && grow.swelled[0] > 1.5 && Math.abs(grow.swelled[1] - 1) < .03 && grow.later < .83, grow);

  // 3) The lantern ray
  const ray = await run(() => { N.restartGame(false, 'deep'); const s = N.s, p = s.player; stay(s, 3); const early = Boolean(s.ray); size(s, 2); s.objects = s.objects.filter(o => o.isBossAnchor || o.isBossVesicle); s.schools = []; const at = { x: p.x, y: p.y }; stay(s, 3); const from = s.ray && Math.hypot(s.ray.o.x - p.x, s.ray.o.y - p.y), low = [];
    let near = 1e9, ate = 0; for (let i = 0; i < 60 * 8; i++) { stay(s, 1 / 60); near = Math.min(near, Math.hypot(s.ray.o.x - p.x, s.ray.o.y - p.y)); } const high = s.ray.o.lift, wide = s.ray.o.radius / p.radius;
    for (let i = 0; i < 60 * 45; i++) { stay(s, 1 / 60); if (i % 30 === 0) low.push([s.ray.o.x, s.ray.o.y]); } const at0 = low.slice(20), back = Math.min(...at0.map(q => Math.hypot(q[0] - low[4][0], q[1] - low[4][1]))), side = low.map(q => (q[1] - q[0]) * Math.SQRT1_2);
    return { early, from: Math.round(from), near: Math.round(near), high: Math.round(high), wide: +wide.toFixed(1), idle: s.ray.o.state, lights: s.ray.lights.length, back: Math.round(back), side: Math.round(Math.min(...side.slice(6).map(Math.abs))), boss: Math.round(Math.min(...N.rayRound().pts.map(q => Math.hypot(q.x - s.boss.x, q.y - s.boss.y)))) }; });
  check('it comes at Size 2, not before, and passes right over the hole, high up, bigger than the hole and not to be eaten', !ray.early && ray.from > 250 && ray.near < 60 && ray.high > 80 && ray.wide > 1.4 && ray.idle === 'idle', ray); check('  it leaves lights on its way, comes round again, and keeps well off the way to the boss', ray.lights > 10 && ray.back < 80 && ray.side > 300 && ray.boss > 900);
  const hunt = await run(() => { const r = {}; N.restartGame(false, 'deep'); const s = N.s, p = s.player; s.objects = s.objects.filter(o => o.isBossAnchor || o.isBossVesicle); s.schools = []; size(s, 2); stay(s, 14); size(s, 3); const o = s.ray.o; let i = 0, home = null;
    for (; i < 60 * 40 && o.state !== 'eaten'; i++) { const y = s.ray, q = N.WIDE && y.way.pts, k = Math.floor(((y.along + .45 * Math.hypot(o.x - p.x, o.y - p.y)) % y.way.length) / y.way.length * q.length), a = Math.hypot(o.x - p.x, o.y - p.y) < 260 ? o : q[k]; N.input.targetWorld = { x: a.x, y: a.y }; N.update(1 / 60); }
    r.eaten = o.state === 'eaten'; r.seconds = Math.round(i / 60); r.marked = s.marked; const fry = s.objects.filter(q => q.spill); r.fry = fry.length; stay(s, .5); r.still = fry.filter(q => q.state === 'idle').length; stay(s, 2); r.apart = Math.round(Math.min(...fry.filter(q => q.state === 'idle').map(q => Math.hypot(q.x - p.x, q.y - p.y) - p.radius))); r.worth = +((o.mass + fry.reduce((m, q) => m + q.mass, 0)) / (s.steps[3] - s.steps[2])).toFixed(2);
    N.restartGame(false, 'deep'); r.again = N.s.marked; return r; });
  check('at Size 3 it can be caught by cutting it off; its light sets a school free that is worth a good part of the last growth', hunt.eaten && hunt.seconds < 30 && hunt.fry === 10 && hunt.still === 10 && hunt.worth > .35 && hunt.worth < .8, hunt); check('  and it leaves its mark on the hole, but not beyond a restart', hunt.marked === true && hunt.again === false);
  const on = await run(() => { N.restartGame(false, 'deep'); const s = N.s; s.marked = true; N.restartGame(true, 'tide', true); const there = N.s.marked; N.restartGame(false, 'tide'); const again = N.s.marked; N.restartGame(false, 'deep'); return [there, again, N.s.marked]; }); check('  the mark goes along to the next place, stays there after a restart, and is gone in a new run', JSON.stringify(on) === '[true,true,false]', on);

  // 4) What the other two ranks leave behind
  const left = await run(() => { const r = {}, get = (rank, bank) => { N.restartGame(false, 'deep'); const s = N.s, p = s.player; size(s, 2); s.bank = { ...bank }; const o = s.objects.find(o => o.rank === rank && o.tier === 2); s.objects = [o]; s.schools = []; s.streams = []; s.threads = []; eat(s, o); return s; };
    const pace = s => { const p = s.player; p.x = p.y = 0; let most = 0, end = 0; for (let i = 0; i < 60 * 6; i++) { if (i % 60 === 0) p.x = p.y = 0; N.input.targetWorld = { x: p.x + 400, y: p.y }; N.update(1 / 60); most = Math.max(most, Math.hypot(p.vx, p.vy)); end = Math.hypot(p.vx, p.vy); } return [Math.round(most), Math.round(end)]; };
    r.magic = pace(get('magic', {})); r.magicBank = N.s.bank; r.rare = get('rare', { horizon: 2, time: 0, surge: 1 }).bank; r.full = { ...get('rare', { horizon: 3, time: 3, surge: 3 }).bank }; r.fullOn = Boolean(N.s.power); return r; });
  check('a magic one speeds the hole along for a moment, like a current, and then no longer', left.magic[0] > left.magic[1] * 1.35, left.magic); check('a rare one leaves the power-up you have fewest of', JSON.stringify(left.rare) === '{"horizon":2,"time":1,"surge":1}', left.rare); check('  and with no room, none, and nothing goes off', JSON.stringify(left.full) === '{"horizon":3,"time":3,"surge":3}' && !left.fullOn);

  // 5) Whole games, with and without them
  const jobs = [['clever', 3], ['clever', 6], ['rush', 3], ['clever', 3, true], ['rush', 6, true]], games = await Promise.all(jobs.map(async job => { const q = await open(); const g = await q.evaluate(([who, seed, plain]) => {
    let r = seed; Math.random = () => (r = Math.imul(1664525, r) + 1013904223 >>> 0) / 4294967296; N.restartGame(false, 'deep'); const s = N.s, p = s.player, go = players[who](), w0 = p.radius; let i = 0, most = 0; if (plain) s.objects = s.objects.filter(o => !o.rank);
    for (; i < 60 * 300 && s.status === 'playing'; i++) { if (plain && s.ray) s.ray.o.shut = true, s.ray.o.tier = 9; go(s, i); N.update(1 / 60); most = Math.max(most, p.radius); } return { who, plain, status: s.status, seconds: Math.round(s.timeElapsed), wide: +(most / w0).toFixed(2), ranks: s.byRank || {} }; }, job); await q.close(); return g; }));
  check('whole games are won in under five minutes, also by whoever leaves every ranked creature and the ray alone', games.every(g => g.status === 'won' && g.seconds < 300) && games.filter(g => g.plain).every(g => !Object.keys(g.ranks).length), games); check('  and the hole ends about five times as wide as it began', games.every(g => g.wide > 4.7 && g.wide <= 5.01));
  await browser.close(); console.log(bad.length ? 'Failed: ' + bad.join('; ') : 'All good'); finish(bad);
})();
