// Plays the endgame by script, checks the rules, and takes the pictures every job is judged by.
// Usage: node web/endgame/tests/check.cjs [outdir]     (needs: npm i playwright && npx playwright install chromium; run pack.py first)
// THREE_JS=path/to/three.min.js uses a local copy of three r128 when the page can't reach the internet.
let pw; try { pw = require('playwright'); } catch { pw = require('/opt/node-tools/node_modules/playwright'); }
const fs = require('fs'), path = require('path'), out = path.resolve(process.argv[2] || path.join(__dirname, 'shots')); fs.mkdirSync(out, { recursive: true });
(async () => {
  const errors = [], bad = [], ok = (c, t) => { console.log((c ? 'ok   ' : 'FAIL ') + t); if (!c) bad.push(t); };
  const browser = await pw.chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
  const open = async (q = '', view = { width: 1280, height: 720 }) => {
    const p = await browser.newPage({ viewport: view }); p.on('pageerror', e => errors.push(e.message)); p.on('console', m => { if (/ERROR|not compiled|INVALID/.test(m.text())) errors.push(m.text().slice(0, 600)); });
    if (process.env.THREE_JS) await p.route('**/three.min.js', r => r.fulfill({ contentType: 'text/javascript', body: fs.readFileSync(process.env.THREE_JS, 'utf8') }));
    await p.goto('file://' + path.resolve(__dirname, '../index.html') + '?frozen&' + q); await p.waitForFunction('window.EG && EG.ready');
    if (errors.length) { console.log('FAIL the page has an error:', errors[0]); process.exit(1); } // nothing below means anything on a broken page
    await p.evaluate(() => {
      window.run = n => { for (let i = 0; i < n; i++) EG.step(1 / 60); };
      window.tugTo = (b, near) => { let t = 0; EG.S.held = b; while (b.near > near && t++ < 900 && b.state === 'orbit') EG.step(1 / 60); EG.S.held = null; return t / 60; };
      window.feed = (kind, near) => { const b = EG.S.bodies.find(b => b.kind === kind) || EG.addBody(kind, 13, 1); const held = tugTo(b, near); let t = 0; while (b.state === 'orbit' && t++ < 3000) EG.step(1 / 60); return { held, wait: t / 60, end: b.state }; };
      window.count = k => EG.S.gas.kind.reduce((n, x) => n + (x === k), 0);
    });
    return p;
  };
  const snap = async (p, name) => { await p.evaluate(() => EG.draw(1 / 60)); await p.evaluate(() => new Promise(r => { EG.draw(1 / 60); r(); })); await p.screenshot({ path: path.join(out, name + '.png') }); };
  let p = await open('seed=7'); await p.evaluate(() => run(5)); await snap(p, '1-opening');
  // One good pass: torn, wrapped, collided, eaten
  let r = await p.evaluate(() => feed('yellow', 3.3)); ok(r.end === 'torn' && r.held < 3 && r.wait < 12, `a yellow star is torn: held ${r.held.toFixed(1)} s, falls for ${r.wait.toFixed(1)} s`);
  await p.evaluate(() => run(25)); await snap(p, '2-just-torn'); await p.evaluate(() => run(100)); await snap(p, '3-stream-meets-itself'); const spray = await p.evaluate(() => [count(2), count(3)]); ok(spray[0] > 200 && spray[1] > 60, `the stream runs into itself: ${spray[0]} in the disc, ${spray[1]} sprayed out`);
  await p.evaluate(() => run(110)); await snap(p, '4-ring'); const fed = await p.evaluate(() => { run(1500); return EG.S.fed; }); ok(fed > 4.5 && fed <= 10.01, `it feeds the hole: ${fed.toFixed(1)} of 10`);
  // Too deep: swallowed whole, worth less. Left alone: nothing falls in by itself
  p = await open('seed=7'); r = await p.evaluate(() => feed('yellow', 1.5)); ok(r.end === 'gone', 'held too long, it is swallowed whole'); ok(await p.evaluate(() => EG.S.fed) < fed, 'and that feeds the hole less than a good pass');
  p = await open('seed=7'); ok(await p.evaluate(() => { const n = EG.S.bodies.length; run(60 * 90); return n > 3 && EG.S.bodies.length === n && EG.S.fed === 0; }), 'left alone for 90 s, every orbit holds');
  // The mouse itself: press on a star, hold, let go
  const at = await p.evaluate(() => { for (let i = 0; i < 300; i++) { EG.draw(1 / 60); const q = EG.S.bodies.map(b => ({ b, v: new EG.V.Vector3(b.x, 0, b.z).project(EG.cam) })).find(q => Math.abs(q.v.x) < .85 && q.v.y < .75 && q.v.y > -.8); if (q) { window.B = q.b; return [(q.v.x + 1) / 2 * innerWidth, (1 - q.v.y) / 2 * innerHeight]; } run(12); } }); // wait until something is in view
  await p.mouse.move(...at); await p.mouse.down(); r = await p.evaluate(() => { const a = B.near; run(40); return [EG.S.held === B, B.near < a]; }); await p.mouse.up(); ok(r[0] && r[1] && await p.evaluate(() => EG.S.held === null), 'press, hold and release work with the mouse');
  // The whole thing, played by a simple bot
  p = await open('seed=7'); const seen = new Set(), t0 = Date.now(); let phone = null;
  const all = await p.evaluate(() => { const S = EG.S, marks = {}; window.shots = []; let t = 0; while ((S.phase === 'play' || S.phase === 'rival') && t < 60 * 900) { marks[S.stage] ??= +S.time.toFixed(0); if (t % 30 === 0 && !S.bodies.some(b => b.state === 'orbit' && b.near < b.K.tear)) { const b = S.bodies.filter(b => b.state === 'orbit').sort((a, b) => a.at - b.at)[0]; if (b) tugTo(b, Math.max(2.5, b.K.tear * .72)); } EG.step(1 / 60); t++; } return { marks, end: +S.time.toFixed(0), phase: S.phase }; });
  ok(all.phase === 'quasar' && all.end > 90 && all.end < 420, `a simple bot finishes: stages start at ${JSON.stringify(all.marks)}, merger at ${all.end} s`);
  await p.evaluate(() => run(60 * 9)); await snap(p, '6-quasar'); await p.evaluate(() => run(60 * 60)); ok(await p.evaluate(() => EG.S.phase) === 'end', 'it reaches the end screen'); await snap(p, '7-end');
  p = await open('seed=7&stage=4'); await p.evaluate(() => run(60 * 6)); await snap(p, '6a-rival');
  p = await open('seed=7&stage=3'); await p.evaluate(() => { feed('red', 5); run(110); }); await snap(p, '5-red-giant');
  p = await open('seed=7', { width: 390, height: 844 }); await p.evaluate(() => { feed('yellow', 3.3); run(150); }); await snap(p, '8-phone');
  ok(!errors.length, 'no errors on the page' + (errors.length ? ': ' + [...new Set(errors)].join(' | ') : '')); await browser.close();
  console.log(bad.length ? `${bad.length} FAILED` : 'ALL OK', '— look at the pictures in', out); process.exit(bad.length ? 1 : 0);
})();
