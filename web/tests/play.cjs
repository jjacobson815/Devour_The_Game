// Plays the built page with scripted players and prints how long each level takes: on CHALLENGE 'normal' one that rushes at the nearest
// food and one that approaches cleverly (players.cjs), on 'calm' the first, simple one, whose times must stay what they were before 'normal' existed.
// It also checks that eating the reef's boss leads to the deep sea and the one there to the coast, and that the deep sea always has enough food.
// Usage: node web/tests/play.cjs [page.html]   (needs: npm i playwright, npx playwright install chromium)
// The page is stepped at a fixed 1/60 s, so two runs of the same page give the same answer.
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const file = path.resolve(process.argv[2] || path.join(__dirname, '..', 'index.html'));
(async () => {
  const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found, update play.cjs: ' + a.slice(0, 50)); return s.replace(a, () => b); };
  let html = fs.readFileSync(file, 'utf8');
  html = swap(swap(html, 'WIDE_HOST: true,', 'WIDE_HOST: false,'), 'WIDE_TIDE: true,', 'WIDE_TIDE: false,');
  html = swap(html, 'WIDE_DEEP: true,', 'WIDE_DEEP: false,'); // the measured rules are laid out for the usual maps; the wide ones are played at the end
  html = swap(html, '  // Boot\n  resize();', '  window.N = { get s() { return state }, get travel() { return travel }, streamAt, input, update, restartGame, T: TUNING , threadSpot, set wide(on) { wideDeep = wideHost = on; } };\n  // Boot\n  resize();');
  html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), page = await browser.newPage(), errors = [];
  page.on('pageerror', e => errors.push(e.message));
  page.on('console', m => { if (/Deep sea: only|too crowded|limit reached/.test(m.text())) errors.push(m.text()); });
  await page.route('**/three.min.js', r => r.abort()); // rules only, no drawing
  await page.setContent(html);
  await page.evaluate(require('./players.cjs'));
  const use = how => page.evaluate(how => { N.T.CHALLENGE = how; }, how);
  const run = level => page.evaluate(level => {
    N.restartGame(false, level); const s = N.s, sizes = {}; let firstRider = null;
    for (let i = 0; i < 60 * 600 && s.status === 'playing'; i++) {
      const p = s.player; sizes[p.tier] ??= +s.timeElapsed.toFixed(1);
      if (i % 10 === 0) {
        let best = null, bd = 1e9;
        for (const o of s.objects) { if (o.state !== 'idle' || o.isBile || o.tier > p.tier) continue; const d = Math.hypot(o.x - p.x, o.y - p.y) / o.tier; if (d < bd) { bd = d; best = o; } }
        if (!best || (!s.boss.anchorsRemaining && p.tier === 4)) best = s.boss;
        N.input.targetWorld = { x: best.x, y: best.y };
      }
      N.update(1 / 60); if (s.shaken && firstRider === null) firstRider = +s.timeElapsed.toFixed(1);
    }
    return JSON.stringify({ level, status: s.status, seconds: +s.timeElapsed.toFixed(2), eaten: s.eatenCount, of: s.totalEdible, sizeReachedAt: sizes, ...(level === 'reef' ? { ridersShakenLoose: s.shaken, firstRiderAt: firstRider } : {}) });
  }, level);
  // Swallowing the reef's boss must lead to a fresh deep sea (without drawing, the pull-out itself is skipped).
  const leadsOn = () => page.evaluate(() => { for (let i = 0; i < 60 * 8 && (N.s.level !== 'deep' || N.travel); i++) N.update(1 / 60); return N.s.level === 'deep' && N.s.status === 'playing' && N.s.player.mass === 0; });
  // ...and the deep sea's boss, swallowed, to the coast
  const leadsFurther = () => page.evaluate(() => { N.restartGame(false, 'deep'); N.update(1 / 60); N.s.boss.state = 'eaten'; N.s.status = 'won'; for (let i = 0; i < 60 * 8 && (N.s.level !== 'tide' || N.travel); i++) N.update(1 / 60); return N.s.level === 'tide' && N.s.status === 'playing' && N.s.player.mass === 0; });
  // Worst case: every virus is eaten at each size, and there must still be food left over to reach the next size.
  const food = () => page.evaluate(() => {
    N.restartGame(false, 'deep'); const s = N.s, th = N.T.TIER_MASS_THRESHOLDS, bad = [], viruses = s.objects.filter(o => o.isBile).length, spare = {};
    for (let k = 1; k < 4; k++) { const have = s.objects.reduce((m, o) => m + (o.tier <= k ? o.mass : 0), 0), need = th[k] + viruses * N.T.BILE_PROGRESS_PENALTY * (th[k] - th[k - 1]); spare[k + 1] = Math.round(have - need); if (have < need) bad.push('size ' + (k + 1)); }
    const reach = N.T.WORLD_HALF_SIZE - 79 * .6; for (const st of s.streams) if (st.pts.some(q => Math.max(Math.abs(q.x), Math.abs(q.y)) > reach)) bad.push(st.key + ' current leaves the board');
    const riding = s.objects.filter(o => o.isBossAnchor && o.stream).length; if (riding < 2) bad.push('anchors in currents: ' + riding);
    // Doing nothing at the start: the current should bring the tiny reef to you
    N.input.targetWorld = null; for (let i = 0; i < 60 * 6; i++) N.update(1 / 60);
    const waited = s.objects.find(o => o.kind === 'reef').state; if (waited !== 'eaten') bad.push('the reef did not drift to the player');
    const count = {}; for (const o of s.objects) { const n = (o.stream ? 'current' : 'floor') + ' size ' + o.tier; if (!o.isBile) count[n] = (count[n] || 0) + 1; }
    return { bad, spareFoodForSize: spare, count };
  });
  // Food riding on big creatures in the reef: only brushing past while moving shakes it off, and it is never needed to grow
  const riders = () => page.evaluate(() => {
    const bad = [], step = n => { for (let i = 0; i < n; i++) N.update(1 / 60); }, fresh = () => { N.restartGame(false, 'reef'); return N.s; };
    let s = fresh(); const th = N.T.TIER_MASS_THRESHOLDS, hosts = s.objects.filter(o => o.riders), riding = s.objects.filter(o => o.state === 'riding'), viruses = s.objects.filter(o => o.isBile).length;
    if (hosts.some(h => h.riders.length < 2 || h.riders.length > 3 || h.tier < 3) || riding.some(o => o.tier !== 1)) bad.push('wrong riders or hosts');
    if (s.objects.length !== 157) bad.push('The Host should hold 157 objects, not ' + s.objects.length);
    const have = s.objects.reduce((m, o) => m + (o.tier === 1 && o.state === 'idle' ? o.mass : 0), 0), need = th[1] * (1 + viruses * N.T.BILE_PROGRESS_PENALTY); if (have < need) bad.push('not enough loose food for size 2');
    // Put the hole beside, and right on top of, every host and leave it there
    for (let i = 0; i < hosts.length; i++) for (const off of [0, 40]) { s = fresh(); const h = s.objects.filter(o => o.riders)[i], n = h.riders.length; s.player.x = h.x + off; s.player.y = h.y; step(180); if (h.riders.length !== n || s.shaken) bad.push('riders let go though the hole sat still'); }
    // Cross every host back and forth: all let go one at a time, land clear and become ordinary food; the path is what it is without riders
    const cross = (i, bare) => { s = fresh(); const h = s.objects.filter(o => o.riders)[i], mine = [...h.riders], drops = [], path = []; let n = mine.length; if (bare) { h.riders.length = 0; for (const o of mine) o.state = 'eaten'; }
      s.objects = [h, ...mine]; s.mucusPatches.length = 0; s.player.x = Math.min(600, h.x + 110); s.player.y = h.y;
      for (let k = 0; k < 6; k++) { N.input.targetWorld = { x: h.x + (k % 2 ? 110 : -110), y: h.y }; for (let j = 0; j < 90; j++) { N.update(1 / 60); path.push(s.player.x, s.player.y); if (!bare && h.riders.length < n) { if (h.riders.length < n - 1) bad.push('two let go at once'); n = h.riders.length; drops.push(s.timeElapsed); } } }
      return { mine, drops, path }; };
    for (let i = 0; i < hosts.length; i++) {
      const a = cross(i, false), b = cross(i, true), what = hosts[i].kind + ' ' + hosts[i].id;
      if (a.drops.length !== a.mine.length) bad.push(what + ' kept some riders'); if (a.drops.some((t, k) => k && t - a.drops[k - 1] < N.T.SHAKE_BEAT_SEC - .001)) bad.push(what + ': riders let go too fast');
      if (a.mine.some(o => o.state === 'riding' || o.state === 'tumbling' || Math.max(Math.abs(o.x), Math.abs(o.y)) > 640)) bad.push(what + ': a rider did not become ordinary food'); if (a.path.some((v, k) => v !== b.path[k])) bad.push(what + ' changed how the hole moves');
    }
    // Swallowing a host frees its riders, and nothing is counted twice
    s = fresh(); const h = s.objects.find(o => o.riders), mine = [...h.riders]; Object.assign(s.player, { mass: th[2], tier: 3, x: h.x, y: h.y }); step(150); if (h.state !== 'eaten' || mine.some(o => o.state === 'riding' || o.state === 'tumbling')) bad.push('riders did not let go of a swallowed host');
    if (s.eatenCount !== s.objects.filter(o => o.state === 'eaten').length) bad.push('food counted wrongly'); if (s.shaken) bad.push('a swallowed host counted as shaken');
    return { bad, hosts: hosts.length, riders: riding.length, spareLooseFoodForSize2: Math.round(have - need) };
  });
  // Slow time near the hole: drifting food loses pace there, but falling food and the hole itself never do, and nothing piles up
  const slow = () => page.evaluate(() => {
    const bad = [], keep = N.T.SLOW_AT_RIM, step = n => { for (let i = 0; i < n; i++) N.update(1 / 60); }, fresh = () => { N.restartGame(false, 'deep'); return N.s; };
    const go = (rim, f) => { N.T.SLOW_AT_RIM = rim; const r = f(); N.T.SLOW_AT_RIM = keep; return r; }, same = f => JSON.stringify(go(1, f)) === JSON.stringify(go(keep, f));
    // pace: full far away, slowest at the rim
    let s = fresh(), st = s.streams[0]; const q = st.pts[150], big = s.objects.find(o => o.stream === st && o.tier > 1) || s.objects.find(o => o.stream === st);
    const pace = away => { s = fresh(); const o = s.objects.find(o => o.id === big.id); s.objects = [o]; s.player.x = o.x + away; s.player.y = o.y; o.tier = 4; step(1); return o.pace; };
    const near = pace(s.player.radius), far = pace(s.player.radius * N.T.SLOW_REACH_RADII + 5); if (Math.abs(near - keep) > .02 || far !== 1) bad.push('pace near ' + near + ', far ' + far);
    // food that has begun to fall takes the same path in the same time
    const fall = () => { s = fresh(); const o = s.objects.find(o => o.id === big.id), path = []; s.objects = [o]; o.tier = 1; s.player.x = o.x; s.player.y = o.y; o.state = 'tipping'; o.tipProgress = 0; o.startX = o.x + 15; o.startY = o.y; for (let i = 0; i < 40 && o.state !== 'eaten'; i++) { step(1); path.push(o.x, o.y, o.tipProgress); } return path; };
    if (!same(fall)) bad.push('falling food was slowed');
    // the hole glides through a crowded current just as it does without it
    const glide = () => { s = fresh(); for (const o of s.objects) if (!o.isBile) o.tier = 4; s.objects = s.objects.filter(o => !o.isBile); s.player.x = q.x - 150; s.player.y = q.y - 90; N.input.targetWorld = { x: q.x + 150, y: q.y + 90 }; const path = []; for (let i = 0; i < 180; i++) { step(1); path.push(s.player.x, s.player.y); } N.input.targetWorld = null; return path; };
    if (!same(glide)) bad.push('the hole was slowed');
    // a small hole resting in a current for a minute: everything still comes past, and nothing runs into anything
    const touch = () => { let worst = 1e9; const list = s.objects.filter(o => o.stream === st && o.state === 'idle'); for (const a of list) for (const b of list) if (a !== b) { const room = ((b.along - a.along) % st.length + st.length) % st.length - a.radius - b.radius; worst = Math.min(worst, room); } return worst; };
    const rest = () => { s = fresh(); st = s.streams[0]; for (const o of s.objects) if (o.stream) o.tier = 4; s.objects = s.objects.filter(o => o.stream === st); s.player.x = q.x; s.player.y = q.y; let worst = 1e9, went = new Map(s.objects.map(o => [o, 0])), at = new Map(s.objects.map(o => [o, o.along])); for (let i = 0; i < 60; i++) { step(60); worst = Math.min(worst, touch()); for (const o of s.objects) { went.set(o, went.get(o) + ((o.along - at.get(o)) % st.length + st.length) % st.length); at.set(o, o.along); } } if (went.size < 10) bad.push('too little in the current to test'); return { worst, least: Math.min(...went.values()) / (st.speed * 60) }; };
    const free = go(1, rest), held = go(keep, rest); if (held.worst < Math.min(0, free.worst) - .5) bad.push('food in a current runs together: ' + held.worst.toFixed(1) + ' against ' + free.worst.toFixed(1)); if (held.least < .3) bad.push('food in a current got stuck');
    return { bad, paceAtRim: +near.toFixed(3), closestInCurrent: +held.worst.toFixed(1), withoutSlowing: +free.worst.toFixed(1), leastShareOfUsualDistance: +held.least.toFixed(2) };
  });
  // Viruses and mucus: going slowly past a virus melts it into food, running into one costs nothing, mucus slows creatures and not the hole
  const soft = (alive = false) => page.evaluate(alive => {
    const T = N.T, bad = [], got = {}, with_ = (set, f) => { const was = {}; for (const k in set) { was[k] = T[k]; T[k] = set[k]; } const r = f(); Object.assign(T, was); return r; };
    const step = (n, each) => { for (let i = 0; i < n; i++) { if (each) each(i); N.update(1 / 60); } };
    // One virus in the middle of an empty board, the hole beside it at some size with half its growth done
    const set = (level, size, off, keep = true) => { N.restartGame(false, level); const s = N.s, p = s.player, th = s.steps, o = s.objects.find(o => o.isBile); s.objects = keep ? [o] : []; s.mucusPatches.length = 0; s.boss.state = 'eaten'; o.x = o.y = 0;
      p.tier = size; p.mass = (th[size - 1] + th[size]) / 2; p.radius = p.targetRadius = T.HOLE_RADIUS_BY_TIER[size - 1] + T.HOLE_EXTRA_RADIUS_IN_TIER / 2; p.x = -170; p.y = off; return { s, p, o }; };
    // a steady pace: a held pointer that keeps just as far ahead as makes the hole go that fast
    const pass = (level, size, off, pace, keep) => { const { s, p, o } = set(level, size, off, keep), full = T.BASE_MOVE_SPEED + (size - 1) * T.SPEED_PER_TIER_BONUS, m0 = p.mass, r0 = p.targetRadius, path = []; let least = m0, small = 1e9, near = 0; N.input.pointerDown = true;
      step(Math.round(340 / Math.min(pace, full) * 60 + 45), () => { N.input.targetWorld = { x: p.x + (pace < full ? 18 * pace / full : 60), y: off }; least = Math.min(least, p.mass); small = Math.min(small, p.targetRadius); path.push(p.x, p.y); if (o.melt > 0 && !o.melted_) { near++; if (o.melt >= 1) o.melted_ = true; } });
      N.input.pointerDown = false; N.input.targetWorld = null; return { s, p, o, m0, lost: Math.max(m0 - least, 0), shrank: Math.max(r0 - small, 0), path: JSON.stringify(path), seconds: near / 60 }; };
    for (const level of ['reef', 'deep']) for (const size of [1, 2, 3, 4]) {
      const what = `${level} size ${size}: `, beside = T.HOLE_RADIUS_BY_TIER[size - 1] + 17;
      const slow = pass(level, size, beside, 90); if (slow.o.isBile || slow.s.melted !== 1) bad.push(what + 'going past slowly did not melt it'); if (slow.lost || slow.s.bumps) bad.push(what + 'melting cost something'); if (slow.seconds < .9 || slow.seconds > 1.3) bad.push(what + 'melting took ' + slow.seconds.toFixed(2) + ' s');
      got.meltSeconds = +slow.seconds.toFixed(2);
      { const { s, p, o } = set(level, size, 0); p.x = -beside; step(120); if (s.melted !== 1 || o.isBile) bad.push(what + 'stopping beside it did not melt it'); const m = p.mass, of = s.totalEdible; N.input.targetWorld = { x: 0, y: 0 }; step(150); if (o.state !== 'eaten' || Math.abs(p.mass - m - T.VIRUS_FOOD_MASS) > 1e-9 || s.eatenCount !== 1) bad.push(what + 'a melted virus was not food'); }
      const fast = pass(level, size, 0, 400), none = pass(level, size, 0, 400, false); if (fast.s.bumps !== 1) bad.push(what + 'bumps counted: ' + fast.s.bumps); if (fast.lost || fast.shrank || fast.p.mass !== fast.m0) bad.push(what + 'bumping cost growth'); if (!fast.o.isBile || fast.o.state !== 'idle') bad.push(what + 'a bumped virus did not stay'); if (fast.path !== none.path) bad.push(what + 'bumping changed the way the hole goes');
      const by = pass(level, size, beside, 400); if (by.s.melted || by.o.melt > .05) bad.push(what + 'rushing past melted it');
      const old = with_({ VIRUS_MELTS: false, VIRUS_BUMP_IS_FREE: false }, () => pass(level, size, 0, 400)); if (!(old.lost > 0) || old.o.state !== 'eaten') bad.push(what + 'the old rule is not back with both switches off');
    }
    // The wobble is short and ends by itself
    { const { s } = pass('reef', 2, 0, 400); step(60); if (s.wobble) bad.push('the wobble did not end'); }
    // Leaving early: it stands up again and is still a virus
    { const { s, p, o } = set('reef', 1, 0); p.x = -40; step(30); const m = o.melt; p.x = -400; step(240); if (!(m > .3 && m < .8) || o.melt !== 0 || !o.isBile) bad.push('a half melted virus did not recover: ' + m); }
    // Mucus: the hole's path straight across every patch is the same as with no mucus, to the last digit
    const across = clear => { const out = []; N.restartGame(false, 'reef'); const list = N.s.mucusPatches.map(m => ({ ...m })); for (const m of list) { N.restartGame(false, 'reef'); const s = N.s, p = s.player; s.objects.length = 0; s.boss.state = 'eaten'; if (clear) s.mucusPatches.length = 0; p.x = m.x - m.radius - 30; p.y = m.y; N.input.targetWorld = { x: m.x + m.radius + 30, y: m.y }; let inside = 0; step(100, () => { out.push(p.x, p.y, p.vx); if (p.inMucus) inside++; }); if (inside && T.MUCUS_SLOWS_CREATURES) bad.push('the hole counts as being in mucus'); } N.input.targetWorld = null; return JSON.stringify(out); };
    if (across(false) !== across(true)) bad.push('mucus slowed the hole'); if (with_({ MUCUS_SLOWS_CREATURES: false }, () => across(false) === across(true))) bad.push('the old mucus rule is not back with its switch off');
    // ...and the boss's company goes slower through it, one behind the other
    const orbit = on => with_({ MUCUS_SLOWS_CREATURES: on }, () => { N.restartGame(false, 'reef'); const s = N.s, list = s.objects.filter(o => o.isBossVesicle); s.objects = list; s.player.x = s.player.y = 600; let least = 1e9, most = 0, close = 1e9; const at = list.map(o => o.orbitAngle); step(60 * 20, () => {}); for (let i = 0; i < 60 * 16; i++) { N.update(1 / 60); list.forEach((o, k) => { const v = (o.orbitAngle - at[k]) * 60; at[k] = o.orbitAngle; if (i) { least = Math.min(least, v); most = Math.max(most, v); } for (const q of list) if (q !== o) close = Math.min(close, Math.hypot(q.x - o.x, q.y - o.y) - q.radius - o.radius); }); } return { least: least / T.BOSS_ORBIT_SPEED, most: most / T.BOSS_ORBIT_SPEED, close }; });
    const o1 = orbit(true), o0 = orbit(false); if (!alive) { if (Math.abs(o1.least - T.MUCUS_CREATURE_SPEED) > .03 || Math.abs(o1.most - 1) > .01) bad.push('creatures in mucus: ' + JSON.stringify(o1)); if (Math.abs(o0.least - 1) > .01) bad.push('creatures slowed with the switch off'); if (o1.close < 0) bad.push('creatures run together in mucus'); }
    // Nothing on the page still tells the old rules
    for (const level of ['reef', 'deep']) { N.restartGame(false, level); const t = document.body.innerText; if (/shrink|Mucus \(slow\)/i.test(t)) bad.push('old words on the page in the ' + level); }
    return { bad, ...got, creaturePaceInMucus: +o1.least.toFixed(2), closestInMucus: +o1.close.toFixed(1) };
  }, alive);
  for (const level of ['reef', 'deep']) for (const how of ['rush', 'clever']) {
    const go = () => page.evaluate(([level, how]) => JSON.stringify(players.play(level, how)), [level, how]), a = await go(), b = await go(); did(); console.log(a);
    if (a !== b) errors.push('Two runs differ: ' + b);
    if (JSON.parse(a).status !== 'won') errors.push(`${level} was not finished by the player that goes: ${how}`);
  }
  if (await page.evaluate(() => { players.play('reef', 'rush'); return true; }) && !await leadsOn()) errors.push('The reef did not lead on to the deep sea');
  if (!await leadsFurther()) errors.push('The deep sea did not lead on to the coast');
  // There is always food left that fits and can be reached: even without the boss's company and its anchors, each size has clearly more than the next one needs
  const spare = await page.evaluate(() => { const bad = [], out = {}; for (const level of ['reef', 'deep']) { N.restartGame(false, level); const s = N.s; out[level] = {}; for (let k = 1; k < 4; k++) {
    const have = s.objects.reduce((m, o) => m + (o.tier <= k && !o.isBile && !o.isBossAnchor && !o.isBossVesicle ? o.mass : 0), 0), still = s.objects.reduce((m, o) => m + (o.tier <= k && !o.isBile && !o.alive && !o.isBossAnchor && !o.isBossVesicle ? o.mass : 0), 0);
    out[level][k + 1] = `needs ${s.steps[k]}, has ${Math.round(have)}, ${Math.round(still)} of it keeps still`; if (have < s.steps[k] * 1.12) bad.push(level + ': too little food for size ' + (k + 1)); } } return { bad, ...out }; });
  did(); console.log(JSON.stringify(spare)); errors.push(...spare.bad);
  await use('calm');
  const was = { reef: 35.1, deep: 48.68 }; // the deep sea as before CHALLENGE existed, the first place as The Host is laid out
  for (const level of ['reef', 'deep']) {
    const a = await run(level), on = level === 'reef' ? await leadsOn() : true, b = await run(level); did(); console.log(a);
    if (a !== b) errors.push('Two runs differ: ' + b);
    if (JSON.parse(a).status !== 'won') errors.push(level + ' was not finished');
    if (JSON.parse(a).seconds !== was[level]) errors.push(level + ' on calm no longer plays as it did');
    if (!on) errors.push('The reef did not lead on to the deep sea');
  }
  const f = await food(); did(); console.log(JSON.stringify(f)); errors.push(...f.bad);
  const r = await riders(); did(); console.log(JSON.stringify(r)); errors.push(...r.bad);
  const w = await slow(); did(); console.log(JSON.stringify(w)); errors.push(...w.bad);
  const v = await soft(); did(); console.log(JSON.stringify(v)); errors.push(...v.bad);
  // The rules that both settings share, once more with everything alive
  await use('normal');
  const w2 = await slow(); errors.push(...w2.bad.map(b => 'normal: ' + b)); const v2 = await soft(true); errors.push(...v2.bad.map(b => 'normal: ' + b)); did(); console.log('normal:', JSON.stringify(w2), JSON.stringify(v2));
  // The Host and Deep Sea as the game has them, on their wide maps
  await page.evaluate(() => { N.wide = true; });
  for (const level of ['reef', 'deep']) for (const how of ['rush', 'clever']) { const a = await page.evaluate(([level, how]) => JSON.stringify(players.play(level, how)), [level, how]); did(); console.log('wide:', a); if (JSON.parse(a).status !== 'won') errors.push(`the wide ${level} was not finished by the player that goes: ${how}`); }
  if (!await leadsFurther()) errors.push('The wide deep sea did not lead on to the coast');
  await browser.close();
  if (errors.length) console.error('Failed', errors);
  finish(errors);
})();
