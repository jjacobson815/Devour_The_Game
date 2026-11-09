# 05 - Milestone 1 Progress (Playable Vertical Slice)

> **Parent Document:** [[00_Dashboard]] | **Specs:** [[03_Technical_Architecture]] · [[02_Game_Design_Brief]] · [[01_Pitch_and_Scope]]
> **Code:** `../Game/`

## Checkpoints

- [x] **M1.1** Solution, Godot 4 .NET project & pure-C# test harness (`project.godot`, `Accretion.sln`, `Accretion.Core`, `Accretion.Tests`, `Accretion.Game.csproj`)
- [x] **M1.2** Scale rebasing + deterministic seed engine (`Scale/`, `World/TierSpawner.cs`)
- [x] **M1.3** 60 Hz gravity pipeline (`Physics/`: `AttractableBody[]`, spatial hash, SIMD integrator, horizon consumption, mass shedding)
- [x] **M1.4** ARPG systems + AI rivals (`Rpg/`: archetypes, attributes, skills, drafts, cores, `RivalBrain`, `Arena`)
- [x] **M1.5** Host/client packet protocol + dual-mode save (`Net/`, `Sim/`, `Save/`)
- [x] **M1.6** Godot 2.5D visuals, MultiMesh bridge, shaders, HUD (`src/`, `scenes/`, `shaders/`)
- [x] **M1.7** End-to-end verification, non-goal audit, playbook (below)
- [x] **M1.8** Milestone 1 Code Review remediation (`#1–#12`)
- [x] **M1.9** Pre-M2 Error-Handling, Observability & Simulation Resilience Hardening (`Logging/ILog.cs`, `Logging/RotatingFileLog.cs`, `src/GodotLog.cs`, `src/CrashLogger.cs`, non-throwing `PacketCodec.TryDecode*`, save `.bak` fallback/migration/retry telemetry, `GameRoot` tick fail-safe & HUD save-failure warning, simulation boundary invariants)

## Verification Log

| Milestone | Build | Tests (cumulative) | Notes |
| :--- | :--- | :--- | :--- |
| M1.1 | ✅ 0 err | ✅ | Godot.NET.Sdk 4.3.0 restores; `Accretion.Game.csproj` excludes Core/Tests sources |
| M1.2 | ✅ 0 err | ✅ 7 | 40 orders of magnitude (log10 mass `-15..25`), radius clamped to [1,10] |
| M1.3 | ✅ 0 err | ✅ 13 | Median step < 1.5 ms for 2,500 bodies; **0 bytes allocated/step** (Sequential + Pooled) |
| M1.4 | ✅ 0 err | ✅ 23 | 14 mutations, 5 cores, AI rival farms/drafts/flees |
| M1.5 | ✅ 0 err | ✅ 33 | Round-trip (both save modes), tamper detection, host/client sync, v1→v2 migration |
| M1.6 | ✅ 0 err | ✅ 33 | Godot 4.7.2 mono: headless smoke (`--smoke`) OK; windowed run on Intel Iris Xe (Forward Mobile) with no script/shader errors |
| M1.7 | ✅ 0 warn / 0 err | ✅ 33 Debug + ✅ 33 Release | |
| M1.8 (Remediation) | ✅ 0 warn / 0 err | ✅ 39 Debug + ✅ 39 Release | 12/12 remediation items (#1–#12) closed: chunked net deltas, client gravity sync, Great Attractor climax & win/loss outcomes, draft persistence & slot reuse, tethered physics & TetherBroken emission, parallax registration, lensing radius & priority, Deck HUD anchoring, log-domain scaling, schema envelope auth & decompression cap, mouse aim origin, hygiene (.gdignore, .cs.uid cleanup, IDisposable) |
| M1.9 (Hardening) | ✅ 0 warn / 0 err | ✅ 43 Debug + ✅ 43 Release | Engine-agnostic `ILog` (`NullLog` default) + `RotatingFileLog` / `GodotLog` (1 MB rotation, no-throw), `.bak` fallback & schema migration logging, non-throwing `TryDecode*` on network receive paths, `GameRoot._PhysicsProcess` fail-safe halt + error dialog, bounded save retry + HUD warning, simulation boundary `Debug.Assert`/guard clauses |

### Per-frame allocation & renderer audit
- `GravityWorld.Step()` uses preallocated arrays, a counting-sort spatial hash, and `IThreadPoolWorkItem` workers (`IntegratorMode.Pooled`, the default) + a reused `CountdownEvent`. `GC.GetAllocatedBytesForCurrentThread` delta is asserted to be `0` in `PhysicsTests.Step_Allocates_Zero_Bytes_Per_Frame`.
- `IntegratorMode.ParallelFor` (literal `Parallel.For`) is also provided and proven bit-identical to the other modes, but allocates a few bytes in the TPL; it is not the default.
- Render: `renderer/rendering_method="mobile"`, one `MultimeshSetBuffer` call per tier layer per frame, no per-body nodes, unshaded shaders, max 3 tier layers.
- HUD allocations are limited to text updates guarded by change detection.

## Walkthrough & Launch Guide

**Prerequisites:** .NET SDK 8 (`global.json` pins 8.0.423), Godot 4.3+ **.NET** edition (verified with 4.7.2 mono).

```powershell
cd Game
dotnet build Accretion.sln --nologo -v q      # solution file must be named (folder also holds Accretion.Game.csproj)
dotnet test  Accretion.Tests --nologo -v m    # 39 tests, Debug or -c Release
# Launch: open Game/project.godot in Godot .NET, press F5 (main scene res://scenes/Main.tscn)
# Headless smoke:  Godot_console.exe --headless --path Game -- --smoke
```

**Controls:** Move `WASD`/Left Stick · Aim mouse/Right Stick/arrows · Mobility `Space`/LB · Primary `Q`/LMB/RB · Offensive `E`/RMB/LT · Ultimate `R`/RT · Draft `1/2/3` or D-Pad ◄▲►.

**What to try (10–15 min loop):**
1. Pull matter in Tier 1 (cyan motes). Tethered amber matter needs sustained pull; red hazards cause **Mass Shedding**.
2. Level-ups open a **non-pausing** 3-card mutation draft; pick instantly with `1/2/3`.
3. Late in a tier, press `R` (Quasar Jet ×6 pull threshold) to devour the magenta **Apex** and socket an **Exotic Core**.
4. Crossing the radius-10 threshold ascends the tier (position ×0.1, radius → 1); the old tier recedes as a smaller depth layer.
5. Rivals (edge arrows: red = larger/flee, green = smaller/hunt) run the same ruleset. Tier 1–2: one Emergency Quantum Respawn; Tier 3+: Sudden Death.

**Code map:** `Accretion.Core` (zero Godot deps) → `Scale`, `World`, `Physics`, `Rpg`, `Net`, `Sim` (`SimHost` / `SimClient`), `Save`. `Accretion.Game` → `GameRoot` (input + fixed step), `ArenaView` (tier layers), `MultiMeshBridge`, `SingularityVisual`, `HudOverlay`; shaders `gravitational_lensing`, `accretion_disk`, `depth_grid`, `matter_disc`.

## Explicit Non-Goals Audit ([[01_Pitch_and_Scope]] §5)

| # | Non-Goal | Result |
| :--- | :--- | :--- |
| 1 | No genre-switching mini-games | ✅ Every tier runs the same `Arena`/`GravityWorld`/ARPG rules |
| 2 | No humanoid rigging / dialogue trees | ✅ None; only singularity visuals and HUD text |
| 3 | No O(N²) N-body | ✅ Only singularities (≤ 8 attractors) pull; ambient matter never self-attracts |
| 4 | No persistent MMO / dedicated servers | ✅ Listen-host `SimHost` + transport interface; 2–4 player scale |
| 5 | No procedural universe beyond gameplay needs | ✅ One ±1000 arena per tier, seeded matter only |
| 6 | No photoreal asset bloat | ✅ Procedural shaders and flat discs; zero imported meshes |

## Known Gaps / Next Steps (Milestone 2)
- **M1.9 Bridge to Milestone 2 (Completed):** Before exposing `PacketCodec` to untrusted remote P2P traffic over `ISteamNetworkingSockets` and `SaveStore` to `ISteamRemoteStorage` Steam Cloud contention in Milestone 2, M1.9 hardened `Accretion.Core` and `Accretion.Game` in strict dependency order:
  1. `ILog` / `LogContext` / `NullLog` / `Log` in `Accretion.Core.Logging` (zero Godot dependency, zero steady-state allocations).
  2. `RotatingFileLog` + `GodotLog` (`user://logs/errors.log`, 1 MB rotation to `.1`, no-throw) wired into `CrashLogger`.
  3. Recovery-path instrumentation (`SaveStore.Read` / `SaveCodec.Load` `.bak` fallback, `SaveMigrator.Migrate` schema steps, and rejected network packets).
  4. Non-throwing `PacketCodec.TryDecode*` (`TryRead*`) methods wired into `SimClient.Receive` and `SimHost.ReceiveInput` (retaining throwing `Read*` overloads for existing round-trip tests).
  5. Tick-level fail-safe guard in `GameRoot._PhysicsProcess` (logs structured `(tick, playerId, tier)`, halts physics processing, and displays a modal error dialog).
  6. Bounded save retry (`SaveStore.WriteWithRetry` / `TryWriteAtomic`, default 3 attempts) and player-facing HUD warning (`HudOverlay.ShowSaveWarning`).
  7. Invariant checks (`Debug.Assert` and argument guard clauses) across `ScaleRebaser`, `TierSpawner`, `GravityWorld`, `Arena`, `Singularity`, `SimHost`, and `SimClient`.
- **Milestone 2 Resolution (`M2.1–M2.5` Completed):** All remaining Milestone 1 playtest and architecture gaps were resolved across Milestone 2:
  1. **P2P Transport & Steam Cloud (`M2.4`):** Implemented `SteamNetTransport` over `ISteamNetworkingSockets` (SDR) with allocation-free ring buffers, Steam lobby invites, and `SaveStore` sync with `ISteamRemoteStorage`.
  2. **Codex UI & Presentation FSM (`M2.3`):** Authored `CodexOverlay` with all 5 scale tier containment logs, mutation lore, and integrated presentation state machine (`TitleState` $\rightarrow$ `LobbyState` $\rightarrow$ `InRunState` $\rightarrow$ `MatchSummaryState`).
  3. **Visual Review Suite & Deck Safe Margins (`M2.5`):** Expanded `--capture-docs` to capture all 5 scale tiers and active skill flares (`SurgeTicks` / `JetTicks`), and polished the 16:10 Steam Deck (`1280x800`) HUD offsets (`_draftRow` and `MiniMap` clearance).
  4. **Balance & Combat Scaling Pipeline (`M2.1–M2.2`):** Refactored stats into a compound ARPG scaling pipeline (`DerivedStats`) and decoupled combat payloads with state-machine-driven Rival AI (`RivalBrainFsm`).
