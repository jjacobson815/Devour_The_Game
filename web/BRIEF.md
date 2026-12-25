# Build brief: one deep-sea level

Jerry chose the trimmed plan on 2026-12-24: build one new level after Capillary Reef, play it, and only then decide what comes next. Accretion is now a calm black-hole swallowing game in the browser. The Godot game in `Game/` is the old direction; leave it alone, but use its models.

## What is here

- `src.html`: the whole game except the models. `pack.py` adds the models and floor from `Game/assets/` and writes `index.html`.
- `capillary-reef-approved.html`: the version Jerry approved. Never edit it. It is the reference for "movement feels identical".
- `tests/play.cjs`: a scripted player. Capillary Reef takes it 40 seconds.
- Full audit: https://claude.ai/artifact/ALAy7soA7Tk4pspkqqGbec. Neon's longer plan is background only; where it differs from this brief, this brief wins.

## Build this

1. **Ending the reef.** Swallowing the reef's boss no longer ends the game. The view pulls out until the whole reef is a speck, and the deep sea fades in around it. No loading screen or cutscene, and a click skips it. A plain "Reef / Deep sea" choice lets Jerry jump straight to either level.
2. **The deep-sea level.** You are small again, because this is a much bigger place, and the first things you eat should make that obvious (a tiny reef drifting by is a good first bite). Same board size, zoom, four sizes, HUD and controls as the reef.
3. **Currents, the one new idea.** Two or three glowing streams carry food along closed loops. They never move the player. Waiting downstream and crossing between streams should both work.
4. **A boss that isn't the reef's.** The reef already uses the Abyssal Behemoth model, so use a giant `stinging_siphonophore`. Its anchors are spread around the board, at least two of them riding the currents. Same rule as today: eat the anchors, reach size 4, swallow it whole. It never attacks.
5. **Sound.** A deeper variation of the existing generated sounds.

Models are in `Game/assets/tier2/models/`: krill a to c, pyrite, corals a to c, isopod, siphonophore, vent smoker, basalt columns, whale-bone arch, crinoid garden, barnacles, ammonite, sunken probe, brine fall, tentacle. Look at them before choosing. No new models are needed.

## Rules that don't bend

- Movement stays exactly as it is. No walls, gates, knockback, stuns or death. The hole keeps gliding over things it can't eat yet.
- No forced timer. The existing timer switch stays off by default.
- The warp stays as strong as it is.
- Leave out ranks, perks, badges, themes, a codex, save codes and a rewrite in another language or framework. Restructure only what a second level needs.
- The floor must be a mid-tone with visible texture. `#2a4452` is a starting point. Neon's near-black floor hides both the hole and the warp.
- Don't use bright red for food. Red means it shrinks you.

## Traps

- The renderer draws at most 90 of each model and 260 floor marks and silently skips the rest. The reef already starts near 253 marks. Raise the caps and log a warning when one is hit.
- The rules know one boss, and eating it wins. The transition and a second boss both need that changed.
- The spawner gives up quietly when it runs out of room: the reef gets 5 size-4 foods, not the 11 its code asks for. Check what really gets placed.
- Food in a current must stay reachable. There must always be enough food left to reach the next size, even after hitting viruses.
- `containment_drone` (11,904 triangles) and the Behemoth (14,216) are too heavy for crowds.

## Done when

- `node web/tests/play.cjs` still gives 40 seconds for the reef, and a run of the deep sea finishes with no errors. Extend the script to cover both levels.
- Screenshots of the start, a current, size 3, the boss and the transition have been looked at, on a desktop and a phone-sized window. Food, hazards and the hole all stand out from the floor.
- The real test is Jerry playing it: movement feels the same, the deep sea feels bigger and different, and they want to see the next place. Length is tuned after that, not before.

## Working

Work on the branch `claude/web-deep-sea`, in its own git worktree, because other sessions may be using the main checkout. Commit `web/index.html` with each working version so it can be opened straight away. Push to this branch when something is playable. Don't merge to main or open a pull request; Jerry plays it first. The C# build and Godot checks in `AGENTS.md` don't apply to `web/`. Keep it lean on usage: no subagents or swarms.
