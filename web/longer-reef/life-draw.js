      // The longer reef's own marks on the floor, the lids of the pods, and the dome over the garden
      Object.assign(PICK, { shell: [['clamLow', 1]], clam: [['clam', 1]], pearl: [['pearl', .95]], mole: [['mole', 1.15, 0]], link: [['link', 1.12, 0]], linkHead: [['linkHead', 1.12, 0]], wall: [['gate', 1]], treat: [['coral1', 1.25], ['coral2', 1.25], ['coral3', 1.25], ['barnacle', 1.1], ['crinoid', 1.1]], lamp: [['lamp', .95]] });
      const dome = add(new V.SphereGeometry(1, 56, 20, 0, Math.PI * 2, 0, Math.PI / 2), new V.ShaderMaterial({ ...blend, uniforms: uni({ k: { value: 1 } }), vertexShader: 'varying vec3 n,q;void main(){q=position;n=normalize(mat3(modelMatrix)*normal);gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}', fragmentShader: `
uniform vec3 eye;uniform float T,k;varying vec3 n,q;void main(){float v=abs(dot(normalize(n),eye)),rim=pow(1.-v,2.2),a=atan(q.z,q.x),vein=pow(.5+.5*sin(a*9.+sin(q.y*7.+T*.6)*1.4),14.)*.35,base=1.-smoothstep(.0,.16,q.y);
float al=clamp((.10+.62*rim+vein+.25*base)*k,0.,.85);gl_FragColor=vec4(mix(vec3(1.,.62,.74),vec3(1.,.86,.55),rim)*al,al*.8);}` }), 4.6); dome.visible = false;
      const drawLife = (s, v) => {
        dome.visible = false; if (!s.garden) return;
        const p = s.player, G = s.garden, burst = G.open ? (s.timeElapsed - G.at) / .7 : 0;
        if (burst < 1 && shows(G.x, G.y, 0, G.r * 1.6)) { dome.visible = true; const k = G.r * (.93 + .5 * burst); dome.position.set(G.x, 0, G.y); dome.scale.set(k, k * .72, k); dome.material.uniforms.k.value = 1 - burst; }
        mark(G.x, G.y, G.r * .95, p.tier >= 4 ? '#ffd166' : '#ff9eb5', .5, 4, G.open ? .1 : .2);
        for (const q of s.pods) {
          const { shell: o, pearl } = q; if (o.state !== 'idle') continue;
          const yaw = -Math.PI / 4 + (o.id % 5 - 2) * .12; o.phase = yaw; const c = Math.cos(yaw), d = -Math.sin(yaw), r = o.radius, e = soft01(q.open), lean = Math.sin(o.wobblePhase) * o.wobbleAmp * .07;
          put('clamTop', o.x - c * r, o.y - d * r, r * .42, yaw, r, eatable(p, o) ? 1 : pearl.state === 'idle' ? .45 : 0, -c, -d, Math.max(.01, e * 1.05 + (e < .1 ? Math.abs(lean) : 0)));
          if (pearl.state === 'idle' && p.tier < 4) { if (pearl.shut) mark(o.x, o.y, r * 1.3, '#ffe9b0', .75, 4, 0, -Math.max(.01, q.wait)); else mark(o.x, o.y, r * 1.35, '#ffe082', .95, 5); } // closed: a ring that fills until it opens
        }
        for (const o of s.moles) {
          if (o.state !== 'idle' || !o.to) continue;
          const n = o.mode === 'dive' ? 0 : o.mode === 'under' ? Math.min(1, o.t / REEF.MOLE_UNDER) : 1, beat = (s.timeElapsed * 1.6) % 1;
          mark(o.to.x, o.to.y, 44, '#ff7a1f', .5, 4, .3 + .4 * n); mark(o.to.x, o.to.y, 44, '#ffe0a0', 1, 6, 0, -Math.max(.02, n)); mark(o.to.x, o.to.y, 44 * (1 + .7 * (1 - beat)), '#ffd08a', beat * .8, 3); // here it comes up
          if (o.mode === 'under') for (let i = 0; i < 4; i++) { const k = Math.max(0, soft01((o.t - i * .1) / REEF.MOLE_UNDER)); mark(o.from.x + (o.to.x - o.from.x) * k, o.from.y + (o.to.y - o.from.y) * k, 15 - i * 2.4, '#ffb27d', .9, 3, .75 - i * .15); } // the furrow it digs
        }
        const L = s.chain.links, tail = L[L.length - 1]; if (tail && tail.state === 'idle' && eatable(p, tail)) { const u = (s.timeElapsed * 1.1) % 1; mark(tail.x, tail.y, tail.radius * (1.15 + .7 * u), '#ffb02e', 1 - u, 4.5); }
      };
