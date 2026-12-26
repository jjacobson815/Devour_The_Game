// JOB A: the black hole. STARTER VERSION: a black ball, a glowing disc, a thin ring of light, and the picture bent round it.
EG.part('hole', {
  init() {
    const V = EG.V, U = this.U = { T: { value: 0 }, heat: { value: 0 }, eye: { value: new V.Vector3() } }, soft = { transparent: true, depthWrite: false, blending: V.AdditiveBlending, side: V.DoubleSide };
    this.ball = new V.Mesh(new V.SphereGeometry(1, 48, 32), new V.MeshBasicMaterial({ color: 0 })); EG.scene.add(this.ball);
    this.disc = new V.Mesh(new V.RingGeometry(1.15, 7, 128, 8).rotateX(-Math.PI / 2), new V.ShaderMaterial({ ...soft, uniforms: U, vertexShader: 'varying vec3 p;void main(){p=position;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}',
      fragmentShader: EG.GLSL + `uniform float T,heat;uniform vec3 eye;varying vec3 p;void main(){float r=length(p.xz),a=atan(p.z,p.x),s=0.;
for(int i=0;i<2;i++){float f=fract(T*.1+float(i)*.5),A=a-(f-.5)*20./(r*sqrt(r)+.6);s+=(1.-abs(f*2.-1.))*(fbm(vec2(cos(A),sin(A))*2.4+r*3.)*.6+vn(vec2(cos(A),sin(A))*1.5+vec2(r*13.,0.))*.4);}
float side=dot(normalize(vec2(-p.z,p.x)),normalize(eye.xz+.0001)),beam=pow(1.+.38*side,2.); // the side coming toward you is brighter
float body=smoothstep(1.15,1.7,r)*exp(-(r-1.6)*mix(.95,.42,heat))*smoothstep(7.,5.,r);gl_FragColor=vec4(fire(clamp(1.25-r*.16+s*.35-.35+heat*.2,0.,1.))*body*(.25+1.5*s*s)*beam*(.35+2.1*heat),1.);}` })); this.disc.renderOrder = 4; EG.scene.add(this.disc);
    // the finished picture is drawn once more, pushed aside round the hole the way its gravity bends light
    this.rt = new V.WebGLRenderTarget(2, 2, { minFilter: V.LinearFilter, magFilter: V.LinearFilter });
    const post = new V.Mesh(new V.PlaneGeometry(2, 2), new V.ShaderMaterial({ depthTest: false, uniforms: this.P = { pic: { value: this.rt.texture }, at: { value: new V.Vector2(.5, .5) }, r: { value: .1 }, asp: { value: 1 }, heat: U.heat }, vertexShader: 'varying vec2 u;void main(){u=uv;gl_Position=vec4(position.xy,0.,1.);}',
      fragmentShader: `uniform sampler2D pic;uniform vec2 at;uniform float r,asp,heat;varying vec2 u;void main(){vec2 o=(u-at)*vec2(asp,1.);float d=length(o)/r;vec2 q=u;
if(d>1.){float e=d-1.05*1.05/d*exp(-(d-1.)*.35);q=at+o/max(d,.001)*e/vec2(asp,1.);}vec3 c=texture2D(pic,q).rgb;
if(d<1.6)c*=smoothstep(1.52,1.6,d);c+=vec3(1.,.86,.66)*exp(-pow((d-1.64)/.03,2.))*(.35+1.1*heat);c+=vec3(1.,.5,.25)*exp(-max(d-1.62,0.)*1.3)*step(1.6,d)*.22*heat;
c=c/(1.+max(max(c.r,c.g),c.b)*.28)*1.18;gl_FragColor=vec4(pow(c,vec3(.94)),1.);}` })); post.frustumCulled = false; this.post = new V.Scene(); this.post.add(post); this.flat = new V.Camera();
    EG.paint = () => { EG.ren.setRenderTarget(this.rt); EG.ren.render(EG.scene, EG.cam); EG.ren.setRenderTarget(null); EG.ren.render(this.post, this.flat); };
  },
  size(S, w, h) { const k = EG.ren.getPixelRatio(); this.rt.setSize(w * k, h * k); this.P.asp.value = w / h; },
  draw(S) { this.ball.scale.setScalar(S.mu * .98); this.disc.scale.setScalar(S.mu); this.U.T.value = S.time; this.U.heat.value = S.heat; this.U.eye.value.copy(EG.cam.position);
    const d = EG.cam.position.length(); this.P.r.value = S.mu / Math.sqrt(d * d - S.mu * S.mu) / Math.tan(EG.cam.fov * Math.PI / 360) / 2; }
});
