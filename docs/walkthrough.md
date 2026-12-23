# Accretion — M2 / M2.5 Architectural & Visual Walkthrough

> [!NOTE]
> For newer milestone and feature walkthroughs (M3–M5, Beauty Corner, Area 1 Isometric Stadium, and Web/WASM bridge), see `../.agents/artifacts/walkthroughs/`.

This walkthrough summarizes the Milestone 2 & M2.5 architectural, rendering, and specification milestones connecting the deterministic `Accretion.Core` simulation to the Godot 4 3D presentation layer.

---

## 1. Visible 3D Terrain Barriers

Terrain barrier walls are generated deterministically in `Accretion.Core` and rendered as 3D extruded barrier volumes in Godot:

- **Core Geometry (`Game/Accretion.Core/World/TerrainBarrierGeometry.cs`)**:
  - `TerrainBarrierGeometry` computes allocation-free 3D box corners and outward face normals (`BarrierBox3D`) for each unbroken, non-degenerate `TerrainWallSegment` (`CountRenderableBarriers`, `ComputeBarrierBox`).
  - Shared vertex-count invariants (`UnindexedVerticesPerBarrier = 30`, `IndexedVerticesPerBarrier = 20`) are verified deterministically in `Game/Accretion.Tests/TerrainBarrierMeshTests.cs`.
- **Godot Mesh & Material (`Game/src/TerrainMeshBuilder.cs`)**:
  - `TerrainMeshBuilder.Build(GravityWorld world, int tier)` builds `TerrainBarriers` (`MeshInstance3D`) via `BuildBarrierMesh(GravityWorld world)` and `EmitBarrierQuad(...)`, with outward-facing triangle winding corrected across floor, bridge, ridge, and barrier primitives, flat `LowerBasin` terrain floor quads skipped (when not `Ramp`/`Bridge`) so `depth_grid.gdshader` renders beneath open water, and `ChasmMist` planes emitted per `ElevationBand.Chasm` plateau.
  - `CreateBarrierMaterial(int tier)` inherits `CreateTerrainMaterial(int tier)` (`RenderPriority = -1`, `show_walls = true`, and tier-specific `wall_color` parameters).
- **ARPG Terrain Shader (`Game/shaders/terrain_arpg.gdshader`)**:
  - Adds `uniform bool show_walls = false;` and `uniform vec4 wall_color : source_color`, keeping walls opaque (no `ALPHA` transparency override).
  - Projects dual-layer submerged Voronoi caustics and directional wet specular sheen (`aq_factor` fading from `1.0` on Tiers 1–2 to `0.0` at Tier 5) alongside height-based crest glow (`smoothstep(0.55, 1.0, v_height)`), fresnel rim lighting, stratified rock/coral bands, and emissive veins.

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
  - **Unit Tests (`Game/Accretion.Tests/`)**: **106 passing unit tests across Debug and Release** configurations (prior M2.5 baseline), covering deterministic physics, compound ARPG stat scaling, 12–15 min M2.5 pacing & collapse floor clamping, Rival AI FSM, SDR networking, and `TerrainBarrierGeometry` mesh invariants.
  - **Engine Verification (M2.5 Baseline)**: `dotnet build Game/Accretion.sln` (0 warnings, 0 errors), headless `--smoke` check (`SMOKE OK`), and `--capture-docs` 5-tier visual review suite.

---

## 5. 3D Volumetric Organisms, Singularity Vortex, Submerged Camera & Tier 2 HUD Units (2026-11-14)

- **Active Renderer (`Game/project.godot`)**: Uses `Forward+` (`renderer/rendering_method="forward_plus"`) to support PBR directional lighting, `MultiMeshInstance3D` 3D batches, and full-scene `CanvasLayer` `hint_screen_texture` refraction.
- **3D Volumetric Organelles, Contact Shadows & Multi-Part Boss (`Game/src/MultiMeshBridge.cs`, `Game/shaders/organelle_3d.gdshader`)**:
  - Tiers 1–2 render matter and organisms via 3D `SphereMesh` (`RadialSegments = 24`, `Rings = 16`, `RenderPriority = -1`) shaded with view-space directional lighting, hemisphere ambient self-shadowing, subsurface scattering, wet specular highlights, flagellar undulation, and jelly membrane wobble, paired with a secondary `QuadMesh` contact-shadow `MultiMeshInstance3D` (`ContactShadowShaderSource`, `RenderPriority = -2`).
  - `MitoticLeviathan` is uploaded as a 10-part 3D MultiMesh assembly (`LeviathanSubInstanceHeadroom = 128`: translucent outer cytoplasm dome, bumped inner nucleus, orbiting mitochondria, and glossy vacuoles).
  - `ArenaView` sets `useOrganismPool = tier == ScaleTiers.MinTier && _poolsInitialized && !layer.Bridge.Is3DOrganelleLayer` so Tier 1 uses 3D MultiMesh organisms, keeping `OrganismVisual` (`AmoebaVisual.tscn`, `RotiferVisual.tscn`, `CiliateVisual.tscn`) solely as a fallback. Cosmic Tiers 3–5 continue using `matter_disc.gdshader` `PlaneMesh` billboards; `cytoplasm_depth.gdshader`, `abyssal_depth.gdshader`, and `abyssal_matter.gdshader` are superseded.
- **3D Volumetric Singularity & Pooled Cavitation Bubbles (`Game/src/SingularityVisual.cs`, `Game/shaders/accretion_disk_3d.gdshader`, `Game/shaders/accretion_disk.gdshader`, `Game/shaders/gravitational_lensing.gdshader`)**:
  - Replaces flat disc visuals with a 3D black `HorizonMesh` sphere with Fresnel Einstein photon ring and top-left specular dome glint (`RenderPriority = 2`), a 48×48 subdivided `FunnelMesh` (`accretion_disk_3d.gdshader`, `RenderPriority = 2`) with vertex-displaced 1/r well and 3D spiral wave crests, translucent `VortexShell` (`RenderPriority = 2`), quad-footprint-compensated `gravitational_lensing.gdshader` (`v_screen_scale`, `RenderPriority = 1`), `192` pooled 3D `CavitationBubbles` (`MultiMeshInstance3D`), and 3D boss dome (`BossDomeMesh`, `RenderPriority = 3`) + dual inner nuclei (`BossNucleusA`/`B`).
- **Aqueous Lighting, Parallax Hex Matrix & Submerged Camera Compositing (`Game/src/ArenaView.cs`, `Game/shaders/depth_grid.gdshader`, `Game/shaders/submerged_camera.gdshader`, `Game/shaders/foreground_bokeh_debris.gdshader`)**:
  - Disables camera-blackout distance fog (`_env.FogEnabled = false`), configures bright aqueous ambient + `SunKeyLight`, and blends `depth_grid.gdshader` (`RenderPriority = -2`, 3-layer parallax-occluded sunken hexagonal extracellular matrix pit using `(INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz` + Voronoi caustics + safe `smoothstep` edge bounds) across Tiers 1–2 into cosmic deep space in Tiers 3–5.
  - Adds `96` camera-space foreground bokeh particles and rising refractive micro-bubbles (`foreground_bokeh_debris.gdshader`, `RenderPriority = 3`).
  - Runs `submerged_camera.gdshader` as `shader_type canvas_item;` on `SubmergedLensLayer` (`CanvasLayer` at `Layer = -1`, `ColorRect` with `MouseFilter = Ignore`) beneath `HudOverlay` (`Layer = 1`) and `CodexOverlay` (`Layer = 20`) so `hint_screen_texture` captures and refracts **both opaque and transparent 3D passes** instead of overwriting transparent 3D meshes.
- **Tier 2 `ng` HUD & Floating Combat Popups (`Game/src/HudOverlay.cs`)**:
  - Added `Tier2MaxMassNg = 100.0f` and unified `FormatScientificKg`, `FormatNextTierMass`, and `FormatAbsorbedMassPopup` so Tier 2 renders nanogram (`ng`) readouts and `+Mass Absorbed` combat popups instead of `"Tons"`, while Tiers 3–5 display scientific `kg`.
- **Verification Status (Verified 2026-11-18):** All 4 `run-verification-gate.ps1` gates passed (`dotnet build Game/Accretion.sln` `0 Warning(s), 0 Error(s)`; `dotnet test` `106/106` Debug & `106/106` Release, `0 Skipped`; `C:\Godot\godot_console.exe --path Game --headless -- --smoke` `SMOKE OK ticks=600 tier=1 mass=-13.428 level=1 consumed=280`), and `C:\Godot\godot_console.exe --path Game -- --capture-docs` captured and visually verified all 5 `1920x1080` onboarding screenshots in `vault/Onboarding/assets/screenshots/` with zero shader/runtime errors.
