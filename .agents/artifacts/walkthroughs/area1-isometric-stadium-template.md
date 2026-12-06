# Area 1 Isometric Cellular Stadium Template — Walkthrough (Tasks 3 & 4)

## Summary of Changes

### Task 3 (Committed: `54361cc`)
- **`Game/shaders/beauty_corner/vortex_plasma.gdshader`**: Clamped plasma emission and alpha inside `r < 0.24` (`core_blackout` / `core_cut`) and enforced a pure black inner event horizon mask (`r < 0.22`) so the singularity center remains pitch-black without ACES bloom washout.
- **`Game/src/Area1/IsometricStadiumRenderer.cs`**: Implemented the `0.1x` (`10 sim units = 1m`) `4 × 2` chunked SDF Surface Nets + Taubin-smoothed trabecular stadium terrain (`[-60m, +60m] × [-32m, +32m]`), `Y = -18m` abyssal mist & chasm god-rays, camera-coupled foreground corner tendrils, `BarrierRevision`-driven faceted Crystal Gates & East Containment Seal, 3 Bio-Anchor tether arcs, East Cellular Rift crystal archway portal, and `MinimapPolylines`.
- **`Game/src/Area1/Area1CreaturePool.cs`**: Implemented zero-allocation pooled 3D rigs for `~2.0m` 8-legged `CrawlingMite`s, `~2.2m` 3-flagella translucent `FlagellateSwimmer`s, `~3.8m` pulsing `BioAnchor`s, `~9.0m` `MitoticGuardian` + `~4.5m` `MitoticDaughter`s, faceted `CrystalShard`/`NutrientVesicle` & `Mitochondrion` MultiMeshes, and curved `pull_tether.gdshader` Lash/Pull beams.
- **`Game/src/ArenaView.cs`**: Wired `CampaignStadium` rendering, dark-core `BeautySingularity` + Quasar Lance beam, and deterministic cleanup/rebind inside `Init(SimHost)`.

### Task 4
- **`Game/src/Area1/Area1ArpgHud.cs`**: Implemented authoritative `SimHost`-bound 4-cluster ARPG HUD (`Core Stability` + `Dark Essence` split globe, 5-slot `LMB/RMB/SPC/Q/R` & Deck `RT/LT/RB/LB/Y` hotbar, Top-Center Objective + Target Health bar with armor pips, Top-Left Exotic Cores + non-pausing `1/2/3` / `[D-L]/[D-U]/[D-R]` Mutation Draft drawer, Top-Right `1.85:1` rectangular `120m × 64m` Stadium Minimap, radially offset combat popups, and `"AREA 1 CLEARED — CELLULAR RIFT BREACHED"` summary overlay).
- **`Game/src/GameRoot.cs`**, **`Game/src/TitleAndLobbyOverlay.cs`**, **`Game/src/States/*.cs`**: Set `CampaignStadium` as the default Single-Player Campaign launch while retaining `"Classic 5-Tier Rival Arena"`, configured `-48°` pitch / `-12°` yaw / `30°` FOV isometric camera (`52m` base distance, `38m..66m` zoom), mapped `WASD`/Stick + Cursor aim + `BtnLash`, reset both HUDs cleanly across `StartNewRun` / `TryResumeSavedSession`, and added `--capture-area1` / `--capture-area1-deck` CLI capture modes.

## Verification Outputs (Run Fresh After Final Edit)

- **4-Gate Verification (`run-verification-gate.ps1`)**:
  - Gate 1 (`dotnet build Game/Accretion.sln --nologo -v q`): `Build succeeded. 0 Warning(s), 0 Error(s)`
  - Gate 2 (`dotnet test` Debug): `Passed! - Failed: 0, Passed: 131, Skipped: 0, Total: 131`
  - Gate 3 (`dotnet test -c Release`): `Passed! - Failed: 0, Passed: 131, Skipped: 0, Total: 131`
  - Gate 4 (`C:/Godot/godot_console.exe --path Game --headless -- --smoke`): `SMOKE OK ticks=600 tier=1 mass=-13.840 level=1 consumed=415`
- **BeautyCorner Regression (`C:/Godot/godot_console.exe --path Game res://scenes/BeautyCorner.tscn -- --capture-pass3`)**: Exited `0` with all 7 PNGs saved cleanly.
- **Zero-Alloc LINQ Scan (`Game/src/Area1/*.cs`)**: Zero matches for `System.Linq`, `.Select(`, `.Where(`, or `.ToList(`.

## Visual Capture Artifacts
- `.agents/artifacts/area1_captures/area1_spawn_1080p.png` (`1920x1080`)
- `.agents/artifacts/area1_captures/area1_midfield_combat_1080p.png` (`1920x1080`)
- `.agents/artifacts/area1_captures/area1_boss_rift_1080p.png` (`1920x1080`)
- `.agents/artifacts/area1_captures/area1_deck_draft_1280x800.png` (`1280x800`)
