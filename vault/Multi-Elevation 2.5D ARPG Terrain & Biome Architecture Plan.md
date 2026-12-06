

**Date:** 2026-11-14 *(Completed: 2026-11-19)*  
**Status:** Implemented & Verified (Phases 1A–2B Complete Across All 5 Tiers)  
**Target Reference:** `Terrain.png` (Multi-tier isometric/2.5D ARPG terrain with stepped stone/organic plateaus, sculpted sheer cliff faces, carved stairs/ramps, narrow bridges over mist-filled chasms, directional god-rays/shadows, and dense perimeter biome props).

---

## Executive Summary & Vertical Slice Recommendation

Currently, `Accretion` simulates a strictly flat 2D plane (`[-1000, 1000]^2`) in [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs) with up to 64 `TerrainWallSegment` line segments and 32 `EnvironmentalZone` circles, while [ArenaView.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/ArenaView.cs#L269-L277) renders a flat `8000×8000` `PlaneMesh` at `Y = -2f` with extruded `BoxMesh` bars on top.

To achieve the spatial depth and tactile 2.5D ARPG feel of `Terrain.png` across Accretion's 5 cosmic/biological tiers while preserving **60 Hz determinism**, **zero heap allocations in `Step()`**, and **60+ FPS on Mobile/Forward+**, this plan introduces:
1. **Deterministic Elevation & Walkability Topology (`Accretion.Core`)**: A compact, cache-friendly **Elevation Region + Transition Ramp/Bridge** model backed by a fast $O(1)$ pre-baked $128 \times 128$ **Elevation & Walkability Field (`ElevationGrid`)** (`CellSize = 15.625f` over `[-1000, 1000]^2`) plus exact analytic primitives (`TerrainPlateau`, `TerrainRamp`, `TerrainBridge`).
2. **Procedural 3D Chunked/Tiered `ArrayMesh` Architecture (`Game/src/TerrainMeshBuilder.cs`)**: Replaces the flat `PlaneMesh` and neon box bars with sculpted multi-elevation plateau surfaces, sheer stratified cliff walls with overhang bevels, stepped ramps, arched bridges over deep chasms (exposing the receding $0.1\times$ prior-tier background layer and chasm mist below), real-time `DirectionalLight3D` shadows, and GPU-instanced `MultiMeshInstance3D` perimeter props.
3. **Vertical Placement Integration**: Smoothly drives the `Y` height of `SingularityVisual`, `MultiMeshBridge` instances (`AttractableBody`), walls, and hazard zones from the deterministic `ElevationGrid.SampleHeight(Vector2 pos)`.

> [!IMPORTANT]
> **Recommendation — Build & Verify a Tier 1 + Tier 2 Vertical Slice First:**
> **Yes, strongly recommended.** Tiers 1 (*Cellular Matrix*) and 2 (*Abyssal Biosphere*) already have specialized generators (`VoronoiTissueGenerator` and `AbyssalTrenchGenerator`) and [AbyssalLandmarks.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/AbyssalLandmarks.cs). Building and verifying the complete simulation elevation model + procedural 3D cliff/ramp/bridge/chasm pipeline on **Tiers 1 & 2 first** validates:
> - Physics feel on ramps, bridges, and cliff edges (no snagging or tunneling).
> - Chasm depth cutouts revealing the receding prior-tier parallax layer below.
> - `DirectionalLight3D` shadow cascades, crevice AO, and height-blended shaders at 60+ FPS.
> Once Tiers 1–2 pass all unit and headless smoke tests, rolling out the procedural biome generators and prop kits to **Tiers 3–5** becomes a clean, low-risk data and mesh-kit expansion.

---

## 1. Simulation Elevation & Walkability Model (`Accretion.Core`)

### 1.1 Core Elevation Tiers & Coordinate Convention
In 2D simulation coordinates $(X, Y) \in [-1000, 1000]^2$ (mapped to Godot 3D $(X, \text{HeightY}, Z)$):
- **`ElevationBand : sbyte`**:
  - `Chasm = -1` ($\text{HeightY} = -28.0\text{f}$): Impassable deep abyss/trench floor for grounded movement; visible through chasm cutouts.
  - `LowerBasin = 0` ($\text{HeightY} = 0.0\text{f}$): Default arena floor / valley basin.
  - `MidPlateau = 1` ($\text{HeightY} = +14.0\text{f}$): Raised terrace / citadel courtyard / continental shelf.
  - `HighSanctum = 2` ($\text{HeightY} = +28.0\text{f}$): Uppermost vault / apex platform.

### 1.2 Blittable Topology Structs in `Types.cs` & `TierSpawner.cs`
Add the following zero-reference structs to [Types.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/Types.cs):

```csharp
public enum ElevationBand : sbyte
{
    Chasm = -1,
    LowerBasin = 0,
    MidPlateau = 1,
    HighSanctum = 2
}

public enum CellWalkFlags : byte
{
    None = 0,
    Walkable = 1 << 0,
    Ramp = 1 << 1,
    Bridge = 1 << 2,
    ChasmVoid = 1 << 3,
    CliffEdge = 1 << 4
}

/// <summary>Convex or rounded-box elevated plateau / chasm basin primitive.</summary>
public struct TerrainPlateau
{
    public Vector2 Center;
    public Vector2 HalfExtents; // For capsule/rounded-box SDF evaluation
    public float CornerRadius;
    public float RotationRad;
    public ElevationBand Band;
    public float Height3D;      // e.g., -28f (Chasm), 0f (Basin), +14f (Mid), +28f (High)
}

/// <summary>Directed sloped transition or staircase connecting two elevation bands.</summary>
public struct TerrainRamp
{
    public Vector2 Start;       // Foot of ramp (LowBand)
    public Vector2 End;         // Top of ramp (HighBand)
    public float HalfWidth;     // Typical: 35f..55f
    public ElevationBand LowBand;
    public ElevationBand HighBand;
    public float LowHeight3D;
    public float HighHeight3D;
}

/// <summary>Walkable span crossing over a Chasm or LowerBasin between two elevated endpoints.</summary>
public struct TerrainBridge
{
    public Vector2 Start;
    public Vector2 End;
    public float HalfWidth;     // Typical: 28f..45f
    public ElevationBand DeckBand;
    public float DeckHeight3D;
    public float ArchHeight3D;  // Visual/parabolic camber (e.g., +2.5f at midpoint)
    public byte Destructible;   // 0 = Permanent stone/alloy bridge, 1 = Collapsible span
    public byte Broken;
}
```

### 1.3 Pre-Baked $128 \times 128$ `ElevationGrid` (O(1) Allocation-Free Lookups)
Evaluating dozens of rotated SDF plateaus, ramps, and bridges per body per tick for 2,500 bodies would cost $\sim 75,000$ SDF evaluations per frame. Instead, `BiomeTopology` pre-bakes a flat, deterministic $128 \times 128$ struct grid (`ElevationGrid`, `CellSize = 2000f / 128 = 15.625f`, 64 KB total footprint) once during `TierSpawner.GenerateTopology()`:

- **`float[] HeightField` ($128 \times 128$)**: Bilinearly sampleable continuous 3D height $Y \in [-28, +30]$.
- **`sbyte[] BandField` ($128 \times 128$)**: Discrete `ElevationBand` (`-1`, `0`, `1`, `2`).
- **`byte[] FlagsField` ($128 \times 128$)**: `CellWalkFlags` bitmask (`Walkable`, `Ramp`, `Bridge`, `ChasmVoid`, `CliffEdge`).
- **`Vector2[] CliffNormalField` ($128 \times 128$)**: Precomputed outward 2D gradient normal at cliff/chasm boundaries for $O(1)$ pushback and bounce reflection without per-tick segment loops.

#### Core Query Methods on `ElevationGrid` (AggressiveInlining, Zero Allocations):
- `float SampleHeight(Vector2 pos)`: Bilinearly interpolates `HeightField` for smooth 3D `Y` placement on ramps, arched bridges, and terraced plateaus.
- `ElevationBand GetBand(Vector2 pos, out CellWalkFlags flags)`: Nearest-cell lookup in $O(1)$.
- `bool CanTraverseStep(Vector2 from, Vector2 to, float radius, out Vector2 hitNormal, out Vector2 clampedPos)`:
  - Transitions between identical `ElevationBand` values are permitted unless entering `ChasmVoid` without the `Bridge` flag.
  - Transitions between different `ElevationBand` values (`|bandA - bandB| >= 1`) are **only permitted** if either cell carries `CellWalkFlags.Ramp` or `CellWalkFlags.Bridge`.
  - Otherwise, the boundary is an **Impassable Cliff Wall** or **Sheer Chasm Drop**: the entity is reflected/clamped along `CliffNormalField` identically to `SolidBasalt`.

### 1.4 Physics & Combat Interactions Across Elevation (`GravityWorld.cs`)
1. **Attractor & Grounded Body Movement ([GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L305-L490), [IntegrateRange](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L566-L878))**:
   - After integrating `at.Position` or `b.Position`, call `Topology.Elevation.CanTraverseStep(prevPos, newPos, radius, ...)`.
   - High-speed impact (`normalSpeed > 180f`) against an upward cliff face (`bandTarget > bandCurrent`) triggers **Wall-Splat** (just like `SolidBasalt`), whereas hitting a downward chasm rim (`bandTarget < bandCurrent`) clamps the entity at the cliff edge rail so players cannot accidentally slide into the void during normal movement.
2. **Gravity Pull & Horizon Consumption Across Elevation ([IntegrateRange](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L761-L800), [ResolveHorizons](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L1234-L1293))**:
   - Compute $\Delta h = |\text{SampleHeight}(at.\text{Position}) - \text{SampleHeight}(b.\text{Position})|$.
   - **Gravitational Pull Attenuation**: When $\Delta h > 8.0\text{f}$ and neither entity is on a connecting `Ramp`, radial pull and swirl acceleration are scaled by $1.0 / (1.0 + 0.18 \cdot (\Delta h - 8.0)^2)$ so an attractor in a Lower Basin cannot vacuum matter sitting on a High Sanctum plateau through a solid cliff face.
   - **Horizon Consumption Gate**: `Consume()` requires $\Delta h \le \max(10.0\text{f}, at.\text{HorizonRadius} \times 0.65\text{f})$.
3. **Phase-Shear Blink & Ballistic Projectiles**:
   - **Phase-Shear Blink (`TranslateOrbitRingAndShearWake`)**: Can blink **across a narrow Chasm** (`ChasmVoid`) if the destination point `newPos` lands on a valid `Walkable` surface (`|bandNew - bandOld| <= 1`), allowing skillful gap-crossing shortcuts like in `Terrain.png`! If `newPos` lands inside `ChasmVoid`, it clamps to the last valid rim cell before the chasm.
   - **Ballistic Projectiles ([ResolveHorizons](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L922-L1030))**: Spawn with the firing attractor's launch elevation (`ElevationBand`). Projectiles fly **over** `ChasmVoid` and lower basins (`bandCell <= projectileBand`), but collide and ricochet/shatter against **higher** cliff faces (`bandCell > projectileBand`).
4. **Evolution of `TerrainWallSegment`, `EnvironmentalZone`, and `RivalBrain`**:
   - `TerrainWallSegment` remains for **local tactical barriers** on top of plateaus/bridges: e.g., `DestructibleCrust` barricades/gates across a bridge or ramp entrance (matching the wooden/iron palisades blocking the cliff paths in `Terrain.png`), `ReflectiveCrystal` mirrors, and `SemiPermeableGate` pores.
   - `EnvironmentalZone` gains `ElevationBand Band` so currents/vortices/pockets apply at their designated basin or plateau level.
   - **`HasLineOfSight(Vector2 a, Vector2 b)` & `RivalBrain`**: Updated to march 8 steps along segment `ab` in `ElevationGrid`; if any intermediate sample has `HeightField > max(heightA, heightB) + 6.0f`, LoS is occluded by the raised plateau. `RivalBrain` steering queries `CanTraverseStep` and biases waypoint selection toward the nearest `TerrainRamp` or `TerrainBridge` when its target PoI or rival is on a different `ElevationBand`.

### 1.5 Unit Test Cases (`Accretion.Tests/ElevationPhysicsTests.cs`)
1. `ElevationGrid_PlateauRampBridge_SamplesExpectedHeightsAndFlags`: Verifies $O(1)$ height interpolation across `LowerBasin` ($0\text{f}$), `MidPlateau` ($+14\text{f}$), `TerrainRamp` (linear $0\text{f} \to 14\text{f}$), `TerrainBridge` ($+14\text{f}$ over $-28\text{f}$ `Chasm`), and `ChasmVoid`.
2. `Attractor_BlockedBySheerCliffAndChasmRim_TraversesViaRampAndBridge`: Confirms an attractor cannot walk directly from `LowerBasin` up a sheer `MidPlateau` cliff or off a `ChasmVoid` rim, but smoothly ascends via a `TerrainRamp` and crosses via a `TerrainBridge`.
3. `GravityPull_AttenuatedAcrossCliffElevationDelta`: Confirms matter on `HighSanctum` ($+28\text{f}$) is not pulled through the cliff by an attractor at `LowerBasin` ($0\text{f}$).
4. `BallisticProjectile_FliesOverChasm_CollidesWithHigherCliff`: Verifies a ballistic shot fired from `MidPlateau` crosses a `Chasm` and `LowerBasin` unimpeded, but ricochets off a `HighSanctum` cliff wall.
5. `Step_WithElevationTopology_AllocatesZeroManagedBytes`: Uses `GC.GetAllocatedBytesForCurrentThread()` across 120 ticks of `GravityWorld.Step()` in `Sequential` and `Pooled` modes to assert `0` bytes allocated.

---

## 2. Procedural 3D Terrain, Shaders & Lighting Pipeline (`Game/src/`)

```mermaid
flowchart LR
    TS["TierSpawner.GenerateTopology()"] --> BT["BiomeTopology\n(Plateaus, Ramps, Bridges, ElevationGrid)"]
    BT --> GW["GravityWorld.Step()\n(Zero-Alloc 60Hz Cliff/Ramp/Bridge Physics)"]
    BT --> TMB["TerrainMeshBuilder.BuildTierTerrain()"]
    TMB --> AV["ArenaView.cs\n(SurfaceMesh + CliffMesh + BridgeMesh + PropMultiMesh)"]
    GW --> MMB["MultiMeshBridge.Upload() & SingularityVisual\n(Y = ElevationGrid.SampleHeight(pos))"]
```

### 2.1 Replacing the Flat `PlaneMesh` with `TerrainMeshBuilder.cs` (`Game/src/TerrainMeshBuilder.cs`)
Instead of a single flat `8000×8000` `PlaneMesh` at `Y = -2f`, `ArenaView.EnsureLayer(int tier)` delegates terrain construction to a new `TerrainMeshBuilder` node/helper that generates 4 batched procedural geometry layers per tier (explicitly freed/rebuilt in `ArenaView.Init()` and `RebuildTierEnvironment()`):

1. **Walkable Surface & Ramp Mesh (`ArrayMesh` via `SurfaceTool`)**:
   - Triangulates the $128 \times 128$ walkable cells (`Walkable | Ramp`), **discarding `ChasmVoid` cells** so deep chasms are true 3D cutouts looking down into the abyssal fog and the receding $0.1\times$ background tier below.
   - Encodes vertex attributes for the terrain shader:
     - `COLOR.r`: Normalized elevation band ($0.0 = \text{Basin}, 0.5 = \text{MidPlateau}, 1.0 = \text{HighSanctum}$).
     - `COLOR.g`: Distance-to-cliff-edge bevel factor ($0.0 = \text{interior}, 1.0 = \text{cliff rim/lip}$), used to render raised stone/chitin/alloy trim stones along every cliff edge like in `Terrain.png`.
     - `COLOR.b`: Ramp/path cobble weight ($1.0$ on ramps, bridges, and `TransitLane` splines; $0.0$ on wild terrain).
     - `COLOR.a`: Ambient occlusion darkening at cliff bases and crevices.
2. **Sculpted Stratified Cliff Wall Mesh (`ArrayMesh`)**:
   - Generated along every boundary edge in `ElevationGrid` where $\Delta \text{Height} > 2.0\text{f}$ (Plateau $\to$ Basin, Plateau $\to$ Chasm, Basin $\to$ Chasm).
   - Extrudes a multi-tier vertical skirt from `topY` down to `bottomY - 12f` (5 vertical subdivisions) with deterministic 3D simplex/FBM vertex displacement along the cliff normal and horizontal rock/tissue stratification ledges so cliffs look like jagged carved rock/coral/plate rather than flat vertical quads.
3. **Bridge & Staircase Architectural Kit (`ArrayMesh`)**:
   - For each `TerrainRamp`: Generates stepped stone/chitin/alloy treads with flanking low parapet curb rails (`Height = +2.5f`).
   - For each `TerrainBridge`: Generates an arched span deck (`DeckHeight3D + ArchHeight3D * sin(pi * t)`), heavy underside support arches/buttresses extending down into the chasm, and broken crenellated side parapets.
4. **Perimeter & Crevice Biome Props (`MultiMeshInstance3D`)**:
   - Populates 300–600 static 3D decorative props along cliff rims, ramp flanks, and non-walkable perimeter pockets using `DetRng` (zero CPU overhead per frame via GPU instancing).

### 2.2 3D Lighting, Shadows & Atmospheric Depth (`Main.tscn` & `ArenaView.cs`)
To match the dramatic top-left sunbeams, deep chasm shadows, and volumetric mist in `Terrain.png`:
1. **`DirectionalLight3D` ("KeySunLight") in `Main.tscn`**:
   - Orientation: Pitch `-52°`, Yaw `-38°` (top-left to bottom-right isometric key light matching `Terrain.png`).
   - Energy: `1.35`, Shadow Enabled: `true`, `DirectionalShadowMode = Orthogonal` (since camera is narrow-FOV `35°` overhead), `DirectionalShadowMaxDistance = 1800f`, `ShadowBlur = 1.2f`.
   - Tier-adaptive tint updated in `ArenaView.Refresh()`: Warm bioluminescent amber-green in T1, deep cyan-caustic in T2, crisp orbital white-gold in T3, coronal orange in T4, ultraviolet-violet in T5.
2. **Volumetric Chasm Mist & God-Ray Planes**:
   - **Chasm Depth Fog Plane (`res://shaders/chasm_mist.gdshader`)**: Placed at `Y = -14f` inside chasm openings; renders animated dual-layer FBM drift mist and glowing lower-cavern bioluminescent flora/spires (`Y = -26f`) visible through the chasm openings (directly mirroring the glowing blue-green cavern on the right side of `Terrain.png`).
   - **God-Ray Shaft Quads (`res://shaders/god_rays.gdshader`)**: 6–8 additive camera-aligned slanted light-shaft ribbons anchored above high plateaus and bridges.
3. **Triplanar PBR Terrain Shader (`res://shaders/terrain_arpg.gdshader`)**:
   - Uses world-space triplanar projection (`ROUGHNESS`, procedural normal map via height derivative `dFdx`/`dFdy`, and `AO` from `COLOR.a`).
   - Blends 3 procedural material layers via `COLOR.rgb`:
     - **Path/Ramp Layer (`COLOR.b`)**: Carved flagstones / chitin plates / hexagonal deck tiles.
     - **Cliff Rim & Wall Layer (`COLOR.g` + steep normal)**: Stratified rock/basalt/calcified shell with mossy/emissive crevices.
     - **Basin/Plateau Floor Layer**: Organic soil/cytoplasm/sediment/regolith with subtle grid/scale cues.

### 2.3 Dynamic Entity Vertical Placement (`ArenaView.cs` & `MultiMeshBridge.cs`)
- **`SingularityVisual` Placement ([ArenaView.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/ArenaView.cs#L391))**:
  - Query `float terrainY = arena.World.SampleElevation(p);`
  - Pass `new Vector3(p.X, terrainY + 1.2f, p.Y)` to `v.UpdateVisual(...)` and camera `GetFocus(...)` (with exponential smoothing on camera `Y` so ascending ramps feels weighty and smooth).
- **`MultiMeshBridge.Upload()` (`Game/src/MultiMeshBridge.cs`)**:
  - For each live `AttractableBody`, sample `float bodyY = _world.SampleElevation(pos);` (if `b.Class == BodyClass.Ballistic`, `bodyY = MathF.Max(bodyY, launchHeight)`).
  - Set the instance transform translation to `new Vector3(pos.X, bodyY + hoverOffset, pos.Y)` so all 2,500 matter particles, hazards, tethered chains, and bosses naturally flow up and down ramps, cluster on plateaus, and span across bridges.

---

## 3. 5-Tier Biome Adaptation Matrix

| Scale Tier | Plateaus & Floors (`LowerBasin` / `MidPlateau` / `HighSanctum`) | Sculpted Cliffs & Ramps | Bridges & Chasms (`Y = -28f`) | Instanced Biome Props (`MultiMeshInstance3D`) | Lighting & Atmosphere |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Tier 1: Cellular Matrix** | Calcified bone-trabeculae terraces & endothelial tissue plateaus; collagen-fiber cobble paths along transit lanes. | Stratified lipid-bilayer & ossified cartilage cliff walls; ribbed peristaltic cartilage staircases. | Tensegrity fibril & actin-bundle bridges arching over deep interstitial fluid chasms. | Coiled DNA/chromatin roots (matching the gnarled tree roots of `Terrain.png`), glowing ATP vesicle clusters, cilia tufts, pore gates. | Warm bioluminescent emerald/amber key light; caustic god-rays filtering through upper membrane canopy; glowing cyan organelles in deep chasms. |
| **Tier 2: Abyssal Biosphere** | Terraced basalt continental shelves & calcified reef plateaus above the central Hadal Trench (`LowerBasin`). | Jagged columnar basalt cliffs & fossilized coral ledges; carved stone-like ammonite/chitin steps. | Calcified whale-bone & giant coral-arch bridges spanning the deep Hadal Chasm over the trench. | Hydrothermal black-smoker chimneys, glowing crinoid/mushroom-coral colonies (matching the fungal clusters & waterfalls in `Terrain.png`), barnacle barricades. | Deep pelagic cyan-blue directional caustic rays; rising sulfur/brine waterfalls cascading down cliff faces into misty bioluminescent chasms. |
| **Tier 3: Orbital Defense Grid** | Stepped titanium-ceramic armor decks, citadel bastion platforms, and recessed docking bays. | Sheared hull plating cliffs, exposed structural trusses, and angled boarding ramps with hazard chevrons. | Retractable alloy gantry bridges & magnetic containment spans over open vacuum chasms (exposing Tier 2 planet below). | Point-defense turret husks, broken solar-array fins, glowing capacitor crates/barrels, structural citadel arches. | Crisp high-contrast orbital sunlight with sharp shadows; thruster-plume mist in chasms and laser-grid rim lighting. |
| **Tier 4: Solar Heliosphere** | Solidified iron-slag proto-planetary crust plateaus & magnetized sunspot basins. | Columnar obsidian & incandescent magma-veined cliff walls; stepped basaltic forge ramps. | Frozen magnetic-flux tube arches & sintered iron-bridge spans crossing coronal plasma rifts. | Crystalline silicate spires, magnetic prominence arches, glowing plasma-core obelisks. | Intense golden-orange coronal directional light, ember shafts, and rising convective plasma mist in the chasms. |
| **Tier 5: Supercluster Basin** | Carved dark-matter monolith terraces & ancient relic-citadel platforms (direct cosmic echo of `Terrain.png`'s fortress). | Faceted obsidian-crystal geodesic cliffs & monumental carved relic staircases. | Non-Euclidean crystalline viaducts & gravitational filament bridges spanning intergalactic void chasms. | Ancient cosmic obelisks, fractured Dyson-ring arches, glowing dark-essence reliquaries, void-root tendrils. | Dramatic violet-gold directional god-rays, deep event-horizon shadows, and nebula-mist chasms revealing the Tier 4 cosmos below. |

---

## 4. Quota-Optimized Phased Execution Prompts

Per **Section 7 of `GEMINI.md`**, execution is split into **Core C# Simulation (`Gemini 4 Argon — Medium`)** and **Godot 3D Presentation, Shaders & Verification (`Gemini 4 Hydrogen — Medium`)**, starting with the **Tiers 1–2 Vertical Slice (Phases 1A & 1B)** followed by the **Tiers 3–5 Rollout & AI Polish (Phases 2A & 2B)**.

---

### Phase 1A — Simulation Elevation Grid, Ramps, Bridges & Tier 1/2 Topology (`Accretion.Core` + `Accretion.Tests`)
- **Recommended Model:** `Gemini 4 Argon`
- **Reasoning Effort:** `Medium`
- **Why this pairing protects Argon quota:** Isolates all deterministic 60 Hz spatial math, bilinear height-field baking, cliff/chasm collision clamping, and zero-allocation unit tests into a single focused C# simulation turn without spending Argon tokens on Godot `SurfaceTool` mesh generation, shaders, or CLI smoke loops.

#### Prompt 1A (Copy-Paste Ready):
```markdown
Implement Phase 1A of the Multi-Elevation 2.5D Terrain architecture in `Accretion.Core` and `Accretion.Tests`.

### Constraints & Rules
- Do NOT read broad vault docs or `GEMINI.md`. Read ONLY the target files listed below.
- Zero heap allocations inside `GravityWorld.Step()`, `IntegrateRange()`, and `ResolveHorizons()`.
- Preserve deterministic `DetRng` seeding and all existing tests.

### Target Files to Read
1. `Game/Accretion.Core/Physics/Types.cs` (lines 55-150)
2. `Game/Accretion.Core/Physics/GravityWorld.cs` (lines 35-230, 295-495, 565-888, 920-1035, 1230-1295, 1450-1495)
3. `Game/Accretion.Core/World/TierSpawner.cs` (lines 80-245, 624-1126)

### Exact Implementation Spec
1. **`Game/Accretion.Core/Physics/Types.cs`**:
   - Add `ElevationBand : sbyte { Chasm = -1, LowerBasin = 0, MidPlateau = 1, HighSanctum = 2 }`.
   - Add `[Flags] public enum CellWalkFlags : byte { None = 0, Walkable = 1 << 0, Ramp = 1 << 1, Bridge = 1 << 2, ChasmVoid = 1 << 3, CliffEdge = 1 << 4 }`.
   - Add blittable structs `TerrainPlateau`, `TerrainRamp`, and `TerrainBridge`:
     - `TerrainPlateau`: `Vector2 Center, Vector2 HalfExtents, float CornerRadius, float RotationRad, ElevationBand Band, float Height3D`
     - `TerrainRamp`: `Vector2 Start, Vector2 End, float HalfWidth, ElevationBand LowBand, ElevationBand HighBand, float LowHeight3D, float HighHeight3D`
     - `TerrainBridge`: `Vector2 Start, Vector2 End, float HalfWidth, ElevationBand DeckBand, float DeckHeight3D, float ArchHeight3D, byte Destructible, byte Broken`
   - Add `public sealed class ElevationGrid` (`Dim = 128`, `Extent = ScaleTiers.WorldExtent = 1000f`, `CellSize = 2000f / 128f = 15.625f`):
     - Flat arrays: `HeightField`, `BandField`, `FlagsField`, `CliffNormalField` (size `128 * 128`).
     - `Build(ReadOnlySpan<TerrainPlateau> plateaus, ReadOnlySpan<TerrainRamp> ramps, ReadOnlySpan<TerrainBridge> bridges)`: Evaluates plateaus (higher `Band` wins, `Chasm` carves `-28f` voids), stamps ramps (linearly interpolating height between `Start` and `End` with `CellWalkFlags.Ramp | Walkable`), stamps unbroken bridges (`CellWalkFlags.Bridge | Walkable` with parabolic camber `ArchHeight3D * 4f * t * (1f - t)`), and computes `CliffNormalField` + `CliffEdge` flags where adjacent cells differ in `Band` without a `Ramp` or `Bridge`.
     - `[MethodImpl(MethodImplOptions.AggressiveInlining)] public float SampleHeight(Vector2 pos)`: Bilinearly interpolates `HeightField`.
     - `[MethodImpl(MethodImplOptions.AggressiveInlining)] public ElevationBand GetBand(Vector2 pos, out CellWalkFlags flags)`
     - `[MethodImpl(MethodImplOptions.AggressiveInlining)] public bool CanTraverseStep(Vector2 from, Vector2 to, float radius, out Vector2 normal, out Vector2 clampedPos)`: Returns `true` if `from` and `to` share the same walkable band, or either cell has `Ramp` or `Bridge`. Returns `false` and outputs outward `CliffNormalField` + clamped position if crossing into `ChasmVoid` (without `Bridge`) or across a cliff (`Band` mismatch without `Ramp`/`Bridge`).

2. **`Game/Accretion.Core/World/TierSpawner.cs`**:
   - Extend `BiomeTopology` with `TerrainPlateau[] Plateaus = new TerrainPlateau[32]; public int PlateauCount;`, `TerrainRamp[] Ramps = new TerrainRamp[32]; public int RampCount;`, `TerrainBridge[] Bridges = new TerrainBridge[16]; public int BridgeCount;`, and `public readonly ElevationGrid Elevation = new();`.
   - In `GenerateTier1` and `GenerateTier2` (and a default baseline in `GenerateCosmicTier`), populate deterministic multi-elevation layouts inspired by `Terrain.png`:
     - Central `LowerBasin` ($0\text{f}$), 3–4 surrounding `MidPlateau` ($+14\text{f}$) and 1–2 `HighSanctum` ($+28\text{f}$) terraces (hosting `GuardedCoreVault` and `HighDensityNursery` PoIs), 2 deep `Chasm` rifts ($-28\text{f}$), 4–6 `TerrainRamp` staircases connecting `LowerBasin <-> MidPlateau <-> HighSanctum`, and 2–3 `TerrainBridge` spans crossing the chasms.
   - Call `topo.Elevation.Build(...)` at the end of `GenerateTopology()`.

3. **`Game/Accretion.Core/Physics/GravityWorld.cs`**:
   - Expose `public float SampleElevation(Vector2 pos) => Topology != null ? Topology.Elevation.SampleHeight(pos) : 0f;`.
   - In `Step()` (attractor movement) and `IntegrateRange()` (body movement): When `Topology != null`, enforce `Topology.Elevation.CanTraverseStep(prevPos, newPos, radius, out var cliffNormal, out var clampedPos)`. Reflect velocity along `cliffNormal`; if an attractor impacts an upward cliff (`targetBand > currentBand`) at `normalSpeed > 180f` with `InvulnTicks == 0`, trigger existing Wall-Splat shed/stun.
   - In `IntegrateRange()` and `ResolveHorizons()`: Attenuate gravity pull by `1f / (1f + 0.18f * (dh - 8f) * (dh - 8f))` when `dh = MathF.Abs(SampleElevation(at.Position) - SampleElevation(b.Position)) > 8f`, and require `dh <= MathF.Max(10f, at.HorizonRadius * 0.65f)` in `Consume()`.
   - Allow `TranslateOrbitRingAndShearWake` (Phase-Shear Blink) to cross `ChasmVoid` cells if `newPos` lands on a `Walkable` cell with `|newBand - oldBand| <= 1`.
   - In `ResolveHorizons()` ballistic loop: allow `BodyClass.Ballistic` to fly over `ChasmVoid` and lower bands, colliding/ricocheting only when entering a cell whose `HeightField > sampleHeightAtOrigin + 6f`.
   - Update `HasLineOfSight(Vector2 a, Vector2 b)` to return `false` if an 8-step march along `ab` encounters `HeightField > MathF.Max(SampleElevation(a), SampleElevation(b)) + 6f`.

4. **Verification**:
   - Add `Game/Accretion.Tests/ElevationPhysicsTests.cs` covering height/flag sampling, ramp/bridge traversal vs. cliff/chasm blocking, gravity pull elevation attenuation, ballistic chasm flyover vs. cliff ricochet, and zero-allocation `Step()`.
   - Run `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj`.
```

---

### Phase 1B — Procedural 3D Terrain Mesh Builder, Triplanar Shader, Lighting & Tier 1/2 Visuals (`Game/src/` + `Game/shaders/`)
- **Recommended Model:** `Gemini 4 Hydrogen`
- **Reasoning Effort:** `Medium`
- **Why this pairing protects Argon quota:** Phase 1B is well-specified Godot 4 C# `SurfaceTool` / `ArrayMesh` generation, `.gdshader` authoring, `Main.tscn` lighting, and headless CLI smoke verification—ideal for `Gemini 4 Hydrogen (Medium)` while saving 100% of `Gemini 4 Argon` quota.

#### Prompt 1B (Copy-Paste Ready):
```markdown
Implement Phase 1B of the Multi-Elevation 2.5D Terrain architecture in `Game/src/`, `Game/shaders/`, and `Game/scenes/Main.tscn`.

### Target Files to Read
1. `Game/src/ArenaView.cs` (all lines)
2. `Game/src/MultiMeshBridge.cs` (all lines)
3. `Game/src/AbyssalLandmarks.cs` (all lines)
4. `Game/scenes/Main.tscn` (all lines)
5. `Game/Accretion.Core/Physics/Types.cs` (elevation types added in Phase 1A)

### Exact Implementation Spec
1. **Create `Game/shaders/terrain_arpg.gdshader` & `Game/shaders/chasm_mist.gdshader`**:
   - `terrain_arpg.gdshader`: World-space triplanar shader supporting `tier_index`, `tier_color`, `albedo_floor`, `albedo_cliff`, `albedo_path`, `rim_color`. Uses `COLOR.r` (elevation band), `COLOR.g` (cliff-edge stone/chitin trim), `COLOR.b` (cobble/flagstone path & ramp weight), and `COLOR.a` (crevice AO). Generates procedural normal-map Perturbation from world-space FBM derivatives, per-pixel roughness (`0.45` on paths, `0.85` on cliffs), and subtle bioluminescent/emissive veins in crevices.
   - `chasm_mist.gdshader`: Translucent depth-fog & god-ray shader rendered inside chasm openings at `Y = -14f`, drifting with `TIME` and letting the receding background layer peek through.

2. **Create `Game/src/TerrainMeshBuilder.cs`**:
   - Builds procedural 3D `Node3D` hierarchy for a `GravityWorld` and its `BiomeTopology`:
     - **Walkable Surface & Ramp `ArrayMesh` (`SurfaceTool`)**: Triangulates the $128 \times 128$ `ElevationGrid` where `(flags & Walkable) != 0`, skipping `ChasmVoid` cells (unless `Bridge` is set) to cut open true 3D chasms. Populates vertex normals and `COLOR.rgba` (`r`=band, `g`=cliff rim proximity, `b`=ramp/bridge/path weight, `a`=crevice AO).
     - **Sculpted Stratified Cliff `ArrayMesh`**: Along every grid edge where height drops by $> 2.0\text{f}$ or borders `ChasmVoid`, extrudes a 5-step vertical cliff wall down to `bottomY - 14f` with deterministic FBM horizontal rock/coral ledges and bevelled overhang lips (`CastShadow = On`).
     - **Bridge & Staircase `ArrayMesh`**: For each `TerrainRamp`, generates stepped stone/chitin treads and side curb parapets (`+2.5f` high). For each `TerrainBridge`, generates the arched deck, side parapets, and underside support pillars descending into the chasm.
     - **Biome Props `MultiMeshInstance3D`**: Spawns 350 deterministic perimeter/cliff-edge props per tier (Tier 1: gnarled chromatin root arches, glowing ATP clusters, pore pillars; Tier 2: hydrothermal spires, glowing chasm mushroom-corals, calcified rib arches, cascading brine waterfall ribbons on cliff edges).

3. **Update `Game/src/ArenaView.cs` & `Game/src/MultiMeshBridge.cs`**:
   - In `ArenaView.EnsureLayer(int tier)`: When `world.Topology != null`, replace the flat `PlaneMesh` with `TerrainMeshBuilder.Build(world, tier)` on the active layer (`k == 0`) and keep a lightweight chasm-backdrop plane at `Y = -28f`. Explicitly free and rebuild terrain meshes in `Init()` and `RebuildTierEnvironment()`.
   - Position `_wallMeshes[i]` and `_zoneMeshes[i]` at `baseY = world.SampleElevation(center)` so destructible barricades, gates, and hazard zones sit accurately on top of plateaus, bridges, and basins.
   - In `ArenaView.Refresh()` and `GetFocus()`: Sample `float y = arena.World.SampleElevation(p)` and place `SingularityVisual` at `new Vector3(p.X, y + 1.2f, p.Y)`. Smoothly interpolate camera target `Y`.
   - In `MultiMeshBridge.Upload()`: Sample `float y = _world.SampleElevation(pos)` for each live body and set the instance 3D transform `Y = y + hoverOffset`.

4. **Update `Game/scenes/Main.tscn`**:
   - Add a `DirectionalLight3D` named `SunKeyLight` (`rotation_degrees = Vector3(-52, -38, 0)`, `light_energy = 1.35`, `shadow_enabled = true`, `directional_shadow_mode = 0`, `directional_shadow_max_distance = 1800.0`).
   - Adjust `WorldEnvironment` ambient light (`ambient_light_energy = 0.45`, sky/color contribution) so cliff faces and chasm crevices exhibit crisp directional shadow contrast like `Terrain.png`.

5. **Mandatory Verification**:
   - Run `dotnet build Game\Accretion.Game.csproj`
   - Run `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj`
   - Run `C:\Godot\godot_console.exe --path Game --headless -- --smoke` and confirm `SMOKE OK`.
```

---

### Phase 2A — Cosmic Tiers 3–5 Multi-Elevation Topology & Rival AI Elevation Pathing (`Accretion.Core` + `Accretion.Tests`)
- **Recommended Model:** `Gemini 4 Argon`
- **Reasoning Effort:** `Medium`
- **Why this pairing protects Argon quota:** Focuses Argon exclusively on deterministic topology generation for Tiers 3–5 and elevation-aware `RivalBrain` navigation/waypoint selection in `Accretion.Core`.

#### Prompt 2A (Copy-Paste Ready):
```markdown
Implement Phase 2A of the Multi-Elevation 2.5D Terrain plan in `Accretion.Core` and `Accretion.Tests`: bespoke multi-elevation layouts for Tiers 3, 4, and 5 plus elevation-aware `RivalBrain` navigation.

### Target Files to Read
1. `Game/Accretion.Core/World/TierSpawner.cs` (lines 244-565)
2. `Game/Accretion.Core/Sim/RivalBrain.cs` (all lines)
3. `Game/Accretion.Core/Physics/Types.cs` (elevation structs)

### Exact Implementation Spec
1. **`Game/Accretion.Core/World/TierSpawner.cs` (`GenerateCosmicTier`)**:
   - **Tier 3 (Orbital Defense Grid)**: Create an elevated central Octagonal Citadel Deck (`MidPlateau`, $+14\text{f}$) with 4 corner Bastion Turret Sanctums (`HighSanctum`, $+28\text{f}$), separated from the outer hull ring (`LowerBasin`, $0\text{f}$) by 4 deep Vacuum Hull Breaches (`Chasm`, $-28\text{f}$), connected by 4 alloy `TerrainBridge` gantries and 6 `TerrainRamp` boarding slopes. Place `DestructibleCrust` barricades at bridge entrances.
   - **Tier 4 (Solar Heliosphere)**: Create 6 raised Proto-Planetary Iron Crust plateaus (`MidPlateau` $+14\text{f}$ and `HighSanctum` $+28\text{f}$) that cast elevation shadows blocking `SolarFlareSweep` CME waves from `(0,0)` (`HasLineOfSight` elevation occlusion!), separated by coronal rift chasms and linked by magnetic flux-tube `TerrainBridge` spans and basaltic forge ramps.
   - **Tier 5 (Supercluster Basin)**: Create a monumental Relic Fortress layout directly echoing `Terrain.png`'s spatial flow: an upper NW Fortress Sanctum (`HighSanctum`, $+28\text{f}$) descending via a grand carved staircase (`TerrainRamp`, `HalfWidth = 55f`) to a central courtyard plateau (`MidPlateau`, $+14\text{f}$), narrowing into a central Geodesic Viaduct (`TerrainBridge`, `HalfWidth = 38f`) spanning a deep intergalactic chasm (`Chasm`, $-28\text{f}$) toward the NE Nursery & Vault terrace (`MidPlateau`, $+14\text{f}$).
2. **`Game/Accretion.Core/Sim/RivalBrain.cs`**:
   - When a rival singularity's target PoI, cluster, or prey is on a different `ElevationBand` than the rival (`world.Topology.Elevation.GetBand`), steer toward the nearest connecting `TerrainRamp` or `TerrainBridge` entry point rather than pushing into an impassable cliff wall.
   - Add cliff/chasm avoidance feelers using `world.Topology.Elevation.CanTraverseStep`.
3. **Verification**:
   - Add unit tests in `Game/Accretion.Tests/ElevationPhysicsTests.cs` verifying Tier 3, 4, and 5 elevation topologies, Tier 4 `SolarFlareSweep` plateau shadow occlusion, and `RivalBrain` ramp/bridge routing across elevation bands.
   - Run `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj`.
```

---

### Phase 2B — Tiers 3–5 3D Architectural Prop Kits, Cascades & Final Smoke Verification (`Game/src/`)
- **Recommended Model:** `Gemini 4 Hydrogen`
- **Reasoning Effort:** `Medium`
- **Why this pairing protects Argon quota:** Completes the remaining 3D mesh kits, tier-specific material palettes, and headless smoke verification on `Gemini 4 Hydrogen`.

#### Prompt 2B (Copy-Paste Ready):
```markdown
Implement Phase 2B of the Multi-Elevation 2.5D Terrain plan in `Game/src/` and `Game/shaders/`: Tier 3–5 3D architectural cliff/bridge/prop kits and tier-adaptive lighting.

### Target Files to Read
1. `Game/src/TerrainMeshBuilder.cs`
2. `Game/src/ArenaView.cs`
3. `Game/shaders/terrain_arpg.gdshader`

### Exact Implementation Spec
1. **`Game/src/TerrainMeshBuilder.cs`**:
   - Add Tier 3, Tier 4, and Tier 5 procedural prop & architectural meshes to the `MultiMeshInstance3D` prop builder:
     - **Tier 3**: Crenellated alloy parapet battlements along `HighSanctum` edges, broken solar-array fins, glowing capacitor barrels/crates clustered near bridgeheads, and structural girder buttresses under gantry bridges.
     - **Tier 4**: Columnar obsidian cliff facets, glowing magma-fall ribbons cascading down cliff edges into coronal chasms, and crystalline silicate spires.
     - **Tier 5**: Monumental crenellated relic-fortress walls & gateway arch at the top of the grand staircase (mirroring the upper-left fortress gate of `Terrain.png`), glowing dark-essence reliquary chests at plateau overlooks, void-root tendrils wrapping cliff faces, and luminous crystal clusters deep inside the `-28f` chasm floor.
2. **`Game/src/ArenaView.cs`**:
   - Update `SunKeyLight` color and chasm mist shader uniforms per `focusTier` (T1 emerald-amber, T2 abyssal cyan, T3 orbital white-gold, T4 coronal orange, T5 relic violet-gold).
3. **Mandatory Verification**:
   - Run `dotnet build Game\Accretion.Game.csproj`
   - Run `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj`
   - Run `C:\Godot\godot_console.exe --path Game --headless -- --smoke` and confirm `SMOKE OK`.
```
