// Builds web/playable/06-longer-reef.html: the power-up test (web/playable/05-power-up-pair.html) with a longer Capillary Reef.
// A throwaway test (think tank decision D-05, points 2 to 4). The main game, web/src.html and web/index.html, is never changed.
// Usage: node web/power-up-test/build.cjs && node web/longer-reef/build.cjs
// HISTORY: this is now part of web/src.html. It builds only from the web/index.html of before that (commit 03db760).
const fs = require('fs'), path = require('path'), at = (...p) => path.join(__dirname, ...p), read = f => fs.readFileSync(f, 'utf8').replace(/\r\n/g, '\n');
let html = read(at('..', 'playable', '05-power-up-pair.html'));
const swap = (a, b, times = 1) => { const n = html.split(a).length - 1; if (n !== times) throw new Error(`Found ${n} times instead of ${times}, update build.cjs: ${a.slice(0, 70)}`); html = html.split(a).join(b); };

// The place: room for the garden, and then all that is new
swap("    function isClear(x, y, minDist, excludeBossDist = 145) {\n", "    function isClear(x, y, minDist, excludeBossDist = 145) {\n      if (Math.hypot(x - REEF.GARDEN.x, y - REEF.GARDEN.y) < REEF.GARDEN.r + 45 + minDist) return false;\n");
swap("        if (Math.hypot(x - p.x, y - p.y) < fromStart) continue;\n", "        if (Math.hypot(x - p.x, y - p.y) < fromStart || s.garden && Math.hypot(x - s.garden.x, y - s.garden.y) < s.garden.r + 130) continue;\n");
swap("s.steps = TUNING.CLIMB[level]; enliven(s); }", "s.steps = level === 'reef' ? REEF.CLIMB : TUNING.CLIMB[level]; if (level === 'reef') s.garden = { ...REEF.GARDEN }; enliven(s); if (s.garden) enrich(s); }");
swap('  function stepPrey(s, dt) {', read(at('life.js')) + '  function stepPrey(s, dt) {');
swap("    if (s.level === 'reef') stepRemnants(s, dt);\n", "    if (s.level === 'reef') stepRemnants(s, dt);\n    stepLife(s, dt);\n");
swap("!q.isBossVesicle && !(o.school && q.shy)) round(", "!q.isBossVesicle && !q.chain && !q.lamp && !(o.school && q.shy)) round("); // nobody is penned in by the centipede, itself included

// Power-ups: the last of the three waits for Size 3, so that every size but the last has one. They count only food that is loose
swap("!done('surge') ? { key: 'surge' } : null;\n", "!done('surge') && p.tier >= 3 && into > .3 ? { key: 'surge' } : null;\n");
swap("o.state === 'idle' && !o.isBile && !o.isBossAnchor && !o.isBossVesicle && good(o))", "o.state === 'idle' && !o.isBile && !o.isBossAnchor && !o.isBossVesicle && !o.shut && good(o))");
swap("build: 'D-08'", "build: 'D-05, longer reef, D-08'");
swap("touch: Boolean(TOUCH), powers:", "touch: Boolean(TOUCH), pearls: s.pods ? s.pods.filter(q => q.pearl.state === 'eaten').length : 0, moles: s.moles ? s.moles.filter(o => o.state === 'eaten').length : 0, links: s.chain ? REEF.LINKS - s.chain.links.length : 0, garden: Boolean(s.garden && s.garden.open), powers:");

// The boss fits once the bar is full at Size 4
swap("if (p.tier >= 4 && dist < p.radius * 0.98)", "if (ripe(s) && dist < p.radius * 0.98)");
swap("else if (p.tier >= 4 && dist < p.radius * 1.45)", "else if (ripe(s) && dist < p.radius * 1.45)");
swap("weakened! ${p.tier >= 4 ? 'Swallow it whole!' : 'Reach Size 4 to swallow it whole!'}", "weakened! ${ripe(s) ? 'Swallow it whole!' : 'Now grow to full'}");
swap("bossHintEl, 'innerHTML', p.tier >= 4", "bossHintEl, 'innerHTML', ripe(s)");
swap("'<span class=\"boss-ready\">Weakened! Reach Size 4 to swallow!</span>'", "'<span class=\"boss-ready\">Weakened! Grow to full to swallow it!</span>'");
swap("if (o.state === 'vulnerable' && p.tier >= 4) mark", "if (o.state === 'vulnerable' && ripe(s)) mark");
swap("const ready = b.state !== 'anchored' && p.tier >= 4,", "const ready = b.state !== 'anchored' && ripe(s),", 2);
swap("const ready = b.state === 'vulnerable' && p.tier >= 4,", "const ready = b.state === 'vulnerable' && ripe(s),");
swap("const readyToSwallow = b.state === 'vulnerable' && p.tier >= 4;", "const readyToSwallow = b.state === 'vulnerable' && ripe(s);");
swap("ready ? 'SWALLOW NOW!' : `", "ready ? 'SWALLOW NOW!' : b.state === 'vulnerable' ? 'GROW TO FULL FIRST' : `");
swap("    } else {\n      say(nextLabelEl, 'innerHTML', `<strong>Max", "    } else if (!full(s)) {\n      say(nextLabelEl, 'innerHTML', `<strong>${s.garden.open ? 'Last lap: feast until the bar is full' : 'Break into the walled garden'}</strong> — ${pct}%`);\n    } else {\n      say(nextLabelEl, 'innerHTML', `<strong>Max");
swap("      'Mites & Mitochondria',\n      'Anemones, Pods & Anchors',\n      'Pore Gates & Cell Husks',", "      'Burrowers & Mites',\n      'Centipede & Anemones',\n      'the Walled Garden',");
swap("if (s && s.status === 'won') stepEffects(s, dt);", "if (s && s.status === 'won') stepEffects(s, dt); // (what lives here rests)");

// The picture
swap("        const a = ART[k], g = new V.BufferGeometry(), p = raw", "        if (ART[k].make) return ART[k].make();\n        const a = ART[k], g = new V.BufferGeometry(), p = raw");
swap("      const MAX = 220, meshes = {}", read(at('life-3d.js')) + "      const MAX = 220, meshes = {}");
swap("      let last = 0, slow = 0, seen = 0, ratio = 0;", read(at('life-draw.js')) + "      let last = 0, slow = 0, seen = 0, ratio = 0;");
swap("drawRemnants(s, v); const under", "drawRemnants(s, v); drawLife(s, v); const under");
swap("            mark(o.x, o.y, o.radius * 1.15, '#000000', 0, .1, 0, .62,", "            if (o.up < .5 || o.kind === 'pearl') continue; // under the floor, or with a sign of its own\n            mark(o.x, o.y, o.radius * 1.15, '#000000', 0, .1, 0, .62,");
swap("            else if ((o.cover > 0 || o.shut) && o.tier <= bite(p)) { // held down", "            else if (o.quiet) continue;\n            else if ((o.cover > 0 || o.shut) && o.tier <= bite(p)) { // held down");
swap("if (o.isBossAnchor && o.state === 'idle' && o.tier <= bite(p) && (o.cover", "if (o.isBossAnchor && o.state === 'idle' && o.tier <= bite(p) && (o.cover", 1);
swap("            if (o.state === 'eaten' || (!speck && o.kind === 'reef')) continue;\n            const L = PICK[o.kind],", "            if (o.state === 'eaten' || (!speck && o.kind === 'reef') || o.up < .04 || o.kind === 'pearl' && o.shut) continue;\n            const L = PICK[o.kind === 'shell' && o.state !== 'idle' ? 'clam' : o.kind],");
swap("size = (o.body || o.radius) * w * (o.open", "size = (o.body || o.radius) * w * (o.up === undefined ? 1 : .25 + .75 * o.up) * (o.open");
swap("put(k, fall ? o.startX : o.x, fall ? o.startY : o.y, 0, yaw,", "put(k, fall ? o.startX : o.x, fall ? o.startY : o.y, o.lift && !fall ? o.lift + Math.sin(s.timeElapsed * 1.8 + o.phase) * 4 : 0, yaw,");
swap("o.guard ? -1 : eatable(p, o) ? 1 : 0,", "o.guard ? -1 : eatable(p, o) ? 1 : o.kind === 'pearl' || o.kind === 'mole' && o.tier <= bite(p) ? .45 : 0,");
swap("if (o.state !== 'idle' || o.isBile || o.guard || o.tier <= bite(p) ||", "if (o.state !== 'idle' || o.isBile || o.guard || o.treat || o.chain && !o.tail || o.tier <= bite(p) ||");
swap("const lit = s.threads.find(t => t.o === o).lit; mark", "const lit = s.threads ? s.threads.find(t => t.o === o).lit : 0; mark");
swap("else if ((o.cover > 0 || o.shut) && o.tier <= bite(p)) { // a locked", "else if (!o.quiet && (o.cover > 0 || o.shut) && o.tier <= bite(p)) { // a locked");
swap("[drawSurge, drawRemnantSign, drawNews, drawGains]", "[drawSurge, drawGuide, drawRemnantSign, drawNews, drawGains]");
swap('  function drawObject(s, o) {\n', '  function drawObject(s, o) {\n    if (o.up < .5) return;\n');

// The page
swap('<title>Accretion: power-up test</title>', '<title>Accretion: longer reef test</title>');
html = html.replace(/<meta name="claude:search" content="[^"]*">/, '<meta name="claude:search" content="A playable test level of the browser game Accretion: a longer Capillary Reef. You glide a black hole across an isometric pink reef by mouse, touch or keys and swallow what fits. Each size has something new: pearl pods that open in turn, burrowers that come up where the floor glows, an armoured centipede eaten from the tail, and a walled garden whose lanterns float round the reef before the boss.">');
fs.writeFileSync(at('..', 'playable', '06-longer-reef.html'), html);
console.log('web/playable/06-longer-reef.html', html.length);
