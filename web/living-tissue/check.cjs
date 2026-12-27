// Checks the living tissue level with the rules only (no drawing), stepped at a fixed 1/60 s: the same checks as for the longer reef, and that the boss
// splits, that it takes both halves to win, and that nothing is pushed off the board by the veins.
// Usage: node web/living-tissue/check.cjs [games per player]   (needs playwright, like web/tests/play.cjs)
const { chromium } = require('playwright'), fs = require('fs'), path = require('path'), GAMES = +process.argv[2] || 8;
const swap = (s, a, b) => { if (!s.includes(a)) throw new Error('Hook not found: ' + a.slice(0, 50)); return s.split(a).join(b); };
let html = fs.readFileSync(path.join(__dirname, '..', 'playable', '07-living-tissue.html'), 'utf8');
html = swap(html, '  // Boot\n  resize();', '  window.N = { get s() { return state }, input, update, restartGame, T: TUNING, R: REMNANT, REEF, threadSpot, eatable, ripe, full, take };\n  // Boot\n  resize();');
html = swap(html, 'requestAnimationFrame(loop);\n})();', '})();');
let players = require('../tests/players.cjs');
players = swap(players, 'o.tier <= s.player.tier && !o.guard && !o.covered && !o.shut;', 'N.eatable(s.player, o);');
players = swap(players, '!s.boss.anchorsRemaining && p.tier === 4', '!s.boss.anchorsRemaining && N.ripe(s)');
players = swap(players, '(p.tier < 4 || o.isBossAnchor)', '(!N.ripe(s) || o.isBossAnchor)');
players = swap(players, "(p.tier === 4 || far(p, s.boss) < 330 && i > rest)", "(N.ripe(s) || far(p, s.boss) < 330 && i > rest)"); // the feast first, then the boss
players = swap(players, 'if (o.shy) {', "if (o.wall) return 26 * o.mass / (d / v + 6); if (o.shy) {"); // it knows that something worth having is behind the wall

(async () => {
  const errors = [], browsers = [];
  const open = async () => { const b = await chromium.launch(); browsers.push(b); const page = await b.newPage(); page.on('pageerror', e => errors.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html); await page.evaluate(players); return page; };
  const say = (what, bad, more = '') => { console.log((bad.length ? 'FAIL ' : 'ok   ') + what, more, bad.slice(0, 5).join('; ')); errors.push(...bad); };

  const wins = async (how, takes) => { const page = await open(), all = await page.evaluate(([how, takes, n]) => Array.from({ length: n }, (_, g) => {
    const bad = new Set(), at = {}, ate = new Map(), half = { split: 0, first: 0 };
    const step = N.update; let steer = null; const upd = dt => { if (steer && steer.state === 'waiting') N.input.targetWorld = { x: steer.x, y: steer.y }; step(dt); };
    Object.defineProperty(N, 'update', { value: upd, configurable: true });
    const r = players.play('reef', how, { seed: 3 + g, limit: 420, each: s => {
      const p = s.player; steer = takes ? s.remnants.find(q => q.state === 'waiting') : null;
      for (const o of s.objects) {
        if (!Number.isFinite(o.x + o.y)) bad.add('lost its place: ' + o.kind);
        if (o.state === 'eaten' || ate.has(o)) continue;
        if (o.state !== 'idle' && o.state !== 'riding' && o.state !== 'tumbling') { ate.set(o, p.tier); if (o.shut && (o.chain || o.treat || o.wall || o.mode || o.kind === 'pearl')) bad.add(o.kind + ' went in while it was shut'); if (o.wall && p.tier < 4) bad.add('wall broken before Size 4'); }
        else if ((o.chain || o.mode || o.lamp) && Math.max(Math.abs(o.x), Math.abs(o.y)) > 640) bad.add(o.kind + ' left the board');
      }
      if ((s.boss.state === 'tipping') && !N.full(s)) bad.add('boss went in too early');
      if (s.garden.open && !at.garden) at.garden = Math.round(s.timeElapsed);
      if (s.twin && !half.split) half.split = s.timeElapsed; if (s.split && !s.twin && !half.first) half.first = s.timeElapsed;
      for (const b of [s.boss, s.twin]) if (b && Math.max(Math.abs(b.x), Math.abs(b.y)) > 640) bad.add('boss left the board');
      if (N.ripe(s) && !at.ripe) at.ripe = Math.round(s.timeElapsed);
    } });
    Object.defineProperty(N, 'update', { value: step, configurable: true });
    const s = N.s, n = k => s.objects.filter(o => k(o) && o.state === 'eaten').length; if (!half.split || !half.first || s.twin) bad.add('won without swallowing both halves'); if (r.status !== 'won') bad.add('not won: ' + r.status + ' anchors ' + r.anchorsLeft + ' mass ' + r.mass);
    return { bad: [...bad], sec: r.seconds, halves: [half.first - half.split, s.timeElapsed - half.first].map(t => +t.toFixed(1)), each: r.eachSize, eaten: r.eaten + '/' + r.of, idle: r.longestWithoutFood, pearls: n(o => o.kind === 'pearl'), moles: n(o => o.mode), dives: s.moles.reduce((a, o) => a + o.dives, 0), links: n(o => o.chain), coral: n(o => o.treat && !o.lamp), lamps: n(o => o.lamp), powers: s.remnants.map(q => q.key[0] + (q.taken === undefined ? '-' : '+')).join(' ') };
  }), [how, takes, GAMES]);
    say(`${how}, ${takes ? 'with' : 'without'} power-ups: won, nothing shut went in, the boss last`, all.flatMap(a => a.bad)); for (const a of all) { const { bad, ...rest } = a; console.log('     ', JSON.stringify(rest)); }
  };
  { const page = await open(), bad = await page.evaluate(() => { const s = N.s, out = []; if (s.streams.length !== 2) out.push('veins: ' + s.streams.length);
    for (const st of s.streams) { const n = s.objects.filter(o => o.stream === st).length; if (n < 8) out.push('only ' + n + ' cells in ' + st.key); }
    for (const o of s.objects) if (Math.max(Math.abs(o.x), Math.abs(o.y)) > N.T.WORLD_HALF_SIZE - 20) out.push(o.kind + ' at ' + Math.round(o.x) + ', ' + Math.round(o.y)); return out; }); say('two veins, and everything within reach', bad); }
  const deep = async () => { const page = await open(), all = await page.evaluate(() => [3, 4].map(seed => { const r = players.play('deep', 'clever', { seed, limit: 420 }); return { status: r.status, sec: r.seconds, twin: Boolean(N.s.twin) }; })); // the shared rules still work in the next place
    say('the deep sea still plays through, its boss in one piece', all.filter(r => r.status !== 'won' || r.twin).map(r => JSON.stringify(r)), all.map(r => r.sec + ' s').join(', ')); };
  await Promise.all([deep(), wins('clever', true), wins('clever', false), wins('rush', true)]);
  for (const b of browsers) await b.close();
  console.log(errors.length ? 'FAILED ' + errors.length + ' ' + errors[0] : 'All good'); process.exit(errors.length ? 1 : 0);
})();
