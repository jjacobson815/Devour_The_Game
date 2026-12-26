  // =========================================================================
  // THE POWER-UP TEST (think tank decision D-01). At Size 2 one pair of remnants appears, left and right of the hole's way.
  // Swallowing one gives its effect and the other collapses. Nothing here moves the hole or changes how it steers.
  // =========================================================================
  const REMNANT = {
    SECONDS: 15,            // An effect lasts this long, or until Size 3
    AWAY: [115, 145],       // World units from the hole: the nearest of these that fits, clear of the boss
    RADIUS: 18,             // For taking it
    LOOKS: 30,              // As it is drawn
    SHOW_SEC: 2.4,          // As the pair appears everything else goes dim for this long. The game runs on
    SLOW_REACH_RADII: 7,    // Time dilation: SLOW_REACH_RADII and SLOW_AT_RIM while it is on, and it holds fleeing prey too
    SLOW_AT_RIM: 0.15,
    FADE_SEC: 0.3,          // ...it comes and goes over this long, inside its 15 seconds
    COLLAPSE_SEC: 0.5
  };
  const POWERS = {
    time: { name: 'Time dilation', does: 'Prey near you slows', on: 'Time dilation: prey near you is slow', color: '#7fdcff', rgb: [70, 190, 255] },
    horizon: { name: 'Event horizon', does: 'Swallow one size up', on: 'Event horizon: Size 3 things fit', color: '#ff8a3c', rgb: [255, 110, 30] }
  };

  // Which one is on the left swaps every time a pair appears, also after the page was closed
  let timeOnLeft = true;
  try { timeOnLeft = localStorage.getItem('accretion-pair-left') !== 'horizon'; } catch (e) { /* then it only swaps while the page is open */ }

  // Each goes straight out to its side. Where the board ends or the boss is, it swings round toward the hole's back just far enough
  function pairSpot(s, heading, side) {
    const p = s.player, b = s.boss, most = TUNING.WORLD_HALF_SIZE - 40;
    for (let i = 0; i <= 36; i++) for (let d = REMNANT.AWAY[0]; d <= REMNANT.AWAY[1]; d += 6) {
      const a = heading + side * (Math.PI / 2 + i * Math.PI / 72), x = p.x + Math.cos(a) * d, y = p.y + Math.sin(a) * d;
      if (Math.max(Math.abs(x), Math.abs(y)) < most && Math.hypot(x - b.x, y - b.y) > b.radius + REMNANT.RADIUS + 12) return { x, y };
    }
    return { x: p.x + Math.cos(heading + side * Math.PI / 2) * REMNANT.AWAY[0], y: p.y + Math.sin(heading + side * Math.PI / 2) * REMNANT.AWAY[0] };
  }

  function showPair(s) {
    const keys = timeOnLeft ? ['time', 'horizon'] : ['horizon', 'time'];
    s.pair = keys.map((key, i) => ({ key, side: i ? 'right' : 'left', state: 'waiting', t: 0, ...pairSpot(s, s.way || 0, i ? 1 : -1) })); // (y runs down the screen, so right is +90 degrees)
    s.pairAt = s.timeElapsed;
    timeOnLeft = !timeOnLeft;
    try { localStorage.setItem('accretion-pair-left', timeOnLeft ? 'time' : 'horizon'); } catch (e) { /* see above */ }
    announce(s, 'Pick a power-up', 'Steer into one of the two', '#ffe9b0', 3.2);
    sound.playTierUp();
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
    addRipple(s, r.x, r.y, REMNANT.RADIUS, POWERS[r.key].color);
  }

  function stepRemnants(s, dt) {
    const p = s.player;
    if (Math.hypot(p.vx, p.vy) > 20) s.way = Math.atan2(p.vy, p.vx);
    if (!s.pair && p.tier === 2) showPair(s);
    if (!s.pair) return;
    for (const r of s.pair) {
      r.t += dt;
      if (r.state === 'waiting') {
        if (p.tier > 2) collapse(s, r); // too late: the test is about Size 2 only
        else if (Math.hypot(r.x - p.x, r.y - p.y) < p.radius * TUNING.SWALLOW_CORE_MULTIPLIER + REMNANT.RADIUS * 0.15) {
          r.state = 'taken';
          r.t = 0;
          s.power = { key: r.key, left: REMNANT.SECONDS };
          s.took = r.key;
          for (const q of s.pair) if (q !== r) collapse(s, q);
          addBurst(s, p.x, p.y, POWERS[r.key].color, 16);
          addRipple(s, p.x, p.y, p.radius * 1.3, POWERS[r.key].color);
          sound.playTierUp();
          announce(s, POWERS[r.key].name + '!', POWERS[r.key].does + ' for ' + REMNANT.SECONDS + ' seconds', POWERS[r.key].color, 2.8);
        }
      }
    }
    const power = s.power;
    if (power && ((power.left -= dt) <= 0 || p.tier > 2)) { s.power = null; announce(s, POWERS[power.key].name + ' is over', '', POWERS[power.key].color, 1.8); }
    if (s.news && (s.news.left -= dt) <= 0) s.news = null;
    const on = s.power ? s.power.key : '';
    p.over = on === 'horizon' ? 1 : 0;
    const want = on === 'time' && s.power.left > REMNANT.FADE_SEC ? 1 : 0, step = dt / REMNANT.FADE_SEC;
    p.dilates = Math.max(0, Math.min(1, (p.dilates || 0) + Math.max(-step, Math.min(step, want - (p.dilates || 0)))));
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

  // While the pair is new the rest of the picture goes dim. Drawn first, so everything else on this canvas stays bright
  function drawPairLight(s, c) {
    const list = s.pair ? s.pair.filter(r => r.state === 'waiting') : []; if (!list.length) return;
    const t = s.timeElapsed - s.pairAt, k = viewZoom(), dim = .62 * soft01(t / .2) * (1 - soft01((t - REMNANT.SHOW_SEC + .7) / .7)), hole = project(s.player.x, s.player.y);
    c.save();
    if (dim > .01) {
      c.fillStyle = `rgba(8, 3, 10, ${dim})`; c.fillRect(0, 0, canvasW, canvasH); c.globalCompositeOperation = 'destination-out';
      for (const [q, r] of [[hole, s.player.radius * 2.6 * k], ...list.map(r => [project(r.x, r.y, 26), 95 * k])]) { const g = c.createRadialGradient(q.x, q.y, r * .45, q.x, q.y, r); g.addColorStop(0, '#000'); g.addColorStop(1, 'rgba(0, 0, 0, 0)'); c.fillStyle = g; c.beginPath(); c.arc(q.x, q.y, r, 0, 7); c.fill(); }
    }
    c.globalCompositeOperation = 'lighter';
    for (const r of list) { // a column of light above each, for as long as it waits
      const q = project(r.x, r.y), foot = project(r.x, r.y, 66).y, w = REMNANT.LOOKS * .8 * k, h = 330 * k * soft01(r.t / .4), g = c.createLinearGradient(0, foot, 0, foot - h), a = .5 + .14 * Math.sin(s.timeElapsed * 4), [R, G, B] = POWERS[r.key].rgb;
      g.addColorStop(0, `rgba(${R}, ${G}, ${B}, ${a})`); g.addColorStop(1, `rgba(${R}, ${G}, ${B}, 0)`); c.fillStyle = g; c.fillRect(q.x - w, foot - h, w * 2, h); c.fillRect(q.x - w * .45, foot - h, w * .9, h);
      if (t < REMNANT.SHOW_SEC + .8) { // dots running from the hole to it
        const from = s.player.radius * 1.7 * k, dx = q.x - hole.x, dy = q.y - hole.y, d = Math.hypot(dx, dy) || 1; c.fillStyle = POWERS[r.key].color;
        for (let i = 0; i < 5; i++) { const u = (i / 5 + t * .9) % 1, at = from + (d - from) * u; if (d > from) { c.globalAlpha = Math.sin(u * Math.PI); c.beginPath(); c.arc(hole.x + dx / d * at, hole.y + dy / d * at, 4.5, 0, 7); c.fill(); } } c.globalAlpha = 1;
      }
    }
    c.restore();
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
    if (s.news) {
      const n = s.news, t = n.of - n.left, low = canvasH < 480, big = Math.min(40, canvasW * .078, canvasH * .07), pop = 1 + .25 * (1 - soft01(t / .22)), y = low ? canvasH - 44 : Math.min(canvasH - 90, Math.max(canvasH * .72, hole.y + p.radius * 1.4 * viewZoom() + 76)); any = true;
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
      const over = q.y - 66 * viewZoom() - H / 2, y = !off && over < hudLow + 10 + H / 2 ? q.y + 46 * viewZoom() + H / 2 : over; // under it where the panels leave no room above
      return { r, q, off, x: Math.max(8 + W / 2, Math.min(canvasW - 8 - W / 2, q.x)), y: Math.max(hudLow + 10 + H / 2, Math.min(canvasH - 58 - H / 2, y)) };
    });
    if (signs.length === 2) { const [a, b] = signs; if (Math.abs(a.x - b.x) < W + 6 && Math.abs(a.y - b.y) < H + 8) { const up = a.q.y <= b.q.y ? a : b, low = up === a ? b : a, gap = H + 8 - (low.y - up.y); if (up.y - gap > hudLow + 10 + H / 2) up.y -= gap; else low.y += gap; } }
    c.save(); c.textAlign = 'center'; c.textBaseline = 'middle';
    for (const { r, q, off, x, y } of signs) {
      const P = POWERS[r.key]; c.globalAlpha = Math.min(1, r.t / .25);
      if (off) { // an arrow on the side of the sign that faces it
        const a = Math.atan2(q.y - y, q.x - x), k = Math.min((W / 2 + 4) / Math.max(.01, Math.abs(Math.cos(a))), (H / 2 + 4) / Math.max(.01, Math.abs(Math.sin(a))));
        c.save(); c.translate(x + Math.cos(a) * k, y + Math.sin(a) * k); c.rotate(a); c.fillStyle = P.color; c.beginPath(); c.moveTo(10, 0); c.lineTo(-4, -9); c.lineTo(-4, 9); c.fill(); c.restore();
      } else if (!gfx) { c.fillStyle = r.key === 'time' ? P.color : '#000'; c.strokeStyle = P.color; c.lineWidth = 5; c.beginPath(); c.arc(q.x, q.y, REMNANT.RADIUS * viewZoom(), 0, 7); c.fill(); c.stroke(); }
      const L = x - W / 2, T = y - H / 2, R = 11; c.beginPath(); c.moveTo(L + R, T); c.arcTo(L + W, T, L + W, T + H, R); c.arcTo(L + W, T + H, L, T + H, R); c.arcTo(L, T + H, L, T, R); c.arcTo(L, T, L + W, T, R); c.closePath();
      c.fillStyle = 'rgba(20, 8, 16, 0.9)'; c.fill(); c.strokeStyle = P.color; c.lineWidth = 3; c.stroke();
      c.fillStyle = P.color; c.font = `700 ${W > 160 ? 20 : 17}px sans-serif`; c.fillText(P.name, x, y - H * .19); c.fillStyle = '#fdf2f4'; c.font = `${W > 160 ? 15.5 : 13.5}px sans-serif`; c.fillText(P.does, x, y + H * .24);
    }
    c.restore();
    return true;
  }

