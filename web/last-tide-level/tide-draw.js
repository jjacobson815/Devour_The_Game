      // THE LAST TIDE: the coast and the sea on it, in one sheet. Its heights come from the game's own two maps (land and water).
      const SHORE = { sheet: { value: null }, pull: { value: 0 } }; let shoreOf = null;
      const TIDE_AT = `uniform sampler2D sheet;
vec3 at_(vec2 i){return texture2D(sheet,(clamp(i,0.,${(TIDE.N - 1).toFixed(1)})+.5)/${TIDE.N.toFixed(1)}).rgb;}
vec3 shore(vec2 p){vec2 q=(p+${TIDE.HALF.toFixed(1)})/${(2 * TIDE.HALF / (TIDE.N - 1)).toFixed(5)},i=floor(q),f=q-i;return mix(mix(at_(i),at_(i+vec2(1.,0.)),f.x),mix(at_(i+vec2(0.,1.)),at_(i+1.),f.x),f.y);} // land, water, how wet the sand still is
float top(vec3 s){return max(s.x,s.y)*${TIDE.LIFE.toFixed(2)};}
`;
      const tideTop = (s, x, y) => { const d = Math.hypot(x - U.hp.value.x, y - U.hp.value.z) / U.hr.value; return Math.max(-3, Math.max(onMap(s.tide, s.tide.land, x, y), onMap(s.tide, s.tide.level, x, y))) * TIDE.LIFE * soft01((d - 1.1) / 2.6); };
      const shoreMesh = add(ground.geometry, new V.ShaderMaterial({ side: V.DoubleSide, transparent: true, extensions: der, uniforms: uni({ ...SHORE, far: G.far }), vertexShader: WARP + LENS + TIDE_AT + `
uniform float far;varying vec2 g;varying float vY,d;void main(){float r=hr*.12*pow(far/(hr*.12),position.x);vec3 w=vec3(hp.x+cos(position.z)*r,0.,hp.z+sin(position.z)*r);d=r/hr;g=unlens(w.xz);
float h=max(-3.,top(shore(g)))*smoothstep(1.1,3.7,d);w=warp(w);vY=w.y;w.y+=h;gl_Position=projectionMatrix*viewMatrix*vec4(w,1.);}`, fragmentShader: TIDE_AT + `
uniform float T,hr,edgeAt,pull;uniform vec3 hp,eye;varying vec2 g;varying float vY,d;
float h2(vec2 p){return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5);}
float ns(vec2 p){vec2 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);return mix(mix(h2(i),h2(i+vec2(1.,0.)),f.x),mix(h2(i+vec2(0.,1.)),h2(i+1.),f.x),f.y);}
float past(vec2 p){vec2 e=abs(p)-edgeAt;return length(max(e,0.))+min(max(e.x,e.y),0.);}
void main(){vec3 s=shore(g);float land=s.x,deep=s.y-s.x+(ns(g*.11)-.5)*1.1,E=14.;
vec3 K=normalize(vec3(-.30,.80,.52));vec3 gx=shore(g+vec2(E,0.))-shore(g-vec2(E,0.)),gy=shore(g+vec2(0.,E))-shore(g-vec2(0.,E));vec2 gl=vec2(gx.x,gy.x)/(2.*E);
// the land: mud on the flat, sand on the bar and the beach, grass on top
float grain=ns(g*.55)*.5+ns(g*.16)*.5,rip=sin(dot(g,vec2(-.13,-.15))+ns(g*.03)*9.);
vec3 mud=mix(vec3(.225,.180,.190),vec3(.300,.238,.225),ns(g*.035))+rip*.012,sand=mix(vec3(.62,.485,.36),vec3(.72,.585,.43),ns(g*.02))+rip*.010,grass=mix(vec3(.17,.31,.24),vec3(.27,.42,.26),ns(g*.05));
sand=mix(sand,vec3(.86,.74,.56)+rip*.03,smoothstep(420.,520.,-(g.x+g.y)*.70711)*(1.-smoothstep(14.,24.,land)));vec3 c=mix(mud,sand,smoothstep(4.,11.5,land+(ns(g*.045)-.5)*5.+(ns(g*.16)-.5)*2.));c=mix(c,grass,smoothstep(29.,37.,land+(ns(g*.07)-.5)*13.));c=mix(c,mix(vec3(.30,.27,.33),vec3(.47,.43,.47),ns(g*.03)),smoothstep(47.,58.,land+(ns(g*.06)-.5)*16.));c=mix(c,vec3(.90,.93,.98),smoothstep(76.,84.,land+(ns(g*.08)-.5)*12.));c*=.80+.34*grain;
c*=mix(1.,.58,s.z*(1.-smoothstep(24.,34.,land)));c+=vec3(.10,.15,.19)*s.z*pow(ns(g*.09+3.),2.)*.9; // wet sand is darker and shines a little
c*=clamp(dot(normalize(vec3(-gl.x*2.4,1.,-gl.y*2.4)),K)*1.25,.35,1.4);
// the water over it
float in_=smoothstep(-.25,.35,deep),h=max(deep,0.);vec2 to=g-hp.xz;float r=length(to)/hr,a=atan(to.y,to.x),lift=clamp(s.y/22.,0.,1.);
vec2 gw=vec2(gx.y,gy.y)/(2.*E);gw*=smoothstep(3.,9.,h);
float w1=ns(g*.045+vec2(T*.35,-T*.22)),w2=ns(g*.09-vec2(T*.28,T*.4)),w=w1*.6+w2*.4;
vec3 sea=mix(vec3(.17,.60,.60),vec3(.055,.30,.42),smoothstep(2.,20.,h));sea=mix(sea,vec3(.020,.085,.20),smoothstep(18.,46.,h));sea*=.80+.42*w;
sea+=vec3(.42,.72,.72)*smoothstep(.035,.0,abs(w-.5))*.16*(1.-smoothstep(10.,34.,h));
sea*=clamp(1.+dot(vec2(-gw.x,-gw.y),K.xz)*2.6,.55,1.6);
// where the hole draws it up, streaks of foam run toward the hole
float lanes=a*9.549,run=log(max(r,.2))*5.+T*1.5,str=0.;for(int k=0;k<2;k++){float e=float(k),q=lanes*(1.+e)+e*.5,i=mod(floor(q),60.*(1.+e)),y=fract(q)*2.-1.,x=run*(1.+.3*e)+h2(vec2(i,e))*9.;str+=step(.42,h2(vec2(i,floor(x))+e))*smoothstep(0.,.8,fract(x))*(1.-smoothstep(.8,1.,fract(x)))*(1.-y*y);}
sea+=vec3(.55,.86,.88)*str*.42*lift*smoothstep(1.4,2.6,r);sea+=vec3(.10,.26,.28)*lift*.55;
vec3 K2=normalize(K+eye);sea+=vec3(.9,.95,1.)*pow(max(dot(normalize(vec3(-gw.x*3.+(w1-.5)*.5,1.,-gw.y*3.+(w2-.5)*.5)),K2),0.),60.)*.5;
float edge=1.-smoothstep(.2,3.2+1.6*sin(T*1.1+g.x*.02+g.y*.013),h),foam=edge*(.55+.45*step(.36,ns(g*.17+vec2(T*.25,T*.1))));
c=mix(c,mix(mix(c*vec3(.55,.80,.82),sea,smoothstep(0.,7.,h)),vec3(.90,.97,.96),foam*.85),in_);
c*=mix(1.,.10,smoothstep(.05,1.4,-vY/hr))*mix(1.,.66,1.-smoothstep(1.4,5.,d));
vec2 q=g/18.,l=abs(fract(q-.5)-.5)/max(fwidth(q),.0005);float line=(1.-min(min(l.x,l.y)/1.3,1.))*(1.-smoothstep(1.6,4.,d));
c+=line*mix(vec3(.45,.62,.95),vec3(1.,.72,.34),1.-smoothstep(.9,2.4,d))*.45;c+=vec3(1.,.50,.16)*exp(-max(d-.75,0.)*2.1)*.55;c*=smoothstep(.22,.8,d);
float rough=sin(g.x*.0131+2.*sin(g.y*.0073+1.))+sin(g.y*.0157+1.7*sin(g.x*.0091)),off=past(g);off+=rough*${FADE.rough}*smoothstep(-40.,320.,off);
c=mix(c,c*.30+vec3(.018,.040,.075),smoothstep(-90.,120.,off));gl_FragColor=vec4(c,1.-smoothstep(60.,430.,off)*(1.-(1.-smoothstep(2.,5.,d))*(1.-smoothstep(0.,450.,past(hp.xz)))));}` }), 0);
      shoreMesh.visible = false;
      const drawShore = s => { // hands the two maps to the graphics card
        const on = shoreMesh.visible = s.level === 'tide'; ground.visible = !on; if (!on) return;
        const t = s.tide, n = t.n; if (shoreOf !== t) { shoreOf = t; if (SHORE.sheet.value) SHORE.sheet.value.dispose(); const x = SHORE.sheet.value = shoreMesh.material.uniforms.sheet.value = new V.DataTexture(new Float32Array(n * n * 4), n, n, V.RGBAFormat, V.FloatType); x.minFilter = x.magFilter = V.NearestFilter; x.generateMipmaps = false; }
        const d = SHORE.sheet.value.image.data; for (let q = 0, k = 0; q < n * n; q++, k += 4) { d[k] = t.land[q]; d[k + 1] = t.level[q]; d[k + 2] = t.damp[q]; } SHORE.sheet.value.needsUpdate = true;
      };
      // The moon hangs over the sea. On the water lies its reflection: once it fits, that stretches toward the hole
      const moonNear = s => { const b = s.boss, p = s.player; return b.state === 'vulnerable' ? Math.exp(-((Math.hypot(p.x - b.x, p.y - b.y) / 330) ** 2)) : 0; };
      const drawReflection = s => {
        const b = s.boss, p = s.player; if (!s.tide || b.state !== 'aloft' && b.state !== 'vulnerable') return;
        const fits = b.state !== 'aloft', d = Math.hypot(p.x - b.x, p.y - b.y) || 1, near = moonNear(s), t = s.timeElapsed, color = fits ? '#ffe3a3' : '#d8ecff', reach = near * Math.max(0, Math.min(d - p.radius, 210));
        for (let i = 6; i >= 0; i--) { const k = i / 6, w = Math.sin(t * 1.7 + i * 2.1) * 4; mark(b.x + (p.x - b.x) / d * reach * k + w, b.y + (p.y - b.y) / d * reach * k - w, b.radius * (near > .05 ? .9 - .55 * k : .9 - .13 * i), color, i ? .25 : .75, 2.5, i ? .10 : .30); }
        if (fits) mark(b.x, b.y, b.radius + 9, '#ffd166', .7 + Math.sin(t * 5) * .3, 4.5);
      };
      const drawMoon = s => {
        const b = s.boss, p = s.player; if (b.state === 'eaten') return;
        const gone = b.state === 'tipping' ? Math.min(1, b.tipProgress) : 0, down = soft01(gone / .6), fall = Math.max(0, (gone - .6) / .4), k = soft01(gone / .5), x = gone ? b.startX + (p.x - b.startX) * k : b.x, y = gone ? b.startY + (p.y - b.startY) * k : b.y;
        put('moon', x, y, ((TIDE.MOON_UP - moonNear(s) * 70) + Math.sin(s.timeElapsed * .8) * 4) * (1 - down) + 30 * down * (1 - fall), s.timeElapsed * .12, 62 * (1 - .3 * down) * (1 - .8 * fall), 1, 0, 1, 0, fall);
      };
