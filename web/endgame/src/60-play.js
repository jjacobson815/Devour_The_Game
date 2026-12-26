// JOB E: the hand. STARTER VERSION: hold a body to slow it down, let go when its closest pass lies in the bright band.
EG.part('play', {
  init(S) {
    const V = EG.V, c = document.getElementById('gl'), ray = new V.Raycaster(), flat = new V.Plane(new V.Vector3(0, 1, 0), 0), hit = new V.Vector3(), P = S.pointer; let look = null;
    const aim = e => { P.x = e.clientX; P.y = e.clientY; ray.setFromCamera(new V.Vector2(P.x / S.w * 2 - 1, 1 - P.y / S.h * 2), EG.cam); if (ray.ray.intersectPlane(flat, hit)) { P.wx = hit.x; P.wz = hit.z; } };
    this.pick = () => { let best = null, near = 1e9; for (const b of S.bodies) { if (b.state !== 'orbit' || b.near < b.K.tear) continue; const d = Math.hypot(b.x - P.wx, b.z - P.wz); if (d < Math.max(b.r * 1.7, S.mu * 1.3) && d < near) { near = d; best = b; } } return best; };
    c.addEventListener('contextmenu', e => e.preventDefault());
    c.addEventListener('pointerdown', e => { aim(e); c.setPointerCapture(e.pointerId); if (e.button === 2) { look = { x: e.clientX, y: e.clientY }; return; } P.down = true; const b = this.pick(); if (b) { S.held = b; EG.emit('grab', { b }); } });
    c.addEventListener('pointermove', e => { if (look) { S.view.turn -= (e.clientX - look.x) * .006; S.view.tilt = EG.clamp(S.view.tilt + (e.clientY - look.y) * .005, .2, 1.35); look = { x: e.clientX, y: e.clientY }; } aim(e); });
    const up = () => { look = null; P.down = false; if (S.held) { EG.emit('release', { b: S.held }); S.held = null; } }; c.addEventListener('pointerup', up); c.addEventListener('pointercancel', up);
    c.addEventListener('wheel', e => { S.view.zoom = EG.clamp(S.view.zoom * Math.exp(e.deltaY * .001), .45, 1.8); e.preventDefault(); }, { passive: false });
    const line = (n, col) => { const g = new V.BufferGeometry(); g.setAttribute('position', new V.BufferAttribute(new Float32Array(n * 3), 3)); const l = new V.Line(g, new V.LineBasicMaterial({ color: col, transparent: true, depthWrite: false })); l.frustumCulled = false; l.renderOrder = 8; EG.scene.add(l); return l; };
    this.path = line(160, '#fff1cc'); this.band = new V.Mesh(new V.RingGeometry(1, 2, 96).rotateX(-Math.PI / 2), new V.MeshBasicMaterial({ color: '#ffd166', transparent: true, opacity: 0, depthWrite: false, side: V.DoubleSide, blending: V.AdditiveBlending })); this.band.renderOrder = 3; EG.scene.add(this.band);
  },
  step(S, dt) { S.hover = S.held || this.pick(); if (S.held) { if (S.held.state !== 'orbit') S.held = null; else EG.tug(S.held, dt); } },
  draw(S) {
    const b = S.held || S.hover, m = S.mu, on = b ? 1 : 0, mat = this.band.material; mat.opacity += ((on ? (S.held ? .30 : .12) : 0) - mat.opacity) * .15;
    if (b) { const g = this.band.geometry.attributes.position; if (this.of !== b.kind) { this.of = b.kind; this.band.geometry.dispose(); this.band.geometry = new EG.V.RingGeometry(EG.GOOD_NEAR, b.K.tear, 96).rotateX(-Math.PI / 2); } } this.band.scale.setScalar(m);
    this.path.visible = !!b; if (b) { // where it will go if you let go now
      const a = this.path.geometry.attributes.position; let x = b.x / m, z = b.z / m, vx = b.vx, vz = b.vz, n = 160; for (let i = 0; i < n; i++) { a.setXYZ(i, x * m, 0, z * m); for (let k = 0; k < 4; k++) { const r = Math.hypot(x, z); if (r < 1.2) break; const q = 1 / (r * (r - 1) * (r - 1)), h = .35 * Math.min(1, r / 9); vx -= x * q * h; vz -= z * q * h; x += vx * h; z += vz * h; } } a.needsUpdate = true;
      this.path.material.color.set(b.near < EG.GOOD_NEAR ? '#ff6a5a' : b.near < b.K.tear ? '#ffd166' : '#8fa4d8'); }
  }
});
