# Build brief: free camera and a first taste of depth

Jerry chose this on 2026-12-24: "Camera plus a first taste of depth". Their words for the goal: "I want to subtly deepen interactions, not just with the ground/environment, but with the entities. Also I want the ability to move the camera in all directions (centered on the singularity/hero of course)." Build the three things below, make them playable, and stop. Jerry plays it before anything else is added.

Everything is in `web/src.html` at `e4f16ec` on `claude/web-deep-sea`; line numbers refer to that commit. `web/BRIEF.md` is the previous brief, and its "Rules that don't bend" still apply. Background, only if you need it: https://claude.ai/artifact/X5dmuEXsPiRiL5YAEB4htq

## 1. A camera that circles the black hole (both levels)

Controls:
- Right-drag turns and tilts. The wheel zooms. Q and E turn. R or Home eases back to the normal view. Suppress the right-click menu on the canvas.
- Left click, hold and drag, WASD, arrows and one-finger touch keep steering as today. No on-screen buttons; mention the camera once in the existing hint text.
- Turn: all the way round. Tilt: 20 to 70 degrees. Zoom: 0.75 to 1.6 times today's automatic zoom. Ease all three. These limits are starting guesses, so put them in `TUNING`.
- Two-finger touch controls are out of scope, but a second finger must not disturb steering.

Settled:
- The camera stays orthographic and centred on the hole. At the defaults (45 degrees, 30 degrees, zoom 1) the picture must match today's.
- Turning never changes where the hole is going. Orbit input never writes `input.targetWorld`. Today every mouse button steers (2465), so check `e.button` and track pointers by id.
- A held left button keeps its world target while the camera turns, until that pointer moves. Held keys keep the world direction they had until the set of held keys changes; new presses are relative to the camera.
- The camera is part of the drawing, not the rules. Without WebGL (`!gfx`) it stays fixed and its controls do nothing.

Places that assume the fixed view:
- 1059-1063, 1202, 1396-1403, 1683, 1846-1848: hold the camera target in world coordinates and compute the view direction every frame.
- 1710: the shader's fixed view vector `(.6123724,.5,.6123724)` becomes a uniform updated each frame.
- 1763-1767: only two edge walls exist. Build all four.
- 1894-1904, 2002-2016: labels and particles go through a flat transform. Project them through the camera. Labels keep a constant, readable screen size.
- 1351-1361, 2456-2463: keys become camera-relative, and `screenToWorld` casts a ray onto the ground. Keep the hole at 52% of the screen height by putting that offset in the projection, so clicks and drawing agree.
- 1822-1823: the growth ring starts at the top of the screen at every angle.
- 1218-1257: ease the camera to its defaults before the reef-to-deep-sea trip, and snap it there if the trip is skipped. Ignore camera input during the trip. At some angles the reef's corners fall outside the camera's 1-5000 depth range.

Look from behind for models with missing back faces and for floor marks that flicker. Leave the models' transparency settings alone: making them opaque while floor marks, currents and threads have `depthTest: false` paints those over the creatures (this was tried).

## 2. Food you shake loose from creatures too big to eat (reef only)

- When the reef is built, move some of its existing size-1 food onto big hosts (`strut`, `villus`, `gland`, `marrow`): two or three each, on enough hosts that the first one is met within about 20 seconds. Add no objects, and leave enough loose food that riders are never needed to reach size 2.
- Riders sit visibly on or against the host, bright, with the usual gold "you can eat this" look, while the host stays dimmed. They hold on: being near doesn't pull them in.
- Brushing past the host while moving shakes them off one at a time, a beat apart. The host leans away and shivers. Each rider tumbles a short way clear, then behaves as ordinary food. Sitting still beside a host does nothing: this must be something the player does.
- Riders let go if their host is swallowed. Food is still counted only through `onObjectSwallowed` (1557).
- The player is never slowed, pushed or bounced.
- Any sound reuses the existing generated ones. No sound rework.

## 3. A trail in the ground (reef only)

- The moving hole leaves a soft groove in the floor that fades over about 1.5 to 2 seconds. A still hole leaves nothing. It should be plain to see while playing but calm: an earlier try at this was technically fine and barely visible.
- Do it per vertex in the floor's shader, from a short list of recent hole positions (24 points cost about 5% extra in a software-rendered test). The floor already has about 7,000 points. No per-pixel loop.
- Floor marks should follow the groove. Creatures stay where they are, so what you see is what you can eat.
- It must not weaken the existing warp around the hole.

## Out of scope

Slow time, light bending, stretching changes, virus or mucus rule changes, orbiting food, schools, current changes, boss changes, new sound, new models, HUD changes, deep-sea riders or trail, `Game/`, `capillary-reef-approved.html`.

## Proof that steering is unchanged

The reef's 40.17-second scripted clear stops being proof once riders move food. So first, before editing the game:
1. Add `web/tests/movement.cjs`. It empties a level of objects and hazards, then at each of the four sizes replays fixed clicks, holds and keys at 1/60 s steps and records the hole's position every step.
2. Save the result from `e4f16ec` as a fixture. Afterwards the new build, at the default view, must match within 1e-9.
3. Add cases to the finished build: turning the camera during a click-glide, a held button and a held key must give the same path as not turning it.

## Done when

- `python web/pack.py`, then `node web/tests/movement.cjs` and `node web/tests/play.cjs`, all pass with no errors or warnings, run after the last edit. The deep sea still takes about 57.7 seconds in `play.cjs`. Report the reef's new time and how many riders were shaken loose.
- In a real browser with WebGL: screenshots looked at for the default view against the old build, behind, both tilt limits, both zoom limits, riders on a host and coming off, the trail, a label from behind, all four edges, the trip started from a turned view, and the deep sea. No console errors.
- Clicking a spot while the view is turned and tilted sends the hole to that spot.
- Frame time measured against the old build on this PC.

If the same check fails twice after two different fixes, stop and report the exact command and error.

## Working

Work on `claude/web-deep-sea` in its own git worktree; other sessions may be using the main checkout. Commit `web/index.html` with it. Don't merge to main or open a pull request. No subagents or swarms. `AGENTS.md`'s C# and Godot checks don't apply to `web/`.

Report back: the commit, test output, the numbers asked for above, where the screenshots are, what you changed from this brief and why, and what you couldn't check.
