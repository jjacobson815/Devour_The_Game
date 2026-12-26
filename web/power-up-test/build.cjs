// Builds web/playable/05-power-up-pair.html: the current web/index.html plus one pair of power-ups at Size 2 in the reef.
// A throwaway test (think tank decisions D-01 and D-03). The main game, web/src.html and web/index.html, is only read, never changed.
// Usage: node web/power-up-test/build.cjs
const fs = require('fs'), path = require('path'), at = (...p) => path.join(__dirname, ...p), read = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
let html = read(at('..', 'index.html'));
const swap = (a, b, times = 1) => { const n = html.split(a).length - 1; if (n !== times) throw new Error(`Found ${n} times instead of ${times}, update build.cjs: ${a.slice(0, 70)}`); html = html.split(a).join(b); };

// The rules
swap('  function stepPrey(s, dt) {', read(at('remnants.js')) + '  function stepPrey(s, dt) {');
swap('const eatable = (p, o) => o.tier <= p.tier &&', 'const eatable = (p, o) => o.tier <= bite(p) &&'); // Event horizon
swap('const rush = p.tier >= o.tier ? rushAt', 'const rush = eatable(p, o) ? rushAt');               // ...and Size 3 prey runs once it is food
swap("            o.state = 'tipping';\n", "            o.state = 'tipping';\n            o.oversize = o.tier > p.tier;\n");
swap('n = Math.round(1 + x * (TUNING.SHRED_STRIPS - 1)); let e', 'n = o.oversize ? TUNING.SHRED_STRIPS : Math.round(1 + x * (TUNING.SHRED_STRIPS - 1)); let e');
swap(`  function slowAt(p, x, y) {
    const k = Math.max(0, Math.min(1, (Math.hypot(x - p.x, y - p.y) / p.radius - 1) / (TUNING.SLOW_REACH_RADII - 1)));
    return 1 - (1 - TUNING.SLOW_AT_RIM) * (1 - k * k * (3 - 2 * k));`, `  function slowAt(p, x, y, dilates = 0) { // dilates: how far Time dilation is on, 0 to 1
    const reach = TUNING.SLOW_REACH_RADII + (REMNANT.SLOW_REACH_RADII - TUNING.SLOW_REACH_RADII) * dilates, rim = TUNING.SLOW_AT_RIM + (REMNANT.SLOW_AT_RIM - TUNING.SLOW_AT_RIM) * dilates;
    const k = Math.max(0, Math.min(1, (Math.hypot(x - p.x, y - p.y) / p.radius - 1) / (reach - 1)));
    return 1 - (1 - rim) * (1 - k * k * (3 - 2 * k));`);
swap('keep = mucusPace(s, o) * dt;', 'held = s.player.dilates || 0, keep = Math.min(mucusPace(s, o), 1 - held * (1 - slowAt(s.player, o.x, o.y, 1))) * dt;'); // Time dilation
swap('o.lag = (o.lag || 0) + (1 - Math.min(slowAt(p, o.x, o.y), mucusPace(s, o))) * dt; continue;', 'o.lag = (o.lag || 0) + (1 - Math.min(slowAt(p, o.x, o.y, p.dilates), mucusPace(s, o))) * dt; continue;');
swap('    paceDrifters(s, dt); // slow time near the hole\n', "    if (s.level === 'reef') stepRemnants(s, speed, dt);\n    paceDrifters(s, dt); // slow time near the hole\n");
swap('    const zAlpha = 1 - Math.exp(-TUNING.CAM_ZOOM_EASE * dt);\n    s.camera.zoom += (targetZoom - s.camera.zoom) * zAlpha;', '    const pairView = pairZoom(s, targetZoom), zAlpha = 1 - Math.exp(-(pairView ? 8 : TUNING.CAM_ZOOM_EASE) * dt);\n    s.camera.zoom += ((pairView || targetZoom) - s.camera.zoom) * zAlpha;');

// The picture: what fits during Event horizon is marked as food, larger things in orange
swap("o.state === 'idle' && o.tier <= p.tier && (o.cover > 0 || o.shut)) { const k = overLock", "o.state === 'idle' && o.tier <= bite(p) && (o.cover > 0 || o.shut)) { const k = overLock");
swap('else if ((o.cover > 0 || o.shut) && o.tier <= p.tier) { // held down', 'else if ((o.cover > 0 || o.shut) && o.tier <= bite(p)) { // held down');
swap("else if (o.tier <= p.tier) mark(o.x, o.y, o.radius + 3, '#ffe082',", "else if (o.tier <= bite(p)) mark(o.x, o.y, o.radius + 3, o.tier > p.tier ? '#ff8a3c' : '#ffe082',");
swap('o.isBile || o.guard || o.tier <= p.tier || Math.hypot', 'o.isBile || o.guard || o.tier <= bite(p) || Math.hypot');
swap('} else if ((o.cover > 0 || o.shut) && o.tier <= p.tier) { // a locked', '} else if ((o.cover > 0 || o.shut) && o.tier <= bite(p)) { // a locked');
swap("if (o.tier > p.tier && !o.guard && !o.isBile && o.state === 'idle') {", "if (o.tier > bite(p) && !o.guard && !o.isBile && o.state === 'idle') {");
// Space ripples from the two spots: the floor, what lies on it and what stands on it all ride the same waves
const WAVE = `uniform vec4 waves;uniform float wavesT;
float wave(vec2 p,vec2 c){if(wavesT>${'${REMNANT.WAVES_SEC.toFixed(2)}'})return 0.;float d=distance(p,c),s=0.;for(int i=0;i<3;i++){float t=wavesT-float(i)*.38;if(t>0.){float e=(d-t*165.)/17.;s+=exp(-e*e)*(1.-smoothstep(.7,1.6,t));}}return s;}
`;
swap("eye: { value: dir }, turn: { value: 0 } };", "eye: { value: dir }, turn: { value: 0 }, waves: { value: new V.Vector4() }, wavesT: { value: 9 }, waveA: { value: new V.Color() }, waveB: { value: new V.Color() } };");
swap('const WARP = `uniform float T,hr,edgeAt;uniform vec3 hp;\n', 'const WARP = `uniform float T,hr,edgeAt;uniform vec3 hp;\n' + WAVE + 'float swell(vec2 p){return 15.*(wave(p,waves.xy)+wave(p,waves.zw));}\n');
swap('return vec3(hp.x+n.x,w.y-hr*1.05*pow(min(q,1.75),1.45)*f,hp.z+n.y);}`;', 'return vec3(hp.x+n.x,w.y-hr*1.05*pow(min(q,1.75),1.45)*f+swell(w.xz),hp.z+n.y);}`;');
swap('if(d>=hr*5.5)return w;', 'if(d>=hr*5.5)return w+vec3(0.,swell(w.xz),0.);');
swap('w.y-hr*1.05*pow(min(q,1.75),1.45)*f).xzy;}`;', 'w.y-hr*1.05*pow(min(q,1.75),1.45)*f+swell(w.xz)).xzy;}`;');
swap('float past(vec2 p){', WAVE + 'uniform vec3 waveA,waveB;\nfloat past(vec2 p){');
swap('c+=vec3(1.,.50,.16)*exp(-max(d-.75,0.)*2.1)*.55;', 'c+=(line*.9+.38)*(waveA*wave(g,waves.xy)+waveB*wave(g,waves.zw));c+=vec3(1.,.50,.16)*exp(-max(d-.75,0.)*2.1)*.55;');
swap('pulse: { value: 0 } }), vertexShader', 'pulse: { value: 0 }, gold: { value: 0 } }), vertexShader');
swap('uniform float T,frac,pulse,turn;', 'uniform float T,frac,pulse,turn,gold;');
swap('float al=clamp(body*(.25+s)*1.1,0.,1.);', 'c=mix(c,vec3(1.,.74,.14)*dot(c,vec3(.55)),gold*.85);float al=clamp(body*(.25+s)*1.1,0.,1.);');
swap('      let last = 0, slow = 0, seen = 0, ratio = 0;', read(at('remnants-3d.js')) + '      let last = 0, slow = 0, seen = 0, ratio = 0;');
swap('          const under = lockUnder(s);\n', '          drawRemnants(s, v); const under = lockUnder(s);\n');
swap("\n    ctx.restore();\n  }\n\n  // The flat drawing's ground", "\n    if (drawPairSigns(s, top)) topUsed = true;\n    if (drawHold(s, top)) topUsed = true;\n    if (drawNews(s, top)) topUsed = true;\n    ctx.restore();\n  }\n\n  // The flat drawing's ground");
swap("    if (p.tier < 4) {\n      say(nextLabelEl,", "    if (s.power) say(nextLabelEl, 'innerHTML', `<strong>${POWERS[s.power.key].on}</strong> · ${Math.ceil(s.power.left)} s`);\n    else if (p.tier < 4) {\n      say(nextLabelEl,");

swap("      topUsed = drawTopLabels(s) ||", "      drawPairLight(s, top);\n      topUsed = drawTopLabels(s) ||");
swap('<div id="toast"></div>', '<div id="powerGlow"></div>\n<div id="toast"></div>');
swap('  /* Toast Banner */', '  #powerGlow { position: fixed; inset: 0; pointer-events: none; z-index: 2; opacity: 0; transition: opacity 0.3s; box-shadow: inset 0 0 0 5px currentColor, inset 0 0 70px currentColor; }\n  #powerGlow.on { opacity: 0.75; }\n\n  /* Toast Banner */');

// The reef only: winning ends the test instead of leading on to the deep sea
swap("if (s && s.status === 'won' && s.level === 'reef') {", 'if (false) {');
swap("        if (s.level !== 'reef') setTimeout(() => {", '        setTimeout(() => {');
swap("canLook = () => Boolean(gfx && state && !travel && !(state.status === 'won' && state.level === 'reef'));", 'canLook = () => Boolean(gfx && state && !travel);');
swap("    if (!s || s.status !== 'playing') return;\n\n    s.timeElapsed", "    if (s && s.status === 'won') stepEffects(s, dt);\n    if (!s || s.status !== 'playing') return;\n\n    s.timeElapsed");
swap("statMode.textContent = s.timerEnabled ? 'Timed' : 'Relaxed';", "statMode.textContent = s.took ? POWERS[s.took].name : 'None taken';");
swap('<div class="stat-lbl">Mode</div>', '<div class="stat-lbl">Power-up</div>');
swap('  .places { display: inline-flex; gap: 4px; }', '  .places { display: none; }');

// The page
swap('<title>Accretion</title>', '<title>Accretion: power-up test</title>');
html = html.replace(/<meta name="claude:search" content="[^"]*">/, '<meta name="claude:search" content="A playable test level of the browser game Accretion. You glide a black hole across an isometric pink reef by mouse, touch or keys and swallow what fits. At Size 2 two power-ups appear, one on each side: Time dilation, a blue hourglass that slows prey, and Event horizon, a black ball in a gold ring that lets you swallow things one size up. Stay over one until the ring fills, and the other collapses.">');
fs.writeFileSync(at('..', 'playable', '05-power-up-pair.html'), html);
console.log('web/playable/05-power-up-pair.html', html.length);
