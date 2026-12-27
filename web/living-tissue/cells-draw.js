      // LIVING TISSUE: which model stands for what in the first area, and the skin of the dividing cell
      const SEA = { ...PICK, reef: [['beast', 3]] }, CELLS = {
        platelet: [['disc', 1]], lipid: [['fat', 1]], ribosome: [['ribo', 1.1]], vesicle: [['lyso', .85], ['bubbles', .92]], tendon: [['mito', 1], ['stack', 1]],
        strut: [['hairs', 1.1], ['arch', 1.05]], fry: [['whip', 1.25, 0]], shoal: [['rodA', 1.75, 0], ['rodB', 1.75, 0], ['rodC', 1.75, 0]], mite: [['slipA', 1.15, 0], ['slipB', 1.15, 0]], crawler: [['amoeba', 1.05, 0]], spider: [['star', 1.05, 0]],
        nugget: [['crystal', .85], ['bubbles', .9]], bossVesicle: [['white', 1.15, 0]], mole: [['drill', 1.2, 0]], link: [['bead', 1.05, 0]], linkHead: [['beadHead', 1.05, 0]],
        wall: [['rind', 1]], treat: [['crystal', 1], ['bubbles', 1], ['fat', 1.05], ['hairs', 1]], lamp: [['spore', .95]], reef: [['beast', 3]] };
      const lookFor = deep => Object.assign(PICK, deep ? SEA : CELLS); // the two places share some kinds of creature, not their looks
      // One smooth skin that is a ball while the cell is whole, narrows at the waist as `pinch` goes from 0 to 1, and is a ball again for each half
      const skins = [0, 1].map(() => { const m = add(new V.SphereGeometry(1, 72, 40), new V.ShaderMaterial({ ...blend, side: V.FrontSide, uniforms: uni({ pinch: { value: 0 }, ready: { value: 0 }, show: { value: 1 } }), vertexShader: `
uniform float T,pinch;varying vec3 n,q;void main(){vec3 d=normalize(position);float a=pinch*.985,a2=a*a,c=d.x*d.x,c2=2.*c-1.,r=sqrt(max(a2*c2+sqrt(max(1.-a2*a2*(1.-c2*c2),0.)),.0004)); // an oval of Cassini turned round its long axis
r*=1.+.022*sin(d.x*6.+T*1.3)*sin(d.z*5.-T*1.1)+.015*sin(d.y*9.+T*1.7);vec3 p=d*r,u=p-vec3(a,0.,0.),w=p+vec3(a,0.,0.);q=p;n=normalize(mat3(modelMatrix)*(u*dot(w,w)+w*dot(u,u)));gl_Position=projectionMatrix*modelViewMatrix*vec4(p,1.);}`, fragmentShader: `
uniform vec3 eye;uniform float T,ready,show;varying vec3 n,q;
void main(){float v=max(dot(normalize(n),eye),0.),rim=pow(1.-v,2.4),spot=pow(max(dot(normalize(n),normalize(normalize(vec3(-.30,.80,.52))+eye)),0.),46.);
float grain=smoothstep(.55,.95,sin(q.x*17.+T*.5)*sin(q.y*19.-T*.4)*sin(q.z*18.+T*.3)+.45);
vec3 c=mix(vec3(.62,.22,.86),vec3(.40,.92,1.),smoothstep(.1,.9,rim)),sheen=.5+.5*cos(6.283*(vec3(0.,.33,.67)+v*1.4+q.x*.3));c=mix(c,sheen,.28*rim);c=mix(c,vec3(1.,.80,.34),ready*(.35+.5*rim));
float al=clamp(.17+.70*rim+.10*grain+spot*.9,0.,.94)*show;gl_FragColor=vec4((c+spot)*al,al);}` }), 4.6); m.visible = false; return m; });
      const TALL = .84; // how high the cell stands against its width
      const drawCrowd = s => {
        if (s.crowd > .03) { // held back by white cells: soft pale rings and feelers, nothing like the red of harm
          const p = s.player, k = s.crowd; for (let i = 0; i < 3; i++) mark(p.x, p.y, p.radius * (1.3 + .22 * i + .04 * Math.sin(s.timeElapsed * 3 + i)), '#e6e0ff', k * (.75 - .2 * i), 3.5 - i * .6, i ? 0 : .12 * k);
          for (const o of s.objects) if (o.keeper && o.guard && o.state === 'idle' && Math.hypot(o.x - p.x, o.y - p.y) < p.radius + o.radius + 45) for (let i = 1; i < 6; i++) mark(o.x + (p.x - o.x) * i * .12, o.y + (p.y - o.y) * i * .12, 9 - i, '#f4f0ff', 0, 2, .75 * k);
        }
      };
      const drawCell = (s, dt) => {
        for (const m of skins) m.visible = false; if (s.level !== 'reef') return;
        const p = s.player, all = s.twin ? [s.boss, s.twin] : [s.boss], half = Boolean(s.split), go = p => p * p;
        const worn = 1 - s.boss.anchorsRemaining / TUNING.BOSS_ANCHOR_COUNT, was = s.boss.waist === undefined ? 0 : s.boss.waist, waist = s.boss.waist = half ? 0 : was + (.45 + .53 * Math.sqrt(worn) - was) * (1 - Math.exp(-2.5 * dt));
        all.forEach((b, i) => {
          if (b.state === 'eaten') return;
          const gone = b.state === 'tipping' ? Math.max(0, Math.min(1, b.tipProgress)) : 0, ready = b.state !== 'anchored' && ripe(s) ? 1 : 0, r = b.radius * (1 + Math.sin(b.pulsePhase) * .025) * (1 - .9 * go(gone)), turn = half ? s.split.a : .6 + Math.sin(s.timeElapsed * .3) * .1;
          const y = r * TALL * .92 - go(gone) * U.hr.value * .5 + (gone ? 0 : sagAt(b.x, b.y)), m = skins[i], shown = shows(b.x, b.y, y, r * 2);
          if (shown) { m.visible = true; m.position.set(b.x, y, b.y); m.rotation.set(0, -turn, 0); m.scale.set(r, r * TALL, r); const u = m.material.uniforms; u.pinch.value = waist; u.ready.value += (ready - u.ready.value) * .1; u.show.value = 1 - gone * gone * gone; }
          // a heart in each end of it, further and further apart
          const apart = half ? 0 : waist * r * .98, size = r * (half ? .95 : .62 + .1 * (1 - waist));
          for (const k of half ? [0] : [-1, 1]) put('heart', b.x + Math.cos(turn) * apart * k, b.y + Math.sin(turn) * apart * k, y - (gone ? 0 : sagAt(b.x, b.y)), s.timeElapsed * .25 * (k || 1) + i, size, ready ? .6 : .6, 0, 0, 0, 0);
          if (!half) s.objects.filter(o => o.isBossAnchor).forEach((o, j) => { // a bundle of threads runs to each anchor and is drawn in once that is gone
            armOut[j] = Math.max(0, Math.min(1, armOut[j] + (o.state === 'idle' ? dt : -dt * 1.6))); if (armOut[j] > .05) put('tether', b.x, b.y, 0, -Math.atan2(o.startY - b.y, o.startX - b.x), 122 * (.3 + .7 * armOut[j]), .6);
          });
        });
      };
