// Your place is kept, a lost 3D picture comes back, and the Android app's page needs no internet: node tests/place.cjs
const { chromium } = require('playwright'), fs = require('fs'), os = require('os'), path = require('path'), { execFileSync } = require('child_process'), { did, finish } = require('./finish.cjs');
const WEB = path.join(__dirname, '..'), PY = process.env.PYTHON || (process.platform === 'win32' ? 'python' : 'python3');
const LIB = path.join(path.dirname(require.resolve('three/package.json')), 'build', 'three.min.js'), three = fs.readFileSync(LIB, 'utf8');
(async () => {
  const swap = (html, a, b) => { if (html.split(a).length !== 2) throw new Error('Hook not found, update tests/place.cjs: ' + a.slice(0, 50)); return html.replace(a, () => b); };
  const hooked = html => swap(html, '  // Boot\n  resize();', '  window.N = { get s() { return state }, get blind() { return blind }, sound, startTravel, restartGame, drawn: Boolean(gfx) };\n  // Boot\n  resize();');
  const main = hooked(fs.readFileSync(path.join(WEB, 'index.html'), 'utf8')), bad = [], check = (what, ok, more) => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, more === undefined ? '' : JSON.stringify(more)); if (!ok) bad.push(what); };
  const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
  // Every page here has an address of its own, since a page without one can't keep anything. drawn: with the 3D library
  const visit = async (html, drawn) => {
    const context = await browser.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true }), page = await context.newPage(), asked = []; page.on('pageerror', e => bad.push(e.message));
    await page.route('**/*', r => { const url = r.request().url(); if (url === 'http://game.test/') return r.fulfill({ body: html, contentType: 'text/html' }); asked.push(url); return drawn && url.endsWith('/three.min.js') ? r.fulfill({ body: three, contentType: 'text/javascript' }) : r.abort(); });
    await page.goto('http://game.test/'); return { page, asked, context };
  };
  const now = page => page.evaluate(() => ({ level: N.s.level, bank: N.s.bank, muted: N.sound.muted, quiet: Boolean(N.sound.quiet) })), keep = (page, v) => page.evaluate(v => localStorage.setItem('accretion-place', v), v);

  // 1) The place
  { const { page, context } = await visit(main, false), first = await now(page); check('a first visit starts in The Host with nothing saved', first.level === 'reef' && !Object.keys(first.bank).length, first);
    await page.evaluate(() => { N.s.bank = { time: 2, horizon: 1 }; N.restartGame(true, 'tide', true); N.s.bank.time = 0; }); await page.click('#btnMenu'); await page.click('#btnMute'); await page.reload(); const back = await now(page);
    check('a closed page opens where you were, with the power-ups you came with, not what was left of them', back.level === 'tide' && back.bank.time === 2 && back.bank.horizon === 1, back); check('  and with the sound still off', back.muted && !back.quiet);
    await page.evaluate(() => { N.s.bank = {}; N.restartGame(true); }); check('  and Restart gives the same back', (await now(page)).bank.time === 2);
    for (const [what, v] of [['words that are no record', 'x{'], ['a place there is none of', '{"level":"nowhere"}'], ['a name every object has', '{"level":"constructor"}'], ['null', 'null']]) { await keep(page, v); await page.reload(); check('the game starts afresh from ' + what, (await now(page)).level === 'reef'); }
    await keep(page, '{"level":"deep","bank":{"time":99,"surge":-4,"horizon":"x","other":3}}'); await page.reload(); const odd = await now(page); check('no more power-ups come back than can be held', odd.level === 'deep' && JSON.stringify(odd.bank) === '{"time":3}', odd.bank); await context.close(); }
  { const host = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'accretion-place-')), 'host.html'); execFileSync(PY, [path.join(WEB, 'host.py'), host, '--chase']); const html = fs.readFileSync(host, 'utf8');
    check('The Host on its own keeps no place', html.includes('KEEP_PLACE = false,')); fs.rmSync(path.dirname(host), { recursive: true }); }

  // 2) The picture
  { const { page, context } = await visit(main, true); check('the 3D picture is drawn', await page.evaluate(() => N.drawn)); await page.evaluate(() => N.restartGame(false, 'deep')); await page.waitForTimeout(600);
    const lose = () => page.evaluate(() => { window.mark = true; const c = document.getElementById('glCanvas').getContext('webgl2') || document.getElementById('glCanvas').getContext('webgl'); window.X = window.X || c.getExtension('WEBGL_lose_context'); X.loseContext(); });
    const time = () => page.evaluate(() => N.s.timeElapsed); await lose(); await page.waitForFunction(() => N.blind > 0); const a = await time(); await page.waitForTimeout(700); const b = await time(); check('the game waits while the picture is gone', a === b, [a, b]);
    await page.evaluate(() => X.restoreContext()); await page.waitForFunction(t => N.blind === 0 && N.s.timeElapsed > t, b, { timeout: 15000 }); check('  and goes on when it is back, without starting afresh', await page.evaluate(() => window.mark === true));
    const afresh = page.waitForEvent('load', { timeout: 40000 }).then(() => true, () => false); await lose(); check('a picture that stays away starts the page afresh', await afresh && await page.evaluate(() => !window.mark && N.drawn)); check('  in the same place', (await now(page)).level === 'deep');
    const again = page.waitForEvent('load', { timeout: 9000 }).then(() => true, () => false); await lose(); check('  but not over and over', !(await again)); await context.close(); }

  // 3) The app's page
  { const out = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'accretion-app-')), 'app.html'); execFileSync(PY, [path.join(WEB, 'android', 'page.py'), out, path.join(WEB, 'index.html'), LIB]);
    const { page, asked, context } = await visit(hooked(fs.readFileSync(out, 'utf8')), false); await page.waitForTimeout(500); check("the app's page draws in 3D without asking the internet for anything", await page.evaluate(() => N.drawn) && !asked.filter(u => !u.endsWith('/favicon.ico')).length, asked); await context.close(); fs.rmSync(path.dirname(out), { recursive: true }); }
  await browser.close(); console.log(bad.length ? 'Failed: ' + bad.join('; ') : 'All good'); finish(bad);
})();
