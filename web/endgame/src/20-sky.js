// JOB B: the galaxy itself. STARTER VERSION: the flat picture, a backdrop and loose stars.
EG.part('sky', {
  init(S) {
    const V = EG.V, dome = new V.Mesh(new V.SphereGeometry(1, 32, 20), new V.MeshBasicMaterial({ map: EG.tex['sky'], side: V.BackSide, depthWrite: false, color: '#8890b0' })); dome.renderOrder = -10; EG.scene.add(this.dome = dome);
    const U = this.U = { map: { value: EG.tex['galaxy-home'] }, T: { value: 0 }, mu: { value: 1 }, heat: { value: 0 }, left: { value: 1 } };
    const disc = new V.Mesh(new V.CircleGeometry(1, 96).rotateX(-Math.PI / 2), new V.ShaderMaterial({ uniforms: U, transparent: true, depthWrite: false, blending: V.AdditiveBlending,
      vertexShader: 'varying vec2 p;void main(){p=position.xz;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}',
      // the spiral repeats itself at every scale, so two sizes of the same picture stand in for detail near and far
      fragmentShader: EG.GLSL + `uniform sampler2D map;uniform float T,mu,heat,left;varying vec2 p;vec3 at(vec2 q,float a){float c=cos(a),s=sin(a);return texture2D(map,mat2(c,-s,s,c)*q*.5+.5).rgb;}
void main(){float r=length(p);if(r>1.)discard;vec3 far=at(p,T*.004),near=at(p*3.2,T*.012)*smoothstep(.31,.2,r),c=far*.75+near*.55;float g=dot(c,vec3(.33));
c=mix(mix(c,vec3(g)*vec3(.55,.62,1.25),.55),c,clamp(heat+smoothstep(.1,.5,r)*.3,0.,1.));c*=mix(.42,1.,smoothstep(.03,.32,r))*(.8+.4*fbm(p*34.));gl_FragColor=vec4(c*left*.62,1.);}` }));
    disc.renderOrder = -5; EG.scene.add(this.disc = disc);
    const n = 5000, r = EG.rng(3), P = new Float32Array(n * 3), C = new Float32Array(n * 3), k = [[1, .82, .62], [.72, .82, 1], [1, .95, .9], [1, .6, .55]];
    for (let i = 0; i < n; i++) { const d = .06 + .94 * Math.sqrt(r()), arm = Math.floor(r() * 2) * Math.PI, a = arm - Math.log(d) * 2.6 + (r() + r() - 1) * 1.1; P.set([Math.cos(a) * d, (r() - .5) * .03, Math.sin(a) * d], i * 3); const c = k[Math.floor(r() * 4)], l = .25 + .75 * r() ** 3; C.set(c.map(v => v * l), i * 3); }
    const g = new V.BufferGeometry(); g.setAttribute('position', new V.BufferAttribute(P, 3)); g.setAttribute('color', new V.BufferAttribute(C, 3));
    EG.scene.add(this.stars = new V.Points(g, new V.PointsMaterial({ size: 2, sizeAttenuation: false, vertexColors: true, transparent: true, depthWrite: false, blending: V.AdditiveBlending })));
  },
  draw(S) { const R = 34 * S.mu; this.dome.scale.setScalar(EG.cam.far * .8); const left = S.left === undefined ? 1 : S.left, in_ = R * (.35 + .65 * left); this.disc.scale.setScalar(in_); this.disc.rotation.y = (1 - left) * 2.2; this.stars.scale.setScalar(in_); this.stars.rotation.y = S.time * .004 + (1 - left) * 2.2; this.stars.material.opacity = left; this.dome.material.color.setRGB(.53, .56, .69).multiplyScalar(.45 + .55 * left); this.U.T.value = S.time; this.U.mu.value = S.mu; this.U.heat.value = S.heat; this.U.left.value = S.left === undefined ? 1 : S.left; }
});
