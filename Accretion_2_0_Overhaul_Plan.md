# Accretion 2.0 — Master Gameplay, 2.5D World & Combat Overhaul Spec

> [!IMPORTANT]
> **Architectural Invariant**: Every simulation system in this specification preserves `Accretion.Core`'s strict guarantees: **engine-agnostic C#**, **deterministic 60 Hz simulation (`DetRng`)**, **zero heap allocations inside `Step()`**, and **compound ARPG stat scaling**:
> $$\text{FinalStat} = \left(\text{Base} + \sum \text{Flat}\right) \times \left(1 + \sum \text{Increased}\right) \times \prod \left(1 + \text{More}\right)$$

---

## Executive Summary: Steam Market Synthesis & Core Diagnosis

### Why Accretion 1.0's Loop Breaks Down
Our audit of the current codebase alongside adjacent Steam hits (*Solar 2*, *Osmos*, *Nova Drift*, *Carrion*, *Maneater*, *Tasty Planet*, *Spore*, *Brotato*) pinpoints three fatal flaws keeping Accretion 1.0 in "tech-demo" territory:

1. **Passive Vacuuming & Hold-to-Mash Skills (`GameRoot.cs` L546–599, `Arena.cs` L183–206)**:
   - Matter with `MassResistance <= PullThreshold` passively swirls into `HorizonRadius` with zero timing or aiming agency.
   - Holding skill keys auto-fires cooldowns on tick `0`. Two of the four skills (`GravitationalSurge` and `QuasarJetBeam`) are disguised passive stat timers (`SurgeTicks = 90`, `JetTicks = 180`), and `AccretionRailSlingshot` completely ignores world bodies, hazards, barriers, and bosses.
2. **Flat 8000×8000 Plane & 2,500-Dot Grid Soup (`ArenaView.cs` L89–117, `TierSpawner.cs` L123–147)**:
   - Every tier renders as a flat `PlaneMesh` at `Y = -2f` with flat discs at `Y = 0f`.
   - `TierSpawner` scatters 2,500 bodies across a stratified uniform grid (`cols × rows`), creating homogeneous visual noise with no choke points, no line-of-sight blockers, and no environmental physics puzzles in Tiers 1, 3, 4, or 5.
3. **Omniscient AI Snowballing & Uncontested Tier-Jumping (`RivalBrain.cs` L81–198, `SimHost.cs` L222–235)**:
   - Every 20 ticks (`0.33s`), `RivalBrain` runs an omniscient grid query, insta-picks `Gravity`/`Economy` mutations with `0` delay, pops `QuasarJetBeam` (`PullThreshold * 6f`, `GainMult * 1.5f`) at `Progress >= 0.6f`, and swallows `RelativeMass = 16..50` Hazards/Apexes in a single frame for `+1.5` to `+4.0+` decades of mass.
   - Worse, `SimHost.Step()` immediately promotes that AI to Tier `N+1` and simulates upper tiers in parallel—handing the first ascended AI an uncontested 2,500-body buffet from Tier 2 straight to Tier 5 while the player is still in Tier 1.

```mermaid
flowchart LR
    subgraph Accretion_1_0["Accretion 1.0 (Broken Loop)"]
        A1["2,500-Dot Uniform Grid on Flat Plane"] --> A2["Passive Vacuuming + Hold-to-Mash Buffs"]
        A2 --> A3["Omniscient AI 1-Frames Hazards (PullThreshold x6)"]
        A3 --> A4["AI Teleports to Empty Tier 2..5 & Free-Farms"]
    end

    subgraph Accretion_2_0["Accretion 2.0 (Steam ARPG Loop)"]
        B1["2.5D Extruded Biomes, Choke Points & PoI Vaults"] --> B2["Capture Matter into Orbital Accretion Ring"]
        B2 --> B3["Micro-Decision: Implosion Devour vs. Kinetic Rail Hurl"]
        B3 --> B4["Strip Multi-Plate Hazards & Contest Central Rift Gatekeeper"]
    end
```

---

## Pillar 1 — Active Physics Combat, Skillshots & Tactile Controls

### 1.1 Input & Inertial Movement Overhaul (`InputCmd`, `GameRoot.cs`, `Arena.cs`)
- **Kill Hold-to-Auto-Fire**: Add `ushort PressedButtons` and `ushort ReleasedButtons` (or compute `ushort JustPressed = (ushort)(cmd.Buttons & ~s.PrevButtons)` inside `Arena.Step()`). Active skills **only** trigger on deliberate edge-transitions or charge-release edges—holding all four keys down no longer plays the game for you.
- **Inertial Weight & Braking Micro (*Nova Drift* / *Osmos* model)**:
  - Angular turn rate and linear deceleration scale inversely with current intra-tier radius $r = \text{RadiusFor}(\text{TierIndex}, \log_{10} M)$:
    $$\text{EffectiveAccel} = \frac{\text{Stats.Accel}}{1 + 0.18 \cdot (r - 1.0)}$$
  - High-momentum ramming (`Velocity.Length() > 0.75 * MaxSpeed`) carries physical kinetic impulse into destructible barriers and staggered foes, rewarding deliberate drift trajectories.

### 1.2 Core Mechanic: The Orbital Accretion Ring
Instead of passive consumption the instant a body touches `HorizonRadius`, matter captured inside `InfluenceRadius` enters a dynamic **Orbital Accretion Ring** around the attractor:

- **Deterministic State Representation (`AttractableBody` in `Types.cs`)**:
  - Extend `BodyClass : byte` with `Ballistic = 5`.
  - Add `byte OrbitState` (`0 = Free`, `1 = Orbiting`, `2 = BallisticProjectile`) and `byte ArmorPlates` (`0` for Sub/Debris, `1–3` for Hazards, `5–8` for Apexes) to `AttractableBody` (preserving blittable cache-friendly alignment).
  - When a `Sub`, `Debris`, or unarmored `Tethered` body with `MassResistance <= at.PullThreshold` reaches the orbital capture band $[1.35 \cdot R_{\text{horizon}}, 2.80 \cdot R_{\text{horizon}}]$, it locks into `OrbitState = 1` (`Anchor = attractorIndex`), orbiting tangentially at angular speed $\omega_{\text{ring}} = \text{clamp}(\text{at.Spin}, 6.0, 28.0)$.
- **Capacity & Passive Trickle vs. Active Agency**:
  - Maximum ring capacity is `MaxOrbitBodies = 16 + (int)(Stats.OrbitalCapacityFlat)` (tracked via `int OrbitCount` on `Attractor`).
  - Orbiting bodies decay across the event horizon slowly (`1` body every `45` ticks passively), **or** the player actively spends their Orbital Ring in two ways:
    1. **Implode the Ring (`Slot 1 — ImplosionPulse`)**: Crush all orbiting bodies across the event horizon simultaneously for burst mass + combo multiplier.
    2. **Weaponize the Ring (`Slot 2 — KineticRailHurl` / `Slot 3 — RelativisticQuasarLance`)**: Rip orbiting bodies out of orbit and launch them as high-velocity kinetic projectiles or vaporize them as relativistic plasma fuel.

### 1.3 Redesigned Active Skill Kit (`Defs.SkillId`)

| Slot | Old 1.0 Skill (Broken) | New 2.0 Skill (Active Physics) | Cooldown | Tactical Micro-Decision & Physics Interaction |
| :--- | :--- | :--- | :---: | :--- |
| **Slot 0 (Mobility)** | `WarpBlink` (Instant clamping teleport) | **Phase-Shear Blink** | `3.0s` (`180t`) | High-impulse directional phase dash (`dist = 220f * Agility + 90f`) carrying your **Orbital Accretion Ring** with you. Leaves a `180f` **Gravitational Shear Wake** line segment for `30` ticks that severs `Tethered` anchors (`Strain -= 50f`) and grants a `12`-tick **Phase Parry** window: blinking *through* an enemy projectile or hazard shockwave converts its energy into `+25%` instant cooldown refund and `2` bonus orbital debris bodies. |
| **Slot 1 (Primary)** | `GravitationalSurge` (Passive `+200% Pull` for `90t`) | **Singularity Implosion Pulse** | `5.0s` (`300t`) | **Two-Beat Active Devour**: Emits a `0.25s` (`15t`) inward radial snap followed by a Hawking shockwave. Immediately collapses **all** bodies currently in your **Orbital Accretion Ring** into your `HorizonRadius` with a **Compression Combo Bonus**: $$\text{MassBonus} = 1.0 + 0.06 \times \min(\text{OrbitCount}, 15)$$ Simultaneously pushes back nearby Hazards/Rivals (`radius = HorizonRadius * 3.2f`, `impulse = 280f`) and deflects incoming `BallisticProjectile` bodies. *Whiff penalty*: Casting with `OrbitCount == 0` yields zero mass and leaves your horizon destabilized (`ShedResist *= 0.5f` for `45t`). |
| **Slot 2 (Offensive)** | `AccretionRailSlingshot` (Rival-only cone check) | **Kinetic Rail Hurl** | `6.5s` (`390t`) | **Orbital Shotgun / Railgun**: Rips up to `6` bodies out of your **Orbital Accretion Ring** (or sacrifices `0.08` decades of raw mass to forge `3` dense slag slugs if your ring is empty) and launches them along `cmd.Aim` at `Speed = 920f * Stats.RailDamageMult` (`OrbitState = 2`, `Class = BodyClass.Ballistic`). Ballistic bodies physically collide with **Hazards, Apex Bosses, Destructible Barriers, and Rivals**: each impact strips `1` `ArmorPlate`, deals `0.08 * RailDamageMult` decades of shed damage, and imparts heavy knockback. Preserves tangential slingshot boost (`+Spin * 6f`) when cast inside a larger well's `InfluenceRadius`. |
| **Slot 3 (Ultimate)** | `QuasarJetBeam` (Passive `PullThreshold * 6f` buff) | **Relativistic Quasar Lance** | `20.0s` (`1200t`) | **Channeled Sweeping Plasma Beam (`90t` / `1.5s`)**: Fires a true directional relativistic jet (`length = 580f`, `halfWidth = 22f`) along `cmd.Aim` with weighty angular tracking (`maxTurnRate = 2.4 rad/s`). Consumes `1` orbiting ring body every `12` ticks (or drains `0.015` decades/sec as *Osmos*-style mass fuel) to deal continuous thermal shear in the beam capsules: strips `1` `ArmorPlate` every `18` ticks on Hazards/Apexes, melts destructible barriers, slices Rival accretion rings apart, and applies continuous reverse recoil thrust (`-Aim * 190f`) to the caster for drift-kiting. |

---

## Pillar 2 — Real 2.5D Terrain, Biome Topography & Environmental Hazards

### 2.1 Allocation-Free Deterministic Topography Engine (`GravityWorld.cs`)
Replace the Tier-2-only hardcoded `AbyssalMap` check (`GravityWorld.cs` L157–221) with a unified, pre-allocated **`BiomeTopology`** struct container inside `GravityWorld` active across **all 5 Tiers**:

```csharp
namespace Accretion.Core.Physics;

public enum WallKind : byte
{
    SolidBasalt = 0,          // Indestructible blocker; triggers full kinetic wall-splat & ricochet
    DestructibleCrust = 1,    // Breaks when accumulated Strain >= BreakThreshold or hit by KineticRailHurl
    SemiPermeableGate = 2,    // Allows Sub/Debris & small attractors through; blocks large attractors & Apexes
    ReflectiveCrystal = 3     // Reflects BallisticProjectiles & refracts RelativisticQuasarLance
}

public enum HazardZoneKind : byte
{
    LinearCurrent = 0,        // Directional fluid/plasma stream (push force along Dir)
    VortexEddy = 1,           // Tangential whirlpool / magnetic eddy
    CrushingPressure = 2,     // Periodic barometric/thermal crush unless OrbitCount >= 4
    SolarFlareSweep = 3,      // Periodic radial radiation wave; blocked by SolidBasalt shadow
    StealthPocket = 4         // Nebula fog / bio-mucus: hides occupant from AI LoS & dampens external pull by 60%
}

public struct TerrainWallSegment
{
    public Vector2 Start;
    public Vector2 End;
    public float Thickness;
    public float Height3D;          // Used by ArenaView for 2.5D extrusion (e.g., 14f..36f)
    public float Strain;
    public float BreakThreshold;
    public int FirstBodyIndex;      // Embedded matter released when shattered
    public ushort BodySpanCount;
    public WallKind Kind;
    public byte Broken;
}

public struct EnvironmentalZone
{
    public Vector2 Center;
    public Vector2 Direction;
    public float Radius;
    public float ForceMagnitude;
    public int PulsePeriodTicks;
    public int PhaseOffsetTicks;
    public HazardZoneKind Kind;
    public byte Active;
}
```

- **Pre-Allocated Capacities in `GravityWorld`**:
  - `public readonly TerrainWallSegment[] Walls = new TerrainWallSegment[64];` (`public int WallCount;`)
  - `public readonly EnvironmentalZone[] Zones = new EnvironmentalZone[32];` (`public int ZoneCount;`)
- **Deterministic Physics Interactions in `GravityWorld.Step()` (Zero Allocations)**:
  1. **Attractor vs. Wall Collision & Wall-Splat**: Capsule-sphere intersection against `Walls[0..WallCount]`. If an Attractor is knocked into a wall at relative normal speed $v_n > 180\text{ u/s}$ (e.g. from a rival's `KineticRailHurl` or `SingularityImplosionPulse`), it suffers a **Wall-Splat** (`+50%` bonus shed mass loss and `30`-tick stun/drag).
  2. **Body & BallisticProjectile vs. Wall Ricochet**: `BallisticProjectile` bodies reflect elastically off `SolidBasalt` and `ReflectiveCrystal` walls (`v -= 2 * Dot(v, n) * n`), enabling **kinetic pinball shots** around corners in narrow canyons. Hitting a `DestructibleCrust` wall adds `b.Mass * 12f` to `wall.Strain`, shattering the wall and spilling its embedded high-value bodies when `Strain >= BreakThreshold`.
  3. **Line-of-Sight Raycast Helper (`HasLineOfSight(Vector2 a, Vector2 b)`)**: Allocation-free segment-vs-segment check against unbroken `SolidBasalt`/`DestructibleCrust` walls and `StealthPocket` zones.

### 2.2 Five-Tier Biome Topography & Environmental Forces

| Tier | Biome Name | Solid & Destructible Geometry (`Walls`) | Dynamic Force Fields & Hazards (`Zones`) |
| :---: | :--- | :--- | :--- |
| **Tier 1** | **Sub-Micron Vat** | **Voronoi Cellular Chambers**: `LipidMembrane` walls now form real physical `DestructibleCrust` segments (`WallCount = 28`) dividing the map into 6 organic cellular chambers, connected by **Semi-Permeable Ion Gates** (`WallKind.SemiPermeableGate`). | **Cytoplasmic Peristalsis Currents**: Rhythmic fluid waves pulsing through vascular capillaries (`Period = 240t`) + **Mucus Vacuole Stealth Pockets** where small singularities can hide from rivals. |
| **Tier 2** | **Hadal Abyssal Trench** | **Basalt Trench Labyrinth & Coral Vaults**: `18` towering `SolidBasalt` canyon walls (`Height3D = 28f`) forming narrow abyssal gorges, plus `8` `DestructibleCrust` calcified coral vaults sealing off nutrient pockets. | **Hydrothermal Geyser Plumes** (high-impulse vertical/lateral vents) + **Hadal Crushing Pressure Zones** in the outer deep that strip mass every `60t` unless the player maintains an ablative Orbital Ring (`OrbitCount >= 4`). |
| **Tier 3** | **Orbital Defense Grid** | **Tectonic Crust Plates & Derelict Hulls**: `16` armored satellite bulkheads (`DestructibleCrust`, breached only via `KineticRailHurl`) + `8` `ReflectiveCrystal` solar-array mirrors for banking rail shots. | **Kessler Shrapnel Belts** (high-speed rotary `VortexEddy` lanes) + **2 Fixed Moonlet Gravity Wells** that curve projectile and movement paths for orbital slingshots. |
| **Tier 4** | **Solar Heliosphere** | **Proto-Planetary Iron Cores & Magnetic Conduits**: `14` super-dense `SolidBasalt` planetary cores that cast protective **Thermal Shadows** radially away from `[0, 0]`. | **Coronal Mass Ejection (CME) Sweeps** (`SolarFlareSweep` every `420t`): lethal radial plasma waves expanding from the central star—players and rivals **must** duck into the shadow cone behind a planetary core or shed `0.35` decades! |
| **Tier 5** | **Supercluster Basin** | **Relativistic Event Barriers & Crystalline Lensing Arches**: `16` `ReflectiveCrystal` geodesic arches and `8` dark-matter anchor walls framing the central convergence basin. | **Dark-Matter Filament Highways** (`LinearCurrent` hyper-lanes connecting cluster nodes) separated by **Entropy Void Dead-Zones** (`CrushingPressure` Hawking radiation fields). |

### 2.3 Replacing Uniform Grid Soup with Ecological Points of Interest (`TierSpawner.cs`)
Delete the uniform stratified grid loop (`cols × rows` over `[-1200, 1200]` in `TierSpawner.cs` L123–147) and replace it with a deterministic **PoI Graph Spawner** (~`1,400` curated, structured bodies instead of `2,500` uniform noise dots):

```mermaid
flowchart TD
    Rift["Central Singularity Rift (0, 0)<br/>Apex Gatekeeper Sanctum + Ascension Conduit"]
    VaultA["Guarded Core Vault (NW)<br/>Choke-Point Wall + 3 Armored Hazards + Exotic Core"]
    VaultB["Guarded Core Vault (SE)<br/>Choke-Point Wall + 3 Armored Hazards + Exotic Core"]
    Nursery1["High-Density Nursery (NE)<br/>Sealed by Destructible Crust + Rich Sub/Catalyst Cluster"]
    Nursery2["High-Density Nursery (SW)<br/>Sealed by Destructible Crust + Rich Sub/Catalyst Cluster"]
    Pinball["Kinetic Pinball Canyon & Stealth Pockets<br/>High-Speed Currents + Low-Density Transit Lanes"]

    Nursery1 --- Pinball
    Nursery2 --- Pinball
    VaultA --- Pinball
    VaultB --- Pinball
    Pinball --- Rift
```

1. **4–6 High-Density Nurseries (`60%` of Sub-Matter)**: Tightly clustered resource pockets enclosed by `DestructibleCrust` membranes/barriers. Cracking a nursery wall triggers a satisfying pressurized burst of edible matter.
2. **2–3 Guarded Core Vaults**: Narrow canyon chambers guarded by `2–3` multi-plate `Hazard` sentinels protecting a high-essence catalyst cluster and a guaranteed **Exotic Core Anomaly**.
3. **Narrow Ambush Corridors & Pinball Canyons**: Choke points (`width = 160f..240f`) lined with `SolidBasalt` walls, `LinearCurrent` streams, and `StealthPocket` nebula clouds.
4. **Low-Density Transit Lanes (`35%` of map area)**: Intentionally sparse negative space so the player can read threats, aim long-range `KineticRailHurl` skillshots, and execute high-speed drift maneuvers without visual clutter.
5. **Central Singularity Rift (`[0, 0]`, `radius = 280f`)**: The boss sanctum where the Tier's **Apex Gatekeeper** patrols and where Tier Ascension is contested.

### 2.4 True 2.5D Extruded Presentation (`ArenaView.cs` & `MultiMeshBridge.cs`)
- **3D Extruded Canyon & Membrane Geometry (`ArenaView.cs`)**:
  - Replace the lone flat `PlaneMesh` look with a pre-allocated pool of `64` procedural/box-extruded `MeshInstance3D` wall segments (`_wallMeshes[64]`) and `32` environmental zone visualizers (`_zoneMeshes[32]`), rebound deterministically in `ArenaView.RebuildTierEnvironment(GravityWorld world)` on tier transitions and `Init()`.
  - Each `TerrainWallSegment` extrudes vertically from `Y = -4f` to `Y = +wall.Height3D` (`14f..36f`), casting real 3D parallax silhouettes and emissive rim lighting against the tilted 2.5D perspective camera.
- **Multi-Depth Parallax & 3D Body Meshes (`MultiMeshBridge.cs`)**:
  - Give bodies deterministic vertical relief (`Y` coordinate derived from `EntityId` hash within `[-1.5f, +2.5f]`, with `OrbitState == 1` bodies banking on a tilted 3D orbital plane $\Delta Y = r_{\text{orbit}} \sin(\theta) \cdot 0.22$ around the attractor!).
  - Render `Hazard` and `Apex` bodies with rotating 3D armor-ring sub-instances that visually shatter plate-by-plate as `b.ArmorPlates` decreases.

---

## Pillar 3 — AI Rival Overhaul, Anti-Snowball Pacing & Tier Gatekeeping

### 3.1 Fixing the Snowball Math (`GravityWorld.cs` & `Singularity.cs`)
1. **Eliminate Instant Hazard/Apex Vacuuming**:
   - Remove `PullThreshold *= 6f` from `Singularity.ToAttractor()` (`Singularity.cs` L131).
   - In `GravityWorld.ResolveHorizons()` (L663–668), **forbid** `Consume()` on any `BodyClass.Hazard` or `BodyClass.Apex` while `b.ArmorPlates > 0`.
   - Colliding with an armored Hazard or Apex **always** triggers `ShedHit()` unless `b.ArmorPlates == 0`.
2. **Multi-Plate Armor Stripping Mechanics**:
   - `Hazard` bodies spawn with `ArmorPlates = 2` (`RelativeMass = 6..12`); `Apex` bosses spawn with `ArmorPlates = 6` (`RelativeMass = 30`).
   - How `ArmorPlates` are stripped:
     - **Kinetic Rail Hurl Impact**: `-1` plate per ballistic slug hit (`-2` if the slug ricocheted off a wall first!).
     - **Relativistic Quasar Lance**: `-1` plate per `18` ticks of continuous beam contact.
     - **Wall-Splat**: Knocking a Hazard into a `TerrainWallSegment` with `SingularityImplosionPulse` strips `-1` plate.
   - Once `ArmorPlates == 0`, the Hazard/Apex enters a `180`-tick **Exposed Core Window** (`VisualType` flashes critical, `MassResistance` drops to `0.5f`), allowing any attractor to pull and devour it via `SingularityImplosionPulse`!
3. **Digestion Buffer & Single-Eat Cap (`Singularity.cs`)**:
   - Replace instantaneous `at.Log10Mass += b.Mass * MassGainPerRel ...` for large bodies (`b.Mass > 2.0f`) with a **Digestion Buffer (`double DigestingMassDecades`)**:
     - Instant gain is capped at `0.15` decades; the remaining gain (capped at `MaxSingleEatDecades = 0.55` decades per Hazard, `1.20` decades per Apex) enters `DigestingMassDecades` and digests at `0.12` decades/sec (`0.002` decades/tick).
     - While `DigestingMassDecades > 0.1`, the singularity glows with an unstable core and moves `15%` slower (`DigestionDrag`). Taking a `KineticRailHurl` hit while digesting spills `40%` of `DigestingMassDecades` out as collectible high-value `Debris`!

### 3.2 Tier Ascension Gatekeeping & Tier-Envelope Leashing (`SimHost.cs` & `Arena.cs`)
- **No Silent Teleportation at `FloorLog10Mass(TierIndex + 1)`**:
  - Reaching `100%` mass progress (`Log10Mass >= ScaleTiers.FloorLog10Mass(TierIndex + 1)`) sets `s.CriticalMassReady = true`, **not** `s.AscendPending = true`.
  - To trigger `AscendPending = true`, a Singularity with `CriticalMassReady` must **breach the Central Singularity Rift** at `[0, 0]`:
    1. The Tier's **Apex Gatekeeper** must either be slain/consumed (which immediately opens the Rift and grants the killer instant ascension) **or** its outer containment seal must be broken.
    2. Once the Rift is open, a `CriticalMassReady` Singularity must channel inside `[0, 0]` (`radius <= 140f`) for `180` ticks (`3.0s` `RiftChannelTicks`). Taking a `KineticRailHurl` or `SingularityImplosionPulse` hit resets `RiftChannelTicks` by `60` ticks!
- **Tier-Envelope Leashing in `SimHost.Step()` (Zero Off-Screen Upper-Tier Free-Farming)**:
  - **Rule 1 — Player-Anchored Active Tier**: `SimHost` only steps the Arena corresponding to the human player's current tier (`ActiveTier = Player.TierIndex`). Upper tiers (`Tier > ActiveTier`) are **not** stepped in the background before the player arrives.
  - **Rule 2 — Rival Rift Contest Climax**: If an AI Rival reaches `CriticalMassReady` while in the player's tier, it cannot vanish into Tier `N+1` uncontested. Instead, it marches to `[0, 0]` and begins channeling the Central Singularity Rift (`RiftProgress` climbs from `0% -> 100%` over `12` seconds while broadcasting a global HUD/radar siren: *"WARNING: RIVAL SINGULARITY BREACHING TIER RIFT"*). This creates an urgent, high-stakes mid-tier climax where the player must intercept and smash the rival off the Rift!
  - **Rule 3 — Synchronized Tier Promotion**: When the human player ascends to Tier `N+1`, surviving rivals are migrated/re-seeded into Tier `N+1` within a tight competitive mass envelope (`FloorLog10Mass(N+1) + [-0.2, +0.4]` decades), ensuring every tier starts as a fair, tense ecosystem.

### 3.3 Ecological AI Personalities & Fair Telegraphing (`RivalBrain.cs`)
Replace the single omniscient `RivalBrain` with `enum RivalPersonality : byte { ScavengerOrbiter = 0, TerritorialAmbusher = 1, ApexBruiser = 2 }`:

| AI Personality | Ecological Behavior & Movement | Combat & Skill Usage | Counterplay for the Player |
| :--- | :--- | :--- | :--- |
| **Scavenger Orbiter** | Patrols perimeter nurseries; prioritizes building a full `12+` body **Orbital Accretion Ring** before committing to fights. | Fires defensive `KineticRailHurl` spreads when approached; uses `SingularityImplosionPulse` as soon as `OrbitCount >= 10`. | Blink through its rail volley with `PhaseShearBlink` and hit it right after it implodes its ring. |
| **Territorial Ambusher** | Lurks inside `StealthPocket` nebula clouds near canyon choke points; waits for targets with `DigestingMassDecades > 0.15`. | Launches surprise `KineticRailHurl` shots aimed to **Wall-Splat** targets against `SolidBasalt` canyon walls. | Flush stealth pockets with `RelativisticQuasarLance` or bait its ambush shot near a `ReflectiveCrystal` wall. |
| **Apex Bruiser** | Contests Guarded Core Vaults and the Central Apex Boss; aggressively strips `ArmorPlates` off Hazards. | Uses `RelativisticQuasarLance` to melt Hazard armor plates, then swoops in for the exposed core. | Let the Bruiser strip 5 of 6 plates off an Apex or Hazard, then knock the Bruiser away with `ImplosionPulse` to steal the exposed core! |

- **Fair Perception & Telegraphing Rules**:
  - **Line-of-Sight Culling**: `RivalBrain` ignores targets blocked by `TerrainWallSegment` (`HasLineOfSight == false`) or hidden inside a `StealthPocket` beyond `120f`.
  - **Telegraph Window (`TelegraphTicks = 24`)**: Before an AI fires `KineticRailHurl` or `RelativisticQuasarLance`, it locks its aim vector and sets `s.TelegraphSkillSlot` for `24` ticks (`0.4s`), rendering a bright laser/trajectory telegraph in `ArenaView` so skilled players can dodge or `PhaseShearBlink` parry.
  - **Human-Paced Draft Delay**: `RivalBrain` waits `90` ticks (`1.5s`) before picking a mutation card and selects cards matching its `RivalPersonality` tag affinity rather than always stacking `Economy`.

---

## Pillar 4 — Steam-Viable Progression, Build-Defining Mutations & Run Structure

### 4.1 Build-Defining Mechanical Mutations (`Defs.cs`)
Extend `MutationDef` and `ExoticCoreDef` with a `MutationMechFlags Mech` bitmask (`[Flags] public enum MutationMechFlags : uint`) alongside `Mods`. Every mutation still contributes clean additive/multiplicative stats to the compound formula:
$$\text{FinalStat} = \left(\text{Base} + \sum \text{Flat}\right) \times \left(1 + \sum \text{Increased}\right) \times \prod \left(1 + \text{More}\right)$$
**and** unlocks a distinct physics behavior in `Arena.Step()` / `GravityWorld.Step()`:

| ID | Mutation Name | Tag | Mechanical Physics Behavior (`MutationMechFlags`) | Compound Stat Modifiers (`Mods`) |
| :---: | :--- | :---: | :--- | :--- |
| `0` | **Neutron Battering Core** | `Defense` | High-speed ramming (`v > 0.7 * MaxSpeed`) strips `1` `ArmorPlate` on contact and triggers `-50%` self knockback. | `DensityAdd = +2`, `ShedResistAdd = +0.15f` |
| `1` | **Wide Geodesic Well** | `Gravity` | Increases **Orbital Accretion Ring** capture band width by `+40%` and adds `+4` `OrbitalCapacityFlat`. | `InfluenceInc = +0.25f` |
| `2` | **Tidal Shear Lock** | `Gravity` | Bodies trapped in your Orbital Ring for `3.0s` have their `MassResistance` permanently halved and take `+25% More` implosion compression bonus. | `PullInc = +0.20f` |
| `3` | **Superheated Plasma Torus** | `Spin` | When `OrbitCount >= 6`, your Orbital Ring ignites into a plasma buzzsaw that automatically strips `1` `ArmorPlate` every `45t` from adjacent Hazards/Rivals. | `SpinAdd = +10f` |
| `4` | **White-Hole Afterimage** | `Mobility` | Casting **Phase-Shear Blink** leaves a White Hole at your origin that detonates after `40t`, blasting nearby bodies/enemies outward (`impulse = 340f`). | `DriftInc = +0.20f` |
| `5` | **Hawking Siphon Condenser** | `Economy` | Deflecting an enemy projectile or stripping an `ArmorPlate` spawns `2` high-essence `Catalyst` shards directly into your Orbital Ring. | `GainInc = +0.10f`, `ShedResistAdd = +0.10f` |
| `6` | **Catalyst Chain-Fission** | `Economy` | Devouring `5+` bodies simultaneously with **Singularity Implosion Pulse** triggers a fission chain that doubles `DarkEssence` gained from that pulse. | `EssenceInc = +0.20f` |
| `7` | **Chrono Slipstream** | `Mobility` | Each body hurled by **Kinetic Rail Hurl** that strikes a target refunds `0.4s` (`24t`) of **Phase-Shear Blink** and **Implosion Pulse** cooldowns. | `CooldownRed = +0.12f` |
| `8` | **Crystalline Mirror Shell** | `Defense` | Casting **Singularity Implosion Pulse** with `8+` orbiting bodies grants a `90t` reflective horizon shell that bounces enemy ballistic slugs back at `1.3x` speed. | `ShedResistAdd = +0.20f` |
| `9` | **Gorging Event Horizon** | `Economy` | Increases `DigestionBuffer` conversion speed by `+60%` and turns `DigestionDrag` into `+25%` bonus ramming mass. | `ThresholdAdd = +1.5f` |
| `10` | **Binary Satellite Well** | `Gravity` | Spawns an autonomous **Micro-Singularity Satellite** orbiting at `0.75 * InfluenceRadius` that captures up to `4` bodies and echoes your **Implosion Pulse**. | `PullInc = +0.10f`, `SpinAdd = +4f` |
| `11` | **Photon Ricochet Flail** | `Spin` | Projectiles fired by **Kinetic Rail Hurl** bounce up to `3` times off `TerrainWallSegment`s, gaining `+30% More` impact damage per bounce. | `InfluenceInc = +0.15f`, `SpinAdd = +5f` |
| `12` | **Gravitational Grapple Tether** | `Mobility` | **Kinetic Rail Hurl** hits on an Apex or Rival anchor a physical spring tether for `120t`, letting you whip them into walls or slingshot around them. | `RailDamageInc = +0.45f`, `DriftInc = +0.10f` |
| `13` | **Prismatic Quasar Splitter** | `Spin` | **Relativistic Quasar Lance** splits into a `3`-prong trifurcated beam when firing through your own Orbital Ring (`OrbitCount >= 4`) or hitting a `ReflectiveCrystal` wall. | `JetDurationInc = +0.35f`, `CooldownRed = +0.05f` |

### 4.2 15–20 Minute Steam Run Pacing & Multi-Stage Boss Fights
Each full run spans **5 Tiers × ~3.5 minutes per Tier = ~17.5 minutes**:
1. **Phase A — Nursery Breach & Ring Building (`0:00 – 1:15`)**: Crack `DestructibleCrust` nursery walls using `KineticRailHurl`, build your first `Orbital Accretion Ring`, level up twice via `DarkEssence`, and draft your core mechanical mutation synergy.
2. **Phase B — Guarded Vault Contest & Immune Escalation (`1:15 – 2:30`)**: Breach a Guarded Core Vault to socket an **Exotic Core**. At `50%` tier mass progress, the biome triggers an **Ecosystem Immune Response** (*Maneater* / *Solar 2* style): an elite hunter pack or rival ambush squad spawns to contest your territory.
3. **Phase C — Apex Gatekeeper & Rift Showdown (`2:30 – 3:30`)**: Reach `CriticalMassReady` and converge on the **Central Singularity Rift**:
   - **Tier 1 (`Mitotic Leviathan`)**: `6` armor plates; cleaves into `2` tethered `MitoticDaughter` bosses at `3` plates remaining (`GravityWorld.cs` L715), requiring a `PhaseShearBlink` shear wake to sever their mitotic bridge before they regenerate.
   - **Tier 2 (`Abyssal Behemoth`)**: Uses hydrothermal vents to charge across the trench; players must bait its charge into `SolidBasalt` canyon pillars to crack its carapace plates.
   - **Tier 3 (`Planetary Aegis Grid`)**: Surrounded by rotating `ReflectiveCrystal` shield satellites; requires banking `KineticRailHurl` shots through the shield gaps.
   - **Tier 4 (`Binary Pulsar Dreadnought`)**: Twin orbiting pulsar cores connected by a lethal plasma beam; players must use planetary core shadows to survive its CME flares and sever the binary link.
   - **Tier 5 (`The Great Attractor`)**: Multi-phase cosmic mirror duel at `[0, 0]` that pulls entire dark-matter filaments inward.

### 4.3 Steam Visual & Audio "Juice" Hooks (`ArenaView.cs`, `HudOverlay.cs`)
- **Screen-Space Schwarzschild Lensing**: Scale distortion strength dynamically during `SingularityImplosionPulse` and `RelativisticQuasarLance` firing.
- **2-Frame Impact Hit-Stop & Camera Shake**: Trigger a `33ms` presentation freeze-frame (visual interpolation pause only; deterministic `SimHost` tick timer remains untouched) + directional camera kick when shattering a `DestructibleCrust` wall, stripping the final `ArmorPlate` off an Apex, or landing a Rival **Wall-Splat**.
- **Tactile Orbital Ring Telemetry**: Render a crisp diegetic ring gauge around the player's singularity showing current `OrbitCount / MaxOrbitBodies`, armor-plate pips on nearby Hazards/Apexes, and incoming AI `TelegraphTicks` laser lines.

---

## Pillar 5 — Quota-Optimized Phased Implementation Plan

> [!TIP]
> **Argon Quota Conservation Strategy**: Every phase below strictly separates **Core C# Deterministic Simulation & Math** (**Gemini 4 Argon — Medium Effort**) from **Godot 3D Presentation, Shaders, HUD & CLI Verification** (**Gemini 4 Hydrogen — Medium Effort**, or **Gemini 3.8 Flash** for lightweight wiring/smoke runs). Prompts for Argon agents must inline exact struct signatures and target line ranges so Turn-1 context stays minimal.

```mermaid
flowchart TD
    P1A["Phase 1A (Argon Medium)<br/>Orbital Ring, 4 Active Skills & Edge-Triggered Input"] --> P1B["Phase 1B (Hydrogen Medium / Flash)<br/>Skill Telegraph VFX, Ring HUD & Smoke Tests"]
    P1B --> P2A["Phase 2A (Argon Medium)<br/>Multi-Plate Armor, Digestion Buffer & Rift Gatekeeping"]
    P2A --> P2B["Phase 2B (Hydrogen Medium / Flash)<br/>Rift Siren HUD, Armor Plate Meshes & Tests"]
    P2B --> P3A["Phase 3A (Argon Medium)<br/>Unified BiomeTopology Walls, Zones & PoI Spawner"]
    P3A --> P3B["Phase 3B (Hydrogen Medium / Flash)<br/>2.5D Extruded Canyon Meshes & MultiMesh Relief"]
    P3B --> P4A["Phase 4A (Argon Medium)<br/>3 AI Personalities, LoS Culling & 14 Mechanical Mutations"]
    P4A --> P4B["Phase 4B (Hydrogen Medium / Flash)<br/>Hit-Stops, Lensing Juice, Codex & Full Run Verification"]
```

---

### Phase 1: Active Physics Combat & Orbital Accretion Ring Overhaul
- **Phase 1A — Core Simulation (`Gemini 4 Argon — Medium Effort`)**:
  - **Target Files**:
    - [Types.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/Types.cs#L7-L61): Add `BodyClass.Ballistic = 5`, `byte OrbitState`, `byte ArmorPlates` to `AttractableBody`; add `int OrbitCount` to `Attractor`; add `PhysEventKind.ArmorStripped = 3, WallShattered = 4`.
    - [Defs.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Defs.cs#L65-L72): Update skill names/cooldowns (`Phase-Shear Blink`, `Singularity Implosion Pulse`, `Kinetic Rail Hurl`, `Relativistic Quasar Lance`).
    - [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L1-L140): Add `ushort PrevButtons`, `int PhaseParryTicks`, `int LanceTicks`, `Vector2 LanceDir`; remove `PullThreshold * 6f` from `ToAttractor()`.
    - [Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L96-L265): Replace hold-to-mash skill loop with edge-triggered `JustPressed`; implement `CastPhaseBlink()`, `CastImplosionPulse()`, `CastKineticRailHurl()`, and `TickQuasarLance()`.
    - [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L224-L792): Implement orbital ring capture band (`OrbitState = 1`), `CollapseOrbitRing(int attractorIdx)`, and `BallisticProjectile` swept collision against Hazards, Apexes, and Attractors.
  - **Unit Tests (`Accretion.Tests`)**:
    - `OrbitalRing_CapturesAndImplodesWithComboBonus()`
    - `KineticRailHurl_LaunchesOrbitingBodiesAndStripsHazardArmor()`
    - `SkillCast_RequiresEdgeTransition_DoesNotAutoRepeatOnHold()`
- **Phase 1B — Presentation & Verification (`Gemini 4 Hydrogen — Medium Effort` or `Gemini 3.8 Flash`)**:
  - **Target Files**: [GameRoot.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/GameRoot.cs#L546-L599), [ArenaView.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/ArenaView.cs), [HudOverlay.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/HudOverlay.cs).
  - **Tasks**: Render directional `RelativisticQuasarLance` beam mesh, `SingularityImplosionPulse` shockwave ring, diegetic `OrbitCount` counter, and run `dotnet build`, `dotnet test`, and `--smoke`.

---

### Phase 2: Anti-Snowball Math, Multi-Plate Hazards & Rift Ascension Gatekeeping
- **Phase 2A — Core Simulation (`Gemini 4 Argon — Medium Effort`)**:
  - **Target Files**:
    - [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L649-L792): Block raw `Consume()` on `Hazard`/`Apex` while `ArmorPlates > 0`; add `StripArmorPlate(int bi, int count)`; cap single-eat gain and route excess into `DigestingMassDecades`.
    - [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs) & [Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L136-L152): Add `double DigestingMassDecades`, `bool CriticalMassReady`, `int RiftChannelTicks`, `bool RiftOpen`; require Apex Gatekeeper kill or `180t` Central Rift channel at `[0, 0]` to set `AscendPending = true`.
    - [SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L222-L350): Implement **Tier-Envelope Leashing** (step only the player's active tier; prevent AI rivals from ascending ahead of the player into uncontested upper tiers; migrate surviving rivals within `[Floor, Floor + 0.4]` on player ascension).
  - **Unit Tests (`Accretion.Tests`)**:
    - `Hazard_CannotBeConsumedWhileArmorPlatesIntact()`
    - `DigestionBuffer_MetersMassGainOverTime_AndSpillsOnRailHit()`
    - `Rival_CannotAscendToTier2Uncontested_MustContestCentralRift()`
- **Phase 2B — Presentation & Verification (`Gemini 4 Hydrogen — Medium Effort` or `Gemini 3.8 Flash`)**:
  - **Target Files**: [MultiMeshBridge.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/MultiMeshBridge.cs), [HudOverlay.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/HudOverlay.cs).
  - **Tasks**: Add Central Singularity Rift vortex visual at `[0, 0]`, armor-plate indicator rings on Hazards/Apexes, HUD Rift Contest warning banner, and run CLI test suite.

---

### Phase 3: Unified 2.5D Biome Topography, Force Zones & PoI World Generation
- **Phase 3A — Core Simulation (`Gemini 4 Argon — Medium Effort`)**:
  - **Target Files**:
    - [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L143-L250): Add pre-allocated `Walls[64]` (`TerrainWallSegment`) and `Zones[32]` (`EnvironmentalZone`) arrays; implement attractor & body wall collisions, `BallisticProjectile` ricochets, **Wall-Splat** bonus damage, `SolarFlareSweep` shadow occlusion, and `HasLineOfSight()`.
    - [TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L1-L260): Replace the 2,500-dot uniform grid with deterministic 5-Tier `BiomeTopology` generators (Voronoi cellular chambers + ion gates in T1, basalt labyrinth + crushing zones in T2, derelict hulls + moonlet wells in T3, planetary shadow cores + CME sweeps in T4, dark-matter filaments in T5) and structured **PoI Spawning** (Nurseries, Guarded Core Vaults, Pinball Canyons, Central Rift).
  - **Unit Tests (`Accretion.Tests`)**:
    - `AllFiveTiers_SpawnDeterministicWallsZonesAndPoIs_ZeroAllocStep()`
    - `BallisticProjectile_RicochetsOffSolidWall_AndShattersDestructibleCrust()`
    - `SolarFlareSweep_BlockedByPlanetaryCoreShadow()`
- **Phase 3B — Presentation & Verification (`Gemini 4 Hydrogen — Medium Effort` or `Gemini 3.8 Flash`)**:
  - **Target Files**: [ArenaView.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/ArenaView.cs#L89-L180), [MultiMeshBridge.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/MultiMeshBridge.cs).
  - **Tasks**: Build 3D extruded wall/canyon meshes (`Y = -4f..+32f`), environmental zone shaders (currents, CME flare wave, stealth fog), tilted 3D orbital ring rendering, and verify cache reset in `Init()`.

---

### Phase 4: Ecological AI Personalities & Build-Defining Mechanical Mutations
- **Phase 4A — Core Simulation (`Gemini 4 Argon — Medium Effort`)**:
  - **Target Files**:
    - [RivalBrain.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/RivalBrain.cs#L40-L199): Implement `ScavengerOrbiter`, `TerritorialAmbusher`, and `ApexBruiser` state machines; enforce `HasLineOfSight()` and `StealthPocket` concealment; add `24`-tick skill aim telegraphing (`TelegraphTicks`) and `90`-tick draft delay.
    - [Defs.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Defs.cs#L40-L146), [Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs), [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs): Add `MutationMechFlags` and implement the 14 mechanical mutation triggers (Binary Satellite Well, Superheated Plasma Torus, White-Hole Afterimage, Photon Ricochet Flail, Gravitational Grapple Tether, Prismatic Quasar Splitter, etc.) while preserving the compound stat pipeline.
  - **Unit Tests (`Accretion.Tests`)**:
    - `RivalBrain_RespectsLineOfSight_AndTelegraphsBeforeRailHurl()`
    - `Mutation_PhotonRicochetFlail_IncreasesDamageOnWallBounce()`
    - `Mutation_BinarySatelliteWell_CapturesAndImplodesSecondaryRing()`
- **Phase 4B — Presentation, Juice & Final Smoke (`Gemini 4 Hydrogen — Medium Effort` or `Gemini 3.8 Flash`)**:
  - **Target Files**: [ArenaView.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/ArenaView.cs), [HudOverlay.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/HudOverlay.cs), [GameRoot.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/src/GameRoot.cs).
  - **Tasks**: Add AI aim telegraph laser visuals, 2-frame kinetic hit-stop on Wall-Splats/Barrier shatters, Binary Satellite & Grapple Tether visuals, Ecosystem Immune Response banner, and full CLI verification (`dotnet build`, `dotnet test`, `--smoke`).
