// The 3D library comes late or not at all: the player is told within 10 seconds, and "Try again" brings the picture. Usage: node web/tests/library.cjs [page.html]
// The page is served as a site and its own loop runs, so that a reload and the wait are the real ones.
const { chromium } = require('playwright'), fs = require('fs'), path = require('path'), { did, finish } = require('./finish.cjs');
const three = fs.readFileSync(path.join(path.dirname(require.resolve('three/package.json')), 'build', 'three.min.js'), 'utf8'), LEVELS = ['reef', 'deep', 'tide', 'orbit', 'star', 'galaxy'];
(async () => {
  let html = fs.readFileSync(process.argv[2] || path.join(__dirname, '..', 'index.html'), 'utf8');
  const hook = '  // Boot\n  resize();'; if (!html.includes(hook)) throw new Error('Hook not found, update tests/library.cjs');
  html = html.replace(hook, () => '  window.N = { get s() { return state }, get gfx() { return gfx }, restartGame, input };\n' + hook);
  const bad = [], check = (what, ok, more) => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, more === undefined ? '' : JSON.stringify(more)); if (!ok) bad.push(what); }, rest = ms => new Promise(q => setTimeout(q, ms));
  const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
  // A page whose library is given ('come'), refused ('refuse') or held back ('hold') until let() is called
  const open = async (phone, how) => {
    const page = await browser.newPage(phone ? { viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true } : { viewport: { width: 1280, height: 720 } }), held = []; page.how = how; page.asked = 0;
    const give = r => r.fulfill({ body: three, contentType: 'text/javascript' }).catch(() => {}); page.let = () => { page.how = 'come'; held.splice(0).forEach(give); };
    page.on('pageerror', e => bad.push(e.message)); await page.route('http://x.test/', r => r.fulfill({ body: html, contentType: 'text/html' }));
    await page.route('**/three.min.js', r => { page.asked++; if (page.how === 'come') give(r); else if (page.how === 'refuse') r.abort(); else held.push(r); });
    page.began = Date.now(); page.goto('http://x.test/').catch(() => {}); await page.waitForSelector('#gameCanvas', { state: 'attached' }); return page;
  };
  // The card as a player has it: up, its words and its first button wholly on the screen, big enough, and nothing in front of them
  const card = page => page.evaluate(() => {
    const top = e => { const b = e.getBoundingClientRect(), hit = document.elementFromPoint(b.x + b.width / 2, b.y + b.height / 2); return b.width > 0 && b.x >= 0 && b.y >= 0 && b.right <= innerWidth && b.bottom <= innerHeight && e.contains(hit); };
    const words = ['pictureTitle', 'pictureText'].map(i => document.getElementById(i)), button = document.getElementById('btnPictureAgain');
    return Boolean(button) && [...words, button].every(top) && words.every(e => parseFloat(getComputedStyle(e).fontSize) >= 13) && /3D picture/.test(words[0].textContent) && /try again/i.test(words[1].textContent) && button.textContent === 'Try again';
  });
  const until = async (page, f, ms, arg) => { for (const end = Date.now() + ms; Date.now() < end; await rest(100)) if (await (f === card ? card(page) : page.evaluate(f, arg)).catch(() => false)) return true; return false; };
  const drawn = () => { const g = document.getElementById('glCanvas'); return Boolean(window.N && N.gfx) && !document.querySelector('#pictureOverlay.visible') && g.width > 1; };
  // The 3D canvas really holds a picture: some of its points are not empty just after a frame
  const painted = page => page.evaluate(() => new Promise(done => { const g = document.getElementById('glCanvas'); let n = 0; const look = () => { const c = document.createElement('canvas'); c.width = c.height = 40; const x = c.getContext('2d'); x.drawImage(g, 0, 0, 40, 40); const some = x.getImageData(0, 0, 40, 40).data.filter((v, i) => i % 4 === 3 && v > 0).length; if (some > 100 || ++n > 40) done(some > 100); else requestAnimationFrame(look); }; requestAnimationFrame(look); }));
  const up = page => page.evaluate(() => Boolean(document.querySelector('#pictureOverlay.visible')));

  for (const phone of [false, true]) {
    const on = phone ? 'phone' : 'PC', press = (page, id) => phone ? page.locator(id).tap() : page.locator(id).click();
    { const page = await open(phone, 'come'), ok = await until(page, drawn, 20000); await rest(6500); check(on + ': with the library there the card never shows', ok && !(await up(page)) && await painted(page)); await page.close(); }

    { const page = await open(phone, 'hold'), told = await until(page, card, 10000), after = (Date.now() - page.began) / 1000; check(on + ': the library is held back at the start: the card is there within 10 seconds', told && after < 10, after);
      page.how = 'come'; if (told) await press(page, '#btnPictureAgain'); check(on + ': "Try again" then starts the game with its 3D picture', told && await until(page, drawn, 20000) && page.asked === 2 && await painted(page), page.asked); await page.close(); }

    { const page = await open(phone, 'hold'), told = await until(page, card, 10000); page.let(); check(on + ': a library that comes late takes the card away by itself', told && await until(page, drawn, 20000) && await painted(page)); await page.close(); }

    { const page = await open(phone, 'refuse'), told = await until(page, card, 10000); if (told) await press(page, '#btnPictureWithout'); await rest(300);
      const t = await page.evaluate(() => N.s.timeElapsed), flat = told && !(await up(page)) && await until(page, t => N.s.timeElapsed > t, 5000, t); await page.evaluate(() => N.restartGame(false, 'reef')); await rest(300); const same = !(await up(page));
      check(on + ': "Play without it" lets the flat game go on, and a restart does not ask again', flat && same, [told, flat, same]); await page.close(); }

    for (const level of LEVELS) { // refused at the start, then refused, held back and given in this place
      const page = await open(phone, 'refuse'); await until(page, () => Boolean(window.N && N.s), 20000); let told = await until(page, card, 10000);
      if (told && level !== 'reef') await press(page, '#btnPictureWithout'); await page.evaluate(l => { N.restartGame(false, l); N.s.opening = null; N.s.bank = { time: 1 }; }, level); await rest(300); told = told && await until(page, card, 10000);
      check(`${on}, ${level}: the library is refused: the card is there${level === 'reef' ? '' : ', although it was sent away in the place before'}`, told);
      const was = await page.evaluate(() => { window.OLD = N.s; return N.s.timeElapsed; }); await page.keyboard.press('2'); await page.keyboard.down('KeyD'); await rest(600); await page.keyboard.up('KeyD');
      const waits = await page.evaluate(t => N.s.timeElapsed === t && N.s.bank.time === 1 && !N.s.power && !N.input.keys.size, was); check(`${on}, ${level}: the game waits behind the card, and no key uses anything up`, told && waits);
      page.how = 'refuse'; if (told) await press(page, '#btnPictureAgain'); const still = await until(page, () => /still/.test(document.getElementById('pictureText').textContent), told ? 5000 : 0) && await card(page);
      page.how = 'hold'; if (told) await press(page, '#btnPictureAgain'); await rest(300); const trying = await page.evaluate(() => document.getElementById('btnPictureAgain')?.textContent); page.let();
      check(`${on}, ${level}: "Try again" says so when it fails, and brings the 3D picture in the same play once the library can be had`, told && still && trying === 'Trying…' && await until(page, drawn, 20000) && await page.evaluate(l => N.s === OLD && N.s.level === l, level) && await painted(page), [still, trying]);
      check(`${on}, ${level}: and the game goes on`, await until(page, t => N.s.timeElapsed > t, 5000, was)); await page.close();
    }
  }
  await browser.close(); if (bad.length) console.error('Failed', bad); finish(bad);
})();
