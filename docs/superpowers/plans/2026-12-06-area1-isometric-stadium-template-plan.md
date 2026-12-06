# Area 1 Isometric Stadium Master Template Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build Area 1 ("Microscopic Cellular Matrix") as a playable `120m × 64m` isometric obstacle landscape with `~2m` person-sized creatures, 5-slot Twin-Stick/ARPG controls, a `SimHost`-bound 4-cluster HUD, and a clear "Three-Anchor Breach -> Mitotic Guardian -> Cellular Rift" win condition on authoritative 60 Hz `Accretion.Core`.

**Architecture:** `Accretion.Core` adds opt-in `ArenaRuleset.CampaignStadium` (`10 sim units = 1 meter`, `X ∈ [-600, +600]`, `Y ∈ [-320, +320]`), `CellularStadiumGenerator` (West Spawn Basin, 3 Midfield Bio-Anchors + Chasm Bridges + Crystal Gates, East Containment Seal + Mitotic Guardian + Rift), and wire-safe `InputCmd.BtnLash = 128` (`1 << 7`) while keeping `ClassicArena` and all 122 existing tests untouched. Godot Presentation (`Game/src/Area1/`) renders the stadium at `0.1x` (`1 Godot unit = 1m`) under a `-48°` pitch / `-12°` yaw / `30°` telephoto camera using `4 × 2` chunked SDF trabecular meshes, pooled articulated Mite/Swimmer/Boss rigs, dark-core `vortex_plasma`, and `Area1ArpgHud` at `1920×1080` and `1280×800`.

**Tech Stack:** .NET 8.0 C# (`Accretion.Core`), xUnit (`Accretion.Tests`), Godot 4.7 C# (`Forward+` Vulkan renderer, `MultiMesh` / SDF Surface Nets, `CanvasLayer` custom vector HUD).

**Spec:** `docs/superpowers/specs/2026-12-06-studio-workflow-and-area1-isometric-design.md` (Sections 1–4, 6–7)

## Global Constraints

- Zero `using Godot;` inside `Game/Accretion.Core/`; all randomness uses `DetRng`.
- Zero heap allocations per tick/frame inside `GravityWorld.Step()`, `Arena.Step()`, `SimHost.Step()`, and Godot `_Process` / `_PhysicsProcess` / `_Draw` (`PhysicsTests.Step_Allocates_Zero_Bytes_Per_Frame` must remain `0 B`).
- `ScaleTiers.WorldExtent = 1200f`, `Defs.SkillSlots = 4`, `Game/Accretion.Core/Save/SaveCodec.cs`, and `Game/Accretion.Core/Net/Packets.cs` must NOT be modified; all `122/122` existing Debug and Release tests must remain green.
- Preserve `Game/scenes/BeautyCorner.tscn` so `--capture-pass3` continues exiting `0`.
- Clear and rebind all `Area1` terrain, creature pool, and HUD caches on `GameRoot.StartNewRun()` and `TryResumeSavedSession()`.
- Compound ARPG stat scaling `(Base + sum Flat) * (1 + sum Increased) * prod (1 + More)` applies to all modifiers.

## Review Focus

1. **`Phase-Shear Blink` terminating inside an `ElevationBand.Chasm` void instead of reaching walkable deck:** Blink landing on `ChasmVoid` (without `Bridge`) must clamp cleanly to the launch cliff edge so the player can never get stranded inside an inescapable pit, while blinking completely across a `<= 140f` (`14m`) chasm onto walkable deck succeeds.
2. **Classic mode & existing 122-test regression when adding `CampaignStadium`:** `new Arena(tier, seed)` and `new SimHost(seed, ...)` must default to `ArenaRuleset.ClassicArena`, preserving legacy `2400 × 2400` Voronoi counts, `Defs.SkillSlots == 4`, and `180`-tick `QuasarJetBeam` duration in `ClassicArena`.
3. **Simultaneous multi-anchor destruction in a single physics tick:** `Area1Stage` progression must count live `BioAnchor` bodies idempotently each tick rather than decrementing a counter on event edges, ensuring 2–3 anchors dying on the same tick still shatter the East Containment Seal (`BarrierRevision++`) and awaken the Mitotic Guardian once.
4. **Stale `Area1` meshes, creature rigs, or minimap polylines across `StartNewRun()` / `TryResumeSavedSession()`:** Switching seeds or toggling between `CampaignStadium` and `ClassicArena` must dispose/hide inactive layers and rebind active pools with zero phantom visuals.
5. **Steam Deck `1280×800` HUD overlap when `1/2/3` Mutation Draft toast opens during boss combat:** Top-Left Draft Toast, Top-Center Objective + Target Bar, Top-Right `1.85:1` Stadium Minimap, and Bottom-Left Split Globe + 5-Slot Hotbar must maintain disjoint screen rects at both `1920×1080` and `1280×800`.

---

## File Structure

- Create: `Game/Accretion.Core/World/CellularStadiumGenerator.cs` — Seed-deterministic `1200 × 640` sim-unit (`120m × 64m`) stadium layout: West Spawn Basin, 3 Midfield lanes with chasms/bridges/ribs/destructible crystal gates, 3 `BioAnchor` cysts, East Containment Seal (`X = +280f`), dormant `MitoticGuardian` (`X = +440f`), and spline metadata for SDF rendering.
- Modify: `Game/Accretion.Core/World/VoronoiTissueGenerator.cs` — Add `BioVisual.CrawlingMite = 70`, `BioVisual.FlagellateSwimmer = 71`, `BioVisual.CrystalShard = 72` constants cleanly alongside `BioticGenerator = 68` and `MitoticLeviathan = 201`.
- Modify: `Game/Accretion.Core/Rpg/Defs.cs` — Add `InputCmd.BtnLash = 128` (`1 << 7`).
- Modify: `Game/Accretion.Core/Rpg/Singularity.cs` — Add `LashCooldownTicks` (`0..27`) ticked in `TickTimers()`.
- Modify: `Game/Accretion.Core/Physics/GravityWorld.cs` — Bind optional `CellularStadiumMap? StadiumMap`, rectangular stadium wall clamping (`[-600, +600] × [-320, +320]`), swimmer `ChasmVoid` flyover exemption, `StepGravitationalLash(...)`, and `BlinkAcrossChasm(...)` endpoint validation.
- Modify: `Game/Accretion.Core/Rpg/Arena.cs` & `Game/Accretion.Core/Sim/SimHost.cs` — Add `ArenaRuleset` (`ClassicArena = 0`, `CampaignStadium = 1`), `Area1Stage` (`BreachAnchors`, `HeartUnlocked`, `RiftOpen`, `Cleared`), `MatchOutcome.VictoryAreaCleared = 4`, idempotent 3-Anchor -> Seal Break -> Boss Cleavage -> East Rift (`X = +480f, Y = 0f`) state machine, and Campaign cooldown overrides.
- Create: `Game/Accretion.Tests/World/CellularStadiumTests.cs` — xUnit suite covering stadium geometry, 3-Anchor idempotent seal breach, boss awakening/cleavage, Rift victory, and Classic mode non-regression.
- Create: `Game/Accretion.Tests/Rpg/CampaignControlsAndChasmTests.cs` — xUnit suite covering `BtnLash`, edge-triggered casts, chasm walk-blocking vs. `<= 140f` Blink crossing vs. mid-chasm Blink clamp, swimmer chasm flyover, and `0 B` per-tick allocation check.
- Modify: `Game/shaders/beauty_corner/vortex_plasma.gdshader` — Clamp inner event-horizon alpha (`r < 0.24`) so the black core never washes out to white.
- Create: `Game/src/Area1/IsometricStadiumRenderer.cs` — `0.1f` scale (`10 sim units = 1m`) `4 × 2` chunked SDF trabecular deck + obstacle ribs + `Y = -18m` volumetric abyss + foreground corner tendrils + dynamic Crystal Gate fracture (`BarrierRevision`) + Bio-Anchor tether beams + East Rift portal.
- Create: `Game/src/Area1/Area1CreaturePool.cs` — Zero-alloc pooled 3D rigs for `CrawlingMite` (`~2.0m`), `FlagellateSwimmer` (`~2.2m`), `CrystalShard`, `BioAnchor` (`~3.8m`), and `MitoticGuardian` (`~9.0m` + `4.5m` Daughters), plus curved `pull_tether.gdshader` beams and hit flashes driven by `GravityWorld`.
- Create: `Game/src/Area1/Area1ArpgHud.cs` — Authoritative `SimHost`-bound 4-cluster ARPG HUD (`Core Stability` + `Dark Essence` split globe, 5-slot `LMB/RMB/Space/Q/R` + Deck/Xbox glyph hotbar, Top-Center `Objective + Target Health`, Top-Left Cores + non-pausing `1/2/3` Draft Toast, Top-Right `1.85:1` Stadium Minimap, radially offset combat numbers, and Rift Victory summary).
- Modify: `Game/src/ArenaView.cs`, `Game/src/GameRoot.cs`, `Game/src/TitleAndLobbyOverlay.cs` — Wire `CampaignStadium` mode launch, `-48°` pitch / `-12°` yaw / `30°` FOV isometric camera rig, `WASD`/Stick + Cursor aim + `BtnLash` input, cache resets on `StartNewRun`/`TryResumeSavedSession`, and `--capture-area1` / `--capture-area1-deck` CLI capture flags.

---

### Task 1: `Accretion.Core` Stadium Generator & Three-Anchor Breach State Machine

**Files:**
- Create: `Game/Accretion.Core/World/CellularStadiumGenerator.cs`
- Modify: `Game/Accretion.Core/World/VoronoiTissueGenerator.cs:15-26`
- Modify: `Game/Accretion.Core/Physics/GravityWorld.cs:56-81`
- Modify: `Game/Accretion.Core/Rpg/Arena.cs:10-95,190-285`
- Modify: `Game/Accretion.Core/Sim/SimHost.cs:12,40-115`
- Test: `Game/Accretion.Tests/World/CellularStadiumTests.cs`

**Interfaces:**
- Consumes: `BiomeTopology`, `ElevationGrid`, `TerrainWallSegment`, `DetRng`
- Produces:
  - `public enum ArenaRuleset : byte { ClassicArena = 0, CampaignStadium = 1 }` (`Accretion.Core.Rpg`)
  - `public enum Area1Stage : byte { BreachAnchors = 0, HeartUnlocked = 1, RiftOpen = 2, Cleared = 3 }` (`Accretion.Core.Rpg`)
  - `MatchOutcome.VictoryAreaCleared = 4` (`Accretion.Core.Sim`)
  - `CellularStadiumMap CellularStadiumGenerator.Generate(ulong worldSeed)` (`HalfExtents = new Vector2(600f, 320f)`, `PlayerSpawn = new Vector2(-480f, 0f)`, `EastSealWallIndex`, `RiftCenter = new Vector2(480f, 0f)`, `AnchorEntityIds[3]`, `BossEntityId`, `Topology`, `BridgeSplines`)
  - `Arena.Ruleset`, `Arena.Stage`, `Arena.BioAnchorsRemaining` (`0..3`), `SimHost(ulong seed, ..., ArenaRuleset ruleset = ArenaRuleset.ClassicArena)`

- [ ] **Step 1: Write failing tests in `Game/Accretion.Tests/World/CellularStadiumTests.cs`**

Write xUnit tests asserting:
- `Generate_Builds_1200x640_Stadium_With_3_Anchors_Bridges_CrystalGates_And_EastSeal`: `HalfExtents == (600f, 320f)`, `PlayerSpawn` at `(-480f, 0f)` is `ElevationBand != Chasm` and `Walkable`, exactly 3 live `BioVisual.BioticGenerator` anchors in `X ∈ [-320f, 260f]`, >= 2 `Bridge` spans over `ChasmVoid`, >= 2 `WallKind.DestructibleCrust` crystal gates, and unbroken East Seal wall at `X = 280f`.
- `Simultaneous_ThreeAnchor_Kill_Shatters_EastSeal_And_Awakens_Boss_Once` (Review Focus #3): Marking all 3 Bio-Anchors consumed in the same tick transitions `arena.Stage` from `BreachAnchors` -> `HeartUnlocked`, increments `Topology.BarrierRevision`, sets East Seal `Broken == 1`, and activates `MitoticLeviathan` at `(440f, 0f)` once.
- `Boss_Cleaves_At_Half_Integrity_And_Rift_Entry_Wins_Run`: Reducing boss below 50% spawns 2 `MitoticDaughter` bodies; consuming boss sets `Stage == Area1Stage.RiftOpen`; moving player within `45f` of `(480f, 0f)` sets `Stage == Area1Stage.Cleared` and `host.Outcome == MatchOutcome.VictoryAreaCleared`.
- `Default_ClassicArena_Leaves_Legacy_Tier1_Invariants_Untouched` (Review Focus #2): `new Arena(1, 42UL)` uses `Ruleset == ClassicArena` with boss at `(0, 0)`.

- [ ] **Step 2: Run `CellularStadiumTests` to verify compilation/test failure**

Run: `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --filter "FullyQualifiedName~CellularStadiumTests" --nologo -v m`
Expected: FAIL (`CellularStadiumGenerator` and `ArenaRuleset` not defined).

- [ ] **Step 3: Implement `CellularStadiumGenerator` and `Arena` / `SimHost` stage progression**

- Implement `CellularStadiumGenerator.Generate(ulong worldSeed)` building deterministic West Spawn Basin (`[-600, -320]`), 3 braided Midfield lanes (`[-320, +280]`) with `ElevationBand.Chasm` pits, `TerrainBridge` arches, `SolidBasalt` trabecular ribs, `DestructibleCrust` crystal gates, 3 `BioticGenerator` anchors (`AnchorEntityIds`), `CrawlingMite` (`70`) + `FlagellateSwimmer` (`71`) + `CrystalShard` (`72`) packs, East Seal wall at `X = 280f` (`EastSealWallIndex`), and `MitoticLeviathan` (`201`) in East Heart (`+440f, 0f`).
- In `GravityWorld`: bind `CellularStadiumMap? StadiumMap` and clamp attractors/bodies to `[-600f, +600f] × [-320f, +320f]` when `StadiumMap != null`.
- In `Arena` & `SimHost`: wire optional `ArenaRuleset ruleset = ArenaRuleset.ClassicArena`; when `CampaignStadium`, spawn player at `StadiumMap.PlayerSpawn`, suppress mass-threshold auto-ascension, and evaluate `StepCampaignStadiumStage()` idempotently each tick (`BreachAnchors -> HeartUnlocked -> RiftOpen -> Cleared` -> `MatchOutcome.VictoryAreaCleared`).

- [ ] **Step 4: Run `CellularStadiumTests` and full Debug test suite**

Run: `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m`
Expected: PASS (all existing 122 tests + 4 new `CellularStadiumTests` green).

- [ ] **Step 5: Commit Task 1 Core stadium & win-state slice**

```powershell
git add Game/Accretion.Core/ Game/Accretion.Tests/World/CellularStadiumTests.cs
git commit -m "feat(core): add CellularStadiumGenerator and Three-Anchor Breach win state"
```

---

### Task 2: `Accretion.Core` 5-Slot Campaign Controls, `BtnLash`, & Chasm Traversal

**Files:**
- Modify: `Game/Accretion.Core/Rpg/Defs.cs:155-163`
- Modify: `Game/Accretion.Core/Rpg/Singularity.cs:31-40,305-325`
- Modify: `Game/Accretion.Core/Physics/GravityWorld.cs` (Lash tether yank, Blink chasm check, Swimmer chasm exemption)
- Modify: `Game/Accretion.Core/Rpg/Arena.cs:173-189,308-380`
- Test: `Game/Accretion.Tests/Rpg/CampaignControlsAndChasmTests.cs`

**Interfaces:**
- Consumes: `ArenaRuleset.CampaignStadium`, `CellularStadiumMap`, `ElevationGrid`
- Produces:
  - `InputCmd.BtnLash = 128` (`1 << 7`), `Singularity.LashCooldownTicks` (`const int BaseLashCooldownTicks = 27`)
  - `GravityWorld.StepGravitationalLash(int attractorIdx, Vector2 aimDir, float range = 165f)` (yanks nearest target in `35°` aim cone toward orbital band, strips `1` `ArmorPlate` on armored mites/anchors, records `TidalShearSegment` for tether VFX)
  - `GravityWorld.ResolveBlinkEndpoint(Vector2 start, Vector2 desiredEnd, float radius)` (allows crossing `ChasmVoid` if `desiredEnd` lands on `Walkable` deck, clamps to launch cliff edge if `desiredEnd` falls inside `ChasmVoid` without `Bridge`)

- [ ] **Step 1: Write failing tests in `Game/Accretion.Tests/Rpg/CampaignControlsAndChasmTests.cs`**

Write xUnit tests asserting:
- `BtnLash_EdgeTriggered_Yanks_Target_Strips_Armor_And_Enforces_27Tick_Cooldown`: Holding `BtnLash` across 10 ticks fires only on tick 0 (`LashCooldownTicks == 27`), pulls target closer along aim, and leaves `Defs.SkillSlots == 4` untouched.
- `Walking_Into_Chasm_Clamps_At_Edge_While_Blink_Crosses_Narrow_Chasm_And_Clamps_MidChasm` (Review Focus #1): Normal `Move` toward a `110f` (`11m`) `ChasmVoid` stops at cliff edge; `BtnMobility` (`180f` Blink) across the `110f` chasm lands on far `Walkable` bank; `BtnMobility` aimed into the center of a `260f` wide chasm clamps safely to the launch bank (`FlagsField != ChasmVoid`).
- `FlagellateSwimmers_Traverse_ChasmVoid_While_CrawlingMites_Stay_On_Walkable_Deck`: Body with `VisualType == BioVisual.FlagellateSwimmer` crosses `ChasmVoid`; `CrawlingMite` slides along cliff boundary.
- `CampaignStadium_Step_Allocates_Zero_Bytes_Per_Tick`: Warm up 5 ticks of `Arena(1, 99UL, ruleset: ArenaRuleset.CampaignStadium)` with active `BtnLash` + `QuasarJetBeam`, then assert `GC.GetAllocatedBytesForCurrentThread()` delta over 60 ticks == `0`.

- [ ] **Step 2: Run `CampaignControlsAndChasmTests` to verify failure**

Run: `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --filter "FullyQualifiedName~CampaignControlsAndChasmTests" --nologo -v m`
Expected: FAIL (`BtnLash`, `LashCooldownTicks`, and `ResolveBlinkEndpoint` missing).

- [ ] **Step 3: Implement `BtnLash`, Campaign skill timings, Blink chasm crossing, and Swimmer flyover**

- Add `public const ushort BtnLash = 128;` to `InputCmd` (`Defs.cs`), `public int LashCooldownTicks;` (`const int BaseLashCooldownTicks = 27`) to `Singularity`, and edge-triggered `(justPressed & InputCmd.BtnLash) != 0` handling in `Arena.Step()`.
- Scope Campaign cooldowns in `Arena.Cast(...)` when `Ruleset == ArenaRuleset.CampaignStadium` (`Mobility = 180t` / `dist = 180f`, `Implosion = 300t`, `RailHurl = 360t`, `QuasarLance = 1200t` CD / `90t` duration), leaving `ClassicArena` timings unchanged.
- In `GravityWorld`: implement `StepGravitationalLash`, `ResolveBlinkEndpoint` (clamping mid-chasm landings back to `start` edge), and exempt `VisualType == BioVisual.FlagellateSwimmer` and `BodyClass.Ballistic` from `ChasmVoid` blocking.

- [ ] **Step 4: Run Debug + Release xUnit suites**

Run:
```powershell
dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m
dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m
```
Expected: 100% PASS across Debug and Release (`0` bytes allocated per tick verified).

- [ ] **Step 5: Commit Task 2 Core Campaign controls & chasm physics**

```powershell
git add Game/Accretion.Core/ Game/Accretion.Tests/Rpg/CampaignControlsAndChasmTests.cs
git commit -m "feat(core): add BtnLash, chasm-safe Phase-Blink, and swimmer chasm traversal"
```

---

### Task 3: Isometric `0.1x` Chunked SDF Cavern, Dark-Core Vortex, & Pooled Creature Rigs

**Files:**
- Modify: `Game/shaders/beauty_corner/vortex_plasma.gdshader`
- Create: `Game/src/Area1/IsometricStadiumRenderer.cs`
- Create: `Game/src/Area1/Area1CreaturePool.cs`
- Modify: `Game/src/ArenaView.cs`

**Interfaces:**
- Consumes: `CellularStadiumMap`, `GravityWorld` (`Bodies`, `Walls`, `ShearLines`, `Topology.BarrierRevision`), `Area1Stage`, `BeautyCorner` shaders (`iridescent_tissue.gdshader`, `cavern_volumetrics.gdshader`, `foreground_tendril.gdshader`, `vortex_plasma.gdshader`, `vortex_lensing.gdshader`, `pull_tether.gdshader`, `microbe_biolum.gdshader`, `crystal_shard.gdshader`)
- Produces:
  - `IsometricStadiumRenderer.Build(Node3D parent, CellularStadiumMap map)` & `Sync(GravityWorld world, Area1Stage stage, Vector3 vortexWorldPos, float dt)` (`SimToWorldScale = 0.1f`, `4 × 2` chunked SDF trabecular terrain on `(X, Z)` plane, `Y = -18m` abyss volumetrics, foreground tendrils, dynamic Crystal Gate meshes updated on `BarrierRevision`, East Containment Seal barrier + 3 Bio-Anchor tether arcs, East Cellular Rift portal, and `IReadOnlyList<Godot.Vector2[]> MinimapPolylines`)
  - `Area1CreaturePool.Init(Node3D parent, int maxMites = 36, int maxSwimmers = 36, int maxShards = 64)` & `SyncFromWorld(GravityWorld world, float alpha, float dt)` (pooled `~2.0m` articulated 8-legged mites, `~2.2m` flagellated swimmers, `~3.8m` pulsing Bio-Anchors, `~9.0m` Mitotic Guardian + `~4.5m` Daughters, curved Lash tethers, and radial hit flashes; zero per-frame allocations)

- [ ] **Step 1: Clamp `vortex_plasma.gdshader` dark event horizon core and verify `BeautyCorner` still passes**

Edit `Game/shaders/beauty_corner/vortex_plasma.gdshader` so radial distances inside `r < 0.24` smoothly mask plasma emission/alpha to `0.0`, keeping the central black event horizon sphere razor-sharp instead of washing out to white. Build and run `C:/Godot/godot_console.exe --path Game res://scenes/BeautyCorner.tscn -- --capture-pass3` to verify `0` shader errors.

- [ ] **Step 2: Implement `IsometricStadiumRenderer.cs` and `Area1CreaturePool.cs`**

- `IsometricStadiumRenderer.cs`: Partition `[-60m, +60m] × [-32m, +32m]` into `4 × 2` SDF Surface Nets + Taubin-smoothed chunks driven by `CellularStadiumMap`'s walkable plateaus, bridges, and rib walls; apply `iridescent_tissue.gdshader` with live `u_vortex_pos`; place `cavern_volumetrics.gdshader` at `Y = -18m` beneath chasm cutouts and `foreground_tendril.gdshader` on camera-coupled corner overhangs; rebuild only Crystal Gate / East Seal meshes when `BarrierRevision` increments; render pulsing East Rift vortex when `stage >= Area1Stage.RiftOpen`.
- `Area1CreaturePool.cs`: Pre-allocate fixed rig arrays in `Init(...)` matching `BeautyMicrobeRig` craft (`8` legs/mite, `3` undulating flagella/swimmer, faceted crystal shards, pulsing multi-lobe Bio-Anchors, multi-nucleated `9.0m` Mitotic Guardian) and bind transforms/gaits/hit-flashes from `GravityWorld.Bodies` each frame at `pos3D = new Vector3(b.Position.X * 0.1f, world.SampleElevation(b.Position) * 0.1f, b.Position.Y * 0.1f)` with zero heap allocations.
- Wire `ArenaView` to activate `IsometricStadiumRenderer` + `Area1CreaturePool` + dark-core `BeautySingularity` when `arena.Ruleset == ArenaRuleset.CampaignStadium` (and cleanly dispose/reset on `ArenaView.Init(SimHost)` — Review Focus #4).

- [ ] **Step 3: Build `Accretion.sln` and verify `0` warnings / `0` errors + zero-alloc static scan**

Run:
```powershell
dotnet build Game/Accretion.sln --nologo -v q
Select-String -Path "Game/src/Area1/*.cs" -Pattern "System\.Linq|\.Select\(|\.Where\(|\.ToList\("
```
Expected: `Build succeeded. 0 Warning(s), 0 Error(s)` and zero LINQ matches.

- [ ] **Step 4: Run headless `--smoke` gate to confirm Core/Presentation wiring safety**

Run: `C:/Godot/godot_console.exe --path Game --headless -- --smoke`
Expected: `SMOKE OK`.

- [ ] **Step 5: Commit Task 3 isometric renderer, dark-core shader fix, and pooled creature rigs**

```powershell
git add Game/shaders/beauty_corner/vortex_plasma.gdshader Game/src/Area1/ Game/src/ArenaView.cs
git commit -m "feat(area1): add 0.1x chunked SDF isometric stadium renderer and pooled creature rigs"
```

---

### Task 4: Authoritative `Area1ArpgHud`, Telephoto Isometric Camera, & Visual Gate

**Files:**
- Create: `Game/src/Area1/Area1ArpgHud.cs`
- Modify: `Game/src/GameRoot.cs`
- Modify: `Game/src/TitleAndLobbyOverlay.cs`

**Interfaces:**
- Consumes: `SimHost`, `Arena` (`CampaignStadium`, `Stage`, `BioAnchorsRemaining`), `Singularity` (`Log10Mass`, `DarkEssence`, `Cooldowns`, `LashCooldownTicks`, `DraftOpen`, `DraftChoices`, `CoreSockets`), `IsometricStadiumRenderer.MinimapPolylines`
- Produces:
  - `Area1ArpgHud.Bind(SimHost host, int playerId, Camera3D cam, IReadOnlyList<Vector2[]> polylines)` & zero-alloc `_Process` / `_Draw`
  - `GameRoot` CLI flags: `--capture-area1` (`1920×1080` Spawn, Midfield Anchor Combat, Boss/Rift frames) and `--capture-area1-deck` (`1280×800` with open Mutation Draft + Boss Frame layout audit) saving PNGs to `.agents/artifacts/area1_captures/`

- [ ] **Step 1: Implement `Area1ArpgHud.cs` bound to `SimHost` (`1920×1080` & `1280×800` responsive)**

 Adapt `BeautyArpgHud`'s zero-alloc vector renderer onto live `SimHost` data:
- **Bottom-Left**: Crimson/Amber `Core Stability` half (`(Log10Mass - collapseFloor) / span`) + Cyan `Dark Essence` half (`progress to next EssenceForLevel`) + XP strip + 5-slot hotbar (`LMB` Lash `LashCooldownTicks`, `RMB` Rail Hurl `Slot 2`, `Space` Blink `Slot 0`, `Q` Implosion `Slot 1`, `R` Quasar Lance `Slot 3`, auto-switching labels to `RT / LT / RB / LB / Y` on controller input).
- **Top-Center**: Live Objective Banner (`RUPTURE BIO-ANCHORS: X/3` -> `BREACH SANCTUM: DEVOUR MITOTIC GUARDIAN` -> `CELLULAR RIFT OPEN — ENTER EAST RIFT`) + `Target Health` bar (locked/hovered Mite, Swimmer, Bio-Anchor, or Mitotic Guardian with armor pips).
- **Top-Left**: Socketed Exotic Core slots + non-pausing `1 / 2 / 3` (`D-Pad`) 3-card Mutation Draft drawer clamped cleanly above the bottom-left globe at `1280×800` (Review Focus #5).
- **Top-Right**: `1.85:1` rectangular `120m × 64m` topological minimap rendering `MinimapPolylines`, dark chasm zones, pulsing gold Bio-Anchor diamonds, cyan Crystal Gates, Mite/Swimmer dots, player marker, and East Rift star.
- **World Popups & Victory Screen**: Radially offset damage/status numbers outside the `2.2m` vortex core + crisp `"AREA 1 CLEARED — CELLULAR RIFT BREACHED"` summary overlay (`Replay Area 1` / `Return to Title`) on `MatchOutcome.VictoryAreaCleared`.

- [ ] **Step 2: Wire `GameRoot.cs` & `TitleAndLobbyOverlay.cs` (`CampaignStadium` default, `-48°/-12°/30°` Camera, Controls & Capture Modes)**

- Set New Single-Player Campaign in `TitleAndLobbyOverlay` / `GameRoot.StartNewRun` to launch `ArenaRuleset.CampaignStadium` (`RivalCount = 0`), keeping a `"Classic 5-Tier Rival Arena"` button/toggle for legacy PvP/AI runs; reset both `HudOverlay` and `Area1ArpgHud` cleanly on `StartNewRun()` and `TryResumeSavedSession()` (Review Focus #4).
- Configure `CampaignStadium` camera in `GameRoot`: `RotationDegrees = new Vector3(-48f, -12f, 0f)`, `Fov = 30f`, base distance `52f` meters (`zoom` clamping `38m..66m`) framing `~28m × 16m` smoothly around `playerPos * 0.1f`.
- Map `WASD` / Left Stick to `cmd.Move`, ground-plane raycast cursor / Right Stick to `cmd.Aim`, `LMB` / `RT` to `InputCmd.BtnLash`, `RMB` / `LT` to `BtnOffensive` (Slot 2 Rail Hurl), `Space` / `RB` to `BtnMobility` (Slot 0 Blink), `Q` / `LB` to `BtnPrimary` (Slot 1 Implosion), and `R` / `Y` to `BtnUltimate` (Slot 3 Quasar Lance).
- Add `--capture-area1` and `--capture-area1-deck` CLI capture sequences saving `area1_spawn_1080p.png`, `area1_midfield_combat_1080p.png`, `area1_boss_rift_1080p.png`, and `area1_deck_draft_1280x800.png` to `.agents/artifacts/area1_captures/` and exiting `0`.

- [ ] **Step 3: Build and run `--capture-area1` + `--capture-area1-deck`, then inspect PNGs via `read_file`**

Run:
```powershell
dotnet build Game/Accretion.sln --nologo -v q
C:/Godot/godot_console.exe --path Game -- --capture-area1
C:/Godot/godot_console.exe --path Game -- --capture-area1-deck
```
Inspect all 4 PNGs in `.agents/artifacts/area1_captures/` via `read_file` side-by-side against `.agents/artifacts/area1_targets/flow_*.png` (falling back to `.agents/artifacts/beauty_corner/pass2_lookdev_vfx.png` + `pass3_hero.png` if Flow PNGs are absent). Confirm: `48°` isometric framing, `~2m` person-sized mites/swimmers, pitch-black singularity core, visible chasm drop-offs & Bio-Anchor tethers, and zero HUD overlap at `1920×1080` and `1280×800`.

- [ ] **Step 4: Run the full 4-Gate Verification Suite + `BeautyCorner` regression check**

Run:
```powershell
powershell -ExecutionPolicy Bypass -File .agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1
C:/Godot/godot_console.exe --path Game res://scenes/BeautyCorner.tscn -- --capture-pass3
```
Expected: `0 Warning(s), 0 Error(s)`, all Debug & Release xUnit tests (`130+`) pass with `0` skipped, `SMOKE OK`, and `BeautyCorner` `--capture-pass3` exits `0`.

- [ ] **Step 5: Write Walkthrough Artifact and commit Task 4**

Write `.agents/artifacts/walkthroughs/area1-isometric-stadium-template.md` recording modified files, fresh command outputs, and screenshot paths, then commit:
```powershell
git add Game/src/ .agents/artifacts/walkthroughs/area1-isometric-stadium-template.md
git commit -m "feat(area1): wire authoritative Area1ArpgHud, isometric camera, and Campaign controls"
```
