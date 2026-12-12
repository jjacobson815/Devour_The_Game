# Beauty Corner — Testing, Captures & Playtests

The slice has no xUnit project. It is presentation code, and correctness is checked by **running the real scene**. There are two
kinds of automated run, and both need a GPU window (Vulkan). Neither works under `--headless`.

| Kind | Flag | What it exercises | Output |
|---|---|---|---|
| Scripted capture | `--capture-pass1` | Clay render + "macro lit" frame | `pass1_clay.png`, `pass1_macro_lit.png` |
| | `--capture-pass2` | Look-dev and singularity VFX (no microbes or HUD) | `pass2_lookdev_vfx.png` |
| | `--capture-pass3` | Deterministic showcase timeline at t = 0, 2, 4, 6, 8, 9.95 s and the hero beat at 3.65 s | `pass3_combat_t00…t10.png`, `pass3_hero.png` |
| | `--capture-interactive` | Calls `TryCastAbility(1/2)` directly after placing the cursor on microbe 1 | `interactive_user_test.png` + `INTERACTIVE USER TEST OK …` log line |
| **Input playtest** | `--playtest` | 15 scenarios driven by real `InputEvent`s through the normal interactive loop, with 80 assertions | `playtest/*.png`, `playtest/playtest_report.md`, `playtest/playtest_report.json` |

**Rendering bench:** `-- --bench` profiles GPU time per feature, for both quality modes, and writes
`bench/bench_report_<renderer>.md`. Add `--rendering-method mobile` to compare renderers. It is not part of `run-playtests.ps1`, because
it takes about 90 s and is a measurement, not a pass/fail gate.

Playtest screenshots are rendered at whatever quality Auto picks on the machine (Fast on the Iris Xe reference machine). Scripted
captures always use High.

`--capture-interactive` logs `hoveredAtCast` (the cursor's microbe when the cast fires) and `hoveredAfterPull` (after the
pull has moved it). Before F-10 the log printed only the second value as `hovered=-1`, which looked like a failure.

Everything is written under `.agents/artifacts/beauty_corner/` (the path comes from `res://../.agents/...`).

## Running

All gates in order (build, import, 4 captures, playtest). It exits with 1 if any gate fails:

```powershell
powershell -ExecutionPolicy Bypass -File tools/run-playtests.ps1
```

Playtest only:

```powershell
C:\Godot\godot_console.exe --path Game res://scenes/BeautyCorner.tscn -- --playtest
```

A single capture mode:

```powershell
C:\Godot\godot_console.exe --path Game res://scenes/BeautyCorner.tscn -- --capture-pass3
```

Always run `dotnet build Game/BeautyCorner.sln` first: Godot loads the last built assembly. On a fresh clone, also run
`godot_console.exe --path Game --headless --import` once.

Runtime is about 15 s per capture mode and about 75 s for the playtest. The playtest opens a 1280×720 window. Don't type into it
while it runs: real keyboard and mouse input mixes with the injected events.

## How the input playtest works (`BeautyPlaytestDriver`)

- The controller adds the driver as a child when it sees `--playtest`. It only appears on that flag.
- Keys, mouse buttons and wheel go through `Input.ParseInputEvent`, so they reach `_UnhandledInput` and update
  `Input.IsKeyPressed` / `IsMouseButtonPressed` exactly as hardware input does.
- **The OS cursor is never moved.** The driver sets `BeautyCornerController.PlaytestCursorOverride` (viewport coordinates) and
  sends matching `InputEventMouseMotion`/`Button` events in window coordinates (`Viewport.GetFinalTransform()`). This handles the
  1920×1080 canvas-items stretch inside a 1280×720 window.
- Held keys are re-sent each frame as echo events, so a focus change can't silently release them. The controller ignores echoes.
- Targets are found at runtime: on-screen microbes via `Camera.UnprojectPosition`, empty cavern points by searching rings
  for a point ≥ 90 px from any microbe, and hotbar slots by scanning `BeautyArpgHud.HitTestHotbarSlot`.
- The driver records `GetProcessDeltaTime()` every frame and reports avg / p95 / max per scenario.
- It counts kills and respawns by watching `IsMicrobeAlive` change state.
- It samples every damage number each frame through `BeautyCombatFeedback.TryGetPopupDebug` / `TryGetBarRect` and counts frames
  where visible numbers (alpha > 0.25) overlap each other or an HP bar.
- A failed screenshot write is retried 3 times, then recorded as a failed check.

### Scenarios

| # | Scenario | Key assertions |
|---|---|---|
| 01 | Boot + idle 2 s | interactive mode, OS cursor visible, 8 microbes alive, HUD + hint visible |
| 02 | Keyboard steering (D, W, ←) | each axis moves the vortex, velocity damps after release |
| 03 | LMB drag on empty cavern | vortex converges on the cursor, no ability fires |
| 04 | Hover microbe | `HoveredMicrobe` matches the microbe under the cursor |
| 05 | LMB on microbe | target locked, slot 1 on cooldown, target HP drops, mana spent, popup text equals `DamageText(0.18)` = `-540` |
| 06 | Cast 1, 2, E, R, T | all 5 on cooldown, Bio-Siphon heals, re-press during cooldown ignored, ≥ 3 numbers at once with 0 overlap / 0 HP-bar-cover frames |
| 07 | Spam Q for 6 s | cast count bounded by the 0.45 s cooldown, mana never negative |
| 08 | Click hotbar slot 03, RMB on microbe | hotbar click casts and doesn't drag, RMB casts Tidal Shear and locks |
| 09 | 12 s circle-strafe brawl | ≥ 2 kills, ≥ 1 respawn, population back to 8, HP in [0,1], 0 overlap / 0 HP-bar-cover frames |
| 10 | Wheel zoom in ×6 / out ×12, then back | clamps at `ZoomMin` / `ZoomMax` (−4.0 / +1.6), camera dolly moves, returns near 0 |
| 11 | Hold A+S, then D+W | vortex clamps at `VortexMin/Max` X [−5.6, 7.2], Y [−2.5, 3.2] |
| 12 | F1/C, F2, F3, F4, H, Tab, F8 ×3 | each toggle flips state, everything restored afterwards; Auto quality has decided from measured GPU time; F8 cycles High → Fast → Auto and Auto re-decides the same way |
| 13 | F5 showcase and back | abilities ignored in showcase, return to play resets microbes |
| 14 | LMB-drag the vortex under the main arch | vortex parked at (0.6, −1.9), `OcclusionXray` present and visible. The ring itself is checked by eye in `14_occlusion.png` |
| 15 | Survival: idle 7 s beside the densest microbe group, cast R, tap F7 to collapse, try to move/cast, wait, F7 during shield, F6 god mode | no collapse during 01–14, ≥ 2 lashes, net HP loss, red popup with the real amount, Bio-Siphon heals, HP 0 → collapse counted, steering and abilities locked, re-form restores HP/mana/position/population, 2 s shield blocks damage, god mode blocks damage and toggles off |

### Adding a scenario

1. Write `private async Task ScenarioX()` in `BeautyPlaytestDriver`. Start with `Begin(id, title)`, drive input with
   `TapKey`, `HoldKeys`, `SetCursor` + `Click`, or `SendMouseButton`, wait with `Frames(n)` / `Seconds(s)`, check results with
   `Expect(name, bool, detail)`, and end with `await Shot("<id>.png")`.
2. Call it from `RunAsync`. Scenarios share one session, so leave the state as you found it (toggles off, cooldowns
   don't matter because `WaitAllCooldowns()` exists).
3. If you need more state, add a **read-only** accessor to the controller's "Playtest harness surface" block. Don't let the
   driver write gameplay fields.

### Visual regression

`baseline_2026-12-02/` holds the captures from the original slice build. A quick numeric diff (Pillow + NumPy):

```powershell
python -c "import glob,os,numpy as n;from PIL import Image as I;[print(os.path.basename(b),round(float(n.abs(n.asarray(I.open(b).convert('RGB'),'i2')-n.asarray(I.open(os.path.join('.agents/artifacts/beauty_corner',os.path.basename(b))).convert('RGB'),'i2')).mean()),2)) for b in sorted(glob.glob('.agents/artifacts/beauty_corner/baseline_2026-12-02/*.png'))]"
```

Expect a mean absolute difference of about 6/255 from animation phase and GPU timing. Anything well above that is a real change. Before the F-01 fix, `pass1_macro_lit` was at 74.8 because look-dev materials leaked into Pass 1. It is now about 9.
