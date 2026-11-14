# 07 - Milestone 2 Roadmap (Online PvP, Compound ARPG Scaling & UI Polish)

> **Parent Document:** [[00_Dashboard]] | **Previous:** [[05_Milestone_1_Progress]] · [[06_M1_Remediation_Handoff]]  
> **Specs:** [[01_Pitch_and_Scope]] · [[02_Game_Design_Brief]] · [[03_Technical_Architecture]]  
> **Agent Tooling:** [[Reference/Godot_MCP_and_Skills_Guide]] · `GEMINI.md`  
> **Codebase:** `../Game/`

---

## 🎯 Milestone 2 Objectives

With Milestone 1 (`M1.1–M1.9`) verified at 44/44 unit tests and zero per-tick allocations, Milestone 2 transitions ***Accretion*** from a single-player vertical slice into a feature-complete **Online Competitive & Replayable ARPG** leveraging our new **Godot MCP server (`godot-mcp`)** and **Godot 4 C# Architectural Skills** (`.agents/skills/`).

---

## 🗺️ Checkpoint Roadmap (`M2.1–M2.5`)

### [x] M2.1 — Compound ARPG Stat Pipeline Refactor (`godot-resource-data-engine`)
- **Context:** In M1, `Mods.Apply` multiplied every modifier together (`PullMult *= m.PullMult`), treating every mutation card as an independent `More` multiplier.
- **Scope (`Game/Accretion.Core/Rpg/Defs.cs`, `Singularity.cs`):**
  1. Refactor `Mods` and `Singularity.RecomputeStats()` to implement the canonical compound formula:
     $$\text{FinalStat} = \left(\text{Base} + \sum \text{Flat}\right) \times \left(1 + \sum \text{Increased}\right) \times \prod \left(1 + \text{More}\right)$$
  2. Categorize modifiers cleanly:
     - **Flat:** Core attributes (`Attrs[0..4]`) + flat additions (`DensityAdd`, `SpinAdd`, `ShedResistAdd`, `ThresholdAdd`).
     - **Increased (Additive Bucket):** Standard Mutation Cards (`Defs.Mutations`).
     - **More (Compound Bucket):** 3-Tag Synergies (`Defs.SynergyFor`), Exotic Cores (`Defs.Cores`), and Active Skill bursts (`SurgeTicks`, `JetTicks`).
  3. Recompute `DerivedStats` on dirty events (level-up, draft pick, core socket, tier ascension, skill start/end) so steady-state `SimHost.Step()` does zero redundant math.
- **Verification:** Add xUnit tests in `RpgTests.cs` asserting exact `Flat + Increased + More` arithmetic and zero heap allocations.

---

### [x] M2.2 — Decoupled Combat Payloads & Rival AI FSM Expansion (`godot-arpg-combat-components` & `godot-fsm-contract`)
- **Context:** Expand tactical combat depth and AI rival decision-making inside `Accretion.Core` without introducing Godot node overhead.
- **Scope (`Game/Accretion.Core/Physics/`, `Game/Accretion.Core/Rpg/RivalBrain.cs`, `Arena.cs`):**
  1. **Combat Payloads (`godot-arpg-combat-components`):** Formalize rail-slingshot impacts, hazard mass-shedding collisions, and duel horizon overlaps using stack-allocated `readonly record struct` payloads (`DamagePayload` / `PhysEvent`) carrying source ID, knockback impulse, and mitigation (`ShedResist`, `IsolationTicks`).
  2. **Rival AI State Machine (`godot-fsm-contract`):** Refactor `RivalBrain` into explicit, zero-allocation state handlers:
     - `FarmState`: Grid-stratified cluster farming and tethered matter breaking.
     - `HuntState`: Pursuing smaller singularities within `HuntRange` and lining up `AccretionRailSlingshot` (`E`) shots.
     - `FleeState`: Emergency `WarpBlink` (`Q`) and repulsive slingshot escapes when a larger singularity approaches.
     - `ApexContestState`: Prioritizing `QuasarJetBeam` (`R`) when an `Apex` or *The Great Attractor* is vulnerable (`Progress > 0.6f` or `ClimaxActive`).
- **Verification:** Deterministic xUnit simulation tests verifying AI state transitions and combat payload mitigation.

---

### [x] M2.3 — Presentation FSM, Archetype Select & Codex UI (`godot` MCP + `godot-fsm-contract`)
- **Context:** Build the pre-run and meta-progression UI scenes using the `godot` MCP scene tools and manage screen transitions via `StateMachine<TActor>`.
- **Scope (`Game/scenes/`, `Game/src/`):**
  1. **Scene Authoring via `godot` MCP (`create_scene`, `add_node`, `edit_node`, `update_project_uids`):**
     - Create `scenes/TitleAndLobby.tscn` (Archetype selection: *Schwarzschild Maw*, *Kerr Vortex*, *Quasar Engine*; Single-Player vs. Host/Join P2P Lobby).
     - Create `scenes/CodexOverlay.tscn` (Environmental Containment lore logs unlocked across Tiers 1–5 and discovered Mutations/Exotic Cores).
  2. **UI State Machine (`godot-fsm-contract`):**
     - Implement a clean presentation state machine in `GameRoot` (`TitleState` $\rightarrow$ `LobbyState` $\rightarrow$ `InRunState` $\rightarrow$ `MatchSummaryState`) with proper `Enter()`/`Exit()` cleanup.
- **Verification:** Inspect scene trees and UIDs via `godot` MCP (`get_project_info`, `get_uid`), run via `run_project` + `get_debug_output`, and pass `--smoke`.

---

### [x] M2.4 — Steamworks P2P Networking & Steam Cloud Adapter (`INetTransport` & `SaveStore`)
- **Context:** Wire `Steamworks.NET` into the hardened `M1.9` transport and save interfaces (`PacketCodec.TryDecode*`, `SaveStore.WriteWithRetry`).
- **Scope (`Game/Accretion.Core/Net/`, `Game/src/`):**
  1. Implement `SteamNetTransport : INetTransport` over `ISteamNetworkingSockets` (Valve Steam Datagram Relay) for 2–4 players (1v1 Duel & 4-Player FFA with AI Rival fill) with allocation-free ring buffers (`MockSteamRelayMesh`).
  2. Feed incoming SDR payloads into `SimHost.ReceiveInput` and `SimClient.Receive` (pumped via `steamNet.PumpToHost(_host)` in `GameRoot.StepRunPhysics`).
  3. Wire Steam Lobby creation/join invites, P2P status telemetry in `TitleAndLobbyOverlay`, and `ISteamRemoteStorage` sync/restore in `SaveStore` and `GameRoot`.
- **Verification:** Multi-instance loopback/SDR stress tests, packet fuzzing verification, Godot presentation integration, and `--smoke` verification gate.

---

### [x] M2.5 — Visual Polish, Frame Profiling & Balance Pass (`godot` MCP Runtime Loop)
- **Context:** Close out the remaining M1.9 playtest items (`05_Milestone_1_Progress.md` lines 82–84).
- **Scope:**
  1. Use `godot` MCP (`run_project`, `get_debug_output`) and `--capture-docs` to visually review all 5 scale tiers, shader flares (`SurgeTicks` / `JetTicks`), and `1280x800` Steam Deck HUD anchoring.
  2. Tune essence curves, hazard mass-shedding percentages, and tier ascension pacing across a full 12–15 minute match.
- **Verification:** Full verification gate (`dotnet build`, `dotnet test` in Debug & Release, headless smoke test, and `--capture-docs` 5-tier review suite).

---

## 🏁 Milestone 2 Verification Summary

| Phase | Milestone Scope | Core Assemblies & Systems | Test Suite Status | Verification Gate |
| :--- | :--- | :--- | :--- | :--- |
| **M2.1** | Compound ARPG Stat Pipeline | `Accretion.Core.Rpg` (`DerivedStats`, `Mods`, `Archetypes`) | 43/43 tests pass (Debug & Release) | Verified compound formula: $\text{Base} \times (1 + \sum \text{Inc}) \times \prod(1 + \text{More})$ |
| **M2.2** | Decoupled Combat Payloads & Rival AI FSM | `Accretion.Core.Combat`, `Accretion.Core.Ai` (`RivalBrain`, `RivalBrainFsm`) | 49/49 tests pass (Debug & Release) | Zero-allocation spatial query, combat payload dispatch, behavior trees |
| **M2.3** | Presentation FSM, Archetype Select & Codex UI | `GameRoot` FSM, `TitleAndLobbyOverlay`, `CodexOverlay` | 49/49 tests pass (Debug & Release) | Godot scene tree validation, UID integrity, input routing |
| **M2.4** | Steamworks P2P Networking & Steam Cloud | `SteamNetTransport`, `MockSteamRelayMesh`, `SaveStore` | 55/55 tests pass (Debug & Release) | Allocation-free ring buffers, SDR loopback stress, cloud sync |
| **M2.5** | Visual Polish, 1280x800 HUD & 5-Tier Review | `HudOverlay` (16:10 safe layout), `GameRoot` capture suite | 55/55 tests pass (Debug & Release) | `--smoke` (SMOKE OK, 600 ticks) & `--capture-docs` (All 5 tiers captured) |

### Milestone 2 Quality & Performance Checklist
- **Compile Verification:** `dotnet build Game\Accretion.Game.csproj` $\rightarrow$ 0 Warnings, 0 Errors.
- **Unit Test Suite:** `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj` $\rightarrow$ 55/55 tests passing in both Debug and Release configurations.
- **Zero Steady-State Heap Allocations:** Verified in hot paths (`SimHost.Step`, `GravityWorld.Step`, `MultiMeshBridge`, `SteamNetTransport.PumpToHost`).
- **Headless Smoke Test:** `godot_console.exe --path Game --headless -- --smoke` $\rightarrow$ `SMOKE OK ticks=600 tier=1 mass=-11.247 level=7 consumed=624` (exit 0).
- **Visual Review Suite:** `godot_console.exe --path Game -- --capture-docs` $\rightarrow$ `[DocsCapture] All 5 onboarding screenshots captured. Exiting.` (exit 0; captured 5 tiers, active skill flares, non-pausing draft, and parallax layers).
- **Steam Deck 1280x800 Display Compliance:** Verified HUD margin safety between `_draftRow` (`OffsetTop = -360`, `OffsetBottom = -168`), `skills` bar (`OffsetTop = -150`, `OffsetBottom = -30`), and `MiniMap` (`OffsetTop = 216`, `OffsetBottom = 496`).


## M2.6 UX Clarity & Pacing Remediation Status

### Phase 1-4 Implementation Summary
- **Phase 1 (Skill Descriptions & Binding Clarity)**: Added descriptive action tags (`[Teleport]`, `[3x Pull]`, `[Ram Dash]`, `[6x Eat Boss]`) and keybinding reminders to HUD skill slots.
- **Phase 2 (Mutation Draft Header & Synergies)**: Enhanced draft interface with non-pausing header, draft queue count, slow-mo hint (`[F7]`), and tag affinity tracker (`[Tag: N/3]`).
- **Phase 3 (Threat Radar & Off-Screen Indicators)**: Added direction ticks to mouse reticle, clamped cross-tier radar indicators with distance labels, and filtered out targets separated by >1 scale tier.
- **Phase 4 (Match Summary Attribution & Rival Tier Warnings)**:
  - Updated match summary to distinguish between player and AI rival consumption of the Great Attractor (`COSMIC CONVERGENCE` vs `DEFEAT`).
  - Added dedicated winner stat line for AI rivals (`Winner: AI Rival P{id} ({Archetype}) — Tier {tier}, Mass 10^{mass}`) with player stats explicitly labeled under `"Your Singularity (P0):"`.
  - Added real-time HUD warnings when any living AI rival ascends to a higher scale tier (`ShowSaveWarning($"RIVAL P{r.Id} ASCENDED TO TIER {r.TierIndex} ({ScaleTiers.Names[r.TierIndex]})!", 3.5)`).

### Verification Gate Results
- **dotnet build**: Passed with 0 warnings, 0 errors.
- **dotnet test (Debug)**: Passed (59 passed, 0 failed).
- **dotnet test (Release)**: Passed (59 passed, 0 failed).
- **Headless Smoke Test**: Passed (`SMOKE OK ticks=600 tier=1 mass=-11.247 level=7 consumed=525`).

---

## M2.7 Terrain Barriers, Dynamic Fracture & Tier 2 Spec Sync

### Completed & Synced Deliverables
- **Visible 3D Terrain Barriers (`Game/Accretion.Core/World/TerrainBarrierGeometry.cs`, `Game/src/TerrainMeshBuilder.cs`, `Game/shaders/terrain_arpg.gdshader`)**:
  - Extracted allocation-free 3D barrier box geometry into `TerrainBarrierGeometry` (`CountRenderableBarriers`, `ComputeBarrierBox`, `BarrierBox3D`) shared between Godot mesh generation and xUnit tests (`Game/Accretion.Tests/TerrainBarrierMeshTests.cs`).
  - Wired `TerrainMeshBuilder.CreateBarrierMaterial(int tier)` with `RenderPriority = 0`, `show_walls = true`, and tier-tinted `wall_color` uniforms.
  - Added `show_walls` / `wall_color` branch in `terrain_arpg.gdshader` with crest glow, fresnel rim, stratified rock/coral shading, and emissive veins.
- **Dynamic Barrier Fracture & Revision Tracking (`Game/Accretion.Core/Physics/GravityWorld.cs`, `Game/src/ArenaView.cs`)**:
  - `GravityWorld` tracks wall/barrier fractures (`ShatterWall`, `TriggerCavitationDash` setting `Broken = 1` and emitting `PhysEventKind.WallShattered`) and exposes revision state so `ArenaView` (`Layer.TerrainRoot`) can synchronize and rebuild barrier visuals dynamically when destructible walls shatter.
- **Tier 2 Abyssal Biosphere Spec Alignment (`docs/superpowers/specs/2026-11-09-tier2-abyssal-biosphere-design.md`, `Game/Accretion.Core/`)**:
  - Aligned Tier 2 macro-biological scale and Apex Boss naming (**Abyssal Behemoth / Probe** — giant deep-sea organism & first automated containment drone) between the Milestone 4 design spec and `Accretion.Core` (`ScaleTiers.Names[2]`, `ScaleTiers.ApexNames[2]`, `AbyssalVisual.AbyssalBehemoth`, `AbyssalVisual.ContainmentDrone`, and two-phase encounter logic in `GravityWorld.cs`).
- **Updated Verification Baseline & Walkthrough (`docs/walkthrough.md`)**:
  - Expanded core simulation and barrier mesh test coverage to **100+ passing unit tests across Debug and Release**.
  - Added `docs/walkthrough.md` summarizing M2/M2.5 architectural, visual, and verification milestones.
