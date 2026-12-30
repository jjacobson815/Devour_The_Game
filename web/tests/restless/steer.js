// Adapted from the goal selection in far.cjs and tide.cjs at 656dd5f.
// Keep steering independent of disturbances and of the checks below.
window.steer = function(s) {
  const {player:p,boss:b,level}=s, seed=0,lazy=false;
  if (!s.far && !s.tide) return players.clever();
  if (s.far) {
    const pace = () => N.T.BASE_MOVE_SPEED + (p.tier - 1) * N.T.SPEED_PER_TIER_BONUS, far = (a, b) => Math.hypot(a.x - b.x, a.y - b.y), idles = list => list.filter(o => o.state === 'idle');
    const better = (best, to, worth) => worth > best.worth ? { to, worth } : best;
    const goal = { // where to go now
      orbit() {
        const F = s.far; if (p.tier >= 4) { if (s.boss.state !== 'aloft') return s.boss; const B = F.tow.bend; if (B && far(p, B) > 20) return B; const near = idles(F.yard).filter(o => !o.shut).sort((a, b) => far(a, p) - far(b, p))[0]; return B ? near && far(near, p) < 260 ? near : B : F.tow.ships[0].state === 'idle' ? F.tow.ships[0] : near; }
        let best = { worth: 0 }; for (const o of idles(s.objects)) if (!o.shut && o.tier <= p.tier) { const B = o.flight && !lazy && o.flight.bend; best = o.flight && !lazy ? better(best, B || o, o.mass * (B ? idles(o.flight.ships).length : 2) / (far(B || o, p) / pace() + (B ? 1.5 : 3))) : better(best, o, o.mass / (far(o, p) / pace() + .4) * (o.flight ? .3 : 1)); } return best.to;
      },
      star() {
        const K = s.far.kites[0]; if (p.tier >= 4) return K.tied ? N.at((p.x - p.y) * Math.SQRT1_2 < 1000 && Math.abs(p.x + p.y) > 300 ? 1050 : 1230, 0) : s.boss.state === 'vulnerable' ? s.boss : p;
        let best = { worth: 0 }; for (const o of idles(s.objects)) if (!o.shut && !o.reel && o.tier <= p.tier) best = better(best, o, o.mass / (far(o, p) / pace() + .4));
        if (!lazy) for (const K of s.far.kites) if (!K.sun) { let i = K.beads.length; while (i > 0 && K.beads[i - 1].tier <= p.tier) i--; const l = K.beads.slice(i); if (l.length > 1) { const spot = { x: (l[0].x + l[1].x) / 2, y: (l[0].y + l[1].y) / 2 }; best = better(best, spot, l.reduce((m, o) => m + o.mass, 0) / (far(spot, p) / pace() + 1.5)); } } return best.to;
      },
      galaxy() {
        const F = s.far; if (F.lap) return null; if (p.tier >= 4) return F.phase === 'lap' ? F.own.pearl : s.boss;
        let best = { worth: 0 }; for (const o of idles(s.objects)) if (!o.net && o.tier <= p.tier) best = better(best, o, o.mass / (far(o, p) / pace() + (o.ring ? 1.2 : .4)));
        if (!lazy) for (const R of F.rings) if (!(R.rest > 0)) best = better(best, R.pearl, idles(s.objects).filter(o => o.ring === R && o.tier <= p.tier).reduce((m, o) => m + o.mass, 0) / (far(R.pearl, p) / pace() + 2.2)); return best.to;
      }
    }[level];

    return (_,i)=>{if(i%6===0){const to=goal();if(to) players.go(to.x,to.y)}};
  }
  const far = (a, b) => Math.hypot(a.x - b.x, a.y - b.y), at = (d, v) => N.onCoast(d, v);
    const depth = (s, q) => N.onMap(s.tide, s.tide.level, q.x, q.y) - N.onMap(s.tide, s.tide.land, q.x, q.y);
    
  let aim=null,ripe=null;
  const t0=0,v=()=>players.V(s);
  return (_,i)=>{
    const can = o => o.state === 'idle' && !o.shut && !(o.wild && o.quiet) && o.tier <= p.tier + (p.over || 0);
        if (b.state === 'vulnerable') { ripe ??= +(s.timeElapsed - t0).toFixed(1); // to where the moon will be by the time the hole gets there
          let to = b; if (!lazy) for (let t = 0; t < 14; t += .2) { const q = N.moonAt(b.round + b.pace * t / 620); if (far(q, p) < v() * t) { to = q; break; } } N.input.targetWorld = { x: to.x, y: to.y };
        } else if (i % 8 === 0) {
          let best = null, most = 0; for (const o of s.objects) if (can(o)) { const w = lazy ? 1 / (far(o, p) + 1) : o.mass / (far(o, p) / v() + (o.alive ? 2 : .5)) * (o === aim ? 1.3 : 1); if (w > most) { most = w; best = o; } }
          aim = best; let to = best;
          if (!lazy) { // bring water to what lies stranded, when that promises more
            const L = N.COAST.lagoons.map((q, k) => ({ k, spot: at(18, q.at[1] + 10), left: s.objects.filter(o => o.kind === 'boat' && o.fleet === k && o.state === 'idle') })).filter(q => q.left.length), I = N.COAST.inlets.map((path, k) => ({ path, left: s.objects.filter(o => o.inlet === k && o.state === 'idle') })).filter(q => q.left.length);
            const go = []; if (p.tier >= 2) for (const q of L) if (q.left.every(o => o.shut)) go.push({ spot: q.spot, worth: q.left.reduce((m, o) => m + o.mass, 0) / (far(q.spot, p) / v() + 5) });
            if (p.tier >= 3) for (const q of I) if (q.left.some(o => o.shut)) { let spot = null; for (let t = 0; t <= 1; t += .04) { const n = q.path.length - 1, j = Math.min(n - 1, Math.floor(t * n)), f = t * n - j, w = at(q.path[j][0] + (q.path[j + 1][0] - q.path[j][0]) * f, q.path[j][1] + (q.path[j + 1][1] - q.path[j][1]) * f); if (!spot || depth(s, w) > 1) spot = w; else break; } go.push({ spot, worth: q.left.reduce((m, o) => m + o.mass, 0) / (far(spot, p) / v() + 8) }); }
            if (p.tier >= 4) for (const m of s.tide.mouths) if (!m.open && m.o.state === 'idle') { const spot = at(...m.at(-20)); go.push({ spot, worth: !s.tide.freed && p.mass >= s.steps[4] ? 1e9 / (far(spot, p) + 1) : m.o.mass / (far(spot, p) / v() + 3) }); } // draw its sea over the sill to a city on the sand
            for (const g of go) if (g.worth > most) { most = g.worth; to = g.spot; }
          }
          if (to) { const e = 0, dx = to.x - p.x, dy = to.y - p.y; N.input.targetWorld = { x: p.x + dx - dy * e, y: p.y + dy + dx * e }; }
        }

  };
};
