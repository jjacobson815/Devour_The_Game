  // =========================================================================
  // THE LAST TIDE (first test): the hole's gravity pulls the sea. Nothing here is a fluid: there is one height of the water for each
  // small square of the board. It rises near the hole, spreads from square to square over whatever lies lower than it, and drains
  // back when the hole has gone. Things float where the water is deep enough, and lie stranded where it is not.
  // =========================================================================
  const TIDE = {
    N: 128, HALF: 720,             // The board as squares: so many a side, over so many world units either way from the middle
    PULL: 32,                      // How high the water rises at the hole. The sandbar is about 14 high
    REACH: 190,                    // How far round the hole it rises: at this distance a third of PULL is left
    SEA_NEAR: 55, SEA_FAR: 250,    // Up to the first distance from the sea the hole pulls fully, from the second on not at all: there is no water near enough
    RISE: 5, FALL: 1.1,            // How quickly the water follows, per second, up and down
    SPREAD: 6, STEP_UP: 3,         // How quickly it takes the next dry square. A higher STEP_UP makes its front slower
    SEEP: 5,                       // World units/sec that a pool cut off from the sea sinks away
    DRAUGHT: 5,                    // Water this deep floats a thing
    DRIFT: 115,                    // World units/sec at which floating things come to the hole, where it pulls strongly enough
    TILT: 0.3,                     // Radians a stranded boat leans over
    ZOOM: 0.8,
    LIFE: 1.0                      // Heights as drawn
  };
  const across = (x, y) => (x - y) * Math.SQRT1_2, inland = (x, y) => -(x + y) * Math.SQRT1_2; // along the beach, and from the sea up the land

  // The lay of the land: the height of the ground, with the calm sea at 0
  function landAt(x, y) {
    const v = across(x, y), d = inland(x, y) + 16 * Math.sin(v * .012 + .6) + 7 * Math.sin(v * .031 + 1), k = (a, b, t) => soft01((t - a) / (b - a));
    const sea = d < 0 ? Math.max(-52, d * .24) : 0, bank = (14 + 1.5 * Math.sin(v * .017 + 2)) * k(-55, 12, d);
    const round = Math.hypot((v + 8) / 330, (d - 176) / 138) + .07 * Math.sin(v * .023 + 1) * Math.sin(d * .03) + .04 * Math.sin(v * .06 + d * .05), hollow = 1 - k(.62, 1.05, round); // the flat behind the bar is lower than the bar, and shut in all round
    return sea + bank * (1 - .86 * hollow) + .7 * Math.sin(v * .05 + Math.sin(d * .04) * 2) * hollow + 46 * k(300, 560, d);
  }

  function buildTide(timerEnabled) {
    const rng = createRng(7), n = TIDE.N, cell = 2 * TIDE.HALF / (n - 1), land = new Float32Array(n * n), away = new Float32Array(n * n).fill(1e9), wet = new Float32Array(n * n), level = new Float32Array(n * n);
    for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) land[j * n + i] = landAt(i * cell - TIDE.HALF, j * cell - TIDE.HALF);
    // How far each square is from the calm sea, over the ground
    const line = []; for (let q = 0; q < n * n; q++) { if (land[q] < 0 && inland(q % n * cell - TIDE.HALF, Math.floor(q / n) * cell - TIDE.HALF) < 60) { away[q] = 0; wet[q] = 1; } level[q] = wet[q] ? 0 : land[q] - TIDE.STEP_UP; }
    const near = (q, r, far) => { if (away[r] + far < away[q]) away[q] = away[r] + far; };
    for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) { const q = j * n + i; if (i) near(q, q - 1, cell); if (j) { near(q, q - n, cell); if (i) near(q, q - n - 1, cell * 1.414); if (i < n - 1) near(q, q - n + 1, cell * 1.414); } }
    for (let j = n - 1; j >= 0; j--) for (let i = n - 1; i >= 0; i--) { const q = j * n + i; if (i < n - 1) near(q, q + 1, cell); if (j < n - 1) { near(q, q + n, cell); if (i < n - 1) near(q, q + n + 1, cell * 1.414); if (i) near(q, q + n - 1, cell * 1.414); } }

    const at = (d, v) => ({ x: (v - d) * Math.SQRT1_2, y: (-v - d) * Math.SQRT1_2 }), objects = [];
    const place = (kind, d, v, more) => objects.push({ kind, id: objects.length + 1, ...at(d, v), z: 0, isBile: false, isBossAnchor: false, isBossVesicle: false, orbitAngle: 0, orbitDist: 0, state: 'idle', tipProgress: 0, tipAngle: 0, tipDirX: 0, tipDirY: 0,
      startX: 0, startY: 0, wobblePhase: rng() * 6.28, wobbleAmp: 0, phase: rng() * 6.28, vx: 0, vy: 0, lift: 0, ...more });
    place('boat', 190, 6, { tier: 2, radius: 34, height: 40, mass: 12, color: '#e2574c', highlight: '#ffd9b0', floats: true, phase: .5 });
    for (const [d, v] of [[-150, -190], [-215, -60], [-300, 90], [-185, 215], [-390, -150], [-420, 230], [-120, 330], [-480, 20]]) place('barrel', d, v, { tier: 1, radius: 14, height: 14, mass: 1.5, color: '#e0a24a', highlight: '#ffe0a0', floats: true });
    for (const [d, v, r] of [[330, -250, 40], [372, -196, 26], [345, 262, 34], [60, 372, 30], [96, -398, 36], [430, 60, 30]]) place('rock', d, v, { tier: 4, radius: r, height: r, mass: 0, color: '#6c6480', highlight: '#ffffff', shut: true, quiet: true, treat: true });
    const start = at(-235, 0), r2 = TUNING.HOLE_RADIUS_BY_TIER[1];
    return {
      level: 'tide', streams: [], bossHome: { x: 5e4, y: 5e4 }, timeElapsed: 0, timerEnabled: false, timeRemaining: TUNING.LEVEL_TIMER_SECONDS, status: 'playing',
      player: { ...start, vx: 0, vy: 0, mass: 10, tier: 2, radius: r2, targetRadius: r2, rimPulse: 0, inMucus: false }, camera: { ...start, zoom: TIDE.ZOOM },
      boss: { x: 5e4, y: 5e4, z: 0, radius: 1, targetRadius: 1, height: 1, anchorsRemaining: 0, vesiclesRemaining: 0, state: 'eaten', tipProgress: 0, tipAngle: 0, tipDirX: 0, tipDirY: 0, startX: 0, startY: 0, pulsePhase: 0 },
      objects, mucusPatches: [], vessels: [], ripples: [], particles: [], trail: [], eatenCount: 0, totalEdible: objects.filter(o => o.floats).length, waypointPulse: 0,
      tide: { n, cell, land, away, wet, level, damp: new Float32Array(n * n), seen: new Uint8Array(n * n), line, pull: 0, rush: 0, log: { triedDry: null, overBar: null, afloat: null, strandedAgain: 0, caught: null } }
    };
  }

  // The value of one of those maps at a spot, smoothly between the squares
  function onMap(t, map, x, y) {
    const n = t.n, u = Math.max(0, Math.min(n - 1.001, (x + TIDE.HALF) / t.cell)), v = Math.max(0, Math.min(n - 1.001, (y + TIDE.HALF) / t.cell)), i = Math.floor(u), j = Math.floor(v), a = u - i, b = v - j, q = j * n + i;
    return (map[q] * (1 - a) + map[q + 1] * a) * (1 - b) + (map[q + n] * (1 - a) + map[q + n + 1] * a) * b;
  }

  function stepTide(s, dt) {
    const t = s.tide, p = s.player, { n, cell, land, wet, level, damp, seen, line } = t;
    t.pull = TIDE.PULL * (1 - soft01((onMap(t, t.away, p.x, p.y) - TIDE.SEA_NEAR) / (TIDE.SEA_FAR - TIDE.SEA_NEAR)));
    // which squares still hang together with the sea
    seen.fill(0); line.length = 0;
    for (let q = 0; q < n * n; q++) if (wet[q] && t.away[q] === 0) { seen[q] = 1; line.push(q); }
    for (let k = 0; k < line.length; k++) { const q = line[k], i = q % n; for (const r of [i ? q - 1 : -1, i < n - 1 ? q + 1 : -1, q - n, q + n]) if (r >= 0 && r < n * n && wet[r] && !seen[r]) { seen[r] = 1; line.push(r); } }
    const up = 1 - Math.exp(-TIDE.RISE * dt), down = 1 - Math.exp(-TIDE.FALL * dt), over = 1 - Math.exp(-TIDE.SPREAD * dt), dry = Math.exp(-dt / 9); let fresh = 0;
    for (let q = 0; q < n * n; q++) {
      const i = q % n, j = (q - i) / n, dx = i * cell - TIDE.HALF - p.x, dy = j * cell - TIDE.HALF - p.y, goal = t.pull * Math.exp(-(dx * dx + dy * dy) / (TIDE.REACH * TIDE.REACH));
      if (wet[q]) {
        if (seen[q]) level[q] += (goal - level[q]) * (goal > level[q] ? up : down); else level[q] -= TIDE.SEEP * dt;
        if (level[q] <= land[q]) wet[q] = 0;
      } else {
        let most = -1e9; for (const r of [i ? q - 1 : -1, i < n - 1 ? q + 1 : -1, q - n, q + n]) if (r >= 0 && r < n * n && wet[r] && seen[r] && level[r] > most) most = level[r];
        if (most < -1e8) level[q] += (land[q] - TIDE.STEP_UP - level[q]) * over;
        else { level[q] += (Math.min(most, goal) - level[q]) * over; if (level[q] > land[q]) { wet[q] = 1; if (land[q] > 0) fresh++; } }
      }
      damp[q] = wet[q] ? 1 : damp[q] * dry;
    }
    t.rush += (Math.min(1, fresh / 14) - t.rush) * (1 - Math.exp(-3 * dt)); sound.tide(t.rush);

    const boat = s.objects[0], log = t.log, now = Math.round((s.played || 0) * 10) / 10;
    for (const o of s.objects) {
      if (!o.floats || o.state !== 'idle') continue;
      const ground = onMap(t, land, o.x, o.y), water = onMap(t, level, o.x, o.y), deep = water - ground, was = o.afloat;
      o.afloat = deep > (o.afloat ? TIDE.DRAUGHT * .6 : TIDE.DRAUGHT); o.shut = o.quiet = !o.afloat;
      const dx = p.x - o.x, dy = p.y - o.y, dist = Math.hypot(dx, dy) || 1, go = o.afloat ? TIDE.DRIFT * soft01(t.pull * Math.exp(-(dist * dist) / (TIDE.REACH * TIDE.REACH)) / 13) * Math.min(1, dist / 30) : 0, ease = 1 - Math.exp(-(o.afloat ? 2.2 : 9) * dt);
      o.vx += (dx / dist * go - o.vx) * ease; o.vy += (dy / dist * go - o.vy) * ease; o.x += o.vx * dt; o.y += o.vy * dt;
      o.heel = (o.heel === undefined ? 1 : o.heel) + ((o.afloat ? 0 : 1) - (o.heel === undefined ? 1 : o.heel)) * (1 - Math.exp(-4 * dt));
      o.lift += (Math.max(ground, water - 1.5) - o.lift) * (1 - Math.exp(-12 * dt));
      if (o === boat) { if (!o.afloat && log.triedDry === null && dist < p.radius + o.radius) log.triedDry = now; if (o.afloat && !was && log.afloat === null) log.afloat = now; if (was && !o.afloat) log.strandedAgain++; }
    }
    if (log.overBar === null && fresh && wet.some((w, q) => w && inland(q % n * cell - TIDE.HALF, Math.floor(q / n) * cell - TIDE.HALF) > 100)) log.overBar = now;
    if (boat.state === 'eaten') { if (log.caught === null) { log.caught = now; keepPlay(s); } if ((s.after = (s.after || 0) + dt) > 1.6 && !s.told2) { s.told2 = true; tideDone(s); } }
  }

  function tideDone(s) {
    if (state !== s) return;
    modalTitle.textContent = 'You moved the sea'; modalDesc.textContent = `The boat was yours in ${formatClock(s.tide.log.caught)}. Your gravity pulled the water over the sandbar, and it drains back whenever you leave.`;
    btnContinueRelaxed.style.display = 'inline-flex'; btnContinueRelaxed.textContent = 'Keep playing with the water'; btnBackToReef.style.display = 'none'; endOverlay.classList.add('visible');
  }

