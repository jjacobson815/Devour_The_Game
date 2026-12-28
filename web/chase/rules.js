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
    SMALL: { count: 2, places: ['Twin Valves', 'Burrow Field'], look: { kind: 'mite', radius: 15, height: 16, color: '#d977a6', highlight: '#fbcfe8' }, mass: 6 } // the first ones you meet
  };
  const twoKinds = s => TUNING.CHASE_KINDS && s.level === 'reef';

  // The vein mouth for a herd that lives at c: clear of everything, and on the side where the great vein is
  function openMouth(s, c) {
    const T = TUNING; let best = null; s.mouths = s.mouths || [];
    for (let i = 0; i < 32; i++) for (const d of CHASE.MOUTH) {
      const a = i / 32 * Math.PI * 2, x = c.x + Math.cos(a) * d, y = c.y + Math.sin(a) * d; let room = T.PREY_REACH - 40 - Math.max(Math.abs(x), Math.abs(y)); room = Math.min(room, Math.hypot(x - s.boss.x, y - s.boss.y) - 300, Math.hypot(x - s.player.x, y - s.player.y) - 170);
      if (s.garden) room = Math.min(room, Math.hypot(x - s.garden.x, y - s.garden.y) - s.garden.r - 90); for (const m of s.mouths) room = Math.min(room, Math.hypot(x - m.x, y - m.y) - 130);
      if (s.bend) room = Math.min(room, Math.hypot(x - s.bend.x, y - s.bend.y) - 420);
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
    } else if (m.mode === 'spill') { // out of the far mouth, slow and dizzy: to where it will live now
      const gx = m.home.x - o.x, gy = m.home.y - o.y, g = Math.hypot(gx, gy) || 1, pace = C.COAST * full * .75; want = { x: gx / g * pace, y: gy / g * pace }; most = 2; if (g < 26 || m.t > 6) { m.spent = gap < notice * 2; to(m.spent ? 'coast' : 'graze'); }
    } else if (m.mode === 'kick') {
      const pace = C.KICK * full; want = { x: hx / h * pace, y: hy / h * pace }; most = 5; bunch = -1; o.quick = 5200; o.swim = Math.max(o.swim, pace * .9); m.gone += o.swim * dt; M.stir = 1;
      if (m.gone >= C.KICK_LONG * p.radius || m.t > 1.6 || h < 30) { m.spent = true; to('coast'); }
    } else { // coasting: to the mouth, and there slower still
      if (M.bend && h < 34 && enterBend(s, o, M)) return;
      const pace = h > 40 ? C.COAST * full : 9; want = { x: hx / h * pace, y: hy / h * pace }; most = 2.4; if (h <= 40) { const a = m.a + s.timeElapsed * .5; want = { x: Math.cos(a) * 16, y: Math.sin(a) * 16 }; }
      if (gap > notice * 2 && m.t > 1.5) { m.spent = false; m.wary = 0; to('graze'); }
    }
    o.bunch = (o.bunch || 0) + (bunch - (o.bunch || 0)) * (1 - Math.exp(-14 * dt)); swim(s, o, want, most, list, dt, face);
  }

  // THE DRINKING STRAW (D-25), one bend on trial: a short vein bent double, both mouths on one screen. A clutch runs into the near mouth and is
  // seen going round. The hole crosses the narrow gap, where the blood helps it along, and covers the far mouth: they all slide into it.
  // Nobody there, and they spill out slowly; from then on they live at that end.
  const BEND = {
    GAP: 190, LEG: 235, R: 19, UP: 17,   // Between the mouths, how long each leg is, how thick the vein, how high its middle
    PACE: 300, DRAWN: 2.1, APART: 44,    // How fast they go round, how much faster once the far mouth is covered, and how far behind each other
    LIVE: 205, CLUTCH: 6, MASS: 5, NEAR: 'Platelet Shallows'
  };
  const bendLong = 2 * BEND.LEG + Math.PI * BEND.GAP / 2;
  const bendAt = (b, u) => { // the spot this far along, from mouth 0 to mouth 1
    const B = BEND, r = B.GAP / 2, turn = Math.PI * r, k = Math.max(0, Math.min(bendLong, u)); let on, side, a;
    if (k < B.LEG) { on = k; side = r; a = 0; } else if (k < B.LEG + turn) { const t = (k - B.LEG) / r; on = B.LEG + Math.sin(t) * r; side = Math.cos(t) * r; a = -t; } else { on = bendLong - k; side = -r; a = -Math.PI; }
    const c = Math.cos(b.face), d = Math.sin(b.face); return { x: b.x + c * on - d * side, y: b.y + d * on + c * side, a: b.face + a };
  };

  function openBend(s, add) {
    const B = BEND, T = TUNING, q = s.places && s.places.find(q => q.name === B.NEAR); if (!q) return; let best = null; s.mouths = s.mouths || [];
    for (let i = 0; i < 900; i++) { // the roomiest spot around, for the vein itself and for those who will live beside it
      const a = i * 2.39996, d = 60 + 620 * Math.sqrt(i / 900), b = { x: q.x + Math.cos(a) * d, y: q.y + Math.sin(a) * d, face: i * 1.7 % (Math.PI * 2) }; let room = 200;
      const spots = [0, .15, .3, .4, .5, .6, .7, .85, 1].map(u => [bendAt(b, u * bendLong), 0]); for (const k of [-1, 0, 1]) spots.push([{ x: b.x - Math.cos(b.face) * B.LIVE - Math.sin(b.face) * k * 100, y: b.y - Math.sin(b.face) * B.LIVE + Math.cos(b.face) * k * 100 }, 0]);
      for (const [e] of spots) {
        room = Math.min(room, T.PREY_REACH - 60 - Math.max(Math.abs(e.x), Math.abs(e.y)), Math.hypot(e.x - s.player.x, e.y - s.player.y) - 190, Math.hypot(e.x - s.boss.x, e.y - s.boss.y) - 330); if (best && room <= best.room) break;
        for (const st of s.streams) room = Math.min(room, offStream(st, e.x, e.y).d - STREAM_HALF - 40); for (const m of s.mucusPatches) room = Math.min(room, Math.hypot(e.x - m.x, e.y - m.y) - m.radius - 20);
        for (const o of s.objects) if (o.tier >= 2 || o.isBile) room = Math.min(room, Math.hypot(e.x - o.x, e.y - o.y) - o.radius - 34);
      }
      if (!best || room > best.room) best = { ...b, room };
    }
    const b = s.bend = { x: best.x, y: best.y, face: best.face, dir: 1, drawn: 0, room: best.room }, c = Math.cos(b.face), d = Math.sin(b.face);
    b.ends = [0, 1].map(i => { const e = bendAt(b, i * bendLong), m = { x: e.x, y: e.y, face: b.face, stir: 0, bend: b, end: i }; s.mouths.push(m); return m; });
    for (const o of s.objects) if (o.tier === 1 && o.state === 'idle' && !o.stream) for (let i = 0; i <= 24; i++) { // crumbs in the way move aside
      const e = bendAt(b, i / 24 * bendLong), dx = o.x - e.x, dy = o.y - e.y, l = Math.hypot(dx, dy) || 1; if (l < 46) { const by = 48 - l; for (const w of [o, ...(o.riders || [])]) { w.x += dx / l * by; w.y += dy / l * by; w.startX = w.x; w.startY = w.y; } } }
    for (let k = 0; k < B.CLUTCH; k++) { const h = bendHome(b, 0, k); add(h.x, h.y, CHASE.SMALL.look, { tier: 1, mass: B.MASS, heading: b.face, shy: { mode: 'graze', t: k * .23, wary: 0, home: h, a: k, mouth: b.ends[0], clutch: k } }); }
  }
  // Where each of the clutch lives beside a mouth: straight out from it, and a little away from the other one
  const bendHome = (b, end, k) => { const m = b.ends[end], c = Math.cos(b.face), d = Math.sin(b.face), out = BEND.LIVE - 26 + (k % 3) * 27, side = (end ? -1 : 1) * (34 + (k % 2 ? 40 : 0)); return { x: m.x - c * out - d * side, y: m.y - d * out + c * side }; };

  function enterBend(s, o, M) { // true once it is inside
    if (s.objects.some(q => q.state === 'piped' && q.pipe.from === M.end && q.pipe.u < BEND.APART)) return false;
    o.state = 'piped'; o.pipe = { from: M.end, u: 0 }; M.bend.dir = M.end ? -1 : 1; M.stir = 1; o.wobbleAmp = o.tipAngle = o.bunch = 0; farSound('pop', -2); return true;
  }

  function stepBend(s, dt) {
    const b = s.bend, B = BEND, p = s.player; if (!b) return; const inside = s.objects.filter(o => o.state === 'piped');
    const cover = m => Math.hypot(p.x - m.x, p.y - m.y) < p.radius + 22; if (!inside.length) { b.count = 0; b.missed = false; } let drawn = 0;
    for (const o of inside) {
      const to = b.ends[1 - o.pipe.from], held = cover(to), q = o.pipe; drawn = Math.max(drawn, held ? 1 : 0); q.fast = (q.fast || 1) + ((held ? B.DRAWN : 1) - (q.fast || 1)) * (1 - Math.exp(-7 * dt));
      q.u += B.PACE * q.fast * frozenAt(p, o.x, o.y) * dt; const e = bendAt(b, q.from ? bendLong - q.u : q.u); o.x = e.x; o.y = e.y; o.heading = q.from ? e.a + Math.PI : e.a; if (q.u < bendLong) continue;
      o.state = 'idle'; o.pipe = null; to.stir = 1; o.shy.mouth = to; o.shy.home = bendHome(b, to.end, o.shy.clutch || 0); o.shy.spent = true; o.shy.wary = 0; o.shy.mode = 'spill'; o.shy.t = 0; o.swim = 30; o.heading = b.face + Math.PI;
      if (held) { o.x = p.x + (to.x - p.x) * .25; o.y = p.y + (to.y - p.y) * .25; farSound('pop', b.count = (b.count || 0) + 1); if (b.count === 3) addRipple(s, p.x, p.y, p.radius * 1.5, '#ffb3d2'); }
      else farSound('pop', -1.5);
    }
    b.drawn += (drawn - b.drawn) * (1 - Math.exp(-8 * dt)); b.inside = inside;
  }

  // Across the gap, the way they are going round: how much the blood helps the hole along (1: all the way with it)
  function bendRide(s, v) {
    const b = s.bend, p = s.player; if (!b) return 0; const c = Math.cos(b.face), d = Math.sin(b.face), dx = p.x - b.x, dy = p.y - b.y, on = dx * c + dy * d, side = dx * -d + dy * c;
    return on > -80 && on < 70 && Math.abs(side) < BEND.GAP / 2 + 10 ? (p.vx * d - p.vy * c) * b.dir / v : 0;
  }
