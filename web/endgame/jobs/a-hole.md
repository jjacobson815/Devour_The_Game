# Job A: Hole

You are working on one part of a small browser game made with three.js: the black hole itself. You own **src/30-hole.js** and nothing else.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-a
cd endgame-a
git checkout claude/endgame-slice
git checkout -b endgame/a
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: refs/look-3-finale.jpg, refs/look-1-opening.jpg, refs/starter/4-ring.jpg.

## Where it stands

The starter draws a black ball, a flat disc and a cheap bend of the finished picture. It reads as a ball lying on a plate. Make it read as a hole in space.

## What to build

1. The far side of the disc must arch up over the top of the black circle, with a thinner arc under it, as in look-3. Do it for real: in the full-screen pass, bend each pixel's line of sight round the hole in small steps and work out where it crosses the disc's plane. Up to 24 steps, only for pixels within about 8 hole radii on screen; the rest keep the cheap bend, with no visible seam between the two.
2. The stars and the galaxy behind must smear into arcs close to the edge, and lie still far away.
3. The side of the disc turning toward the viewer is brighter and slightly bluer; the other side is dimmer and redder.
4. `S.heat` runs from 0 (a hair-thin amber ring, almost nothing else, look-1) to 1 (blinding white-gold inside, coral and magenta outside, look-3). Both ends and the middle must look good.
5. On `shock` a bright patch starts at that spot and is carried round the disc, fading within about 3 seconds. On `gulp` the ring of light gives one short pulse.
6. The black stays exactly black, and gas passing in front of the hole must still be seen in front of it.

## Watch out

Keep `EG.paint` as the only place the picture reaches the screen. The gas is drawn into the picture before your pass, so your bend also bends it: check that the stream still meets the hole's edge.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- Only your own files are changed. `index.html` is not committed.
- Your branch `endgame/a` is pushed. No pull request.
- Your last message says what changed, what is missing, and shows two screenshots.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
