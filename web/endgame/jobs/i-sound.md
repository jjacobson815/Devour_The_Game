# Job I: Sound

You are working on one part of a small browser game made with three.js: everything you hear. You own **src/90-sound.js** and nothing else.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-i
cd endgame-i
git checkout claude/endgame-slice
git checkout -b endgame/i
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: PLAN.md (the four stages), and the sound part of web/src.html for how the current game makes its sounds.

## Where it stands

There is no sound yet. All of it is made in the browser with Web Audio; no files.

## What to build

1. A deep drone that is the hole. It gets lower and richer as `S.mu` grows, and brighter with `S.heat`. At the start it is nearly silence.
2. Each kind of body has a voice while you hover or hold it: yellow warm, red low and breathing, blue high and nervous, the ring habitat faintly like machines.
3. Holding raises a tension that settles into a clear chord exactly when the line turns gold, and turns sour when it goes red. A player should be able to let go by ear.
4. The kill, following the six beats: a stretch, a tear, a long rushing fall, a deep thud on the first `shock`, then a glow that dies away.
5. The merger: everything goes silent for half a second, then one rising chirp and a very deep blow. The quasar: a wide, still chord.
6. M mutes, and the choice is remembered if the browser allows it. Volume is modest, with a limiter so that five kills at once do not crackle.

## Watch out

Browsers allow sound only after a click: start on the first pointerdown, and never fail if sound is not available. `shock` comes many times per kill, so react to the first one after each `tear`. At most 24 sound sources at once.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- Only your own files are changed. `index.html` is not committed.
- Your branch `endgame/i` is pushed. No pull request.
- Your last message says what changed, what is missing, and describes what each sound is like.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
