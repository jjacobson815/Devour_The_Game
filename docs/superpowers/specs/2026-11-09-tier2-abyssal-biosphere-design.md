# Milestone 4 Design Spec: Tier 2 Level Design Overhaul ("Abyssal Biosphere")

> **Target Scale Tier:** Tier 2 (`ScaleTiers.WorldExtent = 1200f` / `[-1200, 1200]^2` oceanic coordinate space)  
> **Macro-Biological Scale:** Abyssal Biosphere — Bioluminescent plankton, deep-sea arthropods, coral structures, school swarms, abyssal predators.  
> **Apex Boss:** Abyssal Behemoth / Probe (giant deep-sea organism & first automated containment drone).  
> **Status:** Approved Spec (Post Builder-Check Hardening)  
> **Architecture Approach:** Approach 1 (Core-First Phased Architecture)  
> **Execution Model Target:** Gemini 3.8 Flash (High) — Spec optimized with fully inlined formulas, exact method signatures, and strict file boundaries to conserve weekly Argon quota (5% remaining).

---

## 1. Intent and The Why

Following the successful completion of Milestone 3 (Tier 1 "Primordial Cellular Matrix" overhaul with Voronoi cellular tissue, lipid membranes, organelles, and Mitotic Leviathan cleavage), the simulation transitions into **Tier 2: The Abyssal Biosphere**.

Tier 2 represents the jump from microscopic cytology to **macroscopic sub-oceanic abyssal depths** (11,000 meters below surface). Moving beyond generic pellets and circular placeholder shapes, Tier 2 introduces:
1. **Topographical Level Design:** A deep serpentine bathymetric trench flanked by vertical coral shelf walls and active hydrothermal chimney fields.
2. **Hydrodynamic Environmental Physics:** Buoyant, high-velocity thermal vent plumes that fling matter and singularities, paired with rigid calcareous coral barriers that bounce singularities until shattered into orbiting projectile shrapnel.
3. **Macro-Biological Fauna:** Dense schooling krill swarms moving in coordinated streams for high-volume feeding satisfaction, heavy armored isopods that yield defensive carapace plating, drifting stinging siphonophores, and vent-erupted pyrite nuggets.
4. **Lore-Escalating Apex Boss:** **Abyssal Behemoth / Probe (giant deep-sea organism & first automated containment drone)** — a two-phase encounter where the organic **Abyssal Behemoth** (fixed 80f mass with cavitation maw pull and periodic acoustic shockwaves) is stripped of its carapace, exposing an ancient synthetic **Abyssal Containment Drone** that deploys magnetic stabilizer tethers (narratively bridging Tier 2 into Tier 3's Planetary Aegis Grid).
5. **Sonar Acoustics & Bathymetric HUD:** Transforming the minimap into an acoustic sonar screen displaying depth isolines, thermal chimney signatures, and acoustic sonar pings.
6. **Signature ARPG Relic:** The **Hadal Cavitation Core**, causing the Rail-Slingshot dash ability to emit hydro-acoustic shockwaves that pierce dense clusters and shatter obstacles.

---

## 2. Goals, Non-Goals, and Anti-Goals

### Goals
- **Deterministic 60 Hz Sim:** 100% deterministic simulation in `Accretion.Core` with zero heap allocations during tick execution.
- **Topographical Trench Spline:** Deterministic procedural serpentine canyon cutting across `[-1200, 1200]^2` with high-density hydrothermal chimney spires and breakable coral barrier chains.
- **Dynamic Hydrothermal Plumes:** Directional buoyant velocity impulses emitted from active vent chimneys that boost/slingshot singularities and launch matter.
- **Rigid Coral Barrier Bouncing:** Coral barrier line segments act as rigid obstacles that bounce singularities until destroyed by high mass or rail-slingshot dashes, directing early gameplay through 2–3 open fissure gaps.
- **Macro-Biological Entity Taxonomy:** Distinct gameplay behaviors and visual SDF encodings for Schooling Krill, Armored Isopods, Stinging Siphonophores, and Vent Pyrite.
- **Two-Phase Apex Encounter:** Seamless in-place transition from biological Behemoth (fixed mass 80f, cavitation pull, acoustic shockwave) to synthetic Containment Drone (magnetic damping tethers) without heap allocations or scene reloads.
- **Hybrid 3D + MultiMesh Presentation:** 3D procedural/CSG structural meshes for chimneys, shelf cliffs, and the Behemoth/Drone; high-performance GPU MultiMesh with animated biological SDF shaders (`abyssal_matter.gdshader`) for 2,500 dynamic bodies.
- **Sonar Echo Radar:** Custom HUD minimap rendering trench depth contours, pulsing thermal chimney beacons, and sweeping sonar pings.
- **Test-Driven Hardening:** Comprehensive unit tests in `Accretion.Tests` verifying trench generation, vent forces, coral collision & breakage, and boss state transitions.

### Non-Goals
- Overhauling Tiers 3, 4, or 5 (deferred to Milestones 5+).
- Separate physical projectile pool for slingshot cavitation (the shockwave piggybacks directly on the existing `AccretionRailSlingshot` dash swept vector).
- Dynamic runtime mass inflation from Behemoth consumption (Behemoth mass is fixed at 80f to preserve closed-loop match balance).

### Anti-Goals
- **Zero Allocations:** No LINQ, no closures, no temporary arrays in `GravityWorld.Tick()`, `MultiMeshBridge.Upload()`, or `ArenaView._Process()`.
- **No Monolithic Scripts:** Strict separation between `Accretion.Core` (pure C# sim) and `Game/src` (Godot presentation).
- **No Stale Presentation State:** Adherence to `GEMINI.md` Rule 1.3: presentation layers and cached buffers must be completely rebound/cleared on `SimHost` re-instantiation.

---

## 3. Builder Check Resolution & Architecture Decisions

| Area | Builder Question | Architectural Resolution | Impact on Plan |
|---|---|---|---|
| **Slingshot Shockwave** | Physical projectile pool vs. dash swept check? | **Dash Swept Check:** `Hadal Cavitation Core` adds a 60f radial shockwave check along the existing `AccretionRailSlingshot` player dash path. | Zero new entity allocations; no projectile synchronization overhead. |
| **Coral Barriers** | Rigid physical walls vs. mass/hazard chains? | **Rigid Obstacles with Bounce:** Barrier segments bounce singularities until `PullThreshold >= MassResistance` or struck by a high-velocity dash, guiding navigation through 2–3 open fissure gaps. | Implemented in `GravityWorld` attractor bounds pass with zero allocations. |
| **Boss Presentation** | 3D procedural mesh vs. MultiMesh SDF? | **Hybrid 3D Node for Boss & Landmarks:** Behemoth/Drone is a dedicated 3D node placed at `Bodies[0].Position` in `AbyssalLandmarks.cs`; dynamic bodies remain in `MultiMeshBridge`. | Clean visual hierarchy; landmark silhouettes pop against MultiMesh swarms. |
| **WorldExtent** | Global constant change vs. per-tier bounds? | **Retain Uniform 1200f:** `ScaleTiers.WorldExtent = 1200f` stays uniform across all tiers. | Preserves coordinate rebasing, spatial grid sizing, and Tier 1 unit test baselines. |
| **Pyrite Nuggets** | Runtime spawner vs. static cluster spawn? | **Static Cluster Spawn:** Erupted pyrite nuggets are clustered around vent chimneys at generation time by `TierSpawner`. | Preserves closed-loop mass conservation; zero runtime entity churn. |
| **Boss Maw & Tethers** | Growing boss vs. fixed mass; physical tethers vs. force field? | **Fixed Mass 80f & Inward Force Tethers:** Behemoth does not grow; Phase 2 magnetic tethers apply deterministic inward velocity damping in `Attractor` integration with presentation laser lines. | Balanced match pacing; no entity pool exhaustion. |

---

## 4. Phase-by-Phase Technical Specification

```mermaid
flowchart TD
    subgraph Core ["Accretion.Core (Deterministic 60 Hz Sim)"]
        ATG["AbyssalTrenchGenerator.cs\n(Serpentine Spline, Shelf Cliffs, Vent Chimneys)"]
        TS["TierSpawner.cs (Tier 2)\n(Krill Swarms, Isopods, Siphonophores, Pyrite)"]
        GW["GravityWorld.cs\n(Thermal Plumes, Coral Bouncing & Shatter, Behemoth FSM)"]
        AR["Arena.cs & Singularity.cs\n(Carapace Armor Buff, Cavitation Dash Shockwave)"]
        TESTS["Accretion.Tests\n(Deterministic Verification Suite)"]
    end

    subgraph Presentation ["Godot 4 Presentation (Game/src & Game/shaders)"]
        MMB["MultiMeshBridge.cs\n(Abyssal Visual Encoding & Elongation)"]
        AMS["abyssal_matter.gdshader\n(Krill, Isopod, Siphonophore, Pyrite SDFs)"]
        ADS["abyssal_depth.gdshader\n(Bathymetric Shading, Caustics, Thermal Shimmer)"]
        HUD["HudOverlay.MiniMap\n(Bathymetric Isolines, Vent Signatures, Sonar Pings)"]
        MESH["3D Landmarks\n(Chimney Spires, Shelf Cliffs, Behemoth Model)"]
    end

    ATG --> TS
    TS --> GW
    GW --> AR
    GW --> TESTS
    GW --> MMB
    MMB --> AMS
    ATG --> HUD
    AR --> HUD
    ADS --> Presentation
    MESH --> Presentation
```

---

### Phase 1: Deterministic Abyssal Trench Generator & Physics (`Accretion.Core`)

#### 1.1 Files to Create / Modify
- **[NEW]** `Game/Accretion.Core/World/AbyssalTrenchGenerator.cs`
- **[MODIFY]** `Game/Accretion.Core/World/TierSpawner.cs`
- **[MODIFY]** `Game/Accretion.Core/Physics/Types.cs`
- **[MODIFY]** `Game/Accretion.Core/Physics/GravityWorld.cs`

#### 1.2 Data Structures & Method Signatures
In `Game/Accretion.Core/World/AbyssalTrenchGenerator.cs`:
```csharp
namespace Accretion.Core.World;

public enum AbyssalZoneArchetype : byte
{
    UpperPelagic = 0,     // Open perimeter water, krill schools, low hazard
    TrenchShelf = 1,      // Steep rocky drop-off, armored isopod colonies, coral barriers
    HydrothermalBasin = 2,// Active chimney cluster, high convective turbulence, pyrite
    HadalAbyss = 3        // Deep central trench floor, Behemoth encounter lair
}

public static class AbyssalVisual
{
    public const byte SchoolingKrill       = 10;
    public const byte VentPyrite           = 20;
    public const byte CoralMembrane        = 55;
    public const byte ArmoredIsopod        = 70;
    public const byte StingingSiphonophore = 130;
    public const byte AbyssalBehemoth      = 203;
    public const byte ContainmentDrone     = 204;
}

public struct HydrothermalVent
{
    public Vector2 Position;
    public Vector2 PlumeDirection;
    public float PlumeRadius;
    public float PlumeForce;
    public int PulsePeriodTicks;
    public int PhaseOffsetTicks;
}

public struct CoralBarrierSegment
{
    public Vector2 Start;
    public Vector2 End;
    public int FirstBodyIndex;
    public int BodyCount;
    public bool HasNavigableGap;
    public byte Broken; // 0 = solid obstacle, 1 = shattered
}

public sealed class AbyssalTrenchMap
{
    public const int MaxSplinePoints = 16;
    public const int MaxVents = 8;
    public const int MaxCoralSegments = 32;

    public readonly Vector2[] TrenchSpline = new Vector2[MaxSplinePoints];
    public int SplinePointCount;

    public readonly HydrothermalVent[] Vents = new HydrothermalVent[MaxVents];
    public int VentCount;

    public readonly CoralBarrierSegment[] Barriers = new CoralBarrierSegment[MaxCoralSegments];
    public int BarrierCount;
}

public static class AbyssalTrenchGenerator
{
    public static AbyssalTrenchMap Generate(ulong worldSeed, float extent = 1200f);
}
```

#### 1.3 Generator & Physics Algorithms
1. **Deterministic Serpentine Trench Spline (`AbyssalTrenchGenerator.Generate`)**:
   - Generates 5–7 control points spanning diagonally across `[-1200, 1200]^2` using `DetRng`.
   - The central segment (within radius `350f` of origin) expands into `HadalAbyss` (Behemoth lair).
   - Generates 6–8 `HydrothermalVent` locations along the trench flanks, each with a buoyant plume vector directed upward/outward from the local trench tangent.
   - Generates 16–24 `CoralBarrierSegment` lines blocking lateral passage across the trench walls, leaving 2–3 open fissure gaps.
2. **Hydrothermal Convective Plumes (`GravityWorld.IntegrateRange`)**:
   - For each active vent, if a body or singularity enters `PlumeRadius` (default `120f`), apply directional acceleration:
     $$F_{\text{plume}} = \text{PlumeDirection} \times \text{PlumeForce} \times \left(1 - \frac{\text{dist}}{\text{PlumeRadius}}\right) \times \left(0.6f + 0.4f \sin\left(\frac{2\pi \cdot (\text{Tick} + \text{Phase})}{\text{Period}}\right)\right)$$
3. **Coral Barrier Collision & Shatter (`GravityWorld.ResolveHorizons`)**:
   - Barrier lines act as rigid segment colliders: if an attractor collides with an unbroken barrier and `PullThreshold < MassResistance` (and not dashing), normal velocity is inverted with a bounce damping factor (`-0.5f`).
   - If `PullThreshold >= MassResistance` or the player strikes the barrier with an active `AccretionRailSlingshot` dash, `Broken = 1` and barrier nodes shatter into orbiting shrapnel fragments.

---

### Phase 2: Macro-Biological Fauna & Two-Phase Apex Encounter (`Accretion.Core`)

#### 2.1 Entity Taxonomy Specifications
- **Schooling Krill Swarms (`AbyssalVisual.SchoolingKrill = 10`, `BodyClass.Sub`)**:
  - Spawned in ribbon clusters of 40–80 nodes along the trench spline.
  - Cohesion & Drift: Drift deterministically along the trench spline tangent at $8\text{ units/s}$; scatter radially if a singularity approaches within $100\text{ units}$.
  - Fast consumption grants immediate mass and Dark Essence.
- **Armored Isopods (`AbyssalVisual.ArmoredIsopod = 70`, `BodyClass.Tethered`)**:
  - Spawned along coral barrier nodes ($R = 2.2..3.4$), `MassResistance = 2.5..4.5`, `RelativeMass = 2.0..3.8`.
  - When consumed, grants **"Chitin Carapace"** (`CarapaceTicks = 300`, 5 seconds at 60 Hz): `+40%` Mass Shedding Resistance (`ShedResistAdd + 0.40f`) and `+20%` Horizon Density (`DensityAdd + 2`) in `Singularity.RecomputeStats()`.
- **Stinging Siphonophores (`AbyssalVisual.StingingSiphonophore = 130`, `BodyClass.Hazard`)**:
  - Colonial organisms consisting of a floating central bell and 4–6 trailing stinging nematocyst nodes.
  - Grazing the tendrils without meeting `PullThreshold` inflicts `ParalysisShock`: `DriftInc - 0.40f` and velocity damping for 90 ticks.
- **Hydrothermal Pyrite Nuggets (`AbyssalVisual.VentPyrite = 20`, `BodyClass.Sub`)**:
  - Dense metallic minerals clustered near vent chimneys ($R = 1.0..1.5$), `RelativeMass = 1.2..2.0`, `MassResistance = 0.4..0.8`.
  - Consuming 5 nuggets grants a temporary Gravitational Pull surge (`PullInc + 0.20f` for 180 ticks).

#### 2.2 Abyssal Behemoth to Containment Probe Two-Phase Encounter
1. **Phase 1: Armored Biological Behemoth (`AbyssalVisual.AbyssalBehemoth = 203`, $R = 48.0$)**:
   - Spawned at `(0, 0)` in `HadalAbyss` with fixed `Mass = 80f`, `MassResistance = 120f`, and 8 bioluminescent tentacle tethers orbiting at $85\text{ units}$.
   - **Cavitation Maw:** Exerts inward gravitational pull on matter and singularities without gaining mass.
   - **Acoustic Shockwave:** Every 180 ticks, releases an outward cavitation impulse pushing away entities within radius $250\text{ units}$.
2. **Phase 2: Synthetic Abyssal Containment Drone (`AbyssalVisual.ContainmentDrone = 204`, $R = 28.0$)**:
   - At 50% integrity (`b.Strain >= 0.5f` or tentacles destroyed), the biological shell breaks into debris.
   - Core activates as the **Abyssal Containment Drone** (`Mass = 45f`, `MassResistance = 65f`).
   - Projects 3 magnetic stabilizer tethers applying inward damping pull on nearby singularities.
   - Consuming the Drone drops the **Hadal Cavitation Core** Exotic Relic and unlocks Tier 2 in the Cosmic Codex.

---

### Phase 3: Godot 4 Presentation, Shaders & 3D Assets (`Game/src` & `Game/shaders`)

#### 3.1 Files to Create / Modify
- **[NEW]** `Game/shaders/abyssal_depth.gdshader`
- **[NEW]** `Game/shaders/abyssal_matter.gdshader`
- **[NEW]** `Game/src/AbyssalLandmarks.cs` (Procedural 3D CSG/Mesh chimneys, shelf cliffs, Behemoth/Drone model)
- **[MODIFY]** `Game/src/MultiMeshBridge.cs`
- **[MODIFY]** `Game/src/ArenaView.cs`
- **[MODIFY]** `Game/src/HudOverlay.cs`

#### 3.2 Shaders & Visual Encoding
1. **`abyssal_depth.gdshader` (Seafloor Backdrop)**:
   - Deep bathymetric navy-to-cyan gradient shading with depth parallax.
   - Animated light caustics refracting through water layers (`TIME * 0.8`).
   - Thermal vent heat shimmer distortion around vent coordinate uniforms.
2. **`abyssal_matter.gdshader` (MultiMesh Biological SDFs via `COLOR.a`)**:
   - `COLOR.a > 0.88`: Schooling Krill (streamlined oval body with sinusoidal caudal fin animation).
   - `COLOR.a > 0.72`: Pyrite Mineral Nugget (faceted angular crystal SDF with specular metallic sheen).
   - `COLOR.a > 0.58`: Coral Barrier Node (calcified porous node with bilateral skeletal ridges).
   - `COLOR.a > 0.42`: Armored Isopod (segmented overlapping carapace plates with bioluminescent lateral eyes).
   - `COLOR.a > 0.26`: Stinging Siphonophore (translucent pulsing bell with waving sine-wave nematocyst tendrils).
3. **`AbyssalLandmarks.cs` (3D Mesh Landmarks)**:
   - Instantiates procedural 3D chimney spires at `HydrothermalVent` coordinates with rising particle bubbles.
   - Generates stylized 3D low-poly rock shelf cliff meshes bounding the trench edges.
   - Instantiates the 3D Behemoth / Containment Drone model at `Bodies[0].Position`.

#### 3.3 Sonar Echo Radar (`HudOverlay.MiniMap`)
- Displays trench bathymetric depth isolines as dark blue/teal contour rings.
- Hydrothermal vents marked with pulsing orange thermal beacon rings.
- Schooling krill clusters rendered as shimmering cyan particle swarms.
- Siphonophores rendered as warning purple hazardous blips.
- Abyssal Behemoth / Probe rendered with sweeping acoustic sonar pulse ping rings radiating across the minimap.

---

### Phase 4: ARPG Itemization & Codex Integration (`Accretion.Core/Rpg`)

#### 4.1 Files to Modify
- **[MODIFY]** `Game/Accretion.Core/Rpg/Defs.cs`
- **[MODIFY]** `Game/Accretion.Core/Rpg/Singularity.cs`
- **[MODIFY]** `Game/Accretion.Core/Sim/Arena.cs`

#### 4.2 Definitions
In `Game/Accretion.Core/Rpg/Defs.cs`:
```csharp
new(5, "Hadal Cavitation Core", new Mods { RailDamageInc = 0.8f, SpinAdd = 6f, ThresholdAdd = 1.0f })
```
- In `Arena.Step()`, when `AccretionRailSlingshot` is triggered with `Hadal Cavitation Core` equipped, emit a 60f radial cavitation shockwave along the dash vector, shattering coral barriers and pulling nearby matter into the wake.

---

## 5. Verification Checklist & Quality Gates

1. **Compilation Check:**
   ```powershell
   dotnet build Game\Accretion.Game.csproj
   ```
   *Gate:* 0 Warnings, 0 Errors.
2. **Unit Test Suite:**
   ```powershell
   dotnet test Game\Accretion.Tests\Accretion.Tests.csproj
   ```
   *Gate:* 100% of existing + new Tier 2 tests passing (trench spline generation, vent buoyant force vectors, coral collision & shatter cascade, two-phase boss transition).
3. **Headless Smoke Verification:**
   ```powershell
   C:\Godot\godot_console.exe --path Game --headless -- --smoke
   ```
   *Gate:* Must print `SMOKE OK` advancing through Tier 1 into Tier 2 without null references or presentation exceptions.
4. **Visual & Lifecycle Check:**
   - Verify `ArenaView.Init()` properly cleans up Tier 1 layers and binds `abyssal_depth.gdshader` / 3D landmarks upon entering Tier 2.

---

## 6. Execution Plan & Model Recommendation (Flash-Led Argon Quota Preservation)

Because weekly Gemini 4 Argon quota is at 5%, the implementation will be executed by **Gemini 3.8 Flash** with **High** reasoning effort.

- **Task A (Gemini 3.8 Flash — High):** Phase 1, 2 & 4 (`Accretion.Core` Trench Generator, Tier 2 Spawner, Vent & Coral Physics, Behemoth Two-Phase FSM, ARPG Defs) + Unit Tests in `Accretion.Tests`.
- **Task B (Gemini 3.8 Flash — High):** Phase 3 (`Godot` Presentation Shaders, 3D Landmarks, MultiMesh Bridge update, Sonar Radar in `HudOverlay.MiniMap`) + Headless Smoke Verification & Vault Dashboard Update.

Every prompt will have fully inlined formulas, exact struct layouts, and explicit line ranges to minimize Turn-1 context tokens and eliminate hallucinations.
