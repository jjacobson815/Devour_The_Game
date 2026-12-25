// Plays the built page with a simple scripted player and prints how long each level takes.
// It also checks that eating the reef's boss leads to the deep sea, and that the deep sea always has enough food.
// Usage: node web/tests/play.cjs [page.html]   (needs: npm i playwright, npx playwright install chromium)
// The page is stepped at a fixed 1/60 s, so two runs of the same page give the same answer.
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const file = path.resolve(process.argv[2] || path.join(__dirname, '..', 'index.html'));
(async () => {
  const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found, update play.cjs: ' + a.slice(0, 50)); return s.replace(a, () => b); };
  let html = fs.readFileSync(file, 'utf8');
  html = swap(html, '  // Boot\n  resize();', '  window.N = { get s() { return state }, get travel() { return travel }, streamAt, input, update, restartGame, T: TUNING };\n  // Boot\n  resize();');
  html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), page = await browser.newPage(), errors = [];
  page.on('pageerror', e => errors.push(e.message));
  page.on('console', m => { if (/Deep sea: only|too crowded|limit reached/.test(m.text())) errors.push(m.text()); });
  await page.route('**/three.min.js', r => r.abort()); // rules only, no drawing
  await page.setContent(html);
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
    if (s.objects.length !== 158) bad.push('the reef should still hold 158 objects, not ' + s.objects.length);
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
  for (const level of ['reef', 'deep']) {
    const a = await run(level), on = level === 'reef' ? await leadsOn() : true, b = await run(level); console.log(a);
    if (a !== b) errors.push('Two runs differ: ' + b);
    if (JSON.parse(a).status !== 'won') errors.push(level + ' was not finished');
    if (!on) errors.push('The reef did not lead on to the deep sea');
  }
  const f = await food(); console.log(JSON.stringify(f)); errors.push(...f.bad);
  const r = await riders(); console.log(JSON.stringify(r)); errors.push(...r.bad);
  await browser.close();
  if (errors.length) { console.error('Failed', errors); process.exit(1); }
})();
