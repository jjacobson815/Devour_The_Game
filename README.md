# Accretion — Beauty Corner (isolated build)

A self-contained **Godot 4.7 .NET (C#)** vertical slice of *Accretion / Devour The Game*: one handcrafted, electron-microscope-style
cavern where the player steers a singularity vortex, pulls microbes in with gravity tethers and consumes them using a five-slot ARPG hotbar.

This branch (`claude/beaty-corner-worktree-playtests-d4f20c`) has **only** the Beauty Corner code, shaders, scene and artifacts.
The deterministic simulation (`Accretion.Core`), xUnit tests, Area 1, vault and the other tiers were removed. Beauty Corner never
referenced them, so the slice builds and runs by itself.

![Hero shot](.agents/artifacts/beauty_corner/pass3_hero.png)

## Quick start

Requirements: .NET SDK 8.0.4xx (see `Game/global.json`), and Godot **4.7.2 .NET** at `C:\Godot\` (or pass `-Godot` to the scripts).

```powershell
dotnet build Game/BeautyCorner.sln --nologo -v q
```

```powershell
C:\Godot\godot_console.exe --path Game --headless --import
```

```powershell
C:\Godot\godot_console.exe --path Game
```

`BeautyCorner.tscn` is the main scene, so the last command opens the playable sandbox directly. To run every automated check
(build, import, the 4 scripted visual captures and the 15-scenario input playtest):

```powershell
powershell -ExecutionPolicy Bypass -File tools/run-playtests.ps1
```

## Controls

| Input | Action |
|---|---|
| `WASD` / arrow keys | Steer the vortex |
| Hold `LMB` on empty cavern | Drag the vortex toward the cursor |
| `LMB` on a microbe | Lock target and cast slot 1 (Gravity Lance) |
| `RMB` | Lock the hovered microbe and cast slot 2 (Tidal Shear) |
| `1`–`5`, `Q` (1), `E` / `Space` (3), `R` (4), `T` (5), or click hotbar slots | Cast abilities |
| Mouse wheel | Zoom (−4.0 … +1.6) |
| `F1` / `C` | Clay (greyscale form) render |
| `F2` / `F3` / `F4` | Toggle foreground / cavern / background layers |
| `F5` | Interactive play ⇄ auto-showcase loop |
| `H` / `Tab` / `Esc` | Hide HUD / hide controls hint / quit |
| `F6` / `F7` (dev) | God mode toggle / take a 25 % hit (to test the collapse loop) |
| `F8` | Render quality: Auto → High → Fast (also `--quality=auto\|high\|fast`) |

## Performance

Measured with `-- --bench` on an Intel Iris Xe at 1280×720 (see `.agents/artifacts/beauty_corner/bench/`):

| | GPU ms / frame | ≈ fps |
|---|---|---|
| Quality **High** (original pore normals, signed-off look; used for all scripted captures) | 40 | 25 |
| Quality **Fast** (analytic pore normals) | 17 | 55 |

`Auto` (the default) renders High, measures GPU time after 1.5 s, and switches to Fast if a frame costs more than 22 ms.
Startup (`_Ready`) takes about 0.9 s; it was 5.2 s before the cavern SDF build was parallelized.

```powershell
C:\Godot\godot_console.exe --path Game res://scenes/BeautyCorner.tscn -- --bench
```

## Documentation

| Doc | Contents |
|---|---|
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Scene tree, components, frame loop, coordinate and vertex-colour contracts, shader catalogue, performance rules, how to extend |
| [docs/GAMEPLAY.md](docs/GAMEPLAY.md) | Gameplay loop, abilities, tuning constants, microbe lifecycle, HUD |
| [docs/TESTING.md](docs/TESTING.md) | Capture modes, the `--playtest` input driver, report format, adding scenarios |
| [docs/PLAYTEST_REPORT_2026-12-11.md](docs/PLAYTEST_REPORT_2026-12-11.md) | This branch's playtest results, screenshots and findings |
| [.agents/artifacts/plans/beauty-corner-vertical-slice.md](.agents/artifacts/plans/beauty-corner-vertical-slice.md) | Original slice plan (scene contract, splines) |
| [.agents/artifacts/walkthroughs/](.agents/artifacts/walkthroughs/) | Original build walkthrough and this branch's isolation + playtest walkthrough |
| [beauty_corner_prompt.txt](beauty_corner_prompt.txt) | Original generation brief |

## Repository layout

```text
Game/
  BeautyCorner.sln            single-project solution
  Accretion.Game.csproj       Godot.NET.Sdk/4.7.2, net8.0 (no project references)
  project.godot               main_scene = res://scenes/BeautyCorner.tscn
  scenes/BeautyCorner.tscn    the only scene
  src/BeautyCorner/           10 C# files (~7.5k lines; incl. playtest + bench drivers)
  shaders/beauty_corner/      10 spatial shaders
tools/run-playtests.ps1       build + import + captures + input playtest
.agents/artifacts/beauty_corner/
  *.png                       latest scripted captures
  baseline_2026-12-02/        captures from the original slice build (for visual diffing)
  playtest/                   input-playtest screenshots + playtest_report.{md,json}
docs/                         developer documentation
```
