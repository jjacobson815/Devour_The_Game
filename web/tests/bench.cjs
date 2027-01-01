// The sounds are worked out in small pieces: never much at once, every one as it always was, and none lost when it is wanted before it is there.
// Counted in seconds of recording worked out between two turns of the page, not timed, so it is the same on every computer.
// Usage: node web/tests/bench.cjs [page.html] [--write]     --write: keep how this page's recordings sound in bench.fixture.json, instead of comparing them with it
const { chromium } = require('playwright'), fs = require('fs'), path = require('path'), { did, finish } = require('./finish.cjs');
const WRITE = process.argv.includes('--write'), FIXTURE = path.join(__dirname, 'bench.fixture.json'), PLACES = ['reef', 'deep', 'tide', 'orbit', 'star', 'galaxy'], ONCE = 1; // seconds of recording in one go
(async () => {
  let html = fs.readFileSync(process.argv.slice(2).find(a => !a.startsWith('--')) || path.join(__dirname, '..', 'index.html'), 'utf8');
  const swap = (a, b) => { if (html.split(a).length !== 2) throw new Error('Hook not found, update tests/bench.cjs: ' + a); html = html.replace(a, () => b); };
  swap('d[i] = f(i / R, i)', '(COUNT += 1 / R, d[i] = f(i / R, i))'); // every number of every recording is worked out here
  swap('  const sound = TUNING.SOUND_MIX', '  window.B = { SCORE, BENCH, Score };\n  const sound = TUNING.SOUND_MIX');
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, restartGame, sound };\n  // Boot\n  resize();');
  const bad = [], check = (what, ok, more) => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, more === undefined ? '' : JSON.stringify(more)); if (!ok) bad.push(what); };
  const browser = await chromium.launch({ args: ['--autoplay-policy=no-user-gesture-required'] });
  // hold: nothing is made by itself before the first press
  const open = async (phone, hold) => {
    const page = await browser.newPage(phone ? { viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true } : { viewport: { width: 1280, height: 720 } }); page.faults = []; page.on('pageerror', e => page.faults.push(e.message)); page.on('console', m => /^Sound:/.test(m.text()) && page.faults.push(m.text()));
    await page.addInitScript(hold => {
      window.COUNT = 0; window.TURNS = []; window.HOLD = hold; const later = window.setTimeout.bind(window), frame = window.requestAnimationFrame.bind(window);
      const turn = f => (...a) => { COUNT = 0; try { return typeof f === 'function' ? f(...a) : undefined; } finally { if (COUNT) TURNS.push(COUNT); COUNT = 0; } };
      window.setTimeout = (f, ms, ...a) => later(hold && ms === 400 ? () => {} : turn(f), ms, ...a); window.requestAnimationFrame = f => frame(turn(f));
      for (const type of ['pointerdown', 'pointerup', 'mousedown', 'touchstart', 'click', 'keydown']) { addEventListener(type, () => { COUNT = 0; }, true); addEventListener(type, () => { if (COUNT) TURNS.push(COUNT); COUNT = 0; }); }
      // when each source was asked for and when it began
      window.PLAYED = []; const A = window.AudioContext; window.AudioContext = class extends A { constructor() { super({ sampleRate: 44100 }); } }; const make = A.prototype.createBufferSource; A.prototype.createBufferSource = function () { const n = make.call(this), q = { n, at: null }; PLAYED.push(q); const go = n.start.bind(n); n.start = (t, ...a) => { q.at = t; q.buffer = n.buffer; return go(t, ...a); }; return n; };
    }, hold);
    await page.route('**/three.min.js', r => r.fulfill({ body: 'window.THREE = {};', contentType: 'text/javascript' })); await page.route('http://x.test/', r => r.fulfill({ body: html, contentType: 'text/html' })); await page.goto('http://x.test/'); await page.waitForFunction(() => window.N && N.s); return page;
  };
  const press = (page, phone) => phone ? page.touchscreen.tap(200, 500) : page.mouse.click(640, 500), idle = page => page.waitForFunction(() => !N.sound.todo.length && !(N.sound.asked || []).length, null, { timeout: 60000 }).then(() => true, () => false);

  const heard = page => page.evaluate(() => { const out = {}; for (const [k, b] of N.sound.made) { const v = []; let sum = 0; for (let c = 0; c < b.numberOfChannels; c++) { const d = b.getChannelData(c); for (let i = 0; i < d.length; i++) sum += Math.abs(d[i]); for (let i = 1; i <= 12; i++) v.push(+d[Math.floor(d.length * i / 13)].toFixed(6)); } out[k] = [b.length, b.numberOfChannels, b.sampleRate, b.loopTo || 0, +(sum / b.length).toFixed(6), ...v]; } return out; });
  const same = async page => { const got = await heard(page), was = JSON.parse(fs.readFileSync(FIXTURE, 'utf8')); return [Object.keys(was).length, [...Object.keys(got).filter(k => !was[k]), ...Object.keys(was).filter(k => !got[k] || got[k].length !== was[k].length || was[k].some((v, i) => Math.abs(v - got[k][i]) > (i < 4 ? 0 : 3e-6)))]]; };

  // 1. Every recording is the one it always was. All are made in their usual order, then the six rooms
  {
    const page = await open(false, false); await idle(page);
    await press(page, false); for (const l of PLACES.slice(1)) { await page.evaluate(l => N.restartGame(false, l), l); await idle(page); }
    if (WRITE) { const got = await heard(page); fs.writeFileSync(FIXTURE, '{\n' + Object.entries(got).map(([k, v]) => `${JSON.stringify(k)}: ${JSON.stringify(v)}`).join(',\n') + '\n}\n'); console.log('written:', Object.keys(got).length); }
    const [n, off] = await same(page); check(`all ${n} recordings are there, each as it always was`, !off.length, off.slice(0, 8)); await page.close();
  }

  // 2. The first press, the way into every other place, and all the play between: never more than a second of recording in one go
  await Promise.all([true, false].map(async phone => {
    const page = await open(phone, true), most = () => page.evaluate(() => { const m = Math.max(0, ...TURNS), n = TURNS.reduce((a, b) => a + b, 0); TURNS.length = 0; return [+m.toFixed(2), +n.toFixed(1)]; }), name = phone ? 'phone' : 'computer', all = {};
    await press(page, phone); await page.waitForTimeout(1500); all.press = await most();
    for (const l of PLACES.slice(1)) { all[l] = [await page.evaluate(l => { COUNT = 0; N.restartGame(false, l); const n = COUNT; COUNT = 0; return +n.toFixed(2); }, l)]; await page.waitForTimeout(700); all[l].push(...await most()); }
    const done = await idle(page); all.rest = await most();
    check(`${name}: nothing works out more than ${ONCE} s of recording in one go, from the first press through all six places`, Object.values(all).every(v => v.slice(0, -1).every(m => m <= ONCE)), all);
const [n, off] = await same(page); check(`${name}: and in the end all ${n} are made, and sound the same although they were made in another order`, done && !off.length, off.slice(0, 8)); check(`${name}: nothing breaks`, !page.faults.length, page.faults.slice(0, 2)); await page.close();
  }));

  // 3. Everything that can be heard, wanted in the very moment of the first press, when nothing is made: it comes later, but it comes, and what waited for the same recording keeps its distance; Time dilation's six notes wait for each other and all six keep theirs
  await Promise.all(PLACES.map(async l => {
    const page = await open(false, true);
    const n = await page.evaluate(l => {
      const S = N.sound, T = B.SCORE; T.TOGETHER = 1e9; if (l !== 'reef') N.restartGame(false, l); S.unlock(); PLAYED.length = 0; const play = S.play; window.WANTED = []; S.play = (name, t, ...a) => { const v = play(name, t, ...a); WANTED.push({ t, n: v.n, set: a[1] && a[1].set || null }); return v; }; S.last = -9;
      S.playSwallow(1, 1); S.last = -9; S.playSwallow(2, 8); S.last = -9; S.playSwallow(4, 40); S.playTierUp(); S.playAnchorSnap(); S.playBileSquelch(); S.playWin(); for (const k of ['arrive', 'lost', 'surge', 'time', 'horizon', 'over', 'found']) S.cue(k); for (const k of ['whistle', 'latch', 'cut', 'pop', 'ball', 'slap', 'host', 'reveal', 'breath', 'beats', 'lap', 'swallow', 'specks']) S.far(k, 1); S.far('flutter', .5); S.tide(1);
      window.ASKED = PLAYED.slice(); return [ASKED.length, S.ctx.currentTime];
    }, l);
    await idle(page); const got = await page.evaluate(from => { const c = N.sound.ctx.currentTime, off = ASKED.filter(q => q.at === null || !q.buffer), first = Math.min(...ASKED.map(q => q.at)); return { asked: ASKED.length, silent: off.length, early: ASKED.filter(q => q.at < from - 1e-6).length, first: +(first - from).toFixed(2), apart: +Math.max(...[...new Set(WANTED.map(w => w.set || (ASKED.find(q => q.n === w.n) || {}).buffer))].filter(Boolean).map(k => { const d = WANTED.map(w => [w, ASKED.find(q => q.n === w.n)]).filter(([w, q]) => q && (w.set || q.buffer) === k).map(([w, q]) => q.at - w.t); return Math.max(...d) - Math.min(...d); })).toFixed(4), set: WANTED.filter(w => w.set).length, room: Boolean(N.sound.hall.buffer), around: N.sound.loops.filter(o => o.n.buffer).length }; }, n[1]);
    check(`${l}: all that was wanted before it was made is played after all`, got.asked > 100 && !got.silent && !got.early && !got.apart && got.set === 6 && got.room && got.around === 2, got); check(`${l}: nothing breaks`, !page.faults.length, page.faults.slice(0, 2)); await page.close();
  }));

  // 4. The same press, but the player is gone again at once, twice, and with the usual limit on sounds: of the water and the rooms, only the last place's
  {
    const page = await open(false, true); const seen = await page.evaluate(() => { const S = N.sound; S.unlock(); for (const l of ['tide', 'galaxy']) { for (let i = 0; i < 20; i++) { S.last = -9; S.playSwallow(1 + i % 4, 1 + i); } S.playTierUp(); N.restartGame(false, l); window.OLD = [...window.OLD || [], ...S.loops]; } OLD.splice(-2); return S.busy.length <= B.SCORE.TOGETHER; }); await idle(page);
    const got = await page.evaluate(() => ({ old: OLD.filter(o => o.n.buffer).length, now: N.sound.loops.filter(o => o.n.buffer).length, room: N.sound.hall.buffer === N.sound.made.get('hallgalaxy') })); check('away again before anything is made: only the water of the last place runs, in its room', seen && !got.old && got.now === 2 && got.room && !page.faults.length, [seen, got, page.faults.slice(0, 2)]); await page.close();
  }

  // 5. What was wanted in one place and never made there is not heard in the next, nor after Restart, there and back, or sound off and on. What is wanted after that comes, and no later than it must
  const leaves = { 'another place': ['deep'], 'there and back': ['deep', 'reef'], 'two places on': ['tide', 'orbit'], Restart: ['reef'], 'sound off and on': [] };
  await Promise.all([...PLACES.map(from => [from, from === 'reef' ? ['deep'] : ['reef'], `from ${from}`]), ...Object.entries(leaves).map(([name, to]) => ['reef', to, name])].map(async ([from, to, name]) => {
    const page = await open(false, true), all = await page.evaluate(async ([from, to]) => {
      const S = N.sound, ask = f => { const n = PLAYED.length; f(); return PLAYED.slice(n); }, some = () => { S.last = -9; S.playSwallow(4, 40); S.playBileSquelch(); S.playAnchorSnap(); S.playTierUp(); S.cue('surge'); S.far('latch', 1); }; if (from !== 'reef') N.restartGame(false, from); S.unlock(); S.wake(1e6); // (hardly a piece is made before the hole has left)
      const old = ask(some), heavy = S.busy.length; await new Promise(q => setTimeout(q, 120)); const went = S.ctx.currentTime, begun = old.filter(q => q.at !== null); /* a short one may be made by then and plays on, as ever */ const go = () => { if (!to.length) { document.getElementById('btnMute').click(); document.getElementById('btnMute').click(); } for (const l of to) N.restartGame(false, l); }; go();
      const left = S.busy.filter(v => !begun.some(q => q.n === v.n)).length, t = S.ctx.currentTime; await new Promise(q => setTimeout(q, 300)); const now = S.ctx.currentTime, fresh = ask(() => S.playBileSquelch()); window.OLD5 = old.filter(q => !begun.includes(q)); window.NEW5 = fresh; return { old: old.length, begun: begun.map(q => +(q.at - went).toFixed(2)), heavy, left, off: S.muted, waited: +(now - t).toFixed(2), now };
    }, [from, to]); await idle(page);
    const got = await page.evaluate(now => ({ heard: OLD5.filter(q => q.at !== null).length, fresh: NEW5.length === 1 && NEW5[0].at !== null && NEW5[0].at >= now - 1e-6, late: NEW5.length && +(NEW5[0].at - now).toFixed(2) }), all.now); check(`left before its sounds were made, ${name}: none of them is heard any more, a new one is`, all.old > 20 && all.old - all.begun.length > 10 && all.heavy > 3 && !all.left && !all.off && !got.heard && got.fresh && !page.faults.length, { ...all, ...got, faults: page.faults.slice(0, 2) }); await page.close();
  }));
  // And one that has begun plays on to its end over the trip, as ever
  {
    const page = await open(false, false); await idle(page); const got = await page.evaluate(async () => { const S = N.sound; S.unlock(); PLAYED.length = 0; S.playBileSquelch(); const q = PLAYED[0]; let ended = null; q.n.addEventListener('ended', () => { ended = S.ctx.currentTime; }); N.restartGame(false, 'deep'); await new Promise(r => setTimeout(r, 1500)); return { at: q.at, ended: ended !== null && +(ended - q.at).toFixed(1) }; }); check('a sound that has begun plays on to its end', got.at !== null && got.ended >= .7 && !page.faults.length, got); await page.close();
  }
  await browser.close(); console.log(bad.length ? bad.length + ' bad' : 'All good'); finish(bad);
})();
