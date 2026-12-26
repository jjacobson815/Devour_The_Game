// JOB G: the rival galaxy, the merger and the quasar. STARTER VERSION: a green picture that comes in, then the hole lights up and two jets fade in.
EG.part('finale', {
  init() {
    const V = EG.V, soft = { transparent: true, depthWrite: false, blending: V.AdditiveBlending, side: V.DoubleSide }; this.t = 0;
    this.other = new V.Mesh(new V.CircleGeometry(1, 64).rotateX(-Math.PI / 2), new V.MeshBasicMaterial({ ...soft, map: EG.tex['galaxy-rival'] })); this.eye = new V.Mesh(new V.SphereGeometry(1, 32, 20), new V.MeshBasicMaterial({ color: 0 })); this.other.renderOrder = 5; this.other.visible = this.eye.visible = false; EG.scene.add(this.other, this.eye);
    this.jets = new V.Mesh(new V.CylinderGeometry(.9, .12, 60, 24, 1, true).translate(0, 30, 0), new V.ShaderMaterial({ ...soft, uniforms: this.U = { T: { value: 0 }, on: { value: 0 } }, vertexShader: 'varying vec2 u;void main(){u=uv;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}', fragmentShader: EG.GLSL + 'uniform float T,on;varying vec2 u;void main(){float s=fbm(vec2(u.x*9.,u.y*7.-T*2.4));gl_FragColor=vec4(vec3(.45,.68,1.)*(.35+1.6*s*s)*on*pow(1.-u.y,1.5),1.);}' }));
    this.down = this.jets.clone(); this.down.rotation.x = Math.PI; this.jets.renderOrder = this.down.renderOrder = 7; EG.scene.add(this.jets, this.down);
    const met = ({ b }) => { if (b.kind === 'rival' && EG.S.phase === 'rival') this.phase('quasar'); }; EG.on('tear', met); EG.on('gulp', met); // however it comes in, the two holes become one
  },
  phase(name) { EG.S.phase = name; EG.emit('phase', { name }); },
  step(S, dt) {
    if (S.phase !== 'quasar' && S.phase !== 'end') return; this.t += dt;
    S.heat = Math.max(S.heat, EG.soft(1, 5, this.t)); S.left = 1 - .85 * EG.soft(4, 14, this.t);
    if (S.phase === 'quasar' && this.t > 16) this.phase('end');
  },
  draw(S) {
    const b = S.bodies.find(b => b.kind === 'rival' && b.state === 'orbit'); this.other.visible = this.eye.visible = !!b;
    if (b) { this.other.position.set(b.x, 0, b.z); this.other.rotation.y = S.time * .1; this.other.scale.setScalar(b.r * 5); this.eye.position.copy(this.other.position); this.eye.scale.setScalar(b.r * .4); }
    this.U.T.value = S.time; this.U.on.value = EG.soft(3, 7, this.t); this.jets.visible = this.down.visible = this.t > 3; this.jets.scale.setScalar(S.mu); this.down.scale.setScalar(S.mu);
  }
});
