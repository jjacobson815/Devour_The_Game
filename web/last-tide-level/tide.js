  // =========================================================================
  // THE LAST TIDE: gravity pulls the sea. Nothing here is a fluid: there is one height of the water for each small square of the board.
  // It rises near the hole and under the moon, spreads from square to square over whatever lies lower than it, and drains back when
  // they have gone. Things float where the water is deep enough, and lie stranded, out of reach, where it is not.
  // Places are given as [how far inland, how far along the coast]; the calm sea stands at 0.
  // =========================================================================
  const TIDE = {
    N: 150, HALF: 920, WORLD: 860, // The water's board as squares: so many a side, over so many world units either way. WORLD is how far the hole can go
    PULL: [6, 31, 37, 47],         // How high the water rises at the hole, by size. The sandbars are about 14 high, the riverbeds 10
    REACH: [130, 190, 230, 300],   // How far round the hole it rises: at this distance a third of PULL is left
    WATER_NEAR: 60, WATER_FAR: 200,// Up to the first distance from the water's edge the hole pulls fully, from the second on not at all
    RISE: 5, FALL: 1.1,            // How quickly the water follows, per second, up and down
    SPREAD: 6, STEP_UP: 3,         // How quickly it takes the next dry square. A higher STEP_UP makes its front slower
    SEEP: 5,                       // World units/sec that a pool cut off from the sea sinks away
    POOL: 5.6,                     // ...down to this height, so that behind a sandbar a shallow pool stays
    DRIFT: 125,                    // World units/sec at which floating things come to the hole where it pulls strongly
    TILT: 0.72,                    // Radians a stranded boat leans over
    LIFE: 1,                       // How much of the heights is drawn
    ZOOM: [1.02, .88, .76, .64],
    CLIMB: [0, 95, 390, 840, 1460],// Growth needed for each size. The last one is a full bar, and only then does the moon fit
    MOON_PULL: 12.5, MOON_REACH: 215, MOON_UP: 250, // The moon's own high water, and how high up it is drawn
    MOON_PACE: 78, MOON_FLEES: 205,// World units/sec along its round: as a rule, and once you are big enough. The hole does 205 to 277
    WALL_BOW: 60,                  // World units the sea wall bows toward the hole
    WALL_PACE: 330                 // The sea wall once it has been bitten into
  };
  const COAST = {
    lagoons: [{ at: [104, -90], long: 205, wide: 84 }, { at: [106, 660], long: 180, wide: 84 }, { at: [106, -760], long: 165, wide: 84 }], // hollows behind the sandbar
    inlets: [[[-150, -375], [40, -385], [210, -455], [385, -560]], [[-150, 285], [40, 300], [215, 385], [390, 330]]],
    seas: [[640, -360], [640, 375], [860, 0]], seaSize: 118, middle: [612, 0] // the three inland seas, and where their dry riverbeds meet
  };
  const across = (x, y) => (x - y) * Math.SQRT1_2, inland = (x, y) => -(x + y) * Math.SQRT1_2, onCoast = (d, v) => ({ x: (v - d) * Math.SQRT1_2, y: (-v - d) * Math.SQRT1_2 });
  const pointing = (d, v) => { const q = onCoast(d, v); return -Math.atan2(q.y, q.x); }; // the turn that points a model along the coast's own directions
  const alongPath = (path, d, v) => { // how far a spot is from a path, and how far along the path that is, 0 to 1
    let best = 1e9, at = 0; for (let i = 0; i + 1 < path.length; i++) { const [a, b] = path[i], [c, e] = path[i + 1], x = c - a, y = e - b, t = Math.max(0, Math.min(1, ((d - a) * x + (v - b) * y) / (x * x + y * y))), far = Math.hypot(d - a - x * t, v - b - y * t); if (far < best) { best = far; at = (i + t) / (path.length - 1); } }
    return { far: best, at };
  };

  // The lay of the land: the height of the ground
  function landAt(x, y) {
    const v0 = across(x, y), d0 = inland(x, y), k = (a, b, t) => soft01((t - a) / (b - a)), bump = Math.sin(v0 * .023 + 1) * Math.sin(d0 * .021 + 2), fine = Math.sin(v0 * .06 + d0 * .05) * Math.sin(d0 * .047 - v0 * .02);
    const v = v0 + 9 * bump, d = d0 + 15 * Math.sin(v0 * .012 + .6) + 7 * Math.sin(v0 * .031 + 1);
    let h = d < -130 ? Math.max(-52, (d + 130) * .2) : 8 * k(-150, -25, d) - 0 + 6.5 * k(-32, 8, d) + 15 * k(210, 400, d) + .6 * bump;
    for (const q of COAST.lagoons) h -= Math.max(0, h - 2 - .6 * fine) * (1 - k(.66, 1.04, Math.hypot((v - q.at[1]) / q.long, (d - q.at[0]) / q.wide) + .05 * fine));
    h += (34 + 22 * bump + 13 * fine) * k(440, 590, d0 + 20 * bump); // the mountains
    for (const path of COAST.inlets) {
      const q = alongPath(path, d0 + 6 * fine, v0 + 9 * bump), end = path[path.length - 1], pool = Math.hypot(d0 - end[0], v0 - end[1]) - 48, far = Math.min(q.far, pool), bed = q.at < .33 ? -7 + 7.5 * q.at / .33 : .5 + 7 * (q.at - .33) / .67;
      h += 11 * k(170, 95, far) * k(-60, 60, d0) * (1 - k(330, 470, d0)); h += (bed - h) * (h > bed ? 1 - k(46, 82, far + 5 * fine) : 0); // a headland on either side, and the channel between
    }
    let river = 1e9; for (const q of COAST.seas) river = Math.min(river, alongPath([COAST.middle, q], d0 + 7 * bump, v0 + 9 * fine).far); river = Math.min(river, Math.hypot(d0 - COAST.middle[0], v0 - COAST.middle[1]) - 28);
    if (d0 > 400) h += (10 + .5 * fine - h) * (1 - k(38, 76, river));
    for (const q of COAST.seas) { const r = Math.hypot(d0 - q[0], v0 - q[1]) + 9 * bump; h += (Math.max(-34, (r - COAST.seaSize) * .55) - h) * (1 - k(COAST.seaSize + 4, COAST.seaSize + 42, r)); }
    return h;
  }

  // THE ANIMALS. Free while they hang together with the sea (crabs and mudskippers: always, but slow). Sea animals are quicker than the hole and flee toward the shallows.
  // Once the falling tide has cut them off they stay in the pool or puddle left to them, also for WILD_DAZED seconds after the water has come back
  const WILD_DAZED = 5, WILD = { // pace: share of the hole's own speed. up: how much they like to flee inland. wants: how deep water has to be, or for mud, how high the ground
    crab: { tier: 1, radius: 13, height: 9, mass: 2.2, pace: .62, notice: 70, calm: 16, up: 0, mud: [.6, 9.5] }, skipper: { tier: 1, radius: 14, height: 9, mass: 2.8, pace: .84, notice: 85, calm: 24, up: 0, mud: [-3, 8.5] },
    sprat: { tier: 2, radius: 17, height: 12, mass: 5, pace: 1.07, notice: 135, calm: 34, up: .75, wants: 3 }, ray: { tier: 3, radius: 34, height: 12, mass: 17, pace: 1.06, notice: 175, calm: 26, up: .75, wants: 3.5 }
  };
  function stepWild(s, o, dt) {
    const t = s.tide, p = s.player, w = WILD[o.kind], n = t.n, cell = (x, y) => Math.round(Math.max(0, Math.min(n - 1, (y + TIDE.HALF) / t.cell))) * n + Math.round(Math.max(0, Math.min(n - 1, (x + TIDE.HALF) / t.cell)));
    const deepAt = (x, y) => onMap(t, t.level, x, y) - onMap(t, t.land, x, y), deep = deepAt(o.x, o.y);
    if (!w.mud) {
      if (t.seen[cell(o.x, o.y)] && deep > 1.5) { o.out = 0; o.cut = Math.max(0, (o.cut || 0) - dt); } else if ((o.out = (o.out || 0) + dt) > .3) {
        if (!(o.cut > 0) && !t.trapped && s.boss.state === 'aloft' && Math.hypot(o.x - p.x, o.y - p.y) < 420) { t.trapped = 1; announce(s, 'Cut off from the sea!', 'They cannot leave the pool. Scoop them up', '#b8fff4', 3); } o.cut = WILD_DAZED; }
      o.puddle = (o.puddle || 0) + ((o.cut > 0 && deep < 2 ? 1 : 0) - (o.puddle || 0)) * (1 - Math.exp(-4 * dt));
    }
    const held = o.cut > 0, inn = o.den && !held && t.seen[cell(o.den.x, o.den.y)] && deepAt(o.den.x, o.den.y) > w.wants + 1; if (inn && !o.fed && Math.hypot(o.den.x - o.x, o.den.y - o.y) < 95) o.inside = 9; else if (o.inside > 0 && !held && (o.inside -= dt) <= 0) o.fed = 12; o.fed = Math.max(0, (o.fed || 0) - dt); // once in there they feed for a while, and miss the turn of the tide
    const lured = o.inside > 0 || inn && !o.fed, home = lured ? o.den : o.home; if (!w.mud) o.quiet = !held; // fresh water over the bar or up the inlet draws them in: they are after what it washes loose
    const dx = o.x - p.x, dy = o.y - p.y, d = Math.hypot(dx, dy) || 1, near = d < p.radius + w.notice * (lured ? .55 : 1); o.fear = Math.max(0, Math.min(1, (o.fear || 0) + (near ? 5 : -.8) * dt)); const flee = o.fear > .3 && !held;
    if (flee && near && !w.mud && o.tier <= p.tier && !t.told && s.boss.state === 'aloft' && (t.chase = (t.chase || 0) + dt / 3) > 2) { t.told = 1; announce(s, 'Too quick in open water', 'Chase them up the shallows, then pull the sea away', '#b8fff4', 3.6); }
    const fits = (x, y) => Math.max(Math.abs(x), Math.abs(y)) < TIDE.WORLD - 30 && (w.mud ? (h => h > w.mud[0] && h < w.mud[1])(onMap(t, t.land, x, y)) && inland(x, y) < 20 : deepAt(x, y) > (held ? 1.5 : w.wants));
    if ((o.think = (o.think || 0) - dt) <= 0) { // a dozen ways to go: the best one that keeps it where it can live
      o.think = flee ? .07 : .3 + .3 * Math.random(); let best = null, most = -1e9; const hx = home.x - o.x, hy = home.y - o.y, h = Math.hypot(hx, hy) || 1;
      for (let i = 0; i < 12; i++) { const a = o.heading + i * Math.PI / 6, c = Math.cos(a), e = Math.sin(a), far = flee ? 34 : 22, open = fits(o.x + c * far, o.y + e * far) && fits(o.x + c * far * .5, o.y + e * far * .5);
        const good = (open ? 0 : -9) + (flee ? (c * dx + e * dy) / d * 1.5 - w.up * (c + e) * Math.SQRT1_2 : Math.min(1, h / 70) * (c * hx + e * hy) / h * (lured ? 1.6 : 1) + Math.random() * .9) + .25 * Math.cos(a - o.heading); if (good > most) { most = good; best = a; } }
      o.aim = best; o.stuck = most < -4;
    }
    const pace = o.stuck ? 0 : flee ? w.pace * fullSpeed(p) : held ? 14 : lured && Math.hypot(home.x - o.x, home.y - o.y) > 60 ? 125 : w.calm * (o.kind === 'crab' || o.kind === 'skipper' ? .5 + .5 * Math.sign(Math.sin(s.timeElapsed * 1.3 + o.phase * 3)) : 1);
    o.swim = (o.swim || 0) + (pace - (o.swim || 0)) * (1 - Math.exp(-(flee ? 7 : 3) * dt)); const off = Math.atan2(Math.sin(o.aim - o.heading), Math.cos(o.aim - o.heading)); o.turn = off; o.heading += off * (1 - Math.exp(-(flee ? 9 : 3) * dt));
    const nx = o.x + Math.cos(o.heading) * o.swim * dt, ny = o.y + Math.sin(o.heading) * o.swim * dt; if (o.stuck || fits(nx, ny) || !fits(o.x, o.y)) { o.x = nx; o.y = ny; } else o.swim *= .5;
  }

  function buildTide(timerEnabled) {
    const rng = createRng(11), n = TIDE.N, cell = 2 * TIDE.HALF / (n - 1), land = new Float32Array(n * n), wet = new Float32Array(n * n), level = new Float32Array(n * n), calm = new Uint8Array(n * n), line = [];
    for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) land[j * n + i] = landAt(i * cell - TIDE.HALF, j * cell - TIDE.HALF);
    const square = (d, v) => { const q = onCoast(d, v); return Math.round((q.y + TIDE.HALF) / cell) * n + Math.round((q.x + TIDE.HALF) / cell); };
    for (const q of [square(-420, 0), ...COAST.seas.map(q => square(...q))]) { calm[q] = 1; line.push(q); } // the sea and the three inland seas, as far as they reach when nothing pulls
    for (let k = 0; k < line.length; k++) { const q = line[k], i = q % n; for (const r of [i ? q - 1 : -1, i < n - 1 ? q + 1 : -1, q - n, q + n]) if (r >= 0 && r < n * n && land[r] < 0 && !calm[r]) { calm[r] = 1; line.push(r); } }
    for (let q = 0; q < n * n; q++) { wet[q] = calm[q]; level[q] = calm[q] ? 0 : land[q] - TIDE.STEP_UP; }

    const objects = [], ground = (d, v) => { const q = onCoast(d, v); return landAt(q.x, q.y); };
    const place = (kind, d, v, more) => { objects.push({ kind, id: objects.length + 1, ...onCoast(d, v), z: 0, isBile: false, isBossAnchor: false, isBossVesicle: false, orbitAngle: 0, orbitDist: 0, state: 'idle', tipProgress: 0, tipAngle: 0, tipDirX: 0, tipDirY: 0,
      startX: 0, startY: 0, wobblePhase: rng() * 6.28, wobbleAmp: 0, phase: rng() * 6.28, vx: 0, vy: 0, lift: 0, heading: 0, turn: 0, swim: 0, wind: 1, ...more }); return objects[objects.length - 1]; };
    const free = (d, v, r) => { const q = onCoast(d, v); return Math.max(Math.abs(q.x), Math.abs(q.y)) < TIDE.WORLD - 40 - r && objects.every(o => Math.hypot(o.x - q.x, o.y - q.y) > o.radius + r + 9); };
    const scatter = (kind, count, spot, fits, more) => { for (let i = 0, tries = 0; i < count && tries < 6000; tries++) { const [d, v] = spot(); if (fits(ground(d, v)) && free(d, v, more.radius)) { place(kind, d, v, more); i++; } } };
    const start = onCoast(-330, -150), anySea = () => [-170 - rng() * 640, (rng() - .5) * 1700], FLOAT = { floats: true };

    place('trench', -395, -95, { tier: 1, radius: 23, height: 10, mass: 4, color: '#123a78', highlight: '#8fd0ff', alwaysOn: true }); // the deep sea you came from
    // Size 1: what drifts about at sea, and small boats lying all along the mud, which only the moon's high water lifts
    scatter('barrel', 34, anySea, h => h < -8, { ...FLOAT, tier: 1, radius: 14, height: 14, mass: 1.6, draught: 2, color: '#e0a24a', highlight: '#ffe0a0' });
    scatter('dinghy', 27, () => [-104 + rng() * 62, (rng() - .5) * 1640], h => h > 2.4 && h < 7.6, { ...FLOAT, tier: 1, radius: 17, height: 14, mass: 3.4, draught: 2.4, color: '#f3c14b', highlight: '#fff0b8' });
    // Size 2: a stranded fleet behind each sandbar, and rafts at sea
    COAST.lagoons.forEach((q, i) => scatter('boat', 6, () => [q.at[0] + (rng() - .3) * q.wide * 1.1, q.at[1] + (rng() - .5) * q.long * 1.5], h => h < 4.5, { ...FLOAT, tier: 2, radius: 30, height: 38, mass: 10, draught: 5, fleet: i, phase: Math.PI / 4 + (rng() - .5) * 1.1 + (rng() < .5 ? Math.PI : 0), color: '#e2574c', highlight: '#ffd9b0' }));
    scatter('raft', 9, anySea, h => h < -14, { ...FLOAT, tier: 2, radius: 24, height: 16, mass: 5, draught: 3, color: '#c58a4e', highlight: '#ffe0b0' });
    // Size 3: floating ports, aground at the far end of each inlet
    COAST.inlets.forEach((path, i) => { const [a, b] = path[path.length - 1], [c, e] = path[path.length - 2]; for (const [u, w] of [[0, 0], [.32, 0], [.62, 0]]) place('port', a + (c - a) * u, b + (e - b) * u + w, { ...FLOAT, tier: 3, radius: 40, height: 44, mass: 38, draught: 6, inlet: i, color: '#5f86a8', highlight: '#cfe8ff', phase: pointing(c - a, e - b) }); });
    // Size 4: a floating city on each inland sea, ships left behind in the dry riverbeds, and the wall before the mountains
    for (const q of COAST.seas) place('city', ...q, { ...FLOAT, tier: 4, radius: 60, height: 86, mass: 115, draught: 9, color: '#8fd8e8', highlight: '#e6fbff' });
    for (const q of COAST.seas) for (const k of q[1] ? [.2, .47] : [.36]) place('wreck', COAST.middle[0] + (q[0] - COAST.middle[0]) * k, COAST.middle[1] + (q[1] - COAST.middle[1]) * k, { ...FLOAT, tier: 4, radius: 46, height: 50, mass: 34, draught: 6, color: '#a34a3c', highlight: '#ffd0b0', phase: pointing(q[0] - COAST.middle[0], q[1] - COAST.middle[1]) });
    const wall = Array.from({ length: 10 }, (_, i) => place('seawall', 455, -200 + i * 45, { tier: 4, radius: 25, height: 34, mass: 5, wall: i, color: '#d9d2c4', highlight: '#ffffff', phase: Math.PI / 4 }));
    for (const [d, v, r] of [[190, -300, 34], [215, 170, 30], [250, 60, 26], [120, 150, 24], [255, 560, 36], [215, 830, 28], [330, -170, 30], [255, -690, 34], [340, 190, 26], [60, 480, 26], [40, -560, 28]]) if (free(d, v, r)) place('rock', d, v, { tier: 9, radius: r, height: r, mass: 0, color: '#6c6480', highlight: '#ffffff', shut: true, quiet: true, treat: true, scenery: true });

    for (const [d, v, k] of [[335, -330, 4], [330, 130, 5], [300, 620, 4], [300, -760, 4]]) for (let i = 0, tries = 0; i < k && tries < 80; tries++) { const a = d + (rng() - .5) * 70, c = v + (rng() - .5) * 190; if (ground(a, c) > 18 && free(a, c, 17)) { place('cottage', a, c, { tier: 9, radius: 15, height: 18, mass: 0, color: '#f0d8b8', highlight: '#ffffff', shut: true, quiet: true, treat: true, scenery: true, phase: Math.PI / 4 + (rng() - .5) * .5 }); i++; } }

    // What swims and sails by itself, and slips away from a rush (the same rules as in the other places)
    const T = TUNING, schools = [];
    for (const [d, v, dir] of [[-300, 130, 1], [-520, -240, -1], [-330, -520, 1], [-560, 260, 1], [-330, 520, -1], [-760, 20, -1]]) {
      const home = onCoast(d, v), beat = 58, a = rng() * 6.28, c = { home, beat, dir, a, x: home.x + Math.cos(a) * beat, y: home.y + Math.sin(a) * beat, heading: a + dir * Math.PI / 2, alarm: 0, fish: [] };
      for (let k = 0; k < T.SCHOOL_SIZE; k++) { const q = k * 2.4, r = 13 * Math.sqrt(k + .4), slot = { x: Math.cos(q) * r * 1.35, y: Math.sin(q) * r }; const o = place('fish', 0, 0, { tier: 1, radius: 12, height: 8, mass: 2.4, alive: true, school: c, slot, swim: T.SCHOOL_CRUISE, color: '#7fd6c8', highlight: '#d8fff6' }); o.x = c.x + slot.x; o.y = c.y + slot.y; c.fish.push(o); }
      schools.push(c);
    }
    const herd = (kind, d, v, count, more) => { const a0 = rng() * 6.28; for (let k = 0; k < count; k++) { const b = a0 + k / count * 6.28, o = place(kind, d + Math.cos(b) * more.radius * 1.8, v + Math.sin(b) * more.radius * 1.8, { alive: true, ...more }); o.heading = rng() * 6.28; o.shy = { mode: 'graze', t: 0, wary: 0, home: { x: o.x, y: o.y }, a: rng() * 6.28 }; } };
    for (const [d, v, k] of [[-430, 420, 3], [-420, -390, 3], [-640, -90, 3], [-260, -720, 2]]) herd('yacht', d, v, k, { tier: 2, radius: 24, height: 44, mass: 12, color: '#f7f3e8', highlight: '#ffffff' });
    for (const [d, v, k] of [[-680, 330, 2], [-700, -330, 2], [-450, 700, 2], [-880, 0, 2]]) herd('ship', d, v, k, { tier: 3, radius: 36, height: 46, mass: 26, color: '#3f6f9a', highlight: '#cfe8ff' });

    const wild = (kind, d, v, count, wide, den) => { for (let i = 0, tries = 0; i < count && tries < 300; tries++) { const w = WILD[kind], a = d + (rng() - .5) * wide, c = v + (rng() - .5) * wide * 1.6, h = ground(a, c); if (w.mud ? h < w.mud[0] || h > w.mud[1] : h > -w.wants) continue; const o = place(kind, a, c, { tier: w.tier, radius: w.radius, height: w.height, mass: w.mass, alive: true, wild: true, color: '#2fc4b2', highlight: '#d8fff6' }); o.home = { x: o.x, y: o.y }; if (den) o.den = onCoast(den[0] + (rng() - .5) * 40, den[1] + (rng() - .5) * (kind === 'sprat' ? 120 : 30)); o.heading = o.aim = rng() * 6.28; i++; } };
    for (let i = 0; i < 9; i++) { wild('crab', -70, -760 + i * 185, 2, 60); if (i % 2) wild('skipper', -100, -700 + i * 180, 3, 50); }
    for (const q of COAST.lagoons) wild('sprat', -170, q.at[1], 7, 70, q.at);
    for (const path of COAST.inlets) wild('ray', -165, path[0][1], 3, 90, [150, (path[1][1] * 1 + path[2][1] * 2) / 3]);

    const r0 = TUNING.HOLE_RADIUS_BY_TIER[0];
    return {
      level: 'tide', streams: [], bossHome: { x: 5e4, y: 5e4 }, timeElapsed: 0, timerEnabled, timeRemaining: TUNING.LEVEL_TIMER_SECONDS, status: 'playing', schools, steps: TIDE.CLIMB,
      player: { ...start, vx: 0, vy: 0, mass: 0, tier: 1, radius: r0, targetRadius: r0, rimPulse: 0, inMucus: false }, camera: { ...start, zoom: TIDE.ZOOM[0] },
      boss: { x: 0, y: 0, z: 0, radius: 58, targetRadius: 58, height: 60, anchorsRemaining: 1, vesiclesRemaining: 0, state: 'aloft', round: -1.35, tipProgress: 0, tipAngle: 0, tipDirX: 0, tipDirY: 0, startX: 0, startY: 0, pulsePhase: 0 },
      objects, mucusPatches: [], vessels: [], ripples: [], particles: [], trail: [], eatenCount: 0, totalEdible: objects.filter(o => !o.scenery).length + 1, waypointPulse: 0,
      tide: { n, cell, land, wet, level, calm, wall, damp: Float32Array.from(calm), seen: new Uint8Array(n * n), line, pull: 0, reach: 1, rush: 0, hold: 0, owed: 0 }
    };
  }

  // The value of one of those maps at a spot, smoothly between the squares
  function onMap(t, map, x, y) {
    const n = t.n, u = Math.max(0, Math.min(n - 1.001, (x + TIDE.HALF) / t.cell)), v = Math.max(0, Math.min(n - 1.001, (y + TIDE.HALF) / t.cell)), i = Math.floor(u), j = Math.floor(v), a = u - i, b = v - j, q = j * n + i;
    return (map[q] * (1 - a) + map[q + 1] * a) * (1 - b) + (map[q + n] * (1 - a) + map[q + n + 1] * a) * b;
  }

  // The moon's round: along the coast, and back over the open sea
  const moonAt = a => onCoast(-265 + 200 * Math.cos(a), 740 * Math.sin(a));

  function stepWater(s, dt) {
    const t = s.tide, p = s.player, b = s.boss, { n, cell, land, wet, level, damp, seen, line, calm } = t, over_ = s.status === 'won', held = t.hold;
    // which squares still hang together with the sea, and how near its edge is to the hole
    seen.fill(0); line.length = 0;
    for (let q = 0; q < n * n; q++) if (calm[q] && wet[q]) { seen[q] = 1; line.push(q); }
    let near = 1e9;
    for (let k = 0; k < line.length; k++) {
      const q = line[k], i = q % n, dx = i * cell - TIDE.HALF - p.x, dy = (q - i) / n * cell - TIDE.HALF - p.y, e = dx * dx + dy * dy; if (e < near) near = e;
      if (i && wet[q - 1] && !seen[q - 1]) { seen[q - 1] = 1; line.push(q - 1); } if (i < n - 1 && wet[q + 1] && !seen[q + 1]) { seen[q + 1] = 1; line.push(q + 1); }
      if (q >= n && wet[q - n] && !seen[q - n]) { seen[q - n] = 1; line.push(q - n); } if (q < n * n - n && wet[q + n] && !seen[q + n]) { seen[q + n] = 1; line.push(q + n); }
    }
    let want = over_ ? 0 : TIDE.PULL[p.tier - 1] * (1 - soft01((Math.sqrt(near) - TIDE.WATER_NEAR) / (TIDE.WATER_FAR - TIDE.WATER_NEAR)));
    if (s.power && s.power.key === 'surge') { want *= 1.25; } t.pull += (want - t.pull) * (1 - Math.exp(-6 * dt)); t.reach = TIDE.REACH[p.tier - 1];
    const moon = b.state === 'eaten' || over_ ? 0 : TIDE.MOON_PULL * (b.state === 'tipping' ? 1 - b.tipProgress : 1), up = 1 - Math.exp(-TIDE.RISE * dt), down = 1 - Math.exp(-TIDE.FALL * (over_ ? 2 : 1 - held) * dt), over = 1 - Math.exp(-TIDE.SPREAD * dt), dry = Math.exp(-dt / 9), R = t.reach * t.reach, M = TIDE.MOON_REACH * TIDE.MOON_REACH; let fresh = 0;
    for (let j = 0, q = 0; j < n; j++) for (let i = 0; i < n; i++, q++) {
      const x = i * cell - TIDE.HALF, y = j * cell - TIDE.HALF, a = ((x - p.x) ** 2 + (y - p.y) ** 2) / R, m = ((x - b.x) ** 2 + (y - b.y) ** 2) / M, goal = Math.max(a < 6 ? t.pull * Math.exp(-a) : 0, m < 6 ? moon * Math.exp(-m) : 0);
      if (wet[q]) {
        if (seen[q]) level[q] += (goal - level[q]) * (goal > level[q] ? up : down); else if (level[q] > TIDE.POOL) level[q] -= TIDE.SEEP * (1 - held) * dt; // a pool that is cut off sinks away, but for its last bit
        if (level[q] <= land[q]) wet[q] = 0;
      } else {
        let most = -1e9;
        if (i && seen[q - 1] && level[q - 1] > most) most = level[q - 1]; if (i < n - 1 && seen[q + 1] && level[q + 1] > most) most = level[q + 1]; if (j && seen[q - n] && level[q - n] > most) most = level[q - n]; if (j < n - 1 && seen[q + n] && level[q + n] > most) most = level[q + n];
        if (most < -1e8) level[q] += (land[q] - TIDE.STEP_UP - level[q]) * over;
        else { level[q] += (Math.min(most, goal) - level[q]) * over; if (level[q] > land[q]) { wet[q] = 1; if (land[q] > 0) fresh++; } }
      }
      damp[q] = wet[q] ? 1 : damp[q] * dry;
    }
    t.rush += (Math.min(1, fresh / 14) - t.rush) * (1 - Math.exp(-3 * dt)); sound.tide(t.rush);
  }

  const TIDE_SAYS = { // said once, as you reach each size
    2: ['The sea follows you now', 'Glide along a sandbar and it spills over'], 3: ['Your pull is stronger', 'Start at the sea and lead it up an inlet'], 4: ['The mountains are yours', 'Join the three seas along the dry riverbeds']
  };
  function stepTide(s, dt) {
    const t = s.tide, p = s.player, b = s.boss; t.hold = s.power && s.power.key === 'time' ? 1 : 0; // time dilation holds the tide at its crest
    if (b.state === 'aloft' || b.state === 'vulnerable') { // the moon goes its round. Once you are big enough it makes off, and has to be cut off
      const e = .001, q = moonAt(b.round), r = moonAt(b.round + e), pace = (b.state === 'vulnerable' ? TIDE.MOON_FLEES : TIDE.MOON_PACE) * (t.hold ? .05 : 1); b.pace = (b.pace || TIDE.MOON_PACE) + (pace - (b.pace || TIDE.MOON_PACE)) * (1 - Math.exp(-1.2 * dt));
      b.round += b.pace * dt * e / Math.hypot(r.x - q.x, r.y - q.y); Object.assign(b, moonAt(b.round));
      if (b.state === 'aloft' && ripe(s)) { b.state = 'vulnerable'; b.anchorsRemaining = 0; announce(s, 'Now the moon fits', 'Get ahead of it and swallow its reflection', '#ffd166', 3.4); sound.playAnchorSnap(); }
    }
    if ((t.owed += dt) > 1 / 32) { stepWater(s, t.owed); t.owed = 0; } // thirty times a second is plenty for the water
    if (!t.said) t.said = 1; if (p.tier > t.said) { t.said = p.tier; announce(s, ...TIDE_SAYS[p.tier], '#bfe9ff', 3.4); }

    for (const o of s.objects) {
      if (o.wild && o.state === 'idle') stepWild(s, o, dt * frozenAt(p, o.x, o.y));
      if (!o.floats || o.state !== 'idle') continue;
      const ground = onMap(t, t.land, o.x, o.y), water = onMap(t, t.level, o.x, o.y), deep = water - ground;
      o.afloat = deep > (o.afloat ? o.draught * .6 : o.draught); o.shut = o.quiet = !o.afloat;
      const dx = p.x - o.x, dy = p.y - o.y, dist = Math.hypot(dx, dy) || 1, go = o.afloat && o.tier <= bite(p) ? TIDE.DRIFT * soft01(t.pull * Math.exp(-(dist * dist) / (t.reach * t.reach)) / 13) * Math.min(1, dist / 30) : 0, ease = 1 - Math.exp(-(o.afloat ? 2.2 : 9) * dt), still = t.hold && dist < REMNANT.FREEZE_REACH ? .3 : 1;
      o.vx += (dx / dist * go - o.vx) * ease; o.vy += (dy / dist * go - o.vy) * ease; o.x += o.vx * still * dt; o.y += o.vy * still * dt;
      o.heel = (o.heel === undefined ? (o.afloat ? 0 : 1) : o.heel) + ((o.afloat ? 0 : 1) - (o.heel === undefined ? (o.afloat ? 0 : 1) : o.heel)) * (1 - Math.exp(-4 * dt));
    }
    // floating things do not lie on top of each other
    const loose = s.objects.filter(o => o.floats && o.afloat && o.state === 'idle' && (Math.abs(o.vx) + Math.abs(o.vy) > 2));
    for (const o of loose) for (const q of loose) { if (q === o) continue; const dx = o.x - q.x, dy = o.y - q.y, d = Math.hypot(dx, dy) || 1, room = (o.radius + q.radius) * .85 - d; if (room > 0) { const k = Math.min(room, 60 * dt) * q.radius / (o.radius + q.radius); o.x += dx / d * k; o.y += dy / d * k; } }
    // the sea wall bows toward the hole from the first size on, its two ends hold
    if (!t.torn) t.wall.forEach((o, i) => { if (o.state !== 'idle') return; const h = o.stands || (o.stands = { x: o.x, y: o.y }), dx = p.x - h.x, dy = p.y - h.y, d = Math.hypot(dx, dy) || 1, k = Math.min(d * .6, TIDE.WALL_BOW * Math.exp(-((d / 340) ** 2)) * Math.sin(Math.PI * (i + .5) / t.wall.length)); o.x = h.x + dx / d * k; o.y = h.y + dy / d * k; });
    for (const o of t.wall) { const a = t.wall[Math.max(0, o.wall - 1)], c = t.wall[Math.min(t.wall.length - 1, o.wall + 1)]; if (o.state === 'idle' && a.state === 'idle' && c.state === 'idle') o.phase = -Math.atan2(c.y - a.y, c.x - a.x); }
    // Once one piece has gone, the rest is drawn in after it
    const first = t.wall.find(o => o.state !== 'idle'); if (first && !t.torn) t.torn = { i: first.wall, t: 0 };
    if (t.torn) { t.torn.t += dt; for (const o of t.wall) if (o.state === 'idle' && t.torn.t > Math.abs(o.wall - t.torn.i) * .14) { const dx = p.x - o.x, dy = p.y - o.y, d = Math.hypot(dx, dy) || 1; o.go = Math.min(TIDE.WALL_PACE, (o.go || 40) + 500 * dt); o.x += dx / d * o.go * dt; o.y += dy / d * o.go * dt; } }
  }
  function tideHud(s) { // the second panel: the moon, and what the tide does for you at this size
    const p = s.player, left = f => s.objects.filter(o => f(o) && o.state !== 'eaten').length, b = s.boss, bar = Math.max(0, Math.min(1, p.mass / s.steps[4]));
    say(bossBarEl.style, 'width', `${b.state === 'eaten' ? 0 : Math.round(bar * 100)}%`); say(bossAnchorTextEl, 'textContent', b.state === 'eaten' ? 'Swallowed!' : b.state === 'aloft' ? 'Out of reach' : 'It fits!');
    say(bossHintEl, 'textContent', b.state === 'eaten' ? 'The sea lies flat' : b.state !== 'aloft' ? 'Get ahead of it and swallow its reflection' : p.tier === 1 ? 'Its high water lifts the boats off the mud: follow it' : p.tier === 2 ? `Stranded boats behind the sandbars: ${left(o => o.kind === 'boat')}` : p.tier === 3 ? `Ports at the end of the inlets: ${left(o => o.kind === 'port')}` : `Floating cities: ${left(o => o.kind === 'city')}`);
  }

  // Which power-up comes up next: Event horizon at Size 2, Time dilation at Size 3 (it holds the tide at its crest), Gravity surge at Size 4
  function tideRemnant(s) {
    const p = s.player, into = (p.mass - s.steps[p.tier - 1]) / (s.steps[p.tier] - s.steps[p.tier - 1]), key = [null, 'horizon', 'time', 'surge'][p.tier - 1];
    return key && into > .12 && !s.remnants.some(r => r.key === key) ? { key } : null;
  }

  // Deep enough water keeps whatever swims or sails away from the coast
  function shoals(s, o, put) { const t = s.tide, e = 26, h = onMap(t, t.land, o.x, o.y), x = onMap(t, t.land, o.x + e, o.y) - onMap(t, t.land, o.x - e, o.y), y = onMap(t, t.land, o.x, o.y + e) - onMap(t, t.land, o.x, o.y - e), g = Math.hypot(x, y); if (g > .5) put((-h - 9) * 2 * e / g - o.radius * .8, -x / g, -y / g); }

  // A sign shows the way to what this size is about while none of it is in the picture, and to the moon at the end
  const TIDE_SIGNS = { 1: ['The moon', 'High water travels with it'], 2: ['Stranded boats', 'Bring them water over the bar'], 3: ['Floating port', 'Lead the sea up to it'], 4: ['Floating city', 'Its sea lies in the mountains'], 5: ['The moon', 'Swallow its reflection'] };
  function drawTideSign(s, c) {
    if (!s.tide || s.news || s.status !== 'playing' || (s.remnants || []).some(r => r.state === 'waiting') || s.boss.state === 'tipping') return false;
    const p = s.player, low = hudBottom(), kind = [0, 0, 'boat', 'port', 'city'][p.tier], is = s.boss.state === 'vulnerable' ? 5 : p.tier, seen = q => q.x > 0 && q.x < canvasW && q.y > low && q.y < canvasH, all = is === 1 || is === 5 ? [s.boss] : s.objects.filter(o => o.kind === kind && o.state === 'idle');
    if (!all.length || all.some(o => seen(project(o.x, o.y, 0)))) return false;
    const to = all.reduce((a, o) => Math.hypot(o.x - p.x, o.y - p.y) < Math.hypot(a.x - p.x, a.y - p.y) ? o : a), q = project(to.x, to.y, 0), small = canvasW < 600, W = small ? 196 : 236, H = small ? 46 : 54, color = is === 5 ? '#ffd166' : '#8fd0ff';
    const x = Math.max(24 + W / 2, Math.min(canvasW - 24 - W / 2, q.x)), y = Math.max(low + 18 + H / 2, Math.min(canvasH - 62 - H / 2, q.y)), a = Math.atan2(q.y - y, q.x - x), k = Math.min((W / 2 + 4) / Math.max(.01, Math.abs(Math.cos(a))), (H / 2 + 4) / Math.max(.01, Math.abs(Math.sin(a))));
    c.save(); c.textAlign = 'center'; c.textBaseline = 'middle'; c.save(); c.translate(x + Math.cos(a) * k, y + Math.sin(a) * k); c.rotate(a); c.fillStyle = color; c.beginPath(); c.moveTo(12, 0); c.lineTo(-4, -10); c.lineTo(-4, 10); c.fill(); c.restore();
    c.fillStyle = 'rgba(8, 20, 34, 0.86)'; c.fillRect(x - W / 2, y - H / 2, W, H); c.strokeStyle = color; c.lineWidth = 2.5; c.strokeRect(x - W / 2, y - H / 2, W, H);
    c.fillStyle = color; c.font = `700 ${small ? 16 : 18}px sans-serif`; c.fillText(TIDE_SIGNS[is][0], x, y - H * .18); c.fillStyle = '#eef6ff'; c.font = `${small ? 13 : 14.5}px sans-serif`; c.fillText(TIDE_SIGNS[is][1], x, y + H * .23);
    c.restore(); return true;
  }

