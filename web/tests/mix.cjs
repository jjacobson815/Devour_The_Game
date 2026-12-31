// What is heard of the big moments. Time dilation's six falling notes all sound over the fanfare, whichever way it is set off; everything else is let through and cut exactly as it always was,
// and nothing gets louder than the loudest moment, Gravity surge. Usage: node web/tests/mix.cjs [page.html]
const { chromium } = require('playwright'), fs = require('fs'), path = require('path'), { did, finish } = require('./finish.cjs');
const PLACES = ['reef', 'deep', 'tide', 'orbit', 'star', 'galaxy'];
// Asked for, begun, and hushed to make room (within the first moment), for each moment by itself; the same in every place
const ALWAYS = { sizeup: [12, 12, 0], surge: [14, 14, 2], horizon: [20, 17, 5], win: [13, 13, 1], found: [5, 5, 0] };
(async () => {
  let html = fs.readFileSync(process.argv[2] || path.join(__dirname, '..', 'index.html'), 'utf8'); const swap = (a, b) => { if (html.split(a).length !== 2) throw new Error('Hook not found, update tests/mix.cjs: ' + a); html = html.replace(a, () => b); };
  swap('  const sound = TUNING.SOUND_MIX', '  window.B = { SCORE, BENCH, Score };\n  const sound = TUNING.SOUND_MIX'); swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, restartGame, sound, update, usePower };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  const bad = [], check = (what, ok, more) => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, more === undefined ? '' : JSON.stringify(more).slice(0, 900)); if (!ok) bad.push(what); };
  const browser = await chromium.launch({ args: ['--autoplay-policy=no-user-gesture-required'] }), page = await browser.newPage({ viewport: { width: 1280, height: 720 } }), faults = []; page.on('pageerror', e => faults.push(e.message)); page.on('console', m => /^Sound:/.test(m.text()) && faults.push(m.text()));
  await page.route('**/three.min.js', r => r.abort()); await page.route('http://x.test/', r => r.fulfill({ body: html, contentType: 'text/html' })); await page.goto('http://x.test/'); await page.evaluate(() => document.getElementById('btnPictureWithout')?.click()); await page.waitForFunction(() => !N.sound.todo.length && !N.sound.asked.length, null, { timeout: 60000 });
  const got = await page.evaluate(async PLACES => {
    // The game's own sound on a sound card that works out what would be heard. Its clock stands still, so everything belongs to one moment
    const REAL = window.AudioContext, S = N.sound, card = sec => { window.AudioContext = function () { return new OfflineAudioContext(2, 44100 * sec, 44100); }; }; const sources = []; const make = BaseAudioContext.prototype.createBufferSource; BaseAudioContext.prototype.createBufferSource = function () { const n = make.call(this), go = n.start.bind(n), q = { n, at: null }; sources.push(q); n.start = (t = 0, ...a) => { q.at = t; return go(t, ...a); }; return n; };
    const fresh = () => { S.ctx = null; S.loops = []; S.reel = null; S.busy = []; S.waits.clear(); S.last = undefined; S.chain = 0; S.unlock(); S.tick(3); };
    // What became of everything that was asked for in one moment
    const seen = f => { const play = S.play, list = []; S.play = function (name, t, vol, more) { const n = sources.length, v = play.call(this, name, t, vol, more), g = v.g.gain, hush = g.cancelScheduledValues.bind(g), q = { name, note: more && more.note, t: +(t - this.ctx.currentTime).toFixed(3), begun: sources[n].at !== null, cut: false }; g.cancelScheduledValues = at => { q.cut = true; return hush(at); }; list.push(q); return v; }; const say = S.say; let asked = 0; S.say = function (...a) { asked++; return say.apply(this, a); }; try { f(); } finally { delete S.play; delete S.say; } return { asked, list }; };
    const count = q => [q.asked, q.list.filter(v => v.begun).length, q.list.filter(v => v.cut).length], out = {}; card(4);
    for (const l of PLACES) {
      N.restartGame(false, l); const s = N.s, p = s.player; s.opening = null; for (let i = 0; i < 30; i++) N.update(1 / 60); const o = out[l] = {}, chord = () => S.chord;
      const bells = q => { const C = chord(), want = [C[4] + 24, C[3] + 24, C[2] + 24, C[1] + 24, C[4] + 12, C[3] + 12], b = q.list.filter(v => v.name === 'bell').slice(-6); return { notes: b.map(v => v.note).join() === want.join() && b.every((v, i) => Math.abs(v.t - i * .14) < .002 && v.begun && !v.cut), others: q.list.filter(v => !b.includes(v)).filter(v => v.begun).length, cut: q.list.filter(v => v.cut).length }; };
      const over = () => { s.power = null; s.nextUp = []; s.remnants = []; s.news = null; };
      fresh(); s.bank = { time: 1 }; o.kept = bells(seen(() => N.usePower(s, 'time'))); over(); // from the buttons
      fresh(); /* a fourth goes off at once */ s.bank = { time: 3 }; s.remnants = [{ key: 'time', x: p.x, y: p.y, state: 'waiting', t: 9, shown: 0, far: 300, left: 6, stays: 8, vx: 0, vy: 0 }]; o.fourth = bells(seen(() => { for (let i = 0; i < 90 && !s.power; i++) N.update(1 / 60); })); o.on = s.power && s.power.key; over();
      fresh(); s.power = { key: 'surge', left: .01 }; s.nextUp = ['time']; o.next = bells(seen(() => { for (let i = 0; i < 30 && !(s.power && s.power.key === 'time'); i++) N.update(1 / 60); })); over(); // it had to wait for another one
      // the others
      for (const [name, f] of Object.entries({ sizeup: () => S.playTierUp(), surge: () => { S.playTierUp(); S.cue('surge'); }, horizon: () => { S.playTierUp(); S.cue('horizon'); }, win: () => S.playWin(), found: () => S.cue('found') })) { fresh(); o[name] = count(seen(f)); }
      // Small sounds while the notes ring: as many as with the fanfare alone, and never more than the seats there are
      const crowd = f => { fresh(); f(); const q = seen(() => { for (let i = 0; i < 12; i++) { S.last = -9; S.playSwallow(1 + i % 4, 1 + i * 2); } }); return [...count(q), S.busy.length]; }; o.crowd = [crowd(() => S.playTierUp()), crowd(() => { S.playTierUp(); S.cue('time'); })];
    }
    // How loud: the highest point, and the loudest .4 seconds
    const db = v => +(20 * Math.log10(v)).toFixed(2), loud = async f => { S.quiet = true; S.step = 0; fresh(); f(); /* without the music: that is wherever it happens to be */ const a = await S.ctx.startRendering(), d = [a.getChannelData(0), a.getChannelData(1)]; let top = 0, best = 0; for (const c of d) for (let i = 0; i < c.length; i++) top = Math.max(top, Math.abs(c[i])); for (let i = 0; i + 17640 < a.length; i += 2205) { let e = 0; for (const c of d) for (let j = i; j < i + 17640; j++) e += c[j] * c[j]; best = Math.max(best, Math.sqrt(e / 35280)); } return [db(top), db(best)]; };
    const levels = {}; for (const l of PLACES) { N.restartGame(false, l); levels[l] = { time: await loud(() => { S.playTierUp(); S.cue('time'); }), surge: await loud(() => { S.playTierUp(); S.cue('surge'); }) }; }
    window.AudioContext = REAL; return { out, levels };
  }, PLACES);
  for (const l of PLACES) { const o = got.out[l], all = ['kept', 'fourth', 'next'].every(k => o[k].notes && o[k].others === (k === 'next' ? 15 : 12) && o[k].cut === (k === 'next' ? 3 : 0) /* the three notes that end the one before make way for the fanfare, as before */) && o.on === 'time'; check(`${l}: Time dilation plays its six notes and the whole fanfare, from the buttons, picked up when three are kept, and after another one`, all, all ? undefined : [o.kept, o.fourth, o.next, o.on]);
    check(`${l}: every other big moment is let through and cut as before`, ['sizeup', 'surge', 'horizon', 'win', 'found'].every(k => o[k].join() === ALWAYS[k].join()), [o.sizeup, o.surge, o.horizon, o.win, o.found]); check(`${l}: small sounds find as much room as with the fanfare alone`, o.crowd[0].join() === o.crowd[1].join() && o.crowd[0][3] === 12, o.crowd); }
  const top = i => Math.max(...PLACES.map(l => got.levels[l].surge[i])); check('nothing of it is louder than the loudest moment, Gravity surge, by more than .4 dB', PLACES.every(l => got.levels[l].time.every((v, i) => v > -30 && v <= top(i) + .4)), got.levels);
  check('nothing breaks', !faults.length, faults.slice(0, 2)); await browser.close(); console.log(bad.length ? bad.length + ' bad' : 'All good'); finish(bad);
})();
