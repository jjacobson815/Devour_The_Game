# Accretion — M2 / M2.5 Architectural & Visual Walkthrough

This walkthrough summarizes the Milestone 2 & M2.5 architectural, rendering, and specification milestones connecting the deterministic `Accretion.Core` simulation to the Godot 4 3D presentation layer.

---

## 1. Visible 3D Terrain Barriers

Terrain barrier walls are generated deterministically in `Accretion.Core` and rendered as 3D extruded barrier volumes in Godot:

- **Core Geometry (`Game/Accretion.Core/World/TerrainBarrierGeometry.cs`)**:
  - `TerrainBarrierGeometry` computes allocation-free 3D box corners and outward face normals (`BarrierBox3D`) for each unbroken, non-degenerate `TerrainWallSegment` (`CountRenderableBarriers`, `ComputeBarrierBox`).
  - Shared vertex-count invariants (`UnindexedVerticesPerBarrier = 30`, `IndexedVerticesPerBarrier = 20`) are verified deterministically in `Game/Accretion.Tests/TerrainBarrierMeshTests.cs`.
- **Godot Mesh & Material (`Game/src/TerrainMeshBuilder.cs`)**:
  - `TerrainMeshBuilder.Build(GravityWorld world, int tier)` builds `TerrainBarriers` (`MeshInstance3D`) via `BuildBarrierMesh(GravityWorld world)` and `EmitBarrierQuad(...)`.
  - `CreateBarrierMaterial(int tier)` configures `ShaderMaterial` with `RenderPriority = 0`, `show_walls = true`, and tier-specific `wall_color` parameters.
- **ARPG Terrain Shader (`Game/shaders/terrain_arpg.gdshader`)**:
  - Adds `uniform bool show_walls = false;` and `uniform vec4 wall_color : source_color`.
  - When `show_walls` is enabled, fragments render height-based crest glow (`smoothstep(0.60, 1.0, v_height)`), fresnel rim lighting, stratified rock/coral bands, and emissive veins.

---

## 2. Dynamic Barrier Fracture & Revision Tracking

Destructible terrain barriers and coral membranes fracture dynamically during gameplay while keeping `Accretion.Core` strictly decoupled from Godot:

- **Simulation (`Game/Accretion.Core/World/TierSpawner.cs` & `Physics/GravityWorld.cs`)**:
  - `ShatterWall(...)` and `TriggerCavitationDash(...)` mark shattered `TerrainWallSegment` / `CoralBarrierSegment` entries (`Broken = 1`), release tethered bodies into `BodyClass.Sub`, and emit `PhysEventKind.WallShattered`.
  - `BiomeTopology.BarrierRevision` and `SyncBrokenWalls(...)` track barrier state transitions with zero heap allocations.
- **Presentation (`Game/src/ArenaView.cs`)**:
  - Each tier `Layer` caches `TerrainBarriers` and its last built `BarrierRevision`, rebuilding the `TerrainBarriers` mesh in place via `TerrainMeshBuilder.BuildBarrierMesh(world)` only when `BarrierRevision` changes (zero node/material allocations).

---

## 3. Tier 2 Abyssal Biosphere Spec Alignment

Tier 2 ("Abyssal Biosphere") is aligned across the design specification (`docs/superpowers/specs/2026-11-09-tier2-abyssal-biosphere-design.md`) and `Game/Accretion.Core/`:

- **Scale & Naming (`Game/Accretion.Core/Scale/ScaleTiers.cs`)**:
  - `ScaleTiers.Names[2]` = `"Abyssal Biosphere"`
  - `ScaleTiers.ApexNames[2]` = `"Abyssal Behemoth"`
- **Apex Boss — Abyssal Behemoth / Probe**:
  - Framed consistently in both the Tier 2 spec and `Accretion.Core` as **Abyssal Behemoth / Probe (giant deep-sea organism & first automated containment drone)**.
  - Implemented as a two-phase encounter in `GravityWorld.cs` transitioning from `AbyssalVisual.AbyssalBehemoth` (`203`) to `AbyssalVisual.ContainmentDrone` (`204`), alongside `AbyssalTrenchGenerator.cs` and `TierSpawner.cs` fauna (`SchoolingKrill`, `ArmoredIsopod`, `StingingSiphonophore`, `VentPyrite`, `CoralMembrane`).

---

## 4. M2.5 Pacing, UX Clarity & Verification Baseline

- **HUD, Collapse Floor & Match Pacing (`vault/07_Milestone_2_Roadmap.md`)**:
  - Steam Deck `1280x800` safe HUD anchoring across skill slots, non-pausing mutation draft cards, tag synergy tracking, off-screen threat radar indicators, and unified tier metadata (`HudOverlay.TierMetaTable`) keeping ascension toasts, objective labels, and mass formatting synchronized across Tiers 1–5.
  - High-contrast mass progress bar (`2px` dark outline, drop shadow, and deep cyan fill) for readability at 0%–100% fill.
  - Tier collapse floor clamping (`Arena.CriticalMassFloor`) in `Singularity.Collapse` and `Arena.Collapse` so lethal mass-shedding never underflows `Log10Mass` below the tier collapse floor on `DefeatCollapsed`.
  - Match summary attribution distinguishing player `COSMIC CONVERGENCE` from AI rival victories.
- **Verification Baseline**:
  - **Unit Tests (`Game/Accretion.Tests/`)**: **106 passing unit tests across Debug and Release** configurations, covering deterministic physics, compound ARPG stat scaling, 12–15 min M2.5 pacing & collapse floor clamping, Rival AI FSM, SDR networking, and `TerrainBarrierGeometry` mesh invariants.
  - **Engine Verification**: `dotnet build Game/Accretion.sln` (0 warnings, 0 errors), headless `--smoke` check (`SMOKE OK`), and `--capture-docs` 5-tier visual review suite.
