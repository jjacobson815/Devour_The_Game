// Plays the built page with a simple scripted player and prints how long the level takes.
// Usage: node web/tests/play.cjs [page.html]   (needs: npm i playwright, npx playwright install chromium)
// The page is stepped at a fixed 1/60 s, so two runs of the same page give the same answer.
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const file = path.resolve(process.argv[2] || path.join(__dirname, '..', 'index.html'));
(async () => {
  const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found, update play.cjs: ' + a.slice(0, 50)); return s.replace(a, () => b); };
  let html = fs.readFileSync(file, 'utf8');
  html = swap(html, '  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, T: TUNING };\n  // Boot\n  resize();');
  html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), page = await browser.newPage(), errors = [];
  page.on('pageerror', e => errors.push(e.message));
  await page.route('**/three.min.js', r => r.abort()); // rules only, no drawing
  await page.setContent(html);
  const run = () => page.evaluate(() => {
    N.restartGame(false); const s = N.s, sizes = {};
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
    return JSON.stringify({ status: s.status, seconds: +s.timeElapsed.toFixed(2), eaten: s.eatenCount, of: s.totalEdible, sizeReachedAt: sizes });
  });
  const a = await run(), b = await run(); console.log(a); await browser.close();
  if (a !== b) { console.error('Two runs differ:', b); process.exit(1); }
  if (errors.length || JSON.parse(a).status !== 'won') { console.error('Failed', errors); process.exit(1); }
})();
