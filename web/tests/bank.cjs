// Power-ups are kept when touched and used on a key or a tap: node tests/bank.cjs
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8');
  const swap = (a, b) => { if (!html.includes(a)) throw new Error('Hook not found: ' + a.slice(0, 50)); html = html.replace(a, () => b); };
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, get travel() { return travel }, update, restartGame, input, R: REMNANT };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  const browser = await chromium.launch(), bad = [], check = (what, ok, more = '') => { console.log((ok ? 'ok   ' : 'FAIL ') + what, more); if (!ok) bad.push(what); };
  for (const phone of [false, true]) {
    const page = await (await browser.newContext(phone ? { viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true } : { viewport: { width: 1280, height: 720 } })).newPage(), on = phone ? 'phone: ' : 'PC: ';
    page.on('pageerror', e => bad.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html);
    const run = f => page.evaluate(f), kept = () => run(() => JSON.stringify([N.s.bank, N.s.power && N.s.power.key]));
    await run(() => { window.steps = n => { for (let i = 0; i < n; i++) N.update(1 / 60); }; window.touch = key => { const p = N.s.player; N.s.remnants.push({ key, x: p.x, y: p.y, state: 'waiting', t: 1, shown: 0, far: 0, left: 8, stays: 8, vx: 0, vy: 0 }); steps(1); };
      window.end = () => { if (N.s.power) N.s.power.left = .001; steps(2); }; steps(30); touch('surge'); for (let i = 0; i < 5; i++) touch('time'); });
    check(on + 'touching keeps it and starts nothing, three of a kind at most', await kept() === '[{"surge":1,"time":3},null]', await kept());
    const use = async key => phone ? page.locator('#powerTray .slot').nth(['horizon', 'time', 'surge'].indexOf(key)).tap() : page.keyboard.press({ horizon: '1', time: '2', surge: '3' }[key]);
    await use('time'); await run(() => steps(1)); check(on + 'used when asked', await kept() === '[{"surge":1,"time":2},"time"]', await kept());
    check(on + 'the hole does not set off because of it', await run(() => !N.input.targetWorld));
    await use('surge'); check(on + 'one at a time, and nothing is lost by asking', await kept() === '[{"surge":1,"time":2},"time"]', await kept());
    await run(() => { end(); N.restartGame(true); steps(1); }); check(on + 'a restart gives back what came along: here nothing', await kept() === '[{},null]', await kept());
    check(on + 'nothing kept, nothing shown', await page.locator('#powerTray .slot:visible').count() === 0);
    await run(() => { N.s.bank = { time: 2, horizon: 1 }; N.s.player.tier = 4; steps(1); }); await use('horizon'); check(on + 'the event horizon is not wasted at Size 4', await kept() === '[{"time":2,"horizon":1},null]', await kept());
    await run(() => { N.s.status = 'won'; for (let i = 0; i < 1200 && N.s.level === 'reef' || N.travel; i++) N.update(1 / 60); steps(1); }); check(on + 'the rest goes along to the deep sea', await run(() => N.s.level) === 'deep' && await kept() === '[{"time":2,"horizon":1},null]', await kept());
    await use('time'); await run(() => steps(1)); check(on + 'and works there', await kept() === '[{"time":1,"horizon":1},"time"]', await kept());
    await run(() => { N.restartGame(true); steps(1); }); check(on + 'a restart there gives both back', await kept() === '[{"time":2,"horizon":1},null]', await kept());
  }
  await browser.close(); if (bad.length) { console.error('Failed', bad); process.exit(1); }
})();
