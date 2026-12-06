# 08 - Milestone 3 Roadmap: Tier 1 Level Design Overhaul ("Primordial Cellular Matrix")

> **Status:** Complete & Verified (`main` commit `fd993fb`)  
> **Target Scale Tier:** Tier 1 (`ScaleTiers.WorldExtent = 1200f` / `[-1200, 1200]^2` tissue coordinate space; corrected from stale `2000f` baseline per sim findings)  
> **Prompt Execution Split:**  
> - **Prompt 1A (Gemini 4 Argon — Medium):** Phases 1–3 (`Accretion.Core` Voronoi Tissue Generator, Chained Lipid Wall Physics, Organelle Taxonomy & ATP Surge / Phage Drain, Mitotic Leviathan Cleavage Encounter) + Phase 6 Core Unit Tests.  
> - **Prompt 1B (Gemini 3.8 Flash):** Phases 4–5 (`Godot` Presentation SDF Shaders, Cytoplasm Depth Backdrop, Bio-Chemical Radar in `HudOverlay.MiniMap`) + Headless Smoke Verification & Vault Status Update.

---

## Architectural Overview

```mermaid
flowchart TD
    subgraph Core ["Accretion.Core (Deterministic 60 Hz Sim)"]
        VG["VoronoiTissueGenerator.cs\n(12–16 Lloyd-relaxed cells, Ion Pores)"]
        TS["TierSpawner.cs\n(Tier 1 Bio-Taxonomy & Lipid Chains)"]
        GW["GravityWorld.cs\n(Lipid Rupture Cascade, Viral Tethers, Mitotic Cleavage)"]
        AR["Arena.cs & Singularity.cs\n(ATP Surge Buff, Phage Drain, Twin Daughter Boss)"]
    end

    subgraph Presentation ["Godot 4 Presentation (Game/src & Game/shaders)"]
        MMB["MultiMeshBridge.cs\n(3D SphereMesh, Contact Shadows & 10-Part Boss)"]
        O3D["organelle_3d.gdshader\n(3D Lighting, SSS, Specular & Wobble)"]
        DGS["depth_grid.gdshader\n(Parallax Hex Matrix, Voronoi Caustics & Bokeh)"]
        SV["SingularityVisual.cs + accretion_disk_3d\n(3D Horizon Sphere, Warped Funnel & 192 Bubbles)"]
        SUB["ArenaView + submerged_camera + foreground_bokeh\n(CanvasLayer Lens, God-Rays & 96 Micro-Bubbles)"]
        HUD["HudOverlay.MiniMap\n(Chamber Outlines, Pore Gaps, Bio-Radar Blips)"]
    end

    VG --> TS
    TS --> GW
    GW --> AR
    GW --> MMB
    MMB --> O3D
    AR --> SV
    VG --> HUD
    AR --> HUD
    DGS --> Presentation
    SUB --> Presentation
```

---

## Phase 1: Deterministic Voronoi Tissue Generator & Chained Lipid Wall Physics (`Accretion.Core`)

### 1.1 Files to Create / Modify
- **[NEW]** `Game/Accretion.Core/World/VoronoiTissueGenerator.cs`
- **[MODIFY]** `Game/Accretion.Core/Scale/ScaleTiers.cs` (`WorldExtent = 1200f` uniform global constant across all tiers)
- **[MODIFY]** `Game/Accretion.Core/World/TierSpawner.cs`
- **[MODIFY]** `Game/Accretion.Core/Physics/Types.cs`
- **[MODIFY]** `Game/Accretion.Core/Physics/GravityWorld.cs`

### 1.2 Data Structures & Method Signatures
In `Game/Accretion.Core/World/VoronoiTissueGenerator.cs`:
```csharp
namespace Accretion.Core.World;

public enum ChamberArchetype : byte
{
    ApexCore = 0,         // Central chamber [0,0]: houses Mitotic Leviathan
    Nursery = 1,          // 4 peripheral safe chambers; centres serve as fixed spawn anchors 0–3
    MitochondrialHub = 2, // High concentration of ATP-yielding Mitochondria
    LysosomePocket = 3,   // Dense volatile acid hazards + rich essence vesicles
    ViralSwarm = 4        // Parasitic Viral Capsid nests
}

public static class BioVisual
{
    public const byte NutrientVesicle = 1;
    public const byte LipidMembrane   = 50;
    public const byte Mitochondrion   = 60;
    public const byte Lysosome        = 110;
    public const byte ViralCapsid     = 120;
    public const byte MitoticLeviathan = 201;
    public const byte MitoticDaughter  = 202;
}

public struct VoronoiCell
{
    public int Index;
    public Vector2 Site;
    public ChamberArchetype Archetype;
}

public struct LipidWallSegment
{
    public Vector2 Start;
    public Vector2 End;
    public int CellA;
    public int CellB;
    public int FirstBodyIndex;
    public int BodyCount;
    public bool HasIonPore;
}

public sealed class TissueMap
{
    public const int MaxCells = 16;
    public const int MaxSegments = 64;
    public readonly VoronoiCell[] Cells = new VoronoiCell[MaxCells];
    public int CellCount;
    public readonly LipidWallSegment[] Segments = new LipidWallSegment[MaxSegments];
    public int SegmentCount;
}
```

### 1.3 Generator & Physics Mechanics
1. **Lloyd-Relaxed Deterministic Voronoi (`VoronoiTissueGenerator.Generate`)**:
   - Seed `12–16` sites in `[-E, E]^2` (`E = 1200f`, `ScaleTiers.WorldExtent`) using `DetRng`. Force Site 0 at `(0, 0)` for the `ApexCore`.
   - Perform **2 deterministic Lloyd relaxation steps** over a fixed `64 x 64` grid sample in `[-E, E]^2` using `stackalloc` accumulators (keeping Site 0 pinned at `(0, 0)`) so chambers form uniform, organic polygons.
   - Classify the 4 most peripheral cells (closest to the 4 quadrant corners) as `ChamberArchetype.Nursery` (whose chamber centres serve as the authoritative fixed spawn anchors 0–3 for player slots 0–3 on run start and grace respawn), Site 0 as `ApexCore`, and remaining intermediate cells deterministically cycled across `MitochondrialHub`, `LysosomePocket`, and `ViralSwarm`.
2. **Chained Lipid Wall Borders & Ion Pores**:
   - Extract shared Voronoi ridges between adjacent cells $(A, B)$ and discretize each ridge into chained lipid nodes (`MatterClass.Tethered`, `VisualType = BioVisual.LipidMembrane`, `MassResistance = rng.Range(3.0f, 5.0f)`, `RelativeMass = 0.45f`).
   - Each lipid node sets `AnchorIndex` to the previous node in the same wall segment (forming a contiguous linked chain).
   - **Permeable Ion Pores**: Leave a `1–2` node gap near the segment midpoint on `Nursery` borders and select intermediate borders so nascent singularities can slip between chambers before reaching membrane rupture threshold.
3. **Structural Collapse / Degradation Physics (`GravityWorld.cs`)**:
   - When a lipid node (`VisualType == BioVisual.LipidMembrane`) is devoured (`PullThreshold >= MassResistance`) or its strain exceeds `MassResistance * TetherBreakStrain`:
     - It converts to `BodyClass.Sub` and is consumed.
     - **Contiguous Cascade**: Adjacent lipid nodes (`bi - 1` and `bi + 1` in the same chain) suffer immediate structural weakening (`MassResistance *= 0.55f`, `Strain += 0.65f * MassResistance`), widening breaches between chambers with zero heap allocations.

---

## Phase 2: Biological Organelle Taxonomy & High-Impact Mechanics (`Accretion.Core`)

### 2.1 Organelle Specifications
- **Nutrient Vesicles (`BioVisual.NutrientVesicle = 1`, `BodyClass.Sub`)**: Dense drift swarms ($R \le 0.5$), `RelativeMass = 0.08..0.30`, `MassResistance = 0.05..0.80`. Instant mass + minor Dark Essence.
- **Mitochondria (`BioVisual.Mitochondrion = 60`, `BodyClass.Tethered`)**: Elongated organelles ($R = 1.8..2.8$), `MassResistance = 1.6..3.2`, `RelativeMass = 1.5..2.8`. On consumption, grants **"ATP Surge"** (`AtpSurgeTicks = 240`, 4 seconds at 60 Hz): `+30%` Increased drift speed (`DriftInc + 0.30f`) and `+25%` Increased gravitational pull (`PullInc + 0.25f`) computed in `Singularity.RecomputeStats()`.
- **Lysosomes (`BioVisual.Lysosome = 110`, `BodyClass.Hazard`)**: Volatile acid bubbles (`MassResistance = 14.0..22.0`, `RelativeMass = 8.0..16.0`). Colliding below threshold triggers a caustic `ShedHit` (`1.25x` shed loss) and bursts the lysosome into 6 collectible acid vesicles; consuming at `PullThreshold >= MassResistance` grants `2.5x` concentrated Dark Essence.
- **Viral Capsids (`BioVisual.ViralCapsid = 120`, `BodyClass.Hazard`)**: Spiky parasitic phages (`MassResistance = 8.0..15.0`, `RelativeMass = 4.0..9.0`) that tether to nearby singularities within `160f` when below threshold, draining `0.15` Dark Essence/tick and applying `2.5f * Dt` velocity drag until shaken off or consumed.

---

## Phase 3: Mitotic Leviathan Cleavage Encounter (`Accretion.Core`)

1. **Phase 1 — Prophase / Metaphase (`BioVisual.MitoticLeviathan = 201`, $R = 40.0$)**:
   - Spawned at `(0, 0)` in `ApexCore` with `Mass = 50f`, `MassResistance = 85f`, and `12` cytoskeletal tethers orbiting at `65f`.
   - Accumulates cleavage stress in `b.Strain` from nearby singularity pull, rail-slingshot hits, or breaking its cytoskeletal tethers.
2. **Phase 2 — Mitotic Cleavage (`BioVisual.MitoticDaughter = 202`, $R = 20.0$ each)**:
   - At 50% integrity (`b.Strain >= 0.5f`), divides in-place inside `GravityWorld.ResolveHorizons()` into twin `MitoticDaughter` nuclei (`Mass = 25f`, `MassResistance = 42f`) without heap allocation (using pre-allocated slot in `Bodies`).
   - Daughter nuclei mutually orbit their barycenter ($\omega = 1.8\text{ rad/s}$) and fire periodic **Spindle Lashes** (velocity impulses every `90` ticks).
   - Consuming both daughter nuclei drops the Tier 1 Exotic Core (`TryDropCore`).

---

## Phase 4: 3D Volumetric Organelles, Parallax Hex Matrix & Submerged Camera (`Godot Presentation`)

- **`Game/src/MultiMeshBridge.cs` & `Game/shaders/organelle_3d.gdshader`**:
  - On Tiers 1–2 (`world.TierIndex <= 2`), `MultiMeshBridge.Bind()` sets `_is3DOrganelleLayer = true` (exposed via `Is3DOrganelleLayer`), instantiates a 3D `SphereMesh` (`RadialSegments = 24`, `Rings = 16`, `RenderPriority = -1`) driven by `organelle_3d.gdshader` (view-space directional key lighting, hemisphere ambient shading, subsurface scattering `sss_strength = 0.65f`, wet specular highlights, flagellar undulation, and organic jelly wobble `wobble_amp = 0.08f`), plus a dedicated `QuadMesh` ground contact-shadow `MultiMeshInstance3D` (`ContactShadowShaderSource`, `RenderPriority = -2`).
  - `MitoticLeviathan` is assembled directly inside the GPU MultiMesh buffer (`LeviathanSubInstanceHeadroom = 128`) as a 10-part 3D volumetric cell (translucent outer dome membrane, raised 3D pink chromatin nucleus, orbiting mitochondria, and glossy vacuoles).
  - `ArenaView` disables `useOrganismPool` whenever `layer.Bridge.Is3DOrganelleLayer` is `true`, keeping `OrganismVisual` (`.tscn` scene pools `AmoebaVisual.tscn`, `RotiferVisual.tscn`, `CiliateVisual.tscn` + `amoeba_membrane.gdshader`, `rotifer_cilia.gdshader`, `flagella.gdshader`) strictly as a dormant fallback if `organelle_3d.gdshader` is unavailable.
  - `Game/shaders/matter_disc.gdshader` remains active for `PlaneMesh` billboards on cosmic Tiers 3–5; `cytoplasm_depth.gdshader` is superseded.
- **`Game/src/SingularityVisual.cs`, `Game/shaders/accretion_disk_3d.gdshader` & `Game/shaders/gravitational_lensing.gdshader`**:
  - Renders the singularity as a 3D pitch-black `HorizonMesh` sphere with a Fresnel Einstein photon ring and top-left specular dome reflection (`HorizonShaderCode`, `RenderPriority = 2`), a 48×48 subdivided `FunnelMesh` (`accretion_disk_3d.gdshader`, `RenderPriority = 2`) displacing a 1/r gravitational well and 3D spiral wave crests with Voronoi caustics, `VortexShell`, quad-footprint-compensated `gravitational_lensing.gdshader` (`v_screen_scale`, `RenderPriority = 1`), and `192` pooled `CavitationBubbles` (`MultiMeshInstance3D`).
  - Includes boss-mode 3D volumetric dome (`BossDomeMesh`, `RenderPriority = 3`) and dual inner nuclei (`BossNucleusA`/`B`) for `MitoticLeviathan` / `MitoticDaughter` encounter visuals.
- **`Game/shaders/depth_grid.gdshader`, `Game/src/ArenaView.cs`, `Game/shaders/submerged_camera.gdshader` & `Game/shaders/foreground_bokeh_debris.gdshader`**:
  - `ArenaView.ConfigureWorldEnvironment()` disables top-down camera-blackout distance fog (`_env.FogEnabled = false`), activates bright aqueous ambient lighting (`AmbientLightEnergy = 1.25f`) and `SunKeyLight`, and drives `aqueous_factor` (`1.0` across Tiers 1–2, fading to `0.0` at Tier 5).
  - `depth_grid.gdshader` (`RenderPriority = -2`, opaque, `PlaneMesh` size `8000x8000`) renders dark biological fluid layers, Voronoi cytoskeleton strands, animated Voronoi caustic ripples, and a 3-layer 3D parallax-occluded sunken hexagonal extracellular matrix pit computed from `(INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz`.
  - `foreground_bokeh_debris.gdshader` (`RenderPriority = 3`) renders `96` camera-space microscopic bokeh particulates and rising refractive micro-bubbles on `_cam` (`QuadMesh` size `0.28x0.28`) reacting to camera velocity and skill turbulence impulses.
  - `SubmergedLensLayer` (`CanvasLayer` at `Layer = -1`) renders a full-rect `ColorRect` (`MouseFilter = Ignore`) with `submerged_camera.gdshader` (`shader_type canvas_item;`) so `hint_screen_texture` samples the complete composited 3D viewport (opaque + transparent passes) for fluid `SCREEN_UV` refraction, diagonal volumetric god-rays, and an abyssal teal perimeter vignette below `HudOverlay` (`Layer = 1`).

---

## Phase 5: Organic Bio-Chemical Radar (`Godot Presentation`)

- **`Game/src/HudOverlay.cs` (`MiniMap._Draw`)**:
  - Render live `BioVisual.LipidMembrane` nodes as teal chamber outlines (naturally showing Ion Pores and ruptured wall breaches).
  - Draw pulsing golden blips for Mitochondria (`VisualType == 60`), crimson warning blips for Lysosomes (`110`), Viral Capsids (`120`), and the Mitotic Leviathan / Daughters (`201`/`202`), alongside color-coded rival singularities.

---

## Phase 6: Verification Checklist

- [x] `dotnet build Game/Accretion.sln --nologo -v q` (`0 Warnings, 0 Errors`)
- [x] `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj` (`106/106` Passed in Debug & Release)
- [x] `C:\Godot\godot_console.exe --path Game --headless -- --smoke` (`SMOKE OK ticks=600 tier=1 mass=-13.428 level=1 consumed=280`)
- [x] `C:\Godot\godot_console.exe --path Game -- --capture-docs` (5 onboarding screenshots refreshed in `vault/Onboarding/assets/screenshots/`)
- [x] **2026-11-14 3D Volumetric & Submerged Camera Overhaul — Verified (2026-11-18):** Passed all 4 `run-verification-gate.ps1` gates (`0` warnings/errors, `106/106` Debug & Release, `SMOKE OK`) and `--capture-docs` visual inspection (`1920x1080` Vulkan Forward+, zero runtime/shader errors).

---

## Phase 7: Lessons Learned & Post-Mortem

### 1. Presentation Lifecycle vs. SimHost Re-instantiation (`ArenaView` Cache Bug)
- **Symptom**: During live gameplay, Tier 1 mobs were completely stationary on the main screen, while the minimap in `HudOverlay` clearly showed yellow and cyan blips moving and orbiting around the player.
- **Root Cause**: On boot (`GameRoot._Ready()`), `StartNewRun()` created an initial `SimHost` (`Host_0`) to provide live 3D backdrop rendering for `TitleState`. During title processing, `ArenaView.Refresh()` instantiated `_layers[1]`, binding its `MultiMeshBridge` to `Host_0.GetArena(1).World`. When the player clicked "Launch Run", a new `SimHost` (`Host_1`) was created, and `HudOverlay` was properly rebound to `Host_1`. However, `ArenaView.Init()` never cleared or rebound `_layers`. `EnsureLayer(1)` returned the cached layer bound to `Host_0`, which was frozen/idle, while `HudOverlay` displayed the active `Host_1`. When progressing to Tier 2, `_layers[2]` was created anew against `Host_1`, which was why Tier 2 moved and orbited while Tier 1 appeared frozen.
- **Resolution**:
  - `ArenaView.Init(SimHost host)` now explicitly frees and clears all cached `_layers` and `_visuals`, resets `_focusTier = -1`, and pre-warms `EnsureLayer(startTier)` directly with the new active host.
  - Codified as an architectural rule in `GEMINI.md` Section 1.3: *SimHost Lifecycle & Presentation Cache Discipline*.

### 2. Tether Strain Dynamics & Initial Mass Resistance Tuning
- **Symptom**: Newly spawned Mitochondria and chained lipid wall nodes sat motionless and unpullable for the initial 35–45% of Tier 1.
- **Root Cause**: Mitochondria spawned with `MassResistance = 1.6..3.2` and lipid walls with `3.0..5.0`, while starting singularity pull threshold was `1.46`, rendering 100% of cellular organelles immune to gravitational pull until several mutation drafts were acquired. Additionally, `Tethered` bodies previously skipped velocity integration (`continue;`) and reset velocity to zero on breaking.
- **Resolution**:
  - Re-tuned initial `MassResistance` in `TierSpawner.cs` to `0.75..1.35` for Mitochondria and `1.05..2.1` for lipid membranes so entry-level singularities can pull and deform matter immediately upon spawning.
  - Added distance-falloff strain, tangential orbital velocity on tether snapping, and autonomous cytoplasmic drift to `GravityWorld.IntegrateRange`.
