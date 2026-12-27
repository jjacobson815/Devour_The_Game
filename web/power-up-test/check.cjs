// Checks the power-up test page against decisions D-04, D-05 (step 1) and D-06, with the rules only (no drawing), stepped at a fixed 1/60 s.
// Usage: node web/power-up-test/check.cjs   (needs playwright, like web/tests/play.cjs)
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const html0 = fs.readFileSync(path.join(__dirname, '..', 'playable', '05-power-up-pair.html'), 'utf8');
const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found: ' + a.slice(0, 50)); return s.replace(a, () => b); };
let html = swap(html0, '  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, T: TUNING, R: REMNANT, threadSpot, eatable, project, orbit, grown };\n  // Boot\n  resize();');
html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
const players = require('../tests/players.cjs').replace("o.tier <= s.player.tier && !o.guard && !o.covered && !o.shut;", "N.eatable(s.player, o);"); // they notice what fits during Event horizon

(async () => {
  const browsers = [], errors = []; // one browser for each job, so that they run side by side
  const open = async (width, height, touch) => {
    const browser = await chromium.launch(); browsers.push(browser); const page = await (await browser.newContext({ viewport: { width, height }, hasTouch: touch, isMobile: touch })).newPage();
    page.on('pageerror', e => errors.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html); await page.evaluate(players);
    await page.evaluate(() => { // plays the reef; with `takes` it goes for every remnant as soon as one is there
      window.go = (how, takes, seed, each) => { const r = players.play('reef', how, { seed, each: (s, i) => { const q = takes && (s.remnants || []).find(q => q.state === 'waiting'); N.steer = q || null; if (each) each(s, i); } }); N.steer = null; return r; };
      const update = N.update; Object.defineProperty(N, 'update', { value: dt => { if (N.steer && N.steer.state === 'waiting') N.input.targetWorld = { x: N.steer.x, y: N.steer.y }; update(dt); }, configurable: true }); // over what the scripted player steers just before each step
    });
    return page;
  };
  const say = (what, bad, more = '') => { console.log((bad.length ? 'FAIL ' : 'ok   ') + what, more, bad.slice(0, 5).join('; ')); errors.push(...bad); };

  // The level can be won with every remnant and without; what each one gives; nothing locked is ever swallowed
  const wins = async (how, takes, from, n = 6) => { const page = await open(1280, 720, false), all = await page.evaluate(([how, takes, from, n]) => Array.from({ length: n }, (_, i) => {
    const bad = [], tell = {}, ate = new Set(); let was = null;
    const r = go(how, takes, from + i, s => {
      const p = s.player, on = s.power && s.power.key;
      if (s.remnants.filter(q => q.state === 'waiting').length > 1) bad.push('two at once');
      if (on !== was) { if (was) Object.assign(tell[was], { sec: +(s.timeElapsed - tell[was].from).toFixed(2), gave: +(N.grown(s) - tell[was].grown).toFixed(2), ate: s.eatenCount - tell[was].n }); if (on) tell[on] = { at: Math.round(s.timeElapsed), from: s.timeElapsed, size: p.tier, grown: N.grown(s), n: s.eatenCount }; was = on; }
      for (const o of s.objects) if ((o.oversize || o.state === 'pulled') && !ate.has(o)) { ate.add(o); if (o.isBossVesicle || o.guard || o.shut || o.covered || o.state === 'pulled' && (o.isBossAnchor || o.isBile)) bad.push('took something locked'); }
      if (s.boss.state !== 'anchored' && s.boss.state !== 'vulnerable' && p.tier < 4) bad.push('the boss fell early');
    });
    const s = N.s; if (r.status !== 'won') bad.push('not won: ' + JSON.stringify(r)); if (s.objects.some(o => o.state === 'pulled')) bad.push('something still hangs in the air');
    for (const k of ['time', 'horizon']) if (tell[k] && tell[k].sec > 15.05) bad.push(k + ' lasted ' + tell[k].sec);
    if (Math.abs(s.sizes.reduce((a, b) => a + b) - s.played) > .01 || s.played > s.timeElapsed + .01) bad.push('the clock is off');
    return { bad, seconds: r.seconds, sizes: r.eachSize, shown: s.remnants.length, spare: s.remnants.filter(q => q.state === 'taken' && q.left !== undefined).map(q => +q.left.toFixed(1)), tell };
  }), [how, takes, from, n]);
    const mean = f => { const v = all.map(f).filter(x => x !== undefined && !Number.isNaN(x)); return v.length ? +(v.reduce((a, b) => a + b, 0) / v.length).toFixed(1) : '-'; };
    say(`${how}, ${takes ? 'takes every one' : 'not aiming'}:`, all.flatMap(a => a.bad), `seconds ${all.map(a => Math.round(a.seconds))} | at each size ${[1, 2, 3, 4].map(k => mean(a => a.sizes[k]))} | shown ${all.map(a => a.shown)}, taken ${all.map(a => a.spare.length)}, seconds to spare ${Math.min(...all.flatMap(a => a.spare))} to ${Math.max(...all.flatMap(a => a.spare))}`);
    for (const k of ['time', 'horizon', 'surge']) { const t = all.map(a => a.tell[k]).filter(Boolean); if (t.length) console.log(`       ${k}: taken in ${t.length} of ${all.length}, at ${t.map(q => q.at)} s, at Size ${t.map(q => q.size)}, ate ${t.map(q => q.ate)}, sizes grown ${t.map(q => q.gave)}`); } };

  // Taken by touch at full speed, no sooner; what each effect does and does not do
  const effects = async () => { const page = await open(1280, 720, false), out = await page.evaluate(() => {
    const bad = [], got = {}, step = n => { for (let i = 0; i < n; i++) N.update(1 / 60); };
    const fresh = (key, tier = 2) => { N.restartGame(false, 'reef'); const s = N.s, p = s.player; p.mass = (s.steps[tier - 1] + s.steps[tier]) / 2; p.tier = tier; p.radius = p.targetRadius = [28, 41, 56, 74][tier - 1]; s.remnants = ['time', 'horizon', 'surge'].map(k => ({ key: k, state: 'taken', x: 1e4, y: 0, t: 9 })); if (key) s.remnants[0] = { key, state: 'waiting', x: p.x, y: p.y, t: 1, left: 9, stays: 9, shown: 0, far: 0 }; return s; };
    { const s = fresh(), p = s.player; s.objects = []; s.schools = []; p.x = -300; p.y = 0; s.remnants[0] = { key: 'time', state: 'waiting', x: 0, y: 0, t: 1, left: 9, stays: 9, shown: 0, far: 0 }; N.input.targetWorld = { x: 500, y: 0 }; let at = null, v = 0; for (let i = 0; i < 240 && at === null; i++) { step(1); if (s.power) { at = p.x; v = Math.hypot(p.vx, p.vy); } } if (at === null) bad.push('touching it did not take it'); else { got.touch = `taken ${Math.round(-at - p.radius)} from the rim at speed ${Math.round(v)}`; if (Math.abs(-at - p.radius - N.R.TOUCH) > 6) bad.push('not taken at the touch'); } if (!s.news || !s.waves) bad.push('not announced'); }
    const path = key => { const s = fresh(key), p = s.player, out = []; s.objects = []; s.schools = []; [[-300, 100], [200, -200], [0, 400]].forEach(([x, y]) => { N.input.targetWorld = { x, y }; for (let i = 0; i < 120; i++) { step(1); out.push(p.x, p.y); } }); return JSON.stringify(out); };
    for (const k of ['time', 'horizon', 'surge']) if (path(k) !== path()) bad.push(k + ' changed how the hole moves');
    // Time dilation: a fleeing school hangs in place, and is swept up
    const chase = key => { const s = fresh(), p = s.player, c = s.schools[0], of = c.fish; s.objects = [...of]; s.schools = [c]; s.boss.state = 'eaten'; const dx = -200 - c.x, dy = -c.y; for (const q of [...of, c, c.home]) { q.x += dx; q.y += dy; } p.x = 80; p.y = 0;
      if (key) s.remnants[0] = { key, state: 'waiting', x: 80, y: 0, t: 1, left: 9, stays: 9, shown: 0, far: 0 }; step(40); const from = of.map(o => [o.x, o.y]); let moved = 0; for (let i = 0; i < 60 * 14; i++) { const left = of.filter(q => q.state === 'idle'); if (!left.length) return { sec: +(i / 60).toFixed(1), moved: Math.round(moved) }; of.forEach((o, k) => { if (o.state === 'idle') moved = Math.max(moved, Math.hypot(o.x - from[k][0], o.y - from[k][1])); }); const n = left.sort((a, b) => Math.hypot(a.x - p.x, a.y - p.y) - Math.hypot(b.x - p.x, b.y - p.y))[0]; N.input.targetWorld = { x: n.x, y: n.y }; step(1); } return { sec: 'over 14', moved: Math.round(moved) }; };
    const a = chase('time'), b = chase(); got.school = `swept up in ${a.sec} s having moved ${a.moved}; without it ${b.sec} s, moved ${b.moved}`; if (a.moved > 12) bad.push('the school did not hang in place');
    // Event horizon: loose Size 3 food goes in, Size 4 does not; a locked one does not
    const over = (key, change) => { const s = fresh(key), o = s.objects.find(o => o.tier === 3 && !o.isBossAnchor && !o.shy && !o.riders); s.objects = [o]; s.schools = []; s.boss.state = 'eaten'; Object.assign(o, change); s.player.x = o.x + 80; s.player.y = o.y; if (key) Object.assign(s.remnants[0], { x: s.player.x, y: s.player.y }); N.input.targetWorld = { x: o.x, y: o.y }; step(120); return o.state === 'eaten' && (s.gains || []).some(g => g.big) ? 'big' : o.state === 'eaten'; };
    if (over('horizon', {}) !== 'big') bad.push('Size 3 food did not go in with a gold number'); if (over(null, {}) || over('time', {})) bad.push('Size 3 food went in without it'); if (over('horizon', { tier: 4 })) bad.push('Size 4 went in'); for (const k of ['guard', 'covered', 'shut']) if (over('horizon', { [k]: true })) bad.push(k + ' food went in');
    // Gravity surge, at every size: all that fits and is loose in reach goes in, all else stays
    got.surge = []; for (const tier of [2, 3, 4]) for (const [x, y] of [[-250, 250], [250, 0], [0, 0]]) { const s = fresh(null, tier), p = s.player; p.x = x; p.y = y; s.remnants[0] = { key: 'surge', state: 'waiting', x, y, t: 1, left: 9, stays: 9, shown: 0, far: 0 }; const before = N.grown(s), near = o => Math.hypot(o.x - x, o.y - y), all = s.objects.filter(o => o.state === 'idle' || o.state === 'riding'), loose = o => !o.isBile && !o.isBossAnchor && !o.isBossVesicle && N.eatable(p, o), inside = all.filter(o => loose(o) && near(o) < N.R.SURGE_REACH - 12), rest = all.filter(o => !loose(o)); N.input.targetWorld = null; step(1); const ring = s.boss.anchorsRemaining; step(190);
      if (inside.some(o => o.state !== 'eaten')) bad.push(`surge left ${inside.filter(o => o.state !== 'eaten').length} behind at Size ${tier}`); if (rest.some(o => o.pull)) bad.push('surge took something locked'); if (s.boss.anchorsRemaining !== ring) bad.push('surge took an anchor'); got.surge.push(`Size ${tier}: ${inside.length} things, ${(N.grown(s) - before).toFixed(2)}`); }
    // Growth numbers: they add up to what the bar did, and the counter counts things
    { const s = fresh(), p = s.player, small = s.objects.filter(o => o.tier === 1 && o.state === 'idle' && !o.isBile).slice(0, 6); s.objects = small; s.schools = []; small.forEach((o, i) => { o.x = p.x + 4 * i; o.y = p.y; }); const g = N.grown(s); step(40); const sum = s.gains.reduce((a, q) => a + q.sum, 0); if (s.gains.length !== 1 || Math.abs(sum - (N.grown(s) - g) * 100) > .01 || s.eatenCount !== 6) bad.push('growth numbers: ' + JSON.stringify([s.gains, s.eatenCount])); }
    // The clock: it waits for the first move, and stops while the hole is left alone
    { N.restartGame(false, 'reef'); const s = N.s; step(300); if (s.played) bad.push('the clock ran before the first move'); N.input.targetWorld = { x: s.player.x + 100, y: s.player.y }; step(120); N.input.targetWorld = null; step(60 * 60); got.clock = `${s.played.toFixed(1)} s counted of 62 with 60 at rest`; if (s.played > 13 || s.played < 10) bad.push('the clock counts rest'); }
    return { bad, more: Object.entries(got).map(([k, v]) => `\n       ${k}: ${v}`).join('') }; });
    say('effects:', out.bad, out.more); };

  // Someone who sets off after a while and then goes straight there: how late is too late
  const late = async () => { const page = await open(1280, 720, false), out = await page.evaluate(() => { const got = {}; for (const wait of [.5, 1, 1.5, 2, 2.5, 3]) { let n = 0, ok = 0; for (let seed = 1; seed <= 4; seed++) { go('clever', false, seed, s => { const q = (s.remnants || []).find(q => q.state === 'waiting'); N.steer = q && q.t >= wait ? q : null; }); for (const q of N.s.remnants) { n++; if (q.state === 'taken') ok++; } } got[wait] = `${ok} of ${n}`; } return got; });
    say('setting off this many seconds after it arrives, caught:', out[.5].split(' of ')[0] === out[.5].split(' of ')[1] ? [] : ['a quick player misses one'], JSON.stringify(out)); };

  // Each one arrives off the hole's way, on the board, clear of the boss, and in the picture
  const placed = async (width, height, touch) => { const page = await open(width, height, touch), out = await page.evaluate(() => {
    const bad = [], far = {}, off = {}; let n = 0, odd = 0, ahead = 0; const drift = [];
    for (let seed = 1; seed <= 8; seed++) { const seen = new Map(); go(seed % 2 ? 'rush' : 'clever', true, seed, s => { for (const q of s.remnants) {
      if (!seen.has(q)) { n++; const d = Math.hypot(q.x - s.player.x, q.y - s.player.y); seen.set(q, 1); (far[q.key] = far[q.key] || []).push(Math.round(d)); { const p = s.player, v = Math.hypot(p.vx, p.vy), dx = q.x - p.x, dy = q.y - p.y; if (v > 40 && dx * p.vx + dy * p.vy > 0 && Math.abs(dx * p.vy - dy * p.vx) / v < N.R.ASIDE - 30) ahead++; if (Math.hypot(q.vx, q.vy)) drift.push(Math.round(Math.hypot(q.vx, q.vy))); } if (d < s.player.radius + 60) bad.push(q.key + ' arrived on top of the hole'); if (d < N.R.AWAY[0] - 60 || d > N.R.AWAY[1] + 60) odd++; if (Math.max(Math.abs(q.x), Math.abs(q.y)) > N.T.WORLD_HALF_SIZE - 50) bad.push('off the board'); if (Math.hypot(q.x - s.boss.x, q.y - s.boss.y) < s.boss.radius + 40) bad.push('under the boss'); }
      if (seen.get(q) === 1 && (q.t > .8 || q.state !== 'waiting')) { seen.set(q, 2); const c = N.project(q.x, q.y, 26); (off[q.key] = off[q.key] || []).push(c.x > 20 && innerWidth - c.x > 20 && c.y > 20 && innerHeight - c.y > 20 ? 0 : 1); } } }); }
    return { bad, more: Object.keys(far).map(k => `${k} ${Math.min(...far[k])} to ${Math.max(...far[k])} away, in the picture after 0.8 s ${off[k].filter(x => !x).length} of ${off[k].length}`).join(' | ') + ` | ${odd} of ${n} outside the usual distance, ${ahead} in the hole's way, drifting at ${drift}` }; });
    say(`arrival on ${width} x ${height}:`, out.bad, out.more); };
  await Promise.all([ // four lines of work, for four processor cores
    (async () => { await wins('rush', true, 0); await wins('rush', false, 0); })(), (async () => { await wins('clever', true, 0); await wins('clever', false, 0); })(),
    (async () => { await effects(); await placed(390, 844, true); await late(); })(), (async () => { await placed(1280, 720, false); await placed(360, 640, true); await placed(844, 390, true); })()]);
  await Promise.all(browsers.map(b => b.close())); if (errors.length) { console.log('PROBLEMS', [...new Set(errors)].slice(0, 12)); process.exit(1); } console.log('All good');
})();
