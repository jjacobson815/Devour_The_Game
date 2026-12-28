      // THE BENT VEIN of The Host (chase/rules.js): clear skin that swells where someone passes, and the blood that crosses its gap
      const SWELL = Array.from({ length: 6 }, () => new V.Vector2(-999, 0)), bendU = { bulge: { value: SWELL }, dir: { value: 1 }, drawn: { value: 0 }, long: { value: 1 } }; let bendFor = null;
      const bendSkin = add(new V.BufferGeometry(), new V.ShaderMaterial({ ...blend, side: V.FrontSide, uniforms: uni(bendU), vertexShader: WARP + STAND + `uniform vec2 bulge[6];uniform float drawn;varying vec3 n;varying float u,b;
void main(){u=uv.x;b=0.;for(int i=0;i<6;i++){float e=(uv.x-bulge[i].x)/24.;b+=bulge[i].y*exp(-e*e);}b=min(b,1.);n=normal;gl_Position=projectionMatrix*viewMatrix*vec4(stand(position+normal*(b*11.-drawn*2.5)),1.);}`, fragmentShader: `
uniform float T,dir,drawn;uniform vec3 eye;varying vec3 n;varying float u,b;void main(){vec3 m=normalize(n);float rim=pow(1.-abs(dot(m,eye)),1.7),flow=smoothstep(.55,1.,sin(u*.075-T*(6.+9.*drawn)*dir+m.y*1.4)),shine=pow(max(0.,dot(m,normalize(vec3(-.3,.85,.45)))),26.);
float al=clamp(.15+.7*rim+.13*flow+.12*b,0.,.86);vec3 c=mix(vec3(.80,.22,.42),vec3(1.,.66,.80),rim)+vec3(1.,.55,.72)*flow*.22+vec3(1.,.8,.62)*b*.25;gl_FragColor=vec4(c*al+shine*.55,al);}` }), 4.6);
      const bendFlow = add(new V.PlaneGeometry(1, 1, 24, 6), new V.ShaderMaterial({ ...glow, uniforms: uni({ dir: bendU.dir, drawn: bendU.drawn }), vertexShader: WARP + STAND + 'varying vec2 q;void main(){q=uv;gl_Position=projectionMatrix*viewMatrix*vec4(stand((modelMatrix*vec4(position,1.)).xyz),1.);}', fragmentShader: `
uniform float T,dir;varying vec2 q;float h(float x){return fract(sin(x*91.7)*437.5);}
void main(){float r=floor(q.y*9.),k=h(r),x=fract(q.x*1.3-T*dir*(.55+.35*k)+k),a=smoothstep(0.,.5,x)*(1.-smoothstep(.55,.95,x))*exp(-pow((fract(q.y*9.)-.5)*3.4,2.))*smoothstep(0.,.16,q.x)*smoothstep(1.,.84,q.x)*smoothstep(0.,.25,q.y)*smoothstep(1.,.75,q.y)*1.1;gl_FragColor=vec4(vec3(1.,.45,.62)*a,a*.35);}` }), 1.7);
      bendSkin.visible = bendFlow.visible = false;
      const drawBend = s => {
        const b = s.bend, B = BEND; bendSkin.visible = bendFlow.visible = false; if (!b || tripFit || !shows(b.x + Math.cos(b.face) * 150, b.y + Math.sin(b.face) * 150, 0, 300)) return;
        if (bendFor !== b) { bendFor = b; const N = 110, K = 20, pos = [], nor = [], uv = [], ix = [];
          for (let i = 0; i <= N; i++) { const u = i / N * bendLong, e = bendAt(b, u), nx = -Math.sin(e.a), nz = Math.cos(e.a); for (let j = 0; j <= K; j++) { const t = j / K * Math.PI * 2, c = Math.cos(t), d = Math.sin(t); pos.push(e.x + nx * c * B.R, B.UP + d * B.R * .92, e.y + nz * c * B.R); nor.push(nx * c, d, nz * c); uv.push(u, j / K); } }
          for (let i = 0; i < N; i++) for (let j = 0; j < K; j++) { const a = i * (K + 1) + j, c = a + K + 1; ix.push(a, c, a + 1, c, c + 1, a + 1); }
          const g = new V.BufferGeometry(); g.setAttribute('position', new V.Float32BufferAttribute(pos, 3)); g.setAttribute('normal', new V.Float32BufferAttribute(nor, 3)); g.setAttribute('uv', new V.Float32BufferAttribute(uv, 2)); g.setIndex(ix); bendSkin.geometry.dispose(); bendSkin.geometry = g;
          const m = new V.Matrix4().makeBasis(new V.Vector3(Math.sin(b.face), 0, -Math.cos(b.face)), new V.Vector3(Math.cos(b.face), 0, Math.sin(b.face)), new V.Vector3(0, 1, 0)); bendFlow.quaternion.setFromRotationMatrix(m); }
        bendFlow.position.set(b.x - Math.cos(b.face) * 5, 1.5, b.y - Math.sin(b.face) * 5); bendFlow.scale.set(B.GAP - 30, 130, 1);
        bendU.dir.value = b.dir; bendU.drawn.value = b.drawn; SWELL.forEach((v, i) => { const o = (b.inside || [])[i]; if (o && o.state === 'piped') v.set(o.pipe.from ? bendLong - o.pipe.u : o.pipe.u, 1); else v.set(-999, 0); }); bendSkin.visible = bendFlow.visible = true;
      };
      // The Deep Sea's runners leave bubbles that thin out as they tire; where the two shoals close up, a ring turns
      const drawBall = s => {
        if (!s.bubbles) return; for (const q of s.bubbles) mark(q.x, q.y, q.r * (1 + q.t * .5), '#d8fff8', .7 * (1 - q.t / 1.5), 1.3, .12, 0, 6 + q.t * 26);
        const c = s.schools.find(c => c.mode === 'ball' && c.fish.length); if (c) { const b = c.ball, k = Math.min(1, b.t * 2); mark(b.x, b.y, 58 - 8 * Math.sin(b.a * 1.3), '#9ffcf0', .34 * k, 2.2, .05 * k); mark(b.x, b.y, 10, '#ffe082', .5 * k, 2, .2 * k); }
      };
