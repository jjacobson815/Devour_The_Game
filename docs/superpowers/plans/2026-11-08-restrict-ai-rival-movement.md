# Restrict AI Rival Movement Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a toggle in the Seeding Lobby and an in-run hotkey (<kbd>F6</kbd>) to restrict AI Rivals from moving, freezing them in place as stationary singularities.

**Architecture:** The simulation layer (`Accretion.Core`) adds an authoritative `AllowRivalMovement` toggle on `SimHost` and `Arena`, which clamps rival velocity to zero and suppresses `RivalBrain` steering and warp blink. The Godot presentation layer (`Game/src`) binds this setting to a Lobby UI toggle and an in-run hotkey (<kbd>F6</kbd>) with HUD notification banner feedback.

**Tech Stack:** C# 12 / .NET 8, Godot 4 (.NET mono), xUnit.

**Spec:** [`docs/superpowers/specs/2026-11-08-restrict-ai-rival-movement-design.md`](file:///c:/Users/User/Desktop/Devour_The_Game/docs/superpowers/specs/2026-11-08-restrict-ai-rival-movement-design.md)

## Global Constraints
- **Zero heap allocations** inside `SimHost.Step()`, `Arena.Step()`, `RivalBrain.Decide()`, or frame loops.
- Sim vs presentation separation: all combat & movement decisions in `Accretion.Core`; Godot handles input translation & UI visuals.
- Fully deterministic 60 Hz physics.

## Review Focus
1. Rival position remaining strictly fixed across multiple ticks when restricted.
2. WarpBlink mobility skill never triggering while restricted.
3. Lobby toggle setting properly propagating into `SimHost` on match launch.
4. Mid-run hotkey (<kbd>F6</kbd>) immediately affecting active simulation and showing HUD feedback.
5. All existing 55 unit tests and headless smoke verification passing.

---

### Task 1: Core Authoritative Sim Support for `AllowRivalMovement`

**Files:**
- Modify: `Game/Accretion.Core/Rpg/Arena.cs`
- Modify: `Game/Accretion.Core/Rpg/RivalBrain.cs`
- Modify: `Game/Accretion.Core/Sim/SimHost.cs`
- Test: `Game/Accretion.Tests/RpgTests.cs`

**Interfaces:**
- Produces:
  - `Arena.AllowRivalMovement` (bool)
  - `SimHost.AllowRivalMovement` (bool)
  - `RivalBrain.Decide` handling when `!arena.AllowRivalMovement`

- [ ] **Step 1: Write the failing unit test in `RpgTests.cs`**
  Add `RivalBrain_WhenMovementRestricted_RemainsStationaryAndEmitsZeroMove()`:
  - Create `Arena` with `AllowRivalMovement = false`.
  - Add player and rival.
  - Record rival starting position.
  - Call `arena.Step()` for 60 ticks.
  - Assert rival position is identical to starting position and velocity is `Vector2.Zero`.

- [ ] **Step 2: Run test to verify it fails**
  Run: `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --filter "FullyQualifiedName~RivalBrain_WhenMovementRestricted"`
  Expected: FAIL (compilation error or position changed).

- [ ] **Step 3: Implement `AllowRivalMovement` in `Arena`, `RivalBrain`, and `SimHost`**
  - In `Arena.cs`: add `public bool AllowRivalMovement { get; set; } = true;`. In `ApplyMovement`, if `s.IsRival && !AllowRivalMovement`, set `at.Velocity = Vector2.Zero;`.
  - In `RivalBrain.cs`: In `Decide`, if `!arena.AllowRivalMovement`, zero `cmd.Move = Vector2.Zero;` and clear mobility bit `cmd.Buttons &= ~InputCmd.BtnMobility;`.
  - In `SimHost.cs`: add `public bool AllowRivalMovement` property that propagates to all active arenas in `Arenas`.

- [ ] **Step 4: Run tests to verify all pass**
  Run: `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj`
  Expected: PASS (all 56 tests pass).

- [ ] **Step 5: Commit changes**
  ```bash
  git add Game/Accretion.Core/ Game/Accretion.Tests/
  git commit -m "feat(sim): add AllowRivalMovement toggle to SimHost and Arena"
  ```

---

### Task 2: Presentation Layer Lobby Toggle, In-Run Hotkey, and HUD Banner

**Files:**
- Modify: `Game/src/TitleAndLobbyOverlay.cs`
- Modify: `Game/src/GameRoot.cs`

**Interfaces:**
- Consumes:
  - `SimHost.AllowRivalMovement`
  - `Arena.AllowRivalMovement`
- Produces:
  - `TitleAndLobbyOverlay.SelectedRivalMovement` (bool)
  - `TitleAndLobbyOverlay.LaunchRunRequested` with `allowRivalMovement` parameter
  - In-run <kbd>F6</kbd> hotkey toggling `_host.AllowRivalMovement` with HUD warning banner

- [ ] **Step 1: Add Lobby Toggle to `TitleAndLobbyOverlay.cs`**
  - Add `private Button _rivalMoveToggleBtn = null!;` and `public bool SelectedRivalMovement { get; private set; } = true;`.
  - In `BuildLobbyView`: add toggle button to `configRow`.
  - Add helper `UpdateRivalMoveVisuals()` styling the button (`Rivals Move: ON` / `Rivals Move: OFF (Stationary)`).
  - Update `LaunchRunRequested` signature to `Action<Archetype, int, ulong, bool>?`.

- [ ] **Step 2: Update `GameRoot.cs` to wire lobby launch and in-run hotkey**
  - Update `WireOverlayEvents` to pass `SelectedRivalMovement` into `StartNewRun`.
  - In `StartNewRun`, assign `_host.AllowRivalMovement = allowRivalMovement;`.
  - In `HandleRunInput`, when `Key.F6` is pressed, toggle `_host.AllowRivalMovement`, update all active arenas, and invoke `_hud.ShowWarning(_host.AllowRivalMovement ? "RIVAL MOVEMENT: ENABLED" : "RIVAL MOVEMENT: RESTRICTED (FROZEN)", 2.5);`.

- [ ] **Step 3: Compile Godot Game project**
  Run: `dotnet build Game/Accretion.Game.csproj`
  Expected: Build succeeded with 0 errors.

- [ ] **Step 4: Run unit tests and headless smoke test**
  Run: `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj`
  Run: `C:\Godot\godot_console.exe --path Game --headless -- --smoke`
  Expected: All tests pass and `SMOKE OK`.

- [ ] **Step 5: Commit changes**
  ```bash
  git add Game/src/
  git commit -m "feat(ui): add lobby toggle and F6 hotkey to restrict AI rival movement"
  ```
