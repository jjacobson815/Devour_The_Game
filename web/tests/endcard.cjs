// The end card and leaving the page: the buttons are pressed for real, the figures on the card are compared with what was counted during the play, and nothing sounds while the page is hidden.
// Usage: node web/tests/endcard.cjs [page.html] [--prove]     --prove: then plants five faults, one at a time, in a copy of the page, and each of them must be found
const { chromium } = require('playwright'), fs = require('fs'), path = require('path'), { did, finish } = require('./finish.cjs');
const page0 = fs.readFileSync(process.argv.slice(2).find(a => !a.startsWith('--')) || path.join(__dirname, '..', 'index.html'), 'utf8').replace(/\r\n/g, '\n');
const swap = (html, a, b) => { if (html.split(a).length !== 2) throw new Error('Hook not found, update tests/endcard.cjs: ' + a); return html.replace(a, () => b); };
const FAULTS = {
  'Play Again does nothing': ["btnPlayAgain.addEventListener('click', () => {\n    sound.unlock();\n    restartGame(true);", "btnPlayAgain.addEventListener('click', () => {\n    sound.unlock();", /Play Again/, ['timer', 'again']],
  'Continue Without Timer leaves the timer on': ["    state.timerEnabled = false;\n    state.status = 'playing';", "    state.status = 'playing';", /Continue/, ['timer']],
  'the card always says 100% eaten': ['statEaten.textContent = `${pct}%`;', "statEaten.textContent = '100%';", /figures/, ['timer', 'again']],
  'the way back to the first place leads to the last': ["[btnBackToReef, 'reef']", "[btnBackToReef, 'galaxy']", /Back to The Host/, ['back']],
  'the music plays on when the page is hidden': ['if (document.hidden) c.suspend().catch(() => {});', 'if (document.hidden) {}', /hidden/, ['leaving']]
};
(async () => {
  const browser = await chromium.launch({ args: ['--autoplay-policy=no-user-gesture-required'] });
  // Everything on one page text. say(what, ok, more) hears of each check
  const run = async (html, say, only) => { // only: the parts that are played, on the phone alone
    html = swap(html, '  // Boot\n  resize();', '  window.N = { get s() { return state }, get travel() { return travel }, input, update, render, restartGame, sound, threadSpot, at, onCoast, onMap, moonAt, COAST, CLOCK, T: TUNING };\n  // Boot\n  resize();'); html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
    const open = async phone => {
      const page = await browser.newPage(phone ? { viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true } : { viewport: { width: 1280, height: 720 } }); page.faults = []; page.on('pageerror', e => page.faults.push(e.message)); page.on('console', m => /^Sound:/.test(m.text()) && page.faults.push(m.text()));
      await page.route('**/three.min.js', r => r.abort()); await page.route('http://x.test/', r => r.fulfill({ body: html, contentType: 'text/html' })); await page.goto('http://x.test/'); await page.addScriptTag({ content: require('./players.cjs') + '\n' + fs.readFileSync(path.join(__dirname, 'restless', 'steer.js'), 'utf8') });
      await page.evaluate(() => {
        let q = 7; Math.random = () => (q = (q * 1664525 + 1013904223) % 4294967296) / 4294967296; document.getElementById('btnPictureWithout')?.click();
        // Plays on with the scripted player, for so many seconds or until the play ends, and then stands still. Counts for itself how long the hole was under way: the clock of the card stands still while a player rests for longer than CLOCK.REST_SEC
        window.count = { state: null }; window.play = async (seconds, active = seconds) => { const s = N.s; if (count.state !== s) window.count = { state: s, t: 0, k: steer(s), i: 0, rest: 1e9 }; const c = count; let left = seconds; while (left > 1e-6 && s.status === 'playing' && N.s === s) { const busy = left > seconds - active, dt = busy ? 1 / 60 : 1 / 20, { x, y } = s.player; if (busy) c.k(s, c.i); else N.input.targetWorld = null; N.update(dt); left -= dt; c.i++; c.rest = Math.hypot(s.player.x - x, s.player.y - y) > 4 * dt ? 0 : c.rest + dt; if (c.rest <= N.CLOCK.REST_SEC) c.t += dt; if (c.i % 600 === 0) await new Promise(q => setTimeout(q, 0)); } return s.status; };
        // The card as a player has it: which buttons can be seen and pressed, and what it says
        window.card = () => { const e = document.getElementById('endOverlay'), text = i => document.getElementById(i).textContent, s = N.s; const up = e.classList.contains('visible') && getComputedStyle(e).visibility !== 'hidden';
          return { up, title: text('modalTitle'), time: text('statTime'), eaten: text('statEaten'), power: text('statMode'), buttons: up ? [...e.querySelectorAll('button')].filter(b => { const r = b.getBoundingClientRect(); return r.width && r.top >= 0 && r.bottom <= innerHeight && r.left >= 0 && r.right <= innerWidth && b.contains(document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2)); }).map(b => b.textContent) : [],
            own: { eaten: s.eatenCount, of: s.totalEdible, board: document.getElementById('swallowCount').textContent, gone: s.objects.filter(o => o.state === 'eaten').length, played: count.t, power: (s.remnants || []).filter(r => r.taken !== undefined).length + ' of ' + (s.remnants || []).length } }; };
      }); return page; };
    const press = async (page, phone, name) => { const b = page.getByRole('button', { name, exact: true }); try { await b[phone ? 'tap' : 'click']({ timeout: 3000 }); return true; } catch { return false; } }; // a real tap or click where the button is; it fails if something lies over it
    const clock = t => `${Math.floor(Math.round(t) / 60)}:${String(Math.round(t) % 60).padStart(2, '0')}`, near = (shown, t) => [-1, 0, 1].some(d => shown === clock(t + d)); // (the game rounds up)
    const right = c => { const [, a, b] = c.own.board.match(/(\d+) \/ (\d+)/) || []; return c.own.eaten > 0 && +a === c.own.eaten && +b === c.own.of && c.eaten === Math.round(100 * a / b) + '%' && near(c.time, c.own.played) && c.power === c.own.power; };

    const ofTimer = async phone => {
      const page = await open(phone), who = phone ? 'phone' : 'computer';
      // The timer is switched on in the menu; the player eats for 30 seconds and then stands still until the time is up
      const out = async () => page.evaluate(async () => { if (!N.s.timerEnabled) { document.getElementById('btnMenu').click(); document.getElementById('btnTimerMode').click(); if (document.body.classList.contains('menu')) document.getElementById('btnMenu').click(); } N.update(1 / 60); const status = await play(N.T.LEVEL_TIMER_SECONDS + 5, 30); return { status, ...card() }; });
      let c = await out(); const pct = parseInt(c.eaten); await page.waitForTimeout(500); c = { ...c, ...await page.evaluate(() => card()) };
      say(`${who}: when the time is up the card comes, with Play Again and Continue Without Timer`, c.up && c.title === 'Timer Finished' && c.buttons.join() === 'Play Again,Continue Without Timer', c); say(`${who}: after the timer its figures are the play's own`, right(c) && pct > 0 && pct < 100, c);
      const pressed = await press(page, phone, 'Continue Without Timer'), on = await page.evaluate(async () => { const s = N.s, was = [s.timeElapsed, s.eatenCount]; const status = await play(20); return { same: s === count.state, status, timer: s.timerEnabled, up: card().up, more: +(s.timeElapsed - was[0]).toFixed(1), eaten: s.eatenCount - was[1] }; });
      say(`${who}: Continue Without Timer goes on with the same play, and the card stays away`, pressed && on.same && on.status === 'playing' && !on.timer && !on.up && on.more > 19 && on.eaten > 0, { pressed, ...on });
      await page.evaluate(() => { N.restartGame(false, N.s.level); }); await out(); await page.waitForTimeout(500); const again = await press(page, phone, 'Play Again'), a = await page.evaluate(async () => { const s = N.s, fresh = { new: s !== count.state, level: s.level, eaten: s.eatenCount, size: s.player.tier, timer: s.timerEnabled, left: s.timeRemaining, up: card().up }; await play(10); return { ...fresh, status: s.status, ran: +s.timeElapsed.toFixed(1), after: s.eatenCount }; });
      say(`${who}: Play Again after the timer starts the same place anew, with the timer full`, again && a.new && a.level === 'reef' && a.eaten === 0 && a.size === 1 && a.timer && a.left > 100 && !a.up && a.status === 'playing' && a.ran > 9 && a.after > 0, { again, ...a }); say(`${who}: nothing breaks after the timer`, !page.faults.length, page.faults.slice(0, 2)); await page.close();
    };
    const ofLast = async (phone, name) => {
      const page = await open(phone), who = phone ? 'phone' : 'computer'; await page.evaluate(async () => { N.restartGame(false, 'galaxy'); await play(260); }); await page.waitForFunction(() => card().up, null, { timeout: 8000 }).catch(() => {}); await page.waitForTimeout(500);
      const c = await page.evaluate(() => { N.update(1 / 60); return { status: N.s.status, ...card() }; }); say(`${who}: after the last place the card comes, with Play Again and Back to The Host`, c.status === 'won' && c.up && /Swallowed/.test(c.title) && c.buttons.join() === 'Play Again,Back to The Host', c); say(`${who}: after the last place its figures are the play's own`, right(c), c);
      const pressed = await press(page, phone, name), a = await page.evaluate(async () => { const s = N.s, fresh = { new: s !== count.state, level: s.level, eaten: s.eatenCount, size: s.player.tier, up: card().up }; await play(12); return { ...fresh, status: s.status, ran: +s.timeElapsed.toFixed(1), after: s.eatenCount }; });
      say(`${who}: ${name} after the last place ${name === 'Play Again' ? 'starts it anew' : 'leads to the first place'}`, pressed && a.new && a.level === (name === 'Play Again' ? 'galaxy' : 'reef') && a.eaten === 0 && a.size === 1 && !a.up && a.status === 'playing' && a.ran > 9 && a.after > 0, { pressed, ...a }); say(`${who}: nothing breaks after ${name}`, !page.faults.length, page.faults.slice(0, 2)); await page.close();
    };
    // Another window comes in front: what the browser tells a page then, and the sound that still comes out, measured at the very end of the chain
    const ofLeaving = async phone => {
      const page = await open(phone), who = phone ? 'phone' : 'computer'; await (phone ? page.touchscreen.tap(200, 500) : page.mouse.click(640, 500)); await page.evaluate(() => { const S = N.sound, c = S.ctx; window.ear = c.createAnalyser(); S.all.connect(ear); });
      const hide = on => page.evaluate(on => { for (const [k, v] of [['hidden', on], ['visibilityState', on ? 'hidden' : 'visible']]) Object.defineProperty(document, k, { configurable: true, get: () => v }); document.dispatchEvent(new Event('visibilitychange')); }, on);
      const hear = ms => page.evaluate(async ms => { const c = N.sound.ctx, from = c.currentTime, d = new Float32Array(ear.fftSize); let loud = 0, moved = 0, last = null; for (const end = performance.now() + ms; performance.now() < end; await new Promise(q => setTimeout(q, 40))) { N.sound.tick(2); ear.getFloatTimeDomainData(d); const v = Math.max(...d.map(Math.abs)), key = d[0] + d[500]; if (last !== null && key !== last) { moved++; loud = Math.max(loud, v); } last = key; } return { state: c.state, ran: +(c.currentTime - from).toFixed(2), loud: +loud.toFixed(4), moved }; }, ms);
      await page.waitForFunction(() => { N.sound.tick(2); return !N.sound.todo.length && !N.sound.asked.length; }, null, { timeout: 60000, polling: 100 }).catch(() => {}); const before = await hear(900), seen = [];
      for (let i = 0; i < 2; i++) { await hide(true); await page.waitForTimeout(300); const away = await hear(700); await hide(false); await page.waitForTimeout(300); seen.push({ away, back: await hear(900) }); }
      say(`${who}: the music plays, is still while the page is hidden, and goes on afterwards, twice`, before.ran > .5 && before.loud > .001 && seen.every(({ away, back }) => away.state === 'suspended' && away.ran < .05 && !away.moved && back.state === 'running' && back.ran > .5 && back.loud > .001), { before, seen }); say(`${who}: nothing breaks when the page is hidden`, !page.faults.length, page.faults.slice(0, 2)); await page.close();
    };
    const parts = { timer: [ofTimer], again: [p => ofLast(p, 'Play Again')], back: [p => ofLast(p, 'Back to The Host')], leaving: [ofLeaving] }; for (const phone of only ? [true] : [true, false]) await Promise.all((only || Object.keys(parts)).flatMap(k => parts[k].map(f => f(phone))));
  };
  const bad = [], check = (what, ok, more) => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, ok || more === undefined ? '' : JSON.stringify(more).slice(0, 600)); if (!ok) bad.push(what); };
  await run(page0, check);
  if (process.argv.includes('--prove')) for (const some of [[0, 3, 4], [1, 2]]) await Promise.all(some.map(async i => { const [name, [a, b, where, only]] = Object.entries(FAULTS)[i], found = []; await run(swap(page0, a, b), (what, ok) => { if (!ok) found.push(what); }, only); check(`planted: ${name}. It is found, and nothing else is`, found.length > 0 && found.every(f => where.test(f)), found); }));
  await browser.close(); console.log(bad.length ? bad.length + ' bad' : 'All good'); finish(bad);
})();
