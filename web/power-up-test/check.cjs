// Checks the power-up test page against decisions D-01 and D-03, with the rules only (no drawing), stepped at a fixed 1/60 s.
// Usage: node web/power-up-test/check.cjs   (needs playwright, like web/tests/play.cjs)
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const html0 = fs.readFileSync(path.join(__dirname, '..', 'playable', '05-power-up-pair.html'), 'utf8');
const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found: ' + a.slice(0, 50)); return s.replace(a, () => b); };
let html = swap(html0, '  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, T: TUNING, R: REMNANT, threadSpot, eatable, project, orbit };\n  // Boot\n  resize();');
html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
const players = require('../tests/players.cjs').replace("o.tier <= s.player.tier && !o.guard && !o.covered && !o.shut;", "N.eatable(s.player, o);"); // they notice what fits during Event horizon

(async () => {
  const browsers = [], errors = []; // one browser for each job, so that they run side by side
  const open = async (width, height, touch) => {
    const browser = await chromium.launch(); browsers.push(browser); const page = await (await browser.newContext({ viewport: { width, height }, hasTouch: touch, isMobile: touch })).newPage();
    page.on('pageerror', e => errors.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html); await page.evaluate(players);
    await page.evaluate(() => { // plays the reef; at the pair it goes for `pick`, or for neither
      window.go = (how, pick, seed, each) => { let seen = null; const r = players.play('reef', how, { seed, each: (s, i) => {
        if (pick && s.pair && s.pair[0].state === 'waiting') { const q = s.pair.find(q => q.key === pick); N.input.targetWorld = { x: q.x, y: q.y }; N.steer = q; } else N.steer = null; if (each) each(s, i); } }); return { ...r, took: N.s.took || null }; };
      const play = players.play; // the scripted player steers just before each step; this puts the pick over it
      const update = N.update; Object.defineProperty(N, 'update', { value: dt => { if (N.steer && N.steer.state === 'waiting') N.input.targetWorld = { x: N.steer.x, y: N.steer.y }; update(dt); }, configurable: true });
    });
    return page;
  };
  const say = (what, bad, more = '') => { console.log((bad.length ? 'FAIL ' : 'ok   ') + what, more, bad.slice(0, 5).join('; ')); errors.push(...bad); };

  // The level can be won whatever is taken, and each effect behaves
  const wins = async how => { const page = await open(1280, 720, false);
    for (const pick of ['time', 'horizon']) {
      const all = await page.evaluate(([how, pick]) => [0, 1, 2, 3].map(seed => {
        const bad = []; let t0 = null, t1 = null, before = null, both = null, big = 0, size3 = null; const ate = new Set();
        const r = go(how, pick, seed, s => {
          const w = s.pair && s.pair.map(q => q.state); if (w && w.includes('taken') && w.includes('waiting')) bad.push('the other one stayed');
          if (s.power && t0 === null) t0 = s.timeElapsed; if (t0 !== null && t1 === null && !s.power) { t1 = s.timeElapsed; } if (size3 === null && s.player.tier === 3) size3 = s.timeElapsed;
          if (t1 !== null && s.player.over) bad.push('Event horizon outlasted its time'); if (t1 !== null && s.timeElapsed > t1 + .35 && s.player.dilates) bad.push('Time dilation outlasted its time');
          for (const o of s.objects) if (o.oversize && !ate.has(o)) { ate.add(o); big++; if (o.isBossVesicle || o.guard || o.shut) bad.push('ate something locked'); }
          if (s.boss.state !== 'anchored' && s.boss.state !== 'vulnerable' && s.player.tier < 4) bad.push('the boss fell early');
        });
        if (r.status !== 'won') bad.push('not won: ' + JSON.stringify(r)); if (pick && r.took !== pick) bad.push('took ' + r.took); if (pick && !(t1 - t0 <= 15.05 && (Math.abs(t1 - t0 - 15) < .05 || Math.abs(t1 - size3) < .05))) bad.push('lasted ' + (t1 - t0));
        return { bad, took: r.took, seconds: r.seconds, size2: r.eachSize[2], lasted: pick ? +(t1 - t0).toFixed(1) : 0, big };
      }), [how, pick]);
      say(`${how}, ${pick ? 'takes ' + pick : 'pays no attention'}:`, all.flatMap(a => a.bad), 'seconds ' + all.map(a => a.seconds) + ' | at Size 2 ' + all.map(a => a.size2) + (pick ? ' | effect ' + all.map(a => a.lasted) : '') + (pick === 'horizon' ? ' | bigger things eaten ' + all.map(a => a.big) : ''));
    } };

  // Whoever is not aiming for one never picks one up, and still wins
  const strays = async (how, from) => { const page = await open(1280, 720, false), all = await page.evaluate(([how, from]) => Array.from({ length: 10 }, (_, i) => { let most = 0; const r = go(how, null, from + i, s => { for (const q of s.pair || []) if (q.state === 'waiting') most = Math.max(most, q.fill || 0); }); return { took: r.took, status: r.status, most }; }), [how, from]);
    say(`${how}, not aiming, 10 games:`, all.flatMap(a => [a.took ? 'took ' + a.took + ' by accident' : '', a.status !== 'won' ? 'not won' : ''].filter(Boolean)), 'ring at most ' + Math.round(100 * Math.max(...all.map(a => a.most))) + '% full'); };

  // The hold: passing over does nothing, resting takes it, leaving lets the ring drain; and an effect that Size 3 ends says so at once
  const hold = async () => { const page = await open(1280, 720, false), out = await page.evaluate(() => {
    const bad = [], got = {}, step = (n, each) => { for (let i = 0; i < n; i++) { N.update(1 / 60); if (each && each(i)) return i / 60; } return -1; };
    const set = () => { N.restartGame(false, 'reef'); const s = N.s, p = s.player; s.objects = []; s.schools = []; s.boss.state = 'eaten'; p.mass = 100; p.tier = 2; p.radius = p.targetRadius = 38; p.x = -300; p.y = 0; step(1); const [a, b] = s.pair; Object.assign(a, { x: 0, y: 0 }); Object.assign(b, { x: 0, y: 400 }); return { s, p, a, b }; };
    { const first = set().s.teach, again = set().s.teach; got.hint = first; if (!first || again) bad.push('the hint should come with the first pair only'); }
    { const { s, a } = set(); let most = 0; N.input.targetWorld = { x: 400, y: 0 }; step(240, () => { most = Math.max(most, a.fill || 0); }); if (s.took || most > .02) bad.push('passing at full speed filled it to ' + most); }
    { const { s, p, a } = set(); let near = null; N.input.targetWorld = { x: 0, y: 0 }; const t = step(300, () => { if (near === null && Math.hypot(p.x, p.y) < p.radius + N.R.HOLD_REACH) near = s.timeElapsed; return s.took; }); if (t < 0) bad.push('resting did not take it'); got.clickToTaken = (s.timeElapsed - near).toFixed(2) + ' s after arriving'; }
    { const { s, p, a } = set(); p.x = 0; const t = step(120, () => s.took); if (Math.abs(t - .5) > .05) bad.push('at rest it took ' + t); if (s.pair[1].state !== 'collapsing') bad.push('the other one stayed'); if (!s.news) bad.push('no name shown'); }
    { const { s, p, a } = set(); p.x = 0; step(24); const f = a.fill; p.x = -300; step(30); const g = a.fill; step(60); if (!(f > .6 && f < 1 && g > 0 && g < f && a.fill === 0) || s.took) bad.push('the ring did not drain: ' + [f, g, a.fill]); }
    for (const key of ['time', 'horizon']) { const { s, p } = set(); s.pair.forEach(q => { q.state = 'collapsing'; }); s.power = { key, left: 9 }; step(30); p.mass = 320; p.tier = 3; step(1); if (s.power || p.over || !s.ending || !s.news) bad.push(key + ' did not end with Size 3'); step(60); if (s.ending || p.dilates) bad.push(key + ' still shows'); }
    return { bad, more: JSON.stringify(got) }; });
    say('taking and ending:', out.bad, out.more); };

  // Both are on the screen, at the right distance, and swap sides
  const placed = async (width, height, touch) => { const page = await open(width, height, touch), out = await page.evaluate(() => {
    const bad = [], sides = []; let least = 1e9, most = 0, bent = 0, edge = 1e9, first = 1e9, faint = false;
    for (let seed = 1; seed <= 24; seed++) { N.restartGame(false, 'reef'); let at = null, ang = null, done = false;
      const look = s => Math.min(...s.pair.flatMap(q => { const c = N.project(q.x, q.y, 26); return [c.x, innerWidth - c.x, c.y, innerHeight - c.y]; }));
      const pl = players[seed % 2 ? 'rush' : 'clever'](); const s = N.s, p = s.player; p.x += Math.cos(seed) * 90; p.y += Math.sin(seed) * 90;
      for (let i = 0; i < 60 * 60 && !done; i++) { pl(s, i); N.update(1 / 60); if (!s.pair) continue;
        if (at !== null && faint && s.timeElapsed - at > .09) { faint = false; first = Math.min(first, look(s)); }
        if (at === null) { at = s.timeElapsed; faint = true; sides.push(s.pair[0].key[0]);
          for (const q of s.pair) { const d = Math.hypot(q.x - p.x, q.y - p.y), a = Math.atan2(q.y - p.y, q.x - p.x) - s.way, off = Math.abs(Math.abs(Math.atan2(Math.sin(a), Math.cos(a))) - Math.PI / 2), left = Math.sin(a) < 0; least = Math.min(least, d); most = Math.max(most, d); if (off > .01) bent++; if (off < 1.4 && left !== (q.side === 'left')) bad.push('wrong side'); if (d < Math.max(p.targetRadius * N.T.PULL_RIM_MULTIPLIER, p.targetRadius + N.R.HOLD_REACH) + 20) bad.push('inside the reach of the hole'); } }
        else if (s.timeElapsed - at > .3) { edge = Math.min(edge, look(s)); done = true; } }
      if (!done) bad.push('no pair with seed ' + seed); }
    if (sides.some((v, i) => i && v === sides[i - 1])) bad.push('sides did not swap: ' + sides.join('')); if (least < 114.9 || most > 145.1) bad.push('distance'); if (first < 0) bad.push('off the screen as it appears'); if (edge < 20) bad.push('too near the edge once shown');
    return { bad, more: `distance ${least.toFixed(0)} to ${most.toFixed(0)}, swung aside ${bent} of 48, nearest to the edge ${first.toFixed(0)} px after 0.1 s, when it is still tiny, ${edge.toFixed(0)} px after 0.3 s` }; });
    say(`pair on ${width} x ${height}:`, out.bad, out.more); };

  // The hole goes exactly where it would without the effect; prey is held by one and Size 3 opened by the other
  const effects = async () => { const page = await open(1280, 720, false), out = await page.evaluate(() => {
    const bad = [], got = {}, step = n => { for (let i = 0; i < n; i++) N.update(1 / 60); };
    const fresh = key => { N.restartGame(false, 'reef'); const s = N.s, p = s.player; p.mass = (s.steps[1] + s.steps[2]) / 2; p.tier = 2; p.radius = p.targetRadius = 41; s.pair = []; if (key) s.power = { key, left: 15 }; return s; };
    const path = key => { const s = fresh(key), p = s.player, out = []; s.objects = []; [[-300, 100], [200, -200], [0, 400]].forEach(([x, y]) => { N.input.targetWorld = { x, y }; for (let i = 0; i < 120; i++) { step(1); out.push(p.x, p.y); } }); return JSON.stringify(out); };
    if (path('time') !== path() || path('horizon') !== path()) bad.push('an effect changed how the hole moves');
    // Chase one creature or one school straight on, at full speed, on an open board
    const chase = (key, pickOne) => { const s = fresh(key), p = s.player, o = pickOne(s), of = o.school ? o.school.fish : [o]; s.objects = [...of]; s.schools = o.school ? [o.school] : []; s.boss.state = 'eaten'; const dx = -200 - o.x, dy = -o.y; for (const q of of) { q.x += dx; q.y += dy; } if (o.shy) { o.shy.home.x += dx; o.shy.home.y += dy; } else { for (const q of [o.school, o.school.home]) { q.x += dx; q.y += dy; } } p.x = 200; p.y = 0;
      for (let i = 0; i < 60 * 14; i++) { const left = of.filter(q => q.state === 'idle'); if (!left.length) return +(i / 60).toFixed(1); const n = left.sort((a, b) => Math.hypot(a.x - p.x, a.y - p.y) - Math.hypot(b.x - p.x, b.y - p.y))[0]; N.input.targetWorld = { x: n.x, y: n.y }; step(1); } return 'not in 14'; };
    for (const [what, f] of [['shy Size 2 creature', s => s.objects.find(o => o.shy && o.tier === 2)], ['whole school', s => s.schools[0].fish[0]]]) got[what] = `${chase('time', f)} s, without ${chase(null, f)} s`;
    // Event horizon: loose Size 3 food goes in, Size 4 does not; a guarded one does not
    const over = (key, change) => { const s = fresh(key), o = s.objects.find(o => o.tier === 3 && !o.isBossAnchor && !o.shy && !o.riders); s.objects = [o]; s.schools = []; s.boss.state = 'eaten'; Object.assign(o, change); s.player.x = o.x + 80; s.player.y = o.y; N.input.targetWorld = { x: o.x, y: o.y }; step(120); return o.state === 'eaten'; };
    if (!over('horizon', {})) bad.push('Size 3 food did not go in'); if (over(null, {}) || over('time', {})) bad.push('Size 3 food went in without it'); if (over('horizon', { tier: 4 })) bad.push('Size 4 went in'); for (const k of ['guard', 'covered', 'shut']) if (over('horizon', { [k]: true })) bad.push(k + ' food went in');
    const runs = key => { const s = fresh(key), o = s.objects.find(o => o.shy && o.tier === 3); s.objects = [o]; s.schools = []; s.boss.state = 'eaten'; o.x = o.y = o.shy.home.x = o.shy.home.y = 0; s.player.x = 260; s.player.y = 0; N.input.targetWorld = { x: 0, y: 0 }; let ran = false; for (let i = 0; i < 90; i++) { step(1); ran = ran || o.shy.mode === 'flee'; } return ran; };
    if (!runs('horizon') || runs(null)) bad.push('Size 3 prey does not notice when it has become food');
    return { bad, more: JSON.stringify(got) }; });
    say('effects:', out.bad, out.more); };
  await Promise.all([ // four lines of work, for four processor cores
    (async () => { await wins('rush'); await hold(); })(), (async () => { await wins('clever'); await effects(); await placed(1280, 720, false); })(),
    (async () => { await strays('rush', 0); await strays('rush', 10); await placed(390, 844, true); })(), (async () => { await strays('clever', 0); await strays('clever', 10); await placed(360, 640, true); await placed(844, 390, true); })()]);
  await Promise.all(browsers.map(b => b.close())); if (errors.length) { console.log('PROBLEMS', [...new Set(errors)].slice(0, 12)); process.exit(1); } console.log('All good');
})();
