// The 3D library comes late or not at all: the player is told within 10 seconds, and "Try again" brings the picture. Usage: node web/tests/library.cjs [page.html]
// The page is served as a site and its own loop runs, so that a reload and the wait are the real ones.
const { chromium } = require('playwright'), http = require('http'), fs = require('fs'), path = require('path'), { did, finish } = require('./finish.cjs');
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

    // OVER A REAL CONNECTION, with the browser's own cache and queue: nothing stands in for the network here. The server lets the first tries hang, answers or cuts them when told, and serves the rest
    const label = page => page.evaluate(() => document.getElementById('btnPictureAgain')?.textContent), said = () => /still/.test(document.getElementById('pictureText').textContent);
    const real = async (plan, more) => { // plan: what happens to the 1st, 2nd... request: 'cut', 'hang', 'half' (the beginning comes, then nothing), 'come'; after its end: 'come'
      const got = [], headers = { 'content-type': 'text/javascript', 'cache-control': 'public, max-age=30672000' }, come = r => { if (!r.headersSent) r.writeHead(200, headers); r.end(three); };
      const files = http.createServer((q, r) => { const how = plan[got.length] || 'come', one = { r, come: () => come(r), cut: () => r.destroy(), gone: false }; got.push(one); r.on('close', () => { one.gone = !r.writableFinished; }); if (how === 'come') come(r); else if (how === 'cut') r.destroy(); else if (how === 'half') { r.writeHead(200, { ...headers, 'content-length': three.length }); r.write(three.slice(0, 9000)); } });
      const site = http.createServer((q, r) => { r.setHeader('content-type', 'text/html'); r.end(q.url === '/' ? html.replace(/https:[^"]*three\.min\.js/, `http://127.0.0.1:${files.address().port}/three.min.js`) : ''); });
      for (const s of [files, site]) await new Promise(q => s.listen(0, '127.0.0.1', q));
      const context = await browser.newContext(phone ? { viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true } : { viewport: { width: 1280, height: 720 } }), page = await context.newPage(); page.on('pageerror', e => bad.push(e.message)); if (more) await page.addInitScript(more);
      page.goto(`http://127.0.0.1:${site.address().port}/`).catch(() => {}); await page.waitForSelector('#gameCanvas', { state: 'attached' });
      return { page, got, again: () => press(page, '#btnPictureAgain'), late: async () => await until(page, said, 13000) && await until(page, card, 13000), brought: async () => await until(page, drawn, 20000) && await painted(page), end: async () => { await context.close(); for (const s of [files, site]) { s.closeAllConnections(); s.close(); } } };
    };
    const soon = async (f, ms = 8000) => { for (const end = Date.now() + ms; Date.now() < end; await rest(50)) if (f()) return true; return false; };
    // (by itself, since it is about time and the ones below draw pictures at the same time)
    await (async () => { const { page, got, again, late, end } = await real(['cut', 'hang', 'hang'], () => { window.TRIES = []; addEventListener('DOMContentLoaded', () => { const b = document.getElementById('btnPictureAgain'); if (!b) return; new MutationObserver(() => { const now = performance.now(); if (b.textContent === 'Trying…') TRIES.push([now, 0]); else if (TRIES.length) TRIES.at(-1)[1] = now; }).observe(b, { childList: true }); }); }); await until(page, card, 10000); await again(); const one = await late(); await again(); await soon(() => got.length === 3); got[1].cut(); await rest(500); await page.evaluate(() => document.getElementById('btnPictureAgain').click()); const then = await until(page, card, 16000);
        // By the page's own clock, however slow this machine is: when the button said that a try was under way
        const spans = await page.evaluate(() => TRIES), second = spans[1] && spans[1][1] - spans[1][0];
        check(on + ', real connection: the end of an old try leaves the one under way alone, no third one starts beside it, and it has its own 10 seconds', one && got.length === 3 && spans.length === 2 && second > 9900 && then, [one, got.length, spans.length, Math.round(second), then]); await end(); })();
    await Promise.all([
      (async () => { const { page, got, again, late, brought, end } = await real(['cut', 'hang', 'half']); await until(page, card, 10000); await again(); const one = await late(); await again(); const two = await soon(() => got.length === 3 && got[1].gone), other = await late(); await again(); const three_ = await soon(() => got.length === 4 && got[2].gone);
        check(on + ', real connection: a try that hangs, before or in the middle of the file, holds up none that follows: each asks the server at once, and the picture comes', one && two && other && three_ && await brought() && got.length === 4, [one, two, other, three_, got.length]); await end(); })(),
      (async () => { const { page, got, again, late, brought, end } = await real(['cut', 'hang']); await until(page, card, 10000); await again(); const one = await late(); got[1]?.come(); check(on + ', real connection: a try that comes after its 10 seconds still brings the picture', one && await brought() && got.length === 2, [one, got.length]); await end(); })(),
      (async () => { const { page, got, again, brought, end } = await real(['hang']); const told = await until(page, card, 10000); await again(); const asks = await soon(() => got.length === 2); check(on + ', real connection: the library hangs at the very start: "Try again" asks anew and the game starts with its picture', told && asks && await brought(), [told, got.length]); await end(); })(),
      (async () => { const { page, got, again, late, brought, end } = await real(['cut', 'hang'], () => { window.stop = () => {}; }); await until(page, card, 10000); await again(); const one = await late(); await again(); await rest(300); const pending = await label(page); got[1]?.come(); const came = await brought(); await page.evaluate(() => { window.FIRST = N.gfx; window.LIB = window.THREE; }); await rest(1500);
        check(on + ', real connection: in a browser that cannot stop the old try, its late success brings the picture once, and a second copy changes nothing', one && pending === 'Trying…' && came && await page.evaluate(() => N.gfx === FIRST && window.THREE === LIB && document.getElementById('btnPictureAgain').textContent === 'Try again') && !(await up(page)), [one, pending, came, got.length]); await end(); })()
    ]);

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
