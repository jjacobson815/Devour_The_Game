// Checks the rules of the tide test (web/playable/08-tide-test.html) without its picture, at 60 steps a second. About ten seconds.
// Usage: node web/last-tide/check.cjs   (needs playwright)
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  let html = fs.readFileSync(path.join(__dirname, '..', 'playable', '08-tide-test.html'), 'utf8');
  const swap = (a, b) => { if (!html.includes(a)) throw new Error('Hook not found, update check.cjs: ' + a.slice(0, 50)); html = html.replace(a, () => b); };
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, inland, onMap, TIDE };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), page = await browser.newPage(), bad = []; page.on('pageerror', e => bad.push(e.message));
  await page.route('**/three.min.js', r => r.abort()); await page.setContent(html);
  await page.evaluate(() => {
    const at = (d, v) => ({ x: (v - d) * Math.SQRT1_2, y: (-v - d) * Math.SQRT1_2 });
    window.play = way => { // each step: how far inland, how far along the beach, for how many seconds, or until something is true
      N.restartGame(false, 'tide'); const s = N.s, b = s.objects[0], seen = [];
      for (const [d, v, secs, until] of way) { for (let i = 0; i < secs * 60 && !(until && until(s, b)); i++) { N.input.targetWorld = at(d, v); N.update(1 / 60); } seen.push({ boat: Math.round(N.inland(b.x, b.y)), afloat: Boolean(b.afloat), water: +N.onMap(s.tide, s.tide.level, b.x, b.y).toFixed(1), inland: s.tide.wet.reduce((n, w, q) => n + (w && s.tide.land[q] > 0 ? 1 : 0), 0) }); }
      return { state: b.state, log: s.tide.log, seen, over: document.getElementById('endOverlay').classList.contains('visible') };
    };
  });
  const check = (what, ok, got) => { console.log(`${ok ? 'ok  ' : 'BAD '}  ${what}: ${JSON.stringify(got)}`); if (!ok) bad.push(what); };
  let r = await page.evaluate(() => play([[-235, 0, 20]])); check('from the open sea nothing on land moves', r.seen[0].boat === 190 && r.log.overBar === null, r.seen);
  r = await page.evaluate(() => play([[190, 6, 15]])); check('gliding straight to the boat does not free it', r.state === 'idle' && r.log.triedDry !== null && !r.seen[0].afloat, [r.state, r.log]);
  r = await page.evaluate(() => play([[190, 6, 6], [20, 6, 10], [20, 6, 3]])); check('coming back to the sandbar afterwards does, and the test ends', r.state === 'eaten' && r.over, [r.log, r.seen]);
  for (const [d, v] of [[-20, 0], [0, 80], [20, 6], [40, -90], [70, 30]]) { r = await page.evaluate(([d, v]) => play([[d, v, 12]]), [d, v]); check(`waiting at ${d} inland, ${v} along`, r.state === 'eaten', r.log); }
  r = await page.evaluate(() => play([[20, 6, 8, (s, b) => b.afloat && N.inland(b.x, b.y) < 150], [-300, 0, 9]])); check('leave too soon and the boat is stranded again, nearer than before', r.state === 'idle' && !r.seen[1].afloat && r.seen[1].boat < 185 && r.seen[1].inland < 40, r.seen);
  r = await page.evaluate(() => play([[190, 6, 4], [60, 6, 9]])); check('a boat can always be freed', r.state === 'eaten', r.log);
  const ms = await page.evaluate(() => { N.restartGame(false, 'tide'); const t = performance.now(); for (let i = 0; i < 600; i++) N.update(1 / 60); return +((performance.now() - t) / 600).toFixed(2); }); check('a step is quick enough', ms < 4, ms + ' ms');
  await browser.close(); console.log(bad.length ? 'Failed: ' + bad.join('; ') : 'All good'); process.exit(bad.length ? 1 : 0);
})();
