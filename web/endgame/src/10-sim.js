// THE PHYSICS. Finished and tested (tests/sim.cjs): do not restyle it. It moves the bodies and the torn gas and feeds the hole; it draws nothing.
// The pull is the standard stand-in for a real black hole's (Paczynski-Wiita): a = mu / (r - mu)^2. That alone makes a stream
// that comes back meet itself. All distances below are in hole radii, so an encounter looks the same at every size.
(() => {
  'use strict';
  const EG = window.EG, N = 14000, PACE = 12; // particles in the pool; physics time per second (times mu)
  const KIND = EG.KIND = { // r: radius; tear: comes apart when it passes closer than this; food: mass; n: gas particles; tint: which gas colour (0 gold, 1 red, 2 blue, 3 teal, 4 rock)
    yellow: { r: .62, tear: 4.6, food: 10, n: 3000, tint: 0 }, red: { r: 1.35, tear: 7, food: 18, n: 3600, tint: 1 }, blue: { r: .42, tear: 3.5, food: 26, n: 3000, tint: 2 },
    ocean: { r: .30, tear: 4.4, food: 3, n: 900, tint: 3 }, comet: { r: .20, tear: 5, food: 1.5, n: 600, tint: 3 }, giant: { r: .42, tear: 5.2, food: 5, n: 1500, tint: 4 }, rock: { r: .32, tear: 4.4, food: 4, n: 900, tint: 4 }, ringworld: { r: .62, tear: 5.4, food: 14, n: 3000, tint: 0 },
    rival: { r: 2.2, tear: 7, food: 40, n: 5000, tint: 3 } // the other galaxy's own black hole: tugged like anything else, drawn by finale
  };
  const f = () => new Float32Array(N), G = { N, x: f(), y: f(), z: f(), vx: f(), vy: f(), vz: f(), heat: f(), age: f(), seed: f(), food: f(), tint: new Uint8Array(N), kind: new Uint8Array(N), turns: new Uint8Array(N), drift: f(), live: 0 };
  // gas kind: 0 unused, 1 falling freely, 2 in the disc, 3 sprayed out where the stream hits itself
  let rnd, free = 0, nextId = 1, S, glow = 0;
  EG.GOOD_NEAR = 2.15; // passing closer than this is a plunge: swallowed whole, with little to show for it
  // Closest approach, in hole radii, if nobody touches the body again (0 = straight in, its present distance if it is going round in a circle)
  EG.closest = b => {
    const m = S.mu, x = b.x / m, z = b.z / m, r = Math.hypot(x, z), L = x * b.vz - z * b.vx, E = (b.vx * b.vx + b.vz * b.vz) / 2 - 1 / (r - 1), left = q => 2 * (E + 1 / (q - 1)) - L * L / (q * q);
    let hi = r * .9999; if (left(hi) <= 0) return r; let q = hi; const d = (r - 1.2) / 160; while (q > 1.2 && left(q) > 0) q -= d; if (q <= 1.2) return 0;
    let lo = q; hi = q + d; for (let i = 0; i < 18; i++) { const c = (lo + hi) / 2; if (left(c) > 0) hi = c; else lo = c; } return hi;
  };
  // A body on a circular orbit at `at` hole radii and angle a. Fields others read: kind, x, z, r (world radius), dir (its heading), stretch 0..1, state, near (closest approach)
  EG.addBody = (kind, at, a, extra) => {
    const K = KIND[kind], m = S.mu, v = Math.sqrt(at) / (at - 1), b = { id: nextId++, kind, K, x: Math.cos(a) * at * m, z: Math.sin(a) * at * m, vx: -Math.sin(a) * v, vz: Math.cos(a) * v, r: K.r * m, size: 1, state: 'orbit', stretch: 0, spin: rnd() * 6, near: at, ...extra };
    S.bodies.push(b); return b;
  };
  // b loses pace while tugged: that is all the player's pull does, and why a longer hold ends in a closer pass
  EG.tug = (b, dt, k = .30) => { const f = Math.exp(-k * dt); b.vx *= f; b.vz *= f; };
  const tear = b => {
    const m = S.mu, K = b.K, r = Math.hypot(b.x, b.z), nx = b.x / r, nz = b.z / r, v2 = b.vx * b.vx + b.vz * b.vz, n = K.n; b.state = 'torn'; b.stretch = 1;
    for (let k = 0; k < n; k++) {
      let i = free, t = 0; while (G.kind[i] && t++ < N) i = (i + 1) % N; if (G.kind[i]) break; free = (i + 1) % N;
      let p, q, h; do { p = rnd() * 2 - 1; q = rnd() * 2 - 1; h = rnd() * 2 - 1; } while (p * p + q * q + h * h > 1);
      const lump = .5 + .5 * Math.sin(p * 9 + b.id), k2 = 1 + (p * .85 - .34) * .046 / v2, w = K.r * m * .8; // the near side is bound tighter than the far side: that alone draws the star out into a stream
      G.x[i] = b.x + nx * p * w - nz * q * w; G.z[i] = b.z + nz * p * w + nx * q * w; G.y[i] = h * w * .8; G.vx[i] = b.vx * k2 + (rnd() - .5) * .012 * lump; G.vz[i] = b.vz * k2 + (rnd() - .5) * .012 * lump; G.vy[i] = h * .006;
      G.heat[i] = .55 + .3 * lump; G.age[i] = 0; G.seed[i] = rnd(); G.food[i] = K.food / n; G.tint[i] = K.tint; G.kind[i] = 1; G.turns[i] = 0; G.drift[i] = .010 + .030 * rnd() * rnd();
    }
    EG.emit('tear', { b });
  };
  const eat = food => { S.fed += food; glow += food; };
  EG.part('sim', {
    init(s) { S = s; S.gas = G; rnd = EG.rng(S.seed); },
    step(S, dt) {
      const m = S.mu, T = dt * PACE, sub = 6, h = T / sub;
      for (const b of S.bodies) {
        if (b.state === 'gone' || b.state === 'torn' || b.still) continue;
        for (let k = 0; k < sub; k++) {
          const r = Math.hypot(b.x, b.z) / m, a = 1 / (r * (r - 1) * (r - 1)) / m; b.vx -= b.x * a * h; b.vz -= b.z * a * h; b.x += b.vx * h * m; b.z += b.vz * h * m;
          const q = Math.hypot(b.x, b.z) / m, out = b.x * b.vx + b.z * b.vz; b.at = q;
          if (q < 1.5) { b.state = 'gone'; eat(b.K.food * .35); EG.emit('gulp', { b }); break; }
          if (q < b.K.tear && out > 0 && q < b.K.tear * .995) { tear(b); break; } // it has just turned round its closest point
        }
        if (b.state === 'orbit') { b.r += (b.K.r * m * b.size - b.r) * Math.min(1, dt * 2); b.near = EG.closest(b); b.stretch = b.near < b.K.tear ? EG.soft(b.K.tear * 2.1, b.K.tear * .9, b.at) : 0; b.dir = Math.atan2(b.vz, b.vx); if (b.at > 60) { b.state = 'gone'; EG.emit('escape', { b }); } }
      }
      for (let i = S.bodies.length; i--;) if (S.bodies[i].state === 'gone' || S.bodies[i].state === 'torn' && (S.bodies[i].torn = (S.bodies[i].torn || 0) + dt) > 1.5) S.bodies.splice(i, 1);
      let live = 0, ring = 0, hits = 0, hx = 0, hz = 0; const steps = 3, g = T / steps;
      for (let i = 0; i < N; i++) {
        const kind = G.kind[i]; if (!kind) continue; live++; G.age[i] += dt;
        let x = G.x[i] / m, y = G.y[i] / m, z = G.z[i] / m, vx = G.vx[i], vy = G.vy[i], vz = G.vz[i], r = 0;
        for (let k = 0; k < steps; k++) {
          r = Math.hypot(x, z); if (r < 1.12) break;
          const was = x * vx + z * vz;
          if (kind === 3) { const d = 1 - .010 * g; vx *= d; vz *= d; vy *= d; }
          else { const a = 1 / (r * (r - 1) * (r - 1)); vx -= x * a * g; vz -= z * a * g; vy -= y * a * g * .8; }
          if (kind === 2) { if (!k) ring += G.food[i]; // friction in the disc: round it goes, and slowly inward
            const c = Math.sqrt(r) / (r - 1), w = Math.min(1, .05 * g), drift = G.drift[i] * (r < 3 ? 2.2 : 1), wob = .10 * Math.sin(G.seed[i] * 40 + G.age[i] * 1.3);
            vx += (-z / r * c - x / r * drift - vx) * w; vz += (x / r * c - z / r * drift - vz) * w; vy += (-y * .12 + wob * .02 - vy) * w; x -= x / r * drift * g; z -= z / r * drift * g;
          }
          x += vx * g; y += vy * g; z += vz * g;
          if (kind === 1 && was < 0 && x * vx + z * vz >= 0) G.turns[i]++; // turned round its closest point again
        }
        if (r < 1.12) { G.kind[i] = 0; eat(G.food[i]); continue; }
        if (kind === 1 && G.turns[i] && G.age[i] > .3) { // back from its first trip out, the stream runs into itself
          if (r > 3.1 && r < 9) {
            G.turns[i] = 0; hits++; hx += x * m; hz += z * m;
            if (G.seed[i] < .30) { G.kind[i] = 3; G.age[i] = 0; const a = Math.atan2(z, x) + (rnd() - .5) * 1.5, v = .08 + .42 * rnd() * rnd(); vx = Math.cos(a) * v; vz = Math.sin(a) * v; vy = (rnd() - .35) * .16; G.heat[i] = .75; }
            else { G.kind[i] = 2; G.heat[i] = 1; }
          }
        }
        if (kind === 3 && G.age[i] > 5.5 || kind === 1 && r > 46) { G.kind[i] = 0; if (kind === 3) eat(G.food[i] * .5); continue; }
        const want = kind === 2 ? EG.clamp(1.25 - (r - 1.2) * .16) : kind === 3 ? .15 : EG.clamp(.35 + 1.2 / r); G.heat[i] += (want - G.heat[i]) * dt * (kind === 3 ? .8 : 1.4);
        G.x[i] = x * m; G.y[i] = y * m; G.z[i] = z * m; G.vx[i] = vx; G.vy[i] = vy; G.vz[i] = vz;
      }
      G.live = live; if (hits > 3) EG.emit('shock', { x: hx / hits, z: hz / hits, n: hits });
      glow *= Math.exp(-dt * .35); S.heat += (EG.clamp(glow / 3 + ring * .12) - S.heat) * dt * .8; // fed by what falls in and by how much is on its way in
      const want = EG.grown ? EG.grown(S) : 1; if (Math.abs(want - S.mu) > 1e-4) { const n = S.mu + (want - S.mu) * dt * .7, k = n / S.mu; S.mu = n; // everything near keeps its place in hole radii, so growing never breaks an orbit
        for (const b of S.bodies) { b.x *= k; b.z *= k; } for (let i = 0; i < N; i++) if (G.kind[i]) { G.x[i] *= k; G.y[i] *= k; G.z[i] *= k; } }
    }
  });
})();
