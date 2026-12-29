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
    const T = TUNING, C = CHASE, p = s.player, m = o.shy, M = m.mouth, dx = o.x - p.x, dy = o.y - p.y, d = Math.hypot(dx, dy) || 1, gap = d - p.radius - o.radius, full = fullSpeed(p), notice = o.striped ? FIRST.NOTICE : C.NOTICE[o.tier];
    const rush = m.spent || !eatable(p, o) ? 0 : o.striped ? Number(gap < (s.opening && !s.opening.steered && s.opening.t < FIRST.SEEN ? 60 : notice) && Math.hypot(p.vx, p.vy) > 30) : rushAt(p, o.x, o.y) * soft01((notice + 50 - gap) / 50), to = mode => { m.mode = mode; m.t = 0; };
    m.wary = Math.max(0, Math.min(1, m.wary + (rush > .05 ? rush / T.SHY_NOTICE_SEC : -1 / 1.2) * dt)); m.t += dt;
    const list = barriers(s, o, 75), hx = M.x - o.x, hy = M.y - o.y, h = Math.hypot(hx, hy) || 1; let want = { x: 0, y: 0 }, face, most = 2, bunch = 0; o.quick = 0;
    if (m.mode === 'graze') {
      if (m.wary >= 1) { to('brace'); addRipple(s, o.x, o.y, o.radius * 1.15, '#fff3dc'); }
      const go = m.out ? C.TRIP : 0, l = Math.hypot(M.x - m.home.x, M.y - m.home.y) || 1, tx = m.home.x + (M.x - m.home.x) / l * go - o.x, ty = m.home.y + (M.y - m.home.y) / l * go - o.y, e = Math.hypot(tx, ty) || 1, beat = m.t % C.HOP_SEC;
      if (e < 16) m.out = !m.out; face = Math.atan2(ty, tx); bunch = soft01((beat - .8) / .5) * (beat < 1.4 ? 1 : 0);
      if (beat > 1.4 && beat < 1.72) { face = undefined; want = { x: tx / e * C.HOP_PACE, y: ty / e * C.HOP_PACE }; o.quick = 2600; } // the little hop: a kick in small
    } else if (m.mode === 'brace') {
      face = Math.atan2(hy, hx); most = 9; bunch = 1; if (o.up !== undefined) o.up = m.t > .2 ? undefined : Math.max(0, m.t * 3 + .4); const off = face - o.heading; // it goes once it has turned that way
      if (m.t >= C.BRACE_SEC && (Math.cos(off) > .9 || m.t > .7)) { to('kick'); m.gone = 0; if (gap < 420) farSound('flutter', C.KICK_LONG * p.radius / (C.KICK * full)); }
    } else if (m.mode === 'spill') { // out of the far mouth, slow and dizzy: to where it will live now
      const gx = m.home.x - o.x, gy = m.home.y - o.y, g = Math.hypot(gx, gy) || 1, pace = C.COAST * full * .75; want = { x: gx / g * pace, y: gy / g * pace }; most = 2; if (g < 26 || m.t > 6) { m.spent = gap < notice * 2; to(m.spent ? 'coast' : 'graze'); }
    } else if (m.mode === 'kick') {
      const pace = (o.striped ? FIRST.KICK : C.KICK) * full; want = { x: hx / h * pace, y: hy / h * pace }; most = 5; bunch = -1; o.quick = 5200; o.swim = Math.max(o.swim, pace * .9); m.gone += o.swim * dt; M.stir = 1;
      if (!o.striped && (m.gone >= C.KICK_LONG * p.radius || m.t > 1.6) || m.t > 4 || h < 30) { m.spent = true; to('coast'); }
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
    GAP: 190, LEG: 215, R: 19, UP: 17,   // Between the mouths, how long each leg is, how thick the vein, how high its middle
    PACE: 300, DRAWN: 2.1, APART: 44,    // How fast they go round, how much faster once the far mouth is covered, and how far behind each other
    AHEAD: 75,                           // It lies in the corner behind the start, both mouths open toward the hole: the whole of it is in the first picture
    LIVE: 150, CLUTCH: 6, MASS: 5
  };
  const bendLong = 2 * BEND.LEG + Math.PI * BEND.GAP / 2;
  const bendAt = (b, u) => { // the spot this far along, from mouth 0 to mouth 1
    const B = BEND, r = B.GAP / 2, turn = Math.PI * r, k = Math.max(0, Math.min(bendLong, u)); let on, side, a;
    if (k < B.LEG) { on = k; side = r; a = 0; } else if (k < B.LEG + turn) { const t = (k - B.LEG) / r; on = B.LEG + Math.sin(t) * r; side = Math.cos(t) * r; a = -t; } else { on = bendLong - k; side = -r; a = -Math.PI; }
    const c = Math.cos(b.face), d = Math.sin(b.face); return { x: b.x + c * on - d * side, y: b.y + d * on + c * side, a: b.face + a };
  };

  function openBend(s, add) {
    const B = BEND, p = s.player; if (!s.places) return; s.mouths = s.mouths || []; const face = Math.atan2(p.y, p.x), best = { x: p.x + Math.cos(face) * B.AHEAD, y: p.y + Math.sin(face) * B.AHEAD, face };
    const b = s.bend = { x: best.x, y: best.y, face: best.face, dir: 1, drawn: 0 }, c = Math.cos(b.face), d = Math.sin(b.face);
    b.ends = [0, 1].map(i => { const e = bendAt(b, i * bendLong), m = { x: e.x, y: e.y, face: b.face, stir: 0, bend: b, end: i }; s.mouths.push(m); return m; });
    for (const o of s.objects) if (o.tier === 1 && o.state === 'idle' && !o.stream) for (let i = 0; i <= 24; i++) { // crumbs in the way move aside
      const e = bendAt(b, i / 24 * bendLong), dx = o.x - e.x, dy = o.y - e.y, l = Math.hypot(dx, dy) || 1; if (l < 46) { const by = 48 - l; for (const w of [o, ...(o.riders || [])]) { w.x += dx / l * by; w.y += dy / l * by; w.startX = w.x; w.startY = w.y; } } }
    const own = (k, look, more) => { const h = bendHome(b, 0, k); if (more) { h.x += c * (58 - k * 40 - FIRST.HOME); h.y += d * (58 - k * 40 - FIRST.HOME); if (narrow()) { const by = 45 + k * 40; h.x += d * by; h.y -= c * by; } } return add(h.x, h.y, look, { tier: 1, mass: B.MASS, heading: b.face, shy: { mode: 'graze', t: k * .23, wary: 0, home: h, a: k, mouth: b.ends[0], clutch: k }, ...more }); }, from = s.objects.length;
    for (let k = 0; k < 2; k++) own(k, FIRST.LOOK, { striped: true, mass: FIRST.MASS }); for (let k = 0; k < B.CLUTCH; k++) own(k, CHASE.SMALL.look);
    const [one, two, ...clutch] = s.objects.slice(from); s.objects.length = from + 1; s.opening = { t: 0, one, two, clutch, waits: 0, steered: false }; // only the first is there from the start
  }
  // Where each of the clutch lives beside a mouth: out to the side, away from the other one
  const bendHome = (b, end, k) => { const m = b.ends[end], c = Math.cos(b.face), d = Math.sin(b.face), out = 58 - (k % 3) * 40, side = (end ? -1 : 1) * (BEND.LIVE - 18 + (k % 2 ? 40 : 0)); return { x: m.x - c * out - d * side, y: m.y - d * out + c * side }; };

  // THE FIRST MINUTE of The Host (D-28): one clever catch, being there already when the prey comes out, and not a word about it. The hole is under way by
  // itself and has its first bite. A striped cell slips into the clear vein beside it, is seen going round, and comes out next to where it went in.
  // Then a second one runs for the same mouth. Only when both are done with do the clutch of the bend come home, through the vein. Until QUIET_SEC, or Size 2 if both have run by then,
  // there is nothing to read: body.opening hides the panels, and wordless(s) the signs, numbers and messages.
  const FIRST = {
    QUIET_SEC: 60, SEEN: 2, GLIDE: .62, GLIDE_SEC: 14, // The hole goes by itself, at this share of its speed, until it is steered. The first striped one lets itself be SEEN before it bolts
    NOTICE: 160, KICK: 1.7, HOME: 130, MASS: 9, SECOND: 1.6, LATEST: 26, CLEAR: 230, // How near alarms a striped one, how fast it is, how far before the mouth it lives, what it is worth, how long after the first the second comes, when at the latest, and how far the hole must be from the mouth it runs for
    WALL: { on: 150, half: [405, 318], span: 1.95, thick: 50 }, // The breathing wall round the vein: its middle, how far to the sides and behind, how far round it goes; it opens toward the rest
    LOOK: { kind: 'striped', radius: 17, height: 18, color: '#ffd23f', highlight: '#2b1746' }
  };
  const wordless = s => Boolean(s && s.opening && s.opening.t < FIRST.QUIET_SEC && (s.player.tier === 1 || !s.opening.over));

  function stepOpening(s, dt) {
    const q = s.opening, b = s.bend, p = s.player, F = FIRST; if (!q) return; q.t += dt; const off = Math.hypot(p.x - b.ends[0].x, p.y - b.ends[0].y), gone = o => o.state !== 'idle' && o.state !== 'piped', been = o => o.shy.mouth.end === 1;
    if (gone(q.one) && !q.had) { q.had = true; q.waits = 0; }
    if (q.two && (q.had || q.one.state === 'idle' && been(q.one) && q.t > F.LATEST * .6 || q.t > F.LATEST) && (q.waits += dt) > F.SECOND && (off > F.CLEAR || q.waits > 8) && off < 640) { // the second appears where the first lived, and bolts for the same mouth
      const o = q.two; q.two = null; q.last = o; o.heading = b.face - Math.PI / 2; o.up = 0; o.shy.mode = 'brace'; o.shy.t = -.14; s.objects.push(o); addRipple(s, o.x, o.y, o.radius * 1.4, '#fff3dc'); if (Math.hypot(p.x - o.x, p.y - o.y) < 620) farSound('pop', 3);
    }
    if (q.last && (gone(q.last) || been(q.last)) || q.t > F.LATEST + 14) q.over = true;
    if (q.clutch.length && (q.last && (gone(q.last) || been(q.last)) && gone(q.one) || q.t > F.QUIET_SEC || s.player.tier > 1) && !s.objects.some(o => o.state === 'piped' && (o.pipe.from !== 1 || o.pipe.u < BEND.APART * 1.6))) { // and the others, one by one
      const o = q.clutch.shift(), m = b.ends[1]; o.x = m.x; o.y = m.y; o.state = 'piped'; o.pipe = { from: 1, u: 0 }; b.dir = -1; s.objects.push(o);
    }
    if (!wordless(s) && !q.clutch.length && !q.two) s.opening = null;
  }
  // On a low screen the view moves toward the vein a little, and on a narrow one sideways and a little farther off, so that all of the bend can be seen
  const narrow = () => canvasW < 600;
  function towardBend(s, to) {
    const b = s.bend; if (!wordless(s)) return to; const near = soft01((440 - Math.hypot(to.x - b.x, to.y - b.y)) / 140), c = Math.cos(b.face), d = Math.sin(b.face), on = canvasH > 580 ? 0 : Math.min(140, (290 - canvasH / 2) / .7) * near, side = narrow() ? -((to.x - b.x) * -d + (to.y - b.y) * c) * .8 * near : 0;
    return { x: to.x + c * on - d * side, y: to.y + d * on + c * side };
  }
  function endOpening(s) { // all of it over at once (for tests): the clutch at home, no striped ones
    const q = s.opening; if (!q) return; s.objects = s.objects.filter(o => !o.striped).concat(q.clutch); s.opening = null;
  }
  // Before the first touch the hole goes to the nearest bite, rather the ones on the way to the striped cell
  function firstGlide(s) {
    const q = s.opening, p = s.player; if (!q || q.steered || q.t > FIRST.GLIDE_SEC) return null; let best = null;
    for (const o of s.objects) if (o.state === 'idle' && !o.stream && !o.shy && !o.school && !o.isBile && eatable(p, o) && Math.hypot(o.x - s.bend.x, o.y - s.bend.y) < 260) { const score = Math.hypot(o.x - p.x, o.y - p.y) + .7 * Math.hypot(o.x - q.one.x, o.y - q.one.y); if (!best || score < best.score) best = { x: o.x, y: o.y, score }; }
    return best;
  }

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
    const b = s.bend, p = s.player; if (!b || b.ends[0].shut) return 0; const c = Math.cos(b.face), d = Math.sin(b.face), dx = p.x - b.x, dy = p.y - b.y, on = dx * c + dy * d, side = dx * -d + dy * c;
    return on > -80 && on < 70 && Math.abs(side) < BEND.GAP / 2 + 10 ? (p.vx * d - p.vy * c) * b.dir / v : 0;
  }

  // THE LITTLE ONES. They come out of every opening, make a small round and slip back in, so that anyone can see what an opening is for; at the bent vein they
  // go in at one end and come out at the other. A quick hole nearby sends them home sooner. Each opening has a few, and once they and its runners
  // are all eaten it closes: nothing stays behind that does nothing.
  const PUPS = { OUT: 3, SPARE: 2, ROUND: 88, SEC: 4.2, IN_SEC: 1.5, LATER: 5, MASS: 1, HURRY: 2.6, LOOK: { kind: 'mite', radius: 12, height: 13, color: '#d977a6', highlight: '#fbcfe8' } };
  function openPups(s, add) {
    for (const m of s.mouths || []) if (!m.end) { // (the two ends of the bent vein share theirs)
      const from = s.objects.length; for (let k = 0; k < PUPS.OUT + PUPS.SPARE; k++) add(m.x, m.y, PUPS.LOOK, { tier: 1, mass: PUPS.MASS, up: 0, state: 'hid', pup: { m, at: m, k, u: 0, wait: .3 + k * 1.9, side: k % 2 ? 1 : -1 } });
      const all = s.objects.splice(from); m.pups = all.slice(0, PUPS.OUT); m.spare = all.slice(PUPS.OUT); s.pupsLater = (s.pupsLater || 0) + m.spare.length + (m.bend ? PUPS.OUT : 0); if (!m.bend) s.objects.push(...m.pups);
    }
  }
  function pupWay(M) { // which way their round goes: out of the opening, or as near to that as keeps them inside the place
    if (M.way !== undefined) return M.way; const lim = TUNING.PREY_REACH - 12, fits = a => [-.6, 0, .6].every(e => Math.max(Math.abs(M.x + Math.cos(a + e) * PUPS.ROUND), Math.abs(M.y + Math.sin(a + e) * PUPS.ROUND)) < lim); M.way = M.face + Math.PI;
    for (let i = 0; i < 24; i++) { const a = M.face + Math.PI + Math.ceil(i / 2) * (i % 2 ? 1 : -1) * Math.PI / 12; if (fits(a)) return M.way = a; } return M.way;
  }
  function stepPups(s, dt) {
    const P = PUPS, p = s.player, quick = Math.hypot(p.vx, p.vy) > .3 * fullSpeed(p);
    for (const m of s.mouths || []) {
      if (m.end || !m.pups) continue; if (m.bend && !m.met) { if (s.opening) continue; m.met = true; s.objects.push(...m.pups); }
      if (m.shut) { m.shut = Math.min(1, m.shut + dt / 1.2); if (m.bend) m.bend.ends[1].shut = m.shut; continue; }
      m.pups = m.pups.filter(o => o.state === 'idle' || o.state === 'hid');
      if (m.pups.length < P.OUT && m.spare.length && (m.late = (m.late || 0) + dt) > P.LATER) { m.late = 0; const o = m.spare.shift(); o.pup.wait = 0; m.pups.push(o); s.objects.push(o); }
      if (!m.pups.length && !m.spare.length && !s.objects.some(o => o.shy && o.shy.mouth && (o.shy.mouth === m || m.bend && o.shy.mouth.bend === m.bend) && (o.state === 'idle' || o.state === 'piped'))) { m.shut = .001; addRipple(s, m.x, m.y, 40, '#ff9ed0'); continue; }
      for (const o of m.pups) {
        const q = o.pup, t = dt * frozenAt(p, o.x, o.y); let x, y;
        if (q.pipe !== undefined) { // through the bent vein
          q.pipe += BEND.PACE * .62 * t; const e = bendAt(m.bend, q.at.end ? bendLong - q.pipe : q.pipe); o.x = e.x; o.y = e.y; o.heading = q.at.end ? e.a + Math.PI : e.a; o.up = 1;
          if (q.pipe >= bendLong) { q.pipe = undefined; o.inVein = false; q.at = m.bend.ends[1 - q.at.end]; q.u = 0; q.wait = .1; q.at.stir = Math.max(q.at.stir, .5); } continue;
        }
        if ((q.wait -= t) > 0) { o.up = 0; continue; }
        const M = q.at, near = Math.hypot(p.x - o.x, p.y - o.y) < p.radius + 95; if (q.u === 0) M.stir = Math.max(M.stir, .5);
        q.rate = (q.rate || 1) + ((quick && near && q.u > .1 ? P.HURRY : 1) - (q.rate || 1)) * (1 - Math.exp(-5 * t)); q.u += t / P.SEC * q.rate; if (q.u >= 1) { o.x = M.x; o.y = M.y; o.state = 'hid'; q.u = 0; M.stir = Math.max(M.stir, .5); if (M.bend) { q.pipe = 0; o.inVein = true; } else { o.up = 0; q.wait = P.IN_SEC + q.k * .5; q.side = -q.side; } continue; }
        const r = P.ROUND * Math.sin(Math.PI * q.u), a = pupWay(M) + q.side * (q.u - .5) * 1.7; x = M.x + Math.cos(a) * r; y = M.y + Math.sin(a) * r; if (Math.hypot(x - o.x, y - o.y) > .01) o.heading = Math.atan2(y - o.y, x - o.x); o.x = x; o.y = y; o.startX = x; o.startY = y;
        o.up = Math.min(1, r / 26); o.state = r > 14 ? 'idle' : 'hid';
      }
    }
  }

  // THE BAIT BALL of the Deep Sea (D-26), one pair of shoals at one fork on trial. Each of the two runs to the other: they turn as one, kick once,
  // then coast. Where they meet both swirl tightly round one spot: through the middle of it lies a mouthful. The current forks before them: the
  // branch sets the hole down behind the runners, the great one carries it to where they will meet.
  const BALL = {
    ENDS: [[830, 905], [1190, 700]],     // Where the two live on the wide map: on and side, as in WIDE.PLACES
    STRAY: 84, STRAY_SEC: 5.2,           // At rest two of them try the way over, this far and this often
    MEET: 88, RING: [13, 29], TURN: 2.1, // How near they come before they close up; the rings they swim in, and how fast round
    PART: 105,                           // A hole this near behind them parts them
    HOLD: 7, LEAVE: 330                  // Seconds it lasts at least, and how far off the hole must be before they part
  };
  const middle = c => { let x = 0, y = 0; for (const o of c.fish) { x += o.x / c.fish.length; y += o.y / c.fish.length; } return { x, y }; };

  function pairUp(s) { // the first two shoals become the pair, and what stood between them moves out of the way
    const two = s.schools.filter(c => c.place === 'Drifting Garden'); if (two.length < 2) return; const at = BALL.ENDS.map(e => wideSpot(...e)), l = Math.hypot(at[1].x - at[0].x, at[1].y - at[0].y), ux = (at[1].x - at[0].x) / l, uy = (at[1].y - at[0].y) / l;
    two.forEach((c, i) => { const dx = at[i].x - c.home.x, dy = at[i].y - c.home.y; c.home = at[i]; c.x += dx; c.y += dy; c.beat = 24; c.pair = two[1 - i]; c.mode = 'calm'; c.t = 0; c.fish.forEach((o, k) => { o.x += dx; o.y += dy; o.startX = o.x; o.startY = o.y; o.stray = k < 2 ? k + 1 : 0; }); });
    for (const o of s.objects) if (o.state === 'idle' && !o.school && !o.shy && !o.stream && !o.isBossAnchor && !o.isBossVesicle) { const on = Math.max(-50, Math.min(l + 50, (o.x - at[0].x) * ux + (o.y - at[0].y) * uy)), side = (o.x - at[0].x) * -uy + (o.y - at[0].y) * ux, want = 78 + o.radius, off = Math.hypot(o.x - at[0].x - ux * on, o.y - at[0].y - uy * on); if (off >= want) continue;
      const by = (side < 0 ? -1 : 1) * (want - Math.abs(side)); for (const w of [o, ...(o.riders || [])]) { w.x -= uy * by; w.y += ux * by; w.startX = w.x; w.startY = w.y; } }
  }
  const strayBy = (s, c, o) => { const q = Math.sin((s.timeElapsed / BALL.STRAY_SEC + o.stray * .13) * Math.PI * 2), l = Math.hypot(c.pair.home.x - c.home.x, c.pair.home.y - c.home.y) || 1, k = BALL.STRAY * Math.max(0, q) * (c.pair.fish.length ? 1 : 0) / l; return [(c.pair.home.x - c.home.x) * k, (c.pair.home.y - c.home.y) * k]; };

  function stepRunaways(s, c, dt) { // true while it does something of its own; else it is a shoal like any other
    const C = CHASE, B = BALL, p = s.player, to = mode => { c.mode = mode; c.t = 0; }; c.fish = c.fish.filter(o => o.state === 'idle'); if (!c.fish.length) return true; c.t += dt; const other = c.pair, m = middle(c), full = fullSpeed(p);
    if (c.mode === 'calm') { if (c.alarm < .3 || !other.fish.length) return false; to(other.mode === 'ball' ? 'calm' : 'brace'); if (c.mode === 'calm') return false; c.gone = 0; c.spent = false; addRipple(s, m.x, m.y, 40, '#c9fff2'); }
    if (c.mode === 'ball') {
      const b = c.ball, far = Math.hypot(p.x - b.x, p.y - b.y); if (b.t > B.HOLD && far > B.LEAVE || b.t > 2 * B.HOLD) { to('calm'); c.alarm = 0; c.x = m.x; c.y = m.y; for (const o of c.fish) o.bunch = 0; return false; }
      if (b.lead === c) { b.t += dt; b.a += B.TURN * dt * (b.lead === c ? 1 : 0); if (!c.fish.length) b.lead = other; }
      for (const o of c.fish) { const k = o.ringAt, r = B.RING[k % 2] * (1 + .06 * Math.sin(b.a * 2 + k)), a = b.a * (k % 2 ? .8 : 1.15) + k * 2.399, tx = b.x + Math.cos(a) * r - o.x, ty = b.y + Math.sin(a) * r - o.y, v = r * B.TURN; let want = { x: tx * 3.2 - Math.sin(a) * v, y: ty * 3.2 + Math.cos(a) * v }; const l = Math.hypot(want.x, want.y); if (l > 150) want = { x: want.x / l * 150, y: want.y / l * 150 }; o.quick = 2200; swim(s, o, want, 7, [], dt); o.bunch = 0; }
      c.x = m.x; c.y = m.y; c.alarm = 0; return true;
    }
    const goal = other.fish.length ? middle(other) : c.goal || other.home; c.goal = goal; const dx = goal.x - m.x, dy = goal.y - m.y, d = Math.hypot(dx, dy) || 1, face = Math.atan2(dy, dx), gap = Math.hypot(p.x - m.x, p.y - m.y) - p.radius;
    if (other.fish.length && d < B.MEET) { closeUp(s, c, other); return true; }
    if (c.mode === 'brace' && c.t > C.BRACE_SEC + .1) { to('kick'); if (gap < 420) farSound('flutter', C.KICK_LONG * p.radius / (C.KICK * full)); }
    if (c.mode === 'kick' && (c.gone += C.KICK * full * dt) > C.KICK_LONG * p.radius) to('coast');
    if (c.mode === 'coast' && (gap > 330 && c.t > 2.5 && d > 200 || !other.fish.length && c.t > 4)) { to('calm'); c.alarm = 0; c.x = m.x; c.y = m.y; for (const o of c.fish) o.bunch = 0; return false; }
    c.heading = turnTo(c.heading + Math.max(-6, Math.min(6, turnTo(face - c.heading) * 9)) * dt); const cs = Math.cos(c.heading), sn = Math.sin(c.heading), pace = c.mode === 'kick' ? C.KICK * full : c.mode === 'coast' ? C.COAST * full : 0;
    for (const o of c.fish) {
      const tx = m.x + (o.slot.x * cs - o.slot.y * sn) * .85 - o.x, ty = m.y + (o.slot.x * sn + o.slot.y * cs) * .85 - o.y, list = barriers(s, o, 60), bunch = c.mode === 'brace' ? 1 : c.mode === 'kick' ? -1 : 0; o.bunch = (o.bunch || 0) + (bunch - (o.bunch || 0)) * (1 - Math.exp(-14 * dt)); o.quick = c.mode === 'coast' ? 1500 : 5200;
      if (!pace) swim(s, o, { x: 0, y: 0 }, 8, list, dt, face); else { if (c.mode === 'kick') o.swim = Math.max(o.swim, pace * .9 * Math.min(1, c.t / .08)); 
        // a hole right on their tails parts them, as it parts any shoal: some slip to the left of it and some to the right, and only the rest go on
        const ex = o.x - p.x, ey = o.y - p.y, e = Math.hypot(ex, ey) || 1, f = soft01((p.radius + B.PART - e) / 60), side = ex * -dy + ey * dx + (o.slot.y || .1) * d * .6 > 0 ? 1 : -1, out = f * C.STEADY * .9 * full, k = 1 - .7 * f;
        swim(s, o, { x: dx / d * pace * k + tx * 1.4 * k - dy / d * side * out + ex / e * out * .35, y: dy / d * pace * k + ty * 1.4 * k + dx / d * side * out + ey / e * out * .35 }, 4.5, list, dt); }
      if (pace && s.bubbles.length < 90 && Math.random() < dt * (c.mode === 'kick' ? 16 : 5 * Math.max(0, 1 - c.t / 2.5))) s.bubbles.push({ x: o.x, y: o.y, t: 0, r: 2.4 + Math.random() * 3 });
    }
    c.x = m.x; c.y = m.y; return true;
  }
  function closeUp(s, c, other) {
    const a = middle(c), z = middle(other), k = other.fish.length / (c.fish.length + other.fish.length), b = { x: a.x + (z.x - a.x) * k, y: a.y + (z.y - a.y) * k, t: 0, a: 0, lead: c }; let n = 0;
    for (const q of [c, other]) { q.mode = 'ball'; q.t = 0; q.ball = b; q.alarm = 0; for (const o of q.fish) o.ringAt = n++; } addRipple(s, b.x, b.y, 74, '#ffe082'); if (Math.hypot(s.player.x - b.x, s.player.y - b.y) < 620) farSound('ball'); s.balls = (s.balls || 0) + 1;
  }

  // THE LAST TIDE (D-27), on trial on the wide coast. THE OPENING PAIR: beside the trench a dinghy lies on one low flat and a few crabs paddle over another.
  // One and the same water does for both: over to the dinghy, and it floats while the crabs are left on wet sand. Nobody says a word about it.
  // THE SHORT CUT: a long sandbank with a low bar in its middle. The boats behind it look at the bar again and again. Dry: they have to sail right round.
  // Flooded: they lift their bows and slip across, one after the other, into the cove where the hole may be waiting. If the water goes, they are left lying on the bar.
  const ISLES = {
    PAIR: [[-1232, -78, 64, 1.3], [-1232, 98, 58, 3.3]], // how far inland, how far along, how wide, how high: the crabs' flat, the dinghy's
    BANK: { at: [-800, 0], half: 215, wide: 44, high: 27, bar: 13.4, gap: 46 },
    BOATS: 3, OFF: 138, ROUND: 92,       // How many sail there, how far from the bar they lie, how wide they go round an end
    NOTICE: 215,                         // How near a rush alarms them. They part, some round one end and some round the other
    KEEL: 2.6, LOOK_SEC: 6.5             // How deep the bar must be under water, and how often one goes to look
  };
  // The ground these add to the wide coast: [how far inland, how far along] -> height, or far below
  function isleAt(d, v) {
    let h = -99; const I = ISLES, B = I.BANK; for (const [a, b, r, top] of I.PAIR) { const q = Math.hypot(d - a, v - b) / r; h = Math.max(h, top - 46 * soft01((q - .8) / .95)); }
    const on = Math.abs(v - B.at[1]), off = Math.abs(d - B.at[0]), end = Math.max(0, on - B.half + B.wide), q = Math.hypot(off, end) / B.wide, crest = B.bar + (B.high - B.bar) * soft01((on - B.gap) / 46);
    return Math.max(h, crest - (crest + 46) * soft01((q - .42) / 1.5));
  }
  const barDeep = s => { const t = s.tide, B = ISLES.BANK; let deep = 99; for (const d of [-24, 0, 24]) { const q = onCoast(B.at[0] + d, B.at[1]); deep = Math.min(deep, onMap(t, t.level, q.x, q.y) - onMap(t, t.land, q.x, q.y)); } return deep; };
  const cove = (side, k = 0) => { const B = ISLES.BANK, q = onCoast(B.at[0] + side * (ISLES.OFF + (k === 1 ? 34 : 0)), B.at[1] + (k - 1) * 62); return q; }; // side -1: out to sea, 1: toward the coast

  function stepFork(s, o, dt) {
    const C = CHASE, I = ISLES, B = I.BANK, p = s.player, t = s.tide, f = o.fork, m = o.shy, full = fullSpeed(p), to = mode => { f.mode = mode; f.t = 0; }, dx = o.x - p.x, dy = o.y - p.y, gap = Math.hypot(dx, dy) - p.radius - o.radius; f.t += dt;
    const deep = s.barDeep, wet = deep > I.KEEL, rush = eatable(p, o) ? rushAt(p, o.x, o.y) * soft01((I.NOTICE + 50 - gap) / 50) : 0; m.wary = Math.max(0, Math.min(1, m.wary + (rush > .05 ? rush / TUNING.SHY_NOTICE_SEC : -1 / 1.2) * dt));
    const home = cove(f.side, f.k), gate = side => onCoast(B.at[0] + side * 74, B.at[1]), sailTo = (q, pace, most, list, near = 26) => { const ax = q.x - o.x, ay = q.y - o.y, a = Math.hypot(ax, ay) || 1, v = near ? pace : Math.min(pace, a); swim(s, o, { x: ax / a * v, y: ay / a * v }, most, list, dt); return a < (near || 20); };
    const hole = (inland(p.x, p.y) - B.at[0]) * f.side, onMySide = hole > 20 && Math.abs(across(p.x, p.y) - B.at[1]) < 190; let bow = 0; o.quick = 0;
    const cut = () => { to('bow'); f.way = [gate(f.side), gate(-f.side), cove(-f.side, f.k)]; f.short = true; }, round = () => { const v = across(p.x, p.y) - B.at[1], end = f.end || (f.end = f.k === 1 ? v > 0 ? -1 : 1 : f.k - 1), q = (d, w) => onCoast(B.at[0] + d, B.at[1] + end * w); to('bow'); f.short = false; f.way = [q(f.side * 100, B.half + 10), q(0, B.half + I.ROUND), q(-f.side * 100, B.half + 10), cove(-f.side, f.k)]; };
    if (f.mode === 'rest') {
      f.end = 0; const looks = (s.timeElapsed / I.LOOK_SEC + f.k / 3) % 1 < .34 && !onMySide, go = looks ? gate(f.side) : home, e = Math.hypot(go.x - o.x, go.y - o.y), list = barriers(s, o, 75);
      if (looks && e < 34) { const q = onCoast(...B.at); swim(s, o, { x: 0, y: 0 }, 1.6, list, dt, Math.atan2(q.y - o.y, q.x - o.x)); } else sailTo(go, 62, 1.7, list, 0);
      if (wet && !onMySide) { f.wet = (f.wet || 0) + dt; if (f.wet > .25 + f.k * .3) cut(); } else f.wet = 0;
      if (hole < 20 && gap > 70) m.wary = 0; // whoever rushes about behind the bank is no worry
      if (f.mode === 'rest' && m.wary >= 1) { addRipple(s, o.x, o.y, o.radius * 1.15, '#fff3dc'); if (wet && !onMySide) cut(); else round(); }
    } else if (f.mode === 'bow') { // the bow comes up and points where it will go, before it goes
      bow = 1; const q = f.way[0]; swim(s, o, { x: 0, y: 0 }, 5, [], dt, Math.atan2(q.y - o.y, q.x - o.x)); if (f.t > .34) { to('kick'); f.gone = 0; if (gap < 420) farSound('flutter', C.KICK_LONG * p.radius / (C.KICK * full)); }
    } else if (f.mode === 'aground') {
      o.swim = 0; o.vel = null; if (deep > I.KEEL * .8) to('go');
    } else {
      const last = f.way.length === 1, over = f.short && f.way.length === 2, pace = f.mode === 'kick' || over ? C.KICK * full : f.short || last ? C.COAST * full : C.STEADY * full; bow = f.mode === 'kick' || over ? .7 : 0; o.quick = 3200;
      if (f.mode === 'kick' && (f.gone += o.swim * dt) > C.KICK_LONG * p.radius) f.mode = 'go';
      if (over && Math.abs(inland(o.x, o.y) - B.at[0]) < 34) { if (deep < I.KEEL * .5) { to('aground'); addRipple(s, o.x, o.y, 34, '#ffe7c4'); } else if (!f.slap) { f.slap = true; farSound('slap'); } }
      if (sailTo(f.way[0], pace, 3.6, f.short ? [] : barriers(s, o, 75), last ? 20 : 34) || f.short && f.way.length === 2 && (inland(o.x, o.y) - B.at[0]) * -f.side > 60) { f.way.shift(); if (!f.way.length) { f.side = -f.side; f.slap = false; m.wary = 0; f.wet = -2.5; to('rest'); if (f.short) f.cuts = (f.cuts || 0) + 1; } }
    }
    const ground = f.mode === 'aground'; o.shut = o.quiet = ground; o.heel = (o.heel || 0) + ((ground ? 1 : 0) - (o.heel || 0)) * (1 - Math.exp(-4 * dt)); f.bow = (f.bow || 0) + (bow - (f.bow || 0)) * (1 - Math.exp(-9 * dt));
  }
