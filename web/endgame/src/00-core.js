// THE CONTRACT. Every other file is one part that registers itself here; parts never call each other, they only read and write S and send events.
// Frozen: only the integrator (job J) changes this file. If you need something from it, write it in your job's "NEEDS" note.
(() => {
  'use strict';
  const V = THREE, parts = [], ears = {};
  const EG = window.EG = {
    V, ART: window.EG_ART, tex: {}, model: {},
    // part('name', { init(S), step(S, dt), draw(S, dt), size(S, w, h) }) — all optional. step runs at a fixed 1/60 s, draw once per picture.
    part(name, p) { p.name = name; parts.push(p); return p; },
    on(ev, f) { (ears[ev] ||= []).push(f); }, emit(ev, d) { for (const f of ears[ev] || []) f(d || {}); },
    clamp: (x, a = 0, b = 1) => Math.max(a, Math.min(b, x)), mix: (a, b, t) => a + (b - a) * t,
    soft(a, b, x) { const t = EG.clamp((x - a) / (b - a)); return t * t * (3 - 2 * t); },
    rng(seed) { let s = seed >>> 0; return () => { s = (s + 0x6D2B79F5) >>> 0; let t = Math.imul(s ^ s >>> 15, 1 | s); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; },
    // Shared by every shader that wants it: value noise, fractal noise, and the temperature colours of falling gas (0 ember, 1 white-hot)
    GLSL: `float h21(vec2 p){p=fract(p*vec2(123.34,456.21));p+=dot(p,p+45.32);return fract(p.x*p.y);}
float vn(vec2 p){vec2 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);return mix(mix(h21(i),h21(i+vec2(1,0)),f.x),mix(h21(i+vec2(0,1)),h21(i+vec2(1,1)),f.x),f.y);}
float fbm(vec2 p){float a=.5,s=0.;for(int i=0;i<4;i++){s+=a*vn(p);p=p*2.03+17.1;a*=.5;}return s;}
vec3 fire(float t){return mix(mix(vec3(.75,.12,.10),vec3(1.,.42,.22),smoothstep(0.,.35,t)),mix(vec3(1.,.72,.38),vec3(1.,.97,.90),smoothstep(.6,1.,t)),smoothstep(.3,.7,t));}
`
  };
  const Q = new URLSearchParams(location.search);
  // THE STATE. World units: the hole starts with radius 1. The galaxy lies in the x-z plane, y is up, the hole never leaves (0,0,0).
  const S = EG.S = {
    time: 0, seed: +(Q.get('seed') || 7), phase: 'opening', // 'opening' → 'play' → 'rival' → 'quasar' → 'end' (director writes the first three, finale the last two)
    stage: +(Q.get('stage') || 1),
    mu: 1,          // the hole's radius AND its pull, in world units (written by sim; grows as gas falls in)
    fed: 0,         // mass swallowed in this stage; need is what the stage asks for (need written by director)
    need: 1,
    heat: 0,        // 0 starving, 1 blazing: how bright the disc round the hole is (written by sim)
    bodies: [],     // see 10-sim.js for one body's fields
    left: 1,        // how much of our galaxy is still there (written by finale)
    stageName: '',  // written by director
    held: null,     // the body the player is tugging (written by play)
    hover: null,
    gas: null,      // typed arrays, see 10-sim.js
    view: { turn: .6, tilt: .62, dist: 27, zoom: 1 }, // radians, radians above the disc, distance in hole radii, player's zoom (dist by director until 'rival', then by finale; the rest by play)
    pointer: { x: 0, y: 0, wx: 0, wz: 0, down: false }, // screen pixels, and where that meets the galaxy's plane
    w: 1, h: 1, quiet: Q.has('quiet')
  };
  // Events: 'grab' {b}, 'release' {b}, 'tear' {b}, 'shock' {x,z}, 'gulp' {b} (swallowed whole), 'escape' {b}, 'grow' {mu}, 'stage' {n}, 'phase' {name}
  EG.boot = async () => {
    const load = (k, src) => new Promise(ok => { const t = new V.TextureLoader().load(src, () => ok(t), undefined, () => ok(t)); t.wrapS = t.wrapT = V.RepeatWrapping; t.anisotropy = 4; EG.tex[k] = t; });
    await Promise.all(Object.entries(EG.ART.pictures).map(([k, s]) => load(k, s)));
    const raw = (b, A) => new A(Uint8Array.from(atob(b), c => c.charCodeAt(0)).buffer);
    for (const k in EG.ART.models) EG.model[k] = EG.ART.models[k].map(m => { // each model is a list of pieces { geo, at }; attribute ink = rgb + glow
      const g = new V.BufferGeometry(), p = raw(m.p, Int16Array), f = new Float32Array(p.length); for (let i = 0; i < p.length; i++) f[i] = p[i] / 32767 * m.m;
      g.setAttribute('position', new V.BufferAttribute(f, 3)); g.setAttribute('normal', new V.BufferAttribute(raw(m.n, Int8Array), 4, true)); g.setAttribute('ink', new V.BufferAttribute(raw(m.k, Uint8Array), 4, true));
      g.setIndex(new V.BufferAttribute(raw(m.i, Uint16Array), 1)); return { geo: g, at: new V.Vector3(...m.at) };
    });
    const ren = EG.ren = new V.WebGLRenderer({ canvas: document.getElementById('gl'), antialias: false, powerPreference: 'high-performance' });
    EG.scene = new V.Scene(); EG.cam = new V.PerspectiveCamera(40, 1, .1, 4000); EG.scene.background = new V.Color(0);
    EG.paint = () => { ren.setRenderTarget(null); ren.render(EG.scene, EG.cam); }; // the hole part replaces this with its own passes
    parts.sort((a, b) => a.name < b.name ? -1 : 1); const ORDER = ['sim', 'play', 'director', 'finale', 'sky', 'bodies', 'gas', 'hole', 'hud', 'sound']; parts.sort((a, b) => ORDER.indexOf(a.name) - ORDER.indexOf(b.name));
    for (const p of parts) if (p.init) p.init(S);
    const size = () => { S.w = innerWidth; S.h = innerHeight; ren.setPixelRatio(Math.min(devicePixelRatio || 1, 1.5)); ren.setSize(S.w, S.h, false); EG.cam.aspect = S.w / S.h; EG.cam.updateProjectionMatrix(); for (const p of parts) if (p.size) p.size(S, S.w, S.h); };
    addEventListener('resize', size); size();
    EG.step = dt => { S.time += dt; for (const p of parts) if (p.step) p.step(S, dt); };
    EG.draw = dt => {
      const v = S.view, d = v.dist * S.mu * v.zoom * Math.max(1, 1.25 / EG.cam.aspect); // a tall phone stands further back
      EG.cam.position.set(Math.sin(v.turn) * Math.cos(v.tilt) * d, Math.sin(v.tilt) * d, Math.cos(v.turn) * Math.cos(v.tilt) * d); EG.cam.lookAt(0, 0, 0); EG.cam.near = d * .02; EG.cam.far = d * 60; EG.cam.updateProjectionMatrix(); EG.cam.updateMatrixWorld();
      for (const p of parts) if (p.draw) p.draw(S, dt); EG.paint();
    };
    let last = 0, owe = 0; const loop = t => { const gap = Math.min(.1, (t - last) / 1000); last = t; owe += gap; while (owe >= 1 / 60) { EG.step(1 / 60); owe -= 1 / 60; } EG.draw(gap); requestAnimationFrame(loop); };
    EG.ready = true; if (!Q.has('frozen')) requestAnimationFrame(loop); // ?frozen: a test page steps and draws by itself
  };
})();
