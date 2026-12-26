// JOB G: the rival galaxy, the merger and the quasar.
// The rival comes in twice: the first time it swings by and loses its arms, the second time it is caught. Its loose stars, and ours, are really pulled about by both
// holes, so the long tails draw themselves. Timeline after it is caught: 4.6 s circling, half a second of nothing, a ripple, 12 s of quasar, then the view drifts back.
EG.part('finale', {
  N: 5200, MASS: .42, SPIRAL: 4.6,
  init(S) {
    const V = EG.V, soft = { transparent: true, depthWrite: false, blending: V.AdditiveBlending, side: V.DoubleSide }, glsl = EG.GLSL; this.t = -1; this.met = -1; this.hush = 0; this.seen = 0; this.lost = 0; this.passes = 0; S.wave = { r: 0, power: 0, wide: 2 }; S.flare = 0; S.dim = 1;
    const add = (geo, mat, order, layer) => { const m = new V.Mesh(geo, mat); m.renderOrder = order; m.frustumCulled = false; m.visible = false; if (layer) m.layers.set(1); EG.scene.add(m); return m; };
    // the rival's disc: its picture, turning, drawn out toward us and away from us as it comes near
    this.disc = add(new V.RingGeometry(.05, 1, 72, 20).rotateX(-Math.PI / 2), new V.ShaderMaterial({ ...soft, uniforms: this.D = { map: { value: EG.tex['galaxy-rival'] }, T: { value: 0 }, on: { value: 0 }, pull: { value: 0 }, to: { value: new V.Vector2(1, 0) } },
      vertexShader: 'uniform float pull;uniform vec2 to;varying vec2 p;void main(){p=position.xz;float r=length(p),a=dot(p,to);vec2 o=to*a*r*pull*1.5+vec2(-to.y,to.x)*a*r*r*pull*1.1;gl_Position=projectionMatrix*modelViewMatrix*vec4(position.x+o.x,0.,position.z+o.y,1.);}',
      fragmentShader: 'uniform sampler2D map;uniform float T,on;varying vec2 p;void main(){float r=length(p),a=T*.10,c=cos(a),s=sin(a);vec3 k=texture2D(map,mat2(c,-s,s,c)*p*.5+.5).rgb;k=k*k*2.4+k*.35;gl_FragColor=vec4(k*vec3(.75,1.12,1.)*on*smoothstep(1.,.7,r),1.);}' }), 5);
    // its black hole: dark, with a thin ring of light and a wisp of disc
    this.eye = add(new V.PlaneGeometry(2, 2), new V.ShaderMaterial({ transparent: true, depthWrite: false, depthTest: false, blending: V.CustomBlending, blendSrc: V.OneFactor, blendDst: V.OneMinusSrcAlphaFactor, blendSrcAlpha: V.ZeroFactor, blendDstAlpha: V.OneMinusSrcAlphaFactor, uniforms: this.E = { T: { value: 0 }, on: { value: 0 }, hot: { value: 0 } },
      vertexShader: 'varying vec2 u;void main(){u=position.xy*4.;vec4 c=modelViewMatrix*vec4(0.,0.,0.,1.);c.xy+=position.xy*4.*length(modelMatrix[0].xyz);gl_Position=projectionMatrix*c;}',
      fragmentShader: glsl + `uniform float T,on,hot;varying vec2 u;void main(){float d=length(u),dark=smoothstep(1.03,.97,d),up=u.y*(u.y>0.?1.9:2.8),q=length(vec2(u.x,up)),ring=exp(-pow((d-1.06)/.045,2.));
float s=.4+.9*vn(vec2(atan(up,u.x)*3.+T*3.,q*7.)),disc=smoothstep(1.,1.35,q)*exp(-(q-1.3)*1.7)*s*(1.-u.x*.18),front=step(u.y,0.)*disc*smoothstep(1.3,1.6,q),arch=smoothstep(1.,1.12,d)*exp(-(d-1.1)*3.2)*s;
vec3 c=mix(vec3(.35,1.,.72),vec3(1.,.95,.8),clamp(1.6-q*.55,0.,1.));gl_FragColor=vec4((c*((disc+arch)*(1.-dark)+front)*(.8+1.6*hot)+vec3(1.,.93,.8)*ring*(1.2+2.*hot))*on*smoothstep(4.,2.6,d),dark*on*(1.-min(front,1.)));}` }), 9, 1);
    // loose stars and cloud of both galaxies, moved in step()
    const n = this.N, rnd = this.rnd = EG.rng(S.seed + 90), g = new V.BufferGeometry(); this.P = new Float32Array(n * 3); this.Q = new Float32Array(n * 3); this.way = new Float32Array(n * 3); const ink = new Float32Array(n * 4), pal = [[.12, .75, .55], [.30, .95, .75], [.95, .85, .55], [.16, .34, 1], [.36, .55, 1], [.62, .30, .95]];
    for (let i = 0; i < n; i++) { const c = pal[(i < n / 2 ? 0 : 3) + Math.floor(rnd() ** 1.4 * 3)], big = rnd() < .42; ink.set([c[0], c[1], c[2], big ? -(.9 + 1.5 * rnd()) : .5 + 1.2 * rnd() ** 4], i * 4); }
    this.at = new V.BufferAttribute(this.P, 3); this.go = new V.BufferAttribute(this.way, 3); this.at.usage = this.go.usage = V.DynamicDrawUsage; g.setAttribute('position', this.at); g.setAttribute('way', this.go); g.setAttribute('ink', new V.BufferAttribute(ink, 4));
    this.dust = new V.Points(g, new V.ShaderMaterial({ ...soft, uniforms: this.W = { puff: { value: EG.tex['gas-puffs'] }, on: { value: new V.Vector2() }, px: { value: 1 } },
      vertexShader: `attribute vec3 way;attribute vec4 ink;uniform vec2 on;uniform float px;varying vec4 k;varying vec3 d;void main(){vec4 c=modelViewMatrix*vec4(position,1.);vec2 w=(modelViewMatrix*vec4(way,0.)).xy;d=vec3(length(w)>1e-5?normalize(w):vec2(1.,0.),fract(ink.w*77.7));float e=gl_VertexID<${n / 2}?on.x:on.y,r=length(position);
k=vec4(ink.rgb*e*smoothstep(1.7,3.5,r),ink.w);gl_Position=projectionMatrix*c;gl_PointSize=ink.w<0.?min(-ink.w*2.*px*length(modelMatrix[0].xyz)/-c.z,260.):ink.w*1.6;if(e<.004||r<1.7)gl_Position=vec4(9.,9.,9.,1.);}`,
      fragmentShader: `uniform sampler2D puff;varying vec4 k;varying vec3 d;void main(){vec2 p=gl_PointCoord*2.-1.;p.y=-p.y;if(k.w>0.){gl_FragColor=vec4(k.rgb*1.1+k.rgb.g*.4,1.);return;}
p=vec2(dot(p,d.xy),dot(p,vec2(-d.y,d.x))*2.5);if(dot(p,p)>1.)discard;float i=floor(d.z*3.99);float a=texture2D(puff,((p*.42+.5)+vec2(mod(i,2.),floor(i/2.)))*.5).r;gl_FragColor=vec4(k.rgb*a*a*.27*(1.-dot(p,p)),1.);}` }));
    this.dust.frustumCulled = false; this.dust.renderOrder = 5; this.dust.visible = false; EG.scene.add(this.dust);
    // the jets: a bundle of threads that fans out slowly, with bright knots racing along it
    this.jets = add(new V.PlaneGeometry(2, 2, 1, 40), new V.ShaderMaterial({ ...soft, premultipliedAlpha: true, depthTest: false, uniforms: this.U = { T: { value: 0 }, on: { value: 0 }, tip: { value: 0 }, far: { value: 1 }, mu: { value: 1 } },
      vertexShader: 'uniform float far,mu;varying vec2 u;varying vec2 s;void main(){float y=position.y*70.,w=1.1+abs(y)*.10;u=vec2(position.x*w,y);vec4 c=viewMatrix*vec4(0.,y*mu,0.,1.);vec2 a=normalize((viewMatrix*vec4(0.,1.,0.,0.)).xy);c.xy+=vec2(a.y,-a.x)*u.x*mu;s=c.xy/-c.z*far/mu;gl_Position=projectionMatrix*c;}',
      fragmentShader: glsl + `uniform float T,on,tip;varying vec2 u;varying vec2 s;void main(){float y=abs(u.y),sg=sign(u.y),w=.075+y*.016,l=0.,x=u.x;
for(int i=0;i<5;i++){float f=float(i),o=(vn(vec2(y*.22-T*1.3+f*9.7,f*3.1+sg))-.5)*(.12+y*.13)*(.5+f*.35);l+=exp(-pow((x-o)/(w*(.30+.12*f)),2.))*(1.-f*.14);}
float core=exp(-pow(x/(w*1.1),2.)),kn=pow(vn(vec2(y*.42-T*4.6,sg*5.)),4.)*4.5+pow(vn(vec2(y*1.3-T*9.,sg*9.)),5.)*2.5,halo=exp(-abs(x)/(w*3.2))*.16;
float end=smoothstep(tip,tip-6.,y)*exp(-y*.028)*smoothstep(1.80,2.25,length(s));gl_FragColor=vec4((vec3(.16,.36,1.)*(l*.75+halo)+vec3(.62,.80,1.)*(core*(.75+kn)+l*l*.25))*on*end*1.5*pow(max(0.,1.-pow(x/(1.1+y*.10),2.)),2.),0.);}` }), 7, 1);
    // from far away: one bright star
    this.star = add(new V.PlaneGeometry(2, 2), new V.ShaderMaterial({ ...soft, premultipliedAlpha: true, depthTest: false, uniforms: this.G = { on: { value: 0 }, asp: { value: 1 }, T: { value: 0 } }, vertexShader: 'uniform float asp;varying vec2 u;void main(){u=position.xy;gl_Position=vec4(position.x*.55*min(1.,1./asp)*max(1.,1./asp*.6),position.y*.55*min(1.,asp),0.,1.);}',
      fragmentShader: 'uniform float on,T;varying vec2 u;void main(){float d=length(u),e=smoothstep(1.,.2,d);vec2 q=mat2(.98,-.2,.2,.98)*u;float ray=exp(-abs(q.x)*160.)*exp(-abs(q.y)*5.5)+exp(-abs(q.y)*190.)*exp(-abs(q.x)*9.)*.5;gl_FragColor=vec4((vec3(1.,.93,.84)*(14.*exp(-d*d*1500.)+.05/(d*d*60.+.02))+vec3(.42,.62,1.)*(ray*3.+.05*exp(-d*7.)))*e*on*(1.+.05*sin(T*2.3)),0.);}' }), 10, 1);
    const met = ({ b }) => { if (b.kind === 'rival' && S.phase === 'rival' && this.met < 0) this.meet(S, b); }; EG.on('tear', met); EG.on('gulp', met); // however it comes in, the two holes become one
    EG.on('phase', ({ name }) => { if (name === 'rival') this.arrive(S); }); if (S.phase === 'rival') this.arrive(S);
  },
  size(S, w, h) { this.G.asp.value = w / h; },
  phase(name) { EG.S.phase = name; EG.emit('phase', { name }); },
  rival: S => S.bodies.find(b => b.kind === 'rival' && b.state === 'orbit'),
  arrive() { this.K = EG.KIND.rival; this.K.tear = 3; this.seen = 0; this.laid = false; },
  // where the loose stars start: two spiral arms in each galaxy, going round their own hole
  lay(S, b) {
    const { P, Q, N, rnd, MASS } = this, m = S.mu, bx = b.x / m, bz = b.z / m; this.laid = true; this.tip = .42;
    for (let i = 0; i < N; i++) { const mine = i >= N / 2, d = mine ? 8 + 21 * Math.sqrt(rnd()) : 1.2 + 5.6 * rnd() ** .8, arm = rnd() < .5 ? 0 : Math.PI, a = arm - Math.log(d / 10) * 2.2 + (rnd() + rnd() - 1) * (mine ? .8 : .6), c = Math.cos(a), s = Math.sin(a), v = mine ? Math.sqrt(d) / (d - 1) : Math.sqrt(MASS) * d / Math.pow(d * d + .25, .75), y = (rnd() - .5) * .5, j = i * 3, C = Math.cos(this.tip), D = Math.sin(this.tip);
      if (mine) { P[j] = c * d; P[j + 1] = y; P[j + 2] = s * d; Q[j] = -s * v; Q[j + 1] = 0; Q[j + 2] = c * v; }
      else { P[j] = bx + c * d * C; P[j + 1] = y + c * d * D; P[j + 2] = bz + s * d; Q[j] = b.vx - s * v * C; Q[j + 1] = -s * v * D; Q[j + 2] = b.vz + c * v; } }
  },
  drift(S, dt) { // two pulls on every loose star; in the quasar they lose pace and are dragged in
    const { P, Q, N } = this, h = dt * 12, o = this.other, M = o ? this.MASS : 0, ox = o ? o.x : 0, oz = o ? o.z : 0, sink = this.t > 0 ? EG.soft(.5, 5, this.t) * dt * .8 : 0;
    for (let j = 0; j < N * 3; j += 3) { const x = P[j], y = P[j + 1], z = P[j + 2], r = Math.sqrt(x * x + y * y + z * z); if (r < 1.7) { P[j] = P[j + 1] = P[j + 2] = 0; continue; } if (r > 140) continue;
      const a = h / (r * (r - 1) * (r - 1)); let vx = Q[j] - x * a, vy = Q[j + 1] - y * a, vz = Q[j + 2] - z * a;
      if (M) { const X = x - ox, Z = z - oz, q = X * X + y * y + Z * Z + .25, k = M * h / (q * Math.sqrt(q)); vx -= X * k; vy -= y * k; vz -= Z * k; }
      if (sink) { const l = Math.sqrt(x * x + z * z) + .01, c = Math.sqrt(l) / (l - 1), f = .035 + .5 / l / l; vx += ((-z * c - x * f) / l - vx) * sink; vz += ((x * c - z * f) / l - vz) * sink; vy += (-y * .1 - vy) * sink; } Q[j] = vx; Q[j + 1] = vy; Q[j + 2] = vz; P[j] = x + vx * h; P[j + 1] = y + vy * h; P[j + 2] = z + vz * h; }
  },
  meet(S, b) { this.met = 0; const m = S.mu, x = b.x / m, z = b.z / m; this.from = { r: Math.max(2.4, Math.hypot(x, z)), a: Math.atan2(z, x), way: Math.sign(x * b.vz - z * b.vx) || 1 }; this.turn = this.from.a; this.other = { x, z }; S.held = null; EG.emit('merger', {}); },
  step(S, dt) {
    if (!this.wrapped) { this.wrapped = true; const go = EG.step; EG.step = d => { if (this.hush > 0) { this.hush -= d; if (this.hush <= 0) this.light(S); return; } go(d); }; } // half a second in which nothing at all moves
    if (S.phase === 'rival') {
      this.seen += dt; const b = this.rival(S);
      if (b && this.met < 0) { if (!this.laid) this.lay(S, b); this.other = { x: b.x / S.mu, z: b.z / S.mu };
        if (!this.passes) { // it is too big to swallow at once: the pull lets go by itself before the first pass gets too close
          if (S.held === b && b.near < 3.7) { S.held = null; EG.emit('release', { b }); } if (b.near < 3.5) { const k = 1 + dt * .5; b.vx *= k; b.vz *= k; } 
          const out = b.x * b.vx + b.z * b.vz; if (this.was < 0 && out >= 0 && b.at < 8) { this.passes = 1; b.vx *= .96; b.vz *= .96; EG.emit('pass', { b }); } this.was = out;
        } else { this.lost = Math.min(.8, this.lost + dt * .2); const out = b.x * b.vx + b.z * b.vz; if (b.at > 9 || this.was > 0 && out <= 0) this.K.tear = 7; this.was = out; } // once it is clear of us, the next pass is the last
      }
      if (this.met >= 0) { this.met += dt; const t = Math.min(1, this.met / this.SPIRAL), f = this.from, r = EG.mix(f.r, .5, t * t * .55 + t * .45) * Math.pow(1 - t, .22) ; this.turn += f.way * dt * (2.2 + 15 * t * t * t); this.other = { x: Math.cos(this.turn) * r, z: Math.sin(this.turn) * r }; this.lost = Math.min(1, this.lost + dt * .5); S.heat = Math.max(S.heat, .35 + .4 * t);
        if (t >= 1) { this.other = null; this.met = -2; this.hush = .5; EG.emit('hush', {}); } }
      S.view.dist = EG.mix(27, this.met > 0 ? EG.mix(43, 26, EG.soft(0, this.SPIRAL, this.met)) : 43, EG.soft(0, 4, this.seen));
    } else if (this.t >= 0) {
      this.t += dt; const t = this.t, ease = EG.soft, v = S.view; S.heat = Math.max(S.heat, ease(.2, 4, t)); S.flare = ease(.6, 5, t); S.left = 1 - .98 * ease(3, 13, t);
      S.wave.r = 1 + t * 17; S.wave.wide = 1.2 + t * .9; S.wave.power = t < 3.4 ? .085 * Math.exp(-t * .55) * ease(3.4, 2.4, t) : 0;
      v.dist = t < 12 ? EG.mix(26, 15.5, ease(1.5, 7, t)) : 15.5 * Math.pow(38, ease(12, 21, t)); v.tilt += (.20 - v.tilt) * dt * .7 * ease(1, 3, t); v.zoom += (1 - v.zoom) * dt * .6; v.turn += dt * .02;
      for (const b of S.bodies) if (b.state === 'orbit') { b.size *= Math.exp(-dt * .55); EG.tug(b, dt, .10); if (b.size < .08) b.state = 'gone'; } // the last stars go too
      if (S.phase === 'quasar' && t > 26) this.phase('end');
    }
    if (this.laid && this.t < 24) this.drift(S, dt);
  },
  light(S) { this.t = 0; EG.emit('quasar', {}); this.phase('quasar'); },
  draw(S) {
    const V = EG.V, m = S.mu, o = this.other, on = EG.soft(0, 3, this.seen), T = S.time, t = this.t, cam = EG.cam, d = cam.position.length(), alive = !!o && on > 0;
    if (t >= 0) { const roll = .21 * EG.soft(1.5, 7, t); cam.up.set(Math.cos(S.view.turn) * Math.sin(roll), Math.cos(roll), -Math.sin(S.view.turn) * Math.sin(roll)); cam.lookAt(0, 0, 0); cam.updateMatrixWorld(); } // the last pictures lean a little
    this.disc.visible = alive && this.lost < 1; this.eye.visible = alive;
    if (alive) {
      const l = Math.hypot(o.x, o.z) || 1, D = this.D, far = Math.max(0, 1 - this.lost); this.disc.position.set(o.x * m, 0, o.z * m); this.disc.rotation.set(0, 0, this.tip); this.disc.scale.setScalar(m * EG.mix(5, 11, far)); D.T.value = T; D.on.value = on * far * .95; D.pull.value = EG.soft(13, 3.5, l) * .75; D.to.value.set(-o.x / l, -o.z / l);
      // light from behind our hole comes round it, and so does the picture of the other hole
      const p = this.eye.position.set(o.x * m, 0, o.z * m).applyMatrix4(cam.matrixWorldInverse), z = (-p.z - d) / m, s = d / -p.z / m, b = Math.max(.05, Math.hypot(p.x, p.y) * s), k = (b + Math.sqrt(b * b + 4 * EG.lens * (z + Math.sqrt(z * z + b * b)))) / 2 / b; p.x *= k; p.y *= k; p.applyMatrix4(cam.matrixWorld);
      this.eye.scale.setScalar(m * .85); this.E.T.value = T; this.E.on.value = on; this.E.hot.value = this.met > 0 ? this.met / this.SPIRAL : 0;
    }
    this.dust.visible = this.laid && t < 22; if (this.dust.visible) { this.dust.scale.setScalar(m); const f = t >= 0 ? 1 - EG.soft(13, 20, t) : 1; this.W.on.value.set(on * (.10 + .75 * EG.soft(0, .5, this.lost)) * f, on * (t >= 0 ? .8 + .9 * EG.soft(2, 7, t) : .55) * f); this.W.px.value = S.h * EG.ren.getPixelRatio() / 2 / Math.tan(cam.fov * Math.PI / 360);
      this.way.set(this.Q); this.at.needsUpdate = this.go.needsUpdate = true; }
    this.jets.visible = t > 1.2; const U = this.U; U.T.value = T; U.on.value = EG.soft(1.2, 2.6, t) * (1 - .93 * EG.soft(15, 20.5, t)); U.tip.value = Math.max(0, t - 1.2) * 26; U.far.value = d; U.mu.value = m;
    this.star.visible = t > 13; this.G.on.value = EG.soft(14, 20.5, t); this.G.T.value = T;
  }
});
