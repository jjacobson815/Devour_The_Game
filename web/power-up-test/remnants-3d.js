      // The three remnants: a pale blue hourglass, a black ball in a tilted gold ring that keeps widening, and a green whirl round a dark core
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
        const whirl = remnant.surge = new V.Group();
        part(whirl, new V.SphereGeometry(.42, 28, 20), new V.MeshBasicMaterial({ color: 0x03120a, transparent: true }));
        const arms = part(whirl, new V.RingGeometry(.44, 1.7, 72, 1), new V.ShaderMaterial({ ...blend, uniforms: uni({}), vertexShader: 'varying vec2 q;void main(){q=position.xy;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}', fragmentShader: `
uniform float T;varying vec2 q;void main(){float r=length(q),a=atan(q.y,q.x),s=.5+.5*sin(a*3.+log(r)*7.+T*7.); // three arms that run inward
float k=clamp((pow(s,2.2)*1.5+.28*(1.-smoothstep(.45,.75,r)))*(1.-smoothstep(1.25,1.7,r)),0.,1.);gl_FragColor=vec4(mix(vec3(.2,1.,.5),vec3(.92,1.,.95),pow(k,4.))*k,k);}` }));
        arms.rotation.x = -Math.PI / 2 + .75;
        for (const k in remnant) { remnant[k].visible = false; scene.add(remnant[k]); }
      }
      const drawRemnants = (s, v) => {
        for (const k in remnant) remnant[k].visible = false;
        const p = s.player;
        for (const r of s.remnants || []) {
          const g = remnant[r.key], color = POWERS[r.key].color, t = r.state === 'waiting' ? 0 : r.t / (r.state === 'taken' ? .3 : REMNANT.COLLAPSE_SEC); if (t >= 1) continue;
          const grow = r.state === 'waiting' ? soft01(r.t / .35) : 1, k = r.state === 'taken' ? t * t : 0, x = r.x + (v.x - r.x) * k, y = r.y + (v.y - r.y) * k;
          g.visible = true; g.position.set(x, (42 + Math.sin(s.timeElapsed * 2) * 3) * (1 - k * 1.2), y); g.scale.setScalar(Math.max(.01, REMNANT.LOOKS * grow * (1 - t * t) * (r.state === 'gone' ? .6 : r.state === 'taken' ? 1 : .6 + .4 * Math.min(1, r.left / (r.stays * .6)))));
          g.rotation.set(0, r.key === 'time' ? s.timeElapsed * .8 : orbit.turn, r.state === 'gone' ? t * 2 : Math.sin(s.timeElapsed * 1.3) * .12); // (rings and arms always lean toward the camera)
          if (r.state === 'waiting') { mark(r.x, r.y, REMNANT.LOOKS * 1.4, color, .3 * grow, 7, 0, .5); mark(r.x, r.y, REMNANT.LOOKS * 1.4, color, grow, 7, 0, -Math.max(.01, r.left / r.stays)); mark(r.x, r.y, REMNANT.LOOKS * (1.4 + 1.4 * (s.timeElapsed * .6 % 1)), color, .5 * grow * (1 - s.timeElapsed * .6 % 1), 4); }
        }
        const time = lookOf(s, 'time'), wide = lookOf(s, 'horizon'), rush = lookOf(s, 'surge');
        if (time.k > 0) { mark(p.x, p.y, REMNANT.FREEZE_REACH * .97, '#8fe0ff', .75 * time.k, 5, .24 * time.k); if (s.power && lasts('time') - s.power.left < .6) mark(p.x, p.y, REMNANT.FREEZE_REACH * soft01((lasts('time') - s.power.left) / .6), '#ffffff', .9, 12); } // as far as time stands still, and the front that brought it
        if (p.dilates > 0) for (const o of s.objects) if (o.state === 'idle' && !o.isBile && !o.isBossAnchor && frozenAt(p, o.x, o.y) < .5) { mark(o.x, o.y, o.radius + 6, '#c9f3ff', p.dilates * (o.alive ? 1 : .5), o.alive ? 4 : 2.4, o.alive ? .34 * p.dilates : 0); } // held by it: what was alive sits in ice
        if (rush.k > 0) for (let i = 0; i < 4; i++) { const u = (s.timeElapsed * 1.3 + i / 4) % 1; mark(p.x, p.y, p.radius + (REMNANT.SURGE_REACH - p.radius) * (1 - u * u), '#6dffa6', rush.k * Math.min(1, u * 4) * .8, 4 + 5 * u); } // rings that close in
        if (p.over) for (const o of s.objects) if (o.state === 'idle' && o.tier > p.tier && eatable(p, o)) { const u = (s.timeElapsed * .9 + o.id * .37) % 1; mark(o.x, o.y, o.radius * (1.1 + .5 * u), '#ffb02e', 1 - u, 4); } // all that has just become food
        disk.scale.setScalar(1 + (.5 + .05 * Math.sin(s.timeElapsed * 5)) * wide.k + .35 * rush.k); disk.material.uniforms.gold.value = wide.k; // a wider rim, and gold. It only looks wider: the hole's reach is what it was
        for (const [key, look] of [['time', time], ['horizon', wide]]) if (look.k > 0) { mark(p.x, p.y, p.radius * 1.9, POWERS[key].color, .22 * look.k, 9); if (look.ring > .002) mark(p.x, p.y, p.radius * 1.9, POWERS[key].color, look.k, 9, 0, -look.ring); } // how much of it is left
        const w = s.waves ? s.timeElapsed - s.waves.at : 9; U.wavesT.value = w < REMNANT.WAVES_SEC ? w : 9;
        if (s.waves) { U.waves.value.set(s.waves.x, s.waves.y); U.waveA.value.set(s.waves.color); }
        if (rush.k > 0) U.hr.value *= 1 + .7 * rush.k; // space itself sags further while it falls in
      };
