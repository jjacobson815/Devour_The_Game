# Job B: Galaxy

You are working on one part of a small browser game made with three.js: the galaxy around the hole and the sky behind it. You own **src/20-sky.js** and nothing else.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-b
cd endgame-b
git checkout claude/endgame-slice
git checkout -b endgame/b
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: refs/look-1-opening.jpg, refs/look-2-feast.jpg, art/galaxy-home.jpg, art/sky.jpg.

## Where it stands

The starter lays one flat picture under everything, and its small stars sit in an even band. Make it a place with depth.

## What to build

1. Three to five thin layers of the galaxy at slightly different heights, so that turning the camera shows depth. Dark dust lanes pass in front of bright ones.
2. The inner parts turn faster than the outer ones, without the arms ever winding up. The current game solves this with two copies that take turns fading in and out; the hole's disc in `src/30-hole.js` shows how.
3. The small stars follow the arms and thin out, in several brightnesses, a few of them twinkling. No hard outer edge.
4. Colour: cobalt and violet while the hole starves (`S.heat` 0). As it heats up, the inner third turns peach, coral and magenta, as if lit by the disc.
5. `S.left` goes from 1 to 0 in the finale: the arms are drawn inward as long threads and the sky ends almost empty, with only a few far galaxies.
6. As the hole grows the view steps back. The galaxy must feel smaller around you at each stage, not simply grow along with you as it does now.

## Watch out

The galaxy is the background. Stars, gas and the aiming line must stand out from it: keep its brightest part under about half brightness outside the inner third.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- Only your own files are changed. `index.html` is not committed.
- Your branch `endgame/b` is pushed. No pull request.
- Your last message says what changed, what is missing, and shows two screenshots.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
