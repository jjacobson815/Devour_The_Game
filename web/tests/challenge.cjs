// CHALLENGE 'normal': does watching, planning and moving well pay, and is it always fair?
// 1) prey: what a rush, a slow approach, cutting it off and cornering it each bring in  2) both bosses' habits
// 3) both players from many different starts: nobody gets stuck, and no creature jitters, leaves the playable area or piles up at its edge
// Usage: node web/tests/challenge.cjs [page.html] [--runs 20]
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const args = process.argv.slice(2), at = args.indexOf('--runs'), RUNS = at < 0 ? 20 : +args.splice(at, 2)[1];
const file = path.resolve(args[0] || path.join(__dirname, '..', 'index.html'));
(async () => {
  const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found, update challenge.cjs: ' + a.slice(0, 50)); return s.replace(a, () => b); };
  let html = fs.readFileSync(file, 'utf8');
  html = swap(swap(html, 'WIDE_HOST: true,', 'WIDE_HOST: false,'), 'WIDE_TIDE: true,', 'WIDE_TIDE: false,');
  html = swap(html, 'WIDE_DEEP: true,', 'WIDE_DEEP: false,'); // the measured rules are laid out for Deep Sea's usual map
  html = swap(html, '  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, T: TUNING, threadSpot };\n  // Boot\n  resize();');
  html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), page = await browser.newPage(), bad = [], check = (what, ok, got = '') => { did(); console.log(`${ok ? 'ok  ' : 'BAD '}  ${what}${got === '' ? '' : ': ' + got}`); if (!ok) bad.push(what); };
  page.on('pageerror', e => bad.push(e.message));
  await page.route('**/three.min.js', r => r.abort()); await page.setContent(html); await page.evaluate(require('./players.cjs'));

  // 1) One school, or one shy creature, alone on an empty board. Caught, and after how long, from six moments of its beat
  await page.evaluate(() => {
    window.alone = (level, size, how, place) => { let caught = 0, seconds = 0; const N0 = 6, limit = size === 1 ? 3 : 9;
      for (let k = 0; k < N0; k++) {
        N.restartGame(false, level); const s = N.s, p = s.player, c = size === 1 ? s.schools[0] : null, m = c ? null : s.objects.find(o => o.shy && o.tier === size), list = c ? c.fish.slice() : [m];
        s.objects = [...list]; s.schools = c ? [c] : []; s.streams = []; s.mucusPatches = []; s.boss.state = 'eaten'; p.tier = size; p.radius = p.targetRadius = N.T.HOLE_RADIUS_BY_TIER[size - 1];
        const cx = place === 'edge' ? 545 : 0, home = c ? c.home : m.shy.home, dx = cx - home.x, dy = -home.y; home.x += dx; home.y += dy; if (c) { c.x += dx; c.y += dy; c.beat = 30; } for (const o of list) { o.x += dx; o.y += dy; }
        p.x = p.y = -600; N.input.targetWorld = null; for (let i = 0; i < 60 + k * 41; i++) N.update(1 / 60);
        const mid = () => { const l = list.filter(o => o.state === 'idle'); return { x: l.reduce((a, o) => a + o.x / l.length, 0), y: l.reduce((a, o) => a + o.y / l.length, 0) }; }, q0 = mid(), h = c ? c.heading : m.heading, a = how === 'ahead' ? h : how === 'behind' ? h + Math.PI : Math.PI;
        p.x = q0.x + Math.cos(a) * 320; p.y = q0.y + Math.sin(a) * 320; p.vx = p.vy = 0; let t = 0;
        while (t < limit && list.some(o => o.state === 'idle')) { const q = mid(), near = list.filter(o => o.state === 'idle').reduce((b, o) => players.far(o, p) < players.far(b, p) ? o : b, list.find(o => o.state === 'idle'));
          if (how === 'slow' && players.far(near, p) < p.radius + 190) players.creep(s, q.x, q.y, (N.T.ALARM_PACE[0] - .04) * players.V(s)); else if (how === 'hops' && players.far(near, p) < p.radius + 190) { if (Math.round(t * 60) % 20 === 0) { const d = players.far(q, p) || 1, k = Math.min(45, d) / d; players.go(p.x + (q.x - p.x) * k, p.y + (q.y - p.y) * k); } } else if (how === 'slow' || how === 'hops') players.go(q.x, q.y); else players.go(near.x, near.y); N.update(1 / 60); t += 1 / 60; }
        caught += list.filter(o => o.state !== 'idle').length / N0; seconds += t / N0;
      } N.input.targetWorld = null; return { caught, seconds }; };
  });
  const prey = async (...a) => page.evaluate(a => alone(...a), a), n1 = x => x.toFixed(1);
  { const [chase, slow, cut, edge] = [await prey('reef', 1, 'behind'), await prey('reef', 1, 'slow'), await prey('reef', 1, 'ahead'), await prey('reef', 1, 'rush', 'edge')];
    check('a school, three seconds from 320 away: slowly, cut off or against the edge brings in far more than chasing it', Math.min(slow.caught, cut.caught) >= chase.caught * 1.6 && edge.caught >= chase.caught * 1.3, `of 8, chased ${n1(chase.caught)}, slowly ${n1(slow.caught)}, cut off ${n1(cut.caught)}, against the edge ${n1(edge.caught)}`); }
  for (const size of [2, 3]) { const [rush, slow, edge] = [await prey('deep', size, 'behind'), await prey('deep', size, 'slow'), await prey('deep', size, 'rush', 'edge')];
    check(`a shy creature of size ${size}: chasing it works but takes longest`, rush.caught > .99 && slow.seconds < rush.seconds - .3 && edge.seconds < rush.seconds - .3, `chased ${n1(rush.seconds)} s, slowly ${n1(slow.seconds)} s, against the edge ${n1(edge.seconds)} s`); }
  { const r = await page.evaluate(() => { N.restartGame(false, 'reef'); const s = N.s, p = s.player, m = s.objects.find(o => o.shy && o.tier === 3); s.objects = [m]; s.schools = []; p.x = m.x > 0 ? m.x - 300 : m.x + 300; p.y = m.y; const modes = new Set(); for (let i = 0; i < 150; i++) { players.go(m.x, m.y); N.update(1 / 60); modes.add(m.shy.mode); } return [...modes].join(); });
    check('a creature too big to eat takes no notice', r === 'graze', r); }

  { const r = [await prey('reef', 1, 'hops'), await prey('reef', 1, 'behind'), await prey('deep', 2, 'hops'), await prey('deep', 2, 'behind')]; // what a hand can do: a click close ahead, three times a second
    check('coming in short clicks pays as well', r[0].caught >= r[1].caught * 1.6 && r[2].seconds < r[3].seconds, `of a school in three seconds ${n1(r[0].caught)}, chased ${n1(r[1].caught)}; a shy creature ${n1(r[2].seconds)} s, chased ${n1(r[3].seconds)} s`); }
  { const r = await page.evaluate(() => ['reef', 'deep'].map(level => { N.restartGame(false, level); const s = N.s, p = s.player; let i = 0; for (; i < 60 * 90 && p.tier === 1; i++) { let b = null; for (const o of s.objects) if (players.fits(s, o) && !o.alive && (!b || players.far(o, p) < players.far(b, p))) b = o; if (!b) break; players.go(b.x, b.y); N.update(1 / 60); } return { level, size: p.tier, seconds: Math.round(i / 60), mass: Math.round(p.mass), of: s.steps[1] }; }));
    // The Host is longer, and wants a few creatures caught as well
    check('food that keeps still is enough to outgrow size 1, or nearly so in The Host', r.every(q => q.size > 1 || q.level === 'reef' && q.mass >= q.of * .75), JSON.stringify(r)); }

  // 2) The bosses
  const g = await page.evaluate(() => { N.restartGame(false, 'reef'); const s = N.s, p = s.player, b = s.boss, out = {}; s.objects = s.objects.filter(o => o.isBossAnchor || o.isBossVesicle); s.schools = []; p.tier = 2; p.radius = p.targetRadius = 40;
    const two = s.objects.filter(o => o.isBossAnchor && o.tier === 2), hold = (a, r, n) => { for (let i = 0; i < n; i++) { players.go(b.x + Math.cos(a) * r, b.y + Math.sin(a) * r); N.update(1 / 60); } }; p.x = b.x + 260; p.y = b.y + 260;
    hold(.87, 230, 240); out.covered = two.every(o => o.covered); hold(.87, 122, 120); out.held = two.every(o => o.state === 'idle'); // sitting right there brings nothing
    hold(.87, 230, 60); hold(.87 + Math.PI, 200, 200); out.open = two.filter(o => !o.covered).length; let i = 0; for (; i < 600 && two[0].state === 'idle'; i++) { players.go(two[0].x, two[0].y); N.update(1 / 60); } out.back = +(i / 60).toFixed(1); return out; });
  check('the first boss: its company covers the anchors where you come from, and drawing it away opens them', g.covered && g.held && g.open === 2 && g.back < 2, JSON.stringify(g));
  const t = await page.evaluate(() => { const go = follow => { N.restartGame(false, 'deep'); const s = N.s, p = s.player, th = s.threads.find(t => t.o.tier === 2 && !t.o.stream), o = th.o; s.objects = s.objects.filter(q => q.isBossAnchor); s.schools = []; p.tier = 2; p.radius = p.targetRadius = 40;
      const q = follow ? N.threadSpot(s, th, .3) : { x: o.x + 200, y: o.y + 60 }; p.x = q.x; p.y = q.y; let i = 0; for (; i < 60 * 12 && o.state === 'idle'; i++) { const w = follow && o.shut ? N.threadSpot(s, th, Math.min(1, th.at + .15)) : o; players.go(w.x, w.y); N.update(1 / 60); } return +(i / 60).toFixed(1); }; return { straight: go(false), along: go(true) }; });
  check('the Siphonophore: an anchor stays shut to who only goes and waits there, and opens to who follows its thread', t.straight >= 12 && t.along < 5, `waiting ${t.straight} s and still shut, along the thread ${t.along} s`);

  // 3) Many starts
  await page.evaluate(() => { window.watch = () => { const was = new Map(), w = { out: 0, turn: 0, jerk: 0, flips: 0, fast: 0, edge: 0, edgeFor: 0, steps: 0 };
    return { w, each: s => { const p = s.player; w.steps++; let atEdge = 0;
      for (const o of s.objects) { if (!(o.alive || o.guard) || o.mode || o.shy && o.shy.mouth || o.chain || o.lamp || o.state !== 'idle') { // (The Host's burrowers, chain and spores have ways of their own: host.cjs; its sprinters: chase.cjs)
          was.delete(o); continue; }
        const q = was.get(o), v = { x: o.x, y: o.y, h: o.heading }; was.set(o, v); const m = Math.max(Math.abs(o.x), Math.abs(o.y)); w.out = Math.max(w.out, m); if (m > 585) atEdge++;
        if (!q) continue; v.vx = (o.x - q.x) * 60; v.vy = (o.y - q.y) * 60; v.w = Math.atan2(Math.sin(o.heading - q.h), Math.cos(o.heading - q.h)) * 60; w.turn = Math.max(w.turn, Math.abs(v.w)); w.fast = Math.max(w.fast, Math.hypot(v.vx, v.vy) / players.V(s));
        if (q.vx === undefined) continue; w.jerk = Math.max(w.jerk, Math.hypot(v.vx - q.vx, v.vy - q.vy)); // change of velocity in one step
        v.flips = (q.flips || 0) * .97 + (v.w * q.w < 0 && Math.min(Math.abs(v.w), Math.abs(q.w)) > .4 ? 1 : 0); w.flips = Math.max(w.flips, v.flips); }
      w.edge = Math.max(w.edge, atEdge); w.run = atEdge > 8 ? (w.run || 0) + 1 / 60 : 0; w.edgeFor = Math.max(w.edgeFor, w.run); } }; }; });
  const all = { out: 0, turn: 0, jerk: 0, flips: 0, fast: 0, edge: 0, edgeFor: 0 };
  for (const level of ['reef', 'deep']) { const med = {};
    for (const how of ['rush', 'clever']) { const runs = [];
      for (let k = 1; k <= RUNS; k++) { const r = await page.evaluate(([level, how, seed]) => { const w = watch(), r = players.play(level, how, { seed, each: w.each, limit: 300 }); return { ...r, w: w.w }; }, [level, how, k]); runs.push(r); for (const q in all) all[q] = Math.max(all[q], r.w[q]); }
      const t = runs.map(r => r.seconds).sort((a, b) => a - b), lost = runs.filter(r => r.status !== 'won'); med[how] = t[RUNS >> 1];
      check(`${level}, ${how}: ${RUNS} different starts, all finished`, !lost.length && Math.max(...runs.map(r => r.longestWithoutFood)) < 15, `${t[0]} to ${t[RUNS - 1]} s, median ${med[how]}; each size ${[1, 2, 3, 4].map(q => n1(runs.reduce((m, r) => m + (r.eachSize[q] || 0), 0) / RUNS)).join(' / ')} s; longest without food ${Math.max(...runs.map(r => r.longestWithoutFood))} s; eaten ${Math.round(runs.reduce((m, r) => m + r.eaten, 0) / RUNS)} of ${runs[0].of}${lost.length ? '; stuck: ' + lost.map(r => JSON.stringify(r)).join() : ''}`); }
    // The Host's four hunts and its last lap even the two out: there it is enough that care costs no time
    check(`${level}: the clever player is ${level === 'reef' ? 'no slower' : 'clearly faster'}`, med.clever < med.rush * (level === 'reef' ? 1.08 : .88), `${(med.clever / med.rush * 100).toFixed(0)}% of the time`); }
  check('no creature leaves the playable area', all.out <= 606, `at most ${all.out.toFixed(0)} from the middle; the hole reaches ${660 - 24 * .6}`);
  check('no creature outruns the hole', all.fast < 1.02, `${(all.fast * 100).toFixed(0)}% of its speed at most`);
  check('no sudden turns or jumps of pace', all.turn < 5.2 && all.jerk < 45, `at most ${all.turn.toFixed(1)} radians/sec, and ${all.jerk.toFixed(0)} units/sec from one step to the next`);
  check('no trembling: nobody turns to and fro', all.flips < 2.5, all.flips.toFixed(1));
  check('nobody piles up at the edge', all.edgeFor < 5, `at most ${all.edge} there at once, more than 8 for ${all.edgeFor.toFixed(1)} s`);
  // ...and left alone for two minutes, everyone goes about their beat
  const calm = await page.evaluate(() => ['reef', 'deep'].map(level => { N.restartGame(false, level); const s = N.s, w = watch(); s.player.x = s.player.y = 640; for (let i = 0; i < 7200; i++) { N.update(1 / 60); w.each(s); } return { level, turn: +w.w.turn.toFixed(2), jerk: +w.w.jerk.toFixed(1), flips: +w.w.flips.toFixed(1), edge: w.w.edge }; }));
  check('left alone, all is calm', calm.every(c => c.turn < 3 && c.jerk < 12 && c.flips < 2), JSON.stringify(calm));
  await browser.close(); if (bad.length) console.error('Failed', bad); else console.log('Moving well pays, nobody gets stuck, and the creatures behave.'); finish(bad);
})();
