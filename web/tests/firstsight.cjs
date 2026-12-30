// Plays every level once from its start to its win, all three power-ups on the way, and draws it. The programs that draw things on the graphics card
// must all be there after the first second: one that is made later makes the game stutter the first time something new comes into view.
// Usage: node web/tests/firstsight.cjs [level]      (needs playwright and three@0.128.0, like drawn.cjs; the players come from restless/)
const { did, finish } = require('./finish.cjs');
const fs = require('fs'), path = require('path'), { chromium } = require('playwright');
const three = path.join(path.dirname(require.resolve('three')), 'three.min.js'), only = process.argv[2];
let html = fs.readFileSync(path.join(__dirname, '..', 'index.html'), 'utf8').replace(/\r\n/g, '\n'); const errors = [];
const hook = (a, b) => { if (html.split(a).length !== 2) throw Error('Hook not found, update firstsight.cjs: ' + a); html = html.replace(a, () => b); };
hook('  const gfx = (() =>', '  const gfxFrom = performance.now(), gfx = (() =>'); // how long the picture takes to be set up
hook('          ren.render(scene, cam);', '          ren.render(scene, cam); window.ren = ren;');
hook('  // Boot\n  resize();', `  window.gfxTook = performance.now() - gfxFrom;
  window.N = { get s() { return state; }, get travel() { return travel; }, input, update, render, restartGame, threadSpot, at, onCoast, onMap, moonAt, COAST, T: TUNING, usePower, SLOTS };
  // Boot\n  resize();`);
hook('requestAnimationFrame(loop);\n})();', '})();');
const read = f => fs.readFileSync(path.join(__dirname, f), 'utf8');

const play = level => {
  let r = 7; Math.random = () => (r = Math.imul(1664525, r) + 1013904223 >>> 0) / 4294967296;
  N.restartGame(false, level); const s = N.s, p = s.player, drive = steer(s), t = performance.now(); N.render(); const first = performance.now() - t;
  const made = () => ren.info.programs.length, late = [], sizes = new Set(), used = [], wants = [...N.SLOTS]; let had = 0, mark = '', near = 0, pictures = 0, shownBoss = false, after = 0;
  for (let i = 1; i < 60 * 900 && after < 60 * 6; i++) {
    if (s.status === 'playing') { drive(s, i); sizes.add(p.tier); } else after++;
    // the three power-ups one after another, from the second size on, each when the one before is over
    if (p.tier >= 2 && wants.length && s.status === 'playing' && !s.power && i % 300 === 0) { const k = wants[0]; s.bank[k] = Math.max(1, s.bank[k] || 0); if (N.usePower(s, k)) { used.push(k); wants.shift(); } }
    N.update(1 / 60);
    const now = [p.tier, s.status, s.power && s.power.kind, s.boss.state, s.boss.anchorsRemaining, s.far && s.far.phase, Boolean(N.travel), used.length].join(); if (now !== mark) { mark = now; near = i + 45; }
    if (i <= 60 || i < near ? i % 3 : i % 20) continue; // closely after anything new, now and then in between
    N.render(); pictures++; if (s.boss.state !== 'anchored') shownBoss = true;
    if (s.timeElapsed <= 1) had = made(); else if (made() > had) { late.push(`${had} to ${made()} at ${s.timeElapsed.toFixed(1)} s, size ${p.tier}, ${s.status}, boss ${s.boss.state}, ${used.join(' ') || 'no power-up yet'}`); had = made(); }
  }
  return { late, first: Math.round(first), sizes: [...sizes].length, used, status: s.status, had, pictures, shownBoss, seconds: +s.timeElapsed.toFixed(1), gl: Boolean(window.ren) };
};

(async () => {
  const browser = await chromium.launch({ args: ['--enable-unsafe-swiftshader'] }), all = ['reef', 'deep', 'tide', 'orbit', 'star', 'galaxy'], levels = only ? all.filter(n => n === only) : all;
  if (!levels.length) throw Error('Not a level: ' + only);
  const queue = [...levels], one = async () => { for (let level; level = queue.shift();) { // a fresh page for each: what one level has made would hide what the next one lacks
    const page = await browser.newPage({ viewport: { width: 480, height: 300 } }); page.on('pageerror', e => errors.push(level + ': ' + e.message));
    await page.route('**/*', q => /three(\.min)?\.js$/.test(q.request().url()) ? q.fulfill({ path: three, contentType: 'application/javascript' }) : q.abort());
    await page.setContent(html); await page.waitForFunction(() => window.N); await page.addScriptTag({ content: require('./players.cjs') + '\n' + read('restless/steer.js') });
    const g = await page.evaluate(play, level), took = await page.evaluate(() => Math.round(gfxTook)); await page.close();
    if (!g.gl) errors.push(level + ': it was not drawn');
    if (g.status !== 'won' || g.sizes !== (level === 'deep' ? 5 : 4) || g.used.length !== 3 || !g.shownBoss) errors.push(`${level}: the play did not see everything: ${JSON.stringify(g)}`);
    for (const l of g.late) errors.push(`${level}: programs grew from ${l}`); did();
    console.log(`${level}: ${g.had} programs, ${g.pictures} pictures, won after ${g.seconds} s; setting up ${took} ms, first picture ${g.first} ms`);
  } };
  await Promise.all([one(), one()]); await browser.close(); for (const e of errors) console.log('FAULT ' + e); finish(errors);
})();
