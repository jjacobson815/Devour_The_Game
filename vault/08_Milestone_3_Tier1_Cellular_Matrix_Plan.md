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
        MMB["MultiMeshBridge.cs\n(VisualType SDF Encoding & Non-Uniform Scale)"]
        MDS["matter_disc.gdshader\n(5 Biological SDFs via COLOR.a)"]
        CDS["cytoplasm_depth.gdshader\n(Voronoi Cytoplasm, Caustics & Bokeh)"]
        HUD["HudOverlay.MiniMap\n(Chamber Outlines, Pore Gaps, Bio-Radar Blips)"]
    end

    VG --> TS
    TS --> GW
    GW --> AR
    GW --> MMB
    MMB --> MDS
    VG --> HUD
    AR --> HUD
    CDS --> Presentation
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

## Phase 4: Procedural SDF Biological Shaders & Cytoplasm Backdrop (`Godot Presentation`)

- **`Game/src/MultiMeshBridge.cs`**: Encode `BioVisual` into distinct `COLOR.a` bands (`0.95` Vesicle, `0.80` Lipid Membrane, `0.65` Mitochondrion with `1.6x` X-scale elongation, `0.50` Edible Hazard/Apex, `0.35` Lysosome, `0.18` Viral Capsid / Mitotic Boss) and update `CustomAabb` for `E = 1200f` (`ScaleTiers.WorldExtent`). When `skipOrganisms = true` on Tier 1, `MultiMeshBridge.Upload()` zeroes the transforms of `OrganismVisual`-rendered bodies (`MitoticLeviathan`, `MitoticDaughter`, `Lysosome`, `ViralCapsid`, `Mitochondrion`) while keeping ambient `NutrientVesicle`, `LipidMembrane`, `Debris`, and `Ballistic` GPU-instanced.
- **`Game/src/OrganismVisual.cs` & `Game/scenes/organisms/`**: Pooled 2.5D `.tscn` prefabs (`AmoebaVisual.tscn`, `RotiferVisual.tscn`, `CiliateVisual.tscn`) managed by `ArenaView` (`32` Amoebas, `128` Rotifers, `256` Ciliates) with zero per-frame heap allocations.
- **`Game/shaders/amoeba_membrane.gdshader`, `rotifer_cilia.gdshader`, `flagella.gdshader`**: Multi-harmonic pseudopod wobble, spinning anterior cilia crowns, undulating flagella, and a building **spaghettification siphon** deformation (`pull_dir` / `pull_strength` driven by `b.Strain` and `InfluenceRadius` proximity) that tapers the cell neck and streams organelles toward the singularity.
- **`Game/shaders/matter_disc.gdshader`**: Implement procedural 2D SDFs per `COLOR.a` band (shimmering lipid vesicles, bridged membrane nodes, cristae-folded capsules, bubbling lysosomes, icosahedral phages).
- **`Game/shaders/cytoplasm_depth.gdshader` & `Game/src/ArenaView.cs`**: Replace `depth_grid.gdshader` on Tier 1 with an undulating Voronoi cytoplasmic fluid backdrop featuring caustics and out-of-focus bokeh cells (`PlaneMesh` size `8000x8000`).

---

## Phase 5: Organic Bio-Chemical Radar (`Godot Presentation`)

- **`Game/src/HudOverlay.cs` (`MiniMap._Draw`)**:
  - Render live `BioVisual.LipidMembrane` nodes as teal chamber outlines (naturally showing Ion Pores and ruptured wall breaches).
  - Draw pulsing golden blips for Mitochondria (`VisualType == 60`), crimson warning blips for Lysosomes (`110`), Viral Capsids (`120`), and the Mitotic Leviathan / Daughters (`201`/`202`), alongside color-coded rival singularities.

---

## Phase 6: Verification Checklist

- [x] `dotnet build Game\Accretion.Game.csproj` (0 Warnings, 0 Errors)
- [x] `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj` (65/65 Passed)
- [x] `C:\Godot\godot_console.exe --path Game --headless -- --smoke` (`SMOKE OK ticks=600 tier=1 mass=-12.444 level=5 consumed=470`)
- [x] `C:\Godot\godot_console.exe --path Game -- --capture-docs` (5 onboarding screenshots refreshed)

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
