# Simulation Assumption Verification Findings (`Accretion.Core`)

**Date:** 2026-11-14  
**Scope:** Read-only verification of the four design assumptions in [2026-11-14-tier1-tier2-design-review-v2.md](file:///c:/Users/User/Desktop/Devour_The_Game/docs/superpowers/specs/2026-11-14-tier1-tier2-design-review-v2.md) (§1.1, §2.1, §3.4) against `Game/Accretion.Core`.

---

## Check 1: `PullThreshold` Formula

**VERDICT: Refuted (Partial on Quasar Jet Beam `×6`)**

### Evidence
- **Progress definition** — [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L69):
  ```csharp
  public float Progress => (float)((Log10Mass - ScaleTiers.FloorLog10Mass(TierIndex)) / ScaleTiers.DecadesPerTier);
  ```
- **Authoritative `PullThreshold` formula** — [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L107-L133):
  ```csharp
  float p = Math.Clamp(Progress, 0f, 1f);
  ...
  float baseThreshold = 1.2f + 26f * p * p + Mods.ThresholdAdd;
  s.PullThreshold = baseThreshold * (jetActive ? 6f : 1f);
  ```
- **Client-side prediction mirror (divergent constants, ignores `Mods.ThresholdAdd`)** — [SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L540-L545):
  ```csharp
  float p = Math.Clamp((float)((s.Log10Mass - ScaleTiers.FloorLog10Mass(s.TierIndex)) / ScaleTiers.DecadesPerTier), 0f, 1f);
  ...
  at.PullThreshold = (1.0f + 25f * p * p) * (jet > 0 ? 6f : 1f);
  ```
- **Modifier structure (`ThresholdAdd` is flat-only; no `ThresholdInc` or `ThresholdMult` exists)** — [Defs.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Defs.cs#L19-L21) & [Defs.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Defs.cs#L39-L55):
  ```csharp
  public float DensityAdd, SpinAdd, ShedResistAdd, ThresholdAdd, RailDamageMult, JetDurationMult;
  ...
  DensityAdd += m.DensityAdd; SpinAdd += m.SpinAdd; ShedResistAdd += m.ShedResistAdd; ThresholdAdd += m.ThresholdAdd;
  ```
  Sources of `ThresholdAdd` in [Defs.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Defs.cs#L91-L105):
  - Mutation 9 (`Singular Appetite`): `ThresholdAdd = 1.5f`
  - Core 2 (`Neutron Heart Core`): `ThresholdAdd = 2f`
  - Core 5 (`Hadal Cavitation Core`): `ThresholdAdd = 1.0f`
- **Fresh spawn value** — [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L65) & [CompositeCoord.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Scale/CompositeCoord.cs#L38-L39):
  ```csharp
  Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.1 * ScaleTiers.DecadesPerTier;
  ```
  - At true tier floor (`r = 1.0`, `p = 0.0`, `ThresholdAdd = 0`): `PullThreshold = 1.2` (not `1.46`).
  - At fresh initial spawn (`p = 0.1`, where `r = 10^0.1 ≈ 1.2589`, `ThresholdAdd = 0`): `PullThreshold = 1.2 + 26 × (0.1)² = 1.46`. That is where the `1.46` figure came from!
  - At tier exit (`r = 10.0`, `p = 1.0`, `ThresholdAdd = 0`): `PullThreshold = 1.2 + 26 × 1² = 27.2` base, or `27.2 × 6 = 163.2` with Quasar Jet Beam (`R`), not `14.6` / `88`.
- **Quasar Jet Beam (`R`)**: **Confirmed** — multiplies the entire `baseThreshold` (including `Mods.ThresholdAdd`) by `6f` while `JetTicks > 0` ([Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L132)). Note that Gravitational Surge (`W`) does **not** multiply `PullThreshold` (it only multiplies `PullStrength` by `3×` and `InfluenceRadius` by `1.5×` at [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L117-L118)).

### Impact on `review-v2` §1.2
- `PullThreshold` is **quadratic in logarithmic tier progress `p = log10(r)`**, not linear in local radius `r`, and has **no multiplicative build scaling** (`Increased`/`More` do not apply to `PullThreshold`, only flat `Mods.ThresholdAdd`).
- At Tier 2 entry (`p = 0`, `r = 1.0`), base threshold is **`1.2 + Mods.ThresholdAdd`**.
  - With `0` flat threshold mods: `P₀ = 1.2`.
  - With `Hadal Cavitation Core` (`+1.0`): `P₀ = 2.2`.
  - With `Singular Appetite` (`+1.5`): `P₀ = 2.7`.
  - With `Neutron Heart Core` (`+2.0`): `P₀ = 3.2`.
- Furthermore, because `p = log10(r)`, halfway through the radius band (`r = 3.16`, `p = 0.5`) already gives `1.2 + 26(0.25) = 7.7` base threshold, and `r = 5.0` (`p ≈ 0.7`) gives `1.2 + 26(0.49) = 13.94` base (`83.6` with `R`, effortlessly clearing the Drone's `65`). The column `When it opens up (P ≈ 2·r)` in §1.2 is mathematically inaccurate under the `1.2 + 26·p²` curve.

---

## Check 2: Threshold & State Reset on Ascension

**VERDICT: Confirmed on Rule B (Threshold Rebases); Refuted on Buff/Velocity Clearing (§3.4 is NOT yet implemented)**

### Evidence
- **Threshold rebases via Rule B automatically** — [SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L345-L347), [Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L60-L75), and [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L69):
  - When `s.Log10Mass` crosses `ScaleTiers.FloorLog10Mass(2)` (`-7.0`), `ScaleRebaser.TierForMass(s.Log10Mass) > TierIndex` triggers `AscendPending = true` ([Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L150)).
  - In `Ascend(int id)` ([SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L326-L350)), `na.Join(s, pos)` sets `s.TierIndex = TierIndex` (`2`) and calls `s.ToAttractor(...)` → `s.RecomputeStats()`.
  - Because `Progress` subtracts `ScaleTiers.FloorLog10Mass(TierIndex)` ([Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L69)), `p` drops from `1.0` back to `≈ 0.0` upon entering Tier 2 (`r` resets from `10.0` to `1.0`). Thus `baseThreshold` automatically resets to `1.2f + Mods.ThresholdAdd` (**Rule B**).
- **Position on ascension** — [SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L335-L342) & [CompositeCoord.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Scale/CompositeCoord.cs#L83-L90):
  ```csharp
  Vector2 pos = ScaleRebaser.ProjectPosition(old.World.Attractors[idx].Position, old.TierIndex, newTier);
  if (newTier == ScaleTiers.MaxTier && pos.LengthSquared() < 420f * 420f)
  {
      Vector2 dir = pos.LengthSquared() > 1e-4f
          ? Vector2.Normalize(pos)
          : new Vector2(MathF.Cos(id * 1.570796f), MathF.Sin(id * 1.570796f));
      pos = dir * 420f;
  }
  ```
  - Single-tier ascension (`d = 1`) multiplies `old.Position` by `Pow10[1] = 0.1` (`×0.1` projection).
  - **Only Tier 5 (`ScaleTiers.MaxTier`)** enforces a `420f` minimum spawn ring around the origin. Ascending into **Tier 2** near `(0, 0)` projects the player directly onto `(0, 0)` — right on top of the `AbyssalBehemoth` spawned at `Vector2.Zero` ([TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L390))!
- **Velocity on ascension** — [Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L66-L75):
  ```csharp
  World.Attractors[i] = new Attractor { Id = i, Position = pos, Active = 1 };
  ```
  Because `na.Join` constructs a brand-new `Attractor` struct and `s.ToAttractor` does not write `Velocity`, **velocity is zeroed (`Vector2.Zero`)** on ascension.
- **`InvulnTicks` and `IsolationTicks` on ascension** — [SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L348-L349):
  ```csharp
  s.IsolationTicks = 180;
  na.World.Attractors[newIdx].InvulnTicks = 180;
  ```
  Both are set to `180` ticks (3.0 seconds). (Note: on grace respawn in `Arena.Collapse` at [Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L285-L295), neither `IsolationTicks` nor `InvulnTicks` is set.)
- **Timed buffs & debuffs on ascension**:
  - `SurgeTicks`, `JetTicks`, `AtpSurgeTicks`, `CarapaceTicks`, and `Cooldowns`: **NOT cleared on ascension** (they are only cleared on grace respawn in `Singularity.Collapse` at [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L233-L234), never in `SimHost.Ascend` or `Arena.Join`). If `JetTicks > 0` when ascending, the player enters Tier 2 with `PullThreshold × 6` still running!
  - **Pyrite surge & Paralysis**: **Do not exist anywhere in `Accretion.Core`**. `ApplyCarapaceBuff(int ticks)` exists at [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L52-L56) with zero callers in `Accretion.Core` (consuming `ArmoredIsopod` in [Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L128-L131) only checks `BioVisual.Mitochondrion`).

### Impact on `review-v2` §1.2
- Rule B is already how the code works, so Tier 2 resistance bands **do** operate against a rebased `P₀ = 1.2 + Mods.ThresholdAdd`.
- However, because `JetTicks` is not cleared on ascension, a player who pops Quasar Jet Beam (`R`) to finish Tier 1 enters Tier 2 with `PullThreshold = 6 × (1.2 + ThresholdAdd) ≥ 7.2`, which immediately devours Isopods (`2.5–4.5`), Coral (`2.5–4.0`), and Siphonophores (`8–14` if any Mod is owned) during their first 3 seconds. Clearing `SurgeTicks`, `JetTicks`, `AtpSurgeTicks`, and `CarapaceTicks` in `Ascend()` is mandatory.

---

## Check 3: `InvulnTicks` Overloading & Hazard Immunity

**VERDICT: Confirmed**

### Evidence
Every read and write of `Attractor.InvulnTicks` across `Game/Accretion.Core`:
1. **Declaration** — [Types.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/Types.cs#L46):
   ```csharp
   public int InvulnTicks;
   ```
2. **Per-tick decrement (read & write)** — [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L155):
   ```csharp
   if (at.InvulnTicks > 0) at.InvulnTicks--;
   ```
3. **Coral barrier break check (read)** — [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L194-L206):
   ```csharp
   if (at.PullThreshold >= 2.5f || at.InvulnTicks > 0)
   {
       barrier.Broken = 1;
       ...
       Bodies[bi].Class = BodyClass.Sub;
       Bodies[bi].MassResistance = 0.1f;
   ```
4. **Hazard / Apex `ShedHit` gate (read)** — [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L681):
   ```csharp
   if (dSq <= rr * rr && at.InvulnTicks == 0) ShedHit(a, ref at, bi, ref b);
   ```
5. **Post-`ShedHit` i-frame grant (write)** — [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L767):
   ```csharp
   at.InvulnTicks = ShedInvulnTicks; // ShedInvulnTicks = 60
   ```
6. **Post-ascension grace grant (write)** — [SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L349):
   ```csharp
   na.World.Attractors[newIdx].InvulnTicks = 180;
   ```
7. **Client mirror reset (write)** — [SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L551):
   ```csharp
   at.InvulnTicks = 0;
   ```

### Confirmation of Specific Sub-Questions
- **(a) Does the coral break check treat `InvulnTicks > 0` as "dashing"?**
  - **Confirmed** ([GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L194)). Notably, `CastRail` ([Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L209-L240)) **never sets `InvulnTicks`**, meaning `InvulnTicks > 0` is actually triggered by **ascension grace (180 ticks)** and **taking a `ShedHit` (60 ticks)**, whereas `CastRail` in Tier 2 instead calls `World.TriggerCavitationDash(at.Position, dir, 320f, 60f)` ([Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L236-L239)) which unconditionally shatters every coral barrier within `120f` of the `320f` ray regardless of `InvulnTicks` or `Hadal Cavitation Core`!
- **(b) Does ascension set `InvulnTicks = 180`?**
  - **Confirmed** ([SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L349)).
- **What does `InvulnTicks` block?**
  - **`ShedHit`**: **Blocked** when `at.InvulnTicks != 0` ([GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L681)).
  - **`ParalysisShock`**: **Not implemented in code.** `StingingSiphonophore` is spawned as `BodyClass.Hazard` ([TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L513-L514)) and has no custom branch in `GravityWorld.cs`, so it currently falls through to the generic `BodyClass.Hazard` `ShedHit` check at line 681 (which **is** blocked by `InvulnTicks`).
  - **Behemoth shockwave knockback**: **NOT blocked** by `InvulnTicks` (or `IsolationTicks`). At [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L600-L627), every 180 ticks, all active attractors within `250f` receive `at.Velocity += (diff / dist) * (falloff * 60f)` with no `InvulnTicks` check.
  - **Containment Drone pull & velocity damping**: **NOT blocked** by `InvulnTicks` (or `IsolationTicks`). At [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L629-L645), every tick, all active attractors within `300f` receive pull and `at.Velocity *= MathF.Max(0f, 1f - 0.04f * falloff)` with no `InvulnTicks` check.
  - **Viral Capsid essence drain & slow**: **NOT blocked** by `InvulnTicks` ([GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L671-L675)).

### Impact on `review-v2` §1.2
- Any player who takes a `ShedHit` from a Siphonophore or Behemoth gains `InvulnTicks = 60` (1 second) and — if they touch any coral barrier during that 1s — **instantly converts the entire barrier into `MassResistance = 0.1f` (`BodyClass.Sub`) food** regardless of the proposed `4–8` resistance band.
- Furthermore, `Arena.CastRail` ([Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L236)) triggers `TriggerCavitationDash` unconditionally for **all** players in `s.TierIndex == 2` (even without Hadal Core), converting all coral nodes in a `320f × 120f` corridor to `MassResistance = 0.1f`. Proposed coral resistance bands (`4–8`) in §1.2 are bypassed unless both `at.InvulnTicks > 0` (line 194) and the unconditional `s.TierIndex == 2` check (line 236) are fixed.

---

## Check 4: Tier 2 Entity Values & `WorldExtent`

**VERDICT: Partial (Pyrite, Isopod, Coral, Behemoth, and Drone match `review-v2`; Krill, Siphonophore, Behemoth Tentacles, and `WorldExtent` diverge from `review-v2`)**

### Evidence
From `TierSpawner.GenerateTier2` ([TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L375-L555)) and `GravityWorld.Step` ([GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L571-L595)):

| Entity (`VisualType`) | `MatterClass` | Actual `MassResistance` | Actual `RelativeMass` (`Mass`) | `review-v2` §1.2 "Current" Claim | Source (`file:line`) |
|---|---|---|---|---|---|
| **Schooling Krill** (`SchoolingKrill`) | `SubThreshold` | **`0.05f–0.40f`** (`rng.Range(0.05f, 0.40f)`) | **`0.08f–0.25f`** (`rng.Range(0.08f, 0.25f)`) | Claimed "undefined" | [TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L540-L550) |
| **Vent Pyrite** (`VentPyrite`) | `SubThreshold` | **`0.4f–0.8f`** (`rng.Range(0.4f, 0.8f)`) | **`1.2f–2.0f`** (`rng.Range(1.2f, 2.0f)`) | `0.4–0.8` (Matches) | [TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L466-L476) |
| **Armored Isopod** (`ArmoredIsopod`) | `Tethered` | **`2.5f–4.5f`** (`rng.Range(2.5f, 4.5f)`) | **`2.0f–3.8f`** (`rng.Range(2.0f, 3.8f)`) | `2.5–4.5` (Matches) | [TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L488-L498) |
| **Coral Membrane** (`CoralMembrane`) | `Tethered` (becomes `Sub` on break) | **`2.5f–4.0f`** (`rng.Range(2.5f, 4.0f)`); drops to **`0.1f`** when barrier breaks | **`0.6f`** | `2.5–4.0 (break test fixed at 2.5)` (Matches) | [TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L438-L448), [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L194-L206) |
| **Siphonophore Bell** (`StingingSiphonophore`) | `Hazard` | **`8.0f–14.0f`** (`rng.Range(8.0f, 14.0f)`) | **`4.0f–8.0f`** (`rng.Range(4.0f, 8.0f)`) | Claimed "undefined" | [TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L510-L520) |
| **Siphonophore Stinging Nodes** | *Not spawned* | **Do not exist in code** (only the single `StingingSiphonophore` body is spawned per siphonophore) | **Do not exist in code** | Claimed "undefined" | [TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L501-L521) |
| **Abyssal Behemoth** (`AbyssalBehemoth`) | `Apex` | **`120f`** | **`80f`** | `120` (Matches) | [TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L385-L395) |
| **Behemoth Tentacle Tethers** (`AbyssalBehemoth` visual, `AnchorIndex = 0`) | `Tethered` | **`6.0f`** | **`2.0f`** | Unmentioned in §1.2 | [TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L398-L414) |
| **Containment Drone** (`ContainmentDrone`, morphed from Behemoth at `Strain >= 0.5f`) | `Apex` (inherited from Behemoth) | **`65f`** | **`45f`** | `65` (Matches) | [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L571-L595) |

- **`WorldExtent` global vs. per-tier**:
  - **One global constant (`1200f`) across all tiers** — [ScaleTiers.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Scale/ScaleTiers.cs#L8):
    ```csharp
    public const float WorldExtent = 1200f;
    ```
  - Used identically by `GravityWorld` clamping ([GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L154)), `SpatialHashGrid` ([Types.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/Types.cs#L75)), `Arena.WarpBlink` ([Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L191)), `AbyssalTrenchGenerator.Generate` ([Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L51)), and `TierSpawner.GenerateTier2` ([TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L379)). There is **no** `2000f` extent in `Accretion.Core`.

### Impact on `review-v2` §1.2
- **Krill (`0.05–0.40`) and Siphonophore (`8.0–14.0`) already have defined values** in `TierSpawner.cs`.
  - Raising Krill to `0.2–1.0` is fine (still below `P₀ = 1.2`), though `0.05–0.40` already works on entry.
  - Siphonophore's current `8.0–14.0` is slightly higher than §1.2's proposed `6–12`. Under the actual threshold curve `1.2 + 26·p²`, `8.0–14.0` opens at `p ≈ 0.51–0.70` (`r ≈ 3.2–5.0`), whereas Siphonophore stinging nodes do not exist yet as separate tethered bodies in `TierSpawner.GenerateTier2`.
- **Behemoth Tentacle Tethers (`MassResistance = 6.0f`, `RelativeMass = 2.0f`)** exist in code ([TierSpawner.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/World/TierSpawner.cs#L398-L414)) and should be included in the §1.2 resistance table (they open at `p ≈ 0.43`, `r ≈ 2.7`).

---

## Required Changes to `review-v2`

1. **Replace the inferred `PullThreshold` formula in §1.1 & §1.2:**
   - Replace `threshold ≈ 1.46 × localRadius × buildMultiplier` with the exact formula from [Singularity.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Singularity.cs#L131-L132):
     $$\text{PullThreshold} = \left(1.2 + 26 p^2 + \text{Mods.ThresholdAdd}\right) \times (\text{jetActive} ? 6 : 1)$$
     where $p = \text{clamp}\left(\frac{\log_{10} M - \text{FloorLog10Mass}(\text{ tier })}{8.0},\, 0,\, 1\right) = \log_{10}(r)$.
   - Note that `1.46` is the value at `p = 0.1` (`r ≈ 1.26`, initial Tier 1 spawn), while fresh tier entry (`p = 0`, `r = 1.0`) is **`1.2 + Mods.ThresholdAdd`**, and tier exit (`p = 1.0`, `r = 10.0`) is **`27.2 + Mods.ThresholdAdd`** (`163.2+` with `R`).
   - Note that **no multiplicative build modifiers (`Increased`/`More`) affect `PullThreshold`**—only flat `Mods.ThresholdAdd` (`Singular Appetite +1.5`, `Neutron Heart Core +2.0`, `Hadal Cavitation Core +1.0`) and `QuasarJetBeam` (`×6`).
   - Flag the client-prediction bug in [SimHost.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Sim/SimHost.cs#L545) where `PullThreshold` uses `(1.0f + 25f * p * p)` and omits `Mods.ThresholdAdd`.
2. **Update §1.1 Ascension Carry-Over Status:**
   - Mark **Rule B** as **already implemented** for base threshold (`p` automatically resets to `0` when `TierIndex` increments in `SimHost.Ascend`), while noting that `Mods.ThresholdAdd` is already tier-invariant because the `[1.2, 27.2]` base curve is identical in every tier.
3. **Update §1.2 Table ("Current" Column, `P₀` Baseline, and Progression Mapping):**
   - Change `P₀` baseline from `"≈ 2.0 via buildMult"` to **`P₀ = 1.2` (no threshold mods) or `2.2–3.2` (with Hadal/Singular Appetite/Neutron Heart)**, and recalculate the `"When it opens up"` column using $r = 10^{\sqrt{(R_{\text{mass}} - 1.2 - \text{ThresholdAdd}) / 26}}$.
   - Fill in the actual current values for **Krill** (`0.05–0.40`, mass `0.08–0.25`) and **Siphonophore bell** (`8.0–14.0`, mass `4.0–8.0`), add the **8 Behemoth Tentacles** (`6.0`, mass `2.0`), and note that **Siphonophore stinging nodes** must be newly spawned in `TierSpawner.GenerateTier2`.
   - Note in §1.2 that `GravitationalSurge (W)` does **not** multiply `PullThreshold` by `3×` (it multiplies `PullStrength` by `3×`, which does not bypass `b.MassResistance <= at.PullThreshold`).
4. **Update §1.3 & §2.1 Coral Break & Dash Rules:**
   - Document that `CastRail` ([Arena.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Rpg/Arena.cs#L236-L239)) currently calls `World.TriggerCavitationDash` unconditionally whenever `s.TierIndex == 2`, shattering all coral barriers along the dash without requiring `Hadal Cavitation Core` and without using `InvulnTicks`.
   - Document that `at.InvulnTicks > 0` in [GravityWorld.cs](file:///c:/Users/User/Desktop/Devour_The_Game/Game/Accretion.Core/Physics/GravityWorld.cs#L194) is currently triggered by **post-ascension grace (`180` ticks)** and **post-`ShedHit` i-frames (`60` ticks)**—not by dashing.
5. **Update §2.1 & §3.4 Missing Tier-2 Mechanics & Ascension Cleanup:**
   - Clarify that **Pyrite 5-nugget surge**, **Isopod Carapace trigger on consume**, **Siphonophore Paralysis debuff**, and **Siphonophore stinging node tethers** are **not yet implemented** in `Accretion.Core` (only `Singularity.ApplyCarapaceBuff` exists, uncalled).
   - Specify in §3.4 that `SimHost.Ascend` currently clears **velocity** (via `new Attractor`) and sets `IsolationTicks = 180` and `InvulnTicks = 180`, but **fails to clear** `SurgeTicks`, `JetTicks`, `AtpSurgeTicks`, and `CarapaceTicks`, and **only projects position by `×0.1`** (the `420f` minimum ring only applies to `newTier == ScaleTiers.MaxTier`, meaning Tier 1 → Tier 2 ascension near the center drops the player directly onto the `AbyssalBehemoth` at `(0, 0)`).
   - Note that `ScaleTiers.WorldExtent` is a single global constant (`1200f`), not `2000f` in Tier 2.
