# Job C: Gas

You are working on one part of a small browser game made with three.js: the torn star: stream, spray and ring. You own **src/40-gas.js** and nothing else.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-c
cd endgame-c
git checkout claude/endgame-slice
git checkout -b endgame/c
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: refs/look-2-feast.jpg, refs/starter/3-stream-meets-itself.jpg, and the NASA video https://www.youtube.com/watch?v=85tdoDt1Qh0 at 0:19 to 0:29.

## Where it stands

This is the heart of the slice. The movement is already right: `S.gas` holds up to 14,000 particles and the physics moves them like the video. The starter draws each as one wisp, so the young stream is a flat white blob and the old one falls apart into separate dabs. Make it one burning rope of wool.

## What to build

1. The first two seconds after a tear show texture: gold threads, dark gaps, a hot core. Never a flat white shape. The main cause today is thousands of wisps adding up in one place; make each fainter where they are crowded.
2. The stretched stream stays joined up. When it thins out it becomes long threads along its own direction, not dots. Size and stretch should follow how far apart neighbours are.
3. The crash (gas kind 3) is a wide, soft, smoky fan with fine sparks in it, much bigger and brighter than now, gone in about 5 seconds.
4. The ring (gas kind 2) is thick, bright and woolly, clumpy at first and smoother later.
5. Colour follows `heat`: the star's own colour far out, then gold, then white-hot near the hole. A red giant, a blue star and the green rival must each be recognisable by their gas.
6. Up to five streams at once in stage 3 without turning the screen white.

## Watch out

Do not touch the physics or add particles to it. Write the particle data straight into the arrays you send to the graphics card, with no small arrays per particle: the starter makes three per particle per picture, and that is its slowest part. Test with `?stage=3`.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- Only your own files are changed. `index.html` is not committed.
- Your branch `endgame/c` is pushed. No pull request.
- Your last message says what changed, what is missing, and shows two screenshots.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
