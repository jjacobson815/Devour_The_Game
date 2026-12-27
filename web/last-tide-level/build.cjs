// Builds web/playable/09-last-tide.html: level 3, The Last Tide (think tank decision D-10), whole. Its boats and buildings are snapped together from the Blender parts in kit/ (kit/parts.py makes them).
// It is patched together from web/index.html, so that the hole, its controls, its power-ups and its looks are the game's own. The main game is not changed.
// The art is all in models.js, one entry for each kind of thing: replace an entry, and the level uses the new model.
// Usage: python3 web/pack.py && node web/last-tide-level/build.cjs
const fs = require('fs'), path = require('path'), at = (...p) => path.join(__dirname, ...p), read = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
let html = read(at('..', 'index.html'));
const swap = (a, b, times = 1) => { const n = html.split(a).length - 1; if (n !== times) throw new Error(`Found ${n} times instead of ${times}, update build.cjs: ${a.slice(0, 70)}`); html = html.split(a).join(b); };

// The rules (tide.js)
swap('  function buildLevel(level, timerEnabled) {\n', read(at('tide.js')) + "  function buildLevel(level, timerEnabled) {\n    if (level === 'tide') return buildTide(timerEnabled);\n");
swap('    stepLife(s, dt);\n', "    if (s.level === 'tide') stepTide(s, dt); else stepLife(s, dt);\n");
swap('    const targetZoom = TUNING.CAM_ZOOM_BY_TIER[Math.min(3, p.tier - 1)];', "    const targetZoom = s.level === 'tide' ? TIDE.ZOOM[Math.min(3, p.tier - 1)] : TUNING.CAM_ZOOM_BY_TIER[Math.min(3, p.tier - 1)];");
swap("    deep: {\n      name: 'Deep Sea'", "    tide: { name: 'The Last Tide', boss: 'Artificial Moon', tierNames: ['Eddy', 'Tide', 'Surge', 'Flood'], hints: ['Boats, Rafts & Yachts', 'Ports & Cargo Ships', 'Cities, Wrecks & the Sea Wall', 'Swallow the Moon!'], bossStart: 58, bossWeak: 58, bossTall: 60, zone: '', zoneColor: '#fff', tip: 'The sea follows gravity · Whatever floats comes to you', lively: { tip: 'The sea follows gravity · Whatever floats comes to you', bossTip: '' }, sky: ['#a986ac', '#5b4a7c'], pitch: .84, echo: .15, board: ['#2a4452', '#31505f', '#243c49', '#1b303b', '#14252e'] },\n    deep: {\n      name: 'Deep Sea'");
swap("build: 'main, The Host', level: s.level,", "build: 'last tide 3', level: s.level,");
swap("'accretion-plays'", "'accretion-last-tide-plays'", 2);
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
swap("        // The creature this all is inside of:", read(at('models.js')).replace('/*KIT*/{}', () => JSON.stringify({ ...JSON.parse(read(at('kit', 'parts.json'))), ...JSON.parse(read(at('kit', 'moon.json'))) })) + "        // The creature this all is inside of:");
swap("        const m = add(g, new V.ShaderMaterial({ side: V.DoubleSide, transparent: true, extensions: der, uniforms: uni(G)", "        ground = add(g, new V.ShaderMaterial({ side: V.DoubleSide, transparent: true, extensions: der, uniforms: uni(G)");
swap("      { const R = 72, A = 96, f = [], ix = [];", "      let ground; { const R = 110, A = 144, f = [], ix = [];");
swap("      // shadows, \"fits now\" rings, mucus, ripples and the click marker, all lying on the bent floor\n", read(at('tide-draw.js')) + "      // shadows, \"fits now\" rings, mucus, ripples and the click marker, all lying on the bent floor\n");
swap("shade = 0, up = 0) => { if (tripFit)", "shade = 0, up = 0) => { if (state.level === 'tide') up += tideTop(state, x, y); if (tripFit)");
swap("lookFor(deep); G.map.value = floorTex[s.level];", "drawShore(s); lookFor(deep); G.map.value = floorTex[s.level] || floorTex.reef;");
swap("wall: [['rind', 1]],", "wall: [['rind', 1]], boat: [['boat', .84], ['boat2', .84], ['boat3', .84]], barrel: [['barrel', 1], ['buoy', 1], ['buoy2', 1]], rock: [['rock', 1]], dinghy: [['dinghy', 1], ['dinghy2', 1], ['dinghy3', 1]], raft: [['raft', 1]], yacht: [['yacht', 1, 0], ['yacht2', 1, 0]], ship: [['ship', .98, 0], ['ship2', .98, 0]], wreck: [['wreck', .74]], port: [['port', .84]], city: [['city', 1], ['city2', 1], ['city3', 1]], seawall: [['seawall', 1]], cottage: [['cottage', 1.9], ['cottage2', 1.9], ['cottage3', 1.9]], fish: [['fish', 1.2, 0]], crab: [['crab', 1.15, 0]], skipper: [['skipper', 1.2, 0]], sprat: [['sprat', 1.2, 0]], ray: [['ray', 1.1, 0]], trench: [['trench', 1]],");
swap("o.lift && !fall ? o.lift + Math.sin(s.timeElapsed * 1.8 + o.phase) * 4 : 0", "s.level === 'tide' ? (fall ? 0 : tideTop(s, o.x, o.y) + (o.afloat ? Math.sin(s.timeElapsed * 1.8 + o.phase) * 1.6 : o.floats ? 3 : o.alive ? 1 : -2)) : o.lift && !fall ? o.lift + Math.sin(s.timeElapsed * 1.8 + o.phase) * 4 : 0");
// a stranded boat lies on its side; what cannot be had is not drawn grey here, only without the gold rim
swap("const SEAT = new V.Vector3(), leanOf = o => { const wob = Math.sin(o.wobblePhase) * o.wobbleAmp * .14;", "const SEAT = new V.Vector3(), leanOf = o => { const wob = Math.sin(o.wobblePhase) * o.wobbleAmp * .14; if (o.floats && !(o.tipAngle > .02)) { const k = o.heel * TIDE.TILT * (o.tier < 3 ? 1 : o.tier === 3 ? .4 : .25) + (1 - o.heel) * .05 * Math.sin(state.timeElapsed * 1.4 + o.phase) + wob, side = Math.sin(o.phase) + Math.cos(o.phase) > 0 ? -1 : 1, a = o.phase + (o.tier < 3 && o.heel > .02 ? o.id % 2 ? .5 : -.4 : 0); return [side * Math.sin(a), side * Math.cos(a), k]; }");
swap("eatable(p, o) ? 1 : o.kind === 'pearl'", "eatable(p, o) ? 1 : s.level === 'tide' ? .45 : o.kind === 'pearl'");
swap("else if(vC<-.5)c=mix", "else if(vC>.2){} else if(vC<-.5)c=mix");

// A bright dusk: warm light from the side, lilac shade
swap("vec3 light=vec3(1.4,1.32,1.22)*key+mix(vec3(.34,.13,.24),vec3(.42,.40,.52),n.y*.5+.5);", "vec3 light=vec3(1.52,1.24,.98)*key+mix(vec3(.42,.26,.34),vec3(.50,.43,.62),n.y*.5+.5);");

// The level itself: the board is larger than the other places' (this file holds only this level)
swap('WORLD_HALF_SIZE: 660,', 'WORLD_HALF_SIZE: 860,'); swap('PREY_REACH: 598, ', 'PREY_REACH: 800, ');
swap("const full = s => !s.garden || s.player.mass >= s.steps[4];", "const full = s => !(s.garden || s.tide) || s.player.mass >= s.steps[4];");
swap("if (s.level === 'reef') stepRemnants(s, dt);", "stepRemnants(s, dt);");
swap("  function nextRemnant(s) {\n", "  function nextRemnant(s) {\n    if (s.tide) return tideRemnant(s);\n");
swap("if (s.threads) stepThreads(s, dt); else {", "if (s.tide) { /* nothing is guarded here */ } else if (s.threads) stepThreads(s, dt); else {");
swap("put(far - o.y, 0, -1); put(far + o.y, 0, 1);", "put(far - o.y, 0, -1); put(far + o.y, 0, 1); if (s.tide) shoals(s, o, put);");
swap("if (s && s.status === 'won') stepEffects(s, dt);", "if (s && s.status === 'won') { stepEffects(s, dt); if (s.tide) stepWater(s, dt); }"); // the sea comes to lie flat
swap("b.tipProgress += dt / 0.85;", "b.tipProgress += dt / (s.tide ? 2.3 : 0.85);");
swap("if (state === s) openEndModal(true);\n        }, 650);", "if (state === s) openEndModal(true);\n        }, s.tide ? 2400 : 650);");
swap("for (const draw of [drawSurge, drawGuide,", "for (const draw of [drawSurge, drawTideSign,");
swap("drawRemnants(s, v); drawLife(s, v); drawCrowd(s);", "drawReflection(s); drawRemnants(s, v); drawLife(s, v); drawCrowd(s);");
swap("          } else if (!deep) drawCell(s, dt);", "          } else if (s.tide) drawMoon(s); else if (!deep) drawCell(s, dt);");
swap("for (const o of [...s.objects, b, ...(s.twin ? [s.twin] : [])]) {", "for (const o of [...s.objects, ...(s.tide ? [] : [b]), ...(s.twin ? [s.twin] : [])]) {");
swap("    for (const b of [s.boss, s.twin]) {\n    if (!b ||", "    for (const b of [s.boss, s.twin]) {\n    if (!b || s.tide && b.state === 'aloft' ||");
swap("'SWALLOW NOW!' : b.state === 'vulnerable' ? 'GROW TO FULL FIRST'", "s.tide ? 'SWALLOW THE REFLECTION' : 'SWALLOW NOW!' : b.state === 'vulnerable' ? 'GROW TO FULL FIRST'");
swap("say(bossBarEl.style, 'width', `${b.state === 'eaten' ? 0 : Math.max(8, integrityPct)}%`);\n    if (b.state === 'eaten') {", "if (s.tide) tideHud(s); else say(bossBarEl.style, 'width', `${b.state === 'eaten' ? 0 : Math.max(8, integrityPct)}%`);\n    if (s.tide) { /* said above */ } else if (b.state === 'eaten') {");
swap("s.garden.open ? 'Last lap: feast until the bar is full' : 'Break into the sealed cyst'", "s.tide ? 'Drain the three inland seas' : s.garden.open ? 'Last lap: feast until the bar is full' : 'Break into the sealed cyst'");
swap("'You calmly grew across all four scales, ate every anchor, and swallowed the ' + LEVELS[s.level].boss + (s.split ? ', both halves of it.' : ' whole.')", "'You drew the sea over the land, drained three inland seas, and swallowed the moon. The water lies flat.'");

// The page
swap('<title>Accretion</title>', '<title>Accretion: The Last Tide</title>');
html = html.replace(/<meta name="claude:search"[^>]*>/, '<meta name="claude:search" content="A private test of level 3 of the browser game Accretion: a black hole that pulls the sea over the land, stranded boats, floating cities and an artificial moon.">');
swap('</style>\n</head>', '  .places, .legend-pill, #btnBackToReef { display: none !important; } /* only this level is in here */\n</style>\n</head>');
fs.writeFileSync(at('..', 'playable', '09-last-tide.html'), html); console.log('web/playable/09-last-tide.html', html.length);
