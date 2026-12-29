  // =========================================================================
  // FAR OUT: the fourth, fifth and sixth place (D-20 to D-23). Put into src.html by pack.py. Their looks are in far/looks.js.
  // Each has its own entry in FAR: build() lays it out, step() runs its rules, hud() writes the second panel, aim() says where the sign points.
  // at(u, v): u to the right of the normal view, v up it, from the middle of the board. The board is a diamond there: |u| + |v| < 2087
  // =========================================================================
  const FAR_HALF = 1476, at = (u, v) => ({ x: (u - v) * Math.SQRT1_2, y: (-u - v) * Math.SQRT1_2 });
  const farSound = (name, k) => { if (sound.far) sound.far(name, k); };
  const FAR = {};
  // What the panel at the end says
  const L_END = { orbit: 'The yard came round to you, one dock after another, and the reactor went last. One weld is still glowing.', star: 'You cut the string, and the sun came down with its planets behind it. The golden bow is all that is left.', galaxy: 'It came in arms first. The three pale spots went last.' };

  // What all three share: things, food in places, roads, and the state the rest of the game expects
  function farLevel(level, timerEnabled, seed, start, zoom) {
    const rng = createRng(seed), objects = [], r0 = TUNING.HOLE_RADIUS_BY_TIER[0];
    const place = (kind, q, more) => { const o = { kind, id: objects.length + 1, x: q.x, y: q.y, z: 0, isBile: false, isBossAnchor: false, isBossVesicle: false, orbitAngle: 0, orbitDist: 0, state: 'idle', tipProgress: 0, tipAngle: 0, tipDirX: 0, tipDirY: 0,
      startX: 0, startY: 0, wobblePhase: rng() * 6.28, wobbleAmp: 0, phase: rng() * 6.28, heading: 0, turn: 0, swim: 0, lift: 0, tier: 1, radius: 12, height: 12, mass: 1.5, color: '#9fc4ff', highlight: '#dbe9ff', ...more }; objects.push(o); return o; };
    const free = (q, r) => Math.max(Math.abs(q.x), Math.abs(q.y)) < FAR_HALF - 40 - r && objects.every(o => Math.hypot(o.x - q.x, o.y - q.y) > (o.radius + r) * 1.1 + 6);
    const scatter = (kind, count, c, r, more) => { for (let i = 0, tries = 0; i < count && tries < 900; tries++) { const a = rng() * 6.283, d = Math.sqrt(rng()) * r, q = { x: c.x + Math.cos(a) * d, y: c.y + Math.sin(a) * d }; if (free(q, more.radius)) { place(kind, q, more); i++; } } };
    const road = (key, shape, speed, brings) => { // a closed loop, with small things riding on it
      const st = makeStream(key, 0, 0, 1, [0, 0, 0, 0], 1, speed, shape); st.ink = FAR[level].ink; const list = brings || [];
      list.forEach((more, i) => { if (more) { const along = (i + .5) / list.length * st.length, q = streamAt(st, along); place(more.kind, q, { ...more, stream: st, along, off: (rng() - .5) * 44 }); } }); return st; };
    const s = { level, far: {}, half: FAR_HALF, streams: [], places: [], bossHome: { x: 5e4, y: 5e4 }, timeElapsed: 0, timerEnabled, timeRemaining: TUNING.LEVEL_TIMER_SECONDS, status: 'playing', schools: [], steps: climb(FAR[level].CLIMB),
      player: { ...start, vx: 0, vy: 0, mass: 0, tier: 1, radius: r0, targetRadius: r0, rimPulse: 0, inMucus: false }, camera: { ...start, zoom: zoom || FAR[level].ZOOM[0] },
      boss: { x: 0, y: 0, z: 0, radius: 58, targetRadius: 58, height: 60, anchorsRemaining: 1, vesiclesRemaining: 0, state: 'aloft', tipProgress: 0, tipAngle: 0, tipDirX: 0, tipDirY: 0, startX: 0, startY: 0, pulsePhase: 0 },
      objects, mucusPatches: [], vessels: [], ripples: [], particles: [], trail: [], eatenCount: 0, totalEdible: 0, waypointPulse: 0 };
    return { s, rng, place, scatter, road, free, done() { s.totalEdible = objects.filter(o => !o.scenery).length + 1; return s; } };
  }
  function stepFar(s, dt) { FAR[s.level].step(s, dt); }
  const left = (s, f) => s.objects.reduce((n, o) => n + (o.state !== 'eaten' && f(o) ? 1 : 0), 0);
  function farBare(s, title, more, color) { const b = s.boss; b.state = 'vulnerable'; b.anchorsRemaining = 0; announce(s, title, more, color, 3); addRipple(s, b.x, b.y, b.radius * 1.3, color); sound.playAnchorSnap(); }

  // -------------------------------------------------------------------------
  // 4. THE LONG WAY ROUND. Squadrons fly round and round. Graze one and its path bends into two tight turns through the spot you touched;
  // whoever flies it comes through there in single file, twice, and then takes up the old round again.
  // -------------------------------------------------------------------------
  const ORBIT = FAR.orbit = {
    CLIMB: [0, 100, 380, 860, 1400], ZOOM: [1.08, .94, .80, .68], ink: '#5fb4ff',
    TURN: 262,          // World units from the spot you touched to the far end of each turn
    GRAZE: 34,          // How far beyond the rim of the pull a ship still feels it
    PACE: 1.13,         // The ships' pace against the full pace of a hole of their own size: chasing after them does not pay
    HOLD: 1,            // Time dilation keeps a bent path bent
    CROWN: at(0, 1455), RING: 176, ARC: 5.1, SECTIONS: 11, TOWED: 58, // the shipyard: where, how wide, how much of a full ring it is, its sections, and the room between them on the tow
    START: at(0, -1310), RIDE: 'The ring road carries you along', MARK: 'Crown', GULP: 1.6,
    last: s => 1 - left(s, o => o.berth !== undefined) / ORBIT.SECTIONS
  };
  // The bent path: a figure of eight that begins and ends in the middle, heading along +x at first. An even walk along it, once worked out
  const EIGHT = (() => {
    const raw = Array.from({ length: 721 }, (_, i) => { const t = Math.PI / 2 + i / 720 * Math.PI * 2, d = 1 + Math.sin(t) ** 2, x = Math.cos(t) / d, y = Math.sin(t) * Math.cos(t) / d, c = Math.SQRT1_2; return [-(x + y) * c, (x - y) * c]; });
    const far = [0]; for (let i = 1; i < 721; i++) far.push(far[i - 1] + Math.hypot(raw[i][0] - raw[i - 1][0], raw[i][1] - raw[i - 1][1]));
    const long = far[720], pts = []; for (let i = 0, j = 0; i <= 240; i++) { const d = i / 240 * long; while (j < 719 && far[j + 1] < d) j++; const f = (d - far[j]) / (far[j + 1] - far[j]); pts.push([raw[j][0] + (raw[j + 1][0] - raw[j][0]) * f, raw[j][1] + (raw[j + 1][1] - raw[j][1]) * f]); }
    return { long, pts };
  })();
  const eightAt = (B, r) => { const f = Math.max(0, Math.min(239.999, r / B.long * 240)), i = Math.floor(f), t = f - i, [a, b] = EIGHT.pts[i], [c, d] = EIGHT.pts[i + 1], x = (a + (c - a) * t) * B.size, y = (b + (d - b) * t) * B.size * B.side, cs = Math.cos(B.h), sn = Math.sin(B.h); return { x: B.x + x * cs - y * sn, y: B.y + x * sn + y * cs }; };
  const shipAt = (f, r) => { const B = f.bend; if (B && r >= 0 && r < B.long) return eightAt(B, r); const q = streamAt(f.way, B ? B.from + (r < 0 ? r : r - B.long) : r); return { x: q.x, y: q.y }; };

  FAR.orbit.build = timerEnabled => {
    const { s, rng, place, scatter, road, done } = farLevel('orbit', timerEnabled, 4041, ORBIT.START), objects = s.objects;
    const POD = { tier: 1, radius: 14, height: 14, mass: 2.6, color: '#cfe0ff', highlight: '#eaf2ff', alive: true }, DART = { tier: 2, radius: 23, height: 16, mass: 11, color: '#ffb46b', highlight: '#ffe2bd', alive: true }, TUG = { tier: 3, radius: 36, height: 24, mass: 28, color: '#ff9b62', highlight: '#ffe0c4', alive: true }, CARRIER = { tier: 4, radius: 58, height: 40, mass: 62, color: '#e8a0ff', highlight: '#f6e0ff', alive: true };
    const BOLT = { kind: 'bolt', tier: 1, radius: 12, height: 9, mass: 1.6 }, PANEL = { kind: 'panel', tier: 1, radius: 15, height: 9, mass: 1.9 }, TANK = { kind: 'tank', tier: 2, radius: 21, height: 24, mass: 5.4, color: '#9fe0d8', highlight: '#dcfffa' }, CRATE = { kind: 'dockcrate', tier: 3, radius: 32, height: 34, mass: 13, color: '#c7a0ff', highlight: '#efe0ff' };
    const S = ORBIT.START; place('planet', { x: S.x + at(118, 66).x, y: S.y + at(118, 66).y }, { tier: 1, radius: 25, height: 44, mass: 4, color: '#4f9fd0', highlight: '#bfe8ff', alwaysOn: true }); // the shore you came from, whole
    // Three rings, one above the other, that run into each other at the sides. Each carries things along
    const few = (n, f) => Array.from({ length: n }, (_, i) => f(i));
    s.streams = [road('orbit1', t => at(-Math.sin(t) * 985, -750 - Math.cos(t) * 560), 82, few(30, i => i % 7 === 6 ? null : i % 9 === 4 ? TANK : i % 2 ? BOLT : PANEL)), road('orbit2', t => at(Math.sin(t) * 985, -Math.cos(t) * 560), 82, few(26, i => i % 5 === 4 ? null : i % 3 === 1 ? TANK : i % 2 ? BOLT : PANEL)), road('orbit3', t => at(-Math.sin(t) * 930, 690 - Math.cos(t) * 520), 82, few(22, i => i % 5 === 4 ? null : i % 4 === 1 ? CRATE : TANK))];
    // Off the road, on the inside of its bends, and two stragglers at each crossing
    for (const [u, v, r, small, mid, big] of [[0, -1010, 210, 13, 0, 0], [-560, -760, 190, 11, 2, 0], [560, -760, 190, 11, 2, 0], [-640, -30, 190, 4, 5, 0], [640, -30, 190, 4, 5, 0], [0, -40, 230, 4, 4, 2], [-590, 640, 190, 0, 3, 4], [590, 640, 190, 0, 3, 4], [0, 640, 210, 0, 2, 4]]) {
      const c = at(u, v); s.places.push({ name: u < -99 ? v < -99 ? 'West Yard' : v < 99 ? 'West Station' : 'West Docks' : u > 99 ? v < -99 ? 'East Yard' : v < 99 ? 'East Station' : 'East Docks' : v < -99 ? 'Lower Orbit' : v < 99 ? 'Middle Orbit' : 'Upper Orbit', r: r + 60, ...c });
      scatter('panel', Math.ceil(small / 2), c, r, PANEL); scatter('bolt', Math.floor(small / 2), c, r, BOLT); scatter('tank', mid, c, r, TANK); scatter('dockcrate', big, c, r, CRATE);
    }
    for (const u of [-1, 1]) for (const v of [-375, 340]) for (const k of [-1, 1]) place('straggler', at(u * 752 + u * 96 * (k > 0), v + k * 62), v < 0 ? { tier: 1, radius: 16, height: 14, mass: 3, color: '#ffd9a0', highlight: '#fff0d0' } : { tier: 2, radius: 22, height: 18, mass: 7, color: '#ffd9a0', highlight: '#fff0d0' });
    // The squadrons: what flies, how many, the middle of its round, half its width and height, and which way
    const flights = s.far.flights = [], fly = (kind, n, [u, v], [w, h], dir, gap, look, more = {}) => {
      const way = makeStream('way' + flights.length, 0, 0, 1, [0, 0, 0, 0], 1, 0, t => at(u + Math.cos(t * dir) * w, v + Math.sin(t * dir) * h)), f = { way, gap, tier: look.tier, ships: [], bend: null, swept: 0, ink: look.color, pace: ORBIT.PACE * (TUNING.BASE_MOVE_SPEED + (look.tier - 1) * TUNING.SPEED_PER_TIER_BONUS), ...more }, d0 = (more.from || 0) * way.length;
      for (let i = 0; i < n; i++) { const d = d0 - i * gap, o = place(kind, streamAt(way, d), { ...look, flight: f, d, ox: 0, oy: 0 }); f.ships.push(o); } flights.push(f); return f; };
    const lone = fly('satellite', 1, [-235, -1165], [120, 92], 1, 0, { ...POD, radius: 15, mass: 3, color: '#ffffff', highlight: '#ffffff' }, { lone: true, from: .6 }); lone.pace = 150; // one satellite beside the lane where you start, with a white trail: the first one you will touch
    fly('pod', 6, [0, -690], [300, 150], 1, 46, POD, { from: .3 }); fly('pod', 6, [-800, -400], [250, 170], -1, 46, POD); fly('pod', 6, [800, -400], [250, 170], 1, 46, POD);
    fly('dart', 6, [-420, -330], [270, 150], 1, 62, DART); fly('dart', 6, [420, -330], [270, 150], -1, 62, DART, { from: .5 }); fly('dart', 6, [0, 250], [330, 140], 1, 62, DART);
    fly('twintug', 4, [-840, 330], [270, 180], 1, 92, TUG); fly('twintug', 4, [840, 330], [270, 180], -1, 92, TUG); fly('twintug', 4, [0, 860], [330, 150], -1, 92, TUG);
    fly('carrier', 2, [-420, 990], [270, 140], 1, 190, CARRIER); fly('carrier', 2, [420, 990], [270, 140], -1, 190, CARRIER);
    // The Crown: a shipyard curled round its reactor, open toward you, and one loose tug that flies round it
    const C = ORBIT.CROWN; Object.assign(s.boss, C, { radius: 56, targetRadius: 56, height: 70 });
    const tow = s.far.tow = fly('yardtug', 1, [0, 1395], [300, 240], 1, 0, { ...TUG, radius: 34, mass: 20, shut: true, quiet: true, color: '#ffd166' }, { tow: true });
    const yard = s.far.yard = few(ORBIT.SECTIONS, i => { const a = -ORBIT.ARC / 2 + i / (ORBIT.SECTIONS - 1) * ORBIT.ARC, q = at(Math.sin(a) * ORBIT.RING, Math.cos(a) * ORBIT.RING); return place('dock', { x: C.x + q.x, y: C.y + q.y }, { tier: 4, radius: 44, height: 52, mass: 44, shut: true, quiet: true, alive: true, heading: Math.atan2(-q.y, -q.x), color: '#b58cff', highlight: '#ffd9a8', berth: i }); });
    tow.tail = []; yard.forEach(o => { o.home = { x: o.x, y: o.y, a: o.heading }; });
    s.places.forEach(q => { q.near = 0; }); return done();
  };

  function bendFlight(s, f, o) { // o: the ship that was touched
    const q = shipAt(f, o.d), e = shipAt(f, o.d + 3), h = Math.atan2(e.y - q.y, e.x - q.x), size = ORBIT.TURN * (f.lone ? .62 : 1), long = EIGHT.long * size;
    const B = { x: q.x, y: q.y, h, size, long, from: ((o.d % f.way.length) + f.way.length) % f.way.length, side: 1, at: s.timeElapsed };
    const far = side => { B.side = side; const a = eightAt(B, long * .25), b = eightAt(B, long * .75); return Math.max(Math.abs(a.x), Math.abs(a.y), Math.abs(b.x), Math.abs(b.y)); }; B.side = far(1) <= far(-1) ? 1 : -1; // the way round that stays on the board
    const d0 = o.d; f.old = f.bend ? null : { at: s.timeElapsed };
    for (const p of [...f.ships, ...(f.tail || [])]) { p.d -= d0; const was = { x: p.x, y: p.y }; f.bend = B; const now = shipAt(f, p.d); if (p.state === 'idle') { p.ox = was.x - now.x; p.oy = was.y - now.y; } } // from here on d is counted from the spot
    f.bend = B; f.rested = 0; addRipple(s, q.x, q.y, 60, '#8fd0ff'); farSound('whistle', f.tier);
    s.far.bent = (s.far.bent || 0) + 1; if (s.far.bent === 1) announce(s, 'Its path bends', 'It comes back through where you touched it', '#cfe6ff', 3);
  }
  FAR.orbit.step = (s, dt) => {
    const p = s.player, F = s.far, b = s.boss, hold = s.power && s.power.key === 'time';
    for (const f of F.flights) {
      const crew = [...f.ships, ...(f.tail || [])].filter(o => o.state === 'idle'); if (!crew.length) { f.gone = true; f.bend = null; continue; }
      const go = f.pace * dt * Math.min(1, ...crew.map(o => frozenAt(p, o.x, o.y)));
      for (const o of [...f.ships, ...(f.tail || [])]) o.d += go; // (the gaps left by those that have gone stay)
      if (f.bend) {
        const B = f.bend; if (hold && ORBIT.HOLD) for (const o of crew) { if (o.d >= B.long) o.d -= B.long; }
        else if (crew.every(o => o.d >= B.long)) { for (const o of [...f.ships, ...(f.tail || [])]) o.d = B.from + o.d - B.long; f.bend = null; f.rested = 0; }
      }
      f.rested = (f.rested || 0) + dt; 
      for (const o of crew) {
        if (o.berth !== undefined && (o.wait -= dt) > 0) { const lag = shipAt(f, o.d); o.ox = o.home.x - lag.x; o.oy = o.home.y - lag.y; o.x = o.home.x; o.y = o.home.y; continue; } // still in the ring
        if (o.shut && o.berth !== undefined) { o.shut = o.quiet = false; farSound('latch', o.berth); addRipple(s, o.x, o.y, 40, '#ffb46b'); }
        const q = shipAt(f, o.d), e = shipAt(f, o.d + 6); const lag = Math.hypot(o.ox, o.oy), fade = lag ? 1 - Math.min(1, Math.min(3.4 * lag, 300) * dt / lag) : 0; o.ox *= fade; o.oy *= fade; o.x = q.x + o.ox; o.y = q.y + o.oy; const h = Math.atan2(e.y - q.y, e.x - q.x), off = turnTo(h - o.heading); o.turn = off; o.heading = turnTo(o.heading + off * (1 - Math.exp(-12 * dt)));
      }
      // Touched by the edge of the pull. Not again while the last of them is still on its way to the first turn
      if (f.tow && (p.tier < 4 || !F.yard.some(o => o.state === 'idle'))) { if (p.tier >= 4) for (const o of f.ships) o.shut = o.quiet = false; continue; }
      if (f.bend ? crew.some(o => o.d < f.bend.long * .5) || f.rested < 1.2 : f.rested < .8) continue;
      const near = p.radius * TUNING.PULL_RIM_MULTIPLIER + ORBIT.GRAZE, o = f.ships.find(o => o.state === 'idle' && Math.hypot(o.x - p.x, o.y - p.y) < near + o.radius); if (!o) continue;
      if (f.bend) { const B = f.bend; for (const q of [...f.ships, ...(f.tail || [])]) q.d = B.from + q.d - (q.d >= B.long ? B.long : 0); f.bend = null; } // touched again: the new turn starts from here
      if (f.tow && !f.tail.length) { // the tug takes the yard along, one section after the other
        const list = F.yard.filter(q => q.state === 'idle'), near_ = q => Math.hypot(q.x - o.x, q.y - o.y); if (near_(list[0]) > near_(list[list.length - 1])) list.reverse(); list.forEach((q, i) => { q.d = o.d - ORBIT.TOWED * (i + 1.4); q.wait = .15 + i * .16; q.ox = q.oy = 0; }); f.tail = list; announce(s, 'The yard comes off', 'Stay where it turns', '#ffd9a8', 3);
      }
      bendFlight(s, f, o);
    }
    if (b.state === 'aloft' && !F.yard.some(o => o.state !== 'eaten')) farBare(s, 'The reactor is bare', 'Swallow it', '#ffb46b');
  };
  FAR.orbit.hud = s => {
    const n = left(s, o => o.berth !== undefined), b = s.boss; say(bossBarEl.style, 'width', `${b.state === 'eaten' ? 0 : Math.max(8, Math.round(n / ORBIT.SECTIONS * 100))}%`); say(bossAnchorTextEl, 'textContent', b.state === 'eaten' ? 'Swallowed!' : `${n}/${ORBIT.SECTIONS} docks`);
    say(bossHintEl, 'textContent', b.state === 'eaten' ? 'One weld still glows' : n === 0 ? 'The reactor is bare: swallow it' : s.player.tier < 4 ? 'Graze a squadron and wait where it turns' : 'Graze the loose tug that circles it');
  };
  FAR.orbit.aim = s => s.player.tier < 4 ? null : s.boss.state === 'aloft' ? { to: s.far.tow.ships[0].state === 'idle' && Math.hypot(s.boss.x - s.player.x, s.boss.y - s.player.y) < 700 ? s.far.tow.ships[0] : s.boss, name: 'The Crown', more: 'Graze its loose tug', color: '#ffd166' } : { to: s.boss, name: 'The reactor', more: 'It fits now: swallow it', color: '#ffd166' };

  // -------------------------------------------------------------------------
  // 5. KITE SEASON. Every comet, moon and planet flies a tail on a string, away from the sun. Cross the string and whatever hangs beyond
  // comes reeling in, one behind the other, as far as it fits you. The bigger things hang nearer the head.
  // -------------------------------------------------------------------------
  const STAR = FAR.star = {
    CLIMB: [0, 125, 500, 1250, 1900], ZOOM: [1.08, .94, .8, .68], ink: '#ffc46b', RIDE: 'The gold dust carries you along', MARK: 'Sun', GULP: 2.3,
    START: at(-1560, 0), SUN: at(1715, 0), BOW: 1165, WIDE: 400, // the bow: how far along, and half its width
    REEL: 470,        // How fast a cut tail comes in
    CUT: .55,         // How close to a string counts as crossing it, in hole radii
    PLANETS: 5,
    last: s => s.boss.state === 'eaten' ? 1 : 1 - s.far.kites[0].beads.filter(o => o.state === 'idle').length / (STAR.PLANETS + 1)
  };
  // Where a kite's tail hangs, d units from its head. The bow's string is held at both ends and only trembles
  const tailAt = (K, d) => { const w = K.sun ? Math.sin(d / K.long * Math.PI) * 9 * Math.sin(K.clock * 1.6 + d * .012) : (7 + d * .055) * Math.sin(d * .0105 - K.clock * 1.15 + K.phase), sway = K.sun ? 0 : 9 * Math.sin(K.clock * .6 + K.phase); return { x: K.x + K.dx * d - K.dy * (w + sway), y: K.y + K.dy * d + K.dx * (w + sway) }; };

  FAR.star.build = timerEnabled => {
    const { s, rng, place, scatter, road, free, done } = farLevel('star', timerEnabled, 5051, STAR.START), few = (n, f) => Array.from({ length: n }, (_, i) => f(i));
    const ICE = { kind: 'ice', tier: 1, radius: 13, height: 12, mass: 1.8, color: '#bfe9ff', highlight: '#f0fbff' }, COMET = { kind: 'comet', tier: 2, radius: 22, height: 20, mass: 8, color: '#8fd8ff', highlight: '#eafaff' }, MOON = { kind: 'moon', tier: 3, radius: 36, height: 40, mass: 21, color: '#e9dcc8', highlight: '#fff6e6' }, SHARD = { kind: 'shard', tier: 3, radius: 31, height: 24, mass: 15, color: '#d9a7ff', highlight: '#f5e6ff' }, ROCK = { kind: 'asteroid', tier: 3, radius: 30, height: 28, mass: 13, color: '#c98f7a', highlight: '#f0cdbd' }, WORLD = { kind: 'world', tier: 4, radius: 56, height: 80, mass: 58, color: '#7fc7a8', highlight: '#dff5e8' };
    const S = STAR.START, q0 = at(112, 70); place('crownring', { x: S.x + q0.x, y: S.y + q0.y }, { tier: 1, radius: 26, height: 30, mass: 4, color: '#8f7be0', highlight: '#ffb46b', alwaysOn: true }); // the shipyard you came from, with its glowing weld
    const mix = (n, pattern) => few(n, i => ({ i: ICE, c: COMET, r: ROCK, '-': null })[pattern[i % pattern.length]]);
    s.streams = [road('dust1', t => at(-1050 + Math.cos(t) * 545, -Math.sin(t) * 215), 86, mix(24, 'ii-iic-i')), road('dust2', t => at(-90 + Math.cos(t) * 440, Math.sin(t) * 230), 86, mix(20, 'ic-iic-c')), road('dust3', t => at(720 + Math.cos(t) * 395, -Math.sin(t) * 235), 86, mix(18, 'c-rcc-cr'))]; for (const st of s.streams) st.pave = 'starRoad';
    // The kites. beads: from the head outward, [what, how many, how far apart]
    const kites = s.far.kites = [], kite = (head, [u, v], lean, beads) => {
      const c = at(u, v), sun = STAR.SUN, away = Math.atan2(c.y - sun.y, c.x - sun.x) + lean, K = { x: c.x, y: c.y, dx: Math.cos(away), dy: Math.sin(away), phase: rng() * 6.28, clock: rng() * 9, beads: [], reel: [] };
      const big = head.kind === 'comet' ? 1.12 : 1, h = place('', c, { ...head, kind: head.name || head.kind + 'Kite', radius: head.radius * big, mass: head.mass * 1.15, alive: true, heading: away + Math.PI, kite: K }); K.head = h; let d = h.radius + 14;
      for (const [what, n, gap] of beads) for (let i = 0; i < n; i++) { d += gap * .5; const o = place(what.kind, tailAt(K, d), { ...what, kite: K, d, alive: true, heading: rng() * 6.28 }); K.beads.push(o); d += gap * .5; } K.long = d + 12; kites.push(K); return K; };
    // The Sun Kite comes first in the list: a golden bow, five planets on its string, and the sun
    { const b = s.boss, sun = STAR.SUN, c = at(STAR.BOW, 0), long = Math.hypot(sun.x - c.x, sun.y - c.y); Object.assign(b, sun, { radius: 108, targetRadius: 108, height: 170 });
      const K = { sun: true, x: c.x, y: c.y, dx: (sun.x - c.x) / long, dy: (sun.y - c.y) / long, phase: 0, clock: 0, beads: [], reel: [], long, tied: true }; for (let i = 0; i < STAR.PLANETS; i++) { const d = 62 + i * 84; K.beads.push(place('', tailAt(K, d), { ...WORLD, kind: 'sunworld', radius: 40 + (i % 2) * 6, mass: 42, kite: K, d, alive: true, shut: true, quiet: true, heading: i })); } kites.push(K); }
    kite(COMET, [-1255, 205], .95, [[ICE, 9, 40]]); kite(COMET, [-1010, -395], -.25, [[ICE, 9, 40]]); kite(COMET, [-830, 400], .3, [[ICE, 9, 40]]);
    kite(MOON, [-330, 455], .05, [[COMET, 5, 66], [ICE, 4, 42]]); kite(MOON, [-420, -455], -.05, [[COMET, 5, 66], [ICE, 4, 42]]); kite(MOON, [130, 20], .1, [[COMET, 5, 66]]);
    kite(WORLD, [330, 640], -.1, [[MOON, 4, 100], [COMET, 3, 66]]); kite(WORLD, [420, -640], .1, [[MOON, 4, 100], [COMET, 3, 66]]); kite(WORLD, [960, -10], .06, [[MOON, 4, 98]]);
    kite({ ...WORLD, name: 'giantKite', radius: 64, height: 90, mass: 78 }, [840, 800], .05, [[SHARD, 7, 84]]);
    // Loose ice, comets and rocks between them
    for (const [u, v, r, ice, comet, rock, name] of [[-1330, -110, 150, 9, 0, 0, 'First Frost'], [-1080, 0, 130, 9, 0, 0, 'Ice Meadow'], [-640, -170, 150, 5, 2, 0, 'Comet Lane'], [-640, 190, 150, 5, 2, 0, 'Kite Field'], [-60, -330, 190, 2, 5, 1, 'Lower Drift'], [0, 330, 170, 2, 5, 1, 'Upper Drift'], [-60, 930, 220, 0, 4, 4, 'High Rocks'], [40, -950, 230, 0, 4, 4, 'Low Rocks'], [760, -420, 190, 0, 3, 4, 'Moon Yard'], [700, 420, 170, 0, 3, 4, 'Ringed Reach'], [1010, -760, 150, 0, 1, 4, 'Far Rocks']]) {
      const c = at(u, v); s.places.push({ name, r: r + 70, ...c }); scatter('ice', ice, c, r, ICE); scatter('comet', comet, c, r, COMET); scatter('asteroid', rock, c, r, ROCK); }
    return done();
  };

  const onString = (a, b, p) => { const dx = b.x - a.x, dy = b.y - a.y, l = dx * dx + dy * dy || 1, t = Math.max(0, Math.min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / l)); return Math.hypot(a.x + dx * t - p.x, a.y + dy * t - p.y); };
  // What hangs beyond the cut comes in as far as it fits; what is too big stays where it is, and whatever is behind it is let go past it
  function cutKite(s, K, from) {
    const p = s.player, tail = K.beads.filter(o => o.state === 'idle' && o.d >= from), stuck = tail.reduce((n, o, i) => o.tier > bite(p) ? i + 1 : n, 0), loose = tail.slice(stuck); if (!loose.length) return false;
    K.beads = K.beads.filter(o => !loose.includes(o)); let far = 0, last = { x: p.x, y: p.y }; const path = [last];
    for (const o of loose) { far += Math.hypot(o.x - last.x, o.y - last.y); last = { x: o.x, y: o.y }; path.push(last); Object.assign(o, { reel: far, kite: null, shut: false, quiet: false, due: true }); } // due: what was let go of comes in, even if Event horizon ends on the way
    s.far.reels.push({ path, of: loose, sun: K.sun }); return loose.length;
  }
  const alongReel = (path, d) => { for (let i = 1; i < path.length; i++) { const a = path[i - 1], b = path[i], l = Math.hypot(b.x - a.x, b.y - a.y); if (d <= l) return { x: a.x + (b.x - a.x) * d / (l || 1), y: a.y + (b.y - a.y) * d / (l || 1) }; d -= l; } return path[path.length - 1]; };

  FAR.star.step = (s, dt) => {
    const p = s.player, F = s.far, b = s.boss, now = s.timeElapsed; F.reels = F.reels || [];
    for (const K of F.kites) {
      K.clock += dt * frozenAt(p, K.head ? K.head.x : K.x, K.head ? K.head.y : K.y);
      if (K.head && K.head.state !== 'idle') { K.head = null; if (cutKite(s, K, 0)) farSound('cut', 2); } // the head is gone: so is what held the string
      if (K.head) { const q = tailAt(K, 0); K.head.x = q.x; K.head.y = q.y; }
      K.beads = K.beads.filter(o => o.state === 'idle'); for (const o of K.beads) { const q = tailAt(K, o.d); o.x = q.x; o.y = q.y; o.heading += dt * .3; }
      if (K.sun) { // the bow itself has to be crossed
        if (!K.tied || p.tier < 4) continue; const u = (p.x - p.y) * Math.SQRT1_2, v = (-p.x - p.y) * Math.SQRT1_2; if (Math.abs(v) > STAR.WIDE + 40 || Math.abs(u - STAR.BOW + bowBend(v)) > p.radius * .9) continue;
        K.tied = false; cutKite(s, K, 0); const R = F.reels[F.reels.length - 1], l = R.path[R.path.length - 1]; R.path.push({ x: b.x, y: b.y }); b.reel = R.of[R.of.length - 1].reel + Math.hypot(b.x - l.x, b.y - l.y); R.boss = b; F.cutAt = now;
        announce(s, 'The string is cut', 'Here come the planets, and the sun behind them', '#ffd166', 3.4); farSound('cut', 3); addRipple(s, p.x, p.y, 120, '#ffd166'); continue;
      }
      if (now < (K.rest || 0) || !K.beads.length) continue; let a = K.head || { ...tailAt(K, 0), d: 0 }, cut = -1;
      for (const o of K.beads) { if (onString(a, o, p) < p.radius * STAR.CUT) { cut = a.d === undefined ? 0 : a.d + .01; break; } a = o; }
      if (cut < 0) continue; K.rest = now + 1; const n = cutKite(s, K, cut); farSound('cut', K.head ? K.head.tier - 2 : 1); addRipple(s, p.x, p.y, 46, '#ffe0a0');
      if (n && !F.told) { F.told = true; announce(s, 'The tail comes loose', 'It reels in along its string', '#ffe0a0', 3); }
    }
    // Reeling in: along the string to where it was cut, and from there after the hole
    for (const R of F.reels) {
      R.gone = (R.gone || 0) + STAR.REEL * dt; const spot = R.path[0], follow = d => { if (d >= 0) return alongReel(R.path, d); const dx = p.x - spot.x, dy = p.y - spot.y, l = Math.hypot(dx, dy) || 1, k = Math.min(1, -d / l); return { x: spot.x + dx * k, y: spot.y + dy * k }; };
      for (const o of R.of) if (o.state === 'idle') { const q = follow(o.reel - R.gone); o.x = q.x; o.y = q.y; o.heading += dt * 3; }
      if (R.boss && b.state !== 'tipping' && b.state !== 'eaten') { const q = follow(b.reel - R.gone * .8); b.x = q.x; b.y = q.y; if (b.state === 'aloft' && Math.hypot(b.x - p.x, b.y - p.y) < p.radius * 3) { b.state = 'vulnerable'; b.anchorsRemaining = 0; } }
    }
    F.reels = F.reels.filter(R => R.of.some(o => o.state === 'idle') || R.boss && b.state !== 'eaten' && b.state !== 'tipping');
  };
  const bowBend = v => 90 * (v / STAR.WIDE) ** 2; // the bow is bent back at its tips
  FAR.star.hud = s => {
    const b = s.boss, n = s.objects.filter(o => o.kind === 'sunworld' && o.state !== 'eaten').length; say(bossBarEl.style, 'width', `${b.state === 'eaten' ? 0 : Math.max(8, Math.round((n + 1) / (STAR.PLANETS + 1) * 100))}%`); say(bossAnchorTextEl, 'textContent', b.state === 'eaten' ? 'Swallowed!' : n ? `${n} planets + sun` : 'Only the sun');
    say(bossHintEl, 'textContent', b.state === 'eaten' ? 'Your rim is gold' : !s.far.kites[0].tied ? 'Hold still: it is coming to you' : s.player.tier < 4 ? 'The big ones hang nearest the head' : 'Cross the golden bow');
  };
  FAR.star.aim = s => { if (s.player.tier < 4 || s.boss.state !== 'aloft') return null; if (!s.far.kites[0].tied) return false; const v = Math.max(-200, Math.min(200, (-s.player.x - s.player.y) * Math.SQRT1_2)); return { to: at(STAR.BOW - bowBend(v), v), name: 'The Sun Kite', more: 'Cross its golden bow', color: '#ffd166' }; };

  // -------------------------------------------------------------------------
  // 6. THREE PALE SPOTS. Shoals of stars swim inside rings of light. Touch the pearl on a ring and its current sweeps you round; back at the
  // pearl the net closes, and everything inside that fits you comes in. The two arms of the galaxy lead up to three pale spots, and to what they are on.
  // -------------------------------------------------------------------------
  const GALAXY = FAR.galaxy = {
    CLIMB: [0, 120, 470, 1250, 1900], ZOOM: [1.08, .94, .8, .68], ink: '#7fe8dc', RIDE: 'The milky road carries you along', MARK: 'Spots', GULP: 5.2, REST: 7600,
    START: at(0, -1690), BEAST: at(0, 930), EYE: at(0, 1010), REACH: 640, // where the creature lies, and how far its arms go
    NEAR: 800,        // It shows itself to a full-grown hole this close to it
    LAP: 1.5,         // Seconds a lap takes, and one more for every 260 units of the ring's radius
    PEARL: 20,        // How near the rim of the hole has to come to a pearl
    FLEE: [0, 150, 135, 95, 60], // How fast a star gets out of the hole's way, by size: catching them by hand is slower than the net, not hopeless
    SHOW: { reveal: 3.4, breath: 2.6, beats: 2.3 }, // seconds: its outline lights up, it breathes, and nothing happens for a moment
    last: s => s.boss.state === 'eaten' ? 1 : { play: .15, reveal: .4, breath: .55, beats: .65, lap: .8, swallow: .8 + .2 * Math.min(1, s.boss.tipProgress) }[s.far.phase] // (it fills up while the creature comes in)
  };
  const SPOTS = [at(-118, 948), at(0, 992), at(118, 948)]; // in a row, a little bent, as on the creature's back
  const ringAt = (R, a) => ({ x: R.x + Math.cos(a) * R.r, y: R.y + Math.sin(a) * R.r });

  FAR.galaxy.build = timerEnabled => {
    const { s, rng, place, scatter, road, done } = farLevel('galaxy', timerEnabled, 6061, GALAXY.START), F = s.far, few = (n, f) => Array.from({ length: n }, (_, i) => f(i));
    const SUN = { kind: 'sunlet', tier: 1, radius: 13, height: 16, mass: 2.1, color: '#fff0c4', highlight: '#fffbe8' }, PAIR = { kind: 'pair', tier: 2, radius: 22, height: 22, mass: 8, color: '#8fd8ff', highlight: '#eafaff' }, CLUSTER = { kind: 'cluster', tier: 3, radius: 34, height: 40, mass: 23, color: '#ffc8ea', highlight: '#fff0fa' }, NEBULA = { kind: 'nebula', tier: 4, radius: 56, height: 74, mass: 60, color: '#9f8cff', highlight: '#e9e2ff' };
    const S = GALAXY.START, q0 = at(0, 92); place('system', { x: S.x + q0.x, y: S.y + q0.y }, { tier: 1, radius: 27, height: 30, mass: 4, color: '#ffc04a', highlight: '#fff0c4', alwaysOn: true }); // the solar system you came from, with its bow
    // The two arms: long bent loops, up one side of the galaxy and back along it
    const arm = side => t => { const a = (71 - 57 * Math.cos(t)) * Math.PI / 180, r = 985 + 205 * Math.sin(t); return at(side * Math.sin(a) * r, -270 - Math.cos(a) * r); };
    const mix = (n, pattern) => few(n, i => ({ s: SUN, p: PAIR, c: CLUSTER, '-': null })[pattern[i % pattern.length]]);
    s.streams = [road('milk1', arm(-1), 92, mix(40, 'ss-sp-s-pc')), road('milk2', arm(1), 92, mix(40, 'ss-sp-s-pc'))]; for (const st of s.streams) st.pave = 'galaxyRoad';
    // The rings: where, how wide, and what swims inside them
    const rings = F.rings = [], ring = (u, v, r, suns, pairs, clusters, nebulae, name) => {
      const c = at(u, v), way = Math.atan2(S.y - c.y, S.x - c.x), R = { ...c, r, a: way + (u < 0 ? -.35 : u > 0 ? .35 : 0), turn: u < 0 ? 1 : -1, clock: rng() * 9, closed: 0, id: rings.length }; R.pearl = ringAt(R, R.a);
      const list = [...few(nebulae, () => NEBULA), ...few(clusters, () => CLUSTER), ...few(pairs, () => PAIR), ...few(suns, () => SUN)], most = r - 24; let used = 0; const area = list.reduce((n, q) => n + (q.radius + 5) ** 2, 0);
      list.forEach((q, i) => { used += (q.radius + 5) ** 2 / 2; const d = Math.min(most - q.radius, Math.sqrt(used / area) * most), a = i * 2.39996 + rng() * .3; used += (q.radius + 5) ** 2 / 2; place(q.kind, { x: c.x + Math.cos(a) * d, y: c.y + Math.sin(a) * d }, { ...q, ring: R, d, a, alive: true, ox: 0, oy: 0, heading: a }); });
      s.places.push({ name, r: r + 40, ...c }); rings.push(R); return R; };
    ring(0, -1330, 128, 12, 0, 0, 0, 'First Light');
    for (const k of [-1, 1]) { const n = (l, r) => k < 0 ? l : r;
      ring(k * 545, -1060, 126, 11, 2, 0, 0, n('West Shallows', 'East Shallows')); ring(k * 905, -640, 130, 6, 5, 0, 0, n('Western Shoal', 'Eastern Shoal')); ring(k * 975, -90, 134, 3, 5, 3, 0, n('Western Bend', 'Eastern Bend'));
      ring(k * 480, -560, 150, 6, 6, 1, 0, n('Lantern Bay', 'Lantern Sound')); ring(k * 520, -80, 162, 0, 6, 4, 0, n('Pearl Deep', 'Pearl Sound')); ring(k * 1090, 560, 165, 0, 4, 4, 1, n('Western Reach', 'Eastern Reach')); }
    ring(0, -830, 140, 7, 4, 0, 0, 'The Narrows'); ring(0, -330, 176, 0, 4, 5, 1, 'The Dark Gulf');
    // And stars on their own, between them
    for (const [u, v, r, suns, pairs, clusters, nebulae] of [[-215, -1420, 130, 7, 0, 0, 0], [215, -1420, 130, 7, 0, 0, 0], [0, -1090, 110, 6, 0, 0, 0], [-270, -960, 120, 5, 1, 0, 0], [270, -960, 120, 5, 1, 0, 0], [-700, -330, 130, 3, 3, 0, 0], [700, -330, 130, 3, 3, 0, 0], [-250, -560, 90, 3, 2, 0, 0], [250, -560, 90, 3, 2, 0, 0], [-270, -90, 90, 0, 3, 1, 0], [270, -90, 90, 0, 3, 1, 0], [-1290, 60, 150, 0, 4, 2, 0], [1290, 60, 150, 0, 4, 2, 0], [-780, 330, 120, 0, 2, 2, 1], [780, 330, 120, 0, 2, 2, 1], [0, 60, 150, 0, 3, 2, 1]]) {
      const c = at(u, v); scatter('sunlet', suns, c, r, SUN); scatter('pair', pairs, c, r, PAIR); scatter('cluster', clusters, c, r, CLUSTER); scatter('nebula', nebulae, c, r, NEBULA); }
    // What the arms lead to. Its ring goes round the three spots; nothing swims in it
    const B = GALAXY.BEAST, own = F.own = { ...B, id: rings.length, r: 300, a: Math.atan2(S.y - B.y, S.x - B.x), turn: 1, clock: 0, closed: 0, beast: true }; own.pearl = ringAt(own, own.a); own.a0 = own.a;
    Object.assign(s.boss, B, { radius: 150, targetRadius: 150, height: 90 }); Object.assign(F, { phase: 'play', since: 0, lap: null, nets: 0 }); return done();
  };

  const fitsIn = (s, R) => R.beast ? s.far.phase === 'lap' && s.boss.state === 'aloft' : s.objects.some(o => o.ring === R && o.state === 'idle' && !o.net && eatable(s.player, o));
  // Being swept round. A push toward or away from the middle, or a click somewhere off the ring, lets go of it
  FAR.galaxy.steer = (s, vx, vy, speed, dt) => {
    const F = s.far, L = F.lap, p = s.player; if (F.phase === 'swallow') return [0, 0]; if (!L) return [vx, vy]; const R = L.R, out = Math.atan2(p.y - R.y, p.x - R.x), v = Math.hypot(vx, vy), t = input.targetWorld;
    let away = false; if (!v) L.free = true; else if (t && !input.pointerDown) { if (Math.abs(Math.hypot(t.x - R.x, t.y - R.y) - R.r) > 60) away = true; else input.targetWorld = null; }
    else { const h = Math.atan2(vy, vx); if (!L.free && !input.pointerDown && Math.abs(turnTo(h - L.held)) > 1) L.free = true; if (L.free && Math.abs(Math.cos(h - out)) > .82) L.push = (L.push || 0) + dt; else L.push = 0; away = L.push > .28; }
    if (away) { F.lap = null; R.rest = 1.1; farSound('pop', -2); return [vx, vy]; }
    const long = GALAXY.LAP + R.r / 260, soft = Math.min(1, (L.t + dt) / .35); L.t += dt; L.arc = Math.min(Math.PI * 2, L.arc + dt * Math.PI * 2 / long * (.35 + .65 * soft));
    const q = ringAt(R, R.a + L.dir * L.arc), k = 1 - soft * soft * (3 - 2 * soft); q.x += L.ox * k; q.y += L.oy * k;
    p.vx = (q.x - p.x) / dt; p.vy = (q.y - p.y) / dt; return [p.vx, p.vy]; // (both the same, so that nothing eases it off the ring)
  };
  function closeNet(s, L) {
    const F = s.far, R = L.R, p = s.player, a = R.a + L.dir * Math.PI / 2, out = L.dir * 190; F.lap = null; R.rest = 2.4; R.closed = s.timeElapsed; F.nets++; F.shut = { R, at: s.timeElapsed }; p.vx = Math.cos(a) * 190; p.vy = Math.sin(a) * 190; farSound('pop', 1);
    if (R.beast) { const b = s.boss; b.state = 'tipping'; b.tipProgress = 0; b.startX = b.x; b.startY = b.y; F.phase = 'swallow'; p.vx = p.vy = 0; input.targetWorld = null; farSound('swallow'); addRipple(s, p.x, p.y, 200, '#dffcf4'); return; }
    const got = s.objects.filter(o => o.ring === R && o.state === 'idle' && eatable(p, o)); got.forEach((o, i) => { o.net = { t: 0, long: .55 + .5 * i / got.length, x: o.x, y: o.y, ring: R }; o.ring = null; });
    addRipple(s, R.x, R.y, R.r * .7, '#aef5e8'); if (F.nets === 1) announce(s, 'The net closes', `All ${got.length} come in at once`, '#c9fff2', 2.6); else showToast(`${got.length} in one net`);
  }
  function showBeast(s, dt) { // from the first line of light to the lit pearl. You can go on moving and eating all the while
    const F = s.far, p = s.player, b = s.boss; F.since += dt; const next = phase => { F.phase = phase; F.since = 0; if (phase !== 'lap') farSound(phase); };
    if (F.phase === 'play') { if (p.tier >= 4 && !F.lap && Math.hypot(p.x - b.x, p.y - b.y) < GALAXY.NEAR) { next('reveal'); announce(s, 'Three pale spots', '', '#eafff8', 3); } }
    else if (F.phase === 'reveal') { if (F.since > GALAXY.SHOW.reveal) next('breath'); }
    else if (F.phase === 'breath') { if (F.since > GALAXY.SHOW.breath) next('beats'); }
    else if (F.phase === 'beats' && F.since > GALAXY.SHOW.beats) { next('lap'); farSound('lap'); const R = F.own, a = Math.atan2(p.y - R.y, p.x - R.x); R.a = a; R.pearl = ringAt(R, a); if (Math.hypot(R.pearl.x - p.x, R.pearl.y - p.y) < 130) { R.a = a + .7; R.pearl = ringAt(R, R.a); } } // the pearl lights on the side where you are
  }
  FAR.galaxy.step = (s, dt) => {
    const p = s.player, F = s.far, b = s.boss; if (b.state === 'tipping') { F.since += dt; return; } showBeast(s, dt);
    // The stars: each shoal goes round inside its ring, gets out of the way of the hole, and huddles up once the net is being drawn
    const drawn = F.lap ? F.lap.arc / (Math.PI * 2) : 0;
    for (const R of F.rings) { R.clock += dt * frozenAt(p, R.x, R.y); if (R.rest > 0) R.rest -= dt; } if (F.own.rest > 0) F.own.rest -= dt; // (the last ring too: let go of, it takes the hole back a moment later)
    for (const o of s.objects) {
      if (o.state !== 'idle') continue;
      if (o.net && !eatable(p, o)) { o.back = { t: 0, x: o.x, y: o.y }; o.ring = o.net.ring; o.net = null; o.ox = o.oy = 0; } // Event horizon ended while it was coming in: it swims back to its ring
      if (o.net) { const n = o.net; n.t += dt; const k = Math.min(1, n.t / n.long), e = k * k * (3 - 2 * k), dx = n.x - p.x, dy = n.y - p.y, a = 1.5 * e, c = Math.cos(a), d = Math.sin(a); o.x = p.x + (dx * c - dy * d) * (1 - e); o.y = p.y + (dx * d + dy * c) * (1 - e); o.heading += dt * 7; continue; }
      const R = o.ring; if (!R) { if (!o.stream && o.kind !== 'system') o.heading += dt * .5 * frozenAt(p, o.x, o.y); continue; }
      const ice = frozenAt(p, o.x, o.y), mine = F.lap && F.lap.R === R, a = o.a + R.turn * R.clock * .34, d = o.d * (1 - (mine ? .3 * drawn : 0)) + 4 * Math.sin(R.clock * 1.7 + o.phase); let x = R.x + Math.cos(a) * d, y = R.y + Math.sin(a) * d;
      if (o.back) { const k = soft01(o.back.t += dt / .9), bx = o.back.x + (x - o.back.x) * k, by = o.back.y + (y - o.back.y) * k; o.heading = Math.atan2(by - o.y, bx - o.x); o.x = bx; o.y = by; if (k >= 1) o.back = null; continue; }
      const dx = x + o.ox - p.x, dy = y + o.oy - p.y, l = Math.hypot(dx, dy) || 1, reach = p.radius * 1.3 + o.radius + 34, scared = !mine && !eatable(p, o) ? 0 : l < reach ? 1 - l / reach : 0, step = GALAXY.FLEE[o.tier] * ice * dt;
      if (scared) { o.ox += dx / l * step * Math.min(1, scared * 4); o.oy += dy / l * step * Math.min(1, scared * 4); } else if (ice > .2) { const k = Math.exp(-1.1 * dt * ice); o.ox *= k; o.oy *= k; }
      x += o.ox; y += o.oy; const ex = x - R.x, ey = y - R.y, e = Math.hypot(ex, ey), most = R.r - 8 - o.radius * .6; if (e > most) { x = R.x + ex / e * most; y = R.y + ey / e * most; o.ox = x - (R.x + Math.cos(a) * d); o.oy = y - (R.y + Math.sin(a) * d); }
      const h = Math.hypot(x - o.x, y - o.y) > 1e-3 ? Math.atan2(y - o.y, x - o.x) : o.heading; o.heading = turnTo(o.heading + turnTo(h - o.heading) * (1 - Math.exp(-6 * dt))); if (ice > .02) { o.x = x; o.y = y; }
    }
    // Touching a pearl, and coming back to it
    if (F.lap) { if (F.lap.arc >= Math.PI * 2 - 1e-6) closeNet(s, F.lap); return; }
    for (const R of F.phase === 'lap' ? [F.own, ...F.rings] : F.rings) {
      if (R.rest > 0 || Math.hypot(p.x - R.pearl.x, p.y - R.pearl.y) > p.radius + GALAXY.PEARL || !fitsIn(s, R)) continue;
      const a = R.a, cross = Math.cos(a) * p.vy - Math.sin(a) * p.vx, going = Math.hypot(p.vx, p.vy); F.lap = { R, arc: 0, t: 0, dir: Math.abs(cross) > going * .25 && going > 20 ? Math.sign(cross) : -R.turn, ox: p.x - R.pearl.x, oy: p.y - R.pearl.y, held: Math.atan2(p.vy, p.vx), free: false };
      if (!input.pointerDown) input.targetWorld = null; farSound('pop', 0); if (!F.told) { F.told = true; announce(s, 'Its current has you', 'Once round, and the net closes', '#c9fff2', 2.4); } break;
    }
  };
  // What the camera looks at, and how far out, while the creature shows itself; and at the very end, the hole with the three specks in it
  const beastZoom = () => Math.min(canvasW / (GALAXY.REACH * 2.35), canvasH / (GALAXY.REACH * 1.75)) / ISO_SCALE;
  FAR.galaxy.focus = s => {
    const F = s.far, p = s.player, b = s.boss; if (F.phase === 'play') { F.zoom = 0; return p; } F.zoom = Math.min(GALAXY.ZOOM[3], beastZoom()); F.still = F.phase !== 'lap';
    const c = GALAXY.EYE, far = Math.hypot(p.x - GALAXY.BEAST.x, p.y - GALAXY.BEAST.y), k = soft01((far - 560) / 500); if (F.phase === 'lap' && k > .6) F.still = false; return { x: c.x + (p.x - c.x) * k, y: c.y + (p.y - c.y) * k };
  };
  FAR.galaxy.after = (s, dt) => { const F = s.far, p = s.player, c = s.camera; if (F.phase !== 'specks') { F.phase = 'specks'; F.since = 0; farSound('specks'); setTimeout(() => { if (state === s) farSound('host'); }, 5600); } F.since += dt; const k = 1 - Math.exp(-1.5 * dt), z = 1.5; p.targetRadius = 78; p.radius += (p.targetRadius - p.radius) * k; c.x += (p.x - c.x) * k; c.y += (p.y - c.y) * k; c.zoom += (z - c.zoom) * k; };
  FAR.galaxy.hud = s => {
    const F = s.far, b = s.boss; say(bossBarEl.style, 'width', `${b.state === 'eaten' ? 0 : b.state === 'tipping' ? Math.round((1 - b.tipProgress) * 100) : 100}%`); say(bossAnchorTextEl, 'textContent', b.state === 'eaten' ? 'Swallowed!' : F.nets === 1 ? '1 net closed' : `${F.nets} nets closed`);
    say(bossHintEl, 'textContent', b.state === 'eaten' ? 'Three pale specks are left' : b.state === 'tipping' ? 'It is coming in' : F.phase === 'lap' ? 'Its own pearl is lit: once round the spots' : F.phase !== 'play' ? 'It has been here all along' : s.player.tier < 4 ? 'Touch a lit pearl and ride its ring round' : 'Go up to the three pale spots');
  };
  FAR.galaxy.aim = s => s.player.tier < 4 ? null : s.far.phase === 'play' ? { to: s.boss, name: 'Three pale spots', more: 'Go and see what they are', color: '#d8fff4' } : s.far.phase === 'lap' ? { to: s.far.own.pearl, name: 'The pearl', more: 'Once round the three spots', color: '#d8fff4' } : false;
