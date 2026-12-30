// Plays the far places (The Long Way Round, Kite Season, Three Pale Spots) with scripted players, without their pictures, at 60 steps a second, and checks their rules.
// Usage: node web/tests/far.cjs [orbit|star|galaxy]   (needs playwright)
const { did, finish } = require('./finish.cjs');
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
(async () => {
  let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8'); const swap = (a, b) => { if (!html.includes(a)) throw new Error('Hook not found, update tests/far.cjs: ' + a.slice(0, 50)); html = html.replace(a, () => b); };
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, FAR, shipAt, at, T: TUNING, usePower, unleash, growthWrites: 0 };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();'); swap('    where[what] = text;', '    where[what] = text; if (window.N && where === growthBarEl.style) N.growthWrites++;');
  // seed 0 aims well, others less well. lazy: only ever goes to the nearest worthwhile thing, and never uses what the place is about on purpose
  const play = (level, seed, lazy) => {
    N.restartGame(false, level); const s = N.s, p = s.player, sizes = [], seen = new Set(), bad = []; let r = seed * 7919 + 1, last = 0, idle = 0, was = 0;
    const rnd = () => (r = (r * 16807) % 2147483647) / 2147483647, pace = () => N.T.BASE_MOVE_SPEED + (p.tier - 1) * N.T.SPEED_PER_TIER_BONUS, far = (a, b) => Math.hypot(a.x - b.x, a.y - b.y), idles = list => list.filter(o => o.state === 'idle');
    const better = (best, to, worth) => worth > best.worth ? { to, worth } : best;
    const goal = { // where to go now
      orbit() {
        const F = s.far; if (p.tier >= 4) { if (s.boss.state !== 'aloft') return s.boss; const B = F.tow.bend; if (B && far(p, B) > 20) return B; const near = idles(F.yard).filter(o => !o.shut).sort((a, b) => far(a, p) - far(b, p))[0]; return B ? near && far(near, p) < 260 ? near : B : F.tow.ships[0].state === 'idle' ? F.tow.ships[0] : near; }
        let best = { worth: 0 }; for (const o of idles(s.objects)) if (!o.shut && o.tier <= p.tier) { const B = o.flight && !lazy && o.flight.bend; best = o.flight && !lazy ? better(best, B || o, o.mass * (B ? idles(o.flight.ships).length : 2) / (far(B || o, p) / pace() + (B ? 1.5 : 3))) : better(best, o, o.mass / (far(o, p) / pace() + .4) * (o.flight ? .3 : 1)); } return best.to;
      },
      star() {
        const K = s.far.kites[0]; if (p.tier >= 4) return K.tied ? N.at((p.x - p.y) * Math.SQRT1_2 < 1000 && Math.abs(p.x + p.y) > 300 ? 1050 : 1230, 0) : s.boss.state === 'vulnerable' ? s.boss : p;
        let best = { worth: 0 }; for (const o of idles(s.objects)) if (!o.shut && !o.reel && o.tier <= p.tier) best = better(best, o, o.mass / (far(o, p) / pace() + .4));
        if (!lazy) for (const K of s.far.kites) if (!K.sun) { let i = K.beads.length; while (i > 0 && K.beads[i - 1].tier <= p.tier) i--; const l = K.beads.slice(i); if (l.length > 1) { const spot = { x: (l[0].x + l[1].x) / 2, y: (l[0].y + l[1].y) / 2 }; best = better(best, spot, l.reduce((m, o) => m + o.mass, 0) / (far(spot, p) / pace() + 1.5)); } } return best.to;
      },
      galaxy() {
        const F = s.far; if (F.lap) return null; if (p.tier >= 4) return F.phase === 'lap' ? F.own.pearl : s.boss;
        let best = { worth: 0 }; for (const o of idles(s.objects)) if (!o.net && o.tier <= p.tier) best = better(best, o, o.mass / (far(o, p) / pace() + (o.ring ? 1.2 : .4)));
        if (!lazy) for (const R of F.rings) if (!(R.rest > 0)) best = better(best, R.pearl, idles(s.objects).filter(o => o.ring === R && o.tier <= p.tier).reduce((m, o) => m + o.mass, 0) / (far(R.pearl, p) / pace() + 2.2)); return best.to;
      }
    }[level];
    for (let i = 0; i < 60 * 300 && s.status === 'playing'; i++) {
      sizes[p.tier - 1] ??= +s.timeElapsed.toFixed(1);
      if (i % 12 === 0) { const to = goal(); if (to) N.input.targetWorld = { x: to.x + (seed ? (rnd() - .5) * 30 : 0), y: to.y + (seed ? (rnd() - .5) * 30 : 0) }; }
      for (const k in s.bank) N.usePower(s, k); const held = idles(s.objects).filter(o => o.shut); N.update(1 / 60);
      for (const o of held) if (o.shut && o.state !== 'idle') bad.push('went in while it was held: ' + o.kind);
      for (const o of s.objects) { if (o.state === 'eaten' && !seen.has(o)) { seen.add(o); if (o.tier > p.tier + 1) bad.push('too big: ' + o.kind); } if (o.state === 'idle' && !(Math.max(Math.abs(o.x), Math.abs(o.y)) < s.half + 60)) throw new Error(o.kind + ' left the board'); }
      if (s.eatenCount !== was) { was = s.eatenCount; last = s.timeElapsed; } idle = Math.max(idle, s.timeElapsed - last);
    }
    if (s.status !== 'won') bad.push('not won'); return { level, seed, lazy, status: s.status, seconds: +s.timeElapsed.toFixed(1), sizes, longestWithoutFood: +idle.toFixed(1), eaten: s.eatenCount, bad };
  };
  // Touched once, a squadron comes through that very spot twice, in single file, and then flies its old round again
  const loop = () => {
    N.restartGame(false, 'orbit'); const s = N.s, p = s.player, f = s.far.flights.find(f => f.ships[0].kind === 'dart'), o = f.ships[2]; for (const q of s.objects) if (q.flight !== f) q.state = 'eaten';
    const old = f.way; p.x = o.x + 60; p.y = o.y; N.input.targetWorld = null; for (let i = 0; i < 60 && !f.bend; i++) N.update(1 / 60); if (!f.bend) return { bad: ['a graze did not bend the path'] };
    const spot = { x: f.bend.x, y: f.bend.y }, passes = f.ships.map(() => 0), was = f.ships.map(() => true); p.x = p.y = -1300; let back = 0, jump = 0, prev = f.ships.map(o => ({ x: o.x, y: o.y }));
    for (let i = 0; i < 60 * 30 && !back; i++) { N.update(1 / 60); f.ships.forEach((o, j) => { const on = Math.hypot(o.x - spot.x, o.y - spot.y) < 22; if (on && !was[j]) passes[j]++; was[j] = on; jump = Math.max(jump, Math.hypot(o.x - prev[j].x, o.y - prev[j].y)); prev[j] = { x: o.x, y: o.y }; }); if (!f.bend) back = s.timeElapsed; }
    return { loop: true, passes, back: +back.toFixed(1), jump: +jump.toFixed(1), bad: [...(passes.every(n => n >= 2) ? [] : ['some ship did not come back twice: ' + passes]), ...(back ? [] : ['the old round is not taken up again']), ...(jump < 12 ? [] : ['a ship jumps ' + jump])] };
  };
  // Cut a moon's string near its head at Size 2: every comet and all the ice behind it comes in, the moon stays. Cut a planet's at Size 2: its moons stay
  const cut = () => {
    const bad = [], out = {}; for (const kind of ['moonKite', 'worldKite']) {
      N.restartGame(false, 'star'); const s = N.s, p = s.player, K = s.far.kites.find(K => K.head && K.head.kind === kind), beads = [...K.beads]; for (const o of s.objects) if (o.kite !== K) o.state = 'eaten';
      Object.assign(p, { tier: 2, mass: 100, radius: 38, targetRadius: 38 }); const a = K.head, b = beads[0]; p.x = (a.x + b.x) / 2; p.y = (a.y + b.y) / 2; const aim = { x: p.x, y: p.y }; for (let i = 0; i < 60 * 6; i++) { N.input.targetWorld = aim; N.update(1 / 60); }
      const small = beads.filter(o => o.tier <= 2), big = beads.filter(o => o.tier > 2); out[kind] = `${small.filter(o => o.state === 'eaten').length}/${small.length} small, ${big.filter(o => o.state === 'idle').length}/${big.length} big left`;
      if (!small.every(o => o.state === 'eaten')) bad.push(kind + ': not all that fits came in'); if (!big.every(o => o.state === 'idle') || K.head !== a) bad.push(kind + ': something too big came off');
    } return { cut: out, bad };
  };
  // Round a ring once: all that fits comes in and what is too big stays. A push away from the ring lets go of it, and nothing comes in
  const net = () => {
    const bad = [], out = {}; for (const how of ['round', 'away']) {
      N.restartGame(false, 'galaxy'); const s = N.s, p = s.player, F = s.far, R = F.rings.find(R => s.objects.filter(o => o.ring === R && o.tier === 2).length > 3 && s.objects.some(o => o.ring === R && o.tier === 3)), mine = s.objects.filter(o => o.ring === R); for (const o of s.objects) if (o.ring !== R) o.state = 'eaten';
      Object.assign(p, { tier: 2, mass: 100, radius: 38, targetRadius: 38, x: R.pearl.x + (R.pearl.x - R.x) * .5, y: R.pearl.y + (R.pearl.y - R.y) * .5 }); for (let i = 0; i < 120 && !F.lap; i++) { N.input.targetWorld = { x: R.pearl.x, y: R.pearl.y }; N.update(1 / 60); } if (!F.lap) { bad.push('the pearl does not start its ring'); continue; }
      let off = 0; N.input.targetWorld = null; for (let i = 0; i < 60 * 8; i++) { if (how === 'away' && i === 40) N.input.targetWorld = { x: R.x + (p.x - R.x) * 2.5, y: R.y + (p.y - R.y) * 2.5 }; N.update(1 / 60); if (F.lap && i > 25) off = Math.max(off, Math.abs(Math.hypot(p.x - R.x, p.y - R.y) - R.r)); }
      const small = mine.filter(o => o.tier <= 2), big = mine.filter(o => o.tier > 2), eaten = small.filter(o => o.state === 'eaten').length; out[how] = `${eaten}/${small.length} small, ${big.filter(o => o.state === 'idle').length}/${big.length} big left, ${off.toFixed(1)} off the ring`;
      if (how === 'round' ? eaten < small.length : F.nets) bad.push(how + ': wrong catch'); if (big.some(o => o.state !== 'idle')) bad.push(how + ': something too big came in'); if (off > 3) bad.push(how + ': off the ring');
    } return { net: out, bad };
  };
  const browser = await chromium.launch(), all = [], only = process.argv[2];
  const run = async (fn, ...args) => { const page = await browser.newPage(); page.on('pageerror', e => all.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html); const got = await page.evaluate(`(${fn})(...${JSON.stringify(args)})`); await page.close(); did(); console.log(JSON.stringify(got)); all.push(...got.bad); };
  // Its own last ring: let go of on the way round, taken up again, and the level is won
  const again = () => { N.restartGame(false, 'galaxy'); const s = N.s, p = s.player, F = s.far, R = F.own, bad = []; let left = 0, back = 0, won = 0; s.objects = []; p.tier = 4; p.mass = s.steps[3] + 1; F.phase = 'beats'; F.since = 99; p.x = R.x + R.r; p.y = R.y;
    for (let i = 0; i < 60 * 40 && s.status === 'playing'; i++) { const t = i / 60; if (F.lap && !left && F.lap.arc > 1.5) { left = t; F.lap.free = true; }
      if (left && F.lap && !back && t < left + 2) { const d = Math.hypot(p.x - R.x, p.y - R.y); N.input.keyDir = { x: (R.x - p.x) / d, y: (R.y - p.y) / d }; } else { N.input.keyDir = null; if (left && !back && F.lap) back = t; if (!F.lap) N.input.targetWorld = { x: R.pearl.x, y: R.pearl.y }; }
      N.update(1 / 60); if (s.status === 'won') won = t; }
    N.input.keyDir = null; if (!left || !back || !won) bad.push('leaving the last ring and coming back does not finish the level'); return { lastRing: { left, back, won }, bad }; };
  // The growth bar from the first moment of its own last ring to the win: always a number, never less than before. How: 'once' round, 'left' and taken up again, or with Time dilation 'slow' running for a part of it
  const bar = (rate, how) => { N.restartGame(false, 'galaxy'); const s = N.s, p = s.player, F = s.far, R = F.own, bad = [], el = document.getElementById('growthBar'), shown = []; let left = 0, back = 0, laps = 0, was = null; s.objects = []; p.tier = 4; p.mass = s.steps[3] + 1; F.phase = 'beats'; F.since = 99; p.x = R.x + R.r; p.y = R.y;
    for (let i = 0; i < rate * 40 && s.status === 'playing'; i++) { const t = i / rate; if (how === 'left' && F.lap && !left && F.lap.arc > 1.5) { left = t; F.lap.free = true; } if (how === 'slow' && F.lap && !s.power && !back && F.lap.arc > 1) { back = t; s.bank = { time: 1 }; N.usePower(s, 'time'); if (s.power) s.power.left = 3; else bad.push('Time dilation did not start'); }
      if (left && F.lap && !back) { const d = Math.hypot(p.x - R.x, p.y - R.y); N.input.keyDir = { x: (R.x - p.x) / d, y: (R.y - p.y) / d }; } else { N.input.keyDir = null; if (!F.lap && F.phase === 'lap') N.input.targetWorld = { x: R.pearl.x, y: R.pearl.y }; }
      N.update(1 / rate); if (F.lap && F.lap !== was) laps++; if (left && !back && !F.lap && laps === 1) back = t; was = F.lap; if (laps) shown.push(el.style.width); }
    N.input.keyDir = null; const at = shown.map(w => /^\d+(\.\d+)?%$/.test(w) ? parseFloat(w) : NaN), down = at.findIndex((v, i) => !(v >= (i ? at[i - 1] : 0) && v <= 100)), say = `${rate} steps a second, ${how}: `;
    if (s.status !== 'won' || laps !== (how === 'left' ? 2 : 1)) bad.push(say + 'the last ring did not go as planned'); if (down >= 0) bad.push(say + `the growth bar goes from ${shown[down - 1]} to ${shown[down]}`); if (at[at.length - 1] !== 100) bad.push(say + 'the growth bar is not full at the win'); return { bar: { rate, how, laps, from: shown[0], low: Math.min(...at), to: shown[shown.length - 1] }, bad }; };
  // The growth bar at the largest size of the first two: at every step what the place itself counts, never less than before. key: the power-up that runs whenever it can. from: the size at which the first one is set off, 2 and 3 being carried into the largest
  const sections = (level, rate, key, from) => { N.restartGame(false, level); const s = N.s, p = s.player, el = document.getElementById('growthBar'), bad = [], say = `${level}, ${rate} steps a second, ${key} from Size ${from}: `, shown = [], ran = []; let wrong = null, most = 0, carried = false, had = null, wait = 0;
    const bite = s.objects.find(o => o.tier === 1 && !o.flight && !o.shut && !o.stream && !o.kite && o.state === 'idle' && (level !== 'star' || !s.far.kites.some(K => K.head === o || K.beads.includes(o))));
    s.objects = s.objects.filter(o => o.tier === 4 || o.tow || o.flight === s.far.tow || o.kind === 'sunworld' || level === 'star' && s.far.kites[0].beads.includes(o)); p.tier = from; p.mass = s.steps[from] - 1; s.bank = { [key]: 3 };
    const go = to => { N.input.targetWorld = to && { x: to.x, y: to.y }; }, tick = () => { N.growthWrites = 0; N.update(1 / rate); most = Math.max(most, N.growthWrites); if (p.tier < 4) return; const f = Math.round(N.FAR[level].last(s) * 100); if (el.style.width !== f + '%' && !wrong) wrong = `${el.style.width} for ${f}% after ${s.timeElapsed.toFixed(2)} s, power-up ${s.power ? s.power.key : 'none'}`; shown.push(parseFloat(el.style.width)); };
    if (from < 4) { N.usePower(s, key); for (let i = 0; i < rate / 2; i++) tick(); bite.mass = s.steps[3] + (s.steps[4] - s.steps[3]) * .12 - p.mass; bite.x = p.x; bite.y = p.y; s.objects.push(bite); for (let i = 0; i < rate * 3 && p.tier < 4; i++) { carried = Boolean(s.power); tick(); } }
    for (let i = 0; i < rate * 150 && s.status === 'playing'; i++) {
      if (s.power) { if (s.power !== had) { had = s.power; ran.push(p.tier); } if (from === 4 && s.power.left > 4) s.power.left = 4; wait = 1; } else if ((wait -= 1 / rate) < 0 && s.bank[key] && key !== 'horizon') N.usePower(s, key);
      if (i % Math.round(rate / 5) === 0) { const F = s.far; if (level === 'orbit') { const near = F.yard.filter(o => o.state === 'idle' && !o.shut).sort((a, b) => Math.hypot(a.x - p.x, a.y - p.y) - Math.hypot(b.x - p.x, b.y - p.y))[0], tug = F.tow.ships[0]; go(s.boss.state !== 'aloft' ? s.boss : near || F.tow.bend || (tug.state === 'idle' ? tug : null)); } else go(F.kites[0].tied ? N.at((p.x - p.y) * Math.SQRT1_2 < 1000 && Math.abs(p.x + p.y) > 300 ? 1050 : 1230, 0) : s.boss.state === 'vulnerable' ? s.boss : p); }
      tick(); }
    N.input.targetWorld = null; const down = shown.findIndex((v, i) => !(v >= (i ? shown[i - 1] : 0) && v <= 100));
    if (s.status !== 'won' || from < 4 && !carried || from === 4 && ran.length < 2) bad.push(say + 'the end did not go as planned'); if (wrong) bad.push(say + 'the growth bar shows ' + wrong); if (down >= 0) bad.push(say + `the growth bar goes from ${shown[down - 1]} to ${shown[down]}`); if (most > 1) bad.push(say + `the growth bar is written ${most} times in one step`); if (shown[shown.length - 1] !== 100) bad.push(say + 'the growth bar is not full at the win');
    return { sections: { level, rate, key, from, ran: ran.length, seconds: +s.timeElapsed.toFixed(1), first: shown[0], last: shown[shown.length - 1], most }, bad }; };
  // Its style is written once a step at the most, in every place, at every size, with and without a power-up
  const once = () => { const bad = [], most = {}; for (const level of ['reef', 'deep', 'tide', 'orbit', 'star', 'galaxy']) { let m = 0; for (const tier of [1, 2, 3, 4]) for (const key of [null, 'horizon', 'time', 'surge']) { N.restartGame(false, level); const s = N.s, p = s.player; s.opening = null; p.tier = tier; p.mass = (s.steps[tier - 1] + s.steps[tier]) / 2; N.update(1 / 60); if (key) N.unleash(s, { key }); for (let i = 0; i < 20; i++) { p.mass += 1; N.growthWrites = 0; N.update(1 / 60); m = Math.max(m, N.growthWrites); } } most[level] = m; if (m > 1) bad.push(`${level}: the growth bar is written ${m} times in one step`); } return { growthBarWrites: most, bad }; };
  if (!only) await run(once);
  // Event horizon ends while a net is still coming in: whatever has become too big goes back to its ring, and nothing is left hanging on the hole.
  // Once with nothing after it, and once with a fourth Gravity surge that had to wait and starts at that very moment: it may take what fits, no more
  const late = () => { const bad = [], ends = {}; for (const next of [null, 'surge']) for (let tenth = 0; tenth <= 20; tenth++) {
      N.restartGame(false, 'galaxy'); const s = N.s, p = s.player, F = s.far, R = F.rings.find(R => s.objects.filter(o => o.ring === R && o.tier === 2).length > 3 && s.objects.filter(o => o.ring === R && o.tier === 3).length > 2), say = `horizon ending ${tenth / 10} s after the net closes${next ? ', a surge waiting' : ''}: `; s.objects = s.objects.filter(o => o.ring === R); s.remnants = [];
      Object.assign(p, { tier: 2, mass: s.steps[1] + 1, radius: 38, targetRadius: 38, x: R.pearl.x + (R.pearl.x - R.x) * .5, y: R.pearl.y + (R.pearl.y - R.y) * .5 }); N.unleash(s, { key: 'horizon' }); const all = s.objects.slice(), was = new Map(); let shut = 0, wrong = 0, got = [], jump = 0;
      const far = o => Math.hypot(o.x - p.x, o.y - p.y), one = () => { for (const o of all) was.set(o, { state: o.state, x: o.x, y: o.y }); N.update(1 / 60); for (const o of all) { const w = was.get(o); if (w.state === 'idle' && o.state !== 'idle' && o.tier > p.tier + (s.power && s.power.key === 'horizon' ? 1 : 0)) wrong++; if (w.state === 'idle' && o.state === 'idle' && !o.net) jump = Math.max(jump, Math.hypot(o.x - w.x, o.y - w.y)); } };
      for (let i = 0; i < 60 * 9 && !F.nets; i++) { s.power.left = 9; if (!F.lap) N.input.targetWorld = { x: R.pearl.x, y: R.pearl.y }; one(); } if (!F.nets) { bad.push(say + 'the net did not close'); continue; } got = all.filter(o => o.net); jump = 0; p.mass = s.steps[1] + 1;
      if (next) { s.bank = { [next]: 3 }; s.remnants.push({ key: next, x: p.x, y: p.y, state: 'waiting', t: 1, shown: 0, far: 0, left: 8, stays: 8, vx: 0, vy: 0 }); s.power.left = 9; one(); if ((s.nextUp || []).join() !== next) bad.push(say + 'the fourth is not waiting'); } s.power.left = tenth / 10 + 1e-6;
      for (let i = 0; i < 180; i++) { N.input.targetWorld = { x: p.x + (p.x - R.x), y: p.y + (p.y - R.y) }; p.mass = Math.min(p.mass, s.steps[2] - 1); one(); } const left = got.filter(o => o.state !== 'eaten'), hung = left.filter(o => o.state !== 'idle' || o.net || o.ring !== R || Math.hypot(o.x - R.x, o.y - R.y) > R.r), at = left.map(o => ({ x: o.x - p.x, y: o.y - p.y })); for (let i = 0; i < 20; i++) one();
      if (next && (s.nextUp.length || s.bank[next] !== 3)) bad.push(say + 'the waiting one did not start, or cost a kept one'); ends[(next || '') + tenth / 10] = `${got.length - left.length} in, ${left.length} back`; if (!got.some(o => o.tier === 3)) bad.push(say + 'nothing one size larger was caught'); if (hung.length || left.some((o, i) => Math.hypot(o.x - p.x - at[i].x, o.y - p.y - at[i].y) < 1)) bad.push(say + `${hung.length} left hanging`); if (wrong) bad.push(say + wrong + ' too big went in'); if (jump > 25) bad.push(say + 'a star jumps ' + jump.toFixed(0)); if (left.some(o => o.tier <= 2)) bad.push(say + 'one that fits was not eaten'); }
    N.input.targetWorld = null; return { late: ends, bad }; };
  for (const level of ['orbit', 'star', 'galaxy']) if (!only || only === level) { for (const [seed, lazy] of [[0, false], [1, false], [2, false], [0, true]]) await run(play, level, seed, lazy); if (level !== 'galaxy') for (const rate of [30, 60, 144]) for (const [key, from] of [['time', 4], ['surge', 4], ['horizon', 2], ['time', 2], ['surge', 2], ['horizon', 3], ['time', 3], ['surge', 3]]) await run(sections, level, rate, key, from); await run({ orbit: loop, star: cut, galaxy: net }[level]); if (level === 'galaxy') { await run(late); await run(again); for (const rate of [30, 60, 144]) for (const how of ['once', 'left', 'slow']) await run(bar, rate, how); } }
  await browser.close(); console.log(all.length ? 'Failed: ' + all.join('; ') : 'All good'); finish(all);
})();
