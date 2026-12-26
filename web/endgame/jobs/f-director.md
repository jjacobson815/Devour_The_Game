# Job F: Director

You are working on one part of a small browser game made with three.js: what happens when: opening, pacing, camera. You own **src/70-director.js** and nothing else.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-f
cd endgame-f
git checkout claude/endgame-slice
git checkout -b endgame/f
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: PLAN.md (the four stages), refs/look-1-opening.jpg.

## Where it stands

The starter drops all bodies in at once and jumps straight into play. Give it a beginning and a rhythm.

## What to build

1. The opening, 10 seconds, any click skips it: start on the Deep Sea seen from its last moment, fall back until it is a marble, then until the galaxy fills the view and you see what you have become. Then hand over to `play`.
2. Bodies drift in one or two at a time from the edge and settle into their orbits. Always 3 to 6 on screen, never two in the same place, at least one easy one (red giant or yellow star) within reach.
3. Each stage brings one new thing first, alone, so that it is noticed: Waking the yellow star, Feeding the red giant and later the ring habitat, Devouring two stars close together.
4. Between stages take 3 to 4 seconds: the view steps back, the hole swells, the next bodies appear. Play goes on meanwhile.
5. During a kill the camera leans in gently (about 12 percent closer), and eases back. It never moves while the player is holding something.
6. A good player needs 4 to 6 minutes to the merger, a clumsy one under 9. Tune `need` and the food per body for that. Never let the food run out.

## Watch out

You write `S.phase` ('opening', 'play', 'rival'), `S.stage`, `S.stageName`, `S.need` and `S.view.dist`. From 'rival' on the finale takes over `S.view.dist` and the phase. `EG.addBody(kind, distance, angle)` puts a body on a round orbit. Keep `?stage=N` working, and keep the opening skipped when `?frozen` is set, because the check script needs both.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- Only your own files are changed. `index.html` is not committed.
- Your branch `endgame/f` is pushed. No pull request.
- Your last message says what changed, what is missing, and shows two screenshots.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
