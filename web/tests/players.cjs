// The scripted players that play.cjs and challenge.cjs use. This text runs inside the page, next to window.N.
// rush:   heads straight for the nearest food that fits, at full speed, and never looks at how the food behaves.
// clever: goes where most food can be had soonest, comes slowly at whatever would bolt, and uses what each boss gives away.
module.exports = `
window.players = (() => {
  const V = s => N.T.BASE_MOVE_SPEED + (s.player.tier - 1) * N.T.SPEED_PER_TIER_BONUS, far = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
  const fits = (s, o) => o.state === 'idle' && !o.isBile && o.tier <= s.player.tier && !o.guard && !o.covered && !o.shut;
  const go = (x, y) => { N.input.targetWorld = { x, y }; };
  // toward a spot at a chosen pace: a target close ahead of the hole makes it ease off, as short clicks do
  const creep = (s, x, y, pace) => { const p = s.player, d = Math.hypot(x - p.x, y - p.y) || 1, ahead = Math.min(d, N.T.ARRIVE_SLOW_RADIUS * pace / V(s)); go(p.x + (x - p.x) / d * ahead, p.y + (y - p.y) / d * ahead); };

  function rush() {
    let aim = null;
    return (s, i) => {
      const p = s.player;
      if (i % 10 === 0 || !aim || aim.state !== 'idle') {
        const cost = o => far(o, p) / o.tier; let best = aim && fits(s, aim) ? aim : null, least = best ? cost(best) * .7 : 1e9; // it stays with one until another is plainly nearer
        for (const o of s.objects) if (o !== aim && fits(s, o) && cost(o) < least) { least = cost(o); best = o; }
        if (!best || (!s.boss.anchorsRemaining && p.tier === 4)) best = s.boss;
        aim = best;
      }
      go(aim.x, aim.y);
    };
  }

  function clever() {
    let aim = null, till = 0;
    const value = (s, o) => {
      const p = s.player, v = V(s), d = Math.max(0, far(o, p) - p.radius);
      if (o.school) { const n = o.school.fish.length, k = d < 130 ? d / 120 : (d - 130) / v + 130 / 120; return n * .75 * o.mass / (k + .8); }
      if (o.shy) { const k = d < 210 ? d / 128 : (d - 210) / v + 210 / 128; return o.mass / (k + .15); }
      let near = o.mass; for (const q of s.objects) if (q !== o && fits(s, q) && !q.school && !q.shy && Math.abs(q.x - o.x) < 90 && Math.abs(q.y - o.y) < 90) near += q.mass * .45;
      return near / (d / v + .25);
    };
    return (s, i) => {
      const p = s.player, alive = aim && (aim === s.boss || fits(s, aim));
      if (!alive || i >= till) {
        let best = null, most = 0; for (const o of s.objects) if (fits(s, o) && (p.tier < 4 || o.isBossAnchor)) { const w = value(s, o) * (o === aim ? 1.35 : 1) * (o.isBossAnchor ? 1.5 : 1); if (w > most) { most = w; best = o; } }
        if (!best || (!s.boss.anchorsRemaining && p.tier === 4)) best = s.boss; aim = best; till = i + 20;
      }
      if (aim.school) { // slowly, through the middle of what is left of it
        const f = aim.school.fish.filter(o => o.state === 'idle'), near = Math.min(...f.map(o => far(o, p))) - p.radius;
                const c = aim.school, ahead = Math.cos(Math.atan2(p.y - c.y, p.x - c.x) - c.heading);
        if (near < 170 && ahead < .8) creep(s, aim.x, aim.y, .68 * V(s)); else go(aim.x, aim.y); // or at full speed, right from ahead
      } else if (aim.shy && far(aim, p) - p.radius - aim.radius < 220 && aim.shy.mode === 'graze') creep(s, aim.x, aim.y, .66 * V(s));
      else go(aim.x, aim.y);
    };
  }

  // Plays one level. opt: seed for a different start (another spot, a pause first, prey further round its beat, a less steady hand)
  function play(level, how, opt = {}) {
    N.restartGame(false, level); const s = N.s, p = s.player, player = players[how](), sizes = {}, at = {}; let r = opt.seed ? opt.seed * 7919 : 0;
    const rnd = () => (r = (r * 16807) % 2147483647) / 2147483647;
    if (opt.seed) { for (let i = 0; i < 5; i++) rnd(); const a = rnd() * 6.283, d = rnd() * 130; p.x += Math.cos(a) * d; p.y += Math.sin(a) * d; for (let i = Math.floor(rnd() * 900); i > 0; i--) N.update(1 / 60); }
    const t0 = s.timeElapsed; let last = t0, was = 0, idle = 0, trip = 0;
    for (let i = 0; i < 60 * (opt.limit || 400) && s.status === 'playing'; i++) {
      sizes[p.tier] ??= +(s.timeElapsed - t0).toFixed(1); player(s, i);
      if (opt.seed && i % 15 === 0) { trip = (rnd() - .5) * .25; } if (trip && N.input.targetWorld) { const t = N.input.targetWorld, dx = t.x - p.x, dy = t.y - p.y; N.input.targetWorld = { x: p.x + dx - dy * trip, y: p.y + dy + dx * trip }; }
      N.update(1 / 60); if (opt.each) opt.each(s, i); if (s.eatenCount !== was) { was = s.eatenCount; last = s.timeElapsed; } idle = Math.max(idle, s.timeElapsed - last);
    }
    const end = +(s.timeElapsed - t0).toFixed(1), marks = [sizes[1], sizes[2], sizes[3], sizes[4], end], each = {}; for (let k = 1; k <= 4; k++) if (marks[k - 1] !== undefined) each[k] = +((marks[k] ?? end) - marks[k - 1]).toFixed(1);
    return { level, how, status: s.status, seconds: end, eachSize: each, eaten: s.eatenCount, of: s.totalEdible, longestWithoutFood: +idle.toFixed(1), anchorsLeft: s.boss.anchorsRemaining, mass: Math.round(p.mass) };
  }
  return { rush, clever, play, fits, creep, go, far, V };
})();`;
