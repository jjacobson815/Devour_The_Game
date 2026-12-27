// Builds web/playable/07-living-tissue.html: the longer reef test (web/playable/06-longer-reef.html) with its first area inside a living deep-sea
// creature, among its cells. Hunts, sizes and power-ups are the same; the looks, the names and the boss (a cell that splits in two) are new.
// A test of its own. The main game, web/src.html and web/index.html, is never changed.
// Usage: node web/longer-reef/build.cjs && node web/living-tissue/build.cjs
// HISTORY: this is now part of web/src.html. It builds only from the web/index.html of before that (commit 03db760).
const fs = require('fs'), path = require('path'), at = (...p) => path.join(__dirname, ...p), read = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
let html = read(at('..', 'playable', '06-longer-reef.html'));
const swap = (a, b, times = 1) => { const n = html.split(a).length - 1; if (n !== times) throw new Error(`Found ${n} times instead of ${times}, update build.cjs: ${a.slice(0, 70)}`); html = html.split(a).join(b); };

// NAMES. Easy to change: they are used everywhere below
const PLACE = 'The Host', BOSS = 'Mitotic Leviathan', SHORT = 'Leviathan';

// The boss splits (split.js), and slow blood carries crumbs round
swap('  function stepPrey(s, dt) {', read(at('split.js')) + '  function stepPrey(s, dt) {');
swap("s.garden = { ...REEF.GARDEN }; enliven(s);", "{ s.garden = { ...REEF.GARDEN }; openVeins(s); } enliven(s);");
swap("          o.x = q.x;\n          o.y = q.y;\n          o.heading = q.a;", "          o.x = q.x - Math.sin(q.a) * (o.off || 0);\n          o.y = q.y + Math.cos(q.a) * (o.off || 0);\n          o.heading = q.a;");
swap("        for (const o of list) if (o.tier >= 2 || o.isBile) room =", "        for (const st of s.streams) room = Math.min(room, offStream(st, x, y).d - STREAM_HALF);\n        for (const o of list) if (o.tier >= 2 || o.isBile) room =");
swap("    for (const st of s.streams) if (nearStream(", "    if (!o.chain) for (const st of s.streams) if (nearStream(");
swap("          o.x = s.boss.x + Math.cos(o.orbitAngle) * o.orbitDist;\n          o.y = s.boss.y + Math.sin(o.orbitAngle) * o.orbitDist;", "          o.x = s.bossHome.x + Math.cos(o.orbitAngle) * o.orbitDist;\n          o.y = s.bossHome.y + Math.sin(o.orbitAngle) * o.orbitDist;");
swap("    const b = s.boss;\n    const bAlpha = 1 - Math.exp(-3.5 * dt);\n    b.radius += (b.targetRadius - b.radius) * bAlpha;\n", "    const b = s.boss;\n    const bAlpha = 1 - Math.exp(-3.5 * dt);\n    for (const h of [b, s.twin]) if (h) h.radius += (h.targetRadius - h.radius) * bAlpha;\n");
swap("      showToast(`${LEVELS[s.level].boss} weakened!", "      if (s.level === 'reef' && TISSUE.BOSS_SPLITS) splitBoss(s); else showToast(`${LEVELS[s.level].boss} weakened!");
swap("    if (b.state === 'vulnerable') {\n      const dx = p.x - b.x;", "    stepSplit(s, dt);\n    for (const b of s.twin ? [s.boss, s.twin] : [s.boss]) {\n    if (b.state === 'vulnerable') {\n      const dx = p.x - b.x;");
swap("        b.state = 'eaten';\n        s.eatenCount++;", "        b.state = 'eaten';\n        if (s.twin) { halfGone(s, b); break; }\n        s.eatenCount++;");
swap("    stepEffects(s, dt);\n    updateHud(s);\n", "    }\n\n    stepEffects(s, dt);\n    updateHud(s);\n");
swap("s.boss.state !== 'tipping' && !s.objects.some", "s.boss.state !== 'tipping' && !(s.twin && s.twin.state === 'tipping') && !s.objects.some");

// White cells (stepCrowd in split.js)
swap("      (p.inMucus ? TUNING.MUCUS_SLOW_MULTIPLIER : 1.0);", "      (p.inMucus ? TUNING.MUCUS_SLOW_MULTIPLIER : 1.0) * (1 - TISSUE.WHITE_HOLD * (s.crowd || 0));");
swap("    stepLife(s, dt);\n    paceDrifters", "    stepLife(s, dt);\n    if (s.level === 'reef') stepCrowd(s, dt);\n    paceDrifters");
swap("    if (!all.length) return;\n", "    if (!all.length) { for (const o of s.objects) if (o.isBossAnchor) { o.covered = false; o.cover = 0; } return; } // nobody is left to cover them\n");
swap("        const go = Math.max(-1, Math.min(1, ((k -", "        if (p.tier >= TISSUE.WHITE_FOOD_AT) o.guard = false;\n        const go = Math.max(-1, Math.min(1, ((k -");
swap("          if (!o.guard)\n", "          if (!o.guard && !(o.keeper && s.boss.anchorsRemaining > 0))\n");
swap("showToast('Guarded! Lure them to the far side')", "showToast(p.tier >= TISSUE.WHITE_FOOD_AT ? 'Guarded! Swallow the white cells' : 'Guarded! Lure them to the far side')");
swap("s.lure ? 'Guarded: lure them to the far side, then cut back'", "s.lure ? p.tier >= TISSUE.WHITE_FOOD_AT ? 'Guarded: the white cells fit now, swallow them' : 'Guarded: lure them to the far side, then cut back'");

// The way out, which the two tests before this one leave out: the winner bursts out into the deep sea, and the creature is the first bite there
swap("    if (false) { // let the last ripples", "    if (s && s.status === 'won' && s.level === 'reef') { // let the last ripples");
swap("        setTimeout(() => { // the reef goes on", "        if (s.level !== 'reef') setTimeout(() => { // the reef goes on");
swap("canLook = () => Boolean(gfx && state && !travel);", "canLook = () => Boolean(gfx && state && !travel && !(state.status === 'won' && state.level === 'reef'));");
swap("    showHint('Click or tap to skip');", "    showHint(`You burst out of ${LEVELS.reef.name} in ${formatClock(from.played)} · Click or tap to skip`);");
swap('  .places { display: none; }', '  .places { display: inline-flex; gap: 4px; }');

// Its signs: a label and a ring for each half
swap("    const b = s.boss; if (b.state === 'eaten' || b.state === 'tipping') return any;\n", "    for (const b of [s.boss, s.twin]) {\n    if (!b || b.state === 'eaten' || b.state === 'tipping') continue;\n");
swap("y < -40 || y > canvasH + 40) return any; // it is", "y < -40 || y > canvasH + 40) continue; // it is");
swap("c.strokeText(tx, x, y); c.fillText(tx, x, y);\n    return true;\n", "c.strokeText(tx, x, y); c.fillText(tx, x, y);\n    any = true;\n    }\n    return any;\n");
swap("          for (const o of [...s.objects, b]) {\n            const boss = o === b;", "          for (const o of [...s.objects, b, ...(s.twin ? [s.twin] : [])]) {\n            const boss = o === b || o === s.twin;");
swap("        ? '<span class=\"boss-ready\">READY — Glide under it to swallow!</span>'", "        ? `<span class=\"boss-ready\">${s.twin ? 'It split: swallow both halves!' : s.split ? 'Catch the other half!' : 'READY — Glide under it to swallow!'}</span>`");
swap("      renderList.push({ type: 'boss', depth: s.boss.x + s.boss.y, item: s.boss });\n", "      for (const b of [s.boss, s.twin]) if (b && b.state !== 'eaten') renderList.push({ type: 'boss', depth: b.x + b.y, item: b });\n");

// The picture: models, the cell's skin, and the ground
swap("      const MAX = 220, meshes = {}", "      const SWAY = {};\n" + read(at('cells-3d.js')) + "      const MAX = 220, meshes = {}");
swap("      for (const k in ART) {\n        const g = geo(k), m = new V.InstancedMesh(", "      Object.assign(MOVE, SWAY);\n      for (const k in ART) {\n        const g = geo(k), m = new V.InstancedMesh(");
swap("      const drawLife = (s, v) => {\n", read(at('cells-draw.js')) + "      const drawLife = (s, v) => {\n");
swap("          } else if (b.state !== 'eaten') {\n            const ready = b.state !== 'anchored' && ripe(s), z = b.radius * 3", "          } else if (!deep) drawCell(s, dt);\n          else if (b.state !== 'eaten') {\n            const ready = b.state !== 'anchored' && ripe(s), z = b.radius * 3");
swap("          G.map.value = floorTex[s.level];", "          lookFor(deep); G.map.value = floorTex[s.level];");
swap("[['reef', FLOOR], ['deep', FLOOR_DEEP]]", "[['reef', TISSUE_FLOOR], ['deep', FLOOR_DEEP]]");
swap('      const floorTex = {};', `      const TISSUE_FLOOR = "data:image/jpeg;base64,${fs.readFileSync(at('tissue.jpg')).toString('base64')}";\n      const floorTex = {};`);
html = html.replace(/FLOOR="data:image\/jpeg;base64,[^"]*"/, 'FLOOR=""'); // the pink floor is not used here
// Smooth dark flesh that opens here and there into a net of pores, with blue light from far below in the holes
swap("if(deep>.5){ // sand ripples", `if(deep<.5){
float lit=dot(c,vec3(.3,.5,.2)),open_=smoothstep(-.75,.9,sin(g.x*.0104+1.3*sin(g.y*.0061+2.))+sin(g.y*.0118+1.5*sin(g.x*.0073+.6)));
vec3 net=mix(vec3(lit),c,.85)*mix(.42,.62,open_),far_=mix(vec3(.010,.050,.085),vec3(.020,.150,.185),.5+.5*sin(g.x*.012+T*.25)*sin(g.y*.014-T*.2));net=mix(far_,net,smoothstep(.10,.30,lit));
vec3 fine=texture2D(map,g.yx/250.+.37).rgb;float skin=dot(fine,vec3(.3,.5,.2));vec3 flesh=mix(vec3(.150,.070,.190),vec3(.090,.110,.215),.5+.5*sin(g.x*.006-g.y*.008))*(.62+.95*skin);
c=mix(flesh,net,.18+.72*open_*smoothstep(.0,.5,open_));}
if(deep>.5){ // sand ripples`);
swap("vec3(.050,.020,.036),vec3(.030,.085,.110),deep)", "vec3(.018,.036,.070),vec3(.030,.085,.110),deep)");
swap("      sky: ['#2a1220', '#12070e'], pitch: 1, echo: 0,\n      board: ['#5a2238', '#6a2840', '#4c1c2f', '#3b1526', '#2d0f1d']", "      sky: ['#14203f', '#060914'], pitch: 1, echo: 0,\n      board: ['#2c1f4a', '#37265a', '#231a3d', '#1a1430', '#120e24']");

swap("drawRemnants(s, v); drawLife(s, v);", "drawRemnants(s, v); drawLife(s, v); drawCrowd(s);");

// The words
swap("name: 'Capillary Reef', boss: 'Behemoth', tierNames: TUNING.TIER_NAMES,", `name: '${PLACE}', boss: '${BOSS}', tierNames: ['Molecule', 'Microbe', 'Cell', 'Colony'],`);
swap("lively: { tip: 'Glowing items fit now · Rushed prey slips away: cut it off, or come in short hops', bossTip: 'Draw its company away' }", "lively: { tip: 'Glowing items fit now · Rushed prey slips away: cut it off, or come in short hops', bossTip: 'Draw the white cells away from its anchors' }");
swap("      'Burrowers & Mites',\n      'Centipede & Anemones',\n      'the Walled Garden',\n      'Swallow the Behemoth!'", `      'Corkscrews & Amoebas',\n      'the Bacteria Chain',\n      'the Sealed Cyst',\n      'Swallow the ${SHORT}!'`);
swap('Size 2 (Mites & Mitochondria)', 'Size 2 (Corkscrews & Amoebas)');
swap('id="bossTitle">Behemoth<', `id="bossTitle">${BOSS}<`);
swap('You calmly wore down the Behemoth and swallowed it whole.', `You calmly wore down the ${BOSS} and swallowed both halves.`);
swap("'You calmly grew across all four scales, ate every anchor, and swallowed the ' + LEVELS[s.level].boss + ' whole.'", "'You calmly grew across all four scales, ate every anchor, and swallowed the ' + LEVELS[s.level].boss + (s.split ? ', both halves of it.' : ' whole.')");
swap("then swallow the Behemoth'", `then swallow the ${SHORT}'`);
swap("'Now swallow the Behemoth'", `'Now swallow the ${SHORT}'`);
swap('title="Start the reef">Reef<', `title="Start inside the creature">${PLACE}<`);
swap('>Back to the Reef<', `>Back to ${PLACE}<`);
swap("'Pearl pods open in turn: be there when one opens'", "'The valves open in turn: be there when one opens'");
swap("'It dug in! Meet it where the floor glows'", "'It drilled in! Meet it where the tissue glows'");
swap("'Armoured all along: eat it from the tail'", "'A chain of bacteria: it only gives way at the tail'");
swap("'A walled garden. Size 4 breaks its wall'", "'A sealed cyst. Size 4 breaks its wall'");
swap("announce(s, 'The garden is open!', 'Chase the lanterns round the reef',", "announce(s, 'The cyst bursts!', 'Chase the spores through the tissue',");
swap("fillText('Walled garden', x", "fillText('Sealed cyst', x");
swap("'Break into the walled garden'", "'Break into the sealed cyst'");
swap("'That was the whole reef.'", "'That was the creature you grew up in.'");
swap("build: 'D-05, longer reef, D-08'", "build: 'T05, living tissue'");
swap('<title>Accretion: longer reef test</title>', `<title>Accretion: ${PLACE} test</title>`);
html = html.replace(/<meta name="claude:search" content="[^"]*">/, `<meta name="claude:search" content="A playable test level of the browser game Accretion: ${PLACE}, a first area among the cells and microbes inside a living deep-sea creature. You glide a black hole by mouse, touch or keys and swallow what fits, from molecules to whole cells: valves that open in turn, corkscrew bacteria that drill in, a chain of bacteria eaten from its tail, a sealed cyst, and a giant dividing cell that splits in two.">`);
const left = html.split('\n').filter(l => l.length < 2000 && /^(?!\s*(\/\/|\*|<!--)).*['"`>][^'"`]*(Capillary|Behemoth|Centipede|Burrower|[Ii]sopods? )/.test(l) && !/\/\/.*(Behemoth|Capillary)/.test(l)); if (left.length) console.warn('Old names left:', left.map(l => l.trim().slice(0, 160)));
fs.writeFileSync(at('..', 'playable', '07-living-tissue.html'), html);
console.log('web/playable/07-living-tissue.html', html.length);
