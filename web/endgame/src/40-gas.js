// JOB C: the torn star. Every gas particle is one strand of wool. A torn star's strands lie along the stream they belong to: the stream's middle line is
// worked out afresh for each picture, so when it stretches the strands stretch with it and stay joined up. Strands cover each other a little as well as shine,
// so a crowd of them ends at its own colour and never at flat white.
EG.part('gas', {
  init(S) {
    const V = EG.V, G = S.gas, N = G.N, B = this.B = 96, R = this.R = 24, cap = this.cap = N + 6000;
    this.row = new Int8Array(N).fill(-1); this.pos = new Float32Array(N); this.next = 0; this.rows = Array.from({ length: R }, () => ({ on: false, lo: 0, hi: 0 }));
    this.sum = new Float32Array(B * R * 4); this.line = new Float32Array(B * R * 4); // middle of the stream: x, y, z, distance to the next point
    this.lineTex = new V.DataTexture(this.line, B, R, V.RGBAFormat, V.FloatType); this.lineTex.magFilter = this.lineTex.minFilter = V.NearestFilter;
    const tex = EG.tex['gas-puffs']; tex.anisotropy = 1; tex.minFilter = V.LinearMipmapNearestFilter; tex.needsUpdate = true; // thousands of wisps read it: keep that cheap
    const g = new V.InstancedBufferGeometry(), q = new V.PlaneGeometry(2, 2, 7, 1); g.index = q.index; g.setAttribute('position', q.attributes.position);
    this.A = ['at', 'how', 'ink4', 'off'].map(k => { const a = new V.InstancedBufferAttribute(new Float32Array(cap * 4), 4); a.setUsage(V.DynamicDrawUsage); g.setAttribute(k, a); return a; });
    const mesh = this.mesh = new V.Mesh(g, new V.ShaderMaterial({ transparent: true, depthWrite: false, side: V.DoubleSide, blending: V.CustomBlending, blendSrc: V.OneFactor, blendDst: V.OneMinusSrcAlphaFactor, blendSrcAlpha: V.OneFactor, blendDstAlpha: V.OneMinusSrcAlphaFactor,
      uniforms: this.U = { puff: { value: EG.tex['gas-puffs'] }, line: { value: this.lineTex }, mu: { value: 1 }, far: { value: 1 }, bend: { value: 0 }, T: { value: 0 } },
      // at: place, kind (1 stream, 2 ring, 3 smoke, 4 spark). how: stream: place along it, row, reach along it, least length; others: heading x, y, z, length. ink4: heat, tint, seed, strength. off: sideways, up, along, width
      vertexShader: `attribute vec4 at,how,ink4,off;uniform sampler2D line;uniform float mu,far,bend;varying vec2 u;varying vec4 m;varying vec4 k;
vec4 L(float i){return texture2D(line,vec2((i+.5)/${B}.,(how.y+.5)/${R}.));}
vec3 C(float t){float i=floor(t);return mix(L(i).xyz,L(min(i+1.,${B - 1}.)).xyz,t-i);}
vec3 way(float t){vec3 d=C(min(t+1.,${B - 1}.))-C(max(t-1.,0.));return d/max(length(d),1e-5);}
vec3 P(float s){if(at.w<1.5){float t=clamp(how.x+s*how.z,0.,${B - 1}.);vec3 w=way(t),w0=way(how.x);return C(t)+vec3(-w.z,0.,w.x)*off.x+vec3(0.,off.y,0.)+w0*(off.z+s*how.w);}
if(at.w<2.5){float a=s*how.w,c=cos(a),n=sin(a);return vec3(at.x*c-at.z*n,at.y,at.z*c+at.x*n);}return at.xyz+how.xyz*s*how.w;}
vec4 see(vec3 p){vec4 c=viewMatrix*vec4(p,1.);if(bend>0.){ // light from behind the hole reaches the eye by a detour round it
vec2 b=c.xy*far/(-c.z)/mu;float z=(-c.z-far)/mu,l=max(length(b),1e-3),e=bend*(min(z,9.)+sqrt(min(z,9.)*min(z,9.)+l*l)),o=(l+sqrt(l*l+4.*e))*.5;e=smoothstep(14.,6.,o);o=mix(l,o,e);c.xy*=o/l;}return c;}
void main(){m=ink4;float s=position.x;vec4 c=see(P(s)),d=see(P(s+(s>0.?-.12:.12)));vec2 w=(c.xy-d.xy)*(s>0.?1.:-1.);w/=max(length(w),1e-6);
c.xy+=vec2(-w.y,w.x)*position.y*off.w;u=vec2(s,position.y);k=vec4(at.w,(-c.z-far)/mu,c.xy*far/(-c.z)/mu);gl_Position=projectionMatrix*c;}`,
      fragmentShader: EG.GLSL + `uniform sampler2D puff;uniform float bend;varying vec2 u;varying vec4 m;varying vec4 k;
void main(){float hide=bend>0.?mix(1.,smoothstep(2.6*bend,2.6*bend+.12,length(k.zw)),smoothstep(-.2,.5,k.y)):1.;if(hide<.01)discard;
float e=1.-u.x*u.x,h=m.x,a;vec2 c=(u*.5+.5)*.8+.1;float i=floor(m.z*3.999),p=0.,thread=k.x<2.5?step(.28,fract(m.z*7.31)):0.;c=(c+vec2(mod(i,2.),floor(i/2.)))*.5;if(k.x<3.5&&thread<.5)p=texture2D(puff,c).r;
if(k.x>3.5)a=e*e*exp(-u.y*u.y*5.);
else if(k.x>2.5){a=p*p*1.5*smoothstep(1.,.5,length(u));}
else{a=p*1.3;if(thread>.5){float f=vn(vec2(u.x*2.6+m.z*91.,u.y*3.2+m.z*37.)+u.yx*.7),t=u.y*2.2+(f-.5)*2.6;a=exp(-t*t*3.);}a*=e*(1.-u.y*u.y);h+=a*.10;}if(a<.012)discard;
vec3 own=m.y<.5?vec3(1.,.50,.09):m.y<1.5?vec3(1.,.15,.07):m.y<2.5?vec3(.16,.40,1.):m.y<3.5?vec3(.10,.80,.58):vec3(.85,.42,.26);
vec3 gold=mix(vec3(1.,.66,.22),own,m.y<.5?.0:m.y>1.5&&m.y<3.5?.8:.45),white=mix(vec3(1.,.93,.76),own,m.y<.5?0.:m.y>1.5&&m.y<3.5?.45:.15);
vec3 col=mix(mix(own*.5,gold,smoothstep(.36,.66,h)),white*2.,smoothstep(.68,1.08,h));
float s=abs(m.w)*a*hide;if(m.w<0.){col*=.06;}else{float f=fract(m.z*17.3);col=mix(col,vec3(max(col.r,col.b))*(m.y>1.5&&m.y<2.5?vec3(.72,.86,1.):m.y>2.5&&m.y<3.5?vec3(.66,1.,.86):vec3(1.,.86,.60))*mix(vec3(1.),own+.35,.35),k.x<2.5?f*f*f*.8:0.);col*=.28+2.6*f*f*f;}
float cover=k.x>3.5?.1:k.x>2.5?.45:.62;gl_FragColor=vec4(col*s,min(s*cover,1.));}` }));
    mesh.frustumCulled = false; mesh.renderOrder = 6; mesh.layers.set(1); EG.scene.add(mesh); // layer 1: drawn after the hole has bent the picture, see 30-hole.js
    EG.on('tear', ({ b }) => this.lay(S, b)); this.order = new Uint32Array(N); this.keys = new Float32Array(N);
  },
  // A new stream. How tightly each bit of gas is bound never changes as it falls, so sorting by that once gives its place along the stream for good
  lay(S) {
    const G = S.gas, m = S.mu, row = this.next; this.next = (row + 1) % this.R; let n = 0;
    for (let i = 0; i < G.N; i++) { if (this.row[i] === row) this.row[i] = -1; if (G.kind[i] !== 1 || G.age[i] !== 0) continue; const r = Math.hypot(G.x[i], G.z[i]) / m; this.keys[i] = (G.vx[i] * G.vx[i] + G.vz[i] * G.vz[i]) / 2 - 1 / (r - 1); this.order[n++] = i; }
    const o = this.order.subarray(0, n), K = this.keys; o.sort((a, b) => K[a] - K[b]); for (let j = 0; j < n; j++) { this.row[o[j]] = row; this.pos[o[j]] = j / Math.max(1, n - 1) * (this.B - 1); } this.rows[row].on = true; this.rows[row].count = n;
  },
  // The middle line of every stream, smoothed, with gaps filled in
  trace(S) {
    const G = S.gas, B = this.B, Q = this.sum, L = this.line; Q.fill(0);
    for (let i = 0; i < G.N; i++) { if (G.kind[i] !== 1 || this.row[i] < 0) continue; const j = (this.row[i] * B + Math.round(this.pos[i])) * 4; Q[j] += G.x[i]; Q[j + 1] += G.y[i]; Q[j + 2] += G.z[i]; Q[j + 3]++; }
    for (let r = 0; r < this.R; r++) {
      const W = this.rows[r]; if (!W.on) continue; let lo = -1, hi = -1, o = r * B * 4;
      for (let b = 0; b < B; b++) { const j = o + b * 4, n = Q[j + 3]; if (n < 1) continue; const x = Q[j] / n, y = Q[j + 1] / n, z = Q[j + 2] / n;
        if (lo < 0) lo = b; else for (let c = hi + 1; c < b; c++) { const t = (c - hi) / (b - hi), h = o + hi * 4, k = o + c * 4; Q[k] = Q[h] + (x - Q[h]) * t; Q[k + 1] = Q[h + 1] + (y - Q[h + 1]) * t; Q[k + 2] = Q[h + 2] + (z - Q[h + 2]) * t; }
        Q[j] = x; Q[j + 1] = y; Q[j + 2] = z; hi = b; }
      if (lo < 0) { W.on = false; continue; } W.lo = lo; W.hi = hi;
      for (let b = 0; b < B; b++) { const c = Math.max(lo, Math.min(hi, b)), k = o + c * 4, a = o + Math.max(lo, c - 1) * 4, d = o + Math.min(hi, c + 1) * 4, j = o + b * 4; for (let e = 0; e < 3; e++) L[j + e] = Q[k + e] * .5 + (Q[a + e] + Q[d + e]) * .25; L[j + 3] = Math.hypot(Q[d] - Q[a], Q[d + 2] - Q[a + 2]) / Math.max(1, (d - a) / 4); }
    }
    this.lineTex.needsUpdate = true;
  },
  draw(S) {
    const G = S.gas, m = S.mu, B = this.B, L = this.line, clamp = EG.clamp, [at, how, ink, off] = this.A.map(a => a.array); let n = 0; const U = this.U; U.mu.value = m; U.T.value = S.time; U.far.value = EG.cam.position.length(); U.bend.value = EG.lens || 0;
    this.trace(S);
    const crowd = 1 / (1 + G.live / 9000); // many streams at once: each strand a little fainter
    for (let i = 0; i < G.N && n < this.cap - 4; i++) {
      const kind = G.kind[i]; if (!kind) continue; const j = n * 4, x = G.x[i], y = G.y[i], z = G.z[i], s = G.seed[i], age = G.age[i], r = Math.hypot(x, z) / m, s2 = s * 13.7 % 1; at[j] = x; at[j + 1] = y; at[j + 2] = z; at[j + 3] = kind; ink[j] = G.heat[i]; ink[j + 1] = G.tint[i]; ink[j + 2] = s; n++;
      if (kind === 1 && this.row[i] >= 0) {
        const t = this.pos[i], row = this.row[i], W = this.rows[row], f = Math.floor(t), a = (row * B + f) * 4, c = (row * B + Math.min(B - 1, f + 1)) * 4, h = t - f, p0 = (row * B + Math.max(0, f - 1)) * 4, p1 = (row * B + Math.min(B - 1, f + 2)) * 4;
        let tx = L[p1] - L[p0], tz = L[p1 + 2] - L[p0 + 2]; const l = Math.hypot(tx, tz) || 1; tx /= l; tz /= l; const dx = x - L[a] - (L[c] - L[a]) * h, dz = z - L[a + 2] - (L[c + 2] - L[a + 2]) * h, gap = Math.max(1e-4, L[a + 3]), side = dz * tx - dx * tz, along = dx * tx + dz * tz, lost = Math.abs(side) > m * 1.1 || Math.abs(along) > m * 1.4;
        if (lost) { at[j + 3] = 2; how[j + 3] = .35 / r; off[j + 3] = m * .16; ink[j + 3] = .22 * crowd; continue; } // strayed from its stream: a short tuft of its own
        const want = m * (.34 + .5 * s2) + gap * 2.2, reach = Math.min(9, want / gap), room = Math.min(reach, Math.max(.6, Math.min(t - W.lo, W.hi - t) + 1.5)); // strands reach well past their neighbours, wherever those are
        how[j] = t; how[j + 1] = row; how[j + 2] = room; how[j + 3] = Math.max(0, want - reach * gap); off[j] = side; off[j + 1] = y - L[a + 1]; off[j + 2] = along * .8;
        const thin = clamp(gap / m * 5), core = clamp(1 - Math.abs(side) / (m * .5)), lump = .5 + .5 * Math.sin(t * .55 + side / m * 7 + row) * Math.sin(t * .21 + row * 2.1);
        off[j + 3] = m * (.07 + .22 * s2 * s2 * s2 + .08 * thin * s); const young = clamp(1.3 - age); ink[j] += .16 * core * clamp(1 - age / 4) - .06 - young * (.24 - .50 * core * lump * lump * s2);
        const dark = s < .22 + .08 * young && s2 < .8; ink[j + 3] = (dark ? -.75 : (.10 + .34 * lump * lump)) * mix3(1.25, .9, thin) * clamp(1.6 - r / 34) * clamp(2.3 - gap / m * 1.3) * Math.min(1, .35 + age * 2) * crowd * 1.2;
      } else if (kind === 3) {
        const life = clamp(1 - age / 5.2), v = Math.hypot(G.vx[i], G.vy[i], G.vz[i]) || 1, ux = G.vx[i] / v, uy = G.vy[i] / v, uz = G.vz[i] / v, big = m * (.7 + .9 * s2 + age * .55); how[j] = ux; how[j + 1] = uy; how[j + 2] = uz; how[j + 3] = big * (1.2 + s); off[j + 3] = big * .68; ink[j] = .22 + .80 * life * life * life - .25 * s2; ink[j + 3] = (s2 > .82 ? -.4 : .36) * life * life * Math.min(1, age * 5) * crowd;
        for (let q = 1; q < 4 && n < this.cap; q++, n++) { const e = n * 4, h1 = (s * 57.3 * q) % 1, h2 = (s * 131.7 * q) % 1, h3 = (s * 211.1 * q) % 1, w = m * (.3 + age * .8); // fine sparks among the smoke, thrown a little further
          at[e] = x + ux * w * h1 * 1.6 + (h2 - .5) * w; at[e + 1] = y + (h3 - .5) * w; at[e + 2] = z + uz * w * h1 * 1.6 + (h1 - .5) * w; at[e + 3] = 4; how[e] = ux; how[e + 1] = uy; how[e + 2] = uz; how[e + 3] = m * (.05 + .16 * h2 + v * .3); off[e + 3] = m * (.014 + .016 * h3); ink[e] = .55 + .5 * life; ink[e + 1] = G.tint[i]; ink[e + 2] = h1; ink[e + 3] = 1.5 * life * Math.min(1, age * 6) * (.3 + h2); }
      } else if (kind === 2) { // the ring: short thick tufts at first, long smooth arcs later
        const old = clamp(age / 7); how[j + 3] = Math.min(1.3, (.35 + 1.5 * old * (.4 + s2)) / r); off[j + 3] = m * (.10 + .26 * s2 * s2 + .10 * (1 - old)) * Math.min(1.2, r * .3); ink[j] = G.heat[i] - .12 + .16 * s2; ink[j + 3] = (s < .18 ? -.6 : .16 + .30 * s2) * (1.1 - .45 * old) * crowd * Math.min(1, .4 + age) * clamp((r - 1.1) * 1.6);
      } else { at[j + 3] = 4; const v = Math.hypot(G.vx[i], G.vz[i]) || 1; how[j] = G.vx[i] / v; how[j + 1] = 0; how[j + 2] = G.vz[i] / v; how[j + 3] = m * .8; off[j + 3] = m * .12; ink[j + 3] = .25 * crowd; }
    }
    this.mesh.geometry.instanceCount = n; for (const a of this.A) { a.updateRange.offset = 0; a.updateRange.count = n * 4; a.needsUpdate = true; } this.mesh.visible = n > 0;
    function mix3(a, b, t) { return a + (b - a) * t; }
  }
});
