# Food Visibility & Skill Responsiveness Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Resolve food invisibility at 2x camera zoom, sparse matter distribution, unresponsive skill taps, and lack of visual/HUD feedback for active skills.

**Architecture:**
- Enlarge `SubThreshold` matter quad scale in `MultiMeshBridge` and intensify glow in `matter_disc.gdshader`; set generous `CustomAabb` to defeat frustum culling.
- Stratify food generation onto a deterministic jittered grid in `TierSpawner.cs` and boost `RelativeMass` & `MassGainPerRel` for rapid HUD mass feedback without breaking zero-allocation or determinism invariants.
- Latch Q/W/E/R skill inputs in `GameRoot._UnhandledInput` and clear move targets on Warp Blink.
- Dynamically scale and flare disk shaders in `SingularityVisual` and `ArenaView` during `SurgeTicks` and `JetTicks`; render `[ACTIVE]` skill state and timers in `HudOverlay`.

**Tech Stack:** C# .NET 8, Godot 4.7+, Godot Shaders, xUnit.

**Spec:** USER_REQUEST

## Global Constraints
- `Accretion.Core` must remain 100% free of Godot dependencies.
- `TierSpawner.Generate` must remain 100% deterministic for a given `(worldSeed, tier, count)`.
- `GravityWorld.Step()` must allocate exactly 0 managed bytes per frame in steady state.
- Project build must produce 0 warnings and 0 errors: `dotnet build Accretion.Game.csproj`.
- Test suite must pass 100%: `dotnet test Accretion.Tests\Accretion.Tests.csproj`.
- Headless smoke test must pass: `& "C:\Godot\godot_console.exe" --path . --headless -- --smoke` outputs `SMOKE OK`.

## Review Focus
1. Determinism across platforms in `TierSpawner`: Grid stratification must use `DetRng` without floating point platform divergence or collection allocations.
2. Allocations in `GravityWorld.Step`: Verify that increasing mass and eating ambient food creates no per-tick heap allocations.
3. Input latching race condition: Ensure that quick key presses in `_UnhandledInput` are consumed in `BuildInput()` and reset cleanly without getting stuck on.
4. Frustum culling edge cases: Verify camera at extreme zoom (`_zoom = 4f`) or fast panning never drops MultiMesh instances.
5. Visual feedback reset: Verify that when `SurgeTicks` or `JetTicks` reach 0, singularity visuals smoothly reset to base archetype colors and normal disk sizes.

---

### Task 1: Food Visibility & MultiMesh Culling

**Files:**
- Modify: `Game/src/MultiMeshBridge.cs`
- Modify: `Game/shaders/matter_disc.gdshader`

**Interfaces:**
- Consumes: `AttractableBody.Mass`, `AttractableBody.Class`
- Produces: Scaled MultiMesh instances with persistent AABB bounds, brighter shader albedo and sharpened alpha rim.

- [x] **Step 1: Set CustomAabb on MultiMeshInstance3D in `MultiMeshBridge.cs`**
  Add `CustomAabb = new Aabb(new Vector3(-1200f, -200f, -1200f), new Vector3(2400f, 400f, 2400f))` in `Bind()` so Godot frustum culler never hides matter during pan/zoom.

- [x] **Step 2: Increase SubThreshold visual scale in `MultiMeshBridge.Upload()`**
  Update scale calculation for default bodies (`_` case in `b.Class switch`) to `3.6f + 2.2f * Mathf.Sqrt(b.Mass)` (from `1.2f + 1.4f * Mathf.Sqrt(b.Mass)`).

- [x] **Step 3: Enhance matter orb visibility in `Game/shaders/matter_disc.gdshader`**
  Sharpen edge transition with `smoothstep(1.0, 0.82, d)` and increase core brightness to `COLOR.rgb * (0.95 + 0.85 * spec)` so matter orbs pop brightly against space.

- [x] **Step 4: Verify compilation**
  Run: `dotnet build Accretion.Game.csproj`
  Expected: 0 warnings, 0 errors.

---

### Task 2: Food Distribution & Player Growth Rate

**Files:**
- Modify: `Game/Accretion.Core/World/TierSpawner.cs`
- Modify: `Game/Accretion.Core/Physics/GravityWorld.cs`
- Test: `Game/Accretion.Tests/ScaleAndSeedTests.cs`
- Test: `Game/Accretion.Tests/PhysicsTests.cs`

**Interfaces:**
- Consumes: `worldSeed`, `tier`, `count`
- Produces: Stratified jittered `SpawnEntity` array with tuned `RelativeMass` (0.08f..0.35f) and `MassGainPerRel = DecadesPerTier / 200.0f`.

- [x] **Step 1: Write test for stratified matter distribution and mass gain in `ScaleAndSeedTests.cs`**
  Add test verifying SubThreshold matter covers all 4 quadrants evenly with no empty clusters near origin.

- [x] **Step 2: Implement stratified jittered grid in `TierSpawner.cs`**
  In `TierSpawner.Generate()`, calculate grid dimensions `cols = (int)MathF.Ceiling(MathF.Sqrt(subCount))` and `rows = (subCount + cols - 1) / cols`. For each sub-threshold index, compute grid cell jitter within cell boundaries `[-E, E]`. Set `RelativeMass = rng.Range(0.08f, 0.35f)`.

- [x] **Step 3: Update `MassGainPerRel` in `GravityWorld.cs`**
  Set `public const float MassGainPerRel = (float)(ScaleTiers.DecadesPerTier / 200.0);`

- [x] **Step 4: Run test suite**
  Run: `dotnet test Accretion.Tests\Accretion.Tests.csproj`
  Expected: All 44 tests pass (including 0 bytes allocation check).

---

### Task 3: Skill Input Latching & Movement Responsiveness

**Files:**
- Modify: `Game/src/GameRoot.cs`
- Modify: `Game/Accretion.Core/Rpg/Arena.cs`

**Interfaces:**
- Consumes: Input events `skill_mobility`, `skill_primary`, `skill_offensive`, `skill_ultimate`
- Produces: `InputCmd.Buttons` with latched inputs and cleared `_hasMoveTarget` on mobility dash.

- [x] **Step 1: Add `_skillLatch` bitmask and latch inputs in `GameRoot.cs`**
  In `_UnhandledInput`, latch `skill_mobility`, `skill_primary`, `skill_offensive`, and `skill_ultimate`. When `skill_mobility` is triggered, set `_hasMoveTarget = false`.

- [x] **Step 2: Merge latched inputs in `BuildInput()`**
  Combine `_skillLatch` into `b`, reset `_skillLatch = 0`, and ensure `_hasMoveTarget = false` whenever `BtnMobility` is active and player is not holding click.

- [x] **Step 3: Make dash & rail slingshot punchy in `Arena.cs`**
  In `Arena.Cast`:
  - `SkillId.WarpBlink`: increase distance to `240f * s.Stats.Agility + 100f`
  - `CastRail`: increase impulse to `650f`

- [x] **Step 4: Verify compilation & tests**
  Run: `dotnet build Accretion.Game.csproj`
  Run: `dotnet test Accretion.Tests\Accretion.Tests.csproj`
  Expected: 0 errors, all tests pass.

---

### Task 4: Singularity Visual Skill Flares & HUD Active Feedback

**Files:**
- Modify: `Game/src/SingularityVisual.cs`
- Modify: `Game/src/ArenaView.cs`
- Modify: `Game/src/HudOverlay.cs`

**Interfaces:**
- Consumes: `s.SurgeTicks`, `s.JetTicks`, `at.InfluenceRadius`
- Produces: Expanded glowing accretion disk on Surge (`W`), flaring spin/color on Quasar Jet (`R`), and `[ACTIVE]` indicators with timers on `HudOverlay`.

- [x] **Step 1: Update `SingularityVisual.UpdateVisual` signature and shader updates**
  Add parameters `int surgeTicks = 0, int jetTicks = 0, float influenceRadius = 0f`.
  - When `surgeTicks > 0`: expand disk scale to `Mathf.Max(diskSize * 1.8f, influenceRadius * 1.2f)` and set `intensity` to `3.6f`.
  - When `jetTicks > 0`: multiply spin speed by 3.8f and flare `inner_color` to bright white-hot cyan (`new Color(2.5f, 2.8f, 3.0f)`).
  - When inactive, restore base parameters.

- [x] **Step 2: Update `ArenaView.Refresh` to pass skill states**
  Call `v.UpdateVisual(..., s.SurgeTicks, s.JetTicks, at.InfluenceRadius * rScale)`.

- [x] **Step 3: Update `HudOverlay.cs` skill bar and labels**
  In `_Process`:
  - For slot 1 (`Gravitational Surge`): if `s.SurgeTicks > 0`, display `[ACTIVE: {s.SurgeTicks / 60f:0.0}s]` and highlight bar in gold/amber.
  - For slot 3 (`Quasar Jet Beam`): if `s.JetTicks > 0`, display `[ACTIVE: {s.JetTicks / 60f:0.0}s]` and highlight bar in cyan/violet.
  - For ready skills with 0 cooldown, show `[READY]`. For cooling skills, display cooldown timer.

- [x] **Step 4: Verify compilation**
  Run: `dotnet build Accretion.Game.csproj`
  Expected: 0 warnings, 0 errors.

---

### Task 5: End-to-End Verification

- [x] **Step 1: Build project**
  Run: `dotnet build Accretion.Game.csproj`
  Expected: 0 warnings, 0 errors.

- [x] **Step 2: Run all tests**
  Run: `dotnet test Accretion.Tests\Accretion.Tests.csproj`
  Expected: All tests pass with 0 failures and 0 byte allocations in `Step()`.

- [x] **Step 3: Run Godot headless smoke test**
  Run: `& "C:\Godot\godot_console.exe" --path . --headless -- --smoke`
  Expected: Output contains `SMOKE OK`.
