        // --- THE LAST TIDE. Everything built is snapped together from the kit of parts made in Blender (kit/parts.py). A model looks along +x and floats at y = 0.
        // A piece: part, [colours 1 and 2], x, y (up), z, size (a number or [x, y, z]), turn about the upright, tilt forward, roll sideways. Animals and small props are made here from simple shapes.
        {
          const KIT = /*KIT*/{}, read = {}, C = { red: '#e5301f', cream: '#fff4e2', mustard: '#f4ae2c', teal: '#2f8f9d', navy: '#3a5f9c', jade: '#3f9c7a', charcoal: '#2e3440', wood: '#c98a55', rust: '#a8583a', sky: '#8cc7d8', coral: '#ee7a5a', stone: '#d9cdbb' };
          const put3 = (x, y, z, a, b, c, turn, tilt, roll) => new V.Matrix4().compose(new V.Vector3(x, y, z), new V.Quaternion().setFromEuler(new V.Euler(roll, turn, tilt, 'YZX')), new V.Vector3(a, b, c));
          const part = k => { if (read[k]) return read[k]; const a = KIT[k], p = raw(a.p, Int16Array); return read[k] = { p: Float32Array.from(p, v => v / 32767 * a.m), n: raw(a.n, Int8Array), k: raw(a.k, Uint8Array), x: raw(a.x, Uint8Array), s: raw(a.s, Uint8Array), i: raw(a.i, Uint16Array) }; };
          const snap = list => {
            const pos = [], nor = [], ink = [], fx = [], ix = [], q = new V.Vector3(), N = new V.Matrix3();
            for (const [k, paint = [], x = 0, y = 0, z = 0, size = 1, turn = 0, tilt = 0, roll = 0] of list) {
              const a = part(k), m = put3(x, y, z, ...(Array.isArray(size) ? size : [size]), ...(Array.isArray(size) ? [] : [size, size]), turn, tilt, roll), from = pos.length / 3, c = paint.map(v => new V.Color(v)); N.getNormalMatrix(m);
              for (let i = 0; i < a.s.length; i++) {
                q.set(a.p[i * 3], a.p[i * 3 + 1], a.p[i * 3 + 2]).applyMatrix4(m); pos.push(q.x, q.y, q.z); q.set(a.n[i * 3], a.n[i * 3 + 1], a.n[i * 3 + 2]).applyMatrix3(N).normalize(); nor.push(q.x, q.y, q.z);
                const t = a.s[i] ? c[a.s[i] - 1] || c[0] : null, v = j => a.k[i * 4 + j] / 255; ink.push(v(0) * (t ? t.r : 1), v(1) * (t ? t.g : 1), v(2) * (t ? t.b : 1), v(3)); fx.push(a.x[i] / 255, 0, .5, .3);
              }
              for (const i of a.i) ix.push(from + i);
            }
            const g = new V.BufferGeometry(); let far = 0; for (const [name, a, n] of [['position', pos, 3], ['normal', nor, 3], ['ink', ink, 4], ['fx', fx, 4]]) g.setAttribute(name, new V.Float32BufferAttribute(a, n)); g.setIndex(ix);
            for (let i = 0; i < pos.length; i += 3) far = Math.max(far, Math.hypot(pos[i], pos[i + 1], pos[i + 2])); g.reach = far + .5; return g;
          };
          const built = (name, list) => { ART[name] = { make: () => snap(list()) }; SWAY[name] = 0; };
          // Boats and ships, in a few colours each
          [['dinghy', C.mustard, C.cream], ['dinghy2', C.cream, C.coral], ['dinghy3', C.teal, C.cream]].forEach(([k, a, b]) => built(k, () => [['hull_s', [a, b]], ['lamp', [], .78, .3, 0, .62]]));
          const tyres = [-.62, -.05, .5].flatMap(x => [-1, 1].map(s => ['tyre', [], x, .22, s * (x > .3 ? .59 : .615)]));
          [['boat', C.cream, C.mustard, C.teal, C.mustard], ['boat2', C.navy, C.cream, C.coral, C.mustard], ['boat3', C.jade, C.cream, C.mustard, C.coral]].forEach(([k, a, b, roof, pipe]) => built(k, () => [['hull_m', [a, b]], ['cabin', [C.cream, roof], -.3, .3, 0], ['funnel', [pipe], -.52, 1.0, 0], ['mast', [], .62, .34, 0], ['crate', [C.mustard, C.wood], .52, .38, .2], ['crate', [C.teal, C.cream], .36, .38, -.22, .85, .4], ...tyres]));
          [['yacht', C.cream, C.navy, C.cream, C.coral], ['yacht2', C.cream, C.red, C.cream, C.mustard]].forEach(([k, a, b, s1, s2]) => built(k, () => [['hull_l', [a, b], 0, 0, 0, [.95, .85, .9]], ['sail', [s1, s2], .05, .26, 0], ['cabin', [C.cream, b], -.42, .2, 0, [.5, .42, .62]], ['lamp', [], -1.02, .3, 0, .6]]));
          const cargo = (a, b, load, bridge = C.cream) => [['hull_l', [a, b]], ['bridge', [bridge], -.96, .3, 0, .9], ['funnel', [C.mustard], -1.1, 1.0, 0, .8], ...load.map((c, i) => ['container', [c], -.46 + Math.floor(i / 2) % 3 * .44, .28 + Math.floor(i / 6) * .33, i % 2 ? .19 : -.19, [.68, 1, 1.05]]), ['mast', [], 1.02, .42, 0, .7]];
          built('ship', () => cargo(C.navy, C.cream, [C.coral, C.mustard, C.jade, C.cream, C.sky, C.coral, C.teal, C.mustard]));
          built('ship2', () => cargo(C.charcoal, C.mustard, [C.jade, C.sky, C.coral, C.mustard, C.cream, C.navy, C.jade]));
          built('wreck', () => [...cargo(C.rust, C.wood, [C.rust, C.wood], C.stone), ['crate', [C.wood, C.rust], .5, .28, .1, 1.2, .5]]);
          built('raft', () => [['float_square', [C.wood], 0, .06, 0, [.92, .5, .92]], ['crate', [C.mustard, C.wood], -.35, .16, .2, 1.7, .2], ['crate', [C.coral, C.cream], .3, .16, -.25, 1.4, .6], ['lamp', [], .7, .16, .45, 1.2]]);
          // A floating port: a deck with a crane, containers and a little office
          built('port', () => [['float_square', [C.mustard]], ['crane', [C.coral], -.25, .22, .42, 1.05, 0], ...[C.navy, C.jade, C.mustard, C.sky, C.cream, C.coral, C.teal].map((c, i) => ['container', [c], -.55 + (i % 3) * .56, .22 + Math.floor(i / 3) * .33, i % 2 ? -.12 : -.16, [.85, 1, .95]]), ['house', [C.cream, C.teal], .58, .22, .36, .62], ...[-.8, .8].flatMap(x => [-.6, .6].map(z => ['lamp', [], x, .22, z, .95]))]);
          // The three floating cities, told apart by their crown: a wheel, sails, a bell
          const city = (crown, a, b, roof, top) => () => { const list = [['float_round', [a, '#86b98a'], 0, 0, 0, 1.02], [crown, [a, b], 0, .5, 0, top], ['float_round', [b, C.stone], 0, .33, 0, [.44, .55, .44]]];
            for (let i = 0; i < 9; i++) { const t = i / 9 * 6.283 + .2, r = .60, h = .55 + .32 * Math.abs(Math.sin(i * 2.4)); list.push(['block', [[C.cream, C.sky, C.stone][i % 3], roof], Math.cos(t) * r, .27, Math.sin(t) * r, [.62, h, .62], -t]); }
            for (let i = 0; i < 9; i++) { const t = (i + .5) / 9 * 6.283 + .2, r = .83; list.push(['house', [[C.cream, C.coral, C.mustard][i % 3], roof], Math.cos(t) * r, .27, Math.sin(t) * r, .27, -t + 1.57]); if (i % 3 === 0) list.push(['lamp', [], Math.cos(t + .3) * .93, .27, Math.sin(t + .3) * .93, .5]); } return list; };
          built('city', city('crown_wheel', C.teal, C.mustard, C.coral, 1.0)); built('city2', city('crown_sails', C.coral, C.cream, C.teal, .95)); built('city3', city('crown_bell', C.mustard, C.jade, C.navy, .92));
          built('seawall', () => [['wall']]);
          built('cottage', () => [['house', [C.cream, C.coral]]]); built('cottage2', () => [['house', [C.mustard, C.teal]]]); built('cottage3', () => [['house', [C.stone, C.navy]]]);
          make('fish', 1.5, () => [[(() => { const g = ball(16), P = g.attributes.position; for (let i = 0; i < P.count; i++) { const x = P.getX(i); P.setXYZ(i, x * .8, P.getY(i) * .3 * (1 - .25 * x * x) + .3, P.getZ(i) * .3 * (1 - .3 * x)); } return g; })(), '#58d6c4', .35, 1, .2, .5], [new V.ConeGeometry(.34, .55, 4).toNonIndexed().rotateZ(-Math.PI / 2).scale(1, .35, 1).translate(-.95, .3, 0), '#b6fff0', .4, .8, .2, 1], [ball(8), '#fff4c8', .8, 1, 0, .4, put3(.1, .52, 0, .4, .1, .1)]]);
          make('trench', .2, () => { const g = lumpy(26, .08, 2, .3); return [[g, '#33506e', .08, .5, 0, 0, put3(0, .1, 0, 1)], [new V.CircleGeometry(.78, 30).rotateX(-Math.PI / 2), '#0b2f7c', .7, 1, .2, .1, put3(0, .42, 0)], ...[[.3, .2], [-.35, .1], [.05, -.4], [-.1, .45]].map(([x, z], i) => [ball(8), ['#ff9d6b', '#9ff0ff', '#ffd57a', '#c79bff'][i], 1, .8, 0, .5, put3(x, .46, z, .08)])]; });
          make('moon', 0, () => [[new V.SphereGeometry(1, 40, 28), '#dfe6ee', .3, .6], ...[-.5, 0, .5].map(y => [new V.TorusGeometry(Math.sqrt(1 - y * y) * 1.005, .022, 6, 60).rotateX(Math.PI / 2).translate(0, y, 0), '#7fdcff', 1, .8]), ...[0, 1, 2].map(i => [new V.TorusGeometry(1.004, .02, 6, 60).rotateY(i * Math.PI / 3), '#8794a6', .1, .6]), [new V.TorusGeometry(1.5, .07, 8, 72).rotateX(Math.PI / 2 - .35), '#ffb85c', .6, .8], ...[[.5, .55, .66], [-.6, -.2, .76], [.1, -.65, .74]].map(([x, y, z]) => [ball(12), '#9aa8ba', .1, .5, 0, 0, put3(x, y, z, .22, .22, .1)])]);
        }
        for (const [k, a, b] of [['buoy', '#e5301f', '#fff4e2'], ['buoy2', '#f4ae2c', '#3a5f9c']]) make(k, 0, () => { const can = (r1, r2, h, y) => new V.CylinderGeometry(r1, r2, h, 18).toNonIndexed().translate(0, y, 0);
          return [[can(.74, .62, .34, .05), a, .06, .8], [can(.50, .74, .30, .37), a, .06, .8], [can(.40, .50, .24, .64), b, .10, .8], [can(.27, .40, .30, .91), a, .06, .8], [can(.05, .05, .5, 1.28), '#2e3440', 0, .4], [new V.SphereGeometry(.13, 10, 8).toNonIndexed().translate(0, 1.58, 0), '#ffd98a', 1, .6]]; });
        make('barrel', 0, () => { const g = new V.CylinderGeometry(.62, .62, 1.5, 20, 6), P = g.attributes.position; for (let i = 0; i < P.count; i++) { const y = P.getY(i), k = 1 + .2 * (1 - (y / .75) ** 2); P.setXYZ(i, P.getX(i) * k, y, P.getZ(i) * k); }
          return [[g, '#d8893b', .16, .5, 0, 0, put3(0, .3, 0, 1, 1, 1, .4, 0, Math.PI / 2)], ...[-.42, .42].map(z => [new V.TorusGeometry(.72, .055, 8, 26), '#ffe3a1', .4, .8, 0, 0, put3(Math.sin(.4) * z, .3, Math.cos(.4) * z, 1, 1, 1, .4)])]; });
        make('rock', 0, () => [[lumpy(16, .16, 3).toNonIndexed(), '#e6d8cb', .03, .3, 0, 0, put3(0, .25, 0, .95, .72, .85)], [lumpy(12, .16, 8).toNonIndexed(), '#cdbcb2', .03, .3, 0, 0, put3(.55, .12, .5, .45, .4, .42)]]);
