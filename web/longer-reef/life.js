  // =========================================================================
  // THE LONGER REEF TEST (think tank decision D-05, point 3). Each size has something of its own to do:
  //   Size 1: pearl pods open one after the other. Size 2: burrowers dig in, and the floor glows where they come up.
  //   Size 3: an armoured centipede is eaten from its tail. Size 4: a walled garden, and what floats out of it, before the boss.
  // Nothing here moves the hole or changes how it steers.
  // =========================================================================
  const REEF = {
    CLIMB: [0, 145, 500, 980, 1570], // Growth needed for each size. The last one is a full bar at Size 4, and only then does the boss fit
    PODS: 2, POD_APART: 78,          // Groups of three, and how far each pod is from the middle of its group
    POD_BEAT: 1.7, POD_OPEN: 2.1,    // Seconds from one pod's opening to the next one's, and how long each stays open: the next opens just before
    POD_EASE: 0.28,
    PEARL_MASS: 12,
    MOLES: 8, MOLE_MASS: 20,
    MOLE_NOTICE: 105,                // From the hole's rim
    MOLE_DIVE: 0.35, MOLE_UNDER: 1.15, MOLE_RISE: 0.3, // Seconds. The way it takes under the floor is about as long as the hole needs for it
    MOLE_FAR: [170, 230],
    MOLE_DAZED: [1.3, 2.2, 3.2],     // How long it stays up before it can dig in again: longer every time
    LINKS: 15, LINK_APART: 36, LINK_MASS: 16, HEAD_MASS: 40,
    CHAIN_PACE: 78, CHAIN_HASTE: 8,  // World units/sec, and as much more for each piece it has lost
    CHAIN_SPURT: 45, CHAIN_SPURT_SEC: 1.2, // After a bite it is this much faster for so long...
    PLATE_SEC: 0.75,                 // ...and the next piece sheds its armour
    GARDEN: { x: 440, y: 440, r: 128 },
    WALLS: 9, WALL_MASS: 14, WALL_HOLDS: 3, // The dome bursts once this many pieces of its wall are gone
    CORALS: 13, CORAL_MASS: 9,
    LAMPS: 24, LAMP_MASS: 20, LAMP_PACE: 60, // The lanterns fly out and come down in threes all the way round the reef, where they drift on
    LAMP_FLY: 2.6, LAMP_HIGH: 190             // Seconds in the air, out of reach, and how high
  };
  const full = s => !s.garden || s.player.mass >= s.steps[4];
  const ripe = s => s.player.tier >= 4 && full(s); // big enough for the boss

  function enrich(s) {
    const rng = s.dice = createRng(20261227), T = TUNING, G = s.garden, p = s.player, list = s.objects;
    const add = (kind, x, y, tier, mass, radius, height, color, highlight, more) => { const o = {
      isBile: false, isBossAnchor: false, isBossVesicle: false, orbitAngle: 0, orbitDist: 0, state: 'idle', tipProgress: 0, tipAngle: 0, tipDirX: 0, tipDirY: 0,
      id: 7001 + list.length, x, y, z: 0, startX: x, startY: y, wobblePhase: rng() * 6.28, wobbleAmp: 0, phase: rng() * 6.28, kind, tier, mass, radius, height, color, highlight, ...more }; list.push(o); return o; };
    // The roomiest of many spots; `size` is how much room it needs, `where` narrows it down
    const spot = (size, apart, taken, where) => {
      let best = null;
      for (let i = 0; i < 700; i++) {
        const x = (rng() - .5) * 1120, y = (rng() - .5) * 1120; if (where && !where(x, y)) continue;
        let room = Math.min(T.PREY_REACH - Math.max(Math.abs(x), Math.abs(y)), Math.hypot(x - s.boss.x, y - s.boss.y) - 230, Math.hypot(x - G.x, y - G.y) - G.r - 50);
        for (const o of list) if (o.tier >= 2 || o.isBile) room = Math.min(room, Math.hypot(x - o.x, y - o.y) - o.radius);
        const score = Math.min(room, size) + .5 * Math.min(apart, ...taken.map(q => Math.hypot(x - q.x, y - q.y)));
        if (!best || score > best.score) best = { x, y, score };
      }
      taken.push(best); return best;
    };

    // Size 1. The first group lies a short way from the start
    s.pods = []; const groups = [];
    for (let g = 0; g < REEF.PODS; g++) {
      const c = spot(120, 420, groups, (x, y) => { const d = Math.hypot(x - p.x, y - p.y); return g ? d > 330 : d > 170 && d < 330; });
      for (let i = list.length - 1; i >= 0; i--) { const o = list[i]; if (o.tier === 1 && !o.isBile && !o.school && o.state === 'idle' && !o.isBossVesicle && Math.hypot(o.x - c.x, o.y - c.y) < REEF.POD_APART + 45) { o.x += (o.x - c.x) * .1; if ([0, 1, 2].some(k => Math.hypot(o.x - c.x - Math.cos(k * 2.0944) * REEF.POD_APART, o.y - c.y - Math.sin(k * 2.0944) * REEF.POD_APART) < 46)) list.splice(i, 1); } } // crumbs make way
      for (let k = 0; k < 3; k++) {
        const x = c.x + Math.cos(k * 2.0944) * REEF.POD_APART, y = c.y + Math.sin(k * 2.0944) * REEF.POD_APART;
        const shell = add('shell', x, y, 3, 7.5, 30, 24, '#8f6bb8', '#e9d4ff'), pearl = add('pearl', x, y, 1, REEF.PEARL_MASS, 13, 16, '#ffe9c4', '#fff7e2', { shut: true, quiet: true });
        s.pods.push({ shell, pearl, k, t: g * 2, open: 0, wait: 0 });
      }
    }
    // Size 2
    const holes = [];
    s.moles = Array.from({ length: REEF.MOLES }, () => { const c = spot(60, 330, holes, (x, y) => Math.hypot(x - p.x, y - p.y) > 200); return add('mole', c.x, c.y, 2, REEF.MOLE_MASS, 22, 24, '#e08a5b', '#ffd2ae', { alive: true, heading: rng() * 6.28, turn: 0, up: 1, mode: 'up', t: 9, dives: 0 }); });
    // Size 3. The head finds its own way about and the rest follow exactly where it went
    const c = spot(90, 0, [], (x, y) => Math.hypot(x - p.x, y - p.y) > 420), links = [];
    for (let i = 0; i < REEF.LINKS; i++) links.push(add(i ? 'link' : 'linkHead', c.x, c.y, 3, i ? REEF.LINK_MASS : REEF.HEAD_MASS, i ? 25 : 31, 26, i ? '#c9553f' : '#ffb347', '#ffd9b0', { alive: true, chain: true, quiet: true, shut: true, heading: rng() * 6.28, turn: 0, swim: 0, wind: 1 }));
    s.chain = { links, trail: [{ x: c.x, y: c.y, a: links[0].heading }], goal: null, t: 0, spurt: 0, plate: 0 };
    // Size 4
    for (let i = 0; i < REEF.WALLS; i++) { const a = i / REEF.WALLS * Math.PI * 2 + .2; add('wall', G.x + Math.cos(a) * G.r, G.y + Math.sin(a) * G.r, 4, REEF.WALL_MASS, 42, 66, '#b56576', '#f8c8d4', { wall: true, quiet: true, shut: true, phase: Math.PI / 2 - a }); }
    for (let i = 0; i < REEF.CORALS; i++) { const a = i * 2.4, d = 24 * Math.sqrt(i + .3); add('treat', G.x + Math.cos(a) * d, G.y + Math.sin(a) * d, 3, REEF.CORAL_MASS, 20, 34, '#ff9f7a', '#ffe0b8', { treat: true, quiet: true, shut: true }); }
    s.lane = makeStream('lap', 0, 0, 500, [0, 0, 0, 0], 1, 0);
    const door = Math.atan2(G.y, G.x) / (Math.PI * 2) * s.lane.length;
    s.lamps = Array.from({ length: REEF.LAMPS }, (_, i) => {
      const a = i * 2.4 + 1, d = 22 * Math.sqrt(i + .5), k = i % 3, trio = Math.floor(i / 3), n = REEF.LAMPS / 3;
      return add('lamp', G.x + Math.cos(a) * d * .95, G.y + Math.sin(a) * d * .95, 3, REEF.LAMP_MASS, 19, 40, '#8fe8ff', '#dffaff', { treat: true, quiet: true, shut: true, alive: true, heading: a, lift: 13, lamp: { along: door + ((trio + .5) / n) * s.lane.length + (k - 1) * 34, off: k === 1 ? -26 : 18, wait: .1 + .08 * i, t: 0, x0: 0, y0: 0 } });
    });

    for (let i = 0; i < 900; i++) stepChain(s, 1 / 60, true); // it has been under way for a while
    s.totalEdible = list.filter(o => !o.isBile).length + 1;
  }

  // A few words the first time something new matters. Nothing stops for them
  function tell(s, key, text) {
    s.told = s.told || {}; if (s.told[key] || s.news || (s.remnants || []).some(r => r.state === 'waiting') || s.timeElapsed < (s.told.till || 0)) return;
    s.told[key] = true; s.told.till = s.timeElapsed + 3; showToast(text);
  }
  const gapTo = (p, o) => Math.hypot(o.x - p.x, o.y - p.y) - p.radius;

  function stepPods(s, dt) {
    const p = s.player, B = REEF, round = B.POD_BEAT * 3;
    for (const q of s.pods) {
      const { shell, pearl } = q;
      if (pearl.state !== 'idle' && shell.state !== 'idle') continue;
      q.t += dt * frozenAt(p, shell.x, shell.y);
      const t = ((q.t - q.k * B.POD_BEAT) % round + round) % round, want = pearl.state !== 'idle' || t < B.POD_OPEN ? 1 : 0;
      q.wait = t < B.POD_OPEN ? 0 : (t - B.POD_OPEN) / (round - B.POD_OPEN); // how soon it opens: 0 to 1
      q.open = Math.max(0, Math.min(1, q.open + (want ? 1 : -1) * dt / B.POD_EASE));
      if (q.wait > .75) { shell.wobbleAmp = .8; shell.wobblePhase += dt * 26; } // it stirs just before
      pearl.shut = q.open < .5 && shell.state === 'idle';
      if (pearl.shut === false && pearl.state === 'idle' && gapTo(p, pearl) < 170) tell(s, 'pod', 'Pearl pods open in turn: be there when one opens');
    }
  }

  // Where a burrower comes up: a way off from the hole and from where it went in, in the open
  function burrowTo(s, o) {
    const p = s.player, away = Math.atan2(o.y - p.y, o.x - p.x), [near, far] = REEF.MOLE_FAR; let best = null;
    for (let i = 0; i < 22; i++) {
      const a = away + (i % 2 ? 1 : -1) * (i >> 1) * .27, d = near + (far - near) * ((i * 7) % 5) / 4, x = o.x + Math.cos(a) * d, y = o.y + Math.sin(a) * d;
      let room = Math.min(TUNING.PREY_REACH - Math.max(Math.abs(x), Math.abs(y)), Math.hypot(x - s.boss.x, y - s.boss.y) - 215, Math.hypot(x - s.garden.x, y - s.garden.y) - s.garden.r - 60, Math.hypot(x - p.x, y - p.y) - 130);
      for (const q of s.objects) if (q !== o && q.state === 'idle' && (q.tier > 2 || q.isBile || q.mode) && !q.chain) room = Math.min(room, Math.hypot(x - (q.to ? q.to.x : q.x), y - (q.to ? q.to.y : q.y)) - q.radius - o.radius);
      const score = Math.min(room, 20) - i * 1.5; if (!best || score > best.score) best = { x, y, score };
    }
    return best;
  }

  function stepMoles(s, dt0) {
    const p = s.player, B = REEF;
    for (const o of s.moles) {
      if (o.state !== 'idle') continue;
      const dt = dt0 * frozenAt(p, o.x, o.y), to = m => { o.mode = m; o.t = 0; };
      o.t += dt;
      if (o.mode === 'up') {
        o.heading += Math.sin(s.timeElapsed * .7 + o.phase) * .6 * dt;
        const calm = o.dives ? B.MOLE_DAZED[Math.min(2, o.dives - 1)] : 0;
        if (eatable(p, o) && o.t > calm && gapTo(p, o) < B.MOLE_NOTICE + o.radius && gapTo(p, o) > -10 && Math.hypot(p.vx, p.vy) > 30) {
          o.to = burrowTo(s, o); o.from = { x: o.x, y: o.y }; o.dives++; o.heading = Math.atan2(o.to.y - o.y, o.to.x - o.x); to('dive'); s.dug = true;
        }
      } else if (o.mode === 'dive') { o.up = Math.max(0, 1 - o.t / B.MOLE_DIVE); if (o.up <= 0) { to('under'); addRipple(s, o.x, o.y, 34, '#e08a5b'); } }
      else if (o.mode === 'under') { const k = soft01(o.t / B.MOLE_UNDER); o.x = o.from.x + (o.to.x - o.from.x) * k; o.y = o.from.y + (o.to.y - o.from.y) * k; if (o.t >= B.MOLE_UNDER) { to('rise'); addBurst(s, o.x, o.y, '#ffb27d', 9); } }
      else { o.up = Math.min(1, o.t / B.MOLE_RISE); if (o.up >= 1) { to('up'); o.to = null; } }
      if (!o.dives) o.t = 9; // a first time it is never dazed
      o.shut = o.quiet = o.up < .5;
    }
    if (s.dug) tell(s, 'mole', 'It dug in! Meet it where the floor glows');
  }

  function stepChain(s, dt0, early) {
    const C = s.chain, B = REEF, p = s.player, was = C.links.length; C.links = C.links.filter(o => o.state === 'idle');
    const L = C.links; if (!L.length) return;
    if (L.length < was) { C.spurt = B.CHAIN_SPURT_SEC; C.plate = B.PLATE_SEC; }
    const dt = dt0 * (early ? 1 : Math.min(...L.map(o => frozenAt(p, o.x, o.y)))), h = L[0];
    C.spurt = Math.max(0, C.spurt - dt); C.plate = Math.max(0, C.plate - dt0); C.t -= dt;
    if (!C.goal || C.t <= 0 || Math.hypot(C.goal.x - h.x, C.goal.y - h.y) < 70) {
      let best = null; for (let i = 0; i < 12; i++) { // on ahead rather than back the way it came, and clear of the boss and the garden
        const x = (s.dice() - .5) * 1000, y = (s.dice() - .5) * 1000, d = Math.hypot(x - h.x, y - h.y), score = Math.min(d, 420) + 170 * Math.cos(Math.atan2(y - h.y, x - h.x) - h.heading) - 5 * Math.max(0, 260 - Math.hypot(x - s.boss.x, y - s.boss.y)) - 5 * Math.max(0, 230 - Math.hypot(x - s.garden.x, y - s.garden.y));
        if (!best || score > best.score) best = { x, y, score };
      }
      C.goal = best; C.t = 8;
    }
    const pace = B.CHAIN_PACE + B.CHAIN_HASTE * (B.LINKS - L.length) + (C.spurt > 0 ? B.CHAIN_SPURT : 0), dx = C.goal.x - h.x, dy = C.goal.y - h.y, d = Math.hypot(dx, dy) || 1;
    if (dt > 0) swim(s, h, { x: dx / d * pace, y: dy / d * pace }, 1.7, barriers(s, h, 75), dt);
    const tr = C.trail, step = 4; let last = tr[0], far = Math.hypot(h.x - last.x, h.y - last.y);
    while (far >= step) { const a = Math.atan2(h.y - last.y, h.x - last.x); tr.unshift(last = { x: last.x + Math.cos(a) * step, y: last.y + Math.sin(a) * step, a }); far -= step; }
    const need = Math.ceil(B.LINKS * B.LINK_APART / step) + 4; if (tr.length > need) tr.length = need;
    L.forEach((o, i) => {
      if (i) { const at = Math.max(0, (i * B.LINK_APART - far) / step), n = Math.min(tr.length - 1, Math.floor(at)), a = tr[n], b = tr[Math.min(tr.length - 1, n + 1)], f = at - Math.floor(at); o.x = a.x + (b.x - a.x) * f; o.y = a.y + (b.y - a.y) * f; o.heading = turnTo(o.heading + turnTo(a.a - o.heading) * (1 - Math.exp(-10 * dt))); }
      o.shut = i < L.length - 1 || C.plate > 0; o.quiet = o.shut; o.tail = i === L.length - 1;
    });
    if (!early && p.tier >= 3 && Math.min(...L.map(o => gapTo(p, o))) < 110) tell(s, 'chain', 'Armoured all along: eat it from the tail');
  }

  function stepGarden(s, dt) {
    const p = s.player, G = s.garden, B = REEF, walls = s.objects.filter(o => o.wall), left = walls.filter(o => o.state === 'idle').length;
    for (const o of walls) { o.shut = p.tier < 4; o.quiet = o.shut; } // not even Event horizon opens it early
    if (p.tier < 4 && Math.hypot(p.x - G.x, p.y - G.y) < G.r + p.radius + 20) tell(s, 'garden', 'A walled garden. Size 4 breaks its wall');
    if (!G.open && left <= B.WALLS - B.WALL_HOLDS) {
      G.open = true; G.at = s.timeElapsed;
      for (const o of s.objects) if (o.treat) { if (o.lamp) { o.lamp.x0 = o.x; o.lamp.y0 = o.y; } else o.shut = o.quiet = false; }
      for (const k of [1, 1.5, 2.2]) addRipple(s, G.x, G.y, G.r * k, '#ffd166');
      addBurst(s, G.x, G.y, '#ffe9b0', 40); chime([261.63, 329.63, 392, 523.25, 659.25], .09, 'sine', 1.1);
      announce(s, 'The garden is open!', 'Chase the lanterns round the reef', '#ffd166', 2.6);
    }
    if (G.open) for (const o of s.lamps) {
      if (o.state !== 'idle') continue;
      const m = o.lamp, slow = dt * frozenAt(p, o.x, o.y); if ((m.wait -= slow) > 0) continue;
      m.t += slow; m.along += B.LAMP_PACE * slow;
      const q = streamAt(s.lane, m.along), u = Math.min(1, m.t / B.LAMP_FLY), k = soft01(u), x = q.x - Math.sin(q.a) * m.off, y = q.y + Math.cos(q.a) * m.off;
      o.heading = q.a; o.x = m.x0 + (x - m.x0) * k; o.y = m.y0 + (y - m.y0) * k; o.lift = 13 + B.LAMP_HIGH * 4 * u * (1 - u);
      if (o.shut && u >= 1) { o.shut = o.quiet = false; addRipple(s, o.x, o.y, 40, '#8fe8ff'); }
    }
    if (ripe(s) && !s.wasRipe) { s.wasRipe = true; if (s.boss.anchorsRemaining > 0 || s.boss.state === 'vulnerable') announce(s, 'Fully grown!', s.boss.anchorsRemaining > 0 ? 'Sever the last anchors, then swallow the Behemoth' : 'Now swallow the Behemoth', '#ffd166', 2.8); }
  }

  function stepLife(s, dt) { if (s.garden) { stepPods(s, dt); stepMoles(s, dt); stepChain(s, dt); stepGarden(s, dt); } }

  // At Size 4 a sign shows the way to the garden until its wall is broken, like the one over a power-up
  function drawGuide(s, c) {
    const G = s.garden, p = s.player; if (!G || G.open || p.tier < 4 || Math.hypot(p.x - G.x, p.y - G.y) < G.r + 130 || s.news || s.status !== 'playing' || (s.remnants || []).some(r => r.state === 'waiting')) return false;
    const low = hudBottom(), small = canvasW < 600, W = small ? 184 : 220, H = small ? 46 : 54, q = project(G.x, G.y, 60), off = q.x < 0 || q.x > canvasW || q.y < low || q.y > canvasH;
    const x = Math.max(16 + W / 2, Math.min(canvasW - 16 - W / 2, q.x)), y = Math.max(low + 18 + H / 2, Math.min(canvasH - 62 - H / 2, off ? q.y : q.y - 110 * viewZoom() - H / 2));
    c.save(); c.textAlign = 'center'; c.textBaseline = 'middle';
    if (off) { const a = Math.atan2(q.y - y, q.x - x), k = Math.min((W / 2 + 4) / Math.max(.01, Math.abs(Math.cos(a))), (H / 2 + 4) / Math.max(.01, Math.abs(Math.sin(a)))); c.save(); c.translate(x + Math.cos(a) * k, y + Math.sin(a) * k); c.rotate(a); c.fillStyle = '#ffd166'; c.beginPath(); c.moveTo(12, 0); c.lineTo(-4, -10); c.lineTo(-4, 10); c.fill(); c.restore(); }
    c.fillStyle = 'rgba(20, 8, 16, 0.9)'; c.fillRect(x - W / 2, y - H / 2, W, H); c.strokeStyle = '#ffd166'; c.lineWidth = 3; c.strokeRect(x - W / 2, y - H / 2, W, H);
    c.fillStyle = '#ffd166'; c.font = `700 ${small ? 16 : 19}px sans-serif`; c.fillText('Walled garden', x, y - H * .17); c.fillStyle = '#fdf2f4'; c.font = `${small ? 13 : 15}px sans-serif`; c.fillText('Its wall fits now: break in', x, y + H * .24);
    c.restore(); return true;
  }

