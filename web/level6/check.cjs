const assert = require('node:assert/strict');
const L = require('./rules.js');
const dt = 1 / 60;

function until(s, done, seconds, label) {
  for (let i = 0; i < seconds / dt; i++) {
    if (done()) return;
    if (s.player.tier < 4) assert.ok(s.objects.some(o => L.edible(s,o)), 'out of food during ' + label);
    L.step(s, dt);
  }
  assert.ok(done(), 'Timed out ' + label + ' at ' + s.timeElapsed.toFixed(1) + 's, arc ' + s.net?.arc);
}
function go(s, point, done, label) {
  s.input.targetWorld = { x: point.x, y: point.y };
  until(s, done, 50, label);
}
function lap(s, q, dir = 1, test = false, capture) {
  go(s, q.pearl, () => s.net?.q === q, 'touching pearl');
  const n = q.closed;
  if (capture) capture(s, 'ordinary-net');
  const arcTo = a => go(s, L.at(q, q.start + dir * a), () => s.net?.arc * dir >= a - .01, 'following lane');
  if (test) {
    arcTo(1.4);
    go(s, q.pearl, () => Math.abs(s.net.arc) < .02, 'turning back');
    assert.equal(q.closed, n);
    assert.equal(s.eatenCount, 1);
  }
  for (const a of [1.5, 3, 4.5, 5.9]) arcTo(a);
  assert.equal(q.closed, n);
  go(s, q.pearl, () => q.closed > n, 'returning to pearl');
}
function practice() {
  const s = L.build();
  go(s, s.objects[0], () => s.eatenCount === 1, 'first bite');
  lap(s, s.places[0], 1, true);
  assert.equal(s.eatenCount, 9);
  lap(s, s.places[1], -1);
  assert.equal(s.eatenCount, 17);
  assert.ok(s.objects.filter(o => o.tier === 2).every(o => o.state === 'idle'));
  console.log('Both nets closed. Reversing returned no catch. Pairs stayed outside the catch.');
}
function route(seed, arm, capture = () => {}) {
  const s = L.build(seed);
  go(s, s.objects[0], () => s.eatenCount === 1, 'first bite');
  const sizes = [1];
  for (const q of s.places.filter(q => !q.arm || q.arm === arm)) {
    if (s.player.tier < 4) assert.ok(L.ready(s, q), 'no reachable food at ' + q.index);
    if (q.index === 9) capture(s, 'size-4');
    lap(s, q, arm, false, q.index === 0 ? capture : null);
    if (!sizes.includes(s.player.tier)) sizes.push(s.player.tier);
  }
  assert.deepEqual(sizes, [1,2,3,4]);
  assert.ok(s.objects.some(o => o.tier === 4 && o.state !== 'idle'));
  return s;
}
function play(seed, arm, capture = () => {}) {
  const s = route(seed, arm, capture);
  go(s, s.boss, () => s.phase === 'reveal', 'near spots');
  for (const phase of ['reveal','breath', 'beats', 'lap']) {
    until(s, () => s.phase === phase, 10, phase);
    assert.equal(L.ready(s,s.boss), phase === 'lap');
    capture(s, phase);
  }
  go(s, s.boss.pearl, () => !!s.net, 'lit pearl');
  go(s, L.at(s.boss, s.boss.start + 2.1), () => s.net.arc > 2, 'part way round');
  capture(s,'partial');
  go(s, s.boss, () => L.distance(s.player,s.boss) < 60, 'leaving lane');
  assert.ok(!s.net && L.ready(s,s.boss) && !s.boss.closed);
  lap(s, s.boss, arm);
  assert.equal(s.phase,'swallow');
  capture(s,'swallow');
  until(s, () => s.phase === 'specks', 8, 'tail first');
  assert.equal(s.status,'playing');
  capture(s,'specks');
  until(s, () => s.status === 'won', 6, 'fading');
  capture(s,'done');
  const finish = s.timeElapsed;
  for (let i=0;i<1800;i++) L.step(s,dt);
  assert.equal(s.phase,'done');
  console.log('Seed',seed, arm < 0 ? 'left' : 'right','won in',finish.toFixed(1),'s, food available through growth, missed lap retried');
  return s;
}

function basics() {
  const s = L.build(7);
  assert.deepEqual(s,L.build(7));
  assert.notDeepEqual(s.objects,L.build(8).objects);
  for (const q of [s.player,...s.objects,...s.places,s.boss]) {
    assert.ok(Math.max(Math.abs(q.x),Math.abs(q.y))+(q.radius || 0) < L.T.HALF);
  }
  go(s, L.aim(s), () => s.eatenCount === 1, 'solar system');
  go(s, s.places[0], () => !!s.net, 'first pearl');
  // Cut through the loop to take an ordinary bite instead.
  go(s, s.places[0], () => s.eatenCount > 1, 'ordinary eating');
  assert.ok(!s.net && !s.places[0].closed);
  const {a,b} = s.streams[0], length = L.distance(a,b);
  Object.assign(s.player,a);
  s.input.targetWorld = null;
  s.input.stick = {x:(b.x-a.x)/length, y:(b.y-a.y)/length};
  until(s, () => s.ride > .9, 2, 'stream boost');
  s.input.stick = null;
  s.player.vx = s.player.vy = 0;
  for (let i=0;i<55;i++) L.step(s,dt);
  assert.ok(s.ride > .9 && s.rideLeft > 0);
  for (let i=0;i<30;i++) L.step(s,dt);
  assert.ok(s.ride < .1 && !s.rideLeft);
  console.log('Seeded board, ordinary eating and one second of coasting OK');
}

async function browserCheck(browser, touch, frames) {
  const width = touch ? 390 : 1440, height = touch ? 844 : 900;
  const page = await browser.newPage({viewport: {width,height}, hasTouch: touch, isMobile: touch});
  const errors = [], label = width+'x'+height;
  const path = require('node:path');
  const shot = name => page.screenshot({path: path.join(__dirname,'output','playwright',label+'-'+name+'.png')});
  page.on('pageerror', e => errors.push(e.message));
  page.on('console', m => { if (m.type()==='error') errors.push(m.text()); });
  // Allow the real loop to boot, then advance in fixed ticks between pointer events.
  await page.addInitScript(() => {
    const raf = window.requestAnimationFrame.bind(window);
    let count = 0;
    window.requestAnimationFrame = f => ++count <= 3 ? raf(f) : 0;
  });
  await page.goto(require('node:url').pathToFileURL(path.join(__dirname,'index.html')).href);
  await page.waitForTimeout(550);
  assert.deepEqual(errors, []);
  assert.equal(await page.evaluate(()=>THREE.REVISION), '128');
  assert.deepEqual(await page.evaluate(()=>[innerWidth,innerHeight]),[width,height]);
  await shot('opening');
  const advance = n => page.evaluate(n => {
    for (let i=0; i<n; i++) Level6.step(state,1/60);
    paint();
  },n);
  const click = async a => {
    const [x,y] = await page.evaluate(a => {
      const q = state.places[0];
      return view.project(a === null ? state.objects[0] : Level6.at(q,q.start+a));
    },a);
    if (touch) await page.touchscreen.tap(x,y);
    else await page.mouse.click(x,y);
  };
  await click(null);
  await advance(148);
  assert.equal(await page.evaluate(()=>state.eatenCount),1);
  await click(0);
  await advance(199);
  assert.ok(await page.evaluate(()=>state.net?.q === state.places[0]));
  if (touch) {
    const cdp = await page.context().newCDPSession(page);
    const send = (type,x,y) => cdp.send('Input.dispatchTouchEvent',{ type, touchPoints: x ? [{x,y}] : [] });
    await send('touchStart',107,614);
    assert.deepEqual(await page.evaluate(()=>[pad.style.left,pad.style.top]),['107px','614px']);
    for (let i=0;i<40;i++) {
      const a = await page.evaluate(()=>state.net ? state.net.q.start+state.net.arc : null);
      if (a === null) break;
      await send('touchMove',107-82*Math.sin(a),614+41*Math.cos(a));
      await advance(22);
    }
    await send('touchEnd');
  } else {
    for (const a of [1.65,3.3,4.95,0]) {
      await click(a);
      await advance(a===0 ? 155 : 198);
    }
  }
  assert.equal(await page.evaluate(()=>state.places[0].closed),1,'pointer lap');
  await advance(12);
  await shot('net');
  const restart = page.getByRole('button',{name:'Restart'});
  async function checkReset() {
    if (touch) await restart.tap(); else await restart.click();
    assert.ok(await page.evaluate(()=>JSON.stringify(state)===JSON.stringify(Level6.build()) && $('back').hidden && pad.hidden));
  }
  await checkReset();
  const steps = {'ordinary-net':50,'size-4':115,reveal:222,breath:105,beats:78,lap:170,partial:1,swallow:207,specks:72,done:120};
  for (const [phase, saved] of Object.entries(frames)) {
    await page.evaluate(s=>{ state=s; },saved);
    await advance(steps[phase]);
    assert.equal(await page.evaluate(()=>$('back').hidden),phase!=='done');
    assert.ok(await page.evaluate(()=>{
      const before = JSON.stringify(state);
      view.draw(state);
      return before===JSON.stringify(state);
    }),'drawing changed state');
    if (['size-4','reveal','breath','lap','swallow','specks','done'].includes(phase)) {
      await page.waitForTimeout(450);
      await shot(phase==='breath'?'ending':phase);
    }
    await checkReset();
  }
  assert.deepEqual(errors,[]);
  // Verify the destination without starting the other game or its soundtrack.
  const host = require('node:url').pathToFileURL(path.join(__dirname,'..','index.html')).href;
  await page.route(host, route => route.fulfill({contentType:'text/html',body:'<title>Host</title>'}));
  await page.evaluate(done=>{ state=done; paint(); },frames.done);
  const back = page.getByRole('button',{name:'Back to The Host'});
  if (touch) await back.tap(); else await back.click();
  await page.waitForURL(host,{timeout:5000});
  await page.close();
  console.log(label,touch?'touch joystick':'mouse','lap, Restart during play and every ending phase, delayed return and Host destination, no page errors');
}

async function main() {
  basics();
  practice();
  const frames = {};
  for (const arm of [-1,1]) for (const seed of [0,1,2,3,4]) {
    play(seed,arm, seed === 3 && arm === -1 ? (s,k)=>{frames[k]=structuredClone(s);} : undefined);
  }
  const browser = await require('playwright').chromium.launch({args:['--enable-unsafe-swiftshader']});
  try {
    await browserCheck(browser,false,frames);
    await browserCheck(browser,true,frames);
  } finally { await browser.close(); }
  console.log('All checks passed. Pictures in web/level6/output/playwright/');
}
if (require.main === module) main().catch(e=>{console.error(e); process.exitCode=1;});
module.exports = { play, route, lap };
