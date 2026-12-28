  // =========================================================================
  // THE CHASE (think tank decision D-24). Two kinds of prey, told apart before you go after them. Put into src.html by pack.py.
  //   Steady ones (the schools) bob evenly and swim straight away from the hole at one slower pace: hold your line and you have them.
  //   Sprinters make little trips toward a vein's mouth and back, and bunch up before each hop. Alarmed, they kick once, faster than the hole,
  //   then coast slowly the rest of the way to that mouth: cut across, or hold your line through the kick. There is no second kick while you are near.
  // On trial in The Host only. TUNING.CHASE_KINDS false brings back the old chase, in which all of them flee alike and tire.
  // =========================================================================
  const CHASE = {
    STEADY: .70,            // Shares of the hole's own full speed
    KICK: 1.25, KICK_LONG: 4, // How fast a kick is, and how far it goes, in hole radii: two widths of the hole
    COAST: .35,
    NOTICE: [0, 135, 160, 185], // How near a rush alarms them, by size
    BRACE_SEC: .24,         // They bunch up for this long, turning to where they will go
    TRIP: 74, HOP_SEC: 1.9, HOP_PACE: 135, // At rest: how far toward the mouth they go, how often they hop, how fast
    MOUTH: [235, 310],      // How far from where they live the mouth is: near enough to be seen together
    SMALL: { count: 2, places: ['Platelet Shallows', 'Burrow Field'], look: { kind: 'mite', radius: 15, height: 16, color: '#d977a6', highlight: '#fbcfe8' }, mass: 6 } // the first ones you meet
  };
  const twoKinds = s => TUNING.CHASE_KINDS && s.level === 'reef';

  // The vein mouth for a herd that lives at c: clear of everything, and on the side where the great vein is
  function openMouth(s, c) {
    const T = TUNING; let best = null; s.mouths = s.mouths || [];
    for (let i = 0; i < 32; i++) for (const d of CHASE.MOUTH) {
      const a = i / 32 * Math.PI * 2, x = c.x + Math.cos(a) * d, y = c.y + Math.sin(a) * d; let room = T.PREY_REACH - 40 - Math.max(Math.abs(x), Math.abs(y)); room = Math.min(room, Math.hypot(x - s.boss.x, y - s.boss.y) - 300, Math.hypot(x - s.player.x, y - s.player.y) - 170);
      if (s.garden) room = Math.min(room, Math.hypot(x - s.garden.x, y - s.garden.y) - s.garden.r - 90); for (const m of s.mouths) room = Math.min(room, Math.hypot(x - m.x, y - m.y) - 130);
      let vein = 1e4, va = a; for (const st of s.streams) { const q = offStream(st, x, y); if (q.d < vein) { vein = q.d; va = Math.atan2(-q.y, -q.x); } } room = Math.min(room, vein - STREAM_HALF - 52);
      for (const o of s.objects) if (o.state === 'idle' && !o.stream && !o.school && (o.tier >= 2 || o.isBile)) { const along = Math.max(0, Math.min(1, ((o.x - c.x) * (x - c.x) + (o.y - c.y) * (y - c.y)) / (d * d))), off = Math.hypot(c.x + (x - c.x) * along - o.x, c.y + (y - c.y) * along - o.y); if (Math.hypot(o.x - c.x, o.y - c.y) > 70) room = Math.min(room, off - o.radius - 24); } // and the way there
      const score = Math.min(room, 60) * 3 - vein * .12; if (!best || score > best.score) best = { x, y, score, face: va };
    }
    const m = { x: best.x, y: best.y, face: best.face, stir: 0 }; s.mouths.push(m); return m;
  }

  function stepRunner(s, o, dt) {
    const T = TUNING, C = CHASE, p = s.player, m = o.shy, M = m.mouth, dx = o.x - p.x, dy = o.y - p.y, d = Math.hypot(dx, dy) || 1, gap = d - p.radius - o.radius, full = fullSpeed(p), notice = C.NOTICE[o.tier];
    const rush = !m.spent && eatable(p, o) ? rushAt(p, o.x, o.y) * soft01((notice + 50 - gap) / 50) : 0, to = mode => { m.mode = mode; m.t = 0; };
    m.wary = Math.max(0, Math.min(1, m.wary + (rush > .05 ? rush / T.SHY_NOTICE_SEC : -1 / 1.2) * dt)); m.t += dt;
    const list = barriers(s, o, 75), hx = M.x - o.x, hy = M.y - o.y, h = Math.hypot(hx, hy) || 1; let want = { x: 0, y: 0 }, face, most = 2, bunch = 0; o.quick = 0;
    if (m.mode === 'graze') {
      if (m.wary >= 1) { to('brace'); addRipple(s, o.x, o.y, o.radius * 1.15, '#fff3dc'); }
      const go = m.out ? C.TRIP : 0, l = Math.hypot(M.x - m.home.x, M.y - m.home.y) || 1, tx = m.home.x + (M.x - m.home.x) / l * go - o.x, ty = m.home.y + (M.y - m.home.y) / l * go - o.y, e = Math.hypot(tx, ty) || 1, beat = m.t % C.HOP_SEC;
      if (e < 16) m.out = !m.out; face = Math.atan2(ty, tx); bunch = soft01((beat - .8) / .5) * (beat < 1.4 ? 1 : 0);
      if (beat > 1.4 && beat < 1.72) { face = undefined; want = { x: tx / e * C.HOP_PACE, y: ty / e * C.HOP_PACE }; o.quick = 2600; } // the little hop: a kick in small
    } else if (m.mode === 'brace') {
      face = Math.atan2(hy, hx); most = 9; bunch = 1; const off = face - o.heading; // it goes once it has turned that way
      if (m.t >= C.BRACE_SEC && (Math.cos(off) > .9 || m.t > .7)) { to('kick'); m.gone = 0; if (gap < 420) farSound('flutter', C.KICK_LONG * p.radius / (C.KICK * full)); }
    } else if (m.mode === 'kick') {
      const pace = C.KICK * full; want = { x: hx / h * pace, y: hy / h * pace }; most = 5; bunch = -1; o.quick = 5200; o.swim = Math.max(o.swim, pace * .9); m.gone += o.swim * dt; M.stir = 1;
      if (m.gone >= C.KICK_LONG * p.radius || m.t > 1.6 || h < 30) { m.spent = true; to('coast'); }
    } else { // coasting: to the mouth, and there slower still
      const pace = h > 40 ? C.COAST * full : 9; want = { x: hx / h * pace, y: hy / h * pace }; most = 2.4; if (h <= 40) { const a = m.a + s.timeElapsed * .5; want = { x: Math.cos(a) * 16, y: Math.sin(a) * 16 }; }
      if (gap > notice * 2 && m.t > 1.5) { m.spent = false; m.wary = 0; to('graze'); }
    }
    o.bunch = (o.bunch || 0) + (bunch - (o.bunch || 0)) * (1 - Math.exp(-14 * dt)); swim(s, o, want, most, list, dt, face);
  }
