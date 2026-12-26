// JOB C: the torn star. STARTER VERSION: every gas particle is one wisp, drawn out along the way it flies.
EG.part('gas', {
  init(S) {
    const V = EG.V, G = S.gas, g = new V.InstancedBufferGeometry(), q = new V.PlaneGeometry(1, 1); g.index = q.index; g.setAttribute('position', q.attributes.position); g.setAttribute('uv', q.attributes.uv);
    const A = this.A = {}; for (const [k, n] of [['at', 3], ['way', 3], ['mix4', 4]]) { A[k] = new V.InstancedBufferAttribute(new Float32Array(G.N * n), n); A[k].setUsage(V.DynamicDrawUsage); g.setAttribute(k, A[k]); }
    const mesh = this.mesh = new V.Mesh(g, new V.ShaderMaterial({ transparent: true, depthWrite: false, blending: V.AdditiveBlending, uniforms: this.U = { puff: { value: EG.tex['gas-puffs'] }, mu: { value: 1 } },
      // mix4: heat, tint, seed, fade
      vertexShader: `attribute vec3 at,way;attribute vec4 mix4;uniform float mu;varying vec2 u;varying vec4 m;void main(){m=mix4;vec4 c=viewMatrix*vec4(at,1.);vec3 w=(viewMatrix*vec4(way,0.)).xyz;float l=length(w.xy);vec2 d=l>.0001?w.xy/l:vec2(1.,0.);
float s=mu*(.30+.34*mix4.z)*(mix4.w<0.?2.6:1.),k=1.+min(l*3.2,2.6);c.xy+=(d*position.x*k+vec2(-d.y,d.x)*position.y)*s;float i=floor(mix4.z*3.999);u=(uv+vec2(mod(i,2.),floor(i/2.)))*.5;gl_Position=projectionMatrix*c;}`,
      fragmentShader: EG.GLSL + `uniform sampler2D puff;varying vec2 u;varying vec4 m;void main(){float a=texture2D(puff,u).r;vec3 cool=m.y<.5?vec3(1.,.62,.10):m.y<1.5?vec3(1.,.24,.12):m.y<2.5?vec3(.35,.62,1.):m.y<3.5?vec3(.25,.9,.75):vec3(.95,.52,.34);
vec3 c=mix(cool*.75,mix(cool,vec3(1.,.93,.78),.65)*1.2,smoothstep(.3,1.05,m.x+a*.35));gl_FragColor=vec4(c*a*a*abs(m.w),1.);}` })); mesh.frustumCulled = false; mesh.renderOrder = 6; EG.scene.add(mesh);
  },
  draw(S) {
    const G = S.gas, { at, way, mix4 } = this.A; let n = 0; this.U.mu.value = S.mu;
    for (let i = 0; i < G.N; i++) { const k = G.kind[i]; if (!k) continue; at.array.set([G.x[i], G.y[i], G.z[i]], n * 3); way.array.set([G.vx[i], G.vy[i], G.vz[i]], n * 3);
      const r = Math.hypot(G.x[i], G.z[i]) / S.mu, a = k === 3 ? -.17 * (1 - G.age[i] / 5.5) * Math.min(1, G.age[i] * 3) : k === 2 ? .46 : .42 * EG.clamp(1.5 - r / 40); mix4.array.set([G.heat[i], G.tint[i], G.seed[i], a], n * 4); n++; }
    this.mesh.geometry.instanceCount = n; for (const a of [at, way, mix4]) { a.updateRange = { offset: 0, count: n * a.itemSize }; a.needsUpdate = true; } this.mesh.visible = n > 0;
  }
});
