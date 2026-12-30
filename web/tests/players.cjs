// The scripted players that play.cjs and challenge.cjs use. This text runs inside the page, next to window.N.
// rush:   heads straight for the nearest food that fits, at full speed, and never looks at how the food behaves.
// clever: goes where most food can be had soonest, comes slowly at whatever would bolt, and uses what each boss gives away.
module.exports = `
window.players = (() => {
  const V = s => N.T.BASE_MOVE_SPEED + (s.player.tier - 1) * N.T.SPEED_PER_TIER_BONUS, far = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
  const fits = (s, o) => o.state === 'idle' && !o.isBile && o.tier <= s.player.tier && !o.guard && !o.covered && !o.shut;
  // The last size: a boss that fits only once the bar is full (The Host) waits until then. Whoever can break the cyst knows it is worth it.
  const ripe = s => s.player.tier === s.steps.length - 1 && (!s.garden || s.player.mass >= s.steps[4]);
  const easy = () => N.T.ALARM_PACE[0] - .03; // the quickest approach that alarms nobody, as a share of full speed
  const go = (x, y) => { N.input.targetWorld = { x, y }; };
  // toward a spot at a chosen pace: a target close ahead of the hole makes it ease off, as short clicks do
  const creep = (s, x, y, pace) => { const p = s.player, d = Math.hypot(x - p.x, y - p.y) || 1, ahead = Math.min(d, N.T.ARRIVE_SLOW_RADIUS * pace / V(s)); go(p.x + (x - p.x) / d * ahead, p.y + (y - p.y) / d * ahead); };

  // A shut anchor of the Siphonophore: get onto its thread far enough from the anchor, then stay on it. True while there is one to work on.
  const way = new Map(), along = (s, th) => {
    const p = s.player, b = s.boss, len = Math.hypot(th.o.x - b.x, th.o.y - b.y), most = 1 - Math.min(N.T.THREAD_FOLLOW, .6 * len) / len - .03;
    if (th.on) { // toward the anchor; if that is reached before it has opened, back the way it came for as long as it takes
      if (th.at > .95) way.set(th, -1); else if (th.at < .15 || !way.has(th)) way.set(th, 1);
      const q = N.threadSpot(s, th, Math.max(.1, Math.min(1, th.at + way.get(th) * 60 / len))); return go(q.x, q.y);
    }
    way.delete(th);
    let best = null, d = 1e9; for (let t = .15; t <= Math.max(.2, most); t += .05) { const q = N.threadSpot(s, th, t), e = far(q, p); if (e < d) { d = e; best = q; } }
    go(best.x, best.y);
  };
  const threads = s => (s.threads || []).filter(t => t.o.state === 'idle' && t.o.tier <= s.player.tier);
  const joinAt = (s, th) => { let d = 1e9; for (let t = .15; t < .65; t += .1) d = Math.min(d, far(N.threadSpot(s, th, t), s.player)); return d; };
  // Covered anchors of the first boss: go round to the far side of it, so that its company follows, and come back through the middle
  const lure = s => { const b = s.boss, c = s.objects.filter(o => o.covered && o.state === 'idle' && o.tier <= s.player.tier); if (!c.length) return false;
    const a = Math.atan2(c.reduce((m, o) => m + o.y - b.y, 0), c.reduce((m, o) => m + o.x - b.x, 0)) + Math.PI; go(b.x + Math.cos(a) * 185, b.y + Math.sin(a) * 185); return true; };

  function rush() {
    let aim = null, work = null;
    return (s, i) => {
      const p = s.player;
      if (i % 10 === 0 || !aim || aim.state !== 'idle') {
        const cost = o => far(o, p) / o.tier; let best = aim && fits(s, aim) ? aim : null, least = best ? cost(best) * .7 : 1e9; // it stays with one until another is plainly nearer
        for (const o of s.objects) if (o !== aim && fits(s, o) && cost(o) < least) { least = cost(o); best = o; }
        if (!best || (!s.boss.anchorsRemaining && ripe(s))) best = s.boss;
        aim = best;
        if (!work || work.o.state !== 'idle') { work = null; for (const th of threads(s)) if (joinAt(s, th) / th.o.tier < least) { least = joinAt(s, th) / th.o.tier; work = th; } }
      }
      if (work && work.o.state === 'idle' && work.o.shut) return along(s, work);
      if (work && work.o.state === 'idle') return go(work.o.x, work.o.y);
      if (aim === s.boss && s.boss.anchorsRemaining && lure(s)) return;
      go(aim.x, aim.y);
    };
  }

  function clever() {
    let aim = null, till = 0, work = null, task = null, since = 0, rest = 0;
    const value = (s, o) => {
      const p = s.player, v = V(s), d = Math.max(0, far(o, p) - p.radius);
      if (o.school) { const n = o.school.fish.length, k = d < 130 ? d / (easy() * v) : (d - 130) / v + 130 / (easy() * v); return n * .75 * o.mass / (k + .8); }
      if (o.wall) return 26 * o.mass / (d / v + 6);
      if (o.shy) { const m = o.shy.mode, k = m === 'rest' ? d / v : m !== 'graze' ? d / v + 2.5 : d < 195 ? d / (easy() * v) : (d - 195) / v + 195 / (easy() * v); let herd = o.mass; for (const q of s.objects) if (q !== o && q.shy && fits(s, q) && far(q, o) < 150) herd += q.mass * .6; return herd / (k + .15 + .5 * (herd / o.mass - 1)); }
      let near = o.mass; for (const q of s.objects) if (q !== o && fits(s, q) && !q.school && !q.shy && Math.abs(q.x - o.x) < 90 && Math.abs(q.y - o.y) < 90) near += q.mass * .45;
      return near / (d / v + .25);
    };
    return (s, i) => {
      const p = s.player;
      if (work && work.o.state !== 'idle') work = null;
      if (!work) { let d = p.tier === s.steps.length - 1 ? 1e9 : 230; for (const th of threads(s)) { const e = joinAt(s, th); if (e < d) { d = e; work = th; } } } // a thread close by, or, once grown, the nearest
      if (work) return work.o.shut ? along(s, work) : go(work.o.x, work.o.y);
      if (!s.threads && s.boss.anchorsRemaining && !task && (ripe(s) || far(p, s.boss) < 330 && i > rest)) { const l = s.objects.filter(o => o.isBossAnchor && o.state === 'idle' && o.tier <= p.tier).sort((a, b) => far(a, p) - far(b, p)); task = l.find(o => !o.covered) || l[0]; since = i; }
      if (task && (task.state !== 'idle' || i - since > 600 && p.tier < s.steps.length - 1)) { if (task.state === 'idle') rest = i + 900; task = null; }
      if (task) { if (!task.covered || !lure(s)) go(task.x, task.y); return; } // one anchor at a time, and it sees that through
      const alive = aim && (aim === s.boss || fits(s, aim));
      if (!alive || i >= till) {
        let best = null, most = 0; for (const o of s.objects) if (fits(s, o) && (!ripe(s) || o.isBossAnchor)) { const w = value(s, o) * (o === aim ? 1.35 : 1) * (o.isBossAnchor ? 1.5 : 1); if (w > most) { most = w; best = o; } }
        if (!best || (!s.boss.anchorsRemaining && ripe(s))) best = s.boss; aim = best; till = i + 20;
      }
      if (aim.school) { // slowly, through the middle of what is left of it
        const f = aim.school.fish.filter(o => o.state === 'idle'), near = Math.min(...f.map(o => far(o, p))) - p.radius;
                const c = aim.school, ahead = Math.cos(Math.atan2(p.y - c.y, p.x - c.x) - c.heading);
        if (near < 170 && ahead < .8) creep(s, aim.x, aim.y, easy() * V(s)); else go(aim.x, aim.y); // or at full speed, right from ahead
      } else if (aim.shy && far(aim, p) - p.radius - aim.radius < 205 && aim.shy.mode === 'graze') creep(s, aim.x, aim.y, easy() * V(s));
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
