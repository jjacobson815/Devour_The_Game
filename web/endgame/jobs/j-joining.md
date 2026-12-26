# Job J: Joining

You are working on one part of a small browser game made with three.js: the finished slice. You own **src/00-core.js, src/10-sim.js, page.html, pack.py, tests/, index.html, and any file after its job is finished**.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-j
cd endgame-j
git checkout claude/endgame-slice
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: all of refs/, and PLAN.md.

## Where it stands

Start when A to I have pushed their branches, or with those that are ready. The starter stands in for anything missing.

## What to build

1. Merge `endgame/a` to `endgame/i` into `claude/endgame-slice` one at a time, running pack.py and check.cjs after each. Each branch should only contain its own files; if one does not, take only its own files.
2. Read every `jobs/needs/*.md` and settle each: do it, or write one line on why not.
3. Play it from start to end with a real mouse, and once in a phone-sized window. Fix what clashes: brightness of gas against disc, camera of director against finale, words over the picture.
4. Measure on Jerry's PC with nothing else running: 40 pictures a second or more in stage 3 in a 1600 by 900 window. If it is slower, lower the drawing sharpness first, then the number of wisps.
5. Extend check.cjs with one check for each new rule. Keep its run under a minute.
6. Commit `index.html`, push, and give Jerry the file with five screenshots: opening, a tear, stage 3, the rival, the quasar.

## Watch out

Do not merge into main or into `claude/max-accretion`, and open no pull request. This is a one-off: Jerry decides what to take from it into the real game.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- `claude/endgame-slice` is pushed with a fresh `index.html`.
- Your last message lists what was left out and why.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
