// The first minute of The Host (D-28, chase/rules.js): node tests/opening.cjs
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8'); const bad = [], swap = (a, b) => { if (!html.includes(a)) throw new Error('no ' + a); html = html.replace(a, () => b); };
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, bendAt, bendLong, wordless };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), page = await browser.newPage(); page.on('pageerror', e => bad.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html);
  let failed = 0; const check = (name, ok, more = '') => { did(); console.log(ok ? 'ok  ' : 'FAIL', name, more); if (!ok) failed++; };
  const alone = await page.evaluate(() => { N.restartGame(false, 'reef'); const s = N.s, x = s.player.x, y = s.player.y, one = s.opening.one, r = { bite: 0, wide: 0, runs: 0, inside: 0, out: 0, words: 0 }; const r0 = s.player.targetRadius;
    for (let t = 1 / 60; t < 20; t += 1 / 60) { N.update(1 / 60); if (!r.bite && s.eatenCount) r.bite = t; if (!r.wide && s.player.targetRadius > r0) r.wide = t; if (one.shy.mode !== 'graze' && !r.runs) r.runs = t; if (one.state === 'piped' && !r.inside) r.inside = t; if (r.inside && one.state === 'idle' && !r.out) r.out = t; if (s.news || (s.gains || []).length && !N.wordless(s) || document.getElementById('toast').classList.contains('show')) r.words++; } r.strayed = Math.hypot(s.player.x - x, s.player.y - y); return r; });
  const n = (k, v) => typeof v === 'number' ? +v.toFixed(2) : v;
  check('untouched, the hole takes its first bite within five seconds and grows', alone.bite > 0 && alone.bite < 5 && alone.wide < 5, JSON.stringify(alone, n)); check('  the striped one slips away into the vein within eight', alone.inside > 0 && alone.inside < 8 && alone.out > alone.inside); check('  not a word, and the hole stays about', !alone.words && alone.strayed < 330);
  // A player who goes after the first one round the outside of the bend, then goes after the second, either round again or straight across to the other mouth
  const play = how => page.evaluate(how => { N.restartGame(false, 'reef'); const s = N.s, p = s.player, b = s.bend, q = s.opening, one = q.one, two = q.two, B = b.ends[1], r = { one: 0, came: 0, bolt: 0, inside: 0, two: 0, home: 0, size: 0 }; let t = 0, u = 0; const step = (x, y) => { N.input.targetWorld = { x, y }; N.update(1 / 60); t += 1 / 60; }, gone = o => o.state !== 'idle' && o.state !== 'piped';
    const after = (o, cut) => { if (o.state !== 'piped') { u = 0; return step(o.x, o.y); } if (cut) { const c = b.ends[1 - o.pipe.from]; return step(c.x, c.y); } u += 205 / 60; const e = N.bendAt(b, o.pipe.from ? N.bendLong - u : u); step(e.x, e.y); };
    while (t < 60 && s.status === 'playing') { if (!r.size && p.tier > 1) r.size = t; if (gone(one) && !r.one) r.one = t; if (!q.two && !r.came) r.came = t; if (r.came && !r.bolt && two.shy.mode === 'kick') r.bolt = t; if (two.state === 'piped' && !r.inside) r.inside = t; if (gone(two) && !r.two) r.two = t; if (!q.clutch.length && !r.home) r.home = t;
      if (!gone(one)) after(one, false); else if (r.came && !gone(two)) after(two, how === 'cut'); else if (r.two) step(b.x - 400, b.y - 400); else { const f = s.objects.filter(o => o.state === 'idle' && o.tier === 1 && !o.stream && !o.shy && !o.school && !o.isBile && Math.hypot(o.x - b.x, o.y - b.y) < 420).sort((a, c) => Math.hypot(a.x - p.x, a.y - p.y) - Math.hypot(c.x - p.x, c.y - p.y))[0] || b; step(f.x, f.y); } }
    r.after = !s.opening; return r; }, how);
  const cut = await play('cut'), round = await play('round');
  check('the first one gets away once and can be had after that', cut.one > 3 && cut.one < 20, JSON.stringify(cut, n)); check('the second comes after it, runs into the same mouth, and is had at the exit by cutting across', cut.came > cut.one && cut.inside > cut.came && cut.two - cut.inside < 3.2 && cut.two < 40);
  check('going round the outside takes longer', !round.two || round.two - round.inside > cut.two - cut.inside + .4, JSON.stringify(round, n)); check('then the others come home, and the minute ends', cut.home > cut.two && cut.after);
  check('no errors', !bad.length, bad.join()); await browser.close(); console.log(failed ? failed + ' FAILED' : 'All good'); finish(failed);
})();
