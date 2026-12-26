// JOB D: stars and worlds. STARTER VERSION: textured balls and the Blender models, pulled into a lemon shape on the way in.
EG.part('bodies', {
  init() {
    const V = EG.V; this.shown = new Map(); this.ballGeo = new V.SphereGeometry(1, 40, 28);
    this.vert = 'varying vec2 u;varying vec3 n,p;varying vec4 k;uniform float pull;uniform vec3 to;attribute vec4 ink;void main(){u=uv;k=ink;p=position;vec4 w=modelMatrix*vec4(position,1.);vec3 c=modelMatrix[3].xyz,o=w.xyz-c;float a=dot(o,to),R=length(modelMatrix[0].xyz);float s=clamp(a/R,-1.,1.);o+=to*a*pull*1.5;o=mix(o,to*dot(o,to)+(o-to*dot(o,to))*(1.-.45*pull)*(1.-.75*pull*s*s),step(.001,pull));n=normalize(mat3(modelMatrix)*normal);gl_Position=projectionMatrix*viewMatrix*vec4(c+o,1.);}';
    this.starMat = (tex, glow) => new V.ShaderMaterial({ uniforms: { map: { value: EG.tex[tex] }, T: { value: 0 }, pull: { value: 0 }, to: { value: new V.Vector3(1, 0, 0) }, glow: { value: new V.Color(glow) }, eye: { value: EG.cam.position } }, vertexShader: this.vert,
      fragmentShader: 'uniform sampler2D map;uniform float T;uniform vec3 glow,eye;varying vec2 u;varying vec3 n;void main(){vec3 a=texture2D(map,u*vec2(3.,1.5)+vec2(T*.012,0.)).rgb,b=texture2D(map,u*vec2(2.,1.)-vec2(T*.009,.3)).rgb;float f=dot(normalize(n),normalize(eye));gl_FragColor=vec4((a*.7+b*.5)*(.55+.75*max(f,0.))+glow*pow(1.-clamp(f,0.,1.),2.)*.7,1.);}' });
    this.inkMat = () => new V.ShaderMaterial({ uniforms: { pull: { value: 0 }, to: { value: new V.Vector3(1, 0, 0) }, T: { value: 0 } }, vertexShader: this.vert, side: V.DoubleSide, fragmentShader: 'varying vec3 n;varying vec4 k;void main(){float l=.28+.8*max(dot(normalize(n),normalize(vec3(-.5,.75,.4))),0.);gl_FragColor=vec4(k.rgb*mix(l,1.35,k.a),1.);}' });
    this.halo = new V.SpriteMaterial({ map: this.dot(), blending: V.AdditiveBlending, depthWrite: false, transparent: true });
  },
  dot() { const c = document.createElement('canvas'); c.width = c.height = 128; const x = c.getContext('2d'), g = x.createRadialGradient(64, 64, 0, 64, 64, 64); g.addColorStop(0, 'rgba(255,255,255,.9)'); g.addColorStop(.3, 'rgba(255,255,255,.28)'); g.addColorStop(1, 'rgba(255,255,255,0)'); x.fillStyle = g; x.fillRect(0, 0, 128, 128); return new EG.V.CanvasTexture(c); },
  make(b) {
    const V = EG.V, o = new V.Group(), star = { yellow: ['star-yellow', '#ffb52e'], red: ['star-red', '#ff4a2a'], blue: ['star-blue', '#6fb4ff'], ringworld: ['star-yellow', '#ffb52e'] }[b.kind], mats = [], add = (geo, mat, k = 1) => { const m = new V.Mesh(geo, mat); m.scale.setScalar(k); mats.push(mat); o.add(m); return m; };
    if (star) { add(this.ballGeo, this.starMat(...star), b.kind === 'ringworld' ? .5 : 1); const h = new V.Sprite(this.halo.clone()); h.material.color.set(star[1]); h.scale.setScalar(5); o.add(h); o.halo = h; }
    const model = { ocean: 'ocean_world', comet: 'comet', rock: 'broken_planet', ringworld: 'ring_world', giant: 'giant_rings' }[b.kind];
    if (b.kind === 'giant') add(this.ballGeo, this.starMat('planet-gas-giant', '#5a3a50'), .5);
    if (model) for (const q of EG.model[model]) { const m = add(q.geo, this.inkMat(), b.kind === 'giant' ? 1.2 : 1); m.position.copy(q.at); }
    o.mats = mats; o.rotation.z = .3; EG.scene.add(o); return o;
  },
  draw(S) {
    for (const [id, o] of this.shown) if (!S.bodies.some(b => b.id === id && b.state !== 'torn')) { EG.scene.remove(o); this.shown.delete(id); }
    for (const b of S.bodies) { if (b.state === 'torn' || b.kind === 'rival') continue; let o = this.shown.get(b.id); if (!o) this.shown.set(b.id, o = this.make(b)); const d = Math.hypot(b.x, b.z);
      o.position.set(b.x, 0, b.z); o.scale.setScalar(b.r); o.rotation.y = b.spin + S.time * .15; if (o.halo) o.halo.material.opacity = .5 + .3 * b.stretch;
      for (const m of o.mats) { m.uniforms.pull.value = b.stretch; m.uniforms.to.value.set(-b.x / d, 0, -b.z / d); m.uniforms.T.value = S.time; } }
  }
});
