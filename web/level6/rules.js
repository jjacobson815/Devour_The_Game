// Three Pale Spots. Board units, seconds. Angles run clockwise from screen right.
const Level6 = (() => {
  const TAU = 2 * Math.PI;
  const T = {
    HALF: 1476, SPEED: [100, 110, 122, 136], RADIUS: [24, 37, 52, 70],
    ZOOM: [1.18, 1, .85, .72], CLIMB: [0, 22, 82, 196, 280],
    RIDE: .55, RIDE_STAYS: 1, PEARL: 29, BAND: .42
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
  function build(seed = 6) {
    const rng = random(seed);
    const start = board(0, 370), boss = ring(0, -940, 250, 1.6);
    const places = [ring(0, 80, 185, Math.PI / 2), ring(0, -350, 190, Math.PI / 2)];
    const objects = [];
    for (const q of places) {
      for (let i = 0; i < 9; i++) {
        const tier = i === 8 ? 2 : 1;
        objects.push({ ...at(q, i * 2.4, Math.sqrt(i) * 43), tier, radius: tier * 10,
          kind: tier === 2 ? 'pair' : 'sun', mass: tier, spin: rng() * TAU, state: 'idle' });
      }
    }
    return {
      level: 'spots', seed, timeElapsed: 0, status: 'playing', phase: 'play', elapsed: 0,
      player: { ...start, vx: 0, vy: 0, mass: 0, tier: 1, radius: T.RADIUS[0], targetRadius: T.RADIUS[0], rimPulse: 0 },
      camera: { ...start, zoom: T.ZOOM[0] }, boss, objects, places, streams: [],
      input: { targetWorld: null, stick: null }, ride: 0, rideLeft: 0, eatenCount: 0,
      net: null, release: null, pulse: null, trail: []
    };
  }

  function ready(s, q) {
    return s.objects.some(o => o.state === 'idle' && o.tier <= s.player.tier && distance(q, o) < q.radius);
  }
  function aim(s) {
    if (s.net) {
      const { q, arc } = s.net;
      return at(q, q.start + Math.sign(arc || 1) * Math.min(TAU, Math.abs(arc) + .85));
    }
    return s.places.filter(q => ready(s, q)).sort((a, b) =>
      distance(s.player, a.pearl) - distance(s.player, b.pearl))[0]?.pearl || null;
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
    if (s.release && distance(p, s.release.pearl) > T.PEARL * 1.6) s.release = null;
    if (!s.net) {
      for (const q of s.places) {
        if (s.release === q || distance(p, q.pearl) > T.PEARL || !ready(s, q)) continue;
        s.net = { q, arc: 0 };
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
    if (Math.abs(s.net.arc) < TAU - .045 || distance(p, q.pearl) > T.PEARL) return;
    Object.assign(p, q.pearl, { vx: 0, vy: 0 });
    s.input.targetWorld = null;
    s.net = null;
    s.release = q;
    q.closed++;
    s.pulse = { q, age: 0 };
    for (const o of s.objects) {
      if (o.state === 'idle' && o.tier <= p.tier && distance(o, q) < q.radius) eat(s, o, true);
    }
  }
  function move(s, dt) {
    const p = s.player, { targetWorld: t, stick } = s.input;
    const speed = T.SPEED[p.tier - 1] * (1 + T.RIDE * s.ride);
    let vx = 0, vy = 0;
    if (t) {
      const d = distance(p, t);
      if (d <= 2) s.input.targetWorld = null;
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
  function step(s, dt) {
    if (dt <= 0) return;
    s.timeElapsed += dt;
    s.elapsed += dt;
    const p = s.player, c = s.camera;
    if (s.pulse && (s.pulse.age += dt) > 1.35) s.pulse = null;
    move(s, dt);
    for (const o of s.objects) {
      if (o.state === 'idle' && o.tier <= p.tier && distance(p, o) < p.radius + o.radius * .65) eat(s, o, false);
      if (o.state === 'tipping' && (o.tipProgress += dt / o.duration) >= 1) o.state = 'eaten';
    }
    const ease = 1 - Math.exp(-4.8 * dt);
    c.x += (p.x - c.x) * ease;
    c.y += (p.y - c.y) * ease;
  }
  return { build, step, steer, aim, T, at, board, random, distance, ready };
})();
if (typeof module !== 'undefined') module.exports = Level6;
