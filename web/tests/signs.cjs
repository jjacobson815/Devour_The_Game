// The signs that point the way (to the next food, a waiting power-up, the boss, the coast's goals) are never covered by the buttons of the kept power-ups,
// and their arrows point at what they name. Usage: node web/tests/signs.cjs [page.html] [--all]     --all: every size with every place, seed and start (216 plays, half an hour)
const { chromium } = require('playwright'), fs = require('fs'), path = require('path'), { did, finish } = require('./finish.cjs');
const SIZES = [[390, 844, true], [360, 640, true], [844, 390, true], [768, 1024, true], [1280, 720, false], [1920, 1080, false]], PLACES = ['reef', 'deep', 'tide', 'orbit', 'star', 'galaxy'], ALL = process.argv.includes('--all');
(async () => {
  let html = fs.readFileSync(process.argv.slice(2).find(a => !a.startsWith('--')) || path.join(__dirname, '..', 'index.html'), 'utf8');
  const swap = (a, b) => { if (html.split(a).length !== 2) throw new Error('Hook not found, update tests/signs.cjs: ' + a); html = html.replace(a, () => b); };
  swap('  // Boot\n  resize();', "  window.N = { get s() { return state }, input, update, render, restartGame, project, showToast, showTray, threadSpot, at, onCoast, onMap, moonAt, COAST, LEVELS, POWERS, T: TUNING };\n  // Boot\n  resize();"); swap('requestAnimationFrame(loop);\n})();', '})();');
  swap('if (draw(s, top)) topUsed = true;', '{ window.DRAWING = draw.name; if (draw(s, top)) topUsed = true; window.DRAWING = null; }');
  const bad = [], check = (what, ok, more) => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, more === undefined ? '' : JSON.stringify(more).slice(0, 900)); if (!ok) bad.push(what); };
  const browser = await chromium.launch(), open = async (w, h, phone) => {
    const page = await browser.newPage({ viewport: { width: w, height: h }, ...phone ? { hasTouch: true, isMobile: true } : {} }); page.on('pageerror', e => bad.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html); await page.addScriptTag({ content: require('./players.cjs') + '\n' + fs.readFileSync(path.join(__dirname, 'restless', 'steer.js'), 'utf8') });
    await page.evaluate(() => {
      document.head.insertAdjacentHTML('beforeend', '<style>* { transition: none !important; animation: none !important; }</style>'); document.getElementById('btnPictureWithout')?.click();
      window.chance = seed => { let q = seed * 7919; Math.random = () => (q = (q * 1664525 + 1013904223) % 4294967296) / 4294967296; };
      // what the signs draw: their words with the box these fill on the screen, their panels, and their arrows with where they stand and point
      const C = CanvasRenderingContext2D.prototype, SIGNS = ['drawTideSign', 'drawWideSign', 'drawRemnantSign'], mine = () => SIGNS.includes(window.DRAWING), text = C.fillText, turn = C.rotate; window.got = []; window.arrows = [];
      for (const k of ['fill', 'stroke', 'fillRect', 'strokeRect', 'drawImage', 'strokeText']) { const paint = C[k]; C[k] = function (...a) { if (mine()) return paint.apply(this, a); }; } // (the board under them is not painted: that only takes time here)
      const on = (c, x, y) => { const m = c.getTransform(), d = Math.min(2, devicePixelRatio); return [(m.e + x * m.a) / d, (m.f + y * m.d) / d]; };
      C.fillText = function (t, x, y) { if (mine()) { const q = this.measureText(t), [X, Y] = on(this, x, y); got.push({ by: DRAWING, t: String(t), left: X - q.actualBoundingBoxLeft, right: X + q.actualBoundingBoxRight, top: Y - q.actualBoundingBoxAscent, bottom: Y + q.actualBoundingBoxDescent }); } return text.apply(this, arguments); };
      C.rotate = function (a) { if (mine()) { const [x, y] = on(this, 0, 0); arrows.push({ by: DRAWING, a, x, y }); } return turn.call(this, a); };
      const hit = (a, b, by = 0) => Math.min(a.right, b.right) - Math.max(a.left, b.left) > by && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > by;
      // One picture. Which words lie under a button, off the screen or on another sign, and which arrows point past everything that has a sign now
      window.look = () => {
        const s = N.s, out = []; got.length = 0; arrows.length = 0; N.showTray(s); /* as the game does before each picture */ N.render(); const tray = document.getElementById('powerTray'), slots = [...getComputedStyle(tray).visibility === 'hidden' ? [] : tray.querySelectorAll('.slot') /* also while they fade */].map(e => e.getBoundingClientRect()).filter(r => r.width);
        for (const g of got) { if (slots.some(r => hit(r, g))) out.push('covered: ' + g.t); if (g.left < 0 || g.right > innerWidth || g.top < 0 || g.bottom > innerHeight) out.push('off the screen: ' + g.t); }
        const power = (s.remnants || []).find(r => r.state === 'waiting'), goals = { drawRemnantSign: power ? [[power, 26]] : [], drawWideSign: [...s.sign ? [[s.sign.to, 0]] : [], [s.boss, 0]], drawTideSign: [s.boss, ...s.objects.filter(o => ['boat', 'port', 'city'].includes(o.kind))].map(o => [o, 0]) };
        for (const w of arrows) { if (slots.some(r => w.x > r.left && w.x < r.right && w.y > r.top && w.y < r.bottom)) out.push('covered: an arrow of ' + w.by);
          if (!goals[w.by].some(([o, up]) => { const q = N.project(o.x, o.y, up), a = Math.atan2(q.y - w.y, q.x - w.x) - w.a; return Math.abs(Math.atan2(Math.sin(a), Math.cos(a))) < .12; })) out.push('points past its goal: an arrow of ' + w.by); }
        return { out, slots: slots.length, words: got.map(g => g.t), crossed: got.some((a, i) => got.some((b, j) => j > i && a.by !== b.by && hit(a, b, 1))) };
      };
    }); return page; };

  // 1. Set up: a waiting power-up, the food's goal and the boss all round, near and far, and a power-up on every part of the picture. Nothing kept, one of each kept
  await Promise.all(SIZES.map(async ([w, h, phone]) => {
    const page = await open(w, h, phone), r = await page.evaluate(places => {
      const faults = {}, n = { pictures: 0, power: 0, others: 0, arrows: 0, crossed: 0 };
      for (const l of places) for (const bank of [{}, { horizon: 1, time: 1, surge: 1 }]) for (const menu of [false, true]) {
        chance(1); N.restartGame(false, l); const s = N.s, p = s.player; s.opening = null; s.bank = { ...bank }; for (let i = 0; i < 40; i++) N.update(1 / 60); s.news = null; s.boss.state = s.boss.state === 'tipping' ? 'idle' : s.boss.state; if (menu !== document.body.classList.contains('menu')) document.getElementById('btnMenu').click();
        const o = N.project(p.x, p.y), u = N.project(p.x + 100, p.y), v = N.project(p.x, p.y + 100), ax = u.x - o.x, ay = u.y - o.y, bx = v.x - o.x, by = v.y - o.y, D = ax * by - ay * bx, at = (X, Y) => ({ x: p.x + 100 * (X * by - Y * bx) / D, y: p.y + 100 * (ax * Y - ay * X) / D }); // a spot so many points from the hole on the screen
        const spots = []; for (let i = 0; i < 24; i++) for (const far of [900, 2600]) spots.push(at(Math.cos(i / 12 * Math.PI) * far, Math.sin(i / 12 * Math.PI) * far)); for (let x = -.45; x < .5; x += .15) for (let y = -.4; y < .5; y += .15) spots.push(at(innerWidth * x, innerHeight * y)); const away = { x: s.boss.x, y: s.boss.y };
        for (const [k, spot] of spots.entries()) for (const what of ['boss', 'both']) { const key = ['horizon', 'time', 'surge'][k % 3];
          s.remnants = what === 'boss' ? [] : [{ key, ...spot, state: 'waiting', t: 1, shown: 0, far: 300, left: 6, stays: 8, vx: 0, vy: 0 }]; Object.assign(s.boss, what === 'both' ? spots[(k + 2) % spots.length] : spot); s.lookedAt = 0; const q = look(); n.pictures++; n.others += q.words.length; n.arrows += arrows.length; if (q.crossed) n.crossed++;
          if (what !== 'boss') { if (q.words.includes(N.POWERS[key].name) && q.words.includes(N.POWERS[key].does)) n.power++; else q.out.push('no sign for the power-up'); if (q.slots !== (bank.time ? 3 : 0)) q.out.push('the buttons are not as asked'); }
          for (const f of q.out) { const name = f + (menu ? ', menu open' : ''); faults[name] = (faults[name] || 0) + 1; } }
        Object.assign(s.boss, away);
      } return { ...n, faults }; }, PLACES);
    check(`${w}x${h}: all round, the signs are there, free of the buttons and on the screen, and point at their goal`, r.power > 2000 && r.arrows > 2500 && !Object.keys(r.faults).length, r);
    // The same in the very picture in which the first power-up is kept and the last one is used, and on phones with a notch and turned about while it is on
    const live = [], cdp = phone && await page.context().newCDPSession(page), ring = (from, to, what) => page.evaluate(([from, to, what]) => { const s = N.s, p = s.player, out = []; if (document.body.classList.contains('menu')) document.getElementById('btnMenu').click(); s.news = null; let n = 0;
      for (let i = 0; i < 24; i++) for (const key of ['horizon', 'surge']) { const a = i / 12 * Math.PI, o = N.project(p.x, p.y); s.bank = { ...from }; s.remnants = [{ key, x: p.x + Math.cos(a) * 1500, y: p.y + Math.sin(a) * 1500, state: 'waiting', t: 1, shown: 0, far: 300, left: 6, stays: 8, vx: 0, vy: 0 }]; s.lookedAt = 0; look(); s.bank = { ...to }; for (let k = 0; k < 3; k++) { const q = look(); n += q.words.length; out.push(...q.out.map(f => what + ': ' + f)); if (q.slots !== (Object.keys(to).length ? 3 : 0)) out.push(what + ': the buttons did not follow'); } } return [n, ...new Set(out)]; }, [from, to, what]);
    const one = { time: 1 }, all = { horizon: 1, time: 1, surge: 1 }; live.push(await ring({}, one, 'the first is kept'), await ring(one, {}, 'the last is used'));
    if (phone) for (const [a, b, insets] of [[w, h, { top: 59, bottom: 34 }], [h, w, { left: 59, right: 59, bottom: 21 }], [h, w, { left: 0, right: 44, bottom: 21 }], [w, h, { top: 24 }]]) { await cdp.send('Emulation.setSafeAreaInsetsOverride', { insets: { top: 0, bottom: 0, left: 0, right: 0, ...insets } }); await page.setViewportSize({ width: a, height: b }); await page.waitForTimeout(80); live.push(await ring(all, all, `${a}x${b} with a notch`)); }
    check(`${w}x${h}: the same in the picture in which the buttons come or go${phone ? ', and with a notch, turned about and back' : ''}`, live.every(q => q[0] > 280 && q.length === 1), live); await page.close();
  }));

  // 2. Turned about in the middle of everything: the clock on, a long note just come, all three kept, the menu open or closed, with the real fades. Every picture is looked at from the first one on, with the goal in eight directions
  await Promise.all(SIZES.filter(q => q[2]).map(async ([w, h]) => {
    const page = await open(w, h, true), cdp = await page.context().newCDPSession(page), turns = [];
    await page.evaluate(() => { [...document.querySelectorAll('style')].pop().remove(); chance(1); N.restartGame(false, 'deep'); const s = N.s, p = s.player; s.opening = null; s.bank = { horizon: 1, time: 1, surge: 1 }; for (let i = 0; i < 40; i++) N.update(1 / 60); s.news = null; document.getElementById('btnMenu').click(); document.getElementById('btnTimerMode').click(); s.timeRemaining = 110; N.update(1 / 60);
      window.sum = { n: 0, words: 0, out: {} }; const every = () => { requestAnimationFrame(every); if (!window.watching) return; sum.n++; for (let i = 0; i < 8; i++) { const a = i / 4 * Math.PI, there = { x: p.x + Math.cos(a) * 1500, y: p.y + Math.sin(a) * 1500 }; s.remnants = [{ key: 'horizon', ...there, state: 'waiting', t: 1, shown: 0, far: 300, left: 6, stays: 8, vx: 0, vy: 0 }]; s.lookedAt = 0; const q = look(); sum.words += q.words.length; for (const f of q.out) { const k = innerWidth + 'x' + innerHeight + ', picture ' + sum.n + ': ' + f; sum.out[k] = (sum.out[k] || 0) + 1; } } }; every(); });
    const up = { top: 59, bottom: 34 }, side = { left: 59, right: 59, bottom: 21 }, as = async (a, b, insets) => { await cdp.send('Emulation.setSafeAreaInsetsOverride', { insets: { top: 0, bottom: 0, left: 0, right: 0, ...insets } }); await page.setViewportSize({ width: a, height: b }); };
    for (const menu of [true, false]) for (const [from, to] of [[[w, h, up], [h, w, side]], [[h, w, side], [w, h, up]], [[w, h, {}], [h, w, {}]], [[h, w, {}], [w, h, {}]]]) {
      await as(...from); await page.evaluate(menu => { if (menu !== document.body.classList.contains('menu')) document.getElementById('btnMenu').click(); N.showToast('Nothing is a size above you now. Keep it for the next place'); }, menu); await page.waitForTimeout(350); await page.evaluate(() => { window.sum = { n: 0, words: 0, out: {} }; window.watching = true; }); await page.waitForTimeout(60);
      await as(...to); const note = await page.evaluate(() => document.getElementById('toast').classList.contains('show')); await page.waitForTimeout(600); turns.push({ to: to[0] + 'x' + to[1], menu, note, ...await page.evaluate(() => { window.watching = false; return { ...sum, clock: N.s.timerEnabled, size: innerWidth + 'x' + innerHeight }; }) });
    }
    const fades = await page.evaluate(async () => { const s = N.s, all = { ...s.bank }, out = []; for (const bank of [{}, all, {}, all]) { window.sum = { n: 0, words: 0, out: {} }; window.watching = true; s.bank = bank; const seen = []; for (const end = performance.now() + 700; performance.now() < end; await new Promise(requestAnimationFrame)) seen.push(+getComputedStyle(document.getElementById('powerTray')).opacity); window.watching = false; out.push({ n: sum.n, half: seen.some(q => q > 0 && q < 1), out: Object.keys(sum.out).slice(0, 3) }); } return out; });
    check(`${w}x${h}: while the buttons fade in and out, no word is covered in any picture`, fades.every(q => q.n > 3 && q.half && !q.out.length), fades);
    check(`${w}x${h}: turned about with the clock, a note and the menu, no word is covered in any picture`, turns.every(t => t.n > 3 && t.words > t.n * 16 && t.clock && t.note && t.size === t.to && !Object.keys(t.out).length), turns.map(({ out, ...t }) => ({ ...t, out: Object.entries(out).slice(0, 3) }))); await page.close();
  }));

  // 3. Whole plays by the scripted player, chance fixed: each size in each place, with the three seeds and both starts in turn
  const plays = []; SIZES.forEach((size, i) => PLACES.forEach((l, j) => { for (let k = 0; k < (ALL ? 6 : 1); k++) plays.push([size, l, 1 + (i + j + k) % 3, ALL ? k < 3 : (i + (j >> 1)) % 2 === 0]); })); const sum = {}, results = [];
  await Promise.all([0, 1, 2].map(async () => { while (plays.length) { const [[w, h, phone], l, seed, kept] = plays.shift(), page = await open(w, h, phone); const r = await page.evaluate(async ([l, seed, kept]) => {
      chance(seed); N.restartGame(false, l); const s = N.s, k = steer(s), faults = {}; if (kept) s.bank = { horizon: 1, time: 1, surge: 1 }; let n = 0, signs = 0;
      for (let i = 0; i < 60 * 260 && s.status === 'playing'; i++) { k(s, i); N.update(1 / 60); if (i % 9) continue; const q = look(); if (q.words.length) signs++; for (const f of q.out) faults[f] = (faults[f] || 0) + 1; if (++n % 100 === 0) await new Promise(q => setTimeout(q, 0)); } return { status: s.status, n, signs, faults };
    }, [l, seed, kept]); results.push({ size: w + 'x' + h, l, seed, kept, ...r }); await page.close(); } }));
  for (const [w, h] of SIZES) { const mine = results.filter(r => r.size === w + 'x' + h), off = mine.filter(r => r.status !== 'won' || Object.keys(r.faults).length); check(`${w}x${h}: ${mine.length} whole plays in all six places, and no sign is ever covered or points past its goal`, mine.length === (ALL ? 36 : 6) && !off.length && mine.reduce((a, r) => a + r.signs, 0) > 600, { pictures: mine.reduce((a, r) => a + r.n, 0), signs: mine.reduce((a, r) => a + r.signs, 0), off: off.slice(0, 4) }); }
  await browser.close(); console.log(bad.length ? bad.length + ' bad' : 'All good'); finish(bad);
})();
