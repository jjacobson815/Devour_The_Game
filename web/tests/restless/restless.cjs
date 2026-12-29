'use strict';
const fs = require('fs'), path = require('path'), { chromium } = require('playwright');
const known = require('./known.json');
const levels = ['reef','deep','tide','orbit','star','galaxy'];
let seed = 1, games = 2, only;
const args = process.argv.slice(2);
while (args.length) {
  const a = args.shift();
  if (a === '--seed' || a === '--games') {
    const n = Number(args.shift());
    if (!Number.isSafeInteger(n) || n < +(a === '--games') || n > 0xffffffff) throw Error('Invalid '+a);
    if (a === '--seed') seed = n; else games = n;
  } else if (!only && levels.includes(a)) only = a;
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
const scripts = require('../players.cjs')+'\n'+read('steer.js')+'\n'+read('play.js');
async function main() {
  const browser = await chromium.launch();
  try {
    const queue = [], seen = new Set();
    for (const level of only ? [only] : levels) {
      for (let i=0;i<games;i++) queue.push({level,seed:(seed+i)>>>0});
    }
    // Re-run a witness even when the requested range does not include it.
    for (const k of known) if ((!only || only===k.level) && !queue.some(q=>q.level===k.level && q.seed===k.seed))
      queue.push({level:k.level,seed:k.seed,witness:true});
    const results = [];
    async function worker() {
      const page = await browser.newPage({hasTouch:true});
      await page.route('**/*',r=>r.abort());
      let errors;
      page.on('pageerror',e=>errors.push(e.message));
      while (queue.length) {
        const q=queue.shift();
        errors=[];
        try {
          await page.goto('about:blank');
          await page.setContent(html);
          await page.addScriptTag({content:scripts});
          Object.assign(q,await page.evaluate(q=>play(q),q));
          await page.evaluate(()=>0);
        } catch(e) { errors.push(e.message); }
        if (errors.length) q.errors=errors;
        for (const fault of q.faults||[]) {
          const k=known.find(x=>x.level===q.level && x.fault===fault);
          if (!k) process.exitCode=1;
          else if (q.seed===k.seed) seen.add(k);
        }
        if (errors.length) process.exitCode=1;
        results.push(q);
        if (games>10 && results.length%25===0) console.error(results.length,'complete');
      }
    }
    await Promise.all(Array.from({length:Math.min(queue.length,6)},worker));
    for (const q of results.sort((a,b)=>levels.indexOf(a.level)-levels.indexOf(b.level)||a.seed-b.seed)) {
      if (!q.errors && !q.faults?.length) delete q.actions;
      console.log(JSON.stringify(q));
    }
    for (const k of known) if ((!only||only===k.level)&&!seen.has(k)) {
      console.error('Missing known fault',k); process.exitCode=1;
    }
  } finally { await browser.close(); }
}
main().catch(e=>{console.error(e);process.exitCode=1});
