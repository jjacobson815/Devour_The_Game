  // =========================================================================
  // THE POWER-UP TEST (think tank decisions D-04, D-05 step 1 and D-06). Three remnants turn up in the reef, one at a time.
  // The hole takes one by touching it, and something big happens around it. Nothing here moves the hole or changes how it steers.
  // =========================================================================
  const REMNANT = {
    SECONDS: 15,            // The two effects that last, last this long
    GAP: 2,                 // Quiet after one effect is over, before the next remnant arrives
    AWAY: [400, 560],       // World units from the hole to where one arrives: two to three seconds away at full speed, so you have to go for it
    STAYS: 8,               // Seconds it waits (D-08: 8 to 10). Then it is lost for this level
    ASIDE: 120,             // It never arrives nearer than this to the line the hole is moving along
    DRIFTS: ['horizon'],    // These move across the reef and are gone when they reach its edge
    DRIFT_PACE: [35, 85],   // World units/sec. The slowest hole does 205
    HURRY: 2,               // It flickers for the last of them
    LOOKS: 36,              // Radius as it is drawn: larger than the prey around it
    TOUCH: 14,              // It is taken once its middle is this close to the hole's rim
    WAVES_SEC: 2.4,         // How long space ripples from it
    FREEZE_REACH: 340,      // Time dilation: everything this near stands almost still
    FREEZE_PACE: 0.03,      // ...at this share of its own pace
    FADE_SEC: 0.3,          // ...it comes and goes over this long, inside its seconds
    SURGE_REACH: 300,       // Gravity surge: everything that fits and is this near falls in
    SURGE_SEC: 1.7,         // ...within this long, the nearest first
    SURGE_FOOD: 0.4,        // ...and it arrives where that is worth this much of the climb to the next size, if there is such a place soon
    COLLAPSE_SEC: 0.5,
    END_SEC: 0.7            // The look of an effect fades over this long once it is over (the effect itself is gone at once)
  };
  const POWERS = {
    time: { name: 'Time dilation', does: 'Freezes everything near you', now: 'Everything near you stands still', on: 'Time dilation: go and sweep them up', color: '#7fdcff', rgb: [70, 190, 255] },
    horizon: { name: 'Event horizon', does: 'Swallow one size up', now: 'You can swallow one size up', on: 'Event horizon: bigger things fit', color: '#ffc62e', rgb: [255, 180, 20] },
    surge: { name: 'Gravity surge', does: 'Drags everything in', now: 'Everything near you falls in', on: 'Gravity surge', color: '#6dffa6', rgb: [70, 255, 150] }
  };
  const lasts = key => key === 'surge' ? REMNANT.SURGE_SEC + .5 : REMNANT.SECONDS;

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

  // Where one arrives: near what it is good for, clear of the boss and of anything that is in the way
  function remnantSpot(s, key, school) {
    const p = s.player, b = s.boss, most = TUNING.WORLD_HALF_SIZE - 60, [from, to] = REMNANT.AWAY, at = school ? school.home : p, away = school ? [105, 125] : [from, (from + to) / 2, to];
    const good = key === 'horizon' ? o => o.tier === p.tier + 1 ? o.mass : 0 : o => o.tier <= p.tier ? o.mass : 0, food = s.objects.filter(o => o.state === 'idle' && !o.isBile && !o.isBossAnchor && !o.isBossVesicle && good(o)), reach = key === 'surge' ? REMNANT.SURGE_REACH : 200;
    let best = null;
    for (const d of away) for (let i = 0; i < 24; i++) {
      const a = i * Math.PI / 12, x = at.x + Math.cos(a) * d, y = at.y + Math.sin(a) * d, far = Math.hypot(x - p.x, y - p.y);
      let score = -Math.max(0, Math.max(Math.abs(x), Math.abs(y)) - most) * 20 - Math.max(0, b.radius + 70 - Math.hypot(x - b.x, y - b.y)) * 20 - Math.max(0, from - far, far - to) * 8;
      if (!school) for (const o of food) if (Math.hypot(x - o.x, y - o.y) < reach) score += good(o);
      for (const o of s.objects) if (o.state === 'idle' && (o.isBile || o.tier > p.tier) && Math.hypot(x - o.x, y - o.y) < o.radius + 30) score -= 60;
      const v = Math.hypot(p.vx, p.vy), dx = x - p.x, dy = y - p.y;
      if (v > 40 && dx * p.vx + dy * p.vy > 0) score -= Math.max(0, REMNANT.ASIDE + 20 - Math.abs(dx * p.vy - dy * p.vx) / v) * 20; // not in the way it is going already
      if (!best || score > best.score) best = { x, y, score };
    }
    return best;
  }

  // The way one drifts: to an edge it reaches just as its time is up, rather across the hole's view than at the hole, and round the boss
  function driftFrom(s, x, y) {
    const p = s.player, edge = TUNING.WORLD_HALF_SIZE - 20, [slow, fast] = REMNANT.DRIFT_PACE; let best = null;
    for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
      const pace = (edge - (x * dx + y * dy)) / REMNANT.STAYS, gap = Math.hypot(p.x - x, p.y - y) || 1, at = ((p.x - x) * dx + (p.y - y) * dy) / gap; let score = -Math.max(0, slow - pace, pace - fast) * 4 - Math.max(0, at) * 150;
      for (let t = 0; t <= REMNANT.STAYS; t++) score -= Math.max(0, s.boss.radius + 70 - Math.hypot(x + dx * pace * t - s.boss.x, y + dy * pace * t - s.boss.y)) * 5;
      if (!best || score > best.score) { const v = Math.max(slow, Math.min(fast, pace)); best = { score, vx: dx * v, vy: dy * v }; }
    }
    return best;
  }

  // Which one comes next, and when. Time dilation comes up beside a school that got away earlier, or else beside the one at the best distance, Event horizon for Size 2, Gravity surge comes last
  function nextRemnant(s) {
    const p = s.player, done = key => s.remnants.some(r => r.key === key), into = (p.mass - s.steps[p.tier - 1]) / (s.steps[p.tier] - s.steps[p.tier - 1]);
    if (p.tier >= 4) return done('surge') ? null : { key: 'surge' };
    if (!done('time')) {
      const mid = (REMNANT.AWAY[0] + REMNANT.AWAY[1]) / 2, near = c => Math.abs(Math.hypot(c.home.x - p.x, c.home.y - p.y) - mid), full = s.schools.filter(c => c.fish.length >= 5).sort((a, b) => near(a) - near(b)), school = full.find(c => c.escaped && near(c) < 160) || (p.tier > 1 || into > .55 ? full[0] : null);
      if (school) return { key: 'time', school };
      if (p.tier === 1) return null;
    }
    if (p.tier < 2) return null;
    return !done('horizon') ? { key: 'horizon' } : !done('surge') ? { key: 'surge' } : null;
  }

  function showRemnant(s, { key, school }) {
    const at = remnantSpot(s, key, school);
    if (key === 'surge' && at.score < REMNANT.SURGE_FOOD * (s.steps[s.player.tier] - s.steps[s.player.tier - 1]) && s.quiet < REMNANT.GAP + 8) return; // there is little to drag in here: a moment later, somewhere else
    const far = Math.hypot(at.x - s.player.x, at.y - s.player.y), stays = REMNANT.STAYS, drift = REMNANT.DRIFTS.includes(key) ? driftFrom(s, at.x, at.y) : { vx: 0, vy: 0 };
    s.remnants.push({ key, x: at.x, y: at.y, state: 'waiting', t: 0, shown: s.played, far, left: stays, stays, vx: drift.vx, vy: drift.vy });
    s.waves = { x: at.x, y: at.y, at: s.timeElapsed, color: POWERS[key].color };
    toastEl.classList.remove('show');
    chime([196, 293.66, 392, 587.33], .11, 'sine', .9);
  }

  // Large words in the middle of the picture, below the hole. Nothing stops for them
  function announce(s, title, more, color, seconds) {
    s.news = { title, more, color, left: seconds, of: seconds };
    toastEl.classList.remove('show'); // one message at a time
    if (TOUCH) hintPillEl.classList.add('faded');
  }

  // Too late: it fades softly, and this level has no other of its kind. No alarm, and nothing else is lost (D-08)
  function lose(s, r) {
    Object.assign(r, { state: 'gone', t: 0 });
    showToast(POWERS[r.key].name + (r.vx || r.vy ? ' drifted away' : ' faded away'));
    chime([293.66], 0, 'sine', .7);
  }

  function take(s, r) {
    const p = s.player, P = POWERS[r.key];
    Object.assign(r, { state: 'taken', t: 0, taken: s.played });
    s.power = { key: r.key, left: lasts(r.key) };
    s.ending = null;
    s.waves = { x: p.x, y: p.y, at: s.timeElapsed, color: P.color };
    addBurst(s, p.x, p.y, P.color, 40);
    for (const k of [1.3, 2.2, 3.4]) addRipple(s, p.x, p.y, p.radius * k, P.color);
    sound.playTierUp();
    announce(s, P.name + '!', P.now, P.color, r.key === 'surge' ? 2 : 2.8);
    if (r.key === 'surge') { chime([98, 82.41, 65.41], .16, 'sawtooth', 1.1); startSurge(s); }
    if (r.key === 'time') chime([1174.66, 880, 659.25, 440], .09, 'sine', 1.2);
    if (r.key === 'horizon') chime([130.81, 196, 261.63, 392], .08, 'triangle', 1);
  }

  // Gravity surge: whatever fits, is loose and lies within reach lets go of the floor. The boss, its anchors and its company stay
  function startSurge(s) {
    const p = s.player, grab = o => {
      const dx = o.x - p.x, dy = o.y - p.y, d = Math.hypot(dx, dy);
      if (o.host) { o.host.riders.splice(o.host.riders.indexOf(o), 1); o.host = null; } // off the back of what carried it
      o.state = 'pulled';
      o.pull = { t: -.45 * d / REMNANT.SURGE_REACH, need: .4 + .6 * d / REMNANT.SURGE_REACH, dx, dy, px: p.x, py: p.y, z: o.z, spin: (o.id % 2 ? 1 : -1) * (3 + o.id % 3) };
      if (o.riders) for (const q of [...o.riders]) grab(q);
    };
    for (const o of [...s.objects]) if ((o.state === 'idle' || o.state === 'riding') && !o.isBile && !o.isBossAnchor && !o.isBossVesicle && eatable(p, o) && Math.hypot(o.x - p.x, o.y - p.y) < REMNANT.SURGE_REACH + o.radius) grab(o);
  }

  function stepSurge(s, dt) {
    const p = s.player;
    for (const o of s.objects) {
      if (o.state !== 'pulled') continue;
      const q = o.pull, t = Math.max(0, Math.min(1, (q.t += dt) / q.need)), k = t * t * (.4 + .6 * t), left = 1 - k, a = 1.5 * k, cs = Math.cos(a), sn = Math.sin(a), x = q.px + (p.x - q.px) * t, y = q.py + (p.y - q.py) * t; // it winds in, faster and faster, to where the hole is by then
      o.x = x + (q.dx * cs - q.dy * sn) * left; o.y = y + (q.dx * sn + q.dy * cs) * left;
      o.z = q.z * left + 46 * Math.sin(Math.PI * Math.min(1, t * 1.05));
      const d = Math.hypot(p.x - o.x, p.y - o.y) || 1;
      o.tipDirX = (p.x - o.x) / d; o.tipDirY = (p.y - o.y) / d; o.tipAngle = q.spin * k;
      if (q.t < 0) { o.wobbleAmp = 1; o.wobblePhase += dt * 30; } // it shakes loose first
      if (t < 1 && !(t > .5 && d < p.radius * .6)) continue;
      Object.assign(o, { state: 'tipping', tipProgress: .3, startX: o.x, startY: o.y, z: 0, oversize: false });
    }
  }

  function stepRemnants(s, dt) {
    const p = s.player;
    s.remnants = s.remnants || [];
    for (const c of s.schools || []) { if (c.alarm >= .95) c.scared = true; else if (c.scared && c.alarm < .5) { c.scared = false; if (c.fish.length >= 5) c.escaped = true; } } // it was rushed, and most of it got away
    const waiting = s.remnants.find(r => r.state === 'waiting');
    s.quiet = waiting || s.power ? 0 : (s.quiet || 0) + dt;
    if (!waiting && !s.power && s.boss.anchorsRemaining > 0 && s.quiet > (s.remnants.length ? REMNANT.GAP : 0)) { const n = nextRemnant(s); if (n) showRemnant(s, n); }
    for (const r of s.remnants) {
      r.t += dt;
      if (r.state !== 'waiting') continue;
      if (r.key === 'horizon' && p.tier >= 4) { r.state = 'gone'; r.t = 0; addRipple(s, r.x, r.y, REMNANT.LOOKS * .6, POWERS[r.key].color); } // nothing is a size above Size 4
      else if ((r.left -= dt) <= 0) lose(s, r);
      else if (r.vx || r.vy) { r.x += r.vx * dt; r.y += r.vy * dt; if (Math.max(Math.abs(r.x), Math.abs(r.y)) > TUNING.WORLD_HALF_SIZE - 18) lose(s, r); }
      if (r.state !== 'waiting') continue;
      if (r.t > .3 && Math.hypot(r.x - p.x, r.y - p.y) < p.radius + REMNANT.TOUCH) take(s, r);
    }
    stepSurge(s, dt);
    const power = s.power;
    if (power && ((power.left -= dt) <= 0 || power.key === 'horizon' && p.tier >= 4)) {
      s.power = null;
      s.ending = { key: power.key, from: Math.max(0, power.left) / lasts(power.key), t: 0 };
      if (power.key !== 'surge') announce(s, POWERS[power.key].name + ' is over', power.left > 0 ? 'You reached Size 4' : '', POWERS[power.key].color, 1.8);
      chime([440, 329.63, 220], .13, 'triangle', .5);
    }
    if (s.ending && (s.ending.t += dt / REMNANT.END_SEC) >= 1) s.ending = null;
    if (s.news && (s.news.left -= dt) <= 0) s.news = null;
    const on = s.power ? s.power.key : '';
    p.over = on === 'horizon' ? 1 : 0;
    const want = on === 'time' && s.power.left > REMNANT.FADE_SEC ? 1 : 0, step = dt / REMNANT.FADE_SEC;
    p.dilates = Math.max(0, Math.min(1, (p.dilates || 0) + Math.max(-step, Math.min(step, want - (p.dilates || 0)))));
  }

  // Time dilation: the share of its own pace a thing keeps where it is. 1 while it is off or out of reach
  function frozenAt(p, x, y) {
    return p.dilates ? 1 - p.dilates * (1 - REMNANT.FREEZE_PACE) * (1 - soft01((Math.hypot(x - p.x, y - p.y) / REMNANT.FREEZE_REACH - .85) / .15)) : 1;
  }
  const frozenSchool = (p, c) => Math.min(1, ...c.fish.map(o => frozenAt(p, o.x, o.y))); // it hangs there as one

  // How strongly an effect is seen, 0 to 1, and how full its ring is
  function lookOf(s, key) {
    const all = lasts(key);
    if (s.power && s.power.key === key) return { k: soft01((all - s.power.left) / .25), ring: s.power.left / all };
    const e = s.ending;
    return e && e.key === key ? { k: 1 - soft01(e.t), ring: e.from * (1 - soft01(e.t / .8)) } : { k: 0, ring: 0 };
  }

  // The size the hole swallows at, which is not always its own
  const bite = p => p.tier + (p.over || 0);

  // The view pulls back a little: as a remnant arrives, just enough to show it, and during a surge and a freeze, to show how far they reach
  function remnantZoom(s, usual) {
    const r = s.remnants && s.remnants.find(r => r.state === 'waiting' && r.t < 2.5), on = s.power && s.power.key;
    if (!r) return on === 'surge' ? usual * .74 : on === 'time' ? usual * .86 : null;
    const q = project(r.x, r.y), dx = Math.abs(q.x - canvasW / 2), dy = q.y - canvasH * .52, room = Math.min((canvasW / 2 - 50) / Math.max(1, dx), (dy < 0 ? canvasH * .52 - Math.min(canvasH * .4, hudBottom()) - 100 : canvasH * .48 - 60) / Math.max(1, Math.abs(dy)));
    return Math.max(usual * .6, Math.min(usual, s.camera.zoom * room));
  }

  // -------------------------------------------------------------------------
  // GROWTH YOU CAN SEE (D-04). Every swallow shows what it gave, in per cent of the bar at the top. Looks only
  // -------------------------------------------------------------------------
  const GAIN = { JOIN_SEC: .8, STAYS_SEC: 1.1, BIG_SEC: 1.7 }; // Small ones that follow each other this quickly run up in one number
  const grown = s => { const p = s.player, a = s.steps[p.tier - 1], b = s.steps[p.tier]; return p.tier - 1 + Math.max(0, Math.min(1, (p.mass - a) / (b - a))); };

  function showGain(s, o, before) {
    const sum = (grown(s) - before) * 100, list = s.gains || (s.gains = []);
    if (sum <= .001) return; // full grown: there is nothing more to give
    if (o.oversize) { list.push({ sum, big: true, t: 0, hit: 0 }); return; }
    const last = list.find(g => !g.big);
    if (last && last.t < GAIN.JOIN_SEC) { last.sum += sum; last.t = 0; last.hit = 1; }
    else { if (last) list.splice(list.indexOf(last), 1); list.push({ sum, big: false, t: 0, hit: 1 }); }
  }

  function stepGains(s, dt) {
    for (const g of s.gains || []) { g.t += dt; g.hit = Math.max(0, g.hit - dt * 6); }
    if (s.gains) s.gains = s.gains.filter(g => g.t < (g.big ? GAIN.BIG_SEC : GAIN.STAYS_SEC));
    // the bar: what has just been won stands out bright, and then becomes part of the rest
    const now = grown(s), tier = Math.floor(Math.min(3.999, now)); s.barFrom = Math.max(tier, s.barFrom || 0);
    s.barWait = now > (s.barWas || 0) ? .3 : Math.max(0, (s.barWait || 0) - dt); s.barWas = now;
    if (!s.barWait) s.barFrom += (now - s.barFrom) * (1 - Math.exp(-6 * dt));
    const from = Math.max(0, s.barFrom - tier), to = Math.min(1, now - tier);
    say(growthGainEl.style, 'left', `${(from * 100).toFixed(1)}%`); say(growthGainEl.style, 'width', `${Math.max(0, (to - from) * 100).toFixed(1)}%`);
  }
  const growthGainEl = document.getElementById('growthGain');

  function drawGains(s, c) {
    if (!s.gains || !s.gains.length || s.status !== 'playing') return false;
    const p = s.player, hole = project(p.x, p.y), r = p.radius * viewZoom() * ISO_SCALE; let tall = 0;
    c.save(); c.textBaseline = 'middle'; c.lineJoin = 'round'; c.strokeStyle = 'rgba(16, 5, 12, 0.92)';
    const sign = (s.remnants || []).find(r => r.state === 'waiting'), left = sign && project(sign.x, sign.y).x > hole.x; // on the side away from a remnant's sign
    for (const g of [...s.gains].reverse()) { // the newest is lowest
      const text = `+${Math.max(1, Math.round(g.sum))}%`, end = g.big ? GAIN.BIG_SEC : GAIN.STAYS_SEC, size = (g.big ? 34 + Math.min(12, g.sum) : 17 + Math.min(15, g.sum * .8)) * (canvasW < 600 ? .9 : 1), pop = 1 + (g.big ? .7 * (1 - soft01(g.t / .2)) : .22 * g.hit), rise = g.big ? 26 * soft01(g.t / end) : 0;
      c.globalAlpha = Math.min(1, (end - g.t) / .35); c.textAlign = g.big ? 'center' : left ? 'right' : 'left'; c.font = `800 ${size * pop}px sans-serif`; c.lineWidth = g.big ? 8 : 5;
      const x = g.big ? hole.x : left ? Math.max(62, hole.x - r * 1.5 - 8) : Math.min(canvasW - 62, hole.x + r * 1.5 + 8), y = g.big ? hole.y - r * 1.25 - 26 - rise - tall : hole.y - r * .55 - 8; if (g.big) tall += size + rise;
      c.strokeText(text, x, y); c.fillStyle = g.big ? '#ffc62e' : '#fff4d8'; c.fillText(text, x, y);
    }
    c.restore();
    return true;
  }

  // -------------------------------------------------------------------------
  // HOW LONG A PLAY REALLY TAKES (D-05, step 1). The clock runs while someone plays: from the first move on, and not while the hole is left alone.
  // Each play is kept with the page (the artifact's own storage, or this browser's where there is none), so that the times can be read later.
  // -------------------------------------------------------------------------
  const CLOCK = { REST_SEC: 10, KEEP_SEC: 10 }; // Standing still for longer than this does not count; plays shorter than this are not kept
  let store = null;
  try { if (window.claude && window.claude.use) window.claude.use('db').then(db => { store = db; }, () => {}); } catch (e) { /* then only this browser keeps them */ }

  function stepClock(s, speed, dt) {
    if (!s.sizes) Object.assign(s, { sizes: [0, 0, 0, 0], played: 0, rest: 1e9, playId: `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 7)}`, began: new Date().toISOString() });
    s.rest = speed > 4 ? 0 : s.rest + dt;
    if (s.rest > CLOCK.REST_SEC) return;
    s.played += dt; s.sizes[s.player.tier - 1] += dt;
    if (s.player.tier !== s.keptAt) { s.keptAt = s.player.tier; keepPlay(s); }
  }

  let writing = Promise.resolve();
  function keepPlay(s) {
    if (!s || !s.sizes || s.played < CLOCK.KEEP_SEC) return;
    const one = v => Math.round(v * 10) / 10, play = { build: 'D-08', level: s.level, began: s.began, status: s.status, seconds: one(s.played), sizes: s.sizes.map(one), eaten: s.eatenCount, of: s.totalEdible, touch: Boolean(TOUCH), powers: (s.remnants || []).map(r => ({ key: r.key, shown: one(r.shown), far: Math.round(r.far), stays: one(r.stays), taken: r.taken === undefined ? null : one(r.taken) })) };
    try { const all = JSON.parse(localStorage.getItem('accretion-plays') || '{}'); all[s.playId] = play; localStorage.setItem('accretion-plays', JSON.stringify(Object.fromEntries(Object.entries(all).slice(-60)))); } catch (e) { /* not allowed here */ }
    if (store) writing = writing.then(() => store.doc('plays/' + s.playId).set(play)).catch(() => {}); // one at a time
  }
  window.addEventListener('pagehide', () => keepPlay(state));
  document.addEventListener('visibilitychange', () => { if (document.hidden) keepPlay(state); });

  function showTimes(s) {
    keepPlay(s);
    sizeTimesEl.textContent = 'Time at each size\n' + s.sizes.map((t, i) => `Size\u00a0${i + 1}:\u00a0${formatClock(t)}`).join(' · ');
  }
  const sizeTimesEl = document.getElementById('sizeTimes');

  // -------------------------------------------------------------------------
  // DRAWING
  // -------------------------------------------------------------------------
  // A column of light above a remnant for as long as it waits, and at first dots that run to it from the hole
  function drawRemnantLight(s, c) {
    const r = s.remnants && s.remnants.find(r => r.state === 'waiting'); if (!r) return;
    const k = viewZoom(), hole = project(s.player.x, s.player.y), q = project(r.x, r.y), foot = project(r.x, r.y, 80).y, w = REMNANT.LOOKS * .6 * k, h = 330 * k * soft01(r.t / .4), g = c.createLinearGradient(0, foot, 0, foot - h), a = .5 + .14 * Math.sin(s.timeElapsed * 4), [R, G, B] = POWERS[r.key].rgb;
    c.save(); c.globalCompositeOperation = 'lighter';
    g.addColorStop(0, `rgba(${R}, ${G}, ${B}, ${a})`); g.addColorStop(1, `rgba(${R}, ${G}, ${B}, 0)`); c.fillStyle = g; c.fillRect(q.x - w, foot - h, w * 2, h); c.fillRect(q.x - w * .45, foot - h, w * .9, h);
    if (r.t < 3.2) {
      const from = s.player.radius * 1.7 * k, dx = q.x - hole.x, dy = q.y - hole.y, d = Math.hypot(dx, dy) || 1; c.fillStyle = POWERS[r.key].color;
      for (let i = 0; i < 5; i++) { const u = (i / 5 + r.t * .9) % 1, at = from + (d - from) * u; if (d > from) { c.globalAlpha = Math.sin(u * Math.PI); c.beginPath(); c.arc(hole.x + dx / d * at, hole.y + dy / d * at, 4.5, 0, 7); c.fill(); } }
    }
    c.restore();
  }

  // Gravity surge: streaks that race in from all sides
  function drawSurge(s, c) {
    const look = lookOf(s, 'surge'); if (look.k <= 0) return false;
    const p = s.player, q = project(p.x, p.y), k = viewZoom() * ISO_SCALE, flat = Math.sin(orbit.tilt), R = REMNANT.SURGE_REACH * k * 1.15, near = p.radius * k * 1.2;
    c.save(); c.globalCompositeOperation = 'lighter'; c.lineCap = 'round';
    for (let i = 0; i < 46; i++) {
      const u = (s.timeElapsed * (1.1 + i % 5 * .12) + i * .618) % 1, e = 1 - u * u, d = near + (R - near) * e, long = (14 + 60 * u) * k / ISO_SCALE, a = i * 2.39996 + u * 1.1, a2 = a - .1, d2 = d + long;
      c.globalAlpha = look.k * Math.sin(u * Math.PI) * .75; c.strokeStyle = i % 3 ? '#6dffa6' : '#eafff2'; c.lineWidth = 1.5 + 2 * u; c.beginPath(); c.moveTo(q.x + Math.cos(a) * d, q.y + Math.sin(a) * d * flat); c.lineTo(q.x + Math.cos(a2) * d2, q.y + Math.sin(a2) * d2 * flat); c.stroke();
    }
    c.restore();
    return true;
  }

  // What has just happened, in large words, and a clock that goes along under the hole while an effect is on
  function drawNews(s, c) {
    let any = false; c.save(); c.textAlign = 'center'; c.textBaseline = 'middle'; c.lineJoin = 'round';
    const p = s.player, hole = project(p.x, p.y), timed = s.power && s.power.key !== 'surge';
    if (timed) {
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
    if (s.power) powerGlowEl.style.color = POWERS[s.power.key].color; // the edge of the whole picture has its colour
    powerGlowEl.classList.toggle('on', Boolean(s.power) && s.status === 'playing');
    powerGlowEl.classList.toggle('cold', Boolean(s.power) && s.power.key === 'time');
    return any;
  }
  const powerGlowEl = document.getElementById('powerGlow');

  // Where the panels at the top end
  let hudLow = 0, hudFor = '';
  function hudBottom() {
    if (hudFor !== canvasW + 'x' + canvasH) { hudFor = canvasW + 'x' + canvasH; hudLow = document.querySelector('.hud-top').getBoundingClientRect().bottom; }
    return Math.min(canvasH * .45, hudLow);
  }

  // A sign over a remnant says what it does. Off the picture it waits at the edge and points the way
  function drawRemnantSign(s, c) {
    const r = s.remnants && s.remnants.find(r => r.state === 'waiting'); if (!r) return false;
    const low = hudBottom(), small = canvasW < 600, W = small ? 192 : 232, H = small ? 50 : 58, q = project(r.x, r.y, 26), off = q.x < 0 || q.x > canvasW || q.y < low || q.y > canvasH, P = POWERS[r.key];
    const over = q.y - 78 * viewZoom() - H / 2, want = !off && over < low + 10 + H / 2 ? q.y + 54 * viewZoom() + H / 2 : over; // under it where the panels leave no room above
    const x = Math.max(16 + W / 2, Math.min(canvasW - 16 - W / 2, q.x)), y = Math.max(low + 18 + H / 2, Math.min(canvasH - 62 - H / 2, want));
    c.save(); c.textAlign = 'center'; c.textBaseline = 'middle'; c.globalAlpha = Math.min(1, r.t / .25) * (r.left < REMNANT.HURRY ? .72 + .28 * Math.cos(r.left * Math.PI * 6) : 1);
    if (off) { // an arrow on the side of the sign that faces it
      const a = Math.atan2(q.y - y, q.x - x), k = Math.min((W / 2 + 4) / Math.max(.01, Math.abs(Math.cos(a))), (H / 2 + 4) / Math.max(.01, Math.abs(Math.sin(a))));
      c.save(); c.translate(x + Math.cos(a) * k, y + Math.sin(a) * k); c.rotate(a); c.fillStyle = P.color; c.beginPath(); c.moveTo(10, 0); c.lineTo(-4, -9); c.lineTo(-4, 9); c.fill(); c.restore();
    } else if (!gfx) { c.fillStyle = r.key === 'horizon' ? '#000' : P.color; c.strokeStyle = P.color; c.lineWidth = 5; c.beginPath(); c.arc(q.x, q.y, REMNANT.LOOKS * .6 * viewZoom(), 0, 7); c.fill(); c.stroke(); }
    const L = x - W / 2, T = y - H / 2, R = 11; c.beginPath(); c.moveTo(L + R, T); c.arcTo(L + W, T, L + W, T + H, R); c.arcTo(L + W, T + H, L, T + H, R); c.arcTo(L, T + H, L, T, R); c.arcTo(L, T, L + W, T, R); c.closePath();
    c.fillStyle = 'rgba(20, 8, 16, 0.9)'; c.fill(); c.strokeStyle = P.color; c.lineWidth = 3; c.stroke();
    c.fillStyle = P.color; c.font = `700 ${small ? 17 : 20}px sans-serif`; c.fillText(P.name, x, y - H * .19); c.fillStyle = '#fdf2f4'; c.font = `${small ? 13.5 : 15.5}px sans-serif`; c.fillText(P.does, x, y + H * .2);
    c.fillStyle = P.color; c.fillRect(L + 10, T + H - 8, (W - 20) * Math.max(0, r.left / r.stays), 4); // how long it will still be there
    c.restore();
    return true;
  }

