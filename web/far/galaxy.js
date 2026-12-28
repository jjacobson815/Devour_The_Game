
  // -------------------------------------------------------------------------
  // 6. THREE PALE SPOTS. Made by Astra as a place of its own: level6/rules.js and level6/draw.js, put in unchanged by pack.py. Here it is joined to the
  // game: the player's steering goes in, its size, sounds and ending come out, and it draws on two sheets of its own.
  // -------------------------------------------------------------------------
  Level6.T.SPEED = Level6.T.SPEED.map(v => v * 1.6); // on its own page the hole goes at half the pace of the other places
  const SIXTH = { sheets: ['sixSky', 'sixInk'].map(id => document.getElementById(id)), view: null };
  const sixthView = () => SIXTH.view || (SIXTH.view = window.THREE ? makeView(...SIXTH.sheets) : null);
  const GALAXY = FAR.galaxy = {
    ink: '#7fe8dc', ZOOM: [1.08, .94, .8, .68], MARK: 'Spots', CLIMB: [0, 1, 2, 3, 4],
    last: s => s.boss.state === 'eaten' ? 1 : 0, aim: () => false
  };
  FAR.galaxy.build = timerEnabled => {
    const six = Level6.build(), p = six.player, z = Math.min(innerWidth / 540, innerHeight / 710, 1.4) * six.camera.zoom / (ISO_X * Math.SQRT2), { s, place } = farLevel('galaxy', timerEnabled, 6061, { x: p.x, y: p.y }, z), sun = six.objects[0];
    place('system', sun, { tier: 1, radius: sun.radius, height: 30, mass: sun.mass, alwaysOn: true, scenery: true }); // only for the way here: from then on Astra's own is the one you see
    s.six = six; s.steps = [...Level6.T.CLIMB]; s.places = null; s.totalEdible = six.objects.length + 1; Object.assign(s.boss, { x: six.boss.x, y: six.boss.y }); s.heard = { eaten: new Set(), net: null, closed: 0, phase: 'play', tier: 1 }; return s;
  };
  // Instead of the usual rules. steering: the direction held down, at most 1 long, or nothing
  function stepSixth(s, dt, steering) {
    const six = s.six, h = s.heard, p = s.player, open = six.phase === 'play' || six.phase === 'lap';
    if (!open) input.targetWorld = null; six.input.stick = open && steering ? { x: steering.x, y: steering.y } : null; six.input.targetWorld = steering || !open ? null : input.targetWorld;
    for (let left = dt; left > 1e-6; left -= 1 / 60) Level6.step(six, Math.min(1 / 60, left));
    if (!six.input.targetWorld) input.targetWorld = null; // arrived, or a pearl has been touched
    Object.assign(p, { x: six.player.x, y: six.player.y, vx: six.player.vx, vy: six.player.vy, mass: six.player.mass, tier: six.player.tier, radius: six.player.radius, targetRadius: six.player.targetRadius }); s.camera.x = six.camera.x; s.camera.y = six.camera.y;
    stepClock(s, Math.hypot(p.vx, p.vy), dt); s.eatenCount = six.eatenCount; s.boss.state = six.boss.state === 'eaten' ? 'eaten' : 'aloft';
    for (const o of six.objects) if (o.state === 'eaten' && !h.eaten.has(o)) { h.eaten.add(o); sound.playSwallow(o.mass * 2.2); }
    if (six.net && six.net.q !== h.net) farSound('pop', 0); h.net = six.net ? six.net.q : null;
    const closed = six.places.reduce((n, q) => n + q.closed, six.boss.closed); if (closed > h.closed) { h.closed = closed; farSound('pop', 1); farSound('cut', 0); }
    if (p.tier > h.tier) { h.tier = p.tier; sound.playTierUp(); showToast(`Size ${p.tier} · ${LEVELS.galaxy.tierNames[p.tier - 1]} Unlocked!`); }
    if (six.phase !== h.phase) { h.phase = six.phase; document.body.classList.toggle('sixth-end', six.phase !== 'play'); farSound(six.phase); }
    if (six.status === 'won' && s.status === 'playing') { s.status = 'won'; s.boss.state = 'eaten'; s.eatenCount++; keepPlay(s); farSound('host'); setTimeout(() => { if (state === s) openEndModal(true); }, 2600); }
  }
  FAR.galaxy.hud = s => {
    const six = s.six, all = six.places.length, n = six.places.filter(q => q.closed).length; say(bossBarEl.style, 'width', `${s.boss.state === 'eaten' ? 0 : 100}%`); say(bossAnchorTextEl, 'textContent', `${n} of ${all} rings`);
    say(bossHintEl, 'textContent', s.player.tier >= 4 ? 'Go up to the pale spots' : six.net ? 'Ride it all the way round to the pearl' : 'Touch a pearl to start its ring');
  };
  // Shows or puts away its two sheets; true while they are what you look at
  function drawSixth(s) {
    const on = Boolean(s.six && !travel && gfx && sixthView()); if (SIXTH.on !== on) { SIXTH.on = on; document.body.classList.toggle('sixth', on); if (!on) document.body.classList.remove('sixth-end'); else tctx.clearRect(0, 0, topCanvas.width, topCanvas.height); }
    if (on) SIXTH.view.draw(s.six); return on;
  }
