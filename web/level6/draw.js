// The camera sees the x/z plane from (+x,+z), 30 degrees above the board.
// One orthographic projection for the star field, painted highlights and input.
function makeView(sky, ink) {
  const L = Level6, TAU = Math.PI * 2, g = ink.getContext('2d');
  const renderer = new THREE.WebGLRenderer({ canvas: sky, alpha: true, antialias: false });
  const scene = new THREE.Scene(), camera = new THREE.OrthographicCamera(-1, 1, 1, -1, 1, 12000);
  const rand = L.random(318);
  const smooth = t => (t = Math.max(0, Math.min(1, t)), t*t*(3-2*t));
  const mix = (a,b,t) => a + (b-a)*t;
  // Low frequency gas, independent of the stars which move with the board.
  function skyMap() {
    const n = 768, rgb = new Uint8Array(n*n*3);
    const field = Float32Array.from({length: 65536}, () => rand());
    const sample = (i, j) => field[(i & 255) + ((j & 255) << 8)];
    function noise(x,y) {
      const i = Math.floor(x), j = Math.floor(y);
      const a = smooth(x-i), b = smooth(y-j);
      return mix(mix(sample(i,j),sample(i+1,j),a),mix(sample(i,j+1),sample(i+1,j+1),a),b);
    }
    function gas(x,y) {
      let a = .55, sum = 0;
      for (let i = 0; i < 7; i++) {
        sum += noise(x,y)*a;
        a *= .54;
        const u = x*1.71 - y*1.13;
        y = y*1.71 + x*1.13;
        x = u;
      }
      return sum;
    }
    for (let i = 0, k = 0; i < n*n; i++) {
      const x = i%n/n, y = Math.floor(i/n)/n;
      const warp = gas(3*x, 3*y);
      const cloud = gas(x*6+warp*3, y*6-warp*3);
      const v = .98 - .98*((x-.5)**2 + (y-.5)**2);
      const wisp = Math.max(0, 1 - 2.8*Math.abs(y-.2-.63*x-.72*(warp-.55)));
      const density = (cloud**3*2.2 + .08) * (.35+1.1*wisp) * v;
      const light = density / (1 + density*.62);
      const purple = smooth(x+.38*(warp-.5) + .22*Math.sin(y*6));
      const grain = rand()*3;
      rgb[k++] = 3 + grain + light*(7+72*purple);
      rgb[k++] = 8 + grain + light*(84-58*purple);
      rgb[k++] = 23 + grain + light*(89+26*purple);
    }
    const t = new THREE.DataTexture(rgb,n,n,THREE.RGBFormat);
    t.magFilter = t.minFilter = THREE.LinearFilter;
    t.needsUpdate = true;
    return t;
  }
  scene.background = skyMap();

  // Six strands run through the two routes. The same stars become the curled
  // arms, then peel away in order from the fingertips towards the mouth.
  function tentacle(i) {
    const a = i * TAU/6 - .15;
    const path = new THREE.CatmullRomCurve3([
      [260,0],[460,34],[687,-18],[871,11],[963,138],[916,269],[804,277],[779,197],[827,173]
    ].map(([x,y]) => new THREE.Vector3(x*Math.cos(a)-y*Math.sin(a), (x*Math.sin(a)+y*Math.cos(a))*1.19, 0)));
    return path;
  }
  const arms = Array.from({length:6}, (_,i) => tentacle(i));
  const uniforms = {
    curl:{value:0}, gulp:{value:0}, scale:{value:1}, tick:{value:0}, pixel:{value:1},
    mouth:{value:new THREE.Vector3()}, center:{value:new THREE.Vector3()}
  };
  function stardust(s) {
    const pos = [], curled = [], specs = [], colors = [];
    const point = (x,y,z, end, depth, radius, alpha, color) => {
      pos.push(x,y,z);
      curled.push(...end);
      specs.push(depth,radius,alpha);
      colors.push(...color);
    };
    for (let i = 0; i < 27000; i++) {
      point((rand()-.5)*8000, -rand()*520, (rand()-.5)*8000, [0,0,0], -1, .8+rand()**5*3,
        .17+rand()**2*.8, [.7+rand()*.3,.85,1]);
    }
    for (const arm of [-1,1]) {
      const path = [L.board(0,1720), ...s.places.filter(q => !q.arm || q.arm === arm), s.boss];
      const route = new THREE.CatmullRomCurve3(path.map(p => new THREE.Vector3(p.x,0,p.y)));
      for (let i = 0; i < 11500; i++) {
        const k = i%3, t = rand(), a = rand()*TAU;
        const p = route.getPoint(1-t);
        const strand = arms[k+(arm>0?3:0)].getPoint(t);
        const d = (rand()+rand()+rand()-1.5);
        const width = (50+150*d) * Math.min(1, .22+(1-t)*6);
        const off = L.board(strand.x, strand.y);
        const dust = i%10 === 0;
        const hue = k === 0 ? [.62,.48,1] : k === 1 ? [.25,.96,1] : [1,.84,.68];
        point(p.x + Math.cos(a)*width, rand()*16, p.z+Math.sin(a)*width,
          [off.x + Math.cos(a)*width*(1-t)*.9, 0, off.y + Math.sin(a)*width*(1-t)*.9],
          t, dust ? rand()*80+18 : 1+rand()**4*3.6, dust ? .065 : .26+rand()*.72, hue);
      }
    }
    const geo = new THREE.BufferGeometry();
    for (const [key, data] of Object.entries({position:pos, curled, specs, tint:colors}))
      geo.setAttribute(key, new THREE.Float32BufferAttribute(data,3));
    const mat = new THREE.ShaderMaterial({
      uniforms, transparent:true, depthWrite:false, blending:THREE.AdditiveBlending,
      vertexShader: `
        attribute vec3 curled, specs, tint;
        uniform float curl, gulp, scale, tick, pixel;
        uniform vec3 center, mouth;
        varying vec4 light;
        void main(){
          float arm = step(0.,specs.x);
          float f = smoothstep(0.,.36, gulp - (1.-specs.x)*.63)*arm;
          vec3 p = mix(position, center + curled*scale, curl*arm);
          vec3 d = p - mouth;
          float a = f*3.8;
          d.xz = mat2(cos(a),sin(a),-sin(a),cos(a))*d.xz;
          p = mouth + d*(1.-f);
          float fog = step(10.,specs.y);
          float twinkle = .8+.2*sin(tick*1.8+position.x*17.);
          float shine = twinkle*specs.z*(1.-f)*(1.+curl*arm+f*3.);
          light = vec4(tint,shine);
          // Keep the glow proportional to the island on a phone during the reveal.
          gl_PointSize = max(1., pixel*specs.y*(1.-f*.6)*(1.+fog*curl*.24));
          gl_Position = projectionMatrix*modelViewMatrix*vec4(p,1.);
        }`,
      fragmentShader: `
        varying vec4 light;
        void main(){
          float a = max(0.,1.-length(gl_PointCoord-.5)*2.);
          gl_FragColor = vec4(light.rgb,light.a*a*a);
        }`
    });
    const dust = new THREE.Points(geo,mat);
    dust.frustumCulled = false;
    scene.add(dust);
  }
  let made = false;
  let w, h, z, center, time, ratio;
  function resize() {
    w = innerWidth;
    h = innerHeight;
    ratio = Math.min(2, devicePixelRatio);
    renderer.setPixelRatio(ratio);
    renderer.setSize(w, h, false);
    ink.width = w * ratio;
    ink.height = h * ratio;
    g.setTransform(ratio, 0, 0, ratio, 0, 0);
  }
  function project(q) {
    const x = q.x - center.x, y = q.y - center.y;
    return [w / 2 + (x - y) * z * Math.SQRT1_2, h / 2 + (x + y) * z * Math.SQRT1_2 * .5];
  }
  function pick(x, y) {
    const d = L.board((x - w / 2) / z, (y - h / 2) * 2 / z);
    return { x: center.x + d.x, y: center.y + d.y };
  }
  function disc(x, y, r, color, squash = 1) {
    g.beginPath();
    g.ellipse(x, y, r, r * squash, 0, 0, TAU);
    g.fillStyle = color;
    g.fill();
  }
  function line(x, y, r, color, width, squash = .5, from = 0, to = TAU) {
    g.beginPath();
    g.ellipse(x, y, r, r * squash, 0, from, to, from > to);
    g.strokeStyle = color;
    g.lineWidth = width;
    g.stroke();
  }
  function glow(x, y, r, color, alpha, squash = 1) {
    const gradient = g.createRadialGradient(0, 0, 0, 0, 0, r);
    gradient.addColorStop(0, color);
    gradient.addColorStop(.36, color + '65');
    gradient.addColorStop(1, color + '00');
    g.save();
    g.globalAlpha *= alpha;
    g.translate(x, y);
    g.scale(1, squash);
    disc(0, 0, r, gradient);
    g.restore();
  }
  function stream({a, b, arm, index}) {
    const [x, y] = project(a), [u, v] = project(b);
    if (Math.min(x,u) > w + 80 || Math.max(x,u) < -80 || Math.min(y,v) > h + 80 || Math.max(y,v) < -80) return;
    const len = L.distance(a,b) * z;
    g.save();
    g.translate(x, y);
    g.scale(1,.5);
    g.rotate(Math.atan2((v-y)*2, u-x));
    for (let j = 0; j < 13; j++) {
      const sheen = g.createLinearGradient(0, 0, len, 0);
      const color = j < 4 ? '#89cdef14' : '#c6fff76a';
      sheen.addColorStop(0, '#87efff00');
      sheen.addColorStop(.32, color);
      sheen.addColorStop(.6, color);
      sheen.addColorStop(.9, '#87efff00');
      g.lineWidth = j < 4 ? (65 - 13*j) * z : 1.1;
      g.strokeStyle = sheen;
      g.beginPath();
      for (let i = 0; i <= 28; i++) {
        const f = i / 28;
        const d = Math.sin(6*f - time + j * .7) * 12 + arm * Math.sin(f * Math.PI) * 13;
        g.lineTo(f*len, z*(d + (j-6)*2));
      }
      g.stroke();
    }
    const alpha = g.globalAlpha;
    for (let i = 0; i < 90; i++) {
      const f = (i*.618 + time*.38 + index*.3) % 1;
      const d = (Math.sin(i*800 + f*5) * 27 + arm * Math.sin(f*Math.PI)*13)*z;
      g.globalAlpha = alpha * Math.sin(Math.PI*f)**2;
      disc(len*f, d, i%7 ? 1.3 : 6, '#e7fffe', i%7 ? 1.6 : .36);
    }
    g.restore();
  }
  function waypoint(s) {
    const to = L.aim(s);
    if (!to || s.net) return;
    const [x,y] = project(to);
    const dx = x - w/2, dy = y - h/2;
    const f = Math.min((w/2-30)/Math.abs(dx), (h/2-102)/Math.abs(dy));
    if (f >= 1) return;
    g.save();
    g.translate(w/2 + dx*f, h/2 + dy*f);
    g.rotate(Math.atan2(dy,dx));
    glow(0, 0, 36, '#7dfff5', .55);
    g.beginPath();
    g.moveTo(12, 0); g.lineTo(-8,-8); g.lineTo(-4,0); g.lineTo(-8,8);
    g.fillStyle = '#ecfffb';
    g.fill();
    g.restore();
  }
  function pearl(x, y, r) {
    glow(x, y, r * 4, '#6efff1', .75);
    line(x, y, r * (1.75 + .2 * Math.sin(time * 3)), '#aefff3aa', 1, 1);
    const grad = g.createRadialGradient(x - .3 * r, y - .4 * r, 0, x, y, r);
    grad.addColorStop(0, 'white');
    grad.addColorStop(.6, '#cefff9');
    grad.addColorStop(1, '#61acae');
    disc(x, y, r, grad);
    line(x, y, r, '#ffffff', 1.5, 1);
  }
  function lane(s, q) {
    const [x, y] = project(q), r = z * q.radius, a = q.start;
    if (x + r < -50 || x - r > w + 50 || y + .5*r < -50 || y - .5*r > h + 50) return;
    const active = s.net?.q === q, arc = active ? s.net.arc : 0;
    const pulse = s.pulse?.q === q ? s.pulse.age / 1.35 : 0;
    const dormant = !s.eatenCount && !q.index;
    if (!pulse && !active && !dormant && !L.ready(s, q)) return;
    g.save();
    if (dormant) g.globalAlpha *= .47;
    if (s.net && !active) g.globalAlpha *= .42;
    if (active) {
      line(x,y,r,'#08243199',19);
      line(x,y,r,'#54fff055',10);
    }
    if (pulse) g.globalAlpha *= 1 - pulse;
    for (const [width, color] of [[30,'#63ebee0a'],[15,'#6ce7ee16'],[6,'#8ffbe826'],[1.4,'#adfff4aa']])
      line(x, y, r, color, width);
    for (let i = 0; i < 4; i++) {
      const phase = time * .56 + i * Math.PI / 2;
      line(x, y, r + 5 * Math.sin(time + i), '#c5fdf97d', 1, .5, phase, phase + 1);
    }
    for (let i = 0; i < 134; i++) {
      const b = i * 2.4 + time * .42 * Math.sign(arc || 1);
      const d = r + 10 * Math.sin(i * 86 + time);
      disc(x + Math.cos(b) * d, y + Math.sin(b) * d * .5, i % 4 ? .75 : 1.4, '#d6fffccc');
    }
    if (active || pulse) {
      g.save();
      g.shadowColor = '#a0fff3';
      g.shadowBlur = 12;
      line(x, y, r, '#ffffff', 3, .5, a, a + (pulse ? TAU : arc));
      g.restore();
      if (pulse) {
        line(x, y, r * (1 - pulse), '#d7fff9', 2);
        for (let i = 0; i < 14; i++) {
          const b = i * TAU / 14;
          g.beginPath();
          g.moveTo(x + Math.cos(b) * r, y + Math.sin(b) * r * .5);
          g.lineTo(x + Math.cos(b + 2.2) * r, y + Math.sin(b + 2.2) * r * .5);
          g.strokeStyle = '#c8fff790';
          g.lineWidth = 1;
          g.stroke();
        }
      }
    }
    if (!pulse) {
      const dir = Math.sign(arc || 1);
      for (let i = 1; i < 8; i++) {
        const b = TAU * i / 8 + .055 * Math.sin(time * 3 - i);
        if (b < Math.abs(arc)) continue;
        const t = a + dir * b;
        g.save();
        g.translate(x + r * Math.cos(t), y + .5 * r * Math.sin(t));
        g.rotate(Math.atan2(dir * .5 * Math.cos(t), -dir * Math.sin(t)));
        g.beginPath();
        g.moveTo(-4, -5); g.lineTo(3, 0); g.lineTo(-4, 5);
        g.lineWidth = 2.4;
        g.strokeStyle = active ? 'white' : '#c8fff1';
        g.stroke();
        g.restore();
      }
      if (active) {
        // A moving spark beckons ahead even with the pearl under the hole.
        for (let i=0; i<16; i++) {
          const b = arc + dir * (.92+.23*Math.sin(time*3)-i*.024);
          if (Math.abs(b) > TAU-.12) continue;
          const px = x + r*Math.cos(a+b), py = y + .5*r*Math.sin(a+b);
          disc(px,py,3.2-i*.19,'#fffde3');
          if (!i) {
            glow(px,py,27,'#82ffdb',.94);
            flare(px,py,13,'#ffffff');
          }
        }
      }
      if (q===s.boss && !active && s.elapsed<2) {
        g.save();
        g.globalAlpha *= 1-s.elapsed/2;
        line(...project(q.pearl),15+45*s.elapsed,'#95fff7',2,1);
        g.restore();
      }
      if (!dormant) pearl(...project(q.pearl), Math.max(9, z * (q===s.boss?20:13)));
    }
    g.restore();
  }
  function flare(x,y,r,color) {
    g.save();
    g.translate(x,y);
    g.beginPath();
    g.moveTo(0,-r);
    g.quadraticCurveTo(.05*r,-.08*r,.77*r,0);
    g.quadraticCurveTo(.06*r,.08*r,0,r);
    g.quadraticCurveTo(-.05*r,.08*r,-.77*r,0);
    g.quadraticCurveTo(-.06*r,-.08*r,0,-r);
    g.fillStyle = color;
    g.fill();
    g.restore();
  }
  function sun(x,y,r,tint,glint) {
    glow(x,y,r*5,tint,.55);
    glow(x,y,r*2,tint,.95);
    if (glint) {
      flare(x,y,r*2.8,tint+'ba');
      glow(x,y,6*r,tint,.4,.09);
    }
    const fire = g.createRadialGradient(x-r*.22,y-r*.36,0,x,y,r);
    fire.addColorStop(0,'white');
    fire.addColorStop(.56,'#fffbe1');
    fire.addColorStop(1,tint);
    disc(x,y,r,fire);
    line(x,y,r,'#ffffffcb',.8,1);
  }
  function solarSystem(x,y,r) {
    g.save();
    g.translate(x,y);
    g.rotate(-.12);
    const planets = ['#bf8a6d','#ffcf81','#5bb9ee','#f47752','#ed9d60','#eac172','#81ece4','#758dff'];
    glow(0,0,r*5,'#ffa834',.4,.65);
    for (let i=0;i<8;i++) {
      const rad = r*(1.52+i*.51);
      const a = i*2.45 + .33 + time*.68/(1+i*.83);
      const px = Math.cos(a)*rad, py = Math.sin(a)*rad*.47;
      const pr = r*[.1,.145,.17,.135,.32,.27,.19,.18][i];
      line(0,0,rad,i%2 ? '#ffe4b063' : '#ffe4b03d',.9,.47);
      glow(px,py,pr*2.5,planets[i],.58);
      const grad = g.createRadialGradient(px-pr*.35,py-pr*.42,0,px,py,pr);
      grad.addColorStop(0,'#fff6e8');
      grad.addColorStop(.3,planets[i]); grad.addColorStop(1,'#322448');
      disc(px,py,pr,grad);
      if (i===5) line(px,py,pr*1.9,'#ffdc9e',1.4,.28);
    }
    sun(0,0,r,'#ff9b27',false);
    // A loop of folded gold ribbon on each side of a faceted knot.
    g.translate(0,-.93*r);
    g.scale(r*.87,r*.87);
    for (const side of [-1,1]) {
      g.save();
      g.scale(side,1);
      const gold = g.createLinearGradient(0,-.6,.14,.38);
      gold.addColorStop(0,'#ffd34c'); gold.addColorStop(.35,'#fffcc1');
      gold.addColorStop(.6,'#efa219'); gold.addColorStop(1,'#9a4904');
      const ribbon = new Path2D('M0 0 Q.32 .1 .58 .84 L.32 .69 L.18 .91 Q.2 .4 0 .1 Z M0 0 C.45 -.68 1.05 -.61 .84 -.02 Q.82 .43 .04 .11Z');
      g.lineWidth = .05;
      g.strokeStyle = '#8c420f';
      g.stroke(ribbon);
      g.fillStyle = gold;
      g.fill(ribbon);
      g.fillStyle = '#b15b0c';
      g.fill(new Path2D('M.05 .05 Q.74 -.29 .67 .02 Q.61 .18 .05 .05'));
      g.restore();
    }
    disc(0,0,.17,'#ffce41');
    flare(-.04,-.08,.18,'#ffffff');
    g.restore();
  }
  function nebula(x,y,r,spin) {
    g.save();
    g.translate(x,y);
    g.rotate(-.46+.12*Math.sin(spin));
    g.globalCompositeOperation = 'lighter';
    g.globalAlpha *= .53;
    for (let i=0;i<36;i++) {
      const t = i*.9, d = r*i/30;
      const dx = d*Math.cos(t+spin), dy = d*.55*Math.sin(t);
      glow(dx,dy,r*(.4+.45*Math.sin(i)**2),i%3===0 ? '#733cff' : i%2 ? '#33ace4' : '#fe719d',.36);
      if (i%4===0) flare(dx,dy,r*.24,'#eefffc');
    }
    g.restore();
  }
  function food(s, o) {
    if (o.state === 'eaten') return;
    let [x, y] = project(o);
    let r = o.radius*z;
    if (o.state === 'tipping') {
      const [px, py] = project(s.player), f = o.tipProgress;
      const a = Math.atan2((y - py) * 2, x - px) + f * 2.4;
      const len = Math.hypot(x - px, (y - py) * 2) * (1-f);
      x = px + len * Math.cos(a);
      y = py + len * Math.sin(a) * .5;
      r *= 1-f;
    }
    if (x < -200 || x>w+200 || y < -140 || y>h+140 || r<.1) return;
    g.save();
    if (o.tier > s.player.tier) g.globalAlpha *= .35;
    if (o.kind !== 'system' && !s.eatenCount) g.globalAlpha *= L.distance(o,s.places[0]) < 200 ? .76 : .13;
    if (s.net && L.distance(o,s.net.q)>s.net.q.radius) g.globalAlpha *= .38;
    if (o.kind === 'system') solarSystem(x,y,.69*r);
    if (o.kind === 'sun') sun(x,y,r*(.74+.16*Math.sin(o.spin)),o.spin>4 ? '#9bdcff' : '#ffb84c',true);
    if (o.kind === 'pair') {
      const a = o.spin+time*.7;
      line(x,y,r,'#f4fdff66',.9,.54);
      for (const j of [-1,1]) sun(x+j*r*.76*Math.cos(a),y+j*r*.5*Math.sin(a),r*.41,j<0 ? '#ffa062' : '#71ddff');
    }
    if (o.kind === 'cluster') {
      glow(x,y,r*2,'#a794ff',.76);
      for (let j=0;j<10;j++) {
        const a = j*2.4+o.spin+time*.24, d = Math.sqrt(j)*r*.32;
        sun(x+d*Math.cos(a),y+d*.73*Math.sin(a),r*(.23-j*.012),j%3 ? '#adfaff' : '#ffb387');
      }
    }
    if (o.kind === 'nebula') nebula(x,y,r,o.spin);
    g.restore();
  }
  function hole(s) {
    const [x,y] = project(s.player), r = Math.max(8,z*s.player.radius);
    g.save();
    for (let i=0; i<s.trail.length; i+=2) {
      const q = s.trail[i], f = (time-q.time)/.85;
      if (L.distance(q,s.player)<s.player.radius) continue;
      glow(...project(q),r*(1-f)*1.2,'#76fbe7',.12,.6);
    }
    g.translate(x,y);
    if (s.player.rimPulse>0) {
      g.globalAlpha = s.player.rimPulse;
      line(0,0,r*(1+3*(1-s.player.rimPulse)),'#bcfef6',2);
      g.globalAlpha = 1;
    }
    g.rotate(-.14);
    glow(0,0,3.2*r,'#61e9ff',.62,.59);
    glow(0,0,2*r,'#a779ff',.96,.61);
    for (let i=0;i<25;i++) {
      const a = time*(1.3+i%5*.37)+i*5;
      line(0,0,r*(1.04+i*.035), i%3===0 ? '#d9fffac0' : '#79cdff6a',
        .55+r*.014,.38+.28*(1-i/25),a,a+1+i%4*.49);
    }
    for (let i=0;i<52;i++) {
      const a = i*56+time*(1.2+i%5*.2), d = r*(1.22+.81*Math.sin(i)**2);
      disc(Math.cos(a)*d,.43*Math.sin(a)*d,.6+i%3*.4,'#ccffffc4');
    }
    line(0,0,r*1.05,'#a2ffff',r*.11,.71);
    disc(0,0,r,'#01010b',.73);
    line(0,0,r,'#fffee4',Math.max(1,r*.043),.73);
    line(0,0,r*1.68,'#8af9ffbb',Math.max(1,r*.035),.37,.2,2.95);
    glow(-r*1.17,0,r*.59,'#c0ffff',.65,.2);
    g.restore();
    if (s.phase==='specks') {
      g.save();
      g.globalAlpha = 1-smooth((s.elapsed-2.1)/2.35);
      for (let i=0;i<3;i++) {
        const a = i*TAU/3-Math.PI/2;
        const u = x+Math.cos(a)*r*.29, v = y+Math.sin(a)*r*.23;
        glow(u,v,r*.2,'#bbffff',.8);
        disc(u,v,r*.034,'#ffffff');
      }
      g.restore();
    }
  }
  let curl, inhale, gulp, reveal;
  function frameCamera(s) {
    if (!made) { stardust(s); made = true; }
    center = s.camera;
    time = s.timeElapsed;
    z = Math.min(w / 540, h / 710, 1.4) * center.zoom;
    const { phase, elapsed, boss, player } = s;
    const seconds = L.T.SECONDS;
    const full = Math.min(w / 3860, h / 2250);
    const beast = Math.min(w / 2460, h / 1560);
    const close = Math.min(w / 940, h / 840);
    reveal = phase === 'play' ? 0 : phase === 'reveal' ? elapsed/seconds.reveal : 1;
    curl = smooth((reveal-.42)/.55);
    inhale = phase === 'breath' ? Math.sin(Math.PI * elapsed/seconds.breath)**2 : 0;
    gulp = boss.tipProgress;
    if (phase !== 'play') {
      z = mix(mix(z,full,smooth(reveal*2)),beast,smooth((reveal-.5)*2));
      if (phase === 'lap') z = mix(beast,close,smooth(elapsed/2.4));
      if (phase === 'swallow' || gulp === 1) {
        z = mix(close,beast,smooth(gulp*3));
        const f = smooth((gulp-.63)/.37);
        z = mix(z, Math.min(w/410,h/360),f);
        center = {x: mix(boss.x,player.x,f), y: mix(boss.y,player.y,f)};
      }
    }
    uniforms.curl.value = curl;
    uniforms.gulp.value = gulp;
    uniforms.tick.value = time;
    uniforms.pixel.value = ratio*Math.min(1,z/.42);
    uniforms.scale.value = 1 + .09*inhale;
    uniforms.center.value.set(boss.x,0,boss.y);
    uniforms.mouth.value.set(player.x,0,player.y);
  }

  // A ribbon of violet flesh edged in cyan, with a row of suckers and
  // lights along its back. The galaxy's particle pass uses this same curve.
  const spines = arms.map(a => a.getPoints(80));
  function limb(points, scale) {
    const last = Math.floor(80*(1-smooth(gulp/.71)));
    if (last < 2) return;
    const edge = (i, side) => {
      const p = points[i], b = points[i+1] || p, a = points[i-1] || p;
      const dx = b.x-a.x, dy = b.y-a.y;
      const taper = gulp > 0 ? smooth((last-i)/9) : 1;
      const w = (102*(1-i/80)**.82 + 6) * side * taper / Math.hypot(dx,dy);
      return [p.x - w*dy, p.y + w*dx];
    };
    g.save();
    g.scale(scale,scale*.5);
    for (const [size, color] of [[1.1,'#65eaeb66'],[1,'#241443'],[.93,'#533369'],[.69,'#723878'],[.48,'#965088']]) {
      g.beginPath();
      for (let i=0;i<=last;i++) g.lineTo(...edge(i,-size));
      for (let i=last;i>=0;i--) g.lineTo(...edge(i,size));
      g.closePath();
      g.fillStyle = color;
      g.fill();
    }
    for (let i=6;i<=last-(gulp ? 5 : 0);i+=3) {
      const [x,y] = edge(i,.69), r = 19*(1-i/80)+3;
      disc(x,y,r,'#e49fac',1.35);
      disc(x,y,r*.58,'#45245d',1.35);
      const [u,v] = edge(i,-.22);
      glow(u,v,r*3,'#61ffff',.64,1.6);
      disc(u,v,r*.44,'#acfff7',1.6);
    }
    const p = points[last];
    glow(p.x,p.y,85,'#44fff9',.9,1.4);
    disc(p.x,p.y,11,'#d3fffe',1.6);
    g.restore();
  }
  function mantle(x,y,scale) {
    g.save();
    g.translate(x,y);
    for (const points of spines) limb(points,scale);
    g.scale(scale,scale*.65);
    // Eight scalloped shoulders and pairs of gold eyes around the gullet.
    const flesh = g.createRadialGradient(0,-40,80,0,0,456);
    for (const [t,c] of [[0,'#240e30'],[.43,'#6c265c'],[.75,'#ae5076'],[.93,'#412055'],[1,'#351b45']])
      flesh.addColorStop(t,c);
    g.beginPath();
    for (let i=0;i<=160;i++) {
      const a = TAU*i/160, r = 412+29*Math.cos(a*8);
      g.lineTo(r*Math.cos(a), r*Math.sin(a));
    }
    g.fillStyle = flesh;
    g.fill();
    g.lineWidth = 5;
    g.strokeStyle = '#e697be';
    g.stroke();
    for (let i=0;i<8;i++) {
      g.save();
      g.rotate((i+.5)*TAU/8);
      for (const j of [-1,1]) {
        glow(344,j*32,54,'#ffb962',.76);
        disc(344,j*32,21,'#ffdb92');
        disc(351,j*32,10,'#280b35',1.4);
        disc(354,j*32-5,4,'#ffffff');
      }
      g.restore();
    }
    // Thin veins of starlight in the mantle.
    for (let i=0;i<220;i++) {
      const a = i*2.4, r = 210 + 145*(.5+.5*Math.sin(132*i));
      disc(Math.cos(a)*r, Math.sin(a)*r, i%6?1.5:3,'#ffe5ee5e',1.4);
    }
    line(0,0,166,'#ea678a',16,1);
    disc(0,0,158,'#170b2c');
    glow(0,0,122,'#cc296e',.72);
    for (let i=0;i<10;i++) {
      g.rotate(TAU/10);
      const enamel = g.createLinearGradient(36,0,167,0);
      enamel.addColorStop(0,'#fff6db'); enamel.addColorStop(.75,'#e6a8ac'); enamel.addColorStop(1,'#904477');
      g.beginPath();
      g.moveTo(157,-38); g.quadraticCurveTo(85,-58,42+inhale*35,14);
      g.quadraticCurveTo(104,-3,157,32);
      g.fillStyle = enamel;
      g.fill();
    }
    g.restore();
  }
  function creature(s) {
    const [x,y] = project(s.boss), [px,py] = project(s.player);
    if (s.phase === 'play' && (Math.abs(x-w*.5)>w*.5+300 || Math.abs(y-h*.5)>h*.5+250)) return;
    const scale = z*(1+.09*inhale);
    const fall = smooth((gulp-.6)/.32);
    if (curl > 0 && fall < 1) {
      g.save();
      g.globalAlpha = smooth((curl-.15)/.85)*(1-fall);
      mantle(mix(x,px,fall),mix(y,py,fall),scale*(1-fall));
      g.restore();
    }
    if (gulp === 1) return;
    const pull = smooth((gulp-.78)/.22);
    const r = Math.max(6, 37*scale) * (1-.8*pull);
    for (const spot of s.boss.spots) {
      const [u,v] = project(spot);
      const sx = mix(x+(u-x)*(1+.09*inhale),px,pull);
      const sy = mix(y+(v-y)*(1+.09*inhale),py,pull);
      glow(sx,sy,5*r,'#c5ecff',.8);
      glow(sx,sy,2.3*r,'#eaffff',1);
      disc(sx,sy,r,'#f8ffff',.88);
      line(sx,sy,r*1.4,'#f4ffffa0',1,.88);
    }
  }
  function draw(s) {
    if (innerWidth !== w || innerHeight !== h) resize();
    frameCamera(s);
    const offset = Math.sqrt(1.5) * 2000;
    camera.position.set(center.x + offset, 2000, center.y + offset);
    camera.lookAt(center.x, 0, center.y);
    camera.left = -(camera.right = w * .5 / z);
    camera.bottom = -(camera.top = h * .5 / z);
    camera.updateProjectionMatrix();
    renderer.render(scene, camera);
    g.clearRect(0, 0, w, h);
    g.lineJoin = g.lineCap = 'round';
    if (reveal < .62) {
      g.save();
      g.globalAlpha = 1-smooth(reveal/.62);
      for (const st of s.streams) stream(st);
      for (const q of s.places) lane(s,q);
      for (const o of s.objects) food(s,o);
      g.restore();
    }
    if (s.phase === 'play' && s.input.targetWorld && !s.net) {
      const [px,py] = project(s.input.targetWorld);
      line(px,py,12 + 2*Math.sin(time*5),'#c8fff997',1.4);
      disc(px,py,2,'#eaffff');
    }
    creature(s);
    if (s.phase === 'lap' || s.pulse?.q === s.boss) lane(s,s.boss);
    hole(s);
    waypoint(s);
  }
  return { draw, pick, project };
}
