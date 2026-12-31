// node web/tests/drawn/drawn.cjs [level] [--prove]     (web/tests/all.cjs runs it with --prove: every level at both sizes, then nine broken pages it must notice)
// Use NODE_PATH to point at an external installation of playwright and three@0.128.0.
// Uses Playwright Chromium by default. Set DRAWN_CHANNEL=chrome for installed Chrome.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');
const { did, finish } = require('../finish.cjs');
const three = path.join(path.dirname(require.resolve('three')), 'three.min.js');
const html = fs.readFileSync(path.join(__dirname, '../../index.html'), 'utf8').replace(/\r\n/g, '\n');
const start = performance.now();
const elapsed = () => ((performance.now() - start) / 1000).toFixed(1);
const args = process.argv.slice(2);
const prove = args.includes('--prove');
const levels = args.filter(x => x !== '--prove');
const faults = {
  'script error': 'setTimeout(() => { throw Error("probe") }, 0)',
  'console error': 'console.error("probe")',
  'missing WebGL': 'const original = HTMLCanvasElement.prototype.getContext; HTMLCanvasElement.prototype.getContext = function(type,...a){return type.includes("webgl") ? null : original.call(this,type,...a)}',
  'lost WebGL': 'gl.getExtension("WEBGL_lose_context").loseContext()',
  'missing model': 'delete ART.vesicle',
  'missing picture': 'FAR_PIC.star = "data:image/jpeg;base64,AA=="',
  'blank': 'gl.clearColor(0,0,0,0); gl.clear(gl.COLOR_BUFFER_BIT)',
  'single colour': 'gl.clearColor(1,0,0,1); gl.clear(gl.COLOR_BUFFER_BIT)',
  'frozen': 'if (window.painted) return; window.painted = true'
};

function hook(page, needle, replacement) {
  if (page.split(needle).length !== 2) throw Error('Check page hook: ' + needle);
  return page.replace(needle, () => replacement);
}

// Insert hooks only in the in-memory copy. Leave the game's rendering, maps and tuning intact.
function instrument(fault) {
  const inject = (...names) => names.includes(fault) ? faults[fault] + ';\n' : '';
  let page = hook(html, '  const makeGfx = () =>', inject('missing model', 'missing picture') +
    'window.assets = { ART, KIT, pictures: { FLOOR, FLOOR_DEEP, ...FAR_PIC } };\n  const makeGfx = () =>');
  page = hook(page, '  function render() {', '  function render() {\n' + inject('frozen'));
  page = hook(page, '          ren.render(scene, cam);',
    '          ren.render(scene, cam);\n' +
    '          window.sceneProbe = {ren, scene, cam, skins, beast, meshes};\n' +
    '          { const gl = ren.getContext(); ' + inject('lost WebGL', 'blank', 'single colour') + ' }');
  page = hook(page, '  // Boot\n  resize();',
    '  window.game = { gfx, LEVELS, TOUCH, update, render, restartGame, updatePlayerGrowth, get state(){return state} };\n' +
    inject('script error','console error') + '  // Boot\n  resize();');
  page = hook(page, '  requestAnimationFrame(loop);\n})();', '})();');
  return hook(page, '<script src="https://cdnjs.cloudflare.com', '<script>' +
    inject('missing WebGL') +
    'document.addEventListener("webglcontextlost",()=>window.lost=true,true);</script><script src="https://cdnjs.cloudflare.com');
}

// These are the packed parts, before runtime procedural models are added.
async function assets() {
  const { ART, KIT, pictures } = window.assets;
  function check(set, keys) {
    for (const key of keys.split(' ')) {
      const m = set[key];
      if (!m || !m.p || !m.i) throw Error('missing model: ' + key);
    }
  }
  check(ART, 'vesicle atp swim lyso mite mite2 mito anemone arch pod cilia gate husk virus bundle isopod boss arm krill1 krill2 krill3 pyrite coral1 coral2 coral3 smoker whale crinoid barnacle ammonite probe siphon reef pod_a pod_b pod_c dart twintug carrier');
  check(KIT, 'hull_s hull_m hull_l cabin bridge funnel mast sail crane crate container tyre house block wall float_round float_square lamp crown_wheel crown_sails crown_bell moonball moonring moonarm');
  await Promise.all(['FLOOR','FLOOR_DEEP','star','orbit','galaxy','starRoad','galaxyRoad'].map(async key => {
    const image = new Image();
    image.src = pictures[key] || '';
    try { await image.decode(); } catch { throw Error('missing picture: ' + key); }
  }));
}

async function play(level) {
  const { restartGame, update, render, updatePlayerGrowth } = game;
  restartGame(false, level);
  const s = game.state, p = s.player, b = s.boss;
  const canvas = document.getElementById('glCanvas');
  const gl = canvas.getContext('webgl2') || canvas.getContext('webgl');
  if (!game.gfx || !gl || THREE.REVISION !== '128') throw Error('missing WebGL or Three r128');
  if (gl.isContextLost()) throw Error('lost WebGL');
  const surface = document.createElement('canvas');
  surface.width = 128; surface.height = 96;
  const ctx = surface.getContext('2d', {willReadFrequently:true});
  function pixels() {
    if (window.lost || gl.isContextLost()) throw Error('lost WebGL');
    if (!canvas.checkVisibility({opacityProperty:true,visibilityProperty:true})) throw Error('hidden canvas');
    ctx.clearRect(0,0,128,96);
    ctx.drawImage(canvas,0,0,128,96);
    const data = ctx.getImageData(0,0,128,96).data;
    let low = 255, high = 0, visible = 0;
    for (let i=0; i<data.length; i+=4) if (data[i+3] > 8) {
      const light = data[i]+data[i+1]+data[i+2];
      low = Math.min(low, light / 3); high = Math.max(high, light / 3); visible++;
    }
    if (visible < 64) throw Error('blank WebGL frame');
    if (high-low < 3) throw Error('single colour WebGL frame');
    return data;
  }
  const changed = (a,b) => a.some((v,i) => Math.abs(v-b[i]) > 3);
  const advance = n => { for (let i=0; i<n; i++) update(1/60); };
  function frame() {
    if (s.status !== 'playing' || s.level !== level) throw Error('wrong game state');
    render();
    return pixels();
  }
  // Far levels load textures lazily on their first draw. Wait for Three's loaders
  // before comparing steps so texture arrival can't masquerade as player motion.
  const manager = THREE.DefaultLoadingManager;
  let waiting = false;
  const loaded = new Promise((resolve,reject) => {
    manager.onStart = () => { waiting = true; };
    manager.onLoad = resolve;
    manager.onError = () => reject(Error('missing picture in texture loader'));
  });
  render();
  if (gl.isContextLost()) throw Error('lost WebGL');
  if (waiting) await Promise.race([loaded, new Promise((_,reject) =>
    setTimeout(() => reject(Error('texture load timed out')), 15000))]);
  // Arm the freeze probe only after the texture warmup.
  if (window.painted) window.painted = false;
  const initial = frame(), radius = p.radius, x = p.x, y = p.y;
  window.dispatchEvent(new KeyboardEvent('keydown',{code:'KeyD'}));
  advance(24);
  window.dispatchEvent(new KeyboardEvent('keyup',{code:'KeyD'}));
  if (!(Math.hypot(p.x-x,p.y-y)>1 && s.timeElapsed>0)) throw Error('game did not move');
  const moving = frame();
  if (!changed(initial,moving)) throw Error('frozen after 24 moving steps');

  // Fast forward food collection. The game computes tier and animates radius itself.
  p.mass = s.steps[1]; updatePlayerGrowth(s); advance(30);
  if (!(p.tier >= 2 && p.radius > radius)) throw Error('did not grow');
  const grown = frame();
  if (!changed(moving,grown)) throw Error('frozen during growth');

  // Move close enough for the final reveal, then frame even the elevated moon.
  p.mass = s.steps[3]; updatePlayerGrowth(s);
  p.x = b.x - 200; p.y = b.y; p.vx = p.vy = 0;
  advance(level === 'galaxy' ? 240 : 45);
  if (level === 'galaxy' && s.far.phase === 'play') throw Error('no galaxy reveal');
  s.camera.x = b.x; s.camera.y = b.y;
  const shown = frame();
  if (!changed(grown,shown)) throw Error('frozen near boss');
  // Same view, same game step. Removing the boss alone must change actual pixels.
  const {ren,scene,cam,skins,beast,meshes} = sceneProbe;
  const boss = {reef:skins[0],deep:meshes.siphon,tide:meshes.moon,orbit:meshes.reactor,star:meshes.sun,galaxy:beast}[level];
  if (!boss?.visible || boss.count === 0) throw Error('missing boss model');
  boss.visible = false;
  try {
    ren.render(scene,cam);
    if (!changed(shown,pixels())) throw Error('boss did not appear');
  } finally { boss.visible = true; }
}

async function run(browser, phone, fault) {
  const viewport = phone ? {width:390,height:844} : {width:1280,height:720};
  const page = await browser.newPage({viewport,hasTouch:phone,isMobile:phone});
  const errors = [];
  page.on('pageerror', e => errors.push('script error: '+e.message));
  page.on('console', m => { if (m.type()==='error') errors.push('console error: '+m.text().slice(0,250)); });
  page.on('crash', () => errors.push('page crash'));
  const check = () => { if (errors.length) throw Error(errors.join('\n')); };
  try {
    await page.route('**/*', route => route.request().url() === 'https://cdnjs.cloudflare.com/ajax/libs/three.js/r128/three.min.js'
      ? route.fulfill({path:three,contentType:'application/javascript'}) : route.abort());
    await page.setContent(instrument(fault), {waitUntil:'load'});
    await page.evaluate(assets);
    const keys = await page.evaluate(({width,height,phone}) => {
      if (!game.gfx) throw Error('missing WebGL');
      if (innerWidth!==width || innerHeight!==height || game.TOUCH!==phone) throw Error('wrong viewport');
      return Object.keys(game.LEVELS);
    }, {...viewport,phone});
    if (keys.length!==6 || levels.length>1 || levels.some(k=>!keys.includes(k))) throw Error('Expected one of '+keys.join(', '));
    check();
    for (const level of fault ? [levels[0] || keys[0]] : levels.length ? levels : keys) {
      try {
        await page.evaluate(play,level);
        await page.evaluate(() => { if (window.lost) throw Error('lost WebGL'); });
        check();
      } catch (e) { throw Error(level+' '+viewport.width+': '+e.message+' '+errors.join(' ')); }
      console.log(elapsed()+'s',level,viewport.width,'start, movement, growth, boss OK'); did();
    }
  } finally { await page.close(); }
}

(async () => {
  const browser = await chromium.launch({channel:process.env.DRAWN_CHANNEL || undefined,args:['--enable-unsafe-swiftshader']});
  try {
    for (const phone of [false,true]) await run(browser,phone);
    if (prove) for (const fault of Object.keys(faults)) {
      try { await run(browser,false,fault); }
      catch (e) {
        if (!e.message.includes(fault)) throw e;
        console.log('caught',fault,e.message.split('\n')[0]); did(); continue;
      }
      throw Error('missed '+fault);
    }
    console.log('PASS in '+elapsed()+'s');
  } finally { await browser.close(); }
  finish([]);
})().catch(e => { console.error(e); finish([e.message]); });
