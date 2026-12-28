const assert = require('node:assert/strict');
const L = require('./rules.js');
const dt = 1 / 60;

function until(s, done, seconds, label) {
  for (let i = 0; i < seconds / dt; i++) {
    if (done()) return;
    L.step(s, dt);
  }
  assert.ok(done(), 'Timed out ' + label + ' at ' + s.timeElapsed.toFixed(1) + 's, arc ' + s.net?.arc);
}
function go(s, point, done, label) {
  s.input.targetWorld = { x: point.x, y: point.y };
  until(s, done, 50, label);
}
function lap(s, q, dir = 1, test = false) {
  go(s, q.pearl, () => s.net?.q === q, 'touching pearl');
  const n = q.closed;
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
function play(seed, arm) {
  const s = L.build(seed);
  go(s, s.objects[0], () => s.eatenCount === 1, 'first bite');
  const sizes = [1];
  for (const q of s.places.filter(q => !q.arm || q.arm === arm)) {
    if (s.player.tier < 4) assert.ok(L.ready(s, q), 'no reachable food at ' + q.index);
    lap(s, q, arm);
    if (!sizes.includes(s.player.tier)) sizes.push(s.player.tier);
  }
  assert.deepEqual(sizes, [1,2,3,4]);
  console.log(seed, arm, s.timeElapsed.toFixed(1),s.player.mass);
  return s;
}
practice();
for (const arm of [-1,1]) for (const seed of [0,1,2,3,4]) play(seed, arm);
