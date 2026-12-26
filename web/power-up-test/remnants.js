  // =========================================================================
  // THE POWER-UP TEST (think tank decisions D-01 and D-03). At Size 2 one pair of remnants appears, left and right of the hole's way.
  // Staying over one until the ring fills gives its effect, and the other collapses. Nothing here moves the hole or changes how it steers.
  // =========================================================================
  const REMNANT = {
    SECONDS: 15,            // An effect lasts this long, or until Size 3
    AWAY: [115, 145],       // World units from the hole: the nearest of these that fits, clear of the boss
    LOOKS: 36,              // Radius as it is drawn: larger than the prey around it
    HOLD_SEC: 0.5,          // Taking one: stay over it this long, while the ring fills
    HOLD_REACH: 14,         // How far off its middle still counts, beyond the hole's own radius
    HOLD_SPEEDS: [160, 205],// World units/sec: up to the first the ring fills at full rate, from the second on not at all (a Size 2 hole's full speed is 229)
    HOLD_DRAIN_SEC: 1.2,    // Leave early, and a full ring takes this long to empty
    WAVES_SEC: 2.4,         // How long space ripples from the two spots
    SLOW_REACH_RADII: 7,    // Time dilation: SLOW_REACH_RADII and SLOW_AT_RIM while it is on, and it holds fleeing prey too
    SLOW_AT_RIM: 0.15,
    FADE_SEC: 0.3,          // ...it comes and goes over this long, inside its 15 seconds
    COLLAPSE_SEC: 0.5,
    END_SEC: 0.7            // The look of an effect fades over this long once it is over (the effect itself is gone at once)
  };
  const POWERS = {
    time: { name: 'Time dilation', does: 'Prey near you slows', on: 'Time dilation: prey near you is slow', color: '#7fdcff', rgb: [70, 190, 255] },
    horizon: { name: 'Event horizon', does: 'Swallow one size up', on: 'Event horizon: Size 3 things fit', color: '#ffc62e', rgb: [255, 180, 20] }
  };

  // Which one is on the left swaps every time a pair appears, also after the page was closed
  let timeOnLeft = true;
  try { timeOnLeft = localStorage.getItem('accretion-pair-left') !== 'horizon'; } catch (e) { /* then it only swaps while the page is open */ }

  let firstPair = true;
  try { firstPair = !localStorage.getItem('accretion-pair-seen'); } catch (e) { /* then it is the first after every visit */ }

  // A few soft notes, one after the other
  function chime(notes, apart, type, long) {
    if (sound.muted || !sound.ctx) return;
    const c = sound.ctx;
    notes.forEach((f, i) => {
      const osc = c.createOscillator(), gain = c.createGain(), t = c.currentTime + i * apart;
      osc.type = type;
      osc.frequency.setValueAtTime(f, t);
      gain.gain.setValueAtTime(0.0001, t);
      gain.gain.linearRampToValueAtTime(TUNING.SOUND_MASTER_VOLUME * 0.6, t + 0.03);
      gain.gain.exponentialRampToValueAtTime(0.0001, t + long);
      osc.connect(gain);
      gain.connect(sound.out);
      osc.start(t);
      osc.stop(t + long + 0.05);
    });
  }

  // Each goes straight out to its side. Where the board ends or the boss is, it swings round toward the hole's back just far enough
  function pairSpot(s, heading, side) {
    const p = s.player, b = s.boss, most = TUNING.WORLD_HALF_SIZE - 40;
    for (let i = 0; i <= 36; i++) for (let d = REMNANT.AWAY[0]; d <= REMNANT.AWAY[1]; d += 6) {
      const a = heading + side * (Math.PI / 2 + i * Math.PI / 72), x = p.x + Math.cos(a) * d, y = p.y + Math.sin(a) * d;
      if (Math.max(Math.abs(x), Math.abs(y)) < most && Math.hypot(x - b.x, y - b.y) > b.radius + 30) return { x, y };
    }
    return { x: p.x + Math.cos(heading + side * Math.PI / 2) * REMNANT.AWAY[0], y: p.y + Math.sin(heading + side * Math.PI / 2) * REMNANT.AWAY[0] };
  }

  function showPair(s) {
    const keys = timeOnLeft ? ['time', 'horizon'] : ['horizon', 'time'];
    s.pair = keys.map((key, i) => ({ key, side: i ? 'right' : 'left', state: 'waiting', t: 0, ...pairSpot(s, s.way || 0, i ? 1 : -1) })); // (y runs down the screen, so right is +90 degrees)
    s.pairAt = s.timeElapsed;
    timeOnLeft = !timeOnLeft;
    try { localStorage.setItem('accretion-pair-left', timeOnLeft ? 'time' : 'horizon'); } catch (e) { /* see above */ }
    s.wavesAt = s.timeElapsed;
    s.teach = firstPair; // the hint, only the first time ever, until one is taken or both are gone
    firstPair = false;
    try { localStorage.setItem('accretion-pair-seen', '1'); } catch (e) { /* see above */ }
    if (s.teach && TOUCH) hintPillEl.classList.add('faded');
    toastEl.classList.remove('show');
    chime([196, 293.66, 392, 587.33], .11, 'sine', .9);
  }

  // Large words in the middle of the picture, below the hole. Nothing stops for them
  function announce(s, title, more, color, seconds) {
    s.news = { title, more, color, left: seconds, of: seconds };
    toastEl.classList.remove('show'); // one message at a time
    if (TOUCH) hintPillEl.classList.add('faded');
  }

  function collapse(s, r) {
    r.state = 'collapsing';
    r.t = 0;
    addRipple(s, r.x, r.y, REMNANT.LOOKS * .6, POWERS[r.key].color);
  }

  function stepRemnants(s, speed, dt) {
    const p = s.player;
    if (Math.hypot(p.vx, p.vy) > 20) s.way = Math.atan2(p.vy, p.vx);
    if (!s.pair && p.tier === 2) showPair(s);
    if (!s.pair) return;
    for (const r of s.pair) {
      r.t += dt;
      if (r.state === 'waiting') {
        if (p.tier > 2) collapse(s, r); // too late: the test is about Size 2 only
        else {
          const [slow, fast] = REMNANT.HOLD_SPEEDS, over = Math.hypot(r.x - p.x, r.y - p.y) < p.radius + REMNANT.HOLD_REACH, rate = over ? Math.max(0, Math.min(1, (fast - speed) / (fast - slow))) : 0;
          r.fill = Math.max(0, Math.min(1, (r.fill || 0) + (rate > 0 ? rate * dt / REMNANT.HOLD_SEC : over ? 0 : -dt / REMNANT.HOLD_DRAIN_SEC)));
        }
        if (r.state === 'waiting' && r.fill >= 1) {
          r.state = 'taken';
          r.t = 0;
          s.power = { key: r.key, left: REMNANT.SECONDS };
          s.took = r.key;
          s.wavesAt = s.timeElapsed;
          for (const q of s.pair) if (q !== r) collapse(s, q);
          addBurst(s, p.x, p.y, POWERS[r.key].color, 34);
          addRipple(s, p.x, p.y, p.radius * 1.3, POWERS[r.key].color);
          sound.playTierUp();
          announce(s, POWERS[r.key].name + '!', POWERS[r.key].does + ' for ' + REMNANT.SECONDS + ' seconds', POWERS[r.key].color, 2.8);
        }
      }
    }
    const power = s.power;
    if (power && ((power.left -= dt) <= 0 || p.tier > 2)) { // over, by the clock or because Size 3 came first: either way it is seen and heard now
      s.power = null;
      s.ending = { key: power.key, from: Math.max(0, power.left) / REMNANT.SECONDS, t: 0 };
      announce(s, POWERS[power.key].name + ' is over', p.tier > 2 ? 'You reached Size 3' : '', POWERS[power.key].color, 1.8);
      chime([440, 329.63, 220], .13, 'triangle', .5);
    }
    if (s.ending && (s.ending.t += dt / REMNANT.END_SEC) >= 1) s.ending = null;
    s.teach = s.teach && s.pair.some(r => r.state === 'waiting');
    if (s.news && (s.news.left -= dt) <= 0) s.news = null;
    const on = s.power ? s.power.key : '';
    p.over = on === 'horizon' ? 1 : 0;
    const want = on === 'time' && s.power.left > REMNANT.FADE_SEC ? 1 : 0, step = dt / REMNANT.FADE_SEC;
    p.dilates = Math.max(0, Math.min(1, (p.dilates || 0) + Math.max(-step, Math.min(step, want - (p.dilates || 0)))));
  }

  // How strongly an effect is seen, 0 to 1, and how full its ring is
  function lookOf(s, key) {
    if (s.power && s.power.key === key) return { k: soft01((REMNANT.SECONDS - s.power.left) / .35), ring: s.power.left / REMNANT.SECONDS };
    const e = s.ending;
    return e && e.key === key ? { k: 1 - soft01(e.t), ring: e.from * (1 - soft01(e.t / .8)) } : { k: 0, ring: 0 };
  }

  // The size the hole swallows at, which is not always its own
  const bite = p => p.tier + (p.over || 0);

  // As the pair appears the view pulls back at once, and on a narrow screen as far as it takes to show both
  function pairZoom(s, usual) {
    if (!s.pair || s.timeElapsed - s.pairAt > 2.5 || s.pair.some(r => r.state !== 'waiting')) return null;
    let zoom = usual; const c = s.camera, cs = Math.cos(orbit.turn), sn = Math.sin(orbit.turn);
    for (const r of s.pair) zoom = Math.min(zoom, (canvasW / 2 - 46) / (Math.max(1, Math.abs((r.x - c.x) * cs - (r.y - c.y) * sn)) * ISO_SCALE * orbit.zoom));
    return Math.max(.5, zoom);
  }

  // A column of light above each remnant for as long as it waits, and at first dots that run to it from the hole
  function drawPairLight(s, c) {
    const list = s.pair ? s.pair.filter(r => r.state === 'waiting') : []; if (!list.length) return;
    const t = s.timeElapsed - s.pairAt, k = viewZoom(), hole = project(s.player.x, s.player.y);
    c.save();
    c.globalCompositeOperation = 'lighter';
    for (const r of list) {
      const q = project(r.x, r.y), foot = project(r.x, r.y, 80).y, w = REMNANT.LOOKS * .6 * k, h = 330 * k * soft01(r.t / .4), g = c.createLinearGradient(0, foot, 0, foot - h), a = .5 + .14 * Math.sin(s.timeElapsed * 4), [R, G, B] = POWERS[r.key].rgb;
      g.addColorStop(0, `rgba(${R}, ${G}, ${B}, ${a})`); g.addColorStop(1, `rgba(${R}, ${G}, ${B}, 0)`); c.fillStyle = g; c.fillRect(q.x - w, foot - h, w * 2, h); c.fillRect(q.x - w * .45, foot - h, w * .9, h);
      if (t < 3.2) { // dots running from the hole to it
        const from = s.player.radius * 1.7 * k, dx = q.x - hole.x, dy = q.y - hole.y, d = Math.hypot(dx, dy) || 1; c.fillStyle = POWERS[r.key].color;
        for (let i = 0; i < 5; i++) { const u = (i / 5 + t * .9) % 1, at = from + (d - from) * u; if (d > from) { c.globalAlpha = Math.sin(u * Math.PI); c.beginPath(); c.arc(hole.x + dx / d * at, hole.y + dy / d * at, 4.5, 0, 7); c.fill(); } } c.globalAlpha = 1;
      }
    }
    c.restore();
  }

  // Where the hint stands; the cards keep above it
  const hintLine = () => canvasH < 480 ? canvasH - 44 : Math.min(canvasH - 104, canvasH * .8);

  // Taking one: the ring that fills runs round the hole's rim, on top of everything, so that neither the hole nor the remnant hides it
  function drawHold(s, c) {
    const r = s.pair && s.pair.find(r => r.state === 'waiting' && r.fill > 0); if (!r) return false;
    const q = project(s.player.x, s.player.y), rx = s.player.radius * 1.62 * ISO_SCALE * viewZoom(), ry = rx * Math.sin(orbit.tilt), ring = (part, color, width) => { c.strokeStyle = color; c.lineWidth = width; c.beginPath(); c.ellipse(q.x, q.y, rx, ry, 0, -Math.PI / 2, -Math.PI / 2 + Math.PI * 2 * part); c.stroke(); };
    c.save(); ring(1, 'rgba(20, 8, 16, 0.85)', 15); ring(1, 'rgba(255, 255, 255, 0.28)', 7); ring(r.fill, POWERS[r.key].color, 9); c.restore();
    return true;
  }

  // What has just happened, in large words, and a clock that goes along under the hole while an effect is on
  function drawNews(s, c) {
    let any = false; c.save(); c.textAlign = 'center'; c.textBaseline = 'middle'; c.lineJoin = 'round';
    const p = s.player, hole = project(p.x, p.y);
    if (s.power) {
      const P = POWERS[s.power.key], last = s.power.left < 3, W = 178, y = Math.min(canvasH - 40, hole.y + p.radius * 1.4 * viewZoom() + 26), x = Math.max(W / 2 + 8, Math.min(canvasW - W / 2 - 8, hole.x)); any = true;
      if (last) c.globalAlpha = .7 + .3 * Math.cos(s.power.left * Math.PI * 4);
      c.fillStyle = 'rgba(20, 8, 16, 0.9)'; c.fillRect(x - W / 2, y - 17, W, 34); c.fillStyle = P.color; c.fillRect(x - W / 2, y + 12, W * s.power.left / REMNANT.SECONDS, 5);
      c.font = '700 15px sans-serif'; c.fillText(`${P.name} · ${Math.ceil(s.power.left)} s`, x, y - 3);
    }
    const line = s.news || (s.teach ? { title: 'Choose one.', more: 'Stay over it until the ring fills.', color: '#ffe9b0', of: s.timeElapsed - s.pairAt + 9, left: 9 } : null);
    if (line) {
      const n = line, t = n.of - n.left, low = canvasH < 480, big = Math.min(40, canvasW * .078, canvasH * .07), pop = 1 + .25 * (1 - soft01(t / .22)), y = !s.news ? hintLine() : low ? canvasH - 44 : Math.min(canvasH - 90, Math.max(canvasH * .72, hole.y + p.radius * 1.4 * viewZoom() + 76)); any = true;
      c.globalAlpha = Math.min(1, t / .12, n.left / .4); c.translate(canvasW / 2, y); c.scale(pop, pop); c.strokeStyle = 'rgba(16, 5, 12, 0.92)';
      c.font = `800 ${big}px sans-serif`; c.lineWidth = 8; c.strokeText(n.title, 0, 0); c.fillStyle = n.color; c.fillText(n.title, 0, 0);
      c.font = `600 ${Math.max(15, big * .5)}px sans-serif`; c.lineWidth = 6; c.strokeText(n.more, 0, big * .85); c.fillStyle = '#fff'; c.fillText(n.more, 0, big * .85);
    }
    c.restore();
    powerGlowEl.style.color = s.power ? POWERS[s.power.key].color : powerGlowEl.style.color; // the edge of the whole picture has its colour
    powerGlowEl.classList.toggle('on', Boolean(s.power) && s.status === 'playing');
    return any;
  }
  const powerGlowEl = document.getElementById('powerGlow');

  // A sign over each remnant says what it does. Off the picture it waits at the edge and points the way
  let hudLow = 0, hudFor = '';
  function drawPairSigns(s, c) {
    if (!s.pair) return false;
    const list = s.pair.filter(r => r.state === 'waiting'); if (!list.length) return false;
    if (hudFor !== canvasW + 'x' + canvasH + s.pairAt) { // clear of the panels
      hudFor = canvasW + 'x' + canvasH + s.pairAt;
      hudLow = Math.min(canvasH * .45, document.querySelector('.hud-top').getBoundingClientRect().bottom);
    }
    const W = canvasW < 600 ? 156 : 186, H = canvasW < 600 ? 50 : 58, signs = list.map(r => {
      const q = project(r.x, r.y, 26), off = q.x < 0 || q.x > canvasW || q.y < hudLow || q.y > canvasH;
      const over = q.y - 78 * viewZoom() - H / 2, y = !off && over < hudLow + 10 + H / 2 ? q.y + 54 * viewZoom() + H / 2 : over; // under it where the panels leave no room above
      return { r, q, off, x: Math.max(8 + W / 2, Math.min(canvasW - 8 - W / 2, q.x)), y: Math.max(hudLow + 10 + H / 2, Math.min((s.teach ? hintLine() - 30 : canvasH - 58) - H / 2, y)) };
    });
    if (list.some(r => r.fill > 0)) { // clear of the ring that fills round the hole
      const h = project(s.player.x, s.player.y), rx = s.player.radius * 1.62 * ISO_SCALE * viewZoom() + 8, ry = rx * Math.sin(orbit.tilt) + 4;
      for (const n of signs) if (Math.abs(n.x - h.x) < rx + W / 2 && Math.abs(n.y - h.y) < ry + H / 2) { const above = h.y - ry - H / 2; n.y = n.y < h.y && above > hudLow + 10 + H / 2 ? above : h.y + ry + H / 2; }
    }
    if (signs.length === 2) { const [a, b] = signs; if (Math.abs(a.x - b.x) < W + 6 && Math.abs(a.y - b.y) < H + 8) { const up = a.q.y <= b.q.y ? a : b, low = up === a ? b : a, gap = H + 8 - (low.y - up.y); if (up.y - gap > hudLow + 10 + H / 2) up.y -= gap; else low.y += gap; } }
    c.save(); c.textAlign = 'center'; c.textBaseline = 'middle';
    for (const { r, q, off, x, y } of signs) {
      const P = POWERS[r.key]; c.globalAlpha = Math.min(1, r.t / .25);
      if (off) { // an arrow on the side of the sign that faces it
        const a = Math.atan2(q.y - y, q.x - x), k = Math.min((W / 2 + 4) / Math.max(.01, Math.abs(Math.cos(a))), (H / 2 + 4) / Math.max(.01, Math.abs(Math.sin(a))));
        c.save(); c.translate(x + Math.cos(a) * k, y + Math.sin(a) * k); c.rotate(a); c.fillStyle = P.color; c.beginPath(); c.moveTo(10, 0); c.lineTo(-4, -9); c.lineTo(-4, 9); c.fill(); c.restore();
      } else if (!gfx) { c.fillStyle = r.key === 'time' ? P.color : '#000'; c.strokeStyle = P.color; c.lineWidth = 5; c.beginPath(); c.arc(q.x, q.y, REMNANT.LOOKS * .6 * viewZoom(), 0, 7); c.fill(); c.stroke(); }
      const L = x - W / 2, T = y - H / 2, R = 11; c.beginPath(); c.moveTo(L + R, T); c.arcTo(L + W, T, L + W, T + H, R); c.arcTo(L + W, T + H, L, T + H, R); c.arcTo(L, T + H, L, T, R); c.arcTo(L, T, L + W, T, R); c.closePath();
      c.fillStyle = 'rgba(20, 8, 16, 0.9)'; c.fill(); c.strokeStyle = P.color; c.lineWidth = 3; c.stroke();
      c.fillStyle = P.color; c.font = `700 ${W > 160 ? 20 : 17}px sans-serif`; c.fillText(P.name, x, y - H * .19); c.fillStyle = '#fdf2f4'; c.font = `${W > 160 ? 15.5 : 13.5}px sans-serif`; c.fillText(P.does, x, y + H * .24);
    }
    c.restore();
    return true;
  }

