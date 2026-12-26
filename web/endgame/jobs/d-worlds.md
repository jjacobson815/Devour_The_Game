# Job D: Worlds

You are working on one part of a small browser game made with three.js: every star and world before it is torn. You own **src/50-bodies.js** and nothing else.

## Set up

```
git clone https://github.com/jjacobson815/Devour_The_Game endgame-d
cd endgame-d
git checkout claude/endgame-slice
git checkout -b endgame/d
python web/endgame/pack.py        # needs: pip install numpy
node web/endgame/tests/check.cjs  # needs: npm i --no-save playwright && npx playwright install chromium
```

If you already have a checkout, use a new worktree of it instead of a clone. Paths below are inside `web/endgame/`.

Read first: `PLAN.md` (all of it, the rules at the end bind you), the comments in `src/00-core.js` and at the top of `src/10-sim.js`, and your own file. Then look at: refs/models.jpg, refs/look-1-opening.jpg, and the video at 0:13 to 0:17 for the squeeze.

## Where it stands

The starter shows textured balls that turn slowly. Make each one something you want to eat.

## What to build

1. Stars boil: two layers of the surface texture slide over each other, the rim glows, and a soft halo with a few slow loops of fire surrounds them. The red giant swells and sinks slowly; the blue star is small, sharp and restless.
2. The squeeze: `b.stretch` runs from 0 to 1 on the way in. The body becomes a lemon with one point toward the hole and one away, and in the last third thin threads of gas already leave both points.
3. The rocky planet arrives whole and breaks: its 13 pieces move apart along their own centres as `b.stretch` passes 0.5, molten insides showing, and tumble along for about 1.5 seconds after `tear` while they fade into the gas.
4. The ocean world is the whole Deep Sea level seen from outside: ice, dark water, glowing green vents. It should make a player who came from there smile.
5. The ring habitat's lit windows go out one after another on the way in.
6. Light comes from the hole's disc when it burns (`S.heat`), and from nowhere much when it doesn't.

## Watch out

`kind === 'rival'` belongs to job G; skip it as the starter does. A torn body stays in `S.bodies` with `state: 'torn'` for 1.5 seconds so you can finish its last moments. Remove what you made when a body is gone.

## Done when

- Every numbered point above works, and you have seen it in a screenshot or heard it (say which you could not check).
- `check.cjs` says ALL OK and the page shows no errors.
- Only your own files are changed. `index.html` is not committed.
- Your branch `endgame/d` is pushed. No pull request.
- Your last message says what changed, what is missing, and shows two screenshots.

Work step by step in the order given, and commit after each point. If something stays broken after two honest tries, leave the starter's version of it in place, say so, and go on.
