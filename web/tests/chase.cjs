// The two kinds of prey in The Host (chase/rules.js): node tests/chase.cjs
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8'); const bad = [], swap = (a, b) => { if (!html.includes(a)) throw new Error('no ' + a); html = html.replace(a, b); };
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, CHASE, BEND, bendAt, bendLong, fullSpeed, T: TUNING };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), page = await browser.newPage(); page.on('pageerror', e => bad.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html);
  let failed = 0; const check = (name, ok, more = '') => { console.log(ok ? 'ok  ' : 'FAIL', name, more); if (!ok) failed++; };
  const r = await page.evaluate(() => {
    const out = {}; N.restartGame('reef'); let s = N.s; const run = s.objects.filter(o => o.shy && o.shy.mouth);
    out.runners = run.length; out.old = s.objects.filter(o => o.shy && !o.shy.mouth).length; out.mouths = s.mouths.map(m => Math.min(...run.filter(o => o.shy.mouth === m).map(o => Math.round(Math.hypot(o.x - m.x, o.y - m.y)))));
    // One small runner, the hole coming from where it lives or cutting across to the mouth
    const chase = (how, n) => { N.restartGame('reef'); const s = N.s, p = s.player, o = s.objects.filter(o => o.shy && o.shy.mouth && o.tier === 1 && !o.shy.mouth.bend)[n * 2], M = o.shy.mouth; s.objects = s.objects.filter(q => q === o); s.streams = []; for (let i = 0; i < 40; i++) N.update(1 / 60);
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
  const b = await page.evaluate(() => { const go = how => { N.restartGame('reef'); const s = N.s, p = s.player, b = s.bend, q = s.objects.filter(o => o.shy && o.shy.clutch !== undefined), [A, B] = b.ends, c = Math.cos(b.face), d = Math.sin(b.face); s.objects = q.slice(); s.schools = []; let z = 0, piped = 0, late = 0, t = 0, u = 0;
      p.x = A.x - c * 460; p.y = A.y - d * 460; const steer = (x, y) => { N.input.targetWorld = { x, y }; N.update(1 / 60); piped = Math.max(piped, q.filter(o => o.state === 'piped').length); }, left = () => q.filter(o => o.state === 'idle').sort((a, b) => Math.hypot(a.x - p.x, a.y - p.y) - Math.hypot(b.x - p.x, b.y - p.y))[0];
      while (z++ < 900 && !q.some(o => o.state === 'piped')) { const o = left(); steer(o.x, o.y); }
      while (t < 9) { t += 1 / 60; if (how === 'cover') steer(B.x, B.y); else if (how === 'round') { u = Math.min(N.bendLong, u + 1 / 60 * N.fullSpeed(p)); const e = N.bendAt(b, u); steer(e.x, e.y); } else steer(A.x - c * 700, A.y - d * 700); if (how === 'cover' && !q.some(o => ['piped'].includes(o.state)) && t > 3) break; }
      return { piped, eaten: q.filter(o => o.state === 'eaten' || o.state === 'tipping').length, loose: q.filter(o => o.state === 'idle').length, t }; };
    return { placed: Math.round(N.s.bend.room), cover: go('cover'), round: go('round'), away: go('away') }; });
  check('the bent vein has room', b.placed > 0, b.placed); check('far mouth covered: the whole clutch slides in', b.cover.eaten === 6, JSON.stringify(b.cover)); check('gone the long way round: far fewer', b.round.eaten < b.cover.eaten, JSON.stringify(b.round)); check('nobody there: they come out again', b.away.piped > 0 && b.away.eaten + b.away.loose === 6 && b.away.loose > 2, JSON.stringify(b.away));
  check('no errors', !bad.length, bad.join()); await browser.close(); console.log(failed ? failed + ' FAILED' : 'All good'); process.exit(failed ? 1 : 0);
})();
