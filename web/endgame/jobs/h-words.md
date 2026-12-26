# Job H: Words

You are working on one part of a small browser game made with three.js: all words and numbers on screen. You own **src/85-hud.js and hud.css** and nothing else.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-h
cd endgame-h
git checkout claude/endgame-slice
git checkout -b endgame/h
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: refs/starter/6a-rival.jpg, and the current game web/index.html for the look of its labels.

## Where it stands

The starter has a bar, a hint and a label. Keep it that quiet, but make it finished.

## What to build

1. Match the current game's panel style (web/src.html), so that this feels like the same game grown up.
2. Hints come one at a time, only when needed, and go for good once done: how to hold, when to let go (after the first too-deep release), how to turn the view, what the rival is. Never more than 12 words.
3. Labels name the body and say what letting go now would do. They never cover the body or leave the screen.
4. A kill shows one small line at the hole, for example 'Red giant, torn: +11'. A gulp says 'Swallowed whole: +6'.
5. The end screen leaves the picture free: words in the lower third, with the time played, stars torn, stars swallowed whole and the longest stream. One button: Again.
6. Works from 360 by 640 pixels to a wide desktop, and in landscape on a phone. Text at least 14 pixels, buttons at least 44. Everything can be hidden with H for clean screenshots.

## Watch out

All elements live inside #hud. Only buttons take clicks: everything else must let the pointer through to the canvas. Touch the page only when a value has changed, not at every picture.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- Only your own files are changed. `index.html` is not committed.
- Your branch `endgame/h` is pushed. No pull request.
- Your last message says what changed, what is missing, and shows two screenshots.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
