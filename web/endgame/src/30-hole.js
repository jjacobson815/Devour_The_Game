// JOB A: the black hole. The picture is made in three goes: (1) everything solid and far away, (2) full screen: that picture bent round the hole, with the disc
// found by following each pixel's line of sight round it, and then gas and jets (layer 1) on top, which bend themselves, (3) full screen: glow and exposure.
// EG.lens is how strongly it bends: the size, in hole radii, of the real black hole this one looks like. Its shadow is 2.6 times that.
// Reads S.flare (0..1, the quasar), S.wave {r, power} (a ripple, in hole radii) and S.dim, all written by finale.
EG.lens = .75;
EG.part('hole', {
  init(S) {
    const V = EG.V, ren = EG.ren, deep = ren.extensions.get('EXT_color_buffer_float') ? V.HalfFloatType : V.UnsignedByteType; EG.scene.background = null; ren.setClearColor(0, 1); ren.autoClear = false;
    // the disc's texture: noise drawn out into streaks, seamless all the way round
    const w = 512, h = 256, px = new Uint8Array(w * h * 4), rnd = EG.rng(11), oct = [[5, 9, .30], [11, 23, .27], [23, 57, .23], [61, 128, .20]].map(([a, b, k]) => ({ a, b, k, v: Float32Array.from({ length: a * b }, rnd) }));
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { let s = 0; for (const { a, b, k, v } of oct) { const X = x / w * a, Y = y / h * b, i = X | 0, j = Y | 0; let f = X - i, g = Y - j; f = f * f * (3 - 2 * f); g = g * g * (3 - 2 * g); const at = (p, q) => v[(q % b) * a + p % a]; s += k * ((at(i, j) * (1 - f) + at(i + 1, j) * f) * (1 - g) + (at(i, j + 1) * (1 - f) + at(i + 1, j + 1) * f) * g); } const p = (y * w + x) * 4; px[p] = px[p + 1] = px[p + 2] = 255 * EG.clamp((s - .28) * 2.3); px[p + 3] = 255; }
    const silk = new V.DataTexture(px, w, h, V.RGBAFormat); silk.wrapS = silk.wrapT = V.RepeatWrapping; silk.magFilter = silk.minFilter = V.LinearFilter; silk.needsUpdate = true;
    this.A = new V.WebGLRenderTarget(2, 2, { type: deep, minFilter: V.LinearFilter, magFilter: V.LinearFilter }); this.A.depthTexture = new V.DepthTexture(2, 2, V.UnsignedIntType);
    this.C = new V.WebGLRenderTarget(2, 2, { type: deep, minFilter: V.LinearMipmapLinearFilter, magFilter: V.LinearFilter, generateMipmaps: true });
    const vertexShader = 'varying vec2 u;void main(){u=uv;gl_Position=vec4(position.xy,0.,1.);}', full = m => { const q = new V.Mesh(new V.PlaneGeometry(2, 2), m), s = new V.Scene(); q.frustumCulled = false; s.add(q); return s; };
    this.P = { pic: { value: this.A.texture }, deep: { value: this.A.depthTexture }, silk: { value: silk }, asp: { value: 1 }, r: { value: .1 }, fine: { value: .01 }, T: { value: 0 }, heat: { value: 0 }, flare: { value: 0 }, pulse: { value: 0 }, eye: { value: new V.Vector3() }, X: { value: new V.Vector3() }, Y: { value: new V.Vector3() }, Z: { value: new V.Vector3() }, spot: { value: [0, 1, 2].map(() => new V.Vector4(0, 5, 9, 0)) } };
    this.bend = full(new V.ShaderMaterial({ depthTest: true, depthFunc: V.AlwaysDepth, depthWrite: true, extensions: { fragDepth: true }, uniforms: this.P, vertexShader, fragmentShader: `#define K ${EG.lens.toFixed(3)}
uniform sampler2D pic,deep,silk;uniform float asp,r,fine,T,heat,flare,pulse;uniform vec3 eye,X,Y,Z;uniform vec4 spot[3];varying vec2 u;
float turn(float q){return 5.4*sqrt(q)/((q-.7)*q);}
// what the disc looks like at p to someone looking along v; w is how much it hides
vec4 disc(vec3 p,vec3 v){float q=length(p.xz),a=atan(p.z,p.x),big=mix(3.6,8.,clamp(heat*.8+flare*.4,0.,1.));if(q<1.3||q>8.)return vec4(0.);
float s=0.;for(int i=0;i<2;i++){float f=fract(T*.16+float(i)*.5),A=a-turn(q)*(f-.5)*6.;s+=(1.-abs(f*2.-1.))*(texture2D(silk,vec2(A*.159155,q*.21+float(i)*.37)).r*.65+texture2D(silk,vec2(A*.31831+.3,q*.62)).r*.35);}
vec2 way=vec2(-p.z,p.x)/q;float g=1./(1.+.46/sqrt(q)*dot(way,normalize(v).xz)),beam=pow(g,2.2);
float edge=smoothstep(1.35,2.05,q),fall=edge*pow(clamp(1.-(q-1.35)/(big-1.35),0.,1.),mix(1.25,.85,flare)),t=1.18-(q-1.4)*mix(.42,.20,clamp(heat+flare*.3,0.,1.))+(s-.5)*.62+(g-1.)*.4+(heat-.75)*.38,hot=0.;
for(int i=0;i<3;i++){vec4 k=spot[i];float d=a-k.x-turn(q)*k.z;d=abs(mod(d+3.14159,6.28318)-3.14159);hot+=k.w*exp(-d*d*(3./(1.+k.z)))*exp(-pow((q-k.y)*.6,2.))*edge*step(q,7.9);}t+=min(hot,.8)*.5;
vec3 c=mix(vec3(.42,.10,.36),vec3(.86,.13,.32),smoothstep(-.15,.15,t));c=mix(c,vec3(1.,.30,.16),smoothstep(.12,.42,t));c=mix(c,vec3(1.,.62,.26),smoothstep(.4,.7,t));c=mix(c,vec3(1.,.87,.62),smoothstep(.68,1.05,t));
{float o=flare*smoothstep(3.2,5.4,q+(s-.5)*2.),k=smoothstep(4.8,7.2,q+(texture2D(silk,vec2(a*.4775+T*.03,q*.13)).r-.5)*4.);c=mix(c,mix(vec3(1.,.40,.27),vec3(.86,.27,.56),k),o)*(1.+.15*o);} // the quasar's outer disc: dusty coral, with magenta patches that take over toward the rim
c=mix(c,vec3(1.,.42,.13),(1.-smoothstep(0.,.35,heat))*.8);c*=mix(vec3(1.08,.93,.82),vec3(.97,1.,1.10),smoothstep(.75,1.35,g)); // coming: bluer, going: redder
float lit=.05+heat*(.5+1.7*heat)+flare*1.6,thread=.05+2.6*s*s*s;
float e=lit*fall*thread*(.75+(1.9+2.6*flare)*exp(-(q-1.7)*1.1))*beam;e+=hot*(.15+1.5*s*s);
return vec4(c*e,clamp(fall*(.25+.9*s)*(heat*1.3+flare+.06),0.,.93));}
float far(float d){float n=.02,f=60.;return n*f/(f-d*(f-n))*length(eye);}
void main(){vec2 o=(u-.5)*vec2(asp,1.);float d=length(o)/r;vec3 v=normalize(Z*fine+X*o.x*2.+Y*o.y*2.);
float D=length(eye),own=texture2D(deep,u).r,at=far(own),near=1.-step(D,at); // near: something solid stands in front of the hole here
vec2 q=u;float f=exp(-d*d*.018);if(near<.5)q=.5+o/max(d,.001)*(d-7.5/max(d,.5)*f)/vec2(asp,1.);
float z=near>.5?own:texture2D(deep,q).r;if(near<.5&&far(z)<D){q=u;z=own;}vec3 back=texture2D(pic,q).rgb;
float b=length(cross(eye,v)),edge=2.598*K,px=fwidth(b)+.004;float open=near>.5?1.:smoothstep(edge,edge+px*1.5,b);back*=open;
vec3 col=vec3(0.);float hid=0.;
if(b<8.4){float tc=-dot(eye,v),t0=tc-sqrt(81.-b*b),stop=near>.5?at/dot(v,Z)-t0:1e4,gone=0.;vec3 p=eye+v*t0,V=v;float B=-1.5*K*b*b;
for(int i=0;i<24;i++){float l=length(p);if(l<.8*K+.2||hid>.97||l>9.2)break;float h=l*.25;vec3 a=B*p/(l*l*l*l*l),n=p+V*h+a*h*h*.5;
if(p.y*n.y<0.){float t=p.y/(p.y-n.y);if(gone+t*h>stop)break;vec3 c=p+V*h*t+a*h*h*t*t*.5;vec4 e=disc(c,V+a*h*t);col+=(1.-hid)*e.rgb;hid+=(1.-hid)*e.a;}
l=length(n);V+=(a+B*n/(l*l*l*l*l))*h*.5;p=n;gone+=h;if(gone>stop)break;}}
// light that has been all the way round: a hair-thin bright ring at the edge of the dark
if(near<.5){float w=max(.024,px*1.3),k=(b-edge-w*1.2)/w;col+=(1.-hid*.6)*mix(vec3(1.,.55,.22),vec3(1.,.90,.74),clamp(heat*1.4+pulse,0.,1.))*(exp(-k*k)*(.55+2.6*heat+3.*flare+5.*pulse)+exp(-max(b-edge,0.)*2.6)*step(edge,b)*(.05+.22*heat+.9*pulse));}
gl_FragColor=vec4(back*(1.-hid)+col,max(open,clamp(hid*3.,0.,1.)));gl_FragDepthEXT=z;}` }));
    this.F = { pic: { value: this.C.texture }, asp: this.P.asp, r: this.P.r, wave: { value: new V.Vector4() }, T: this.P.T, glow: { value: 1 }, dim: { value: 1 } };
    this.show = full(new V.ShaderMaterial({ depthTest: false, depthWrite: false, uniforms: this.F, vertexShader, fragmentShader: `uniform sampler2D pic;uniform float asp,r,glow,dim;uniform vec4 wave;varying vec2 u;
vec3 g(vec2 q,float b,float s){vec2 e=vec2(s/asp,s);return .25*(texture2D(pic,q+e,b).rgb+texture2D(pic,q-e,b).rgb+texture2D(pic,q+vec2(e.x,-e.y),b).rgb+texture2D(pic,q+vec2(-e.x,e.y),b).rgb);}
void main(){vec2 q=u;float lift=0.;if(wave.y>0.){vec2 o=(u-.5)*vec2(asp,1.);o.y/=wave.z;float d=length(o)/r,k=(d-wave.x)/wave.w,e=exp(-k*k);q-=normalize(o+1e-5)*vec2(1./asp,wave.z)*e*k*wave.y;lift=e*wave.y;}
vec4 s=texture2D(pic,q);vec3 c=s.rgb,l=texture2D(pic,q,3.).rgb*.40+g(q,5.,.022)*.34+g(q,6.5,.07)*.26;c+=max(l-.10,0.)*glow*s.a*.55;c*=1.+lift*7.;c+=vec3(.5,.7,1.)*lift*1.6*s.a;c*=dim;
float m=max(max(c.r,c.g),c.b),M=1.-exp(-m*1.5);c*=M/max(m,1e-4);c=mix(c,vec3(M),smoothstep(1.2,9.,m)*.75);gl_FragColor=vec4(pow(c,vec3(1.14)),1.);}` }));
    this.flat = new V.Camera(); this.fine = 1; this.slow = 0; this.spots = []; this.pulse = 0;
    EG.on('shock', ({ x, z, n }) => { const l = this.spots[0]; if (l && S.time - l.t < .5) { l.k = Math.min(1.6, l.k + n * .012); return; } this.spots.unshift({ t: S.time, a: Math.atan2(z, x), r: EG.clamp(Math.hypot(x, z) / S.mu, 2.5, 6), k: Math.min(1.2, .3 + n * .02) }); this.spots.length = Math.min(3, this.spots.length); });
    EG.on('gulp', () => { this.pulse = 1; });
    EG.paint = () => { const { A, C } = this, cam = EG.cam;
      ren.setRenderTarget(A); ren.clear(); cam.layers.set(0); ren.render(EG.scene, cam);
      C.texture.generateMipmaps = false; ren.setRenderTarget(C); ren.clear(); ren.render(this.bend, this.flat);
      C.texture.generateMipmaps = true; cam.layers.set(1); ren.render(EG.scene, cam); cam.layers.set(0);
      ren.setRenderTarget(null); ren.clear(); ren.render(this.show, this.flat); };
  },
  size(S, w, h) { const k = EG.ren.getPixelRatio() * this.fine; this.A.setSize(w * k, h * k); this.C.setSize(w * k, h * k); this.P.asp.value = w / h; },
  step(S, dt) { this.pulse *= Math.exp(-dt * 4.5); },
  draw(S, dt) {
    if (dt > .026 && S.time > 2) { if (++this.slow > 45 && this.fine > .5) { this.fine *= .84; this.slow = 0; this.size(S, S.w, S.h); } } else this.slow = Math.max(0, this.slow - 2); // a slow computer gets a slightly softer picture instead of a jerky one
    const P = this.P, cam = EG.cam, d = cam.position.length(), tan = Math.tan(cam.fov * Math.PI / 360); P.T.value = S.time; P.heat.value = EG.clamp(S.heat); P.flare.value = S.flare || 0; P.pulse.value = this.pulse;
    P.eye.value.copy(cam.position).divideScalar(S.mu); cam.matrixWorld.extractBasis(P.X.value, P.Y.value, P.Z.value); P.Z.value.negate(); P.fine.value = 1 / tan; P.r.value = S.mu / d / tan / 2;
    P.spot.value.forEach((v, i) => { const s = this.spots[i], t = s ? S.time - s.t : 9; if (t > 4) v.set(0, 5, 9, 0); else v.set(s.a, s.r, t, s.k * 2.2 * Math.exp(-t * 1.1) * Math.min(1, t * 8)); });
    const w = S.wave; if (w && w.power > 0) this.F.wave.value.set(w.r, w.power, Math.max(.3, Math.abs(cam.position.y) / d), w.wide || 2); else this.F.wave.value.set(0, 0, 1, 1); this.F.dim.value = S.dim === undefined ? 1 : S.dim;
  }
});
