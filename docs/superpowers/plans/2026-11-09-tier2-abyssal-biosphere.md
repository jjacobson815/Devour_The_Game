# Milestone 4: Tier 2 Abyssal Biosphere Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Implement the complete Tier 2 "Abyssal Biosphere" level design overhaul—including deterministic serpentine trench generation, hydrothermal vent plumes, breakable coral barriers, macro-biological fauna taxonomy, a two-phase Behemoth-to-Drone apex encounter, 3D landmarks, bathymetric shaders, sonar echo radar, and Hadal Cavitation Core itemization.

**Architecture:** Pure C# deterministic 60 Hz simulation in `Accretion.Core` (zero heap allocations in tick execution), strictly decoupled from the Godot 4 presentation layer (`Game/src` and `Game/shaders`) via GPU `MultiMeshBridge`, procedural 3D landmark nodes in `AbyssalLandmarks.cs`, and `HudOverlay.MiniMap`.

**Tech Stack:** C# 12 / .NET 8, Godot 4.3+ (.NET Edition), xUnit for deterministic tests.

**Spec:** `docs/superpowers/specs/2026-11-09-tier2-abyssal-biosphere-design.md`

## Global Constraints

- Engine & Language: Godot 4.3+ Stable, C# 12, .NET 8.
- Sim vs Presentation Separation: `Accretion.Core` has zero Godot dependencies; presentation nodes only observe sim state.
- Performance Budget: Zero heap allocations inside `SimHost.Tick()`, `GravityWorld.IntegrateRange()`, `MultiMeshBridge.Upload()`, and `_Process()`.
- Determinism: All simulation randomness uses `DetRng` (SplitMix64). Output must be 100% reproducible across platforms.
- Coordinate Bounds: `ScaleTiers.WorldExtent = 1200f` is uniform across all tiers.
- Cache Discipline: `ArenaView.Init()` must explicitly clean up and rebind all cached presentation layers and visual nodes on host re-instantiation.

## Review Focus

1. **Coral Barrier Collision Bouncing:** Singularities must cleanly reflect off unbroken barrier line segments without penetrating or getting trapped inside obstacle geometry. Tested in Task 3.
2. **Thermal Plume Velocity Clamping:** Vent convective updrafts must not push entity velocities beyond `MaxVelocity = 120f` or eject entities outside arena bounds. Tested in Task 3.
3. **Behemoth Two-Phase Transition Zero-Allocation:** Switching from biological Behemoth (`VisualType = 203`) to synthetic Containment Drone (`VisualType = 204`) at 50% integrity must reuse the existing slot in `Bodies[0]` without array allocation or entity re-indexing. Tested in Task 4.
4. **Hadal Cavitation Core Slingshot Bounds:** Radial cavitation shockwave check along `AccretionRailSlingshot` dash must cleanly break coral barriers within 60f radius without memory allocations. Tested in Task 5.
5. **Presentation Layer Lifecycle Re-instantiation:** Re-launching a run from the title screen or dying and restarting must cleanly rebind Tier 2 3D landmarks and shaders without frozen or orphaned nodes. Tested in Task 7 & 8.

---

### Task 1: `AbyssalTrenchGenerator` & Data Structures in `Accretion.Core`

**Files:**
- Create: `Game/Accretion.Core/World/AbyssalTrenchGenerator.cs`
- Create: `Game/Accretion.Tests/World/AbyssalTrenchGeneratorTests.cs`

**Interfaces:**
- Produces: `AbyssalTrenchMap`, `HydrothermalVent`, `CoralBarrierSegment`, `AbyssalZoneArchetype`, `AbyssalVisual` constants, and `AbyssalTrenchGenerator.Generate(ulong worldSeed, float extent = 1200f)`.

- [ ] **Step 1: Write the failing tests in `AbyssalTrenchGeneratorTests.cs`**

```csharp
using System.Numerics;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

public class AbyssalTrenchGeneratorTests
{
    [Fact]
    public void Generate_ProducesValidSplineAndVents()
    {
        var map = AbyssalTrenchGenerator.Generate(1337UL, 1200f);
        Assert.InRange(map.SplinePointCount, 5, AbyssalTrenchMap.MaxSplinePoints);
        Assert.InRange(map.VentCount, 6, AbyssalTrenchMap.MaxVents);
        Assert.InRange(map.BarrierCount, 12, AbyssalTrenchMap.MaxCoralSegments);

        // Determinism check
        var map2 = AbyssalTrenchGenerator.Generate(1337UL, 1200f);
        Assert.Equal(map.SplinePointCount, map2.SplinePointCount);
        Assert.Equal(map.TrenchSpline[0], map2.TrenchSpline[0]);
        Assert.Equal(map.Vents[0].Position, map2.Vents[0].Position);
    }

    [Fact]
    public void Generate_HasNavigableFissureGaps()
    {
        var map = AbyssalTrenchGenerator.Generate(4242UL, 1200f);
        int gapCount = 0;
        for (int i = 0; i < map.BarrierCount; i++)
        {
            if (map.Barriers[i].HasNavigableGap) gapCount++;
        }
        Assert.InRange(gapCount, 2, 6);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~AbyssalTrenchGeneratorTests`  
Expected: Compilation failure (`AbyssalTrenchGenerator` does not exist).

- [ ] **Step 3: Implement `AbyssalTrenchGenerator.cs`**

Implement `AbyssalZoneArchetype`, `AbyssalVisual`, `HydrothermalVent`, `CoralBarrierSegment`, `AbyssalTrenchMap`, and `AbyssalTrenchGenerator.Generate(ulong seed, float extent = 1200f)` in `Game/Accretion.Core/World/AbyssalTrenchGenerator.cs`:
- Use `DetRng` to place 5–7 control points across `[-extent, extent]^2` forming a continuous serpentine spline.
- Populate `map.Vents` along the trench flanks with outward plume direction vectors and randomized pulse periods (120–240 ticks).
- Populate `map.Barriers` spanning across the trench walls, marking 2–4 barriers with `HasNavigableGap = true`.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~AbyssalTrenchGeneratorTests`  
Expected: PASS (2/2 tests passed).

- [ ] **Step 5: Commit**

```powershell
git add Game\Accretion.Core\World\AbyssalTrenchGenerator.cs Game\Accretion.Tests\World\AbyssalTrenchGeneratorTests.cs
git commit -m "feat(core): implement deterministic AbyssalTrenchGenerator"
```

---

### Task 2: Tier 2 Spawner & Macro-Biological Taxonomy in `TierSpawner.cs`

**Files:**
- Modify: `Game/Accretion.Core/World/TierSpawner.cs`
- Create: `Game/Accretion.Tests/World/TierSpawnerTier2Tests.cs`

**Interfaces:**
- Consumes: `AbyssalTrenchGenerator.Generate`, `AbyssalVisual` constants.
- Produces: `TierSpawner.GenerateTier2(ulong worldSeed, int count)` dispatched from `TierSpawner.Generate(worldSeed, tier: 2, count)`.

- [ ] **Step 1: Write the failing tests in `TierSpawnerTier2Tests.cs`**

```csharp
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

public class TierSpawnerTier2Tests
{
    [Fact]
    public void GenerateTier2_SpawnsAccurateTaxonomy()
    {
        var entities = TierSpawner.Generate(9999UL, 2, 2500);
        Assert.Equal(2500, entities.Length);

        // Apex Behemoth at index 0
        Assert.Equal(MatterClass.Apex, entities[0].Class);
        Assert.Equal(AbyssalVisual.AbyssalBehemoth, entities[0].VisualType);

        int krill = 0, isopods = 0, siphonophores = 0, pyrite = 0, coral = 0;
        for (int i = 0; i < entities.Length; i++)
        {
            switch (entities[i].VisualType)
            {
                case AbyssalVisual.SchoolingKrill: krill++; break;
                case AbyssalVisual.ArmoredIsopod: isopods++; break;
                case AbyssalVisual.StingingSiphonophore: siphonophores++; break;
                case AbyssalVisual.VentPyrite: pyrite++; break;
                case AbyssalVisual.CoralMembrane: coral++; break;
            }
        }

        Assert.True(krill > 1000, "Should have dense schooling krill swarms");
        Assert.True(isopods > 30, "Should have armored isopods");
        Assert.True(siphonophores > 15, "Should have stinging siphonophores");
        Assert.True(pyrite > 40, "Should have vent pyrite nuggets");
        Assert.True(coral > 100, "Should have coral barrier nodes");
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~TierSpawnerTier2Tests`  
Expected: FAIL (Tier 2 currently generates generic matter, not biological taxonomy).

- [ ] **Step 3: Implement `TierSpawner.GenerateTier2` in `TierSpawner.cs`**

In `Game/Accretion.Core/World/TierSpawner.cs`:
- In `Generate(ulong worldSeed, int tier, int count)`: branch `if (tier == 2) return GenerateTier2(worldSeed, count);`.
- Implement `private static SpawnEntity[] GenerateTier2(ulong worldSeed, int count)`:
  - Generate `AbyssalTrenchMap` using `AbyssalTrenchGenerator.Generate(worldSeed)`.
  - Slot 0: `AbyssalVisual.AbyssalBehemoth` at `(0, 0)` (`RelativeMass = 80f`, `MassResistance = 120f`).
  - Slots 1–8: Behemoth tentacles (`MatterClass.Tethered`, orbiting at 85f, `AnchorIndex = 0`).
  - Populate coral barrier nodes along `map.Barriers` (`VisualType = AbyssalVisual.CoralMembrane`, `MassResistance = 2.5f..4.0f`).
  - Populate Pyrite nuggets clustered around `map.Vents` (`VisualType = AbyssalVisual.VentPyrite`, `RelativeMass = 1.2f..2.0f`).
  - Populate Armored Isopods along coral shelf borders (`VisualType = AbyssalVisual.ArmoredIsopod`, `RelativeMass = 2.5f..3.8f`).
  - Populate Stinging Siphonophores in open pelagic pockets (`VisualType = AbyssalVisual.StingingSiphonophore`, `Class = MatterClass.Hazard`).
  - Fill remaining slots with Schooling Krill swarms along the trench spline (`VisualType = AbyssalVisual.SchoolingKrill`, `Class = MatterClass.SubThreshold`).

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~TierSpawnerTier2Tests`  
Expected: PASS (1/1 test passed).

- [ ] **Step 5: Commit**

```powershell
git add Game\Accretion.Core\World\TierSpawner.cs Game\Accretion.Tests\World\TierSpawnerTier2Tests.cs
git commit -m "feat(core): implement Tier 2 Abyssal Biosphere spawner and taxonomy"
```

---

### Task 3: Hydrodynamic Plumes, Coral Bouncing & Shatter Physics in `GravityWorld.cs`

**Files:**
- Modify: `Game/Accretion.Core/Physics/Types.cs`
- Modify: `Game/Accretion.Core/Physics/GravityWorld.cs`
- Create: `Game/Accretion.Tests/Physics/AbyssalPhysicsTests.cs`

**Interfaces:**
- Consumes: `HydrothermalVent`, `CoralBarrierSegment`.
- Produces: `GravityWorld.BindAbyssalMap(AbyssalTrenchMap map)`, deterministic convective vent velocity updates in `IntegrateRange`, coral barrier collision bouncing and shatter cascades.

- [ ] **Step 1: Write the failing tests in `AbyssalPhysicsTests.cs`**

```csharp
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.Physics;

public class AbyssalPhysicsTests
{
    [Fact]
    public void ThermalVent_AppliesDirectionalImpulse()
    {
        var world = new GravityWorld(tierIndex: 2);
        var map = AbyssalTrenchGenerator.Generate(111UL);
        world.BindAbyssalMap(map);

        // Place a body inside vent 0 plume
        var vent = map.Vents[0];
        world.Bodies[1] = new AttractableBody
        {
            Alive = 1,
            Position = vent.Position + vent.PlumeDirection * 20f,
            Velocity = Vector2.Zero,
            Mass = 1.0f
        };
        world.BodyCount = 2;

        world.Tick(0);
        Assert.True(world.Bodies[1].Velocity.LengthSquared() > 0.01f);
        // Verify velocity aligns positively with plume direction
        Assert.True(Vector2.Dot(world.Bodies[1].Velocity, vent.PlumeDirection) > 0f);
    }

    [Fact]
    public void CoralBarrier_BouncesAttractorWhenBelowThreshold()
    {
        var world = new GravityWorld(tierIndex: 2);
        var map = AbyssalTrenchGenerator.Generate(222UL);
        world.BindAbyssalMap(map);

        // Place attractor heading straight toward unbroken barrier 0
        var b = map.Barriers[0];
        Vector2 mid = (b.Start + b.End) * 0.5f;
        Vector2 normal = Vector2.Normalize(new Vector2(-(b.End.Y - b.Start.Y), b.End.X - b.Start.X));

        world.Attractors[0] = new Attractor
        {
            Active = 1,
            Position = mid + normal * 10f,
            Velocity = -normal * 20f,
            Radius = 6.0f,
            PullThreshold = 1.0f // below barrier mass resistance (2.5f+)
        };
        world.AttractorCount = 1;

        world.Tick(0);
        // Velocity along normal should now be reflected / reversed (bounced)
        Assert.True(Vector2.Dot(world.Attractors[0].Velocity, normal) > 0f);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~AbyssalPhysicsTests`  
Expected: Compilation failure (`BindAbyssalMap` does not exist).

- [ ] **Step 3: Implement Abyssal physics in `GravityWorld.cs`**

In `Game/Accretion.Core/Physics/GravityWorld.cs`:
- Add field `private AbyssalTrenchMap? _abyssalMap;`.
- Add method `public void BindAbyssalMap(AbyssalTrenchMap map) => _abyssalMap = map;`.
- In `IntegrateRange(int start, int end, int tick)`:
  - If `_tierIndex == 2 && _abyssalMap != null`: evaluate thermal vent plumes on bodies within `PlumeRadius` using formula:
    $$F = \text{PlumeDirection} \times \text{PlumeForce} \times (1 - d / R) \times (0.6f + 0.4f \sin(2\pi \cdot (\text{tick} + \text{Phase}) / \text{Period}))$$
- In `StepAttractors()`:
  - Evaluate thermal vent plumes on active attractors.
  - Evaluate barrier collision: for each unbroken barrier (`Broken == 0`), if attractor distance to segment $< (\text{Radius} + 3f)$:
    - If `at.PullThreshold >= 2.5f` or `at.InvulnTicks > 0` (dashing): set `b.Broken = 1` and shatter linked barrier nodes.
    - Else: reflect `at.Velocity` across segment normal with `-0.5f` restitution bounce.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~AbyssalPhysicsTests`  
Expected: PASS (2/2 tests passed).

- [ ] **Step 5: Commit**

```powershell
git add Game\Accretion.Core\Physics\Types.cs Game\Accretion.Core\Physics\GravityWorld.cs Game\Accretion.Tests\Physics\AbyssalPhysicsTests.cs
git commit -m "feat(physics): implement hydrothermal vent plumes and coral barrier bouncing"
```

---

### Task 4: Behemoth Two-Phase FSM & Magnetic Drone Tethers in `GravityWorld.cs`

**Files:**
- Modify: `Game/Accretion.Core/Physics/GravityWorld.cs`
- Create: `Game/Accretion.Tests/Physics/AbyssalBehemothTests.cs`

**Interfaces:**
- Consumes: `AbyssalVisual.AbyssalBehemoth = 203`, `AbyssalVisual.ContainmentDrone = 204`.
- Produces: Behemoth acoustic shockwave pulses, in-place Phase 2 transition at 50% integrity (`b.Strain >= 0.5f`), synthetic magnetic stabilizer tethers applying inward velocity damping to attractors.

- [ ] **Step 1: Write the failing tests in `AbyssalBehemothTests.cs`**

```csharp
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.Physics;

public class AbyssalBehemothTests
{
    [Fact]
    public void Behemoth_EmitsAcousticShockwaveEvery180Ticks()
    {
        var world = new GravityWorld(tierIndex: 2);
        world.Bodies[0] = new AttractableBody
        {
            Alive = 1,
            Class = BodyClass.Apex,
            VisualType = AbyssalVisual.AbyssalBehemoth,
            Position = Vector2.Zero,
            Mass = 80f
        };
        world.Bodies[1] = new AttractableBody
        {
            Alive = 1,
            Position = new Vector2(100f, 0f),
            Velocity = Vector2.Zero,
            Mass = 1f
        };
        world.BodyCount = 2;

        world.Tick(180); // triggers acoustic shockwave
        Assert.True(world.Bodies[1].Velocity.X > 0.5f, "Shockwave should push body outward");
    }

    [Fact]
    public void Behemoth_TransitionsToDroneAtHalfIntegrity()
    {
        var world = new GravityWorld(tierIndex: 2);
        world.Bodies[0] = new AttractableBody
        {
            Alive = 1,
            Class = BodyClass.Apex,
            VisualType = AbyssalVisual.AbyssalBehemoth,
            Position = Vector2.Zero,
            Mass = 80f,
            Strain = 0.55f // crossed 50% threshold
        };
        world.BodyCount = 1;

        world.Tick(1);
        Assert.Equal(AbyssalVisual.ContainmentDrone, world.Bodies[0].VisualType);
        Assert.Equal(45f, world.Bodies[0].Mass);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~AbyssalBehemothTests`  
Expected: FAIL (Shockwave and transition logic not yet implemented).

- [ ] **Step 3: Implement Behemoth FSM & Drone tethers in `GravityWorld.cs`**

In `Game/Accretion.Core/Physics/GravityWorld.cs`:
- In `IntegrateRange` / apex update pass:
  - If `Bodies[0].VisualType == AbyssalVisual.AbyssalBehemoth`:
    - Every 180 ticks: emit outward acoustic shockwave impulse to all bodies and attractors within radius `250f`.
    - If `Bodies[0].Strain >= 0.5f`: convert in-place:
      `Bodies[0].VisualType = AbyssalVisual.ContainmentDrone;`
      `Bodies[0].Mass = 45f;`
      `Bodies[0].MassResistance = 65f;`
  - If `Bodies[0].VisualType == AbyssalVisual.ContainmentDrone`:
    - Project 3 magnetic tethers: find closest attractors within `300f`, apply inward pull and 20% velocity damping (`at.Velocity *= 0.96f`).

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~AbyssalBehemothTests`  
Expected: PASS (2/2 tests passed).

- [ ] **Step 5: Commit**

```powershell
git add Game\Accretion.Core\Physics\GravityWorld.cs Game\Accretion.Tests\Physics\AbyssalBehemothTests.cs
git commit -m "feat(boss): implement Abyssal Behemoth two-phase FSM and Drone magnetic tethers"
```

---

### Task 5: ARPG Hadal Cavitation Core & Shockwave Slingshot in `Accretion.Core/Rpg`

**Files:**
- Modify: `Game/Accretion.Core/Rpg/Defs.cs`
- Modify: `Game/Accretion.Core/Rpg/Singularity.cs`
- Modify: `Game/Accretion.Core/Sim/Arena.cs`
- Create: `Game/Accretion.Tests/Rpg/HadalCavitationCoreTests.cs`

**Interfaces:**
- Consumes: `Defs.Cores`, `Singularity`, `AccretionRailSlingshot`.
- Produces: `ExoticCoreDef` with `Id = 5` ("Hadal Cavitation Core"), "Chitin Carapace" buff from isopods, and 60f radial shockwave along dash path breaking coral barriers.

- [ ] **Step 1: Write the failing tests in `HadalCavitationCoreTests.cs`**

```csharp
using Accretion.Core.Rpg;
using Xunit;

namespace Accretion.Tests.Rpg;

public class HadalCavitationCoreTests
{
    [Fact]
    public void Defs_ContainsHadalCavitationCore()
    {
        var core = Defs.Cores[5];
        Assert.Equal(5, core.Id);
        Assert.Equal("Hadal Cavitation Core", core.Name);
        Assert.True(core.Mods.RailDamageInc > 0f);
    }

    [Fact]
    public void Singularity_AppliesChitinCarapaceBuff()
    {
        var s = new Singularity(0, ArchetypeId.Balanced);
        s.ApplyCarapaceBuff(300);
        Assert.True(s.CarapaceTicks > 0);
        Assert.True(s.Derived.ShedResist > 0f);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~HadalCavitationCoreTests`  
Expected: Compilation failure (`Defs.Cores[5]` out of bounds, `ApplyCarapaceBuff` missing).

- [ ] **Step 3: Implement Hadal Cavitation Core and Carapace buff**

In `Game/Accretion.Core/Rpg/Defs.cs`:
- Add `new(5, "Hadal Cavitation Core", new Mods { RailDamageInc = 0.8f, SpinAdd = 6f, ThresholdAdd = 1.0f })` to `Defs.Cores`.
In `Game/Accretion.Core/Rpg/Singularity.cs`:
- Add `public int CarapaceTicks;` and `public void ApplyCarapaceBuff(int ticks) => CarapaceTicks = ticks;`.
- In `RecomputeStats()`: if `CarapaceTicks > 0`, apply `ShedResistAdd += 0.40f` and `DensityAdd += 2`.
In `Game/Accretion.Core/Sim/Arena.cs`:
- In `Step()` when `AccretionRailSlingshot` activates and player owns Core 5: call `World.TriggerCavitationDash(dashOrigin, dashTarget, radius: 60f)` to shatter coral obstacles along the line.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj --filter FullyQualifiedName~HadalCavitationCoreTests`  
Expected: PASS (2/2 tests passed).

- [ ] **Step 5: Commit**

```powershell
git add Game\Accretion.Core\Rpg\Defs.cs Game\Accretion.Core\Rpg\Singularity.cs Game\Accretion.Core\Sim\Arena.cs Game\Accretion.Tests\Rpg\HadalCavitationCoreTests.cs
git commit -m "feat(rpg): implement Hadal Cavitation Core and Chitin Carapace buff"
```

---

### Task 6: Presentation Shaders (`abyssal_depth.gdshader` & `abyssal_matter.gdshader`)

**Files:**
- Create: `Game/shaders/abyssal_depth.gdshader`
- Create: `Game/shaders/abyssal_matter.gdshader`
- Modify: `Game/src/ArenaView.cs`
- Modify: `Game/src/MultiMeshBridge.cs`

**Interfaces:**
- Consumes: `AbyssalVisual` constants encoded in `COLOR.a`.
- Produces: Bathymetric seafloor shader and animated biological MultiMesh SDF shader.

- [ ] **Step 1: Create `Game/shaders/abyssal_depth.gdshader`**

Implement deep oceanic bathymetric seafloor gradient:
- Deep navy-black void fading into oceanic cyan/teal gradient at shelf edges.
- Animated light caustics refracting through water layers (`sin`/`cos` waves with `TIME * 0.8`).
- Thermal vent heat shimmer distortion using vent coordinate uniforms.

- [ ] **Step 2: Create `Game/shaders/abyssal_matter.gdshader`**

Implement procedural biological SDFs per `COLOR.a` band:
- `COLOR.a > 0.88`: Schooling Krill (streamlined oval body with sinusoidal caudal fin beat).
- `COLOR.a > 0.72`: Pyrite Mineral Nugget (faceted crystal SDF with metallic gold sheen).
- `COLOR.a > 0.58`: Coral Barrier Node (porous calcified bone node with bilateral skeletal ridges).
- `COLOR.a > 0.42`: Armored Isopod (segmented overlapping carapace plates with lateral eyes).
- `COLOR.a > 0.26`: Stinging Siphonophore (translucent pulsing bell with waving nematocyst tendrils).

- [ ] **Step 3: Update `MultiMeshBridge.cs` and `ArenaView.cs`**

In `Game/src/MultiMeshBridge.cs`:
- Bind `res://shaders/abyssal_matter.gdshader` when `tier == 2`.
- Update `Upload()` to encode `AbyssalVisual` into `COLOR.a` bands and apply 1.6x X-scale elongation for Krill and Isopods.
In `Game/src/ArenaView.cs`:
- In `EnsureLayer(int tier)`: use `res://shaders/abyssal_depth.gdshader` when `tier == 2`.

- [ ] **Step 4: Verify C# build**

Run: `dotnet build Game\Accretion.Game.csproj`  
Expected: 0 Warnings, 0 Errors.

- [ ] **Step 5: Commit**

```powershell
git add Game\shaders\abyssal_depth.gdshader Game\shaders\abyssal_matter.gdshader Game\src\MultiMeshBridge.cs Game\src\ArenaView.cs
git commit -m "feat(shaders): add abyssal depth and matter biological shaders for Tier 2"
```

---

### Task 7: 3D Landmarks & Procedural Environment in `Game/src`

**Files:**
- Create: `Game/src/AbyssalLandmarks.cs`
- Modify: `Game/src/ArenaView.cs`

**Interfaces:**
- Consumes: `AbyssalTrenchMap` from `SimHost.GetArena(2).World`.
- Produces: Procedural 3D chimney spires, 3D rock shelf cliff meshes, and 3D Behemoth/Drone boss node placed in `ArenaView`.

- [ ] **Step 1: Create `Game/src/AbyssalLandmarks.cs`**

Create `public partial class AbyssalLandmarks : Node3D`:
- `public void Build(AbyssalTrenchMap map, Node3D parent)`:
  - For each `HydrothermalVent`: instantiate a stylized 3D chimney cylinder/cone mesh with an orange emissive top and a rising GPUParticles3D bubble system.
  - For each trench barrier/shelf edge: generate stylized 3D low-poly rock shelf cliff meshes bounding the trench edges.
  - Instantiate a dedicated 3D Behemoth / Containment Drone model at `(0, 0)` with transform synchronized to `Bodies[0]` in `_Process`.

- [ ] **Step 2: Wire `AbyssalLandmarks` in `ArenaView.cs`**

In `Game/src/ArenaView.cs`:
- Store `private AbyssalLandmarks? _abyssalLandmarks;`.
- In `EnsureLayer(tier)`: when `tier == 2`, instantiate `_abyssalLandmarks` and call `Build(world.AbyssalMap)`.
- In `Init()`: ensure `_abyssalLandmarks` is cleanly freed and nulled alongside `_layers`.

- [ ] **Step 3: Verify C# build**

Run: `dotnet build Game\Accretion.Game.csproj`  
Expected: 0 Warnings, 0 Errors.

- [ ] **Step 4: Commit**

```powershell
git add Game\src\AbyssalLandmarks.cs Game\src\ArenaView.cs
git commit -m "feat(presentation): implement procedural 3D abyssal landmarks and boss mesh"
```

---

### Task 8: Sonar Echo Radar in `HudOverlay.cs` & End-to-End Verification

**Files:**
- Modify: `Game/src/HudOverlay.cs`

**Interfaces:**
- Consumes: `AbyssalTrenchMap`, `AbyssalVisual` constants.
- Produces: Acoustic sonar radar in `HudOverlay.MiniMap._Draw` rendering bathymetric trench isolines, pulsing vent beacons, and sweeping sonar pings.

- [ ] **Step 1: Implement Sonar Echo Radar in `HudOverlay.cs`**

In `Game/src/HudOverlay.cs` (`MiniMap._Draw`):
- When active singularity `TierIndex == 2`:
  - Render dark blue/teal trench depth isoline contour rings along the trench spline.
  - Render pulsing orange thermal rings over active `HydrothermalVent` coordinates.
  - Render shimmering cyan dots for Krill swarms (`VisualType == 10`).
  - Render warning purple spiky dots for Siphonophores (`VisualType == 130`).
  - Render sweeping acoustic sonar pulse ping rings radiating from the Behemoth/Drone position.

- [ ] **Step 2: Run full unit test suite**

Run: `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj`  
Expected: 100% of tests passing (including all existing 65 tests + new Tier 2 tests).

- [ ] **Step 3: Run headless smoke verification**

Run: `C:\Godot\godot_console.exe --path Game --headless -- --smoke`  
Expected: Prints `SMOKE OK` advancing through simulation without exceptions.

- [ ] **Step 4: Commit**

```powershell
git add Game\src\HudOverlay.cs
git commit -m "feat(hud): implement Tier 2 sonar echo radar and verify headless smoke"
```
