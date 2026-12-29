'use strict';
// A player that restarts, turns back, stands still, pauses, turns the phone and lets a power-up go at any moment, on every level.
// node web/tests/restless/restless.cjs [level] [--seed n] [--games n] [--prove]     (web/tests/all.cjs runs it with --prove: two games on each level, then broken pages it must notice)
// Any fault that is not written down in known.json fails it.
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
  'an error on the page': [/planted/, 'if (s.timeElapsed > 5) setTimeout(() => { throw Error("planted"); })']
};
const spoil = how => html.replace('window.N = {get s(){return state}, input,update,', () => `window.N = {get s(){return state}, input,update(dt){update(dt);const s=state;${how}},`);
const scripts = require('../players.cjs')+'\n'+read('steer.js')+'\n'+read('play.js');
async function main() {
  const browser = await chromium.launch(), bad = [];
  try {
    const queue = [], seen = new Set();
    for (const level of only ? [only] : levels) {
      for (let i=0;i<games;i++) queue.push({level,seed:(seed+i)>>>0});
    }
    // Re-run a witness even when the requested range does not include it.
    for (const k of known) if ((!only || only===k.level) && !queue.some(q=>q.level===k.level && q.seed===k.seed))
      queue.push({level:k.level,seed:k.seed,witness:true});
    const results = [];
    async function game(page,q,html) {
      const errors=[], hear=e=>errors.push(e.message);
      page.on('pageerror',hear);
      try {
        await page.goto('about:blank');
        await page.setContent(html);
        await page.addScriptTag({content:scripts});
        Object.assign(q,await page.evaluate(q=>play(q),q));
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
        for (const fault of q.faults||[]) {
          const k=known.find(x=>x.level===q.level && x.fault===fault);
          if (!k) bad.push(q.level+' '+q.seed+': '+fault);
          else if (q.seed===k.seed) seen.add(k);
        }
        for (const e of q.errors||[]) bad.push(q.level+' '+q.seed+': '+e);
        if (!q.steps && !q.errors) bad.push(q.level+' '+q.seed+': not played');
        results.push(q); did();
        if (games>10 && results.length%25===0) console.error(results.length,'complete');
      }
    }
    await Promise.all(Array.from({length:Math.min(queue.length,6)},worker));
    for (const q of results.sort((a,b)=>levels.indexOf(a.level)-levels.indexOf(b.level)||a.seed-b.seed)) {
      if (!q.errors && !q.faults?.length) delete q.actions;
      console.log(JSON.stringify(q));
    }
    for (const k of known) if ((!only||only===k.level)&&!seen.has(k)) {
      bad.push('a known fault is gone, take it out of known.json: '+k.level+' '+k.seed+' '+k.fault);
    }
    if (prove) for (const [name,[expect,how]] of Object.entries(planted)) {
      const page = await open(), q = await game(page,{level:only||'deep',seed:1},spoil(how)), said=[...q.faults||[],...q.errors||[]].filter(f=>expect.test(f));
      await page.close(); did();
      if (said.length) console.log('noticed when',name+':',said[0].split('\n')[0].slice(0,120)); else bad.push('not noticed when '+name);
    }
  } finally { await browser.close(); }
  for (const b of bad) console.log('FAULT '+b);
  finish(bad);
}
main().catch(e=>{console.error(e);process.exit(1)});
