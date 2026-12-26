      // The two remnants: a pale blue hourglass, and a black ball in a tilted, ragged burning ring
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
        const ring = part(hot, new V.RingGeometry(.86, 1.75, 72, 1), new V.ShaderMaterial({ ...blend, uniforms: uni({}), vertexShader: 'varying vec2 q;void main(){q=position.xy;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}', fragmentShader: FIRE + `
uniform float T;varying vec2 q;void main(){float r=length(q),a=atan(q.y,q.x)+T*1.1-r*1.6,s=n2(vec2(cos(a),sin(a))*5.),edge=1.2+.5*s,al=smoothstep(.86,.92,r)*(1.-smoothstep(edge-.12,edge,r));gl_FragColor=vec4(heat(clamp(1.75-r+.35*s,0.,1.))*al,al);}` }));
        ring.rotation.x = -Math.PI / 2 + .5;
        for (const k in remnant) { remnant[k].visible = false; scene.add(remnant[k]); }
      }
      const drawRemnants = (s, v) => {
        for (const k in remnant) remnant[k].visible = false;
        const p = s.player;
        for (const r of s.pair || []) {
          const g = remnant[r.key], color = POWERS[r.key].color, end = r.state === 'taken' ? .42 : REMNANT.COLLAPSE_SEC, t = r.state === 'waiting' ? 0 : r.t / end; if (t >= 1) continue;
          const grow = r.state === 'waiting' ? soft01(r.t / .35) : 1, k = r.state === 'taken' ? t * t : 0, x = r.x + (v.x - r.x) * k, y = r.y + (v.y - r.y) * k;
          g.visible = true; g.position.set(x, (36 + Math.sin(s.timeElapsed * 2) * 3) * (1 - k * 1.2), y); g.scale.setScalar(Math.max(.01, REMNANT.LOOKS * grow * (1 - t * t)));
          g.rotation.set(0, s.timeElapsed * .8, r.state === 'collapsing' ? t * 2 : Math.sin(s.timeElapsed * 1.3) * .12);
          if (r.state === 'waiting') { mark(r.x, r.y, REMNANT.LOOKS * 1.4, color, .95 * grow, 5, 0, .5); mark(r.x, r.y, REMNANT.LOOKS * (1.4 + 1.4 * (s.timeElapsed * .6 % 1)), color, .5 * grow * (1 - s.timeElapsed * .6 % 1), 4); }
        }
        if (p.dilates > 0) mark(p.x, p.y, p.radius * REMNANT.SLOW_REACH_RADII * .97, '#7fdcff', .5 * p.dilates, 3, .05 * p.dilates); // as far as time is slow
        if (p.dilates > 0) for (const o of s.objects) if (o.alive && o.state === 'idle' && !o.guard && slowAt(p, o.x, o.y, 1) < .75) mark(o.x, o.y, o.radius + 5, '#7fdcff', p.dilates, 3.4); // held by it
        if (s.power) mark(p.x, p.y, p.radius * 1.85, POWERS[s.power.key].color, 1, 9, 0, -Math.max(.001, s.power.left / REMNANT.SECONDS)); // how much of it is left
      };
