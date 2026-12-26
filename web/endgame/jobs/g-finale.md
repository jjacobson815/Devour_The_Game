# Job G: Finale

You are working on one part of a small browser game made with three.js: the rival galaxy, the merger and the quasar. You own **src/80-finale.js** and nothing else.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-g
cd endgame-g
git checkout claude/endgame-slice
git checkout -b endgame/g
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: refs/look-3-finale.jpg, art/galaxy-rival.jpg, refs/starter/6a-rival.jpg, refs/starter/6-quasar.jpg.

## Where it stands

The starter slides a flat green picture in, then fades in two thin beams. This is the last thing the player ever sees in Accretion. Make it worth the whole journey.

## What to build

1. The rival is a galaxy of its own: tilted a little against yours, turning, with its own black hole and thin ring of light. As it comes nearer, both galaxies pull long tails out of each other.
2. It is tugged like any star (it is a body of kind 'rival'), but takes two or three passes: let it swing by at least once and lose some of its arms before the final pass.
3. The merger, about 6 seconds: the two holes circle each other faster and faster, all sound and movement stop for half a second, then one ring-shaped ripple runs outward through everything and bends the picture as it passes.
4. The quasar, about 12 seconds: the disc flares up, two jets shoot out, narrow and blue-white with knots racing along them, and the rest of the galaxy is dragged in as `S.left` goes to 0.
5. The last picture: the view drifts back slowly until the quasar is one bright star in the dark. Hold it for 5 seconds, then phase 'end'. It must match look-3 at its height.
6. Everything works whether the rival was torn or swallowed whole.

## Watch out

The physics tears the rival when it passes closer than `EG.KIND.rival.tear` hole radii (now 7). You may change that number while the game runs: keep it at 3 for the first passes so it swings by, then raise it to 7 for the last one. You write `S.left`, `S.view.dist` from 'rival' on, and the phases 'quasar' and 'end'. For the ripple use a ring of refracting triangles, or write what you need from job A in `jobs/needs/g.md`. Test with `?stage=4`.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- Only your own files are changed. `index.html` is not committed.
- Your branch `endgame/g` is pushed. No pull request.
- Your last message says what changed, what is missing, and shows two screenshots.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
