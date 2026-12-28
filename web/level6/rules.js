// Three Pale Spots. Board units, seconds. Angles run clockwise from screen right.
const Level6 = (() => {
  const TAU = 2 * Math.PI;
  const T = {
    HALF: 1476, SPEED: [100, 110, 122, 136], RADIUS: [24, 37, 52, 70],
    ZOOM: [1.18, 1, .85, .72], CLIMB: [0, 25, 87, 192, 265],
    RIDE: .55, RIDE_STAYS: 1, PEARL: 29, BAND: .42,
    SECONDS: { reveal: 8, breath: 3.8, beats: 2.6, swallow: 6.5, specks: 4.5 }
  };
  const clamp = (n, a, b) => Math.max(a, Math.min(n, b));
  const distance = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
  const board = (right, down) => ({ x: (down + right) * Math.SQRT1_2, y: (down - right) * Math.SQRT1_2 });
  const angle = (o, p) => Math.atan2(p.y - o.y, p.x - o.x) + Math.PI / 4;
  const wrap = a => Math.atan2(Math.sin(a), Math.cos(a));
  function at(o, a, r = o.radius) {
    const d = board(Math.cos(a) * r, Math.sin(a) * r);
    return { x: o.x + d.x, y: o.y + d.y };
  }
  function random(seed) {
    let n = seed >>> 0;
    return () => ((n = (Math.imul(n, 1664525) + 1013904223) >>> 0) / 4294967296);
  }
  function ring(x, y, radius, start) {
    const q = { ...board(x, y), radius, start, closed: 0 };
    q.pearl = at(q, start);
    return q;
  }
  // Offsets along the diamond's horizontal and vertical axes. Each side
  // coils back on itself before heading up to the three knots.
  const ARM = [
    [456, 960, 172], [862, 735, 182], [1212, 412, 180], [1390, -24, 196],
    [1180, -440, 189], [725, -320, 190], [480, 80, 190], [371, -535, 189],
    [700, -850, 196], [295, -1084, 201]
  ];
  const FOOD = [
    null, ['sun', 10, 1], ['pair', 21, 3], ['cluster', 27, 7], ['nebula', 39, 14]
  ];
  function food(pos, tier, spin) {
    const [kind, radius, mass] = FOOD[tier];
    return { ...pos, kind, tier, radius, mass, state: 'idle', spin };
  }
  function build(seed = 6) {
    const rng = random(seed), start = board(0, 1740);
    const boss = { ...ring(0, -1550, 286, Math.PI / 2), state: 'anchored', tipProgress: 0 };
    boss.spots = [0, 1, 2].map(i => at(boss, -Math.PI / 2 + i*TAU/3, 192));
    const system = { ...food(board(0, 1550), 1, 0), kind: 'system', radius: 28, mass: 2 };
    const objects = [system], streams = [];
    const first = { ...ring(0, 1110, 192, Math.PI / 2), arm: 0, index: 0 };
    const places = [first];
    for (const arm of [-1, 1]) {
      let prev = first;
      for (const [i, [right, down, r]] of ARM.entries()) {
        const q = ring(right * arm, down + arm * (i % 3 - 1) * 25, r, 0);
        q.start = angle(q, prev) + arm * .27;
        q.pearl = at(q, q.start);
        q.arm = arm;
        q.index = i + 1;
        places.push(q);
        // Short milky lanes with a clear gap before the next island.
        streams.push({ a: at(prev, angle(prev, q), prev.radius * .68), b: q.pearl, arm, index: i });
        prev = q;
      }
      streams.push({ a: at(prev, angle(prev, boss)), b: boss.pearl, arm, index: ARM.length });
    }
    for (const q of places) {
      const tiers = q.index <= 2 ? '111111112' : q.index <= 5 ? '1112222223' :
        q.index <= 8 ? '112233334' : '12233444';
      const rotation = rng() * TAU;
      for (let i = 0; i < tiers.length; i++) {
        const a = rotation + 2.4 * i + (rng() - .5) * .2;
        const r = q.radius * (.66 + rng() * .05) * Math.sqrt(i / (tiers.length - 1));
        objects.push(food(at(q, a, r), +tiers[i], rng() * TAU));
      }
    }
    return {
      level: 'spots', seed, timeElapsed: 0, status: 'playing', phase: 'play', elapsed: 0,
      player: { ...start, vx: 0, vy: 0, mass: 0, tier: 1, radius: T.RADIUS[0], targetRadius: T.RADIUS[0], rimPulse: 0 },
      camera: { ...board(0, 1420), zoom: T.ZOOM[0] }, boss, objects, places, streams,
      input: { targetWorld: null, stick: null }, ride: 0, rideLeft: 0, eatenCount: 0,
      net: null, release: null, pulse: null, trail: []
    };
  }

  function edible(s, o) {
    return o.state === 'idle' && o.tier <= s.player.tier && (s.eatenCount > 0 || o.kind === 'system');
  }
  function ready(s, q) {
    if (q === s.boss) return s.phase === 'lap';
    return s.objects.some(o => edible(s, o) && distance(q, o) < q.radius);
  }
  function aim(s) {
    if (!s.eatenCount) return s.objects[0];
    if (s.net) {
      const { q, arc } = s.net;
      return at(q, q.start + Math.sign(arc || 1) * Math.min(TAU, Math.abs(arc) + .85));
    }
    if (s.phase === 'lap') return s.boss.pearl;
    if (s.phase !== 'play') return null;
    if (s.player.tier === 4) return s.boss;
    let to = null, best = Infinity;
    for (const q of s.places) {
      const d = distance(s.player, q.pearl) + (q.closed ? 600 : 0);
      if (d < best && ready(s, q)) {
        to = q.pearl;
        best = d;
      }
    }
    return to;
  }
  function current(s, dt) {
    const p = s.player, v = Math.hypot(p.vx, p.vy);
    let riding = false;
    if (!s.net && v > 25) for (const { a, b } of s.streams) {
      const x = b.x - a.x, y = b.y - a.y, length = Math.hypot(x, y);
      const f = ((p.x - a.x) * x + (p.y - a.y) * y) / (length * length);
      if (f >= 0 && f < .8 && Math.hypot(p.x - a.x - f * x, p.y - a.y - f * y) < 56 &&
          (p.vx * x + p.vy * y) > v * length * .35) {
        riding = true;
        break;
      }
    }
    s.rideLeft = riding ? T.RIDE_STAYS : Math.max(0, s.rideLeft - dt);
    s.ride += ((s.rideLeft > 0 ? 1 : 0) - s.ride) * (1 - Math.exp(-8 * dt));
  }
  function grow(p, dt) {
    if (p.tier < 4 && p.mass >= T.CLIMB[p.tier]) {
      p.tier++;
      p.rimPulse = 1;
    }
    const i = p.tier - 1;
    p.targetRadius = T.RADIUS[i] + 7 * Math.min(1, (p.mass - T.CLIMB[i]) / (T.CLIMB[i+1] - T.CLIMB[i]));
    p.radius += (p.targetRadius - p.radius) * (1 - Math.exp(-4 * dt));
    p.rimPulse = Math.max(0, p.rimPulse - dt * .65);
  }

  // A waypoint on the lane means follow its arc, even if the chord crosses the centre.
  // A stick supplies the tangent. Neither input needs to trace a perfect circle.
  function steer(s, vx, vy, speed, dt) {
    if (!s.net || !dt) return [vx, vy];
    const { q, arc } = s.net, a = q.start + arc;
    const t = s.input.targetWorld, delta = wrap(t ? angle(q, t) - a : 0);
    let along;
    if (t) {
      if (Math.abs(distance(q, t) - q.radius) > q.radius * T.BAND) return [vx, vy];
      along = delta;
      // On the far half, a tap on the returning pearl always follows the lit direction.
      if (Math.abs(arc) >= Math.PI - .08 && distance(t, q.pearl) < T.PEARL * 2)
        along = Math.sign(arc) * (TAU - Math.abs(arc));
    } else {
      const tangent = board(-Math.sin(a), Math.cos(a));
      const dot = vx * tangent.x + vy * tangent.y;
      if (Math.abs(dot) < Math.hypot(vx, vy) * .29) return [vx, vy];
      along = dot * 1.55 * dt / q.radius;
    }
    const limit = speed * dt / q.radius;
    const to = at(q, a + clamp(along, -limit, limit));
    return [(to.x - s.player.x) / dt, (to.y - s.player.y) / dt];
  }

  function eat(s, o, net) {
    o.state = 'tipping';
    o.tipProgress = 0;
    o.duration = net ? .8 + .42 * (o.spin / TAU) : .42;
    s.player.mass += o.mass;
    s.eatenCount++;
  }
  function netStep(s) {
    const p = s.player;
    if (s.release) {
      const t = s.release.pearl;
      // Even a slip just outside the lane can be retried by turning back.
      const returning = (t.x-p.x)*p.vx + (t.y-p.y)*p.vy > 0;
      if (distance(p,t) > T.PEARL || returning) s.release = null;
    }
    if (!s.net) {
      for (const q of s.phase === 'lap' ? [s.boss] : s.places) {
        if (s.release === q || distance(p, q.pearl) > T.PEARL || !ready(s, q)) continue;
        s.net = { q, arc: 0, off: 0 };
        Object.assign(p, q.pearl, { vx: 0, vy: 0 });
        s.input.targetWorld = null;
        break;
      }
      return;
    }
    const { q, arc } = s.net;
    if (Math.abs(distance(p, q) - q.radius) > 3) {
      s.release = q;
      s.net = null;
      return;
    }
    // Count actual signed travel. Doubling back unwinds the string.
    s.net.arc += wrap(angle(q, p) - q.start - arc);
    // Snap the last few units to the pearl, only after traversing its far side.
    if (Math.abs(s.net.arc) < TAU - .045 || distance(p, q.pearl) > T.PEARL) return;
    Object.assign(p, q.pearl, { vx: 0, vy: 0 });
    s.input.targetWorld = null;
    s.net = null;
    s.release = q;
    q.closed++;
    s.pulse = { q, age: 0 };
    if (q === s.boss) return;
    for (const o of s.objects) {
      if (edible(s, o) && distance(o, q) < q.radius) eat(s, o, true);
    }
  }
  function move(s, dt) {
    const p = s.player, { targetWorld: t, stick } = s.input;
    const speed = T.SPEED[p.tier - 1] * (1 + T.RIDE * s.ride);
    let vx = 0, vy = 0;
    if (t) {
      const d = distance(p, t);
      if (!s.net && d <= 2) s.input.targetWorld = null;
      else {
        const f = Math.min(speed / Math.max(d, 32), 1 / dt);
        vx = (t.x - p.x) * f;
        vy = (t.y - p.y) * f;
      }
    } else if (stick) {
      vx = speed * stick.x;
      vy = speed * stick.y;
    }
    if (s.net) {
      // Let a thumb pivot after touching a pearl or rounding a bend.
      if (stick && !t) {
        const a = s.net.q.start + s.net.arc, tangent = board(-Math.sin(a), Math.cos(a));
        const dot = vx * tangent.x + vy * tangent.y;
        s.net.off = Math.abs(dot) < .29 * Math.hypot(vx,vy) ? s.net.off + dt : 0;
        if (s.net.off > 0 && s.net.off < .42) vx = vy = 0;
      }
      [p.vx, p.vy] = steer(s, vx, vy, speed, dt);
    } else {
      const ease = 1 - Math.exp(-11 * dt);
      p.vx += (vx - p.vx) * ease;
      p.vy += (vy - p.vy) * ease;
    }
    p.x = clamp(p.x + p.vx * dt, -T.HALF, T.HALF);
    p.y = clamp(p.y + p.vy * dt, -T.HALF, T.HALF);
    netStep(s);
  }
  function enter(s, phase) {
    s.phase = phase;
    s.elapsed = 0;
    s.input.targetWorld = s.input.stick = null;
    s.player.vx = s.player.vy = 0;
    s.ride = s.rideLeft = 0;
    s.release = null;
    s.trail.length = 0;
  }
  function ending(s, dt) {
    const p = s.player, b = s.boss, c = s.camera;
    if (s.phase === 'lap') {
      move(s, dt);
      if (b.closed) {
        b.state = 'tipping';
        enter(s, 'swallow');
        return;
      }
      // If the hole wanders, keep the way back to the pearl in sight.
      const ease = 1 - Math.exp(-4 * dt);
      const follow = clamp((distance(b, p) - 470) / 600, 0, 1);
      c.x += (b.x + (p.x - b.x) * follow - c.x) * ease;
      c.y += (b.y + (p.y - b.y) * follow - c.y) * ease;
      return;
    }
    const f = Math.min(1, s.elapsed / T.SECONDS[s.phase]);
    if (s.phase === 'reveal') {
      const k = f*f*(3-2*f);
      const rest = at(b, b.start, 644);
      p.x = s.arrival.x + (rest.x - s.arrival.x) * k;
      p.y = s.arrival.y + (rest.y - s.arrival.y) * k;
      const pan = Math.sin(Math.PI * k);
      c.x = (s.arrival.camera.x * (1-k) + b.x*k) * (1-pan);
      c.y = (s.arrival.camera.y * (1-k) + b.y*k) * (1-pan);
      if (f === 1) enter(s, 'breath');
    } else if (s.phase === 'breath' && f === 1) enter(s, 'beats');
    else if (s.phase === 'beats' && f === 1) {
      b.state = 'vulnerable';
      enter(s, 'lap');
    } else if (s.phase === 'swallow') {
      b.tipProgress = f;
      if (f === 1) {
        b.state = 'eaten';
        enter(s, 'specks');
      }
    } else if (s.phase === 'specks' && f === 1) {
      enter(s, 'done');
      s.status = 'won';
    }
  }
  function step(s, dt) {
    if (dt <= 0) return;
    s.timeElapsed += dt;
    s.elapsed += dt;
    const p = s.player, c = s.camera;
    if (s.pulse && (s.pulse.age += dt) > 1.35) s.pulse = null;
    if (s.phase !== 'play') {
      ending(s, dt);
      return;
    }
    current(s, dt);
    move(s, dt);
    for (const o of s.objects) {
      if (!s.net && edible(s, o) && distance(p, o) < p.radius + o.radius * .65) eat(s, o, false);
      if (o.state === 'tipping' && (o.tipProgress += dt / o.duration) >= 1) o.state = 'eaten';
    }
    grow(p, dt);
    if (p.tier === 4 && !s.net && distance(p, s.boss) < 445) {
      s.arrival = { x: p.x, y: p.y, camera: { ...c } };
      enter(s, 'reveal');
      return;
    }
    s.trail.push({ x: p.x, y: p.y, time: s.timeElapsed });
    while (s.trail[0].time < s.timeElapsed - .85) s.trail.shift();
    const ease = 1 - Math.exp(-4.8 * dt);
    const focus = s.net?.q || s.pulse?.q || p;
    const look = !s.eatenCount ? clamp((p.x + p.y) * .5 - 900, 0, 320 * Math.SQRT1_2) : 0;
    c.x += (focus.x - look - c.x) * ease;
    c.y += (focus.y - look - c.y) * ease;
    c.zoom += (T.ZOOM[p.tier - 1] - c.zoom) * (1 - Math.exp(-2.2 * dt));
  }
  return { build, step, steer, aim, T, at, board, random, distance, ready, edible };
})();
if (typeof module !== 'undefined') module.exports = Level6;
