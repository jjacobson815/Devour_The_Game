# Job E: Hand

You are working on one part of a small browser game made with three.js: how it plays: mouse, touch and the aiming line. You own **src/60-play.js** and nothing else.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-e
cd endgame-e
git checkout claude/endgame-slice
git checkout -b endgame/e
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: refs/starter/1-opening.jpg, and the current game web/index.html for how the camera controls should feel.

## Where it stands

The starter works with the mouse, but the line is one pixel thin and phones have no way to turn the view. Make it feel good and impossible to misread.

## What to build

1. The aiming line is a soft ribbon that brightens toward its end, about 6 pixels wide at any zoom. Blue: keeps circling. Gold: will tear. Red: too deep. The change of colour is instant, and readable without colour too, for example by a small mark at the closest point.
2. The band where a star tears shows only while you hold, softly, and lights up once the closest point lies inside it.
3. Holding shows your pull: faint threads of light lean from the star toward the hole, stronger the longer you hold.
4. Picking is generous: at least 44 pixels for a finger, and the nearest body wins. A body that is already falling cannot be picked again by accident.
5. Touch: one finger holds a star; two fingers turn, tilt and zoom. Mouse: right-drag turns and tilts, the wheel zooms, R goes back to the normal view. Jerry likes the right-drag of the current game, so keep its feel.
6. The keyboard works too: Tab goes through the bodies, holding Space tugs, letting go releases.

## Watch out

Do not change what a tug does (`EG.tug`) except its strength, and keep a good release possible after 0.8 to 2.5 seconds of holding for every kind of body. `EG.closest(b)` gives the closest approach.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- Only your own files are changed. `index.html` is not committed.
- Your branch `endgame/e` is pushed. No pull request.
- Your last message says what changed, what is missing, and shows two screenshots.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
