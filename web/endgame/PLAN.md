# Accretion endgame slice: The Galactic Center

A one-off experiment to see where Accretion ends, so the journey there can be designed backwards. It sits outside the think tank and never merges into the game by itself.

- Branch: `claude/endgame-slice` in `jjacobson815/Devour_The_Game`, everything in `web/endgame/`
- Play the rough starter: https://claude.ai/artifact/XTtTdZRTNcRs1z3hmuBVvN
- Finished when: Jerry can play from the first star to the quasar in 4 to 6 minutes and it looks close to the three target pictures in `refs/`

## What the player does

You are a supermassive black hole. You no longer travel: the galaxy comes to you.

1. **Hold** a star. Your pull slows it, and a line shows where it would go.
2. **Let go** when the line turns gold. The star swings in close and is torn apart.
3. **Let go too late** (red line) and it drops straight in, swallowed whole, for about half the food and no show.
4. Eat enough and you grow. The view steps back and bigger things drift in.

There is no timer, no damage and no way to lose.

## What a kill looks like (the NASA video)

The video is NASA's *TESS Catches its First Star-destroying Black Hole* (0:13 to 0:29 and 1:23 to 1:36). Its six beats, all already happening in the starter's physics:

| Beat | What you see |
| --- | --- |
| 1. Squeeze | The round star is pulled into a lemon, points toward and away from the hole |
| 2. Tear | Just past its closest point it comes apart into a short bright arc |
| 3. Stream | The arc draws out into one long woolly rope; the far end escapes for good |
| 4. Curl | The near end whips round the hole |
| 5. Crash | The rope runs into itself on one side and throws out a wide fan of spray |
| 6. Ring | The rest settles into a thick glowing ring that slowly drains into the hole |

Jerry's picture sets the colours: peach, coral and cream inside, magenta and violet in the middle, cobalt blue outside.

## The four stages

| Stage | What drifts in | Hole's size | Feeling |
| --- | --- | --- | --- |
| Waking | The whole Deep Sea as a marble, a comet, a ringed giant, yellow stars | 1 to 1.5 | Starving, dim, quiet |
| Feeding | Red giant, blue star, a breaking planet, a star with a ring somebody built | 1.5 to 2.4 | The disc stays lit |
| Devouring | Several stars at once; streams cross | 2.4 to 4 | Blazing, greedy |
| The Rival | A green galaxy with its own black hole. Tug it in the same way. The two merge | 4 to 5 | Awe, then silence |

Ending: the hole becomes a quasar, two jets light up, the last blue arms are dragged in, and the sky is almost empty.

## Already done

- **Physics** (`src/10-sim.js`): orbits, the tug, the tear, the crash, the ring, feeding. Tested.
- **Pictures** (Google Flow, 0 credits): 3 targets in `refs/`, 8 textures in `art/`. The Flow project is called "Accretion endgame".
- **Models** (Blender, `art/models/`): ocean world, planet in 13 pieces, comet, ring habitat, planet rings. `tools/make_models.py` rebuilds them.
- **A rough starter for every part**, so the page plays from start to end today and every agent sees its work in place from minute one.
- **`tests/check.cjs`**: plays it by script, checks the rules, saves nine pictures. A simple scripted player reaches the merger in about 5 minutes.

## The jobs

Nine jobs run at the same time. Each owns its own files and nobody else touches them, so there is nothing to merge by hand. Job J joins them at the end.

| Job | Owns | Makes | Suggested agent |
| --- | --- | --- | --- |
| A Hole | `src/30-hole.js` | Light bending, the disc arching over the top, brightness | Sonnet |
| B Galaxy | `src/20-sky.js` | A galaxy with depth that is slowly used up | Helium |
| C Gas | `src/40-gas.js` | The woolly stream, the spray, the ring | Sonnet |
| D Worlds | `src/50-bodies.js` | Stars, planets, the squeeze, the planet breaking | Helium |
| E Hand | `src/60-play.js` | Mouse and touch, the aiming line | Sol |
| F Director | `src/70-director.js` | Opening, pacing, camera, what drifts in | Sol |
| G Finale | `src/80-finale.js` | Rival galaxy, merger, quasar, last picture | Sonnet |
| H Words | `src/85-hud.js`, `hud.css` | Labels, hints, size bar, end screen | Helium |
| I Sound | `src/90-sound.js` | Everything you hear, generated in the browser | Sol |
| J Joining | everything else, after A to I | Merge, fix, tune, publish-ready page | Sonnet, or Opus if it gets stuck |

The agent column is a suggestion from the kind of work, not from a test. Any of them can take any job.

**If you only want to run three at first:** C, A and G. They make most of the difference to the picture.

**On Jerry's PC run at most two at a time.** The rest should run in the cloud (`claude --cloud`, Codex Cloud).

## How the parts fit together

`src/00-core.js` is the contract. Parts never call each other: they read and write the shared state `S` and send events. Its comments say who writes each field. Numbers are in hole radii, so everything looks right at every size.

`page.html` + `hud.css` + `src/*.js` + `art/` → `python web/endgame/pack.py` → `index.html`, one file that opens by itself.

## Rules for every job

1. Start from `claude/endgame-slice`, in your own worktree, on your own branch `endgame/<letter>`, for example `endgame/c`. Leave every other branch and folder alone, `claude-max-run` above all.
2. Change only the files your job owns. If you need something changed elsewhere, write it in `jobs/needs/<letter>.md` and work around it.
3. Never commit `index.html`. It is built, and only job J commits it.
4. three.js r128 from cdnjs, plain scripts, no other libraries, no build tools, nothing loaded from other sites.
5. Keep it smooth on a laptop without a graphics card: your part may add at most 3 ms a picture on Jerry's PC and no more than 2 full-screen passes. Make no new arrays or objects per particle per picture.
6. Read the pictures in `refs/` before you start and judge your own screenshots against them, not against the starter.
7. Run `python web/endgame/pack.py`, then `node web/endgame/tests/check.cjs`. All lines must say ok. Look at the pictures it saves.
8. Finish by pushing your branch. No pull request and no merge. Your last message: what changed, what you could not do, and two screenshots (job I: a description of the sounds).
