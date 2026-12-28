  // =========================================================================
  // THE HOST ON ITS OWN, and how it ends (decision D-17). The first half swallowed lights three pale spots in a row along the wall; the second
  // tears the wall between them. You steer out through the tear, the view pulls back once, and the three spots are on the flank of an animal.
  // It stops there, before the bite. Put in by host.py; the main game does not have it.
  // =========================================================================
  const SOLO = {
    TITLE: '/*TITLE*/', FULL_GAME: '/*FULL_GAME*/', // FULL_GAME: where "See the full game" leads; empty: no such button
    WALL: 1705, SPOTS_APART: 235, TEAR: 1800, TEAR_LONG: 300, TEAR_WIDE: 105, // how far out they lie on the way to the boss's corner, and their sizes
    OPENS_SEC: 1.3, PULL_BACK: 3,
    HOLE: 46, ANIMAL_AT: 178, ANIMAL: 27, // on the last picture the whole animal fits inside the hole
    LOOK_SEC: 3.4, STROKE_SEC: 1.5   // this long to look before any words come, and one stroke of its arms
  };
  const outward = (on, side) => ({ x: (-on - side) * Math.SQRT1_2, y: (-on + side) * Math.SQRT1_2 }); // on: toward the corner; side: along the wall
  let intro = true, outro = null;

  function lightSpots(s) { s.spots = { at: s.timeElapsed }; chime([523.25, 659.26, 783.99], .16, 'sine', 1.3); }

  function tearWall(s) {
    s.exit = { ...outward(SOLO.TEAR, 0), at: s.timeElapsed }; s.timerEnabled = false; if (!s.spots) lightSpots(s);
    announce(s, 'The wall tears open!', 'Steer out through it', '#8ff0ff', 3.4);
  }

  function stepExit(s) {
    const p = s.player, on = -(p.x + p.y) * Math.SQRT1_2, side = (p.y - p.x) * Math.SQRT1_2;
    if (s.timeElapsed - s.exit.at > SOLO.OPENS_SEC && on > SOLO.TEAR - 45 && Math.abs(side) < SOLO.TEAR_LONG * .8) { s.exit.through = true; s.status = 'won'; }
  }

  // The last picture: the hole, the animal, open water round them
  function stageEnd(s) {
    const p = s.player, a = s.objects.find(o => o.kind === 'reef'), tall = canvasH > canvasW, d = SOLO.ANIMAL_AT * (tall ? 1.3 : 1), c = d * (tall ? .82 : Math.SQRT1_2), e = d * (tall ? .57 : -Math.SQRT1_2); // beside the hole, or below it on a tall screen
    a.x = p.x + c; a.y = p.y + e; a.quiet = true; a.stream = null; a.alive = false; a.heading = 0; a.radius = SOLO.ANIMAL;
    s.objects = s.objects.filter(o => o === a || Math.hypot(o.x - p.x - c / 2, o.y - p.y - e / 2) > (tall ? 760 : 560));
    p.radius = p.targetRadius = SOLO.HOLE; s.camera.zoom = tall ? Math.min(1.7, canvasW * .0036, canvasH * .0018) : Math.min(2.1, canvasW * .4 / (d * Math.SQRT2 * ISO_X), canvasH * .0032); s.animal = a; s.trail = [];
    document.body.classList.add('ending'); toastEl.classList.remove('show');
  }

  function beginOutro() { state.status = 'over'; const a = state.animal, p = state.player; outro = { t: 0, x: a.x, y: a.y, eye: { x: (a.x + p.x) / 2, y: (a.y + p.y) / 2 } }; Object.assign(state.camera, outro.eye); }

  function stepOutro(s, dt) {
    const o = outro, a = s.animal, p = s.player; o.t += dt; s.timeElapsed += dt; s.boss.pulsePhase += dt * 2.1;
    const k = Math.min(1, o.t / SOLO.STROKE_SEC), push = 34 * soft01(k), drift = 5 * Math.sin(Math.max(0, o.t - SOLO.STROKE_SEC) * .7);
    a.bunch = Math.sin(k * Math.PI) * .95 + (k < 1 ? 0 : .12 * Math.sin((o.t - SOLO.STROKE_SEC) * 1.3)); a.x = o.x + (push - drift) * Math.SQRT1_2; a.y = o.y - (push - drift) * Math.SQRT1_2;
    // the view eases a little down, so that the words have room under them
    const e = soft01(Math.min(1, o.t / 2.4)), low = canvasH * (canvasW > canvasH ? .13 : .1) / s.camera.zoom / ISO_Y / 2; s.camera.x = o.eye.x + low * e; s.camera.y = o.eye.y + low * e;
    if (o.t > SOLO.LOOK_SEC && !o.said) { o.said = true; document.getElementById('soloEnd').classList.add('visible'); }
  }

  function leaveEnd() { outro = null; document.body.classList.remove('ending'); document.getElementById('soloEnd').classList.remove('visible'); }

  document.getElementById('soloPlay').addEventListener('click', () => { intro = false; document.getElementById('soloStart').classList.remove('visible'); sound.unlock(); showPlace('reef'); });
  document.getElementById('soloAgain').addEventListener('click', () => { sound.unlock(); restartGame(true); });
  if (TOUCH) document.getElementById('soloHow').textContent = 'Slide a thumb anywhere to steer. Swallow what glows, grow, and find the way out.';
