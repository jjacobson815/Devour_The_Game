// Goes from place to place and restarts with the new sound on, at the rates sound cards run at, and with a sound that fails at everything.
// Usage: node web/tests/sound.cjs page.html   (a page made by web/sound/page.py; needs playwright)
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs');
(async () => {
  let html = fs.readFileSync(process.argv[2], 'utf8'), bad = 0;
  const hook = '  // Boot\n  resize();'; if (!html.includes(hook)) throw new Error('Hook not found, update tests/sound.cjs');
  html = html.replace(hook, '  window.N = { get s() { return state }, get travel() { return travel }, sound };\n' + hook);
  const check = (what, ok, more = '') => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, more); if (!ok) bad++; };
  const browser = await chromium.launch({ args: ['--autoplay-policy=no-user-gesture-required'] });
  await Promise.all([44100, 48000, 96000, 'broken'].map(async rate => {
    const page = await browser.newPage(), faults = [], told = []; page.on('pageerror', e => faults.push(e.message)); page.on('console', m => /^Sound:|recording/.test(m.text()) && told.push(m.text()));
    await page.addInitScript(rate => { const A = window.AudioContext; window.AudioContext = class extends A { constructor() { super(rate === 'broken' ? {} : { sampleRate: rate }); } createBufferSource() { if (rate === 'broken') throw new Error('no sound'); return super.createBufferSource(); } }; }, rate);
    await page.route('**/three.min.js', r => r.fulfill({ body: 'window.THREE = {};', contentType: 'text/javascript' })); /* flat, and no card about it: library.cjs */ await page.route('http://x.test/', r => r.fulfill({ body: html, contentType: 'text/html' })); await page.goto('http://x.test/');
    await page.mouse.click(640, 500); await page.waitForTimeout(400);
    if (rate !== 'broken') check(`${rate}: the first place's recording plays`, await page.waitForFunction(() => N.sound.reel && N.sound.reel.length, null, { timeout: 15000 }).then(() => true, () => false));
    for (const to of ['deep', 'tide', 'orbit', 'star', 'galaxy']) {
      await page.evaluate(() => { N.s.player.mass = N.s.steps[4] + 9; N.s.status = 'won'; N.sound.playWin(); });
      const there = await page.waitForFunction(to => N.s.level === to && !N.travel && N.s.timeElapsed > .2, to, { timeout: 15000 }).then(() => true, () => false); check(`${rate}: a win leads on to ${to}`, there);
      if (rate !== 'broken') check(`${rate}: its recording plays`, await page.waitForFunction(() => N.sound.reel && N.sound.reel.length, null, { timeout: 15000 }).then(() => true, () => false));
    }
    const was = await page.evaluate(() => (window.was = N.s).timeElapsed); await page.click('#btnMenu'); await page.click('#btnRestart');
    check(`${rate}: Restart starts again and the game runs`, await page.waitForFunction(() => N.s !== window.was && N.s.timeElapsed > .1, null, { timeout: 8000 }).then(() => true, () => false), was.toFixed(1));
    check(`${rate}: nothing breaks`, !faults.length && (rate === 'broken' ? told.length > 0 : !told.length), [...faults, ...told].slice(0, 2).join(' | '));
  }));
  await browser.close(); console.log(bad ? bad + ' bad' : 'All good'); finish(bad);
})();
