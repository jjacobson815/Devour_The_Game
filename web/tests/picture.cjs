// A lost 3D picture comes back, and the page inside the apps needs no internet: node tests/picture.cjs
const { chromium } = require('playwright'), fs = require('fs'), os = require('os'), path = require('path'), { execFileSync } = require('child_process'), { did, finish } = require('./finish.cjs');
const WEB = path.join(__dirname, '..'), PY = process.env.PYTHON || (process.platform === 'win32' ? 'python' : 'python3');
const LIB = path.join(path.dirname(require.resolve('three/package.json')), 'build', 'three.min.js'), three = fs.readFileSync(LIB, 'utf8');
(async () => {
  const swap = (html, a, b) => { if (html.split(a).length !== 2) throw new Error('Hook not found, update tests/picture.cjs: ' + a.slice(0, 50)); return html.replace(a, () => b); };
  const hooked = html => swap(html, '  // Boot\n  resize();', '  window.N = { get s() { return state }, get blind() { return blind }, sound, startTravel, restartGame, drawn: Boolean(gfx) };\n  // Boot\n  resize();');
  const main = hooked(fs.readFileSync(path.join(WEB, 'index.html'), 'utf8')), bad = [], check = (what, ok, more) => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, more === undefined ? '' : JSON.stringify(more)); if (!ok) bad.push(what); };
  const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
  // Every page here has an address of its own, since a page without one can't keep anything. drawn: with the 3D library
  const visit = async (html, drawn, before) => {
    const context = await browser.newContext({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true }), page = await context.newPage(), asked = []; page.on('pageerror', e => bad.push(e.message)); if (before) await page.addInitScript(before);
    await page.route('**/*', r => { const url = r.request().url(); if (url === 'http://game.test/') return r.fulfill({ body: html, contentType: 'text/html' }); asked.push(url); return drawn && url.endsWith('/three.min.js') ? r.fulfill({ body: three, contentType: 'text/javascript' }) : r.abort(); });
    await page.goto('http://game.test/'); return { page, asked, context };
  };
  const now = page => page.evaluate(() => ({ level: N.s.level })), goOn = page => page.evaluate(() => { document.getElementById('btnContinue').click(); });

  // 1) The picture
  { const { page, context } = await visit(main, true); check('the 3D picture is drawn', await page.evaluate(() => N.drawn)); await page.evaluate(() => N.restartGame(false, 'deep')); await page.waitForTimeout(600);
    const lose = () => page.evaluate(() => { window.mark = true; const c = document.getElementById('glCanvas').getContext('webgl2') || document.getElementById('glCanvas').getContext('webgl'); window.X = window.X || c.getExtension('WEBGL_lose_context'); X.loseContext(); });
    const time = () => page.evaluate(() => N.s.timeElapsed);
    // How many colours stand on the 3D canvas right after the game's own frame; an empty one has a single one
    const colours = () => page.evaluate(() => new Promise(done => requestAnimationFrame(() => { const c = document.getElementById('glCanvas'), g = c.getContext('webgl2') || c.getContext('webgl'), all = new Set(), px = new Uint8Array(4); for (let x = 1; x < 12; x++) for (let y = 1; y < 20; y++) { g.readPixels(c.width * x / 12 | 0, c.height * y / 20 | 0, 1, 1, g.RGBA, g.UNSIGNED_BYTE, px); all.add(px.join()); } done(all.size); })));
    const before = await colours(); check('  and can be seen', before > 20, before);
    await lose(); await page.waitForFunction(() => N.blind > 0); const a = await time(); await page.waitForTimeout(700); const b = await time(); check('the game waits while the picture is gone', a === b, [a, b]);
    await page.evaluate(() => X.restoreContext()); await goOn(page); await page.waitForFunction(t => N.blind === 0 && N.s.timeElapsed > t, b, { timeout: 15000 }); check('  and goes on when it is back, without starting afresh', await page.evaluate(() => window.mark === true)); const after = await colours(); check('  and the picture can be seen again', after > 20, after);
    for (const how of ['a trip', 'a new start']) { const n = bad.length; await page.evaluate(trip => { if (trip) N.startTravel(N.s); else N.restartGame(false, 'deep'); X.loseContext(); }, how === 'a trip'); await page.waitForTimeout(500); await page.evaluate(() => X.restoreContext()); await page.waitForFunction(() => N.blind === 0); await page.waitForTimeout(300); await goOn(page); check('  nothing is drawn while it is gone during ' + how, bad.length === n); }
    await page.evaluate(() => { Object.defineProperty(document, 'hidden', { configurable: true, get: () => true }); }); await lose(); await page.waitForTimeout(6000); check('time in the background does not count', await page.evaluate(() => window.mark === true && N.blind < .3)); await page.evaluate(() => { delete document.hidden; });
    check('a picture that stays away starts the page afresh', await page.waitForEvent('load', { timeout: 40000 }).then(() => true, () => false) && await page.evaluate(() => !window.mark && N.drawn)); check('  in the same place', (await now(page)).level === 'tide');
    const again = page.waitForEvent('load', { timeout: 9000 }).then(() => true, () => false); await lose(); check('  but not over and over', !(await again)); await context.close(); }
  { const { page, context } = await visit(main, true, () => { const put = Storage.prototype.setItem; Storage.prototype.setItem = function (k, v) { if (this === sessionStorage) throw new Error('no'); return put.call(this, k, v); }; });
    await page.waitForTimeout(500); await page.evaluate(() => { window.mark = true; const c = document.getElementById('glCanvas'); (c.getContext('webgl2') || c.getContext('webgl')).getExtension('WEBGL_lose_context').loseContext(); }); await page.waitForFunction(() => /Tap to bring it back/.test(document.getElementById('doorNote').textContent), null, { timeout: 40000 }); check('where a fresh start can’t be remembered, it asks for a tap', await page.evaluate(() => window.mark === true));
    const load = page.waitForEvent('load', { timeout: 9000 }).then(() => true, () => false); await page.touchscreen.tap(200, 40); check('  and a tap brings the picture back', await load && await page.evaluate(() => !window.mark && N.drawn)); await context.close(); }

  // 2) The app's page
  { const out = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'accretion-app-')), 'app.html'); const dir = path.dirname(out), wide = path.join(dir, 'wide.html'), full = path.join(dir, 'full.html'), app = (to, from) => execFileSync(PY, [path.join(WEB, 'android', 'page.py'), to, from, LIB], { stdio: 'pipe' });
    execFileSync(PY, [path.join(WEB, 'wide.py'), wide]); execFileSync(PY, [path.join(WEB, 'sound', 'page.py'), full, wide]); app(out, full); // (as android/build.py does)
    fs.writeFileSync(wide, main.match(/<script src="[^"]+three\.min\.js"><\/script>/)[0]); let refused = false; try { app(full, wide); } catch (e) { refused = /not the whole game/.test(String(e.stderr)); } check('a page without the game in it is refused', refused);
    const { page, asked, context } = await visit(hooked(fs.readFileSync(out, 'utf8')), false); await page.waitForTimeout(500); check("the app's page draws in 3D without asking the internet for anything", await page.evaluate(() => N.drawn) && !asked.filter(u => !u.endsWith('/favicon.ico')).length, asked); await context.close(); fs.rmSync(path.dirname(out), { recursive: true }); }
  await browser.close(); console.log(bad.length ? 'Failed: ' + bad.join('; ') : 'All good'); finish(bad);
})();
