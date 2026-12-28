      // =======================================================================
      // FAR OUT: how the fourth, fifth and sixth place look. There is no ground: a painted sky lies far below, and moves less than you do
      // =======================================================================
      const farTex = {}, farPic = k => { if (farTex[k]) return farTex[k]; const t = farTex[k] = new V.TextureLoader().load(FAR_PIC[k]); t.wrapS = V.MirroredRepeatWrapping; t.wrapT = V.MirroredRepeatWrapping; t.anisotropy = 4; return t; };
      const VOID = { sky: { value: null }, drift: { value: new V.Vector2() }, wide: { value: 3400 }, dial: { value: 0 }, dial2: { value: new V.Vector2() }, ink1: { value: new V.Color() }, bright: { value: 1 }, rich: { value: .5 }, tint: { value: new V.Color(1, 1, 1) } };
      const voidMesh = add(ground.geometry, new V.ShaderMaterial({ side: V.DoubleSide, transparent: true, extensions: der, uniforms: uni({ ...VOID, far: G.far, trip: G.trip, trip_: G.trip_ }), vertexShader: WARP + LENS + `
uniform float far;varying vec2 g;varying float vY,d;void main(){float r=hr*.12*pow(far/(hr*.12),position.x);vec3 w=vec3(hp.x+cos(position.z)*r,0.,hp.z+sin(position.z)*r);d=r/hr;g=unlens(w.xz);w=warp(w);vY=w.y;gl_Position=projectionMatrix*viewMatrix*vec4(w,1.);}`, fragmentShader: `
uniform float T,hr,edgeAt,trip_,wide,dial,bright,rich;uniform vec2 trip,drift,dial2;uniform vec3 hp,ink1,tint;uniform sampler2D sky;varying vec2 g;varying float vY,d;
uniform vec2 waves;uniform float wavesT;uniform vec3 waveA;
float h1(vec2 p){return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5);}
float stars(vec2 p,float size,float share,float px){vec2 i=floor(p/size),f=(fract(p/size)-.5)*size;float k=h1(i);if(k>share)return 0.;vec2 o=(vec2(h1(i+3.1),h1(i+7.7))-.5)*size*.7;float r=length(f-o),b=.35+.65*h1(i+1.3);return b*(.75+.25*sin(T*(1.+2.*k/share)+k*99.))*exp(-r*r/(px*px*(.5+b)));}
float wave(vec2 p,vec2 c){if(wavesT>${REMNANT.WAVES_SEC.toFixed(2)})return 0.;float d=distance(p,c),s=0.;for(int i=0;i<3;i++){float t=wavesT-float(i)*.38;if(t>0.){float e=(d-t*165.)/17.;s+=exp(-e*e)*(1.-smoothstep(.7,1.6,t));}}return s;}
float past(vec2 p){vec2 e=abs(p)-edgeAt;return length(max(e,0.))+min(max(e.x,e.y),0.);}
float hair(float x,float w){return 1.-smoothstep(0.,1.,abs(x)/max(fwidth(x)*w,.0001));}
void main(){vec2 p=g-drift*.42,q=vec2(p.x-p.y,-p.x-p.y)*.70710678;vec3 c=texture2D(sky,q/wide+.5).rgb;c=mix(c,c*c*2.2,rich)*bright*tint;
float px=max(fwidth(g.x)+fwidth(g.y),.5);c+=vec3(.80,.88,1.)*stars(g-drift*.55,86.,.42,px*.9)*.55+vec3(1.,.93,.80)*stars(g-drift*.28+31.,190.,.5,px*1.35)*.9;
float off=mix(past(g),length(g)-500.*trip_,trip.x);
if(dial>0.){ // the engraved dial on which the rounds are drawn: thin rings and spokes, level with you, so that you can tell how fast you go
vec2 e=vec2(g.x-g.y,-g.x-g.y)*.70710678-dial2;float r=length(e),a=atan(e.y,e.x);float lines=hair(fract(r/140.+.5)-.5,1.)*.5+hair(fract(r/700.+.5)-.5,1.8);float s=a/6.2831853*72.;lines+=hair(fract(s+.5)-.5,1.)*step(fract(r/140.),.12)*.8+hair(fract(s/6.+.5)-.5,1.2)*.4*step(200.,r);c+=ink1*min(lines,1.)*dial*(1.-smoothstep(-120.,40.,off));}
float edge=1.-smoothstep(0.,mix(3.,9.,smoothstep(.5,3.,px)),abs(off));c+=ink1*edge*.5*(1.-trip.x)*(.55+.45*step(.5,fract((g.x+g.y)/60.)));
c*=mix(1.,.42,smoothstep(0.,420.,off));
c*=mix(1.,.10,smoothstep(.05,1.5,-vY/hr))*mix(1.,.6,(1.-smoothstep(1.4,5.,d)));
vec2 l=abs(fract(g/18.-.5)-.5)/max(fwidth(g/18.),.0005);float line=(1.-min(min(l.x,l.y)/1.3,1.))*(1.-smoothstep(1.6,5.,d));
c+=line*mix(vec3(.45,.62,.95),vec3(1.,.72,.34),1.-smoothstep(.9,2.4,d))*.62*(.8+.2*sin(d*4.+T*2.));c+=(line*.9+.38)*waveA*wave(g,waves);
c+=vec3(1.,.50,.16)*exp(-max(d-.75,0.)*2.1)*.55;c*=smoothstep(.22,.8,d);
gl_FragColor=vec4(c,(1.-smoothstep(-30.,60.,off)*trip.x)*(1.-trip.y));}` }), 0); voidMesh.visible = false;

      // LINES through space, made afresh every frame: rounds, bent paths, trails, kite strings, the galaxy's net. point: [x, y, half its width (else the line's own)]
      const LINES = 5200, lineGeo = new V.BufferGeometry(), lineAt = (n, k) => { const a = new V.BufferAttribute(new Float32Array(LINES * 2 * n), n).setUsage(V.DynamicDrawUsage); lineGeo.setAttribute(k, a); return a; };
      const lp = lineAt(3, 'position'), lq = lineAt(4, 'q'), lc = lineAt(4, 'ink'); let lineN = 0;
      { const ix = new Uint32Array((LINES - 1) * 6); for (let i = 0; i < LINES - 1; i++) ix.set([i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 2, i * 2 + 1, i * 2 + 3], i * 6); lineGeo.setIndex(new V.BufferAttribute(ix, 1)); }
      const lineMesh = add(lineGeo, new V.ShaderMaterial({ ...glow, uniforms: uni({}), vertexShader: WARP + STAND + `attribute vec4 q,ink;varying vec4 vq,vi;varying float n;void main(){vq=q;vi=ink;n=distance(position.xz,hp.xz)/hr;gl_Position=projectionMatrix*viewMatrix*vec4(stand(position),1.);}`, fragmentShader: `
uniform float T;varying vec4 vq,vi;varying float n;void main(){float e=1.-vq.y*vq.y,a=e; // vq: how far along, across, length of a dash (0: unbroken), how fast the dashes run
if(vq.z>0.){float f=fract((vq.x-T*vq.w)/vq.z);a*=smoothstep(0.,.12,f)*(1.-smoothstep(.45,.57,f));}a*=vi.a*smoothstep(.75,1.2,n);if(a<.004)discard;gl_FragColor=vec4(vi.rgb*a,a*.6);}` }), 1.8); lineMesh.visible = false;
      const line = (pts, wide, color, alpha = 1, dash = 0, speed = 0, up = 2, fadeOut = false) => {
        if (lineN + pts.length + 2 > LINES || pts.length < 2) return; TC.set(color); let far = 0; const n = pts.length;
        const vertex = (x, z, k, along, side, a) => { const i = lineN * 2 + (side > 0 ? 1 : 0); lp.setXYZ(i, x, k, z); lq.setXYZW(i, along, side, dash, speed); lc.setXYZW(i, TC.r, TC.g, TC.b, a); };
        for (let i = 0; i < n; i++) {
          const a = pts[Math.max(0, i - 1)], b = pts[Math.min(n - 1, i + 1)], p = pts[i], dx = b[0] - a[0], dy = b[1] - a[1], l = Math.hypot(dx, dy) || 1, w = (p[2] === undefined ? wide : p[2]), nx = -dy / l * w, ny = dx / l * w; if (i) far += Math.hypot(p[0] - pts[i - 1][0], p[1] - pts[i - 1][1]);
          let al = alpha * (fadeOut ? 1 - i / (n - 1) : 1); if (tripFit) al *= tripFit(p[0], p[1]);
          const go = () => { vertex(p[0] - nx, p[1] - ny, up, far, -1, al); vertex(p[0] + nx, p[1] + ny, up, far, 1, al); lineN++; };
          if (!i) { vertex(p[0], p[1], up, 0, -1, 0); vertex(p[0], p[1], up, 0, 1, 0); lineN++; } go(); if (i === n - 1) { vertex(p[0], p[1], up, far, -1, 0); vertex(p[0], p[1], up, far, 1, 0); lineN++; } // (a point of no width at both ends keeps the lines apart)
        }
      };
      const inView = (x, y, r) => shows(x, y, 0, r);
      Object.assign(SEA, { bolt: [['bolt', 1.1]], panel: [['panel', 1.05]], tank: [['fueltank', 1.02]], dockcrate: [['dockcrate', 1.02]], straggler: [['pod_b', 1.5], ['pod_c', 1.5]], planet: [['planet', .95]], pod: [['pod_a', 1.55, 0], ['pod_b', 1.55, 0]], satellite: [['pod_c', 1.7, 0]], dart: [['dart', 1.45, 0]], twintug: [['twintug', 1.35, 0]], carrier: [['carrier', 1.3, 0]], yardtug: [['yardtug', 1.1, 0]], dock: [['dockA', 1.02, 0], ['dockB', 1.02, 0], ['dockC', 1.02, 0]] });
      Object.assign(CELLS, Object.fromEntries(Object.entries(SEA).filter(([k]) => !(k in CELLS))));
      const FARLOOK = {};
      const drawFar = (s, v, dt) => {
        const on = Boolean(s.far); voidMesh.visible = on; lineMesh.visible = false; if (!on) return; lineN = 0;
        const L = FARLOOK[s.level]; VOID.sky.value = farPic(s.level); VOID.ink1.value.set(FAR[s.level].ink); VOID.dial.value = 0; VOID.bright.value = 1; VOID.rich.value = .5; VOID.tint.value.setRGB(1, 1, 1); VOID.wide.value = 3400; if (tripFit) VOID.drift.value.set(s.player.x, s.player.y); else VOID.drift.value.set(v.x, v.y);
        L.draw(s, v, dt); lineMesh.visible = lineN > 1; if (lineN > 1) { lineGeo.setDrawRange(0, (lineN - 1) * 6); for (const a of [lp, lq, lc]) { a.updateRange.count = lineN * 2 * a.itemSize; a.needsUpdate = true; } }
      };
      const drawFarBoss = (s, v, dt) => { const b = s.boss; if (b.state !== 'eaten') FARLOOK[s.level].boss(s, b, b.state === 'tipping' ? Math.max(.01, Math.min(1, b.tipProgress)) : 0, dt); };

      // 4. The Long Way Round: the engraved dial, every squadron's round in dots, and the bent ones drawn in full
      FARLOOK.orbit = {
        draw(s) {
          VOID.dial.value = .13; VOID.dial2.value.set(0, 1455); VOID.bright.value = 1.55; const p = s.player, F = s.far, C = s.boss;
          for (const f of F.flights) {
            if (f.gone) continue; const W = f.way, fits = f.tier <= p.tier && !(f.tow && p.tier < 4), n = 96, round = []; let near = false;
            if (f.tow && f.ships[0].state !== 'idle' && !f.tail.length) continue;
            for (let i = 0; i <= n; i++) { const q = W.pts[Math.floor(i / n * W.pts.length) % W.pts.length]; round.push([q.x, q.y]); near = near || inView(q.x, q.y, 60); }
            if (near) line(round, fits ? 2.4 : 1.8, f.ink, f.bend ? .16 : fits ? .5 : .28, 18, 0);
            if (f.bend) { const B = f.bend, path = Array.from({ length: 81 }, (_, i) => { const q = eightAt(B, i / 80 * B.long); return [q.x, q.y]; }), wake = Math.min(1, (s.timeElapsed - B.at) * 3); line(path, 11, f.ink, .16 * wake); line(path, 3.2, '#eaf4ff', .9 * wake, 30, 60); mark(B.x, B.y, 26 + 3 * Math.sin(s.timeElapsed * 5), '#ffe082', .8 * wake, 3); }
            for (const o of [...f.ships, ...(f.tail || [])]) if (o.state === 'idle' && !(o.wait > 0) && inView(o.x, o.y, o.radius * 4)) { // the light its engines leave along the way it came
              const r = o.radius, long = f.lone ? 190 : r * 3.6, list = []; for (let i = 0; i <= 7; i++) { const q = shipAt(f, o.d - r * .7 - i / 7 * long), k = Math.exp(-i * .5); list.push([q.x + o.ox, q.y + o.oy, r * (f.lone ? .3 : .34) * (1 - i / 7.6)]); } line(list, 4, f.lone ? '#ffffff' : o.berth !== undefined ? '#ffa24a' : '#58b8ff', .85, 0, 0, r * .55, true);
            }
          }
          // the yard's own light, and the clamps that still hold it together
          if (C.state !== 'eaten' && inView(C.x, C.y, 520)) { for (let i = 0; i < 3; i++) mark(C.x, C.y, 78 + i * 26 + 4 * Math.sin(s.timeElapsed * 2 - i), '#ff9a3c', .3 - i * .08, 5, .10); const w = F.yard; for (let i = 1; i < w.length; i++) if (w[i].state === 'idle' && w[i - 1].state === 'idle' && !F.tow.tail.length) line([[w[i - 1].x, w[i - 1].y], [w[i].x, w[i].y]], 10, '#ff9a3c', .5, 0, 0, 14); for (const o of w) if (o.state === 'idle' && !F.tow.tail.length) line([[o.x, o.y], [C.x, C.y]], 2.5, '#ffb45e', .4, 16, 30, 16); }
        },
        boss(s, b, fall) { put('reactor', fall ? b.startX : b.x, fall ? b.startY : b.y, 0, s.timeElapsed * .2, b.radius * 1.15, b.state === 'aloft' ? .6 : 1, b.tipDirX, b.tipDirY, Math.min(b.tipAngle, .4), fall); }
      };
      // 5. Kite Season: strings with ribbons on them, the golden bow, and gold dust for a road
      Object.assign(CELLS, { ice: [['ice', 1.1]], comet: [['comet', 1.05]], cometKite: [['cometKite', 1.05, 0]], moon: [['moonA', 1.02], ['moonB', 1.02], ['moonC', 1.02]], moonKite: [['moonKite', 1, 0]], asteroid: [['asteroid', 1.05]], shard: [['shard', .95]], world: [['worldA', 1]], worldKite: [['worldKite', 1, 0]], giantKite: [['giantKite', .95, 0]], sunworld: [['worldA', 1.02], ['worldB', 1.02], ['worldC', 1.02], ['worldD', 1.02], ['worldA', 1.02]], crownring: [['crownring', .85]] }); for (const k of ['ice', 'comet', 'cometKite', 'moon', 'moonKite', 'asteroid', 'shard', 'world', 'worldKite', 'giantKite', 'sunworld', 'crownring']) SEA[k] = CELLS[k];
      const bowLine = (from, to, n) => Array.from({ length: n + 1 }, (_, i) => { const v = from + (to - from) * i / n, q = at(STAR.BOW - bowBend(v), v); return [q.x, q.y, 5 + 9 * (1 - Math.abs(v) / STAR.WIDE)]; });
      FARLOOK.star = {
        draw(s) {
          VOID.bright.value = .3; VOID.rich.value = 1; VOID.tint.value.setRGB(.96, .76, 1.22); VOID.wide.value = 3000; const F = s.far, p = s.player, b = s.boss, T = s.timeElapsed;
          for (const K of F.kites) {
            if (K.sun) continue; if (!K.beads.length && !K.head) continue; const top = K.beads.length ? K.beads[K.beads.length - 1].d : K.head.radius, long = K.head || K.beads.length ? top + 40 : 0, n = Math.max(6, Math.ceil(long / 16)), pts = []; let near = false; // (what is left of the string ends in a loose thread)
            for (let i = 0; i <= n; i++) { const q = tailAt(K, long * i / n); pts.push([q.x, q.y]); near = near || inView(q.x, q.y, 60); } if (!near) continue;
            const can = K.beads.length && K.beads[K.beads.length - 1].tier <= p.tier; line(pts, 6, '#ff9f6b', can ? .32 : .16, 0, 0, 13); line(pts, 2.1, can ? '#ffe9b8' : '#e8c3b0', can ? 1 : .6, 0, 0, 14);
            K.beads.forEach((o, i) => { const d = i ? (o.d + K.beads[i - 1].d) / 2 : 0; if (!i || i % 2) return; const q = tailAt(K, d), e = tailAt(K, d + 4); if (inView(q.x, q.y, 20)) put('ribbon', q.x, q.y, 8, -Math.atan2(e.y - q.y, e.x - q.x) + Math.PI / 2, 9, .6); });
          }
          for (const R of F.reels || []) { const list = [[p.x, p.y], ...R.of.filter(o => o.state === 'idle').map(o => [o.x, o.y])]; if (R.boss && b.state !== 'eaten') list.push([b.x, b.y]); line(list, 2.6, '#fff0c4', .95, 0, 0, 14); line(list, 9, '#ffc46b', .35, 26, -120, 12); }
          // the Sun Kite: its bow, whole or cut in two, its string, and the light around the sun
          const K = F.kites[0], W = STAR.WIDE, since = K.tied ? 0 : Math.min(1, (T - F.cutAt) * 1.6), gap = since * 70, ready = p.tier >= 4 && K.tied ? .75 + .25 * Math.sin(T * 4) : .5, c = at(STAR.BOW, 0);
          if (inView(c.x, c.y, 700)) { for (const [a, z] of K.tied ? [[-W, W]] : [[-W, -gap], [gap, W]]) { const l = bowLine(a, z, 34); line(l.map(q => [q[0], q[1], q[2] * 3.2]), 9, '#ffb02e', .22 * ready + .06, 0, 0, 16); line(l, 9, '#ffd166', 1, 0, 0, 22); line(l.map(q => [q[0], q[1], q[2] * .35]), 3, '#fff6d8', .9, 0, 0, 25); } for (const v of [-W, W]) { const q = at(STAR.BOW - bowBend(v), v); put('ribbon', q.x, q.y, 6, 1, 30, .6); } }
          if (K.tied) { const n = 40, pts = Array.from({ length: n + 1 }, (_, i) => { const q = tailAt(K, K.long * i / n); return [q.x, q.y]; }); line(pts, 7, '#ffb02e', .3, 0, 0, 13); line(pts, 2.6, '#ffe9b8', 1, 0, 0, 15); for (const v of [-W, W]) { const q = at(STAR.BOW - bowBend(v), v), m = tailAt(K, 62); line([[q.x, q.y], [m.x, m.y]], 1.8, '#ffe0a0', .7, 0, 0, 16); } }
          if (b.state !== 'eaten' && inView(b.x, b.y, 420)) for (let i = 0; i < 4; i++) mark(b.x, b.y, b.radius * (1.25 + i * .42 + .05 * Math.sin(T * 1.7 - i)), '#ffc04a', .26 - i * .05, 6, .13 - i * .025);
          if (b.state === 'eaten') disk.material.uniforms.gold.value = 1;
        },
        boss(s, b, fall) { put('sun', fall ? b.startX : b.x, fall ? b.startY : b.y, fall ? 0 : 6, s.timeElapsed * .12, b.radius, 1, b.tipDirX, b.tipDirY, Math.min(b.tipAngle, .4), fall); }
      };
      // A road paved with one of the pictures: it slides along at the pace of what rides on it, a whole number of times round
      const paved = (st, g) => add(g, new V.ShaderMaterial({ transparent: true, depthTest: false, depthWrite: false, side: V.DoubleSide, uniforms: uni({ flow, len: { value: st.length }, speed: { value: st.speed }, pic: { value: farRoad(st.pave) }, fade: { value: st.fade || .8 } }), vertexShader: WARP + LENS + `
varying vec2 q;varying float n;void main(){q=uv;n=distance(position.xz,hp.xz)/hr;gl_Position=projectionMatrix*viewMatrix*vec4(warp(lens(position)),1.);}`, fragmentShader: `
uniform float flow,len,speed,fade;uniform sampler2D pic;varying vec2 q;varying float n;void main(){float k=floor(len/620.+.5),x=(q.x-flow*speed)/len*k;vec4 c=texture2D(pic,vec2(x,q.y*.5+.5));float e=1.-smoothstep(.8,1.,abs(q.y));gl_FragColor=vec4(c.rgb*1.1,c.a*fade*e*smoothstep(.8,1.6,n));}` }), 1.4);
      const farRoad = k => { if (farTex[k]) return farTex[k]; const t = farTex[k] = new V.TextureLoader().load(FAR_PIC[k]); t.wrapS = V.RepeatWrapping; t.anisotropy = 4; return t; };
      // 6. Three Pale Spots: seen here only on the way there. Once you are in it, it draws itself (galaxy.js)
      CELLS.system = SEA.system = [['system', 1.5]];
      FARLOOK.galaxy = { draw() { VOID.bright.value = 1.5; VOID.rich.value = .5; VOID.ink1.value.set(0); VOID.wide.value = 3600; }, boss() {} };
