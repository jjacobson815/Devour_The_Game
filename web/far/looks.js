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
        const on = Boolean(s.far); voidMesh.visible = on; lineMesh.visible = false; if (s.level !== 'galaxy') { beast.visible = false; for (const m of specks) m.visible = false; voidMesh.material.depthWrite = true; } if (!on) return; lineN = 0;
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
      // 6. Three Pale Spots: rings of light, the web that closes in them, and the creature the galaxy turns out to be
      Object.assign(CELLS, { system: [['system', 1.5]], sunlet: [['sunA', 1.12, 0], ['sunB', 1.12, 0], ['sunC', 1.12, 0]], pair: [['pairA', 1.02, 0], ['pairB', 1.02, 0]], cluster: [['clusterA', 1.05, 0], ['clusterB', 1.05, 0]], nebula: [['nebulaA', 1.05, 0], ['nebulaB', 1.05, 0]] }); for (const k of ['system', 'sunlet', 'pair', 'cluster', 'nebula']) SEA[k] = CELLS[k];
      // It is the sea beast of the deep sea, drawn in stars: points alone at first, then its edges light up from the tips of the arms inward, and then its own colours come through.
      // It lies just under the plane you move on. On the way in it goes arms first
      const BEASTU = { at: { value: new V.Vector3() }, size: { value: 1 }, reach: { value: 1 }, lit: { value: 0 }, skin: { value: 0 }, breath: { value: 0 }, gulp: { value: 0 }, dust: { value: 1 }, yaw: { value: .5 } };
      const beast = (() => { const g = ART.beast.make().toNonIndexed(), P = g.attributes.position, n = P.count, b = new Float32Array(n * 3); let far = 0, low = 1e9, high = -1e9; for (let i = 0; i < n; i++) { b[i * 3 + i % 3] = 1; far = Math.max(far, Math.hypot(P.getX(i), P.getZ(i))); low = Math.min(low, P.getY(i)); high = Math.max(high, P.getY(i)); } g.setAttribute('corner', new V.BufferAttribute(b, 3)); BEASTU.reach.value = far; BEASTU.high = high;
        return add(g, new V.ShaderMaterial({ transparent: true, depthWrite: true, side: V.DoubleSide, extensions: { derivatives: true }, uniforms: uni(BEASTU), vertexShader: `
uniform float T,size,reach,breath,gulp,yaw;uniform vec3 hp,at;attribute vec3 corner;attribute vec4 ink;varying vec3 vb,vn,vc;varying float vr,vg;
void main(){vb=corner;vc=ink.rgb;float r=length(position.xz)/reach;vr=r;float c=cos(yaw),s=sin(yaw);mat2 m=mat2(c,s,-s,c);vec3 p=position/reach;p.xz=m*p.xz;vn=vec3(0.);vn.xz=m*normal.xz;vn.y=normal.y;
float a=.16*sin(T*.5+r*3.)*r*(1.-gulp);p.xz=mat2(cos(a),sin(a),-sin(a),cos(a))*p.xz;p*=1.+breath*.055;p.y*=.62;vec3 w=vec3(at.x+p.x*size,at.y+p.y*size,at.z+p.z*size);
float t=clamp(gulp*1.55-(1.-r)*.55,0.,1.);t=t*t*(3.-2.*t);vg=t;vec2 o=w.xz-hp.xz;float k=(1.-r*.4)*t*2.4;o=mat2(cos(k),sin(k),-sin(k),cos(k))*o;w.xz=hp.xz+o*(1.-t);w.y=mix(w.y,-30.,t);
gl_Position=projectionMatrix*viewMatrix*vec4(w,1.);}`, fragmentShader: `
uniform float T,lit,skin,dust;uniform vec3 eye;varying vec3 vb,vn,vc;varying float vr,vg;
void main(){vec3 f=fwidth(vb);vec3 q=smoothstep(vec3(0.),f*1.15,vb);float edge=1.-min(min(q.x,q.y),q.z),point=smoothstep(.90,1.,max(max(vb.x,vb.y),vb.z)),on=smoothstep(0.,.22,lit*1.25-(1.-vr));
vec3 n=normalize(vn+vec3(0.,.001,0.));float shade=.45+.55*max(dot(n,normalize(vec3(-.3,.8,.5))),0.),rim=pow(1.-abs(dot(n,eye)),2.);vec3 sea=mix(vec3(.05,.34,.40),vec3(.32,.24,.62),smoothstep(.15,.95,vr));
vec3 body=mix(sea*shade+vec3(.25,.85,.80)*rim*.55,vc*1.55*shade+vec3(.30,.75,.80)*rim*.45,skin);float tw=.6+.4*sin(T*2.+vr*40.+vb.x*3.);
vec3 c=body*on+vec3(.60,1.,.93)*edge*on*mix(.75,.07,skin)+vec3(.8,1.,.97)*point*tw*mix(.45*dust,1.,on);float al=max(on*mix(.62,.97,skin),max(edge*on*mix(.8,.2,skin),point*tw*.5*dust));al*=1.-smoothstep(.93,1.,vg);if(al<.01)discard;gl_FragColor=vec4(c,al);}` }), 1.2); })(); beast.visible = false;
      const specks = [0, 1, 2].map(() => { const m = add(new V.SphereGeometry(1, 20, 14), new V.MeshBasicMaterial({ color: '#eafff8', transparent: true, depthTest: false, depthWrite: false }), 9); m.visible = false; return m; });
      const arcOf = (R, a, long, n, r = R.r) => Array.from({ length: n + 1 }, (_, i) => { const t = a + long * i / n; return [R.x + Math.cos(t) * r, R.y + Math.sin(t) * r]; });
      const drawRing = (s, R, T) => {
        const F = s.far, L = F.lap && F.lap.R === R ? F.lap : null, own = R.beast, ready = fitsIn(s, R) && !(R.rest > 0); if (own ? F.phase !== 'lap' : !s.objects.some(o => o.ring === R && o.state === 'idle')) return; if (!inView(R.x, R.y, R.r + 60)) return;
        const wide = own ? 2.2 : 1, col = ready || L ? '#8ff5e6' : '#7d8fc4', dir = L ? L.dir : -R.turn; let round = arcOf(R, R.a, Math.PI * 2 * dir, 72);
        line(round, 9 * wide, col, L ? .3 : ready ? .22 : .08); line(round, (ready ? 2.6 : 1.8) * wide, ready || L ? '#d9fffa' : col, ready || L ? .85 : .4, own ? 46 : 26, L ? 190 : ready ? 60 : 0);
        if (L) { const n = Math.max(2, Math.ceil(L.arc / .09)), wake = arcOf(R, R.a, L.dir * L.arc, n); line(wake, 7 * wide, '#ffffff', .95, 0, 0, 4); line(wake, 20 * wide, '#7fe8dc', .35, 0, 0, 3);
          for (let i = 1; i * .5 < L.arc; i++) { const a = R.a + L.dir * i * .5, b = a + L.dir * Math.min(2.2, (L.arc - i * .5) * .9); if (Math.abs(b - a) < .3) continue; const q = ringAt(R, a), e = ringAt(R, b), m = [(q.x + e.x) / 2 + (R.x - (q.x + e.x) / 2) * .12, (q.y + e.y) / 2 + (R.y - (q.y + e.y) / 2) * .12]; line([[q.x, q.y], m, [e.x, e.y]], 1.5 * wide, '#bff9ef', .6, 0, 0, 5); } }
        const c = R.pearl, k = own ? 30 : 15, beat = .5 + .5 * Math.sin(T * 4 + R.id); if (inView(c.x, c.y, 90)) { put('netpearl', c.x, c.y, 2 + (ready ? 2 * beat : 0), 0, k * (ready || L ? 1 + .1 * beat : .8), ready || L ? 1 : .2); if (ready && !L) { mark(c.x, c.y, k * (1.7 + .25 * beat), '#ffe082', .95, 3.4); const u = (T * .7 + R.id * .3) % 1; mark(c.x, c.y, k * (1.7 + 2 * u), '#dffff8', .7 * (1 - u), 2.4); } }
      };
      FARLOOK.galaxy = {
        draw(s, v, dt) {
          VOID.bright.value = .95; VOID.rich.value = .55; VOID.wide.value = 3300; const F = s.far, p = s.player, T = s.timeElapsed, b = s.boss;
          for (const R of F.rings) drawRing(s, R, T); drawRing(s, F.own, T);
          if (F.shut) { const k = (T - F.shut.at) / .55, R = F.shut.R; if (k < 1) { const e = k * k, c = { x: R.x + (p.x - R.x) * e, y: R.y + (p.y - R.y) * e, r: R.r * (1 - e) }; line(arcOf(c, 0, Math.PI * 2, 60), 6, '#ffffff', .95 * (1 - e), 0, 0, 5); for (let i = 0; i < 9; i++) { const q = ringAt(c, i * .7), w = ringAt(c, i * .7 + 2.3); line([[q.x, q.y], [w.x, w.y]], 1.8, '#bff9ef', .8 * (1 - e), 0, 0, 5); } } else F.shut = null; }
          for (const o of s.objects) if (o.net && o.state === 'idle' && inView(o.x, o.y, 200)) line([[p.x, p.y], [o.x, o.y]], 1.6, '#c9fff2', .55, 0, 0, 8);
          // the three spots, and what they are on
          const near = Math.max(0, 1 - Math.hypot(p.x - b.x, p.y - b.y) / 2600), gulp = b.state === 'tipping' ? Math.min(1, b.tipProgress) : 0, on = b.state !== 'eaten', ph = F.phase; beast.visible = on && inView(b.x, b.y, GALAXY.REACH * 1.2);
          BEASTU.at.value.set(b.state === 'tipping' ? b.startX : b.x, -BEASTU.high / BEASTU.reach.value * GALAXY.REACH * .62 - 12, b.state === 'tipping' ? b.startY : b.y); { const d = -BEASTU.at.value.y * Math.cos(orbit.tilt) / Math.sin(orbit.tilt) * .55; BEASTU.at.value.x -= Math.sin(orbit.turn) * d; BEASTU.at.value.z -= Math.cos(orbit.turn) * d; } // it lies lower, so it is moved up the screen by as much as that shows
          BEASTU.size.value = GALAXY.REACH; BEASTU.lit.value = ph === 'play' ? 0 : ph === 'reveal' ? soft01(F.since / GALAXY.SHOW.reveal) : 1; BEASTU.skin.value = ph === 'play' || ph === 'reveal' ? 0 : ph === 'breath' ? .8 * soft01(F.since / GALAXY.SHOW.breath) : .8 + .2 * gulp; BEASTU.breath.value = ph === 'breath' ? Math.sin(Math.min(1, F.since / GALAXY.SHOW.breath) * Math.PI) : ph === 'lap' ? .12 * Math.sin(T * 1.2) : 0; BEASTU.gulp.value = gulp; BEASTU.dust.value = .35 + .65 * near;
          voidMesh.material.depthWrite = false;
          if (on) SPOTS.forEach((q, i) => { const k = soft01(gulp * 1.5 - .5), a = k * 1.6, c = Math.cos(a), d = Math.sin(a), dx = q.x - p.x, dy = q.y - p.y, x = p.x + (dx * c - dy * d) * (1 - k), y = p.y + (dx * d + dy * c) * (1 - k), beat = .5 + .5 * Math.sin(T * 1.3 - i * .5), r = 44 * (1 - .85 * k) * (1 + .06 * BEASTU.breath.value); if (k < 1) { put('palespot', x, y, 0, i, r, .8 + .2 * beat); for (let j = 0; j < 3; j++) mark(x, y, r * (1.35 + j * .5 + .12 * beat), '#d8fff4', (.34 - j * .1) * (1 - k), 4, .16 - j * .045); } });
          // and at the very end: three pale specks, held inside the hole, and gone
          const since = s.status === 'won' ? F.since : -1; specks.forEach((m, i) => { const k = since < 0 ? 0 : soft01((since - .3 - i * .35) / .8) * (1 - soft01((since - 4.6) / 1.6)); if (m.visible = k > .01) { const r = p.radius * .884, u = (i - 1) * .3 * r, w = (i === 1 ? .02 : .12) * r + r * .22; m.position.set(v.x + Math.cos(orbit.turn) * u, w * Math.cos(orbit.tilt), v.y - Math.sin(orbit.turn) * u).addScaledVector(dir, 200); m.scale.setScalar(r * .075 * (1 + .1 * Math.sin(T * 2 + i))); m.material.opacity = k; } });
        }, boss() {}
      };
