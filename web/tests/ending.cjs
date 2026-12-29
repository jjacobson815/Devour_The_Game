// Checks The Host on its own (host.py): whole games by scripted players, out through the tear, the last picture and its card, and a replay.
// Usage: node web/tests/ending.cjs page.html [games]   (needs playwright, like play.cjs)
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), GAMES = +process.argv[3] || 4;
const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found: ' + a.slice(0, 50)); return s.split(a).join(b); };
let html = fs.readFileSync(process.argv[2], 'utf8');
html = swap(html, '  // Boot\n  resize();', '  window.N = { get s() { return state }, get outro() { return outro }, input, update, restartGame, T: TUNING, eatable, usePower };\n  // Boot\n  resize();');
html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
const players = swap(require('./players.cjs'), 'o.tier <= s.player.tier && !o.guard && !o.covered && !o.shut;', 'N.eatable(s.player, o);');
(async () => {
  const b = await chromium.launch(), page = await b.newPage(), errors = []; page.on('pageerror', e => errors.push(e.message));
  await page.route('**/three.min.js', r => r.abort()); await page.setContent(html); await page.evaluate(players);
  const before = await page.evaluate(() => { for (let i = 0; i < 60; i++) N.update(1 / 60); return N.s.timeElapsed; }); if (before) errors.push('the game ran behind the title page');
  if (await page.locator('[data-place]').count()) errors.push('there are still buttons to other places'); await page.click('#soloPlay');
  for (let g = 0; g < GAMES; g++) {
    const r = await page.evaluate(g => {
      const step = N.update; let out = 0; Object.defineProperty(N, 'update', { configurable: true, value: dt => { if (N.s.exit) { N.input.targetWorld = { x: N.s.exit.x, y: N.s.exit.y }; out += dt; } step(dt); } });
      const r = players.play('reef', g % 2 ? 'rush' : 'clever', { seed: 5 + g, limit: 420, each: s => { for (const k in s.bank) N.usePower(s, k); } }); Object.defineProperty(N, 'update', { configurable: true, value: step });
      const from = N.s, lit = Boolean(from.spots && from.exit && from.exit.through); for (let i = 0; i < 60 * 12; i++) N.update(1 / 60);
      return { status: r.status, sec: r.seconds, out: +out.toFixed(1), lit, level: N.s.level, over: N.s.status, animal: N.s.animal && N.s.animal.state, card: document.getElementById('soloEnd').classList.contains('visible') };
    }, g);
    const ok = r.status === 'won' && r.lit && r.level === 'deep' && r.over === 'over' && r.animal === 'idle' && r.card; did(); console.log(ok ? 'ok  ' : 'FAIL', JSON.stringify(r)); if (!ok) errors.push('game ' + g);
    await page.click('#soloAgain'); const a = await page.evaluate(() => ({ level: N.s.level, status: N.s.status, body: document.body.className, outro: N.outro, card: document.getElementById('soloEnd').classList.contains('visible') }));
    if (a.level !== 'reef' || a.status !== 'playing' || a.outro || a.card || a.body.includes('ending')) errors.push('no replay: ' + JSON.stringify(a));
  }
  await b.close(); console.log(errors.length ? 'FAILED ' + errors.join('; ') : 'All good'); finish(errors);
})();
