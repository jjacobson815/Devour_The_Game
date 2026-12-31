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
    const give = r => r.fulfill({ body: three, contentType: 'text/javascript', headers: { 'access-control-allow-origin': '*' } }).catch(() => {}); page.let = () => { page.how = 'come'; held.splice(0).forEach(give); }; page.one = end => { const r = held.shift(); return !r ? 0 : end === 'come' ? give(r) : r.abort(); };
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

    // Two tries at once: the first is given up after 10 seconds and ends only while the second is under way
    const label = page => page.evaluate(() => document.getElementById('btnPictureAgain')?.textContent), said = () => /still/.test(document.getElementById('pictureText').textContent);
    const two = async () => { const page = await open(phone, 'refuse'); await until(page, card, 10000); page.how = 'hold'; await press(page, '#btnPictureAgain'); const gone = await until(page, said, 13000) && await card(page), n = page.asked; await press(page, '#btnPictureAgain'); await rest(300); return { page, ok: gone && page.asked === n + 1 && await label(page) === 'Trying…', n: n + 1 }; };
    { const { page, ok, n } = await two(); page.one('fail'); await rest(500); const pending = await label(page); await press(page, '#btnPictureAgain'); await rest(300); const alone = page.asked === n;
      check(on + ': an old try that fails late leaves the one under way alone, and no third one starts', ok && pending === 'Trying…' && alone, [ok, pending, page.asked, n]);
      if (alone) page.one('come'); check(on + ': and the one under way brings the 3D picture', alone && await until(page, drawn, 20000) && await painted(page)); await page.close(); }
    { const { page, ok } = await two(); await rest(5500); page.one('fail'); await rest(5700); check(on + ': the one under way has its own 10 seconds, then the card says that it failed', ok && await card(page)); await page.close(); }
    { const { page, ok } = await two(); page.one('come'); const came = await until(page, drawn, 20000) && await painted(page); await page.evaluate(() => { window.FIRST = N.gfx; window.LIB = window.THREE; }); page.one('come'); await rest(800);
      check(on + ': an old try that succeeds late brings the picture once, and the second copy changes nothing', ok && came && await page.evaluate(() => N.gfx === FIRST && window.THREE === LIB && document.getElementById('btnPictureAgain').textContent === 'Try again') && !(await up(page)) && await painted(page)); await page.close(); }

    // Behind the card nothing can be pressed: with the real keyboard, all three power-ups kept and one of their buttons chosen before the next place begins
    const next = async (page, full = { horizon: 1, time: 1, surge: 1 }) => { await page.evaluate(bank => { N.restartGame(false, 'reef'); N.s.opening = null; N.s.bank = { ...bank }; }, full); await until(page, () => document.querySelectorAll('.slot:not(.empty)').length === 3, 3000); };
    const kept = page => page.evaluate(() => Object.values(N.s.bank).join() === '1,1,1' && !N.s.power && !(N.s.used || []).length && N.s.level === 'deep'), inCard = () => document.getElementById('pictureOverlay').contains(document.activeElement);
    const flat = async () => { const page = await open(phone, 'refuse'); await until(page, card, 10000); await press(page, '#btnPictureWithout'); await until(page, () => !document.querySelector('#pictureOverlay.visible'), 3000); await next(page); return page; };
    const enter = page => page.evaluate(() => { N.restartGame(false, 'deep'); N.s.opening = null; N.s.bank = { horizon: 1, time: 1, surge: 1 }; });
    { const page = await flat(); await page.evaluate(() => document.querySelector('.slot[data-key=time]').focus()); await page.keyboard.down('Enter').catch(() => {}); await page.keyboard.up('Enter');
      const works = await page.evaluate(() => N.s.bank.time === 0); await page.evaluate(() => document.querySelector('.slot[data-key=surge]').focus()); await enter(page); const told = await until(page, card, 5000), out = []; await rest(200);
      for (const key of ['Enter', 'Space', '1', '2', '3']) await page.keyboard.press(key); if (!(await kept(page))) out.push('the button that was chosen before');
      for (const back of [false, true]) for (let i = 0; i < 30; i++) { await page.keyboard.press(back ? 'Shift+Tab' : 'Tab'); const at = await page.evaluate(() => { const a = document.activeElement; return a === document.body || document.getElementById('pictureOverlay').contains(a) ? '' : a.id || a.dataset.key || a.tagName; }); if (at) { out.push(at); await page.keyboard.press('Enter'); await page.keyboard.press('Space'); } }
      for (const key of ['horizon', 'time', 'surge']) { await page.evaluate(k => document.querySelector(`.slot[data-key=${k}]`).focus(), key); if (await page.evaluate(() => document.activeElement.matches('.slot'))) out.push(key + ' takes the focus'); await page.evaluate(k => document.querySelector(`.slot[data-key=${k}]`).click(), key); }
      check(on + ': behind the card no button takes the focus or uses a kept power-up, by Tab, Enter and Space', works && told && !out.length && await kept(page), [works, told, [...new Set(out)], await page.evaluate(() => N.s.bank)]);
      page.how = 'refuse'; const n = page.asked, to = async id => { for (let i = 0; i < 6; i++) { if (await page.evaluate(q => document.activeElement.id === q, id)) return true; await page.keyboard.press('Tab'); } return false; };
      const again = await to('btnPictureAgain'); await page.keyboard.press('Enter'); await rest(500); const asked = page.asked === n + 1, without = await to('btnPictureWithout'); await page.keyboard.press('Space');
      const gone = await until(page, () => !document.querySelector('#pictureOverlay.visible'), 3000), t = await page.evaluate(() => N.s.timeElapsed), on2 = await until(page, t => N.s.timeElapsed > t, 5000, t);
      check(on + ': the two buttons of the card work with Tab, Enter and Space', again && asked && without && gone && on2 && await kept(page), [again, asked, without, gone, on2]);
      await page.evaluate(() => document.querySelector('.slot[data-key=time]').focus()); await page.keyboard.press('Enter'); const free = await page.evaluate(() => N.s.bank.time === 0), left = await page.evaluate(() => { document.getElementById('btnPictureAgain').focus(); return document.getElementById('pictureOverlay').contains(document.activeElement); });
      check(on + ': with the card gone the buttons behind it work again, and those of the card cannot be chosen', free && !left, [free, left]); await page.close(); }
    { const page = await flat(), b = await page.locator('.slot[data-key=time]').boundingBox(), x = b.x + b.width / 2, y = b.y + b.height / 2; await page.mouse.move(x, y); await page.mouse.down(); await enter(page); const told = await until(page, card, 5000); await page.mouse.up(); await rest(200); const held = await kept(page);
      // and a press that began in this place, in the moment before the card came
      const same = await page.evaluate(([x, y]) => { const e = document.querySelector('.slot[data-key=time]'), f = type => e.dispatchEvent(new PointerEvent(type, { bubbles: true, cancelable: true, pointerId: 7, clientX: x, clientY: y })); f('pointerdown'); f('pointerup'); return N.s.bank.time === 1 && !N.s.power; }, [x, y]);
      await press(page, '#btnPictureWithout'); await rest(300); check(on + ': a press that was held as the card came uses nothing', told && held && same && await kept(page), [told, held, same]); await page.close(); }
  }
  await browser.close(); if (bad.length) console.error('Failed', bad); finish(bad);
})();
