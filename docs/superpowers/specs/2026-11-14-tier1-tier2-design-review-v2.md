# Design Review, Revision 2: Tier 1 → Tier 2 (with your decisions applied)

**Your decisions:** (1) Tier 2's non-boss content must **not** be trivial. (2) `AccretionRailSlingshot` is a **dash**. (3) Every player gets a **set starting location**.

**Extra context read:** the whole vault (Dashboard, Pitch, Design Brief, Technical Architecture, M1 Progress, M1 Remediation, M2 Roadmap, UX & Pacing plan, playtest report, Agent System Context), plus [2026-11-09-tier2-abyssal-biosphere-design.md](file:///C:/Users/User/Desktop/Devour_The_Game/docs/superpowers/specs/2026-11-09-tier2-abyssal-biosphere-design.md) and the design data in [2026-11-09-tier2-abyssal-biosphere.md](file:///C:/Users/User/Desktop/Devour_The_Game/docs/superpowers/plans/2026-11-09-tier2-abyssal-biosphere.md). I did not review any source code.

---

## 0. Corrections to Revision 1

| Rev 1 claim | What the wider docs show | Updated position |
|---|---|---|
| Tier 2 jumps from 4.5 straight to 65/120 with nothing between | The Quasar Jet Beam (R, the HUD's "[6x Eat Boss]") multiplies `PullThreshold` by 6 for 20 s, and it is the intended way to eat bosses (M1 guide, UX plan). The Drone needs a base threshold of about **10.8**, not 65. | The gap is **4.5 → ~11**, not 4.5 → 65. It is still empty because the Siphonophore resistance is undefined, but it is much smaller. |
| Pyrite can't get you past the Isopod gate | That assumed a bare 1.46 threshold with no mutations. Players reach Tier 2 with Tier 1 mutations already applied (Increased/More multipliers). | Pyrite *can* get you there once your build multiplier is about 1.43× or higher. The real problem is that the gate depends on rules nobody wrote down (§1). |
| Coral resistance is undefined | The plan sets coral nodes to **2.5–4.0**. But the break test uses a **fixed constant 2.5**, or "dashing", which is detected as `InvulnTicks > 0`. | New and worse finding: see §2.1 (invulnerability flag used for three things) and §2.2. |
| Whether the slingshot is a dash or a projectile | Confirmed as a dash: HUD tag "[Ram Dash]", E slot, 500-tick cooldown, playtest describes it as "high-speed repositioning". | The Brief's line about "slingshot projectile damage" (Orbital Velocity) is out of date. Reword it as "ram-dash impact damage". |
| World size | The spec says outright that `WorldExtent = 1200f` "stays uniform across **all** tiers" to keep Tier 1's test baselines. | Doc 08 (2000f) is either stale, or Tier 1 changed size after it was tuned. That still needs a ruling. Fixed spawn anchors (§3) make it far less urgent. |

---

## 1. Keeping Tier 2's Non-Boss Content Meaningful: Threshold Rebasing

### 1.1 What the numbers imply (inferred, not checked against code)
The Tier 1 figures fit a model where **threshold ≈ 1.46 × local radius × build multiplier**:
- Fresh singularity (r = 1, no build): 1.46, matching the M3 post-mortem.
- End of tier (r ≈ 10) with R's ×6: 1.46 × 10 × 6 ≈ 88. The Leviathan's resistance is **85**, which fits.

Under that model, how carry-over works decides everything:

| Ascension rule | Effect on Tier 2 | Verdict |
|---|---|---|
| **A. Carry over the absolute threshold** (~14 or more at Tier 1 exit) | Isopods (2.5–4.5), coral (2.5–4.0), pyrite, krill are all **instantly trivial**. The Drone (65) only needs base 10.8 with R. | ❌ The outcome you don't want |
| **B. Rebase the base threshold with radius, keep build multipliers** (recommended) | Entry threshold ≈ 1.46 × build multiplier (about **1.9–2.3** after a typical Tier 1 build). Tier 2's bands become a real ladder. Mutations still matter because they scale every tier. | ✅ Matches the radius [1,10] rebasing and the ×10-per-tier convention |
| **C. Carry over, then scale all Tier 2 values ×10** | Same as B mathematically, with uglier numbers. Flat bonuses (`ThresholdAdd`) drift tier by tier. | ⚠️ Avoid |

**Recommendation: rule B.** Write it into Architecture §3.1 next to the radius rebasing: *"Base `PullThreshold` rebases with local radius. Flat/Increased/More build modifiers persist. Flat threshold bonuses are scaled per tier (Flat × tier scale) or rewritten as Increased."* The Hadal Core's `ThresholdAdd = 1.0` is the first item affected: +1.0 is about 50% at Tier 2 entry but nearly nothing in Tier 4.

### 1.2 Proposed Tier 2 resistance bands (P₀ = expected entry threshold ≈ 2.0)

| Matter | Role | Current | Proposed | × P₀ | When it opens up (P ≈ 2·r) |
|---|---|---|---|---|---|
| Krill | Staple food (more than 1000 bodies) | **undefined** | 0.2–1.0 | 0.1–0.5× | On entry |
| Pyrite | Burst food plus 5-nugget surge | 0.4–0.8 | keep | 0.2–0.4× | On entry |
| **Isopods** | Carapace buff | 2.5–4.5 | **1.6–3.6** | 0.8–1.8× | About a third on entry, the rest after pyrite or r≈2 |
| Coral nodes | Zone gating, 2–3 open fissures | 2.5–4.0 (break test fixed at 2.5) | **4–8, tested per node** | 2–4× | Middle of the tier (r≈2–4) |
| Siphonophore bell | Middle hazard; big essence reward like the Lysosome | **undefined** | **6–12** | 3–6× | r≈3–6, or earlier with Surge (3×) |
| Siphonophore stinging nodes | The paralysis source | **undefined** | 3–6 (half the bell) | 1.5–3× | Can be cut by a dash (§2) |
| Drone | Boss phase 2 | 65 | keep | via R: 10.8 base | r≈5–6 with R |
| Behemoth | Boss phase 1 | 120 | keep (defeated through strain) | — | — |

This rebuilds Tier 1's post-retune ladder (food, then buff matter, then structure, then middle hazard, then boss with R), shifted about **1.3× harder**, so Tier 2 escalates without walling the player off.

> [!IMPORTANT]
> Every number above depends on the inferred threshold formula and a typical Tier 2 entry build multiplier. Before anyone tunes data, a short code-level check should confirm (a) how `PullThreshold` is derived and (b) what happens to it in `Ascend`. That check is outside this review's no-code scope.

### 1.3 Other ways Tier 2 could become trivial
- **Coral is shattered by any dash or any threshold ≥ 2.5** (plan's fixed constant). With a 500-tick cooldown (8.3 s), the "guided through 2–3 fissures" layout falls apart within seconds. **Fix:** a dash hit *weakens* coral the way Tier 1 lipid walls cascade (resistance × 0.55 plus strain on neighbouring nodes) rather than shattering it outright. Instant shattering stays exclusive to the Hadal Core, which gives the relic its identity back.
- **Warp Blink (Q, a teleport) passes straight through coral and Siphonophore fields.** Decide whether blink paths are blocked by unbroken coral. A sweep along the blink line is one cheap deterministic check. If they aren't, coral gating is only cosmetic.
- **A carried-over ATP Surge** (+25% pull, 240 ticks) from eating a Mitochondrion just before ascending would hand out Isopods for free. Clear tier-local buffs on ascension (§3.4).

---

## 2. AccretionRailSlingshot as a Dash: Rules and Revised Edge Cases

### 2.1 Root problem: `InvulnTicks` means three different things
From the docs:
- **Dashing** is detected as `InvulnTicks > 0` (Tier 2 plan, coral break rule).
- **Post-ascension grace** sets `InvulnTicks = 180` (M1 Remediation Fix #6).
- `InvulnTicks` is also the general damage-immunity window.

**Results:**
1. Every freshly ascended singularity **shatters any coral it touches** for 3 s, because the game reads it as dashing.
2. If `InvulnTicks` also blocks hazards, **a dash makes you immune to paralysis**, which trivialises Siphonophores and goes against decision 1.

**Proposed rules: split them into three timers**

| Timer | Set by | Means |
|---|---|---|
| `DashTicks` | Ram Dash only | You are in a dash: can hit and weaken coral, can cut stinging nodes, resist knockback |
| `InvulnTicks` | Explicit i-frame sources | Immune to mass shedding (`ShedHit`). **Status effects still apply** |
| `IsolationTicks` | Ascension or respawn | Immune to PvP duels plus hazard/environment grace (§3.3) |

### 2.2 Revised edge cases (dash confirmed)

| # | Edge case | Proposed ruling |
|---|---|---|
| D1 | Dashing into Siphonophore stinging nodes | If dash impact ≥ node resistance, **cut the node** (it becomes eatable Sub matter, no paralysis). Otherwise paralysis applies **and ends the dash**. Skill wins over a free pass. |
| D2 | Several stinging nodes in one pass | Paralysis **refreshes, it doesn't stack**. Cap total drift reduction at −0.40 so the increased-modifier sum can't go below −1. |
| D3 | Paralysis loops | After paralysis wears off, give **60 ticks of paralysis immunity**. |
| D4 | Dashing while paralysed | Dash speed scales with Drift Thrust (Brief), so paralysis cuts dash speed by 40%. That's an intended counterplay cost. Don't block the skill. |
| D5 | A fast dash skips past stinging nodes between ticks | Use the same **swept-capsule test** the Hadal shockwave uses for every dash collision (coral, nodes, Behemoth). |
| D6 | Ram Dash into the Behemoth or its tentacles | Adds strain, matching how rail-slingshot hits add strain to the Leviathan in doc 08. Contact with the body counts as a knockback hit unless `InvulnTicks` is up. |
| D7 | Shockwave, plume and dash on the same tick | Every source **adds** its impulse into one velocity accumulator, applied in one integration step in a fixed documented order. The dash never *overwrites* velocity. Apply one velocity cap after summing. |
| D8 | Plume plus dash overshoot | Plumes "boost/slingshot" singularities; stacked on a dash they can launch you through coral gaps or into walls. The single velocity cap from D7 deals with this. |
| D9 | Hadal Core wake pulls Siphonophore nodes into you | The wake pulls only `Sub` matter or matter at or below your threshold. Hazards are never pulled. |
| D10 | Hadal Core vs coral, now that a plain dash only weakens it (§1.3) | Core = instant 60-unit shatter. Generalise it to "shatters any tethered structure" so it still matters for Tier 3's containment pylons. |
| D11 | Drone damping tethers vs dash | Damping applies to drift velocity but **not during `DashTicks`**. The dash is your escape, and the Drone is about forcing you to spend it well. |
| D12 | Ascending mid-dash | Clear `DashTicks` and velocity on ascension (§3.4). |

---

## 3. Fixed Starting Locations: Per-Slot Spawn Anchors

**How I read your decision:** every tier has a fixed spawn point for each player slot (0–3). Tier 1 run start, every ascension, and every grace respawn send player *i* to **Tier N anchor *i***, instead of the current "position × 0.1" projection. If you meant one shared point for everyone, see 3.5. I don't recommend it.

### 3.1 Design
- **Data:** each generator (Tier 1 Voronoi tissue map, `AbyssalTrenchMap`, and the future Tier 3–5 maps) outputs 4 spawn anchors, derived from the world seed. Every peer computes the same points.
- **Tier 1:** the anchors are the centres of the 4 Nursery chambers, which already exist as "peripheral safe chambers for player/rival spawns".
- **Tier 2:** add a **Pelagic Nursery** variant of UpperPelagic. Put four anchors at 4-fold rotational symmetry on a ring at about 0.8 × extent, with clearance from vents, coral and Siphonophores.
- **Fairness (competitive):** the trench spline is asymmetric, so the spawner places a deterministic **starter krill school plus pyrite cluster near each anchor**, with equal mass per anchor. It also guarantees roughly equal path distance to the HadalAbyss (± a tolerance enforced at generation time).
- **This replaces** the Tier 5-only 420-unit spawn ring in the UX plan. Every tier now uses the same rule.

### 3.2 What it fixes
- ✅ Nobody lands in the Behemoth lair (HadalAbyss covers radius 350, and the old projection put *every* arrival inside it).
- ✅ The difficulty order is right: easy perimeter first, boss lair last.
- ✅ No more chaining straight from the Leviathan fight into the Behemoth fight.
- ✅ Tier 5 Great Attractor sniping from the landing spot is gone by construction.
- ✅ The 1200-vs-2000 extent conflict no longer affects where you land.

### 3.3 New risks it brings, with mitigations
| Risk | Mitigation |
|---|---|
| **Spawn camping.** In multiplayer anchors are known, so an earlier ascender can wait at a rival's anchor | Give each anchor a **sanctuary radius** (about 80 units). No PvP consumption inside it during `IsolationTicks`, and extend isolation until the player leaves the sanctuary or 10 s pass. Anchors are slot-owned, so a camper is always at someone else's anchor. |
| Hazards drift onto an anchor (Siphonophores float, the Maw pulls) | Anchors are cleared at generation. During isolation, give the sanctuary a gentle push that moves hazards away (deterministic). |
| Shockwave or plume on arrival | Isolation also covers environmental knockback and status effects (see the `IsolationTicks` row in §2.1). |
| More than 4 singularities (the attractor limit is 8) | Use 8 anchors (4 primary, 4 offset), or cap human plus AI rival slots at 4 as the Brief already specifies. |
| **Visual continuity.** The receding Tier N layer no longer sits under the player | During the ascension camera move, pan from the projected point to the anchor, or re-centre the receding layer on the anchor. Presentation only, no sim impact. |
| Cross-tier HUD arrows use `ProjectPosition` | Still fine for direction. Label arrows by tier only, not as a literal position. |

### 3.4 What gets cleared on ascension or respawn (needed for determinism and fairness)
Velocity → 0. `DashTicks` → 0. Tier-local buffs and debuffs (ATP Surge, Carapace, Pyrite surge and its nugget counter, Paralysis, Viral tethers) → cleared. Build modifiers, Exotic Cores, level and drafts → kept. Then set `IsolationTicks`.

### 3.5 Option I rejected: one shared start point for all players
Everyone stacks on one spot, PvP starts the moment a second player ascends, and AI rivals reach it first. That only makes sense for a single-player-only mode.

---

## 4. Still Open from Revision 1 (unchanged)
- **Boss parity:** Leviathan Phase 1 has no active threat. Behemoth Phase 2 needs to escalate (forced contact by the damping tethers). Use tentacle destruction as the Behemoth's primary transition. The Tier 1 Exotic Core and Codex entry are undefined.
- **Determinism:**
  - Move boss phase changes out of `ResolveHorizons` into an end-of-tick event step.
  - Reserve body slots for the Drone and the debris.
  - Sum strain sequentially in a fixed order.
  - Anchor the shockwave beat to the boss's spawn tick.
  - Bind the boss model to a stable entity ID, not `Bodies[0]`.
- **Mass balance:** the Behemoth goes from 80 to Drone 45; the debris mass (35) is unspecified. The Maw pulls but must never consume.
- **Verification:** the spec's smoke gate requires "advancing through Tier 1 into Tier 2", but the recorded output is `tier=1`. The Tier 2 gate has not been shown to pass.
- **UX plan Phase 4A status is unclear:** the M2.6 summary lists only the match-summary and rival-banner items. Confirm whether the spawn ring and Consume tier taper were ever implemented. §3 replaces the spawn ring either way.

## 5. Docs to Update Once You Approve
1. **[03_Technical_Architecture.md](file:///C:/Users/User/Desktop/Devour_The_Game/vault/03_Technical_Architecture.md) §3.1:** replace "position mapped ×0.1" with per-slot spawn anchors. Add the threshold rebasing rule B. Settle `WorldExtent`.
2. **[02_Game_Design_Brief.md](file:///C:/Users/User/Desktop/Devour_The_Game/vault/02_Game_Design_Brief.md):** Orbital Velocity governs "ram-dash impact" instead of projectile damage. Isolation Window covers environmental hazards too and adds spawn sanctuaries.
3. **[09_Milestone_4_Tier2_Abyssal_Biosphere_Plan.md](file:///C:/Users/User/Desktop/Devour_The_Game/vault/09_Milestone_4_Tier2_Abyssal_Biosphere_Plan.md):** the §1.2 bands, Pelagic Nursery anchors, the dash rules (§2.1), the coral weakening rule, and paralysis refresh, cap and immunity.
4. **[08_Milestone_3_Tier1_Cellular_Matrix_Plan.md](file:///C:/Users/User/Desktop/Devour_The_Game/vault/08_Milestone_3_Tier1_Cellular_Matrix_Plan.md):** Nursery centres become spawn anchors 0–3, and fix the extent value.
