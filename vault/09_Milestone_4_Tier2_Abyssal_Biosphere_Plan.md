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
        MMB["MultiMeshBridge.cs\n(3D SphereMesh, Contact Shadows & Tier 2 Tint)"]
        O3D["organelle_3d.gdshader\n(3D Lighting, SSS, Specular & Wobble)"]
        DGS["depth_grid.gdshader\n(Aqueous Parallax Hex Matrix & Caustics)"]
        TER["TerrainMeshBuilder.cs + terrain_arpg.gdshader\n(Opaque Barriers, Caustics & Per-Chasm Mist)"]
        SUB["ArenaView + submerged_camera + foreground_bokeh\n(CanvasLayer Lens, God-Rays & Micro-Bubbles)"]
        HUD["HudOverlay (MiniMap + Tier 2 ng Units)\n(Bathymetric Sonar, ng Popups)"]
        MESH["AbyssalLandmarks.cs\n(Chimney Spires, Shelf Cliffs, Behemoth Model)"]
    end

    ATG --> TS
    TS --> GW
    GW --> AR
    GW --> TESTS
    GW --> MMB
    MMB --> O3D
    ATG --> HUD
    AR --> HUD
    DGS --> Presentation
    TER --> Presentation
    SUB --> Presentation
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

## Phase 3: Godot 4 Presentation, 3D Volumetric Shaders, Submerged Terrain & Tier 2 `ng` HUD (`Game/src` & `Game/shaders`)

### 3.1 Active Presentation Files (3D Volumetric Overhaul)
- **[NEW]** `Game/shaders/organelle_3d.gdshader`
- **[NEW]** `Game/shaders/accretion_disk_3d.gdshader`
- **[NEW]** `Game/shaders/submerged_camera.gdshader`
- **[NEW]** `Game/shaders/foreground_bokeh_debris.gdshader`
- **[ACTIVE]** `Game/shaders/depth_grid.gdshader`, `Game/shaders/terrain_arpg.gdshader`, `Game/shaders/gravitational_lensing.gdshader`
- **[SUPERSEDED]** `Game/shaders/abyssal_depth.gdshader`, `Game/shaders/abyssal_matter.gdshader` (unreferenced by C#; replaced on Tiers 1–2 by the unified 3D aqueous pipeline below)
- **[ACTIVE]** `Game/src/AbyssalLandmarks.cs` (Procedural 3D CSG/Mesh chimneys, shelf cliffs, Behemoth/Drone model)
- **[MODIFY]** `Game/src/MultiMeshBridge.cs`, `Game/src/ArenaView.cs`, `Game/src/TerrainMeshBuilder.cs`, `Game/src/SingularityVisual.cs`, `Game/src/HudOverlay.cs`

### 3.2 Unified 3D Volumetric, Submerged Terrain & HUD Visual Pipeline
1. **`organelle_3d.gdshader` & `MultiMeshBridge.cs` (3D SphereMesh Fauna & Contact Shadows)**:
   - On Tier 2 (`world.TierIndex <= 2`), `MultiMeshBridge` renders schooling krill, vent pyrite, coral barrier nodes, armored isopods, and stinging siphonophores onto 3D `SphereMesh` (`24x16`) instances (`RenderPriority = -1`, `wobble_amp = 0.03f`, `sss_strength = 0.45f`) paired with a `QuadMesh` contact-shadow pass (`RenderPriority = -2`).
2. **`depth_grid.gdshader`, `submerged_camera.gdshader` & `foreground_bokeh_debris.gdshader` (Aqueous Seafloor & Submerged Camera)**:
   - `ArenaView` sets `aqueous_factor = 1.0f` for Tier 2, disables exponential distance fog (`_env.FogEnabled = false`), enables bright aqueous ambient + `SunKeyLight`, renders the 3-layer parallax sunken hexagonal matrix + Voronoi caustics via `depth_grid.gdshader` (`RenderPriority = -2`), layers `96` camera-space bokeh particulates & rising micro-bubbles (`foreground_bokeh_debris.gdshader`, `RenderPriority = 3`), and applies fluid `SCREEN_UV` distortion, diagonal volumetric god-rays, and an abyssal teal vignette over the composited 3D viewport via `SubmergedLensLayer` (`CanvasLayer`, `Layer = -1`).
3. **`TerrainMeshBuilder.cs` & `terrain_arpg.gdshader` (Submerged 3D Terrain & Chasms)**:
   - Corrected outward-facing triangle winding across floor, ramp, bridge, ridge, and extruded barrier quads (`EmitQuad` / `EmitTri`) with opaque barrier walls (`RenderPriority = -1`, `ALPHA` removed from `terrain_arpg.gdshader`).
   - Flat `LowerBasin` terrain floor quads without `Ramp`/`Bridge` flags are skipped so `depth_grid.gdshader` renders visible beneath open abyssal water; `ChasmMist` planes are emitted per `ElevationBand.Chasm` plateau rather than as a single arena-wide sheet.
   - `terrain_arpg.gdshader` projects dual-layer animated Voronoi caustics and directional wet specular sheen scaled by `aq_factor` across plateau tops and vertical cliff/coral barrier faces.
4. **`AbyssalLandmarks.cs` (3D Mesh Landmarks)**:
   - Instantiates procedural 3D chimney spires at `HydrothermalVent` coordinates with rising particle bubbles.
   - Generates stylized 3D low-poly rock shelf cliff meshes bounding the trench edges.
   - Instantiates the 3D Behemoth / Containment Drone model at `Bodies[0].Position`.
5. **Tier 2 `ng` HUD & Floating Combat Text (`Game/src/HudOverlay.cs`)**:
   - Unified Tier 2 mass readout, next-tier target (`Tier2MaxMassNg = 100.0f`), and floating absorbed-mass popups (`FormatScientificKg`, `FormatNextTierMass`, `FormatAbsorbedMassPopup`) to display nanograms (`ng`) for Tier 2 (alongside `pg` in Tier 1 and scientific `kg` in Tiers 3–5), eliminating the legacy `"Tons"` popup fallback.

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

- [x] `dotnet build Game/Accretion.sln --nologo -v q` (`0 Warning(s), 0 Error(s)`)
- [x] `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj` (100% Passing: `106/106` Debug & `106/106` Release, `0 Skipped`)
- [x] `C:\Godot\godot_console.exe --path Game --headless -- --smoke` (`SMOKE OK ticks=600 tier=1 mass=-13.428 level=1 consumed=280` — Godot 4.7.2.stable.mono)
- [x] **2026-11-14 3D Volumetric, Submerged Camera & Tier 2 `ng` HUD Overhaul — Verified (2026-11-18):** Executed `run-verification-gate.ps1` (`0` warnings/errors, `106/106` Debug & Release, `SMOKE OK`) and `C:\Godot\godot_console.exe --path Game -- --capture-docs` (5/5 `1920x1080` onboarding PNGs in `vault/Onboarding/assets/screenshots/` inspected with zero shader/runtime errors in `errors.log`, `RenderPriority` ordering confirmed `-2 -> -1 -> 1 -> 2 -> 3`, and Tier 2 `ng` HUD/popups verified in `step-04-tier-ascension-parallax.png`).

---

## Design Revision (2026-11-14)

> **Specification Source:** [2026-11-14-tier1-tier2-design-review-v2.md](file:///c:/Users/User/Desktop/Devour_The_Game/docs/superpowers/specs/2026-11-14-tier1-tier2-design-review-v2.md)  
> **Verification Basis:** [2026-11-14-sim-assumption-findings.md](file:///c:/Users/User/Desktop/Devour_The_Game/docs/superpowers/specs/2026-11-14-sim-assumption-findings.md)  
> **Status:** Design Approved; Documentation Updated; Implementation Pending (`M4.9`)

This revision incorporates the four foundational design decisions approved on 2026-11-14 to ensure Tier 2 non-boss content remains meaningful, establish robust dash and status-effect mechanics, and standardize fixed spawn anchors across all tiers.

---

### 1. Ascension Threshold Rebasing (Rule B) & Tier 2 Resistance Bands

#### 1.1 Progression Formula & Findings Baseline
Verification against `Game/Accretion.Core` confirmed that `PullThreshold` is **quadratic in logarithmic tier progress** $p = \log_{10}(r)$ (rather than linear in local radius $r$) and has **no multiplicative `Increased`/`More` build scaling** in code:
$$\text{PullThreshold} = \left(1.2 + 26 p^2 + \text{Mods.ThresholdAdd}\right) \times (\text{jetActive} ? 6 : 1)$$
where $p = \text{clamp}\left(\frac{\log_{10} M - \text{FloorLog10Mass}(\text{TierIndex})}{8.0},\, 0,\, 1\right) = \log_{10}(r) \in [0, 1]$.

- **Fresh Tier 2 Entry ($p = 0.0, r = 1.0$):** Baseline threshold is $P_0 = 1.2$ (or $2.2$ with Hadal Cavitation Core `ThresholdAdd = 1.0f`).
- **Mid-Tier ($p = 0.5, r \approx 3.16$):** Base threshold reaches $1.2 + 26(0.25) = 7.7$.
- **Tier 2 Exit ($p = 1.0, r = 10.0$):** Base threshold reaches $27.2$ ($163.2$ during Quasar Jet Beam `R`, which multiplies by $6\times$).
- **Rule B Adoption:** Base `PullThreshold` automatically rebases with local radius ($p$ resets to $0.0$ when `TierIndex` increments). Build modifiers persist. Flat bonuses (e.g. `ThresholdAdd = 1.0f`) are scaled per tier or rewritten as `Increased` modifiers to prevent early-tier trivialization.

#### 1.2 Tier 2 Matter Resistance Bands (Adjusted per Sim Findings)

| Matter Entity (`VisualType`) | Role | Actual Code Value | Review-v2 Proposal | Status / Finding | Progression Mapping ($r = 10^{\sqrt{\frac{R_{\text{mass}} - 1.2 - \text{ThresholdAdd}}{26}}}$) |
|---|---|---|---|---|---|
| **Schooling Krill** (`10`) | Staple food swarm | `0.05–0.40` (`rng.Range(0.05f, 0.40f)`) | `0.2–1.0` | Approved (`0.05–0.40` or `0.2–1.0`) | Opens on entry ($< P_0 = 1.2$) |
| **Vent Pyrite** (`20`) | Burst food + 5-nugget surge | `0.4–0.8` (`rng.Range(0.4f, 0.8f)`) | Keep (`0.4–0.8`) | Approved | Opens on entry ($< P_0 = 1.2$) |
| **Armored Isopod** (`70`) | Carapace armor buff | `2.5–4.5` (`rng.Range(2.5f, 4.5f)`) | `1.6–3.6` | ⚠️ Needs re-tune | Under actual base $P_0 = 1.2$, $0\%$ open on bare entry. With Hadal Core ($P_0 = 2.2$), lower band opens. Under $1.2 + 26p^2$, current `2.5–4.5` opens at $r \approx 1.67–2.27$; proposed `1.6–3.6` opens at $r \approx 1.33–2.01$. |
| **Coral Barrier Nodes** (`55`) | Zone gating; fissure traversal | `2.5–4.0` (break test fixed at `2.5f` or `InvulnTicks > 0`) | `4–8`, tested per node | ⚠️ Needs re-tune | Requires per-node testing and elimination of the `InvulnTicks > 0` instant-break bypass. Under actual curve, $4–8$ opens at $r \approx 2.13–3.25$ ($p \approx 0.33–0.51$). |
| **Behemoth Tentacles** (`203` tethers) | Boss phase 1 tethers | `6.0f` (`Mass = 2.0f`) | Omitted in review-v2 | Approved (in code) | Opens at $p \approx 0.43, r \approx 2.69$ |
| **Siphonophore Bell** (`130`) | Middle hazard & essence reward | `8.0–14.0` (`rng.Range(8.0f, 14.0f)`) | `6–12` | ⚠️ Needs re-tune | Already implemented at `8.0–14.0` in code. Opens at $p \approx 0.51–0.70$ ($r \approx 3.25–5.04$). Gravitational Surge ($W$) does NOT multiply threshold by $3\times$. |
| **Siphonophore Stinging Nodes** | Paralysis nematocyst hazard | Not spawned in code | `3–6` (half bell) | ⚠️ Needs re-tune | Must be newly spawned as tethered child bodies in `TierSpawner.GenerateTier2`. Cut by Ram Dash. |
| **Containment Drone** (`204`) | Boss phase 2 | `65f` | Keep (`65f`) | Approved | Requires Quasar Jet Beam (`R`, $\times 6$): opens when base threshold $\ge 10.83$ ($p \ge 0.608, r \ge 4.06$). |
| **Abyssal Behemoth** (`203`) | Boss phase 1 apex | `120f` | Keep (`120f`) | Approved | Defeated via strain accumulation ($b.\text{Strain} \ge 0.5\text{f}$), not direct threshold pull. |

---

### 2. Fixed Spawn Anchors & Pelagic Nursery

To prevent players from spawning inside the hazardous central Hadal Trench or directly atop the `AbyssalBehemoth` at `(0, 0)` (which occurred under the legacy single-tier `LocalPos * 0.1f` projection), spawn points are unified across all tiers:

- **Per-Slot Deterministic Anchors:** Each tier generator outputs 4 fixed spawn anchors for player slots `0–3`, deterministically computed from the world seed.
- **Pelagic Nursery Ring (Tier 2):** Four anchors placed with 4-fold rotational symmetry on an outer perimeter ring at $\sim 0.8 \times \text{extent}$ ($960\text{f}$ radius for `WorldExtent = 1200f`), safely cleared of hydrothermal vents, coral barriers, and siphonophores.
- **Fairness & Resource Balancing:** Each anchor is seeded with an identical starter resource cluster (equal mass: 1 starter krill school + 1 pyrite cluster) and guaranteed roughly equal navigable path distance to the central Hadal Abyss.
- **Spawn Sanctuary (~80f Radius):** Surrounding each anchor is an $\sim 80\text{f}$ sanctuary zone. While inside, PvP consumption is disabled during `IsolationTicks`. Isolation is extended until the player moves outside the sanctuary radius or 10 seconds elapse. A gentle deterministic radial outward impulse prevents floating hazards from drifting into the sanctuary.
- **Ascension & Respawn Reset:**
  - `Velocity` $\rightarrow 0$
  - `DashTicks` $\rightarrow 0$
  - Tier-local buffs and debuffs cleared: ATP Surge (`AtpSurgeTicks`), Chitin Carapace (`CarapaceTicks`), Pyrite Surge and nugget counter, Paralysis debuff, and Viral Capsid tethers.
  - Persistent state preserved: Player build modifiers (`Mods`), Exotic Cores, player level, and mutation drafts.

---

### 3. Ram Dash & Three-Timer Split

`AccretionRailSlingshot` is confirmed as a **tactical repositioning dash ("Ram Dash")**. To resolve the architectural defect where `InvulnTicks` was overloaded to represent dashing, mass-shedding damage immunity, and post-ascension grace simultaneously, the simulation state is split into three distinct timers:

| Timer | Set By | Gameplay Meaning & Authority |
|---|---|---|
| **`DashTicks`** | Ram Dash (`AccretionRailSlingshot`) | Player is actively dashing. Enables coral node weakening, cutting Siphonophore stinging nodes, and knockback resistance. Does NOT grant damage immunity against hazards. |
| **`InvulnTicks`** | Explicit i-frame sources (post-`ShedHit` recovery = 60 ticks) | Immunity against mass-shedding damage (`ShedHit`). **Status effects (paralysis, slows) still apply.** Does NOT trigger coral breaking. |
| **`IsolationTicks`** | Ascension or Emergency Grace Respawn (180 ticks = 3.0 s) | Complete immunity against PvP duels and environmental hazards (shockwaves, convective plumes, hazard status effects). Extended inside the 80f Spawn Sanctuary. |

---

### 4. Coral Weakening & Break Mechanics

- **Plain Ram Dash Weakening:** Hitting a coral barrier node during `DashTicks` does NOT instantly shatter the barrier. Instead, it weakens the struck node (`MassResistance *= 0.55f`) and cascades strain to adjacent nodes (`Strain += 0.65f * MassResistance`), mirroring the Tier 1 lipid rupture mechanic.
- **Hadal Cavitation Core Exclusivity:** Instant $60\text{f}$ radial corridor shattering is exclusive to the **Hadal Cavitation Core** (`TriggerCavitationDash`), restoring the relic's distinct tactical identity.
- **Removal of Legacy Bypass:** The legacy check `at.PullThreshold >= 2.5f || at.InvulnTicks > 0` in `GravityWorld.cs` is replaced with per-node resistance validation and explicit `DashTicks` handling.

---

### 5. Stinging Siphonophore & Paralysis Mechanics

- **Paralysis Shock:** Grazing trailing stinging nematocyst nodes without meeting `PullThreshold` inflicts `ParalysisShock` (`DriftInc - 0.40f` and velocity damping).
- **Refresh, Never Stack:** Multiple stinging node contacts refresh the duration; they **never stack**. Total drift reduction is strictly capped at $-0.40$ so that the increased modifier sum cannot drop below $-1.0$.
- **Post-Paralysis Immunity:** Upon expiration, the singularity receives **60 ticks (1.0 s) of paralysis immunity** to eliminate inescapable lock loops.
- **Counterplay:** Ram Dash speed scales with Drift Thrust, so dashing while paralyzed suffers a 40% speed reduction. Hitting a stinging node during `DashTicks` cuts the node into consumable Sub matter if dash impact $\ge$ node resistance.

---

### 6. Ram Dash Edge-Case Rulings (D1–D12)

The following 12 authoritative rulings govern all physics and combat interactions for the Ram Dash:

| # | Edge Case | Authoritative Ruling |
|---|---|---|
| **D1** | Dashing into Siphonophore stinging nodes | If dash impact $\ge$ node resistance, **cut the node** (converts to edible `Sub` matter, no paralysis). If impact < node resistance, paralysis applies and **ends the dash immediately**. |
| **D2** | Multiple stinging nodes in one pass | Paralysis **refreshes duration; it does not stack**. Drift reduction is hard-capped at $-0.40$ (`DriftInc - 0.40f`). |
| **D3** | Paralysis lock loops | Singularity receives **60 ticks of paralysis immunity** immediately after paralysis wears off. |
| **D4** | Dashing while paralyzed | Permitted. Dash speed scales with Drift Thrust, so paralysis reduces dash speed by 40% (intended counterplay cost). |
| **D5** | High-speed dash tunnelling between ticks | All dash collision checks (coral, stinging nodes, Behemoth) use a deterministic **swept-capsule test** identical to the Hadal shockwave check. |
| **D6** | Ram Dash into Behemoth or tentacles | Adds structural strain (`Strain`), mirroring Leviathan rail interactions. Body contact inflicts knockback unless `InvulnTicks > 0`. |
| **D7** | Concurrent shockwave, vent plume, and dash on same tick | All impulse sources **add** into a single velocity accumulator integrated in a deterministic order. Ram Dash never overwrites existing velocity. A single global velocity cap is applied after summing. |
| **D8** | Vent plume + Ram Dash overshoot | High-velocity stacking from plume ejection + dash is contained by the post-sum velocity cap (D7), preventing out-of-bounds tunnelling. |
| **D9** | Hadal Core suction wake vs. hazards | Cavitation wake pulls only `BodyClass.Sub` matter or entities at or below player `PullThreshold`. Hazardous entities and stinging nodes are never pulled into the player. |
| **D10** | Hadal Core vs. tethered structures | Equipping Hadal Cavitation Core enables instant 60-unit shattering of coral barriers; generalized across future tiers to shatter all tethered barrier structures (e.g. Tier 3 containment pylons). |
| **D11** | Containment Drone damping tethers vs. dash | Drone velocity damping applies to passive drift velocity but is **disabled during `DashTicks`**. Ram Dash is the authoritative tactical escape skill. |
| **D12** | Ascending mid-dash | Crossing the ascension threshold immediately clears `DashTicks` and zeroes velocity (`Vector2.Zero`). |
