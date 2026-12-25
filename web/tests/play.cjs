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
    N.restartGame(false, level); const s = N.s, sizes = {};
    for (let i = 0; i < 60 * 600 && s.status === 'playing'; i++) {
      const p = s.player; sizes[p.tier] ??= +s.timeElapsed.toFixed(1);
      if (i % 10 === 0) {
        let best = null, bd = 1e9;
        for (const o of s.objects) { if (o.state !== 'idle' || o.isBile || o.tier > p.tier) continue; const d = Math.hypot(o.x - p.x, o.y - p.y) / o.tier; if (d < bd) { bd = d; best = o; } }
        if (!best || (!s.boss.anchorsRemaining && p.tier === 4)) best = s.boss;
        N.input.targetWorld = { x: best.x, y: best.y };
      }
      N.update(1 / 60);
    }
    return JSON.stringify({ level, status: s.status, seconds: +s.timeElapsed.toFixed(2), eaten: s.eatenCount, of: s.totalEdible, sizeReachedAt: sizes });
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
  for (const level of ['reef', 'deep']) {
    const a = await run(level), on = level === 'reef' ? await leadsOn() : true, b = await run(level); console.log(a);
    if (a !== b) errors.push('Two runs differ: ' + b);
    if (JSON.parse(a).status !== 'won') errors.push(level + ' was not finished');
    if (!on) errors.push('The reef did not lead on to the deep sea');
  }
  const f = await food(); console.log(JSON.stringify(f)); errors.push(...f.bad);
  await browser.close();
  if (errors.length) { console.error('Failed', errors); process.exit(1); }
})();
