      // THE LONGER REEF. A few models made here from simple shapes, in the same form as the painted ones, so that they bend, tear and glow like them.
      // A part: shape, colour, glow, gloss, clearness, sway, and where it goes
      const made = parts => {
        const pos = [], nor = [], ink = [], fx = [], ix = [], q = new V.Vector3(), c = new V.Color();
        for (const [g, color, glow = 0, gloss = .5, clear = 0, sway = 0, m] of parts) {
          if (m) g.applyMatrix4(m); g.computeVertexNormals(); const n = pos.length / 3, P = g.attributes.position, N = g.attributes.normal; c.set(color);
          for (let i = 0; i < P.count; i++) { pos.push(P.getX(i), P.getY(i), P.getZ(i)); nor.push(N.getX(i), N.getY(i), N.getZ(i)); ink.push(c.r, c.g, c.b, glow); fx.push(gloss, clear, .5 + sway * .5, .3); }
          if (g.index) for (let i = 0; i < g.index.count; i++) ix.push(n + g.index.getX(i)); else for (let i = 0; i < P.count; i++) ix.push(n + i);
        }
        const g = new V.BufferGeometry(); let far = 0; for (const [name, a, size] of [['position', pos, 3], ['normal', nor, 3], ['ink', ink, 4], ['fx', fx, 4]]) g.setAttribute(name, new V.Float32BufferAttribute(a, size)); g.setIndex(ix);
        for (let i = 0; i < pos.length; i += 3) far = Math.max(far, q.set(pos[i], pos[i + 1], pos[i + 2]).length()); g.reach = far + .5; return g;
      };
      const move = (x, y, z, sx = 1, sy = sx, sz = sx) => new V.Matrix4().makeTranslation(x, y, z).multiply(new V.Matrix4().makeScale(sx, sy, sz));
      { // half a shell: a ribbed bowl, its ribs running out from the hinge at x = -1
        const half = up => { const g = new V.SphereGeometry(1, 40, 12, 0, Math.PI * 2, up ? 0 : Math.PI / 2, Math.PI / 2), P = g.attributes.position; for (let i = 0; i < P.count; i++) { const x = P.getX(i), y = P.getY(i), z = P.getZ(i), rib = 1 + .07 * Math.cos(Math.atan2(z, x + 1.05) * 20) * Math.min(1, x + 1); P.setXYZ(i, x * (x > 0 ? rib : 1), y * rib, z * rib * 1.08); } return g; };
        const dish = () => new V.CircleGeometry(.93, 32).rotateX(-Math.PI / 2);
        ART.clamLow = { make: () => made([[new V.SphereGeometry(.3, 14, 10), '#5e3f8a', .05, .6, 0, 0, move(-1, .42, 0, 1, .8, 1.7)], [half(false), '#7d57ad', .05, .7, 0, 0, move(0, .42, 0, 1, .42, 1)], [dish(), '#f7c6dd', .22, .9, 0, 0, move(0, .4, 0)]]) };
        ART.clamTop = { make: () => made([[half(true), '#9a72cc', .05, .8, 0, 0, move(1, 0, 0, 1, .46, 1)], [dish().rotateX(Math.PI), '#ff9fd0', .75, .9, 0, 0, move(1, .02, 0)]]) };
        ART.clam = { make: () => made([[half(false), '#7d57ad', .05, .7, 0, 0, move(0, .42, 0, 1, .42, 1)], [half(true), '#9a72cc', .05, .8, 0, 0, move(0, .42, 0, 1, .46, 1)]]) };
        ART.pearl = { make: () => made([[new V.SphereGeometry(1, 24, 18), '#fff0cf', .55, 1, .3, 0, move(0, 1.15, 0)]]) };
        const arms = Array.from({ length: 7 }, (_, i) => { const a = i / 7 * Math.PI * 2; return [new V.CylinderGeometry(.05, .02, 1.1, 6, 4), '#c8f6ff', .5, .4, .4, .8, move(Math.cos(a) * .55, .5, Math.sin(a) * .55)]; });
        ART.lamp = { make: () => made([[new V.SphereGeometry(1, 28, 12, 0, Math.PI * 2, 0, Math.PI * .56), '#4fc4ea', .3, .9, .75, .25, move(0, 1, 0, 1, .85, 1)], [new V.SphereGeometry(.42, 16, 12), '#fff2b8', 1, .5, 0, .25, move(0, 1.3, 0)], ...arms]) };
        // the burrower: a plump striped body, a drill for a nose and two broad claws; the centipede: plates with a pair of legs each, and a head with feelers and jaws
        const at = (x, y, z, sx, sy, sz, turn = 0, tilt = 0) => new V.Matrix4().compose(new V.Vector3(x, y, z), new V.Quaternion().setFromEuler(new V.Euler(0, turn, tilt)), new V.Vector3(sx, sy, sz)), ball = () => new V.SphereGeometry(1, 20, 14), rod = () => new V.CylinderGeometry(.5, .25, 1, 7), both = f => [-1, 1].flatMap(f);
        ART.mole = { make: () => made([[ball(), '#ff8a3d', .12, .5, 0, .1, at(-.1, .62, 0, .95, .6, .66)], ...[-.6, -.2, .2].map(x => [new V.TorusGeometry(1, .1, 8, 26).rotateY(Math.PI / 2), '#ffe0a8', .25, .5, 0, .1, at(x - .1, .62, 0, 1.1, .6 * Math.sqrt(1 - x * x), .67 * Math.sqrt(1 - x * x))]),
          [new V.ConeGeometry(.34, .95, 14).rotateZ(-Math.PI / 2), '#f6f0e0', .2, 1, 0, .1, at(1.15, .55, 0, 1, 1, 1)], ...both(k => [[ball(), '#c2501f', .05, .7, 0, .5, at(.55, .28, k * .82, .42, .16, .28, -k * .5)], [ball(), '#1b0d14', 0, 1, 0, .1, at(.62, .92, k * .28, .12, .12, .12)]])]) };
        const plate = (color, long) => [[new V.SphereGeometry(1, 24, 12, 0, Math.PI * 2, 0, Math.PI / 2), color, .16, .85, 0, 0, at(0, .3, 0, long, .62, .82)], [new V.TorusGeometry(1, .09, 8, 26, Math.PI).rotateY(Math.PI / 2), '#ffd27a', .5, .6, 0, 0, at(-long * .45, .3, 0, 1, .56, .74)]];
        ART.link = { make: () => made([...plate('#ff4f2e', .8), ...both(k => [[rod(), '#ffb648', .2, .5, 0, .7, new V.Matrix4().makeTranslation(0, .22, k * 1.02).multiply(new V.Matrix4().makeRotationX(k * 1.05)).multiply(new V.Matrix4().makeScale(.2, .75, .2))]])]) };
        ART.linkHead = { make: () => made([...plate('#ff9a1f', 1), ...both(k => [[ball(), '#fff3b0', 1, 1, 0, 0, at(.62, .6, k * .36, .17, .17, .17)], [new V.ConeGeometry(.16, .8, 10).rotateZ(-Math.PI / 2), '#fff0d0', .2, 1, 0, .3, at(1.15, .22, k * .32, 1, 1, 1, k * .35)], [rod(), '#ffb648', .3, .5, 0, .9, new V.Matrix4().makeTranslation(1.05, 1.05, k * .5).multiply(new V.Matrix4().makeRotationFromEuler(new V.Euler(k * .5, 0, -.8))).multiply(new V.Matrix4().makeScale(.1, 1.1, .1))]])]) };
      }
