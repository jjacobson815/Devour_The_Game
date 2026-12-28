// The two kinds of prey in The Host (chase/rules.js): node tests/chase.cjs
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8'); const bad = [], swap = (a, b) => { if (!html.includes(a)) throw new Error('no ' + a); html = html.replace(a, b); };
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, CHASE, fullSpeed, T: TUNING };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), page = await browser.newPage(); page.on('pageerror', e => bad.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html);
  let failed = 0; const check = (name, ok, more = '') => { console.log(ok ? 'ok  ' : 'FAIL', name, more); if (!ok) failed++; };
  const r = await page.evaluate(() => {
    const out = {}; N.restartGame('reef'); let s = N.s; const run = s.objects.filter(o => o.shy && o.shy.mouth);
    out.runners = run.length; out.old = s.objects.filter(o => o.shy && !o.shy.mouth).length; out.mouths = s.mouths.map(m => Math.min(...run.filter(o => o.shy.mouth === m).map(o => Math.round(Math.hypot(o.x - m.x, o.y - m.y)))));
    // One small runner, the hole coming from where it lives or cutting across to the mouth
    const chase = (how, n) => { N.restartGame('reef'); const s = N.s, p = s.player, o = s.objects.filter(o => o.shy && o.shy.mouth && o.tier === 1)[n * 2], M = o.shy.mouth; s.objects = s.objects.filter(q => q === o); s.streams = []; for (let i = 0; i < 40; i++) N.update(1 / 60);
      const hx = M.x - o.x, hy = M.y - o.y, h = Math.hypot(hx, hy), side = how === 'behind' ? Math.PI : 1.2, // 'trail' and 'cut' start from the same spot, to the side
        a = Math.atan2(hy, hx) + side; p.x = o.x + Math.cos(a) * 240; p.y = o.y + Math.sin(a) * 240; p.vx = p.vy = 0;
      const full = N.fullSpeed(p), log = { top: 0, coast: 0, kicks: 0, t: 0, path: 0 }; let was = 'graze', lx = p.x, ly = p.y;
      for (let i = 0; i < 1500 && s.objects.includes(o) && o.state === 'idle'; i++) { const m = o.shy, far = Math.hypot(M.x - o.x, M.y - o.y) || 1, lead = Math.min(far, Math.hypot(o.x - p.x, o.y - p.y) * .6), t = how === 'cut' && m.mode !== 'graze' ? { x: o.x + (M.x - o.x) / far * lead, y: o.y + (M.y - o.y) / far * lead } : o; const dx = t.x - p.x, dy = t.y - p.y, d = Math.hypot(dx, dy) || 1; N.input.keys = N.input.keys || {}; N.input.x = dx / d; N.input.y = dy / d; window.push(dx / d, dy / d);
        N.update(1 / 60); if (m.mode === 'kick' && was !== 'kick') log.kicks++; was = m.mode; if (m.mode === 'kick') log.top = Math.max(log.top, o.swim / full); if (m.mode === 'coast' && m.t > .8 && Math.hypot(M.x - o.x, M.y - o.y) > 60) log.coast = Math.max(log.coast, o.swim / full); log.path += Math.hypot(p.x - lx, p.y - ly); lx = p.x; ly = p.y; log.t += 1 / 60; }
      log.caught = o.state !== 'idle' || !s.objects.includes(o); return log; };
    // the hole's own steering, set straight on its speed so the test doesn't depend on keys
    window.push = (x, y) => { const p = N.s.player, f = N.fullSpeed(p); p.vx = x * f; p.vy = y * f; };
    out.behind = [0, 1].map(n => chase('behind', n)); out.trail = [0, 1].map(n => chase('trail', n)); out.cut = [0, 1].map(n => chase('cut', n)); return out;
  });
  check('every herd in The Host has a mouth to run for', r.runners > 0 && !r.old, `${r.runners} runners, ${r.mouths.length} mouths, ${r.mouths.join(' ')} away`);
  for (const how of ['behind', 'trail', 'cut']) for (const l of r[how]) { check(`${how}: caught after one kick`, l.caught && l.kicks === 1, JSON.stringify(l, (k, v) => typeof v === 'number' ? +v.toFixed(2) : v)); if (l.top) check('  the kick is faster than the hole, the coast much slower', l.top > 1.05 && l.top < 1.3 && l.coast < .45); }
  check('cutting across is no slower than following the tail', r.cut.every((c, i) => c.t <= r.trail[i].t + .1));
  check('no errors', !bad.length, bad.join()); await browser.close(); console.log(failed ? failed + ' FAILED' : 'All good'); process.exit(failed ? 1 : 0);
})();
