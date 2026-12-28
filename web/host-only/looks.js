      // THE WAY OUT: the tear in the wall with blue water behind it, and the three pale spots, which are the same three all the way (ending.js)
      const TEAR = { open: { value: 0 }, left: { value: 1 } }, tearAt = outward(SOLO.TEAR, 0);
      const tear = add(new V.PlaneGeometry(2, 2, 96, 40).rotateX(-Math.PI / 2), new V.ShaderMaterial({ ...blend, uniforms: uni({ ...TEAR }), vertexShader: WARP + `
varying vec2 q;void main(){q=vec2(position.x,position.z);vec4 w=modelMatrix*vec4(position,1.);gl_Position=projectionMatrix*viewMatrix*vec4(warp(w.xyz),1.);}`, fragmentShader: FIRE + `
uniform float T,open,left;varying vec2 q;void main(){
float rag=(n2(vec2(q.x*7.+3.,q.y*2.))-.5)*.42+(n2(vec2(q.x*19.,q.y*5.+8.))-.5)*.2,half_=(.74+rag)*sqrt(max(0.,1.-q.x*q.x*1.18))*open,e=half_-abs(q.y)/.95; // e: how far inside the rent
float in_=smoothstep(.0,.05,e),lip=smoothstep(-.24,-.02,e)*(1.-in_)*step(.02,half_);
float w=n2(q*vec2(5.,2.4)+vec2(T*.35,T*.1))+.6*n2(q*vec2(11.,5.)-vec2(T*.5,.0)),ray=pow(.5+.5*sin(q.x*9.+w*3.+T*.5),3.);
vec3 sea=mix(vec3(.05,.34,.48),vec3(.35,.86,.95),clamp(w*.62+.25*ray,0.,1.))*(.62+.5*smoothstep(0.,.5,e));
vec3 flesh=mix(vec3(.55,.10,.24),vec3(1.,.62,.72),smoothstep(-.16,-.02,e));
float glow=exp(min(e,0.)*7.)*.35*open*(1.-in_)*smoothstep(1.,.75,max(abs(q.x),abs(q.y)));
vec4 c=vec4(sea,1.)*in_+vec4(flesh,1.)*lip+vec4(.25,.8,.95,.0)*glow;gl_FragColor=c*left;}` }), 1.5); tear.visible = false; tear.frustumCulled = false;
      const drawWayOut = s => {
        const S = s.exit, trip = travel && travel.from === s ? travel : null; tear.visible = false;
        if (s.level === 'reef' && S) { const k = Math.min(1, (s.timeElapsed - S.at) / SOLO.OPENS_SEC); TEAR.open.value = k * k * (3 - 2 * k) * (1 + (trip ? trip.t * 1.5 : 0)); TEAR.left.value = trip ? Math.max(0, 1 - trip.t * 2.2) : 1;
          tear.visible = TEAR.left.value > 0; tear.position.set(tearAt.x, 1, tearAt.y); tear.rotation.y = Math.PI / 4; tear.scale.set(SOLO.TEAR_LONG, 1, SOLO.TEAR_WIDE); }
        if (s.level === 'reef' && s.spots) { // on the trip out they close up on the animal's back, always the same three
          const e = trip ? soft01(Math.min(1, trip.t / .9)) : 0, a = trip && trip.to.animal, K = a ? a.radius / s.half : 1, was = tripFit; tripFit = null;
          for (let i = -1; i < 2; i++) {
            const from = outward(SOLO.WALL - (i ? 0 : 26), i * SOLO.SPOTS_APART), side = a ? .55 * a.radius / K : 0, up = Math.max(0, Math.min(1, (s.timeElapsed - s.spots.at - (i + 1) * .22) / .5)), beat = .5 + .5 * Math.sin(s.timeElapsed * 1.6 - i * .6);
            const x = from.x + (i * side * Math.SQRT1_2 - from.x) * e, y = from.y + (-i * side * Math.SQRT1_2 - from.y) * e, r = 38 * Math.pow((a ? .17 * a.radius / K : 38) / 38, e) * soft01(up);
            if (r > 1) put('palespot', x, y, a ? .74 * a.radius / K * e * e * e : 0, i, r, 1); if (!trip && up > 0) for (let j = 0; j < 2; j++) mark(x, y, r * (1.5 + j * .6 + .15 * beat), '#d8fff4', (.5 - j * .2) * up, 4, .2 - j * .07);
          }
          tripFit = was;
        }
      };
