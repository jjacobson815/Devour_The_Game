# 09 - Milestone 4 Roadmap: Tier 2 Level Design Overhaul ("Abyssal Biosphere")

> **Target Scale Tier:** Tier 2 (`ScaleTiers.WorldExtent = 1200f` / `[-1200, 1200]^2` oceanic coordinate space)  
> **Status:** Completed ✅  
> **Architecture Approach:** Approach 1 (Core-First Phased Architecture)  
> **Execution Model Target:** Gemini 3.8 Flash (High) — Spec optimized with fully inlined formulas, exact method signatures, and strict file boundaries to conserve weekly Argon quota (5% remaining).

---

## Architectural Overview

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

## Builder Check Resolutions

| Item | Resolution | Architectural Rationale |
|---|---|---|
| **Slingshot Shockwave** | Dash Swept Radius | Piggybacks on `AccretionRailSlingshot` dash in `Arena.cs`; zero projectile pool allocations. |
| **Coral Barriers** | Rigid Obstacle Bounce | Bounces singularities until broken by high mass or dash; guides through 2–3 open fissure gaps. |
| **Boss Presentation** | Dedicated 3D Node | Procedural/CSG 3D mesh at `Bodies[0].Position`; dynamic bodies remain in `MultiMeshBridge`. |
| **WorldExtent** | Uniform 1200f | Preserves spatial grid sizing, coordinate rebasing, and existing Tier 1 balance. |
| **Pyrite Nuggets** | Static Cluster Spawn | Clustered around vents at generation time; preserves closed-loop mass conservation. |
| **Boss Maw & Tethers** | Fixed Mass 80f & Inward Force Tethers | Fixed boss mass prevents runaway inflation; tethers apply mathematical inward damping. |

---

## Phase 1: Deterministic Abyssal Trench Generator & Physics (`Accretion.Core`)

### 1.1 Files to Create / Modify
- **[NEW]** `Game/Accretion.Core/World/AbyssalTrenchGenerator.cs`
- **[MODIFY]** `Game/Accretion.Core/World/TierSpawner.cs`
- **[MODIFY]** `Game/Accretion.Core/Physics/Types.cs`
- **[MODIFY]** `Game/Accretion.Core/Physics/GravityWorld.cs`

### 1.2 Data Structures & Method Signatures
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

---

## Phase 2: Macro-Biological Fauna & Two-Phase Apex Encounter (`Accretion.Core`)

### 2.1 Entity Taxonomy Specifications
- **Schooling Krill Swarms (`AbyssalVisual.SchoolingKrill = 10`, `BodyClass.Sub`)**:
  - Spawned in ribbon clusters of 40–80 nodes along the trench spline.
  - Cohesion & Drift: Drift deterministically along trench spline tangent at $8\text{ units/s}$; scatter radially if a singularity approaches within $100\text{ units}$.
  - Fast consumption grants immediate mass and Dark Essence.
- **Armored Isopods (`AbyssalVisual.ArmoredIsopod = 70`, `BodyClass.Tethered`)**:
  - Spawned along coral barrier nodes ($R = 2.2..3.4$), `MassResistance = 2.5..4.5`, `RelativeMass = 2.0..3.8`.
  - When consumed, grants **"Chitin Carapace"** (`CarapaceTicks = 300`, 5 seconds at 60 Hz): `+40%` Mass Shedding Resistance (`ShedResistAdd + 0.40f`) and `+20%` Horizon Density (`DensityAdd + 2`) in `Singularity.RecomputeStats()`.
- **Stinging Siphonophores (`AbyssalVisual.StingingSiphonophore = 130`, `BodyClass.Hazard`)**:
  - Colonial organisms consisting of a floating central bell and 4–6 trailing stinging nematocyst nodes.
  - Grazing the tendrils without meeting `PullThreshold` inflicts `ParalysisShock`: `DriftInc - 0.40f` and velocity damping for 90 ticks.
- **Hydrothermal Pyrite Nuggets (`AbyssalVisual.VentPyrite = 20`, `BodyClass.Sub`)**:
  - Dense metallic minerals clustered near vent chimneys ($R = 1.0..1.5$), `RelativeMass = 1.2..2.0`, `MassResistance = 0.4..0.8`.
  - Consuming 5 nuggets grants temporary Gravitational Pull surge (`PullInc + 0.20f` for 180 ticks).

### 2.2 Abyssal Behemoth to Containment Probe Two-Phase Encounter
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

## Phase 3: Godot 4 Presentation, Shaders & 3D Assets (`Game/src` & `Game/shaders`)

### 3.1 Files to Create / Modify
- **[NEW]** `Game/shaders/abyssal_depth.gdshader`
- **[NEW]** `Game/shaders/abyssal_matter.gdshader`
- **[NEW]** `Game/src/AbyssalLandmarks.cs` (Procedural 3D CSG/Mesh chimneys, shelf cliffs, Behemoth/Drone model)
- **[MODIFY]** `Game/src/MultiMeshBridge.cs`
- **[MODIFY]** `Game/src/ArenaView.cs`
- **[MODIFY]** `Game/src/HudOverlay.cs`

### 3.2 Shaders & Visual Encoding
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

### 3.3 Sonar Echo Radar (`HudOverlay.MiniMap`)
- Displays trench bathymetric depth isolines as dark blue/teal contour rings.
- Hydrothermal vents marked with pulsing orange thermal beacon rings.
- Schooling krill clusters rendered as shimmering cyan particle swarms.
- Siphonophores rendered as warning purple hazardous blips.
- Abyssal Behemoth / Probe rendered with sweeping acoustic sonar pulse ping rings radiating across the minimap.

---

## Phase 4: ARPG Itemization & Codex Integration (`Accretion.Core/Rpg`)

### 4.1 Files to Modify
- **[MODIFY]** `Game/Accretion.Core/Rpg/Defs.cs`
- **[MODIFY]** `Game/Accretion.Core/Rpg/Singularity.cs`
- **[MODIFY]** `Game/Accretion.Core/Sim/Arena.cs`

### 4.2 Definitions
In `Game/Accretion.Core/Rpg/Defs.cs`:
```csharp
new(5, "Hadal Cavitation Core", new Mods { RailDamageInc = 0.8f, SpinAdd = 6f, ThresholdAdd = 1.0f })
```
- In `Arena.Step()`, when `AccretionRailSlingshot` is triggered with `Hadal Cavitation Core` equipped, emit a 60f radial cavitation shockwave along the dash vector, shattering coral barriers and pulling nearby matter into the wake.

---

## Phase 5: Verification Checklist & Quality Gates

- [x] `dotnet build Game\Accretion.Game.csproj` (0 Warnings, 0 Errors)
- [x] `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj` (100% Passing: 74/74)
- [x] `C:\Godot\godot_console.exe --path Game --headless -- --smoke` (`SMOKE OK ticks=600 tier=1 mass=-12.444 level=5 consumed=470`)
