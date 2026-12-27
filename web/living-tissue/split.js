  // =========================================================================
  // LIVING TISSUE. The boss is a cell in the middle of dividing. Its last anchor gone, it comes apart, and both halves have to be swallowed.
  // s.boss is always one of what is left of it; s.twin is the other half while there are two.
  // =========================================================================
  const TISSUE = {
    BOSS_SPLITS: true,               // false: it stays in one piece, as the Behemoth did
    HALF_RADIUS: 46, HALVES_APART: 100, SPLIT_SEC: 1.6,                // The halves draw apart this far to either side, and then both drift away from you
    DART_PACE: 330, DART_SEC: 1.2,   // As one half goes in the other darts clear of the hole, slowing down over this long
    FLEE_SEES: 300, FLEE_PACE: 58,   // They drift off at this pace while you are this near. It never tires you out: you are much faster
    WHITE_LEAN: 32, WHITE_HOLD: .4,  // White cells reach this far out of their ring, and two or more that touch you take this share of your pace
    WHITE_FOOD_AT: 4,                // The size at which they are food, even on guard
    VEINS: [{ x: 262, y: -262, r: 176, turn: 1 }, { x: -280, y: 285, r: 176, turn: -1 }], VEIN_PACE: 34, VEIN_CELLS: 11 // Slow blood that carries some of the loose crumbs round
  };

  function splitBoss(s) {
    const b = s.boss; s.split = { t: 0, a: .6 };
    b.targetRadius = TISSUE.HALF_RADIUS; s.twin = { ...b, pulsePhase: b.pulsePhase + 1.3 };
    for (const k of [1, 1.6]) addRipple(s, b.x, b.y, b.radius * k * 1.4, '#ff8ad8');
    addBurst(s, b.x, b.y, '#ffc4f0', 26);
    announce(s, 'It splits in two!', ripe(s) ? 'Swallow both halves' : 'Grow to full, then swallow both halves', '#ff9ee0', 2.8);
  }

  function halfGone(s, b) {
    s.boss = b === s.boss ? s.twin : s.boss; s.twin = null; s.eatenCount++;
    addRipple(s, s.player.x, s.player.y, s.player.radius * 1.4, '#ffd166'); addBurst(s, s.player.x, s.player.y, '#ff9ee0', 22);
    chime([261.63, 392, 523.25], .1, 'sine', .9); announce(s, 'One half gone!', 'Now catch the other', '#ffd166', 2.4);
  }

  function stepSplit(s, dt0) {
    const S = s.split, p = s.player, T = TISSUE; if (!S) return;
    const both = s.twin ? [s.boss, s.twin] : [s.boss], lim = TUNING.PREY_REACH - 60; S.t += dt0;
    const caught = s.twin && both.find(b => b.state === 'tipping');
    if (caught && !S.dart) S.dart = T.DART_SEC;
    S.dart = Math.max(0, (S.dart || 0) - dt0);
    both.forEach((b, i) => {
      if (b.state !== 'vulnerable') return;
      if (S.t < T.SPLIT_SEC) { const far = T.HALVES_APART * soft01(S.t / T.SPLIT_SEC) * (i ? -1 : 1); b.x = s.bossHome.x + Math.cos(S.a) * far; b.y = s.bossHome.y + Math.sin(S.a) * far; return; }
      // away from the hole, and round toward the middle rather than into a corner; the two keep clear of each other
      const dx = b.x - p.x, dy = b.y - p.y, d = Math.hypot(dx, dy) || 1, near = Math.max(0, Math.min(1, (T.FLEE_SEES - d) / 120)), pace = (T.DART_PACE * S.dart / T.DART_SEC + T.FLEE_PACE * near * slowAt(p, b.x, b.y)) * dt0;
      let gx = dx / d, gy = dy / d; const edge = Math.max(Math.abs(b.x), Math.abs(b.y)) / lim, c = Math.hypot(b.x, b.y) || 1, o = both[1 - i];
      if (edge > .6) { const k = Math.min(1, (edge - .6) / .4) * 1.4; gx -= b.x / c * k; gy -= b.y / c * k; }
      if (o && o.state === 'vulnerable') { const ex = b.x - o.x, ey = b.y - o.y, e = Math.hypot(ex, ey) || 1; if (e < 260) { gx += ex / e * .7; gy += ey / e * .7; } }
      const g = Math.hypot(gx, gy) || 1; b.x = Math.max(-lim, Math.min(lim, b.x + gx / g * pace)); b.y = Math.max(-lim, Math.min(lim, b.y + gy / g * pace));
    });
  }

  // White blood cells lean toward a hole that comes near, and those that touch it hold it back a little. They never hurt it, never leave
  // their ring, and are food like any other once it has outgrown them.
  function stepCrowd(s, dt) {
    const p = s.player, all = s.objects.filter(o => o.keeper && o.state === 'idle'), out = Math.hypot(p.x - s.bossHome.x, p.y - s.bossHome.y) - 165, lean = Math.max(-TISSUE.WHITE_LEAN, Math.min(TISSUE.WHITE_LEAN, out)); let n = 0;
    for (const o of all) {
      const d = Math.hypot(o.x - p.x, o.y - p.y) - p.radius - o.radius, want = o.guard && d < 90 ? lean : 0;
      o.leanBy = (o.leanBy || 0) + ((want - (o.lean || 0)) * 14 - (o.leanBy || 0) * 7.5) * dt; o.lean = (o.lean || 0) + o.leanBy * dt; o.orbitDist = 165 + o.lean; if (o.guard && d < 22) n++;
    }
    s.crowd = (s.crowd || 0) + (Math.min(1, n / 2) - (s.crowd || 0)) * (1 - Math.exp(-6 * dt));
    if (s.crowd > .4) tell(s, 'crowd', 'White cells hold you back. They can\'t hurt you');
  }

  // Two loops of slow blood. Whatever stood in their way moves over, and the nearest loose crumbs are carried along
  function openVeins(s) {
    const list = s.objects;
    TISSUE.VEINS.forEach((v, i) => {
      const st = makeStream('vein' + i, v.x, v.y, v.r, [.07, i * 2, .05, 1 + i], v.turn, TISSUE.VEIN_PACE); s.streams.push(st);
      for (const o of list) if (o.state === 'idle' && !o.isBossAnchor && !o.isBossVesicle && !o.stream) { const q = offStream(st, o.x, o.y), room = STREAM_HALF + o.radius * (o.tier > 1 ? 1 : .4); if (q.d < room) { const a = Math.atan2(o.y - v.y, o.x - v.x), inn = Math.hypot(o.x - v.x, o.y - v.y) < v.r ? -1 : 1, by = (room - q.d + 6) * inn; for (const w of [o, ...(o.riders || [])]) { w.x += Math.cos(a) * by; w.y += Math.sin(a) * by; w.startX = w.x; w.startY = w.y; } } }
      list.filter(o => o.tier === 1 && o.state === 'idle' && !o.isBile && !o.isBossVesicle && !o.school && !o.shy && !o.alive && !o.stream && Math.hypot(o.x - s.player.x, o.y - s.player.y) > 170).sort((a, b) => offStream(st, a.x, a.y).d - offStream(st, b.x, b.y).d).slice(0, TISSUE.VEIN_CELLS)
        .forEach((o, k) => { o.kind = 'platelet'; o.stream = st; o.along = (k + .3 * Math.sin(k * 5)) / TISSUE.VEIN_CELLS * st.length; o.off = Math.sin(k * 2.3) * STREAM_HALF * .45; const q = streamAt(st, o.along); o.x = q.x - Math.sin(q.a) * o.off; o.y = q.y + Math.cos(q.a) * o.off; o.heading = q.a; });
    });
  }

