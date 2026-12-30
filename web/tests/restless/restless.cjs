'use strict';
// A player that restarts, turns back, stands still, pauses, turns the phone and lets a power-up go at any moment, on every level.
// node web/tests/restless/restless.cjs [level] [--seed n] [--games n] [--prove]     (web/tests/all.cjs runs it with --prove: two games on each level, then broken pages it must notice)
// Every game must end with a whole result and a win. A fault passes only if known.json has it for that very level and seed.
const fs = require('fs'), path = require('path'), { chromium } = require('playwright'), { did, finish } = require('../finish.cjs');
const known = require('./known.json');
const levels = ['reef','deep','tide','orbit','star','galaxy'];
let seed = 1, games = 2, only, prove = false;
const args = process.argv.slice(2);
while (args.length) {
  const a = args.shift();
  if (a === '--seed' || a === '--games') {
    const n = Number(args.shift());
    if (!Number.isSafeInteger(n) || n < +(a === '--games') || n > 0xffffffff) throw Error('Invalid '+a);
    if (a === '--seed') seed = n; else games = n;
  } else if (a === '--prove') prove = true;
  else if (!only && levels.includes(a)) only = a;
  else throw Error('Unknown level or argument: '+a);
}
const read = f => fs.readFileSync(path.join(__dirname,f),'utf8').replaceAll('\r','');
let html = read('../../index.html');
function patch(from,to) {
  if (!html.includes(from)) throw Error('Missing game hook: '+from);
  html = html.replace(from,()=>to);
}
patch('  // Boot\n  resize();', `
  window.N = {get s(){return state}, input,update,restartGame,threadSpot,at,onCoast,onMap,moonAt,
    COAST,T:TUNING,usePower,canvas,resize,growthBarEl};
  resize();`);
patch('requestAnimationFrame(loop);\n})();','})();');
// Faults put into the page on purpose, one page each, and what must then be reported. They spoil what N.update leaves behind.
const planted = {
  'the growth bar falls back': [/^bar /, 'if (s.timeElapsed > 20 && s.player.mass > 0) growthBarEl.style.width = "0%"'],
  'food hangs on the hole': [/^attached /, 'const o = s.objects.find(o => o.state === "idle" && !o.net && o.tier > s.player.tier); if (o && s.timeElapsed > 5) { o.x = s.player.x; o.y = s.player.y; }'],
  'a number is lost': [/nonfinite/, 'if (s.timeElapsed > 5) s.player.mass = NaN'],
  'the level cannot be won': [/^no win /, 'if (s.status === "won") s.status = "timeout"'],
  'a restart keeps something': [/^dirty restart/, 'N.restartGame = (...a) => { restartGame(...a); state.eatenCount = 1; }'],
  'an error on the page': [/planted/, 'if (s.timeElapsed > 5) setTimeout(() => { throw Error("planted"); })'],
  'a game stops halfway': [/^it ended as "playing"/, '', 'const all = play; window.play = q => { const r = all(q); return {...r, steps: 700, status: "playing", faults: []}; }'],
  'a game brings no result': [/^no whole result/, '', 'window.play = () => ({steps: 1})']
};
const spoil = how => html.replace('window.N = {get s(){return state}, input,update,', () => `window.N = {get s(){return state}, input,update(dt){update(dt);const s=state;${how}},`);
// What is wrong with the results of the games that were asked for. Nothing passes by keeping silent: a game that is missing, stopped halfway or says too little is a fault too
const whole = q => Number.isSafeInteger(q.steps) && q.steps > 0 && typeof q.status === 'string' && Array.isArray(q.faults) && q.faults.every(f => typeof f === 'string' && f);
function judge(asked, results, known) {
  const bad = [], seen = new Set();
  for (const {level,seed} of asked) {
    const say = what => bad.push(level+' '+seed+': '+what), of = results.filter(q => q.level===level && q.seed===seed), q = of[0];
    if (of.length !== 1) { say(of.length+' results instead of one'); continue; }
    for (const e of q.errors||[]) say(e);
    if (!whole(q)) { say('no whole result: '+JSON.stringify([q.steps,q.status,q.faults])); continue; }
    for (const fault of q.faults) {
      const k = known.find(k => k.level===level && k.seed===seed && k.fault===fault);
      if (k) seen.add(k); else say(fault);
    }
    if (q.status !== 'won' && !q.faults.some(f => /^(no win|script) /.test(f))) say('it ended as "'+q.status+'" and not with a win, and does not say why');
    if (q.status === 'won' && q.steps < 300) say('won after '+q.steps+' steps: no level is that short');
  }
  for (const k of known) if (asked.some(q => q.level===k.level) && !seen.has(k)) bad.push(k.level+' '+k.seed+': a known fault is gone, take it out of known.json: '+k.fault);
  return bad;
}
// Made-up results for the judge: twelve good games with one thing changed. Only what names no game may pass
const made = {
  'twelve good games': [''],
  'one game made a single step and is still playing': ['reef 2', { steps: 1, status: 'playing', faults: [] }],
  'one game stopped halfway': ['reef 2', { steps: 2000, status: 'playing', faults: [] }],
  'one game says only how many steps it made': ['reef 2', { steps: 1 }],
  'one game does not say how it ended': ['reef 2', { steps: 2800, faults: [] }],
  'one game does not say whether it found faults': ['reef 2', { steps: 2800, status: 'won' }],
  'one game made no step': ['reef 2', { steps: 0, status: 'won', faults: [] }],
  'one game does not know its steps': ['reef 2', { steps: null, status: 'won', faults: [] }],
  'one game is won at once': ['reef 2', { steps: 1, status: 'won', faults: [] }],
  'one game gave no result': ['reef 2', {}],
  'one game is missing': ['reef 2', null],
  'one game has an error on its page': ['reef 2', { errors: ['made up'] }, true],
  'one game has a new fault': ['reef 2', { faults: ['made up'] }, true],
  'a known fault, seen where it is known': ['', { faults: ['made up'] }, true, ['reef', 2, 'made up']],
  'a known level without a win, seen where it is known': ['', { status: 'timeout', faults: ['no win 1 far'] }, true, ['reef', 2, 'no win 1 far']],
  'a known fault with another seed': ['reef 2', { faults: ['made up'] }, true, ['reef', 1, 'made up'], ['reef 1']],
  'a known fault on another level': ['reef 2', { faults: ['made up'] }, true, ['deep', 2, 'made up'], ['deep 2']],
  'a known fault and a game stopped halfway': ['reef 2', { status: 'playing', faults: ['made up'] }, true, ['reef', 2, 'made up']],
  'a known fault that is gone': ['reef 2', {}, true, ['reef', 2, 'made up']]
};
function judgeMade([names, change, over, listed, also = []]) { // whether the judge names exactly the games it should
  const asked = levels.flatMap(level => [1,2].map(seed => ({level,seed}))), results = [];
  for (const q of asked) { const good = {steps:2800,status:'won',faults:[]}, it = q.level==='reef' && q.seed===2; if (it && change === null) continue; results.push({...q,...(it && change ? {...(over?good:{}),...change} : good)}); }
  if (also.length) { const [level,seed,fault] = listed; results.find(q => q.level===level && q.seed===seed).faults = [fault]; } // the known one is still there
  const named = new Set(judge(asked, results, listed ? [{level:listed[0],seed:listed[1],fault:listed[2]}] : []).map(b => b.split(':')[0]));
  return [...named].join() === names;
}
const scripts = require('../players.cjs')+'\n'+read('steer.js')+'\n'+read('play.js');
async function main() {
  const browser = await chromium.launch(), bad = [];
  try {
    const queue = [];
    for (const level of only ? [only] : levels) {
      for (let i=0;i<games;i++) queue.push({level,seed:(seed+i)>>>0});
    }
    // Re-run a witness even when the requested range does not include it.
    for (const k of known) if ((!only || only===k.level) && !queue.some(q=>q.level===k.level && q.seed===k.seed))
      queue.push({level:k.level,seed:k.seed,witness:true});
    const results = [], asked = queue.map(q => ({level:q.level,seed:q.seed}));
    async function game(page,q,html,more = '') {
      const errors=[], hear=e=>errors.push(e.message);
      page.on('pageerror',hear);
      try {
        await page.goto('about:blank');
        await page.setContent(html);
        await page.addScriptTag({content:scripts+'\n'+more});
        const {steps,status,faults,actions} = await page.evaluate(q=>play(q),q); Object.assign(q,{steps,status,faults,actions});
        await page.evaluate(()=>0);
      } catch(e) { errors.push(e.message); }
      page.off('pageerror',hear);
      if (errors.length) q.errors=errors;
      return q;
    }
    async function open() {
      const page = await browser.newPage({hasTouch:true});
      await page.route('**/*',r=>r.abort());
      return page;
    }
    async function worker() {
      const page = await open();
      while (queue.length) {
        const q=await game(page,queue.shift(),html);
        results.push(q); did();
        if (games>10 && results.length%25===0) console.error(results.length,'complete');
      }
    }
    await Promise.all(Array.from({length:Math.min(queue.length,6)},worker));
    for (const q of results.sort((a,b)=>levels.indexOf(a.level)-levels.indexOf(b.level)||a.seed-b.seed)) {
      if (!q.errors && !q.faults?.length) delete q.actions;
      console.log(JSON.stringify(q));
    }
    bad.push(...judge(asked, results, known.filter(k => !only || only===k.level)));
    if (prove) for (const [name,[expect,how,more]] of Object.entries(planted)) {
      const page = await open(), q = {level:only||'deep',seed:1}; await game(page,q,spoil(how),more); const said=judge([q],[q],[]).map(b=>b.slice(b.indexOf(': ')+2)).filter(f=>expect.test(f));
      await page.close(); did();
      if (said.length) console.log('noticed when',name+':',said[0].split('\n')[0].slice(0,120)); else bad.push('not noticed when '+name);
    }
    if (prove) for (const [name,how] of Object.entries(made)) { did(); if (!judgeMade(how)) bad.push('judged wrongly: '+name); }
  } finally { await browser.close(); }
  for (const b of bad) console.log('FAULT '+b);
  finish(bad);
}
main().catch(e=>{console.error(e);process.exit(1)});
