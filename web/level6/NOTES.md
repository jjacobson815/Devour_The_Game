# Three Pale Spots

Open `web/level6/index.html` directly. It needs WebGL and internet for the same three.js r128 CDN as the main game. Click a destination or drag a thumb from anywhere. Tap also sets a waypoint. Start with the sun wearing a bow.

Touch a pearl, then click ahead on the ring or steer along the current. Either direction works. Doubling back unwinds the net. Leaving the lane lets you eat normally and try again. The closing net takes a snapshot of what fits before the hole grows.

## Joining the game

Load `rules.js` as a classic script for `Level6`, or use CommonJS. It has no imports or page access.

- `build(seed = 6)` makes fresh state including `player`, `camera`, `boss`, `objects`, `places` and `streams`. Restart replaces that state.
- Set `s.input.targetWorld` to a board point or `s.input.stick` to a direction of length at most one. Clear the unused input to null. Right is +x−y, up is −x−y.
- `step(s, dt)` advances in place, including movement, growth and the ending. Use seconds at 60 Hz. It already calls `steer(s, vx, vy, speed, dt)` for the guided velocity pair. Apply movement once. `aim(s)` gives a world point or null.
- `s.phase` runs from play through reveal, breath, beats, lap, swallow and specks to done. Only done sets `s.status` to won. The standalone return button opens `../index.html`.

## Tuning and checks

In `T`, speed goes from 100 to 136 units/s. Growth takes 25, 87 and 192 total mass. Currents add 55% for one second beyond the stream. Adjust `PEARL` (29 units), `BAND` (42% of radius) and `SECONDS` for guidance and ending timing.

Run `node web/level6/check.cjs` with Playwright and its Chromium available. It saves local PNGs in `web/level6/output/playwright/`. Import `play(seed, arm)` from that file for a complete scripted run with a miss and retry. Use −1 for left, 1 for right.

The guided mechanic stayed. The scripted run takes about 193 seconds. Human timing, recognition and real phone handling are untested. The solar system and six-armed creature are procedural stand-ins. Main-game transitions and audio are outside this prototype.

## In the game

Joined as the sixth place by `web/far/galaxy.js`; `rules.js` and `draw.js` are put in unchanged by `web/pack.py`. The game version moves the hole 1.6 times faster, to match the other places, and adds the sounds.
