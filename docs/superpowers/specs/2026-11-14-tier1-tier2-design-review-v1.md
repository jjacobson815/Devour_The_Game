# Design Review: Tier 1 (Cellular Matrix) → Tier 2 (Abyssal Biosphere)

**Scope:** Only the design and architecture docs. No source code was opened.
**Inputs:** [08_Milestone_3_Tier1_Cellular_Matrix_Plan.md](file:///C:/Users/User/Desktop/Devour_The_Game/vault/08_Milestone_3_Tier1_Cellular_Matrix_Plan.md), [09_Milestone_4_Tier2_Abyssal_Biosphere_Plan.md](file:///C:/Users/User/Desktop/Devour_The_Game/vault/09_Milestone_4_Tier2_Abyssal_Biosphere_Plan.md). For background I also used the rebasing rules in [03_Technical_Architecture.md §3.1](file:///C:/Users/User/Desktop/Devour_The_Game/vault/03_Technical_Architecture.md), the skill loadout in [02_Game_Design_Brief.md](file:///C:/Users/User/Desktop/Devour_The_Game/vault/02_Game_Design_Brief.md), and the Tier 5 spawn finding in [2026_11_09_ux_clarity_and_pacing_plan.md](file:///C:/Users/User/Desktop/Devour_The_Game/vault/2026_11_09_ux_clarity_and_pacing_plan.md).

---

## TL;DR: The Five Biggest Problems

| # | Severity | Finding |
|---|---|---|
| 1 | 🔴 Critical | **You arrive in Tier 2 inside the boss lair.** Ascension multiplies position by 0.1, so a Tier 1 position of at most 2000 (about 2828 in a corner) lands within about 283 units of the Tier 2 origin. The Behemoth sits at (0,0) with a 250-unit shockwave and a Cavitation Maw. The easy UpperPelagic zone is on the perimeter, about 900+ units away. The difficulty order is backwards. |
| 2 | 🔴 Critical | **The Tier 1 threshold dead zone comes back in Tier 2.** Isopods have `MassResistance` 2.5–4.5. The M3 post-mortem measured the starting `PullThreshold` at 1.46. Isopods are **harder** than the pre-fix Mitochondria (1.6–3.2) that caused the 35–45% dead zone in Tier 1. |
| 3 | 🟠 High | **The docs never say whether `PullThreshold` carries over or resets on ascension.** If it resets, Isopods block progression. If it carries over (≥ 85 to eat the Leviathan), every non-boss thing in Tier 2 is trivial. Either way the curve breaks. |
| 4 | 🟠 High | **The `AccretionRailSlingshot` skill means two different things.** The Design Brief and doc 08 treat it as an offensive projectile (E key, "rail-slingshot hits"). Doc 09 treats it as a dash. The Hadal Cavitation Core is built on the dash reading. |
| 5 | 🟠 High | **Stacking Siphonophore paralysis can flip movement backwards.** Each colony has 4–6 stinging nodes. If each applies `DriftInc −0.40` and they stack, the increased-modifier total drops below −1.0. Movement reverses, or you get stuck in a stun-lock. |

---

## 1. Progression and Scale

### 1.1 What works
- **The theme progresses well.** You go from closed chambers (Voronoi hub-and-spoke) to a directed path (serpentine trench). That reads as growth: the world stops being a set of rooms and becomes a landscape with a direction.
- **The structure carries over.** Ion Pores (1.3.2) map onto the coral "navigable fissure gaps". Lipid wall rupture maps onto coral shattering. Players can reuse what they learned.
- **The receding Tier 1 layer is a nice touch.** At 0.1× scale, the 2000-unit cell matrix shrinks to a 200-unit patch on the Hadal floor. "The cell you came from is a speck in the trench" is good environmental storytelling.

### 1.2 Problems

**A. The three docs disagree on world size.**
- Architecture §3.1 says each tier lives in `[-1000, +1000]`.
- Doc 08 sets `ScaleTiers.WorldExtent = 2000f`.
- Doc 09 sets `WorldExtent = 1200f`, labels it "Uniform", and says it "preserves existing Tier 1 balance".

These can't all be true. If `WorldExtent` is one global value, doc 09 changed Tier 1's Voronoi layout, culling bounds (`CustomAabb`), and backdrop sizing after they were tuned. If it's per tier, doc 09's "Uniform" rationale is wrong. **Decision needed:** per-tier extents, stated in one table in the Architecture doc.

**B. The world feels smaller after you ascend, not bigger.**
In real units Tier 2 is bigger (1200 × 10 = 12,000 Tier 1 units against Tier 1's 2000). But the player only sees local units. At the start of Tier 1 the singularity-to-map ratio is 1:2000. At the start of Tier 2 it is 1:1200. The "tiny again in a vast new world" moment is weaker, and Tier 2 has 36% of Tier 1's local area. If the goal is a shorter Tier 2 to fit the 12–15 minute match, measure that by **trench path length**, not extent, and say so. Otherwise make extent stay the same or grow with each tier.

**C. Where you land is backwards (Critical #1).**
The 0.1× position mapping always puts you near the origin. Every tier puts its apex at the origin. The pacing plan only fixed this for Tier 5 (a 420-unit spawn ring when `MaxTier`). Tier 2 has the same problem in a worse form:
- Players who fight the Leviathan finish Tier 1 near (0,0). They go straight from one boss into the next, with no recovery time.
- The 180-tick post-ascension grace from M1 only protects against duels. It doesn't cover hazards, the Maw, or shockwaves. It also equals the shockwave period, so a badly timed arrival takes a hit right as the grace ends.

**Recommendation:** Make landing a per-tier rule, not just a Tier 5 exception. Keep the player's angle from the origin, but place them on the UpperPelagic ring or at the nearest end of the trench spline. Pair that with a hazard-immunity grace that covers environmental forces, not only PvP.

**D. The fiction doesn't match the math (minor).**
Each tier is mechanically 10×. But "cell → krill" is roughly 10³×, and micro to galactic over five tiers is about 10⁵–10⁶× per tier. That's fine as stylization. Just don't let Codex text quote real-world ratios that contradict the mechanics.

**E. Colors don't mean the same thing in both tiers (minor).**
Tier 1 uses crimson for hazards; Tier 2 uses purple for Siphonophores. The UX plan already found that hazard color was unclear. Hazard color should mean "can I eat this right now?" (relative to threshold) the same way in every tier, not "what species is this?"

---

## 2. Mass Economy and Resistance Thresholds

### 2.1 Threshold ladder, as a ratio to the 1.46 starting `PullThreshold`

| Band | Tier 1 (post-retune) | ×1.46 | Tier 2 | ×1.46 |
|---|---|---|---|---|
| Basic food | Vesicles 0.05–0.80 | 0.03–0.55× | Pyrite 0.4–0.8 / Krill **?** | 0.27–0.55× / **undefined** |
| Buff-granting matter | Mitochondria 0.75–1.35 | **0.5–0.9×** ✅ | Isopods 2.5–4.5 | **1.7–3.1×** ❌ |
| Structure | Lipid 1.05–2.1 | 0.7–1.4× | Coral **?** ("high mass or dash") | **undefined** |
| Mid hazard | Viral 8–15 / Lysosome 14–22 | 5.5–15× | Siphonophore **?** | **undefined** |
| Boss phase 2 | Daughter 42 | 29× | Drone 65 | 45× |
| Boss phase 1 | Leviathan 85 | 58× | Behemoth 120 | 82× |

### 2.2 Blockers and gaps
1. **The Isopod gate (Critical #2).** Isopods grant the only Tier 2 buff (Chitin Carapace), so they are Tier 2's Mitochondria. Their band is wholly above the starting threshold, which repeats the problem doc 08's post-mortem fixed. **Pyrite can't bootstrap it either:** five nuggets give `PullInc +0.20`, which lifts 1.46 to about 1.75, still under the Isopod minimum of 2.5.
2. **Isopods sit on rigid coral.** They spawn on coral nodes, and coral bounces you away. So the buff matter sits on surfaces that repel you, and you need precise approach angles at the exact point where your threshold is too low. That's two gates stacked.
3. **Tier 2 has no middle of the ladder.** Tier 1 had stepping stones (Viral 8–15, Lysosome 14–22) between the food and the boss. Tier 2 jumps from 4.5 straight to 65 and 120, and the Siphonophore resistance, the only possible middle rung, is unspecified. The Behemoth's first phase can still progress through strain, but **finishing the Drone needs a threshold of 65 or more**, and the doc names no source of growth from about 5 to 65 inside Tier 2.
4. **Too many values are missing.** Krill resistance and mass, Coral resistance (and "high mass" is the wrong axis; everything else uses `PullThreshold`), Siphonophore resistance and mass, and the mass of the Behemoth's shell debris are all absent. Doc 08 specified every one of its equivalents. Doc 09 is marked "Completed" without them.
5. **Krill scatter radius vs pull radius.** Krill flee at 100 units. If a fresh radius-1 singularity's influence radius is under 100, Tier 2's staple food (40–80 krill per ribbon) can only be caught by dashing. Define scatter radius as a fraction of influence radius (around 0.8×) so pull wins once krill are in range.
6. **Mass may not balance.**
   - Leviathan: 50 → 2 × 25 balances. ✅
   - Behemoth: 80 → Drone 45 + debris of **unknown mass**. The missing 35 has to be in the debris or it disappears from the economy.
   - The Cavitation Maw pulls matter "without gaining mass". If it also *consumes* that matter, mass leaves the closed loop that the static Pyrite spawn was meant to protect. State that the Maw pulls only and never consumes.
   - Lysosome bursts into 6 vesicles: how the mass splits is unspecified.
   - Pyrite is finite (static clusters) and has the best mass-to-resistance ratio in either tier. In multiplayer the first player to the vents takes all of it. Decide whether that's intended, and whether the 5-nugget counter persists or resets.
7. **Stat labels don't follow the compound modifier rule.** ATP Surge correctly uses Increased. Carapace says "+20% Horizon Density" but implements it as a flat +2 (`DensityAdd + 2`), which is only 20% if the base is 10. It also labels `ShedResistAdd + 0.40` as "+40%". The Hadal Core's `ThresholdAdd = 1.0` is flat, so it shrinks in relative value with every tier. Label each modifier as Flat, Increased, or More, and make relic values scale with tier.

### 2.3 Fix
Write one per-tier rule: **"Each tier's resistance bands are set as ratios of the expected `PullThreshold` on entry."** Copy Tier 1's post-retune ratios: buff matter at 0.5–0.9× entry threshold, structure at 0.7–1.4×, mid hazard at 5–15×, and boss phases at roughly 30–60×. Then decide how the threshold rebases on ascension, so "expected entry threshold" is defined:
- **(a)** It resets with radius: Tier 2's bands are already absolute and only Isopods need retuning.
- **(b)** It carries over: every Tier 2 band has to be scaled by the Tier 1 exit threshold.

---

## 3. Boss Encounter Parity

### 3.1 Are they physically distinct? Mostly yes.

| | Mitotic Leviathan (T1) | Abyssal Behemoth → Drone (T2) |
|---|---|---|
| Core challenge | **Splitting your target and leading moving targets.** You chase a binary that orbits its barycenter. | **Rhythm and area denial.** The Maw pulls in, the shockwave pushes out on a 180-tick beat, then the Drone's tethers drag at you. |
| Phase 1 threat | ⚠️ **No active pressure.** It has tethers and strain but no way to "engulf". | ✅ Maw pull plus periodic shockwave |
| Phase 2 threat | ✅ Spindle Lashes every 90 ticks | ⚠️ Passive damping tethers, and resistance drops from 120 to 65 |
| Difficulty arc | Rises (passive → aggressive) | Falls (aggressive → mostly passive) |
| Drop | "Tier 1 Exotic Core" (**not defined**) | Hadal Cavitation Core (defined) + Codex unlock |

**Gaps in parity:**
- **Leviathan Phase 1 is underdesigned.** The Brief's fantasy is a "dividing super-cell attempting to engulf the anomaly". Give Phase 1 an engulf pull or a membrane pulse so it pressures the player the way the Maw does.
- **Behemoth Phase 2 has to escalate.** Lower resistance in Phase 2 is fine for the finishing blow. But the damping tethers plus inward pull toward a body you can't eat (resistance 65) should be stated as the real threat: **forced contact that knocks you back and sheds mass**. Otherwise Phase 2 is a cleanup.
- **Both fights have the same skeleton.** Big body at (0,0), a ring of tethers, the transition at "Strain ≥ 0.5", and about half the mass afterwards. The behaviours differ but the structure is copied. Use the Behemoth's "tentacles destroyed" trigger as its *primary* transition. Right now the OR condition lets players skip the tentacles and just push strain.
- **Doc 09 only.** Doc 08 lists Leviathan strain sources (pull, rail hits, tether breaks); doc 09 lists none for the Behemoth.
- **Doc 09 only.** Leviathan mass growth is not pinned. Doc 09 fixes the Behemoth's mass at 80 to prevent runaway inflation; apply the same rule to the Leviathan.
- **Doc 08 only.** The Leviathan has no Codex or lore beat. The Behemoth → containment-drone reveal is the best story moment in either doc; Tier 1 could foreshadow it.
- Naming drift: "Probe" vs "Drone" both appear for the Tier 2 boss.

### 3.2 Determinism risks (GravityWorld rules)
1. **Phase changes in the middle of collision resolution.** The Leviathan splits *inside* `ResolveHorizons`, into a pre-allocated slot. Whether a daughter is processed in that same pass depends on whether its slot index is above or below the loop position. That's deterministic but brittle: behaviour changes with slot layout. **Move phase changes to an end-of-tick event step**, and do the same for the Behemoth → Drone change.
2. **Slot reservation is missing for Tier 2.** Doc 08 reserves a slot for the daughter. Doc 09 reserves nothing for the Drone or the debris. If the body pool is full at transition time, behaviour is undefined. Reserve slots at spawn and seed debris layout from deterministic RNG (`DetRng`).
3. **Parallel strain accumulation.** The Architecture doc integrates velocity with `Parallel.For`. Boss `Strain` collects contributions from several singularities and from rail hits. Floating-point sums in a nondeterministic order break lockstep and replays. Accumulate strain in a fixed-order sequential pass, sorted by attractor ID.
4. **`Strain` means two things.** Lipid strain is absolute (`+0.65 × MassResistance`); boss strain is normalised (`≥ 0.5` = 50% integrity). Splitting the field into separate stress and integrity values would prevent cross-tuning bugs.
5. **Kinematic orbits vs gravity.** If the daughters' 1.8 rad/s orbit is scripted, player pull can't disturb it, which undercuts a gravity game. Either let pull perturb the barycenter, or make the daughters mutual attractors. Either way the integration order has to be documented.
6. **Shockwave phase.** Vents have `PhaseOffsetTicks`. The Behemoth's 180-tick beat has no stated anchor. Anchor it to the boss's spawn tick, not the global tick, so replays and late joiners match.
7. **Index assumptions.** Presentation assumes the boss is `Bodies[0]`. After the Behemoth becomes the Drone, or slot 0 is reused, the 3D model could attach to the wrong body. Bind it to a stable boss entity ID.
8. **Kill credit.** "Consuming both daughters drops the core." If the player eats one and a rival eats the other, who gets the core? Define a last-hit or majority rule. It applies to the Drone too.

---

## 4. Missing Edge Cases: Tier 2 Hazards × AccretionRailSlingshot

### 4.0 Settle what the skill is first
The Brief says **Mobility (Space)** is *Slingshot Boost* and **Offensive (E)** is *Accretion Rail-Slingshot*, which shoots matter (damage scales with Orbital Velocity). Doc 09 calls `AccretionRailSlingshot` a **dash**, and its "Dash Swept Radius" shockwave is built on that. Decide which skill the Hadal Core changes. Every case below changes depending on the answer.

### 4.1 Siphonophore paralysis (`DriftInc −0.40`, velocity damping, 90 ticks)
| # | Edge case | Risk | Fix |
|---|---|---|---|
| P1 | Several stinging nodes graze you in one pass | Stacked increased modifiers go below −1, so drift reverses | **Refresh, don't stack.** Cap total drift reduction. |
| P2 | Damping hits during an active dash | The dash stops inside the tendril field, you get grazed again, and repeat | Give a period of paralysis immunity afterwards, or diminishing returns. Decide whether damping applies to skill-driven velocity. |
| P3 | A high-speed dash skips past a tendril between ticks | Dashing becomes a free paralysis immunity exploit | Use the same swept-radius test the Hadal shockwave uses. |
| P4 | Casting the slingshot while paralysed | If dash power comes from Drift Thrust, paralysis weakens your escape. If it doesn't, paralysis is trivial to escape. | State the rule explicitly. |
| P5 | Projectile reading: a fired shot hits a tendril or the bell | Undefined: does it sever the node, pass through, or get absorbed? | Define projectile vs hazard-node interaction. |
| P6 | Hadal Core's wake "pulls nearby matter" into you | It pulls Siphonophore nodes into you, so you paralyse yourself | Have the wake pull only matter at or below your threshold, or only `BodyClass.Sub`. |
| P7 | The Maw pulls drifting Siphonophores inward | The arena slowly fills with paralysis hazards, which then get thrown out on every shockwave | Decide whether hazards respond to the Maw. Either way, call out the emergent effect. |

### 4.2 Cavitation shockwaves (Behemoth 250-unit push, Hadal Core 60-unit wake)
| # | Edge case | Risk | Fix |
|---|---|---|---|
| C1 | The shockwave and a slingshot launch land on the same tick | If the dash *sets* velocity, the shockwave is erased or not depending on order | All impulses add up and are applied in one integration step, in a documented order. |
| C2 | The shockwave sends a dash off course into coral or a Siphonophore | Hazard combos you can't avoid | Telegraph the 180-tick beat on the HUD sonar. Maybe reduce knockback during a dash. |
| C3 | The boss shockwave hits tethered bodies (Isopods, coral) | It can break coral or free Isopods as a side effect | Define the boss shockwave's effect on strain. |
| C4 | Hadal Core vs coral: doc 09's table says *any dash* breaks coral, but Phase 4 says only the Hadal shockwave does | Contradiction, and the relic may do nothing extra | Pick one. |
| C5 | Hadal Core vs the Behemoth or Drone | Can the player's cavitation hurt the boss that dropped it? Mostly matters in replays and multiplayer. | State it. |
| C6 | **When the relic arrives.** It drops at the end of Tier 2, and its signature effect (shattering coral) is Tier 2 only | It's dead weight from Tier 3 on | Generalise it to "shatters tethered/structural barriers" so it works on the Tier 3 containment pylons. Make its flat threshold bonus scale with tier. |
| C7 | The Hadal wake pulls rival singularities | PvP knockback inside the early-game grace window | Decide the PvP rules. Attribute any resulting death for bounty credit. |
| C8 | The Drone's damping tethers vs the slingshot | Damping may cap dash or projectile speed, turning off your main damage source in Phase 2 | Decide whether damping touches skill-driven velocity. Ideally route all slows through one capped Drag channel shared with Viral tethers and paralysis. |

### 4.3 Cross-tier and lifecycle
- **Status effects across ascension.** Do ATP Surge, ParalysisShock, Carapace, the Pyrite surge, and the Pyrite counter carry over? A leftover ATP Surge (+25% pull) could be what lets players get past the Isopod gate, which would be an accidental fix.
- **Ascending mid-dash.** Does dash velocity rebase by 0.1× with position?
- **Emergency Quantum Respawn** (Tier 1–2 grace): clear all status effects and tethers, and pick a respawn point away from the Maw and shockwave radius.
- **Vent plumes during a dash.** Plume force adds to velocity like C1. Include it in the same ordering rule.

---

## 5. Process Note on Doc 09
- The Phase 5 smoke-test line is **identical** to doc 08's (`tier=1 … consumed=470`). That's a good sign Tier 1 is still deterministic, but it **proves nothing about Tier 2**. Add a smoke check that reaches tier=2 (ascend, then simulate N ticks).
- Doc 09 has no Lessons Learned section, even though its biggest risk (threshold calibration) is the exact lesson doc 08 recorded.

## 6. Decisions Needed (priority order)
1. Does `PullThreshold` reset or carry over on ascension? (This unblocks §2.)
2. Is the rail-slingshot a dash or a projectile? (This unblocks §4.)
3. A per-tier landing rule, replacing the Tier 5-only spawn ring.
4. One world-extent table, per tier, in the Architecture doc.
5. Fill in the missing resistance and mass values (Krill, Coral, Siphonophore, Behemoth debris).
6. An end-of-tick step for boss phase changes, with reserved slots and fixed-order strain sums.
