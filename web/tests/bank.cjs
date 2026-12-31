// Power-ups are kept when touched and used on a key or a tap: node tests/bank.cjs
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8');
  const swap = (a, b) => { if (!html.includes(a)) throw new Error('Hook not found: ' + a.slice(0, 50)); html = html.replace(a, () => b); };
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, get travel() { return travel }, update, restartGame, input, R: REMNANT };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), bad = [], check = (what, ok, more = '') => { did(); console.log((ok ? 'ok   ' : 'FAIL ') + what, more); if (!ok) bad.push(what); };
  for (const phone of [false, true]) {
    const page = await (await browser.newContext(phone ? { viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true } : { viewport: { width: 1280, height: 720 } })).newPage(), on = phone ? 'phone: ' : 'PC: ';
    page.on('pageerror', e => bad.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html);
    const run = (f, a) => page.evaluate(f, a), kept = () => run(() => JSON.stringify([N.s.bank, N.s.power && N.s.power.key]));
    await run(() => { window.steps = n => { for (let i = 0; i < n; i++) N.update(1 / 60); }; window.touch = key => { const p = N.s.player; N.s.remnants.push({ key, x: p.x, y: p.y, state: 'waiting', t: 1, shown: 0, far: 0, left: 8, stays: 8, vx: 0, vy: 0 }); steps(1); };
      window.end = () => { if (N.s.power) N.s.power.left = .001; steps(2); }; N.s.opening = null; steps(30); touch('surge'); for (let i = 0; i < 3; i++) touch('time'); });
    check(on + 'touching keeps it and starts nothing', await kept() === '[{"surge":1,"time":3},null]', await kept());
    await run(() => touch('time')); check(on + 'a fourth goes off at once, for free, and the three stay', await kept() === '[{"surge":1,"time":3},"time"]', await kept()); await run(() => end());
    const use = async key => phone ? page.locator('#powerTray .slot').nth(['horizon', 'time', 'surge'].indexOf(key)).tap() : page.keyboard.press({ horizon: '1', time: '2', surge: '3' }[key]);
    await use('time'); await run(() => steps(1)); check(on + 'used when asked', await kept() === '[{"surge":1,"time":2},"time"]', await kept());
    check(on + 'the hole does not set off because of it', await run(() => !N.input.targetWorld));
    await use('surge'); check(on + 'one at a time, and nothing is lost by asking', await kept() === '[{"surge":1,"time":2},"time"]', await kept());
    await run(() => { end(); N.restartGame(true); steps(1); }); check(on + 'a restart gives back what came along: here nothing', await kept() === '[{},null]', await kept());
    check(on + 'nothing kept, nothing shown', await page.locator('#powerTray').evaluate(e => { e.style.transition = 'none'; return getComputedStyle(e).visibility; }) === 'hidden');
    await run(() => { N.s.opening = null; N.s.player.tier = 2; touch('surge'); touch('surge'); }); await page.waitForTimeout(1300); const box = i => page.locator('#powerTray .slot').nth(i).boundingBox(), B = [await box(0), await box(1), await box(2)], vw = phone ? 390 : 1280;
    check(on + 'three places in a row at the bottom, big and well apart', B.every(b => b.width >= 64 && b.y > (phone ? 844 : 720) * .8) && B[1].x - B[0].x - B[0].width >= (phone ? 20 : 8) && Math.abs(B[1].x + B[1].width / 2 - vw / 2) < 3, JSON.stringify(B.map(b => [b.x, b.y, b.width].map(Math.round))));
    check(on + 'dots show how many', await run(() => [...document.querySelectorAll('#powerTray .slot')].map(e => e.querySelectorAll('.full').length).join()) === '0,0,2'); check(on + 'nothing pulses once one has been used', await page.locator('.slot.learn').count() === 0);
    const c = b => [b.x + b.width / 2, b.y + b.height / 2], drag = (from, to) => run(([f, t, W]) => { const e = document.elementFromPoint(...f), fire = (type, [x, y]) => e.dispatchEvent(new PointerEvent(type, { bubbles: true, cancelable: true, pointerId: 7, isPrimary: true, pointerType: W ? 'touch' : 'mouse', button: 0, buttons: 1, clientX: x, clientY: y })); fire('pointerdown', f); for (let k = 1; k <= 8; k++) fire('pointermove', [f[0] + (t[0] - f[0]) * k / 8, f[1] + (t[1] - f[1]) * k / 8]); steps(3); fire('pointerup', t); steps(1); }, [from, to, phone]);
    const mid = c(B[2]); await drag([mid[0], mid[1] - 130], mid); await drag(mid, [mid[0] - 60, mid[1] - 90]); check(on + 'steering across it or off it sets nothing off', await kept() === '[{"surge":2},null]', await kept());
    if (phone) { const go = await run(async () => { const cv = document.getElementById('gameCanvas'), f = (type, x, y) => cv.dispatchEvent(new PointerEvent(type, { bubbles: true, cancelable: true, pointerId: 9, isPrimary: true, pointerType: 'touch', button: 0, buttons: 1, clientX: x, clientY: y })); f('pointerdown', 100, 500); f('pointermove', 170, 500); steps(40); const p = N.s.player, v = Math.hypot(p.vx, p.vy); f('pointerup', 170, 500); steps(12); window.was = [v, p.vx, p.vy]; return v; }); await page.locator('#powerTray .slot').nth(2).tap(); const r = await run(() => { steps(20); const p = N.s.player, [v, x, y] = was; return [(p.vx * x + p.vy * y) / Math.hypot(x, y) / v, N.s.power && N.s.power.key]; }); check(on + 'one thumb: it goes on the way it was going during the tap', go > 100 && r[0] > .7 && r[1] === 'surge', JSON.stringify(r)); await run(() => { steps(120); end(); }); }
    await run(() => { N.s.bank = { time: 2, horizon: 1 }; N.s.player.tier = 4; steps(1); }); await use('horizon'); check(on + 'the event horizon is not wasted at Size 4', await kept() === '[{"time":2,"horizon":1},null]', await kept());
    await run(() => { N.s.status = 'won'; for (let i = 0; i < 1200 && N.s.level === 'reef' || N.travel; i++) N.update(1 / 60); steps(1); }); check(on + 'the rest goes along to the deep sea', await run(() => N.s.level) === 'deep' && await kept() === '[{"time":2,"horizon":1},null]', await kept());
    await use('time'); await run(() => steps(1)); check(on + 'and works there', await kept() === '[{"time":1,"horizon":1},"time"]', await kept());
    await run(() => { N.restartGame(true); steps(1); }); check(on + 'a restart there gives both back', await kept() === '[{"time":2,"horizon":1},null]', await kept());
  }
  // While the last of the boss is falling in the win is certain, so nothing kept is used up. While one half of The Host's boss is still loose, it is used as always
  { const page = await browser.newPage(); page.on('pageerror', e => bad.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html);
    const press = async (level, falling) => { const out = [];
      for (const [i, key] of ['horizon', 'time', 'surge'].entries()) {
        await page.evaluate(([level, falling]) => { N.restartGame(false, level); const s = N.s, p = s.player, b = s.boss, fall = b => Object.assign(b, { state: 'tipping', tipProgress: 0, startX: p.x, startY: p.y, x: p.x, y: p.y }); s.opening = null; p.tier = 4; p.mass = s.steps[3] + 1; s.objects = []; s.schools = []; s.bank = { horizon: 2, time: 2, surge: 2 }; b.anchorsRemaining = 0; fall(b); if (level === 'galaxy') s.far.phase = 'swallow';
          if (falling) { s.split = { t: 9, a: 0 }; s.twin = { ...b }; if (falling === 1) Object.assign(s.twin, { state: 'vulnerable', x: 600, y: 600 }); } for (let i = 0; i < 6; i++) N.update(1 / 60); }, [level, falling]);
        await page.keyboard.press(String(i + 1)); out.push(await page.evaluate(() => [N.s.status, N.s.boss.state, N.s.bank.horizon + N.s.bank.time + N.s.bank.surge, N.s.power ? N.s.power.key : '-'].join(' ')));
        if (!falling) out.push(await page.evaluate(() => { for (let i = 0; i < 600 && N.s.status === 'playing'; i++) N.update(1 / 60); return N.s.status; })); }
      return out; };
    for (const level of ['reef', 'deep', 'tide', 'orbit', 'star', 'galaxy']) { const r = await press(level, 0); check(level + ': while the boss is falling in, no kept power-up is used up, and the win follows', r.every((x, i) => x === (i % 2 ? 'won' : 'playing tipping 6 -')), r.join(' | ')); }
    const one = await press('reef', 1), both = await press('reef', 2); check('reef: with one half falling in and the other still loose they work', one[1] === 'playing tipping 5 time' && one[2] === 'playing tipping 5 surge', one.join(' | ')); check('reef: with both halves falling in they are kept', both.every(x => x === 'playing tipping 6 -'), both.join(' | ')); }
  await browser.close(); if (bad.length) console.error('Failed', bad); finish(bad);
})();
