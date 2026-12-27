// Builds web/playable/08-tide-test.html: the first small test of level 3, The Last Tide (think tank decision D-10). One beach, one sandbar, one
// stranded boat, no hint and no moon: does a player find out that the hole pulls the water over dry land?
// It is patched together from web/index.html, so that the hole, its controls and its looks are the game's own. The main game is not changed.
// Usage: python3 web/pack.py && node web/last-tide/build.cjs
const fs = require('fs'), path = require('path'), at = (...p) => path.join(__dirname, ...p), read = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
let html = read(at('..', 'index.html'));
const swap = (a, b, times = 1) => { const n = html.split(a).length - 1; if (n !== times) throw new Error(`Found ${n} times instead of ${times}, update build.cjs: ${a.slice(0, 70)}`); html = html.split(a).join(b); };

// The rules (tide.js)
swap('  function buildLevel(level, timerEnabled) {\n', read(at('tide.js')) + "  function buildLevel(level, timerEnabled) {\n    if (level === 'tide') return Object.assign(buildTide(timerEnabled), { steps: [0, 10, 70, 1e5, 1e6] });\n");
swap('    stepLife(s, dt);\n', "    if (s.level === 'tide') stepTide(s, dt); else stepLife(s, dt);\n");
swap('    const targetZoom = TUNING.CAM_ZOOM_BY_TIER[Math.min(3, p.tier - 1)];', "    const targetZoom = s.level === 'tide' ? TIDE.ZOOM : TUNING.CAM_ZOOM_BY_TIER[Math.min(3, p.tier - 1)];");
swap("    deep: {\n      name: 'Deep Sea'", "    tide: { name: 'The Last Tide', boss: '', tierNames: ['', 'First test', '', ''], hints: ['', '', '', ''], bossStart: 1, bossWeak: 1, bossTall: 1, zone: '', zoneColor: '#fff', tip: 'Click, hold, or drag to glide', lively: { tip: 'Click, hold, or drag to glide', bossTip: '' }, sky: ['#0d2136', '#050b14'], pitch: .84, echo: .15, board: ['#2a4452', '#31505f', '#243c49', '#1b303b', '#14252e'] },\n    deep: {\n      name: 'Deep Sea'");
swap("build: 'main, The Host', level: s.level,", "build: 'tide test 1', level: s.level, tide: s.tide ? s.tide.log : null,");
swap("'accretion-plays'", "'accretion-tide-plays'", 2);
swap("restartGame(false, 'reef');\n  requestAnimationFrame", "restartGame(false, 'tide');\n  requestAnimationFrame");
swap("    showToast('Switched to Relaxed Mode — take your time');\n", '');
// the wash of the water as it spreads over dry ground
swap('    playSwallow(tier) {', `    tide(k) {
      if (!this.ctx) return;
      if (!this.wash) { const c = this.ctx, b = c.createBuffer(1, c.sampleRate * 2, c.sampleRate), d = b.getChannelData(0), n = c.createBufferSource(), f = c.createBiquadFilter(), g = this.wash = c.createGain(); for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1; n.buffer = b; n.loop = true; f.type = 'lowpass'; f.frequency.value = 520; g.gain.value = 0; n.connect(f); f.connect(g); g.connect(this.out); n.start(); }
      this.wash.gain.setTargetAtTime(this.muted ? 0 : (.012 + .3 * k) * TUNING.SOUND_MASTER_VOLUME, this.ctx.currentTime, .12);
    }

    playSwallow(tier) {`);

// The picture (models.js, tide-draw.js)
swap("        // The creature this all is inside of:", read(at('models.js')) + "        // The creature this all is inside of:");
swap("        const m = add(g, new V.ShaderMaterial({ side: V.DoubleSide, transparent: true, extensions: der, uniforms: uni(G)", "        ground = add(g, new V.ShaderMaterial({ side: V.DoubleSide, transparent: true, extensions: der, uniforms: uni(G)");
swap("      { const R = 72, A = 96, f = [], ix = [];", "      let ground; { const R = 110, A = 144, f = [], ix = [];");
swap("      // shadows, \"fits now\" rings, mucus, ripples and the click marker, all lying on the bent floor\n", read(at('tide-draw.js')) + "      // shadows, \"fits now\" rings, mucus, ripples and the click marker, all lying on the bent floor\n");
swap("shade = 0, up = 0) => { if (tripFit)", "shade = 0, up = 0) => { if (state.level === 'tide') up += tideTop(state, x, y); if (tripFit)");
swap("lookFor(deep); G.map.value = floorTex[s.level];", "drawShore(s); lookFor(deep); G.map.value = floorTex[s.level] || floorTex.reef;");
swap("wall: [['rind', 1]],", "wall: [['rind', 1]], boat: [['boat', .95]], barrel: [['barrel', 1.05]], rock: [['rock', 1]],");
swap("o.lift && !fall ? o.lift + Math.sin(s.timeElapsed * 1.8 + o.phase) * 4 : 0", "s.level === 'tide' ? (fall ? 0 : tideTop(s, o.x, o.y) + (o.afloat ? Math.sin(s.timeElapsed * 1.8 + o.phase) * 1.6 : o.floats ? 3 : -2)) : o.lift && !fall ? o.lift + Math.sin(s.timeElapsed * 1.8 + o.phase) * 4 : 0");
// a stranded boat lies on its side; what cannot be had is not drawn grey here, only without the gold rim
swap("const SEAT = new V.Vector3(), leanOf = o => { const wob = Math.sin(o.wobblePhase) * o.wobbleAmp * .14;", "const SEAT = new V.Vector3(), leanOf = o => { const wob = Math.sin(o.wobblePhase) * o.wobbleAmp * .14; if (o.floats && !(o.tipAngle > .02)) { const k = o.heel * TIDE.TILT * (o.kind === 'boat' ? 1 : .4) + (1 - o.heel) * .05 * Math.sin(state.timeElapsed * 1.4 + o.phase) + wob, a = o.phase; return [Math.sin(a), Math.cos(a), k]; }");
swap("eatable(p, o) ? 1 : o.kind === 'pearl'", "eatable(p, o) ? 1 : s.level === 'tide' ? .45 : o.kind === 'pearl'");
swap("else if(vC<-.5)c=mix", "else if(vC>.2){} else if(vC<-.5)c=mix");
swap("o.isBile || o.guard || o.treat ||", "o.isBile || o.guard || o.treat || o.floats ||");

// The page
swap('<title>Accretion</title>', '<title>Accretion: The Last Tide, first test</title>');
html = html.replace(/<meta name="claude:search"[^>]*>/, '<meta name="claude:search" content="A small private test for the browser game Accretion: a black hole, one beach, one sandbar and one stranded boat.">');
swap('</style>\n</head>', `  /* only the controls: there is nothing to grow into here, and nothing is explained */
  .growth-card, .boss-card, .places, #btnTimerMode, #timerDisplay, .legend-pill, .stats-grid, #sizeTimes { display: none !important; }
  .hud-top { justify-content: flex-end; }
</style>
</head>`);
fs.writeFileSync(at('..', 'playable', '08-tide-test.html'), html); console.log('web/playable/08-tide-test.html', html.length);
