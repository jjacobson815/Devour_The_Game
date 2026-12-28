// The camera sees the x/z plane from (+x,+z), 30 degrees above the board.
// One orthographic projection for the star field, painted highlights and input.
function makeView(sky, ink) {
  const L = Level6, TAU = Math.PI * 2, g = ink.getContext('2d');
  const renderer = new THREE.WebGLRenderer({ canvas: sky, alpha: true, antialias: false });
  const scene = new THREE.Scene(), camera = new THREE.OrthographicCamera(-1, 1, 1, -1, 1, 12000);
  const rand = L.random(318);
  const vertices = [];
  for (let i = 0; i < 19000; i++) vertices.push((rand() - .5) * 8000, -rand() * 280, (rand() - .5) * 8000);
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute('position', new THREE.Float32BufferAttribute(vertices, 3));
  scene.add(new THREE.Points(geometry, new THREE.PointsMaterial({ size: 1.6, color: 0x90c4ff, transparent: true, opacity: .6 })));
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
    for (let i = 0; i < 90; i++) {
      const f = (i*.618 + time*.38 + index*.3) % 1;
      const d = (Math.sin(i*800 + f*5) * 27 + arm * Math.sin(f*Math.PI)*13)*z;
      g.globalAlpha = Math.sin(Math.PI*f)**2;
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
    if (!pulse && !active && !L.ready(s, q)) return;
    g.save();
    if (pulse) g.globalAlpha = 1 - pulse;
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
      pearl(...project(q.pearl), Math.max(9, z * 13));
    }
    g.restore();
  }
  function food(s, o) {
    if (o.state === 'eaten') return;
    let [x, y] = project(o);
    if (x < -150 || x > w + 150 || y < -130 || y > h + 130) return;
    let r = o.radius * z;
    if (o.state === 'tipping') {
      const [px, py] = project(s.player), f = o.tipProgress, d = 1 - f;
      const a = Math.atan2((y - py) * 2, x - px) + f * 2.4;
      const len = Math.hypot(x - px, (y - py) * 2) * d;
      x = px + len * Math.cos(a);
      y = py + len * Math.sin(a) * .5;
      r *= d;
    }
    g.save();
    g.globalAlpha = o.tier > s.player.tier ? .5 : 1;
    const n = o.tier;
    for (let j = 0; j < n; j++) {
      const a = o.spin + time + j * Math.PI, k = n === 1 ? 0 : r * .62;
      const u = x + Math.cos(a) * k, v = y + Math.sin(a) * k * .5;
      glow(u, v, r * 4 / n, '#ffc66d', .6);
      disc(u, v, r / n, '#fff4ca');
    }
    g.restore();
  }
  function hole(s) {
    const [x, y] = project(s.player), r = z * s.player.radius;
    glow(x, y, r * 2.7, '#91ffe6', .6);
    disc(x, y, r, '#01010b', .60);
    line(x, y, r, '#dcfffa', 2, .6);
    line(x, y, r * 1.2, '#8affed', 1, .6, time, time + 4.5);
  }
  function draw(s) {
    if (innerWidth !== w || innerHeight !== h) resize();
    center = s.camera;
    z = Math.min(w / 540, h / 640, 1.4) * center.zoom;
    time = s.timeElapsed;
    const offset = Math.sqrt(1.5) * 2000;
    camera.position.set(center.x + offset, 2000, center.y + offset);
    camera.lookAt(center.x, 0, center.y);
    camera.left = -(camera.right = w * .5 / z);
    camera.bottom = -(camera.top = h * .5 / z);
    camera.updateProjectionMatrix();
    renderer.render(scene, camera);
    g.clearRect(0, 0, w, h);
    g.lineJoin = g.lineCap = 'round';
    for (const st of s.streams) stream(st);
    for (const q of s.places) lane(s, q);
    for (const o of s.objects) food(s, o);
    hole(s);
    waypoint(s);
  }
  return { draw, pick, project };
}
