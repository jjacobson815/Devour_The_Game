// JOB F: what happens when. STARTER VERSION: four stages, each with its own sky of things to eat.
EG.part('director', {
  // what drifts in at each stage, how far out (hole radii); mass needed; how big the hole is at the end of it
  STAGES: [null,
    { name: 'Waking', need: 32, mu: [1, 1.5], put: [['ocean', 9], ['comet', 12], ['yellow', 14], ['giant', 17], ['yellow', 20]] },
    { name: 'Feeding', need: 62, mu: [1.5, 2.4], put: [['red', 15], ['yellow', 12], ['ringworld', 18], ['blue', 21], ['rock', 10]] },
    { name: 'Devouring', need: 110, mu: [2.4, 4], put: [['blue', 13], ['red', 17], ['yellow', 11], ['red', 22], ['blue', 19], ['yellow', 15]] },
    { name: 'The Rival', need: 40, mu: [4, 5], put: [['rival', 19]] }],
  init(S) { EG.grown = s => { const G = this.STAGES[s.stage]; return EG.mix(G.mu[0], G.mu[1], EG.soft(0, 1, s.fed / s.need)); }; this.rnd = EG.rng(S.seed + 50); this.enter(S, S.stage); S.mu = this.STAGES[S.stage].mu[0]; S.bodies.length = 0; this.fill(S); if (S.stage < 4) this.phase(S, 'play'); }, // straight into play: the opening scene is yours to make
  phase(S, p) { S.phase = p; EG.emit('phase', { name: p }); },
  enter(S, n) { S.stage = n; S.fed = 0; S.need = this.STAGES[n].need; S.stageName = this.STAGES[n].name; EG.emit('stage', { n }); if (n === 4) this.phase(S, 'rival'); },
  fill(S) { this.STAGES[S.stage].put.forEach(([k, at], i) => EG.addBody(k, at, i * 2.4 + 1 + this.rnd() * .6)); },
  step(S, dt) {
    if (S.phase === 'rival') S.view.dist += (40 - S.view.dist) * dt * .8; // step back to take in both galaxies
    if (S.phase !== 'play') return;
    if (S.fed >= S.need) { this.enter(S, S.stage + 1); this.fill(S); return; }
    if (S.bodies.length < 4) { const put = this.STAGES[S.stage].put, [k, at] = put[Math.floor(this.rnd() * put.length)]; EG.addBody(k, at + 6, this.rnd() * 6.3); } // never run out of food
  }
});
