      // The two remnants: a pale blue hourglass, and a black ball in a tilted gold ring that keeps widening
      const remnant = {};
      {
        const lit = (color, base) => new V.ShaderMaterial({ uniforms: uni({ tint: { value: new V.Color(color) }, base: { value: base } }), vertexShader: 'varying vec3 n;void main(){n=normalize(mat3(modelMatrix)*normal);gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}',
          fragmentShader: 'uniform vec3 tint,eye;uniform float base;varying vec3 n;void main(){vec3 m=normalize(n);float v=abs(dot(m,eye)),k=max(0.,dot(m,normalize(vec3(-.3,.8,.52))));gl_FragColor=vec4(tint*(base+.55*k)+vec3(.8,.95,1.)*pow(1.-v,2.5)*.8+pow(k,24.)*.6,1.);}', transparent: true, side: V.DoubleSide });
        const part = (group, g, m) => { const q = new V.Mesh(g, m); q.renderOrder = 4.2; q.frustumCulled = false; group.add(q); return q; };
        const time = remnant.time = new V.Group(), frame = lit('#e9d9a8', .45);
        part(time, new V.LatheGeometry([[.02, -.95], [.62, -.95], [.66, -.7], [.42, -.32], [.09, 0], [.42, .32], [.66, .7], [.62, .95], [.02, .95]].map(q => new V.Vector2(...q)), 28), lit('#58c4f2', .5));
        for (const y of [-1.02, 1.02]) part(time, new V.CylinderGeometry(.82, .82, .16, 28), frame).position.y = y;
        for (let i = 0; i < 3; i++) { const a = i * Math.PI * 2 / 3; part(time, new V.CylinderGeometry(.055, .055, 2, 8), frame).position.set(Math.cos(a) * .74, 0, Math.sin(a) * .74); }
        const hot = remnant.horizon = new V.Group();
        part(hot, new V.SphereGeometry(.72, 32, 22), new V.MeshBasicMaterial({ color: 0x050205, transparent: true }));
        const gold = part(hot, new V.RingGeometry(.8, 1.9, 72, 1), new V.ShaderMaterial({ ...blend, uniforms: uni({}), vertexShader: 'varying vec2 q;void main(){q=position.xy;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}', fragmentShader: `
uniform float T;varying vec2 q;void main(){float r=length(q),s=0.; // one ring that stays, and two that widen from it and fade
for(int i=0;i<2;i++){float u=fract(T*.55+float(i)*.5);s+=(1.-smoothstep(.0,.09,abs(r-(.95+.85*u))))*(1.-u);}
float a=clamp((1.-smoothstep(.07,.12,abs(r-.95)))+s,0.,1.);gl_FragColor=vec4(vec3(1.,.76,.16)*a+vec3(.0,.2,.5)*pow(a,6.)*.4,a);}` }));
        gold.rotation.x = -Math.PI / 2 + .5;
        for (const k in remnant) { remnant[k].visible = false; scene.add(remnant[k]); }
      }
      const drawRemnants = (s, v) => {
        for (const k in remnant) remnant[k].visible = false;
        const p = s.player;
        for (const r of s.pair || []) {
          const g = remnant[r.key], color = POWERS[r.key].color, end = r.state === 'taken' ? .42 : REMNANT.COLLAPSE_SEC, t = r.state === 'waiting' ? 0 : r.t / end; if (t >= 1) continue;
          const grow = r.state === 'waiting' ? soft01(r.t / .35) : 1, k = r.state === 'taken' ? t * t : 0, x = r.x + (v.x - r.x) * k, y = r.y + (v.y - r.y) * k;
          g.visible = true; g.position.set(x, (42 + Math.sin(s.timeElapsed * 2) * 3) * (1 - k * 1.2), y); g.scale.setScalar(Math.max(.01, REMNANT.LOOKS * grow * (1 - t * t) * (1 - .4 * (r.state === 'waiting' ? r.fill || 0 : 0))));
          g.rotation.set(0, r.key === 'time' ? s.timeElapsed * .8 : orbit.turn, // (its ring always leans toward the camera)
             r.state === 'collapsing' ? t * 2 : Math.sin(s.timeElapsed * 1.3) * .12 + Math.sin(s.timeElapsed * 34) * .1 * (r.fill || 0)); // it trembles while the ring fills
          if (r.state === 'waiting') { mark(r.x, r.y, REMNANT.LOOKS * 1.4, color, .95 * grow, 5, 0, .5); mark(r.x, r.y, REMNANT.LOOKS * (1.4 + 1.4 * (s.timeElapsed * .6 % 1)), color, .5 * grow * (1 - s.timeElapsed * .6 % 1), 4); }
        }
        const time = lookOf(s, 'time'), wide = lookOf(s, 'horizon');
        if (time.k > 0) mark(p.x, p.y, p.radius * REMNANT.SLOW_REACH_RADII * .97, '#4fb8ff', .65 * time.k, 4, .17 * time.k); // as far as time is slow
        if (p.dilates > 0) for (const o of s.objects) if (o.alive && o.state === 'idle' && !o.guard && slowAt(p, o.x, o.y, 1) < .75) mark(o.x, o.y, o.radius + 5, '#7fdcff', p.dilates, 3.4); // held by it
        if (p.over) for (const o of s.objects) if (o.state === 'idle' && o.tier > p.tier && eatable(p, o)) { const u = (s.timeElapsed * .9 + o.id * .37) % 1; mark(o.x, o.y, o.radius * (1.1 + .5 * u), '#ffb02e', 1 - u, 4); } // all that has just become food
        disk.scale.setScalar(1 + .3 * wide.k); disk.material.uniforms.gold.value = wide.k; // a wider rim, and gold. It only looks wider: the hole's reach is what it was
        for (const [key, look] of [['time', time], ['horizon', wide]]) if (look.k > 0) { mark(p.x, p.y, p.radius * 1.9, POWERS[key].color, .22 * look.k, 9); if (look.ring > .002) mark(p.x, p.y, p.radius * 1.9, POWERS[key].color, look.k, 9, 0, -look.ring); } // how much of it is left
        const w = s.wavesAt === undefined ? 9 : s.timeElapsed - s.wavesAt; U.wavesT.value = w < REMNANT.WAVES_SEC ? w : 9;
        if (s.pair) { const [a, b] = s.pair; U.waves.value.set(a.x, a.y, b.x, b.y); U.waveA.value.set(POWERS[a.key].color); U.waveB.value.set(POWERS[b.key].color); }
      };
