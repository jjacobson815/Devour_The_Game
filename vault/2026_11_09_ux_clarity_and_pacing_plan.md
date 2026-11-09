# UX Clarity, Visual Readability & Pacing Overhaul Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Recommended Target Path in Repo:** `docs/superpowers/plans/2026-11-09-ux-clarity-and-pacing-plan.md`

**Goal:** Eliminate abstract visual ambiguity, off-screen AI boss-sniping, and chaotic pacing uncovered during the November 9, 2026 playtests (`vault/playtest/playtest_report.md` / `logs/watch/watch.jsonl`) by adding clear eatability vs. hazard cues, world-space gravitational range and skill telegraphs, HUD draft-queue and rival ascension warnings, clear Match Summary attribution, and smooth Tier 1–5 progression pacing.

**Current Status:**

- **Phases 1–3 (`Prompts 1A–3A`):** Completed in Godot presentation layer (`Game/src/`, `Game/shaders/`).
    
- **Phase 4 (`Prompt 4A` on Gemini 4 Argon + `Prompt 4B` on Gemini 3.8 Flash):** Ready to execute next; includes both the `Accretion.Core` simulation/AI boss-snipe fixes and the follow-up Match Summary / Rival Ascension HUD banner updates from the mid-plan playtest.
    

**Tech Stack:** C# 12 / .NET 8, Godot 4 (.NET mono), Godot Spatial Shaders (`.gdshader`), xUnit.

## Global Constraints

- **Zero heap allocations** inside `GravityWorld.Step()`, `SimHost.Step()`, `Arena.Step()`, `RivalBrain.Decide()`, `MultiMeshBridge.Upload()`, or `HudOverlay._Process()`.
    
- **Strict Sim vs. Presentation Boundary:** `Game/Accretion.Core/` must remain 100% free of Godot dependencies and 100% deterministic for any `(worldSeed, tier, count)`.
    
- **Steam Deck (`1280x800`) & `1920x1080` Compliance:** All HUD elements must use `Control.LayoutPreset` anchors with base font sizes `>= 22 px` and change-hash guards.
    
- **UID & Scene Hygiene:** Preserve all `.uid` files and `.gdignore` markers in `Accretion.Core/` and `Accretion.Tests/`.
    
- **Mandatory 4-Step Verification Gate** after every phase:
    
    1. `dotnet build Game/Accretion.sln --nologo -v q` (0 Warnings, 0 Errors)
        
    2. `dotnet test Game/Accretion.Tests --nologo -v m` (100% pass, including `Step_Allocates_Zero_Bytes_Per_Frame`)
        
    3. `dotnet test Game/Accretion.Tests -c Release --nologo -v m`
        
    4. `C:\Godot\godot_console.exe --path Game --headless -- --smoke` (outputs `SMOKE OK`)
        

## Playtest Diagnosis Matrix (Root Causes -> Plan Phases)

|   |   |   |
|---|---|---|
|**Playtest Symptom (watch.jsonl / Screenshots)**|**Root Cause in Codebase**|**Target Phase & Status**|
|All 2,500 objects look like uniform glowing dots washed out in purple/cyan|`MultiMeshBridge.Upload` (`lines 103-105`) blends every entity 50/50 with `_tint` and uses the same circular billboard in `matter_disc.gdshader`|**Phase 1 (Done)**|
|Touching a red Hazard or magenta Apex unexpectedly knocks you back and sheds mass|`GravityWorld.ResolveHorizons` (`lines 316-328`) checks `b.MassResistance <= at.PullThreshold`, which was invisible to the player|**Phase 1 (Done)**|
|Background grid and dots feel cluttered in Tiers 3-5|`ArenaView.cs` (`lines 16, 103`) rendered 2 background tiers (`BackgroundLayers = 2`) with `0.45` alpha on `k = 1`|**Phase 1 (Done)**|
|Pressing `Q`, `W`, `E`, `R` feels unpredictable; unclear pull range and aim vector|No world-space ring for `InfluenceRadius` (`Singularity.cs:105`), no aim vector for `Q`/`E`, and `R` (`Quasar Jet Beam`) is a `6x PullThreshold` self-buff|**Phase 2 (Done)**|
|Leveling 19 times while steering creates a hidden backlog of 10+ draft cards|`Singularity.AddEssence` (`lines 137-146`) incremented `PendingDrafts` silently while `HudOverlay.cs` only showed the top 3 cards|**Phase 3 (Done)**|
|AI Rival `P1` reaches Tier 5 and eats _The Great Attractor_ in 65s (`3,936` ticks) while player is in Tier 2|`SimHost.Ascend` (`line 335`) scales position by `0.1^4` right onto `(0,0)` where _The Great Attractor_ spawns (`TierSpawner.cs:75`), and `RivalBrain` (`line 79`) solo-snipes it with `R` (`6x PullThreshold`)|**Phase 4 (`Prompt 4A` — Next)**|
|Tier 1 matter doesn't visibly orbit; Tier 3 finishes in 14.5s; Rival 1 kills player at 18s|`GravityWorld.IntegrateRange` (`line 218`) swirl band is tight at small radii; `Consume` (`line 364`) lacks per-tier tapering; `RivalBrain` (`line 66`) hunts at tick 0|**Phase 4 (`Prompt 4A` — Next)**|
|Match Summary prints `COSMIC CONVERGENCE` and mixes `Winner: P1` with `P0`'s Tier 2 stats|`TitleAndLobbyOverlay.ShowMatchSummaryView` (`lines 120-143`) uses the same victory headline when an AI wins and prints `P0`'s stats below `Winner: P1`|**Phase 4 (`Prompt 4B` — Next)**|

## Phase 1: Entity Readability, Dynamic Eatability Cues & Parallax De-Cluttering (Completed)

- [x] **Step 1:** Reduced tier-tint color wash (`85/15`) and passed `playerPullThreshold` in `Game/src/MultiMeshBridge.cs`.
    
- [x] **Step 2:** Passed active player `PullThreshold` and reduced `BackgroundLayers = 1` (`layerAlpha = 0.22f`) in `Game/src/ArenaView.cs`.
    
- [x] **Step 3:** Rendered distinct silhouettes by alpha band (`Sub`, `Tethered`, edible `Hazard`/`Apex`, dangerous spiky `Hazard`/`Apex`) in `Game/shaders/matter_disc.gdshader`.
    
- [x] **Step 4:** Verified Phase 1 build, tests, and `--smoke`.
    

## Phase 2: World-Space Gravitational Field Rings & Ability Telegraphs (Completed)

- [x] **Step 1:** Added outer pull-field boundary ring to `SingularityVisual.cs` and `accretion_disk.gdshader`.
    
- [x] **Step 2:** Drew player aim vector reticle in `HudOverlay.ThreatLayer._Draw`.
    
- [x] **Step 3:** Clarified 4-slot skill names (`[Teleport]`, `[3x Pull]`, `[Ram Dash]`, `[6x Eat Boss]`) and added `Pull Power` readout in `HudOverlay.cs`.
    
- [x] **Step 4:** Verified Phase 2 build, tests, and `--smoke`.
    

## Phase 3: HUD De-Chaos, Combat Event Callouts & Draft Queue Controls (Completed)

- [x] **Step 1:** Added `_draftHeaderLabel` queue counter and `[Tag: current/3]` synergy progress in `HudOverlay.cs`.
    
- [x] **Step 2:** Surfaced Hazard `ShedHit` and `ExoticCore` acquisition toasts in `HudOverlay.cs`.
    
- [x] **Step 3:** Filtered distant cross-tier rival arrows (`arena.TierIndex - ra.TierIndex > 1`) in `HudOverlay.ThreatLayer._Draw`.
    
- [x] **Step 4:** Added `Key.F7` single-player Tactical Draft Slow-Mo (`0.25x`) in `GameRoot.cs`.
    
- [x] **Step 5:** Verified Phase 3 build, tests, and `--smoke`.
    

## Phase 4: Pacing, AI Boss-Snipe Prevention & Match Summary Attribution (Next Up)

**Objective:** Fix the core simulation and post-match attribution issues uncovered during your post-Phase-3 playtest:

1. **Prevent 65-Second AI Great Attractor Sniping (`SimHost.cs` & `RivalBrain.cs`):** Because `SimHost.Ascend` scales positions by `0.1x` on every tier-up (`0.1^4 = 0.0001`), ascending into Tier 5 drops singularities right on top of `Vector2.Zero`—where _The Great Attractor_ sits (`TierSpawner.cs:75`). Worse, `RivalBrain` (`line 79`) immediately enters `Mode.ApexContest` at `60%` progress, pops `Quasar Jet Beam (R)` (`6x PullThreshold`), and eats _The Great Attractor_ while you are still in Tier 2!
    
2. **Make Tier 1 Matter Visibly Orbit (`GravityWorld.cs`):** Widen the tangential swirl band in `GravityWorld.IntegrateRange` so Tier 1 particles spiral around your event horizon just like Tiers 2–5.
    
3. **Prevent Runaway Tier 3–5 Vacuum Skips (`GravityWorld.cs`):** Add per-tier mass tapering in `GravityWorld.Consume` so neither you nor AI rivals skip through Tiers 3–5 in seconds.
    
4. **30-Second Tier 1 PvP Hunt Grace Window (`RivalBrain.cs`):** Prevent AI rivals from hunting smaller singularities during the first `1,800` ticks (30s) of Tier 1.
    
5. **Fix Match Summary Attribution & Rival Tier-Up Warnings (`TitleAndLobbyOverlay.cs` & `HudOverlay.cs`):** Clearly label AI rival wins as `"DEFEAT // AI RIVAL P1 CONSUMED THE GREAT ATTRACTOR"`, show the winning rival's Tier & Mass separately from your own `P0` stats, and display a HUD warning banner whenever a rival ascends to a new tier.
    

### Task 4.1: Deterministic Simulation Pacing, Tier 5 Spawn Ring & AI Boss Gate (`Prompt 4A`)

**Files:**

- Modify: `Game/Accretion.Core/Sim/SimHost.cs` (`lines 326-343`)
    
- Modify: `Game/Accretion.Core/Rpg/RivalBrain.cs` (`lines 11-15, 52-128`)
    
- Modify: `Game/Accretion.Core/Physics/GravityWorld.cs` (`lines 208-228, 359-368`)
    
- Test: `Game/Accretion.Tests/PhysicsTests.cs`
    
- Test: `Game/Accretion.Tests/RpgTests.cs`
    

**Interfaces:**

- Produces:
    
    - `SimHost.Ascend`: When ascending into `ScaleTiers.MaxTier` (Tier 5), enforce a minimum spawn ring distance of `420f` from `Vector2.Zero` so no singularity lands directly on _The Great Attractor_ at `(0,0)`.
        
    - `RivalBrain.TryFindContestTarget`: Do not allow AI rivals to target `BodyClass.Apex` in `TierIndex == ScaleTiers.MaxTier` unless `arena.Members` contains a non-rival human player in Tier 5 (or `arena.Tick >= 54_000` climax).
        
    - `RivalBrain.Tier1HuntGraceTicks = 1800` (suppresses `Mode.Hunt` in Tier 1 before tick 1800).
        
    - `GravityWorld.Consume` tier tapering (`1f / (1f + 0.22f * (TierIndex - 1))`) and widened `swirlBell` in `IntegrateRange`.
        
- [ ] **Step 1: Write failing unit tests in `RpgTests.cs` and `PhysicsTests.cs`**
    
    - In `Game/Accretion.Tests/RpgTests.cs`:
        
        - Add `RivalBrain_InTier1BeforeGraceTicks_FarmsInsteadOfHuntingSmallerPrey()`.
            
        - Add `RivalBrain_InTier5WithoutHumanPresent_DoesNotContestGreatAttractorBeforeClimax()` verifying that an AI rival alone in Tier 5 before tick `54_000` stays in `Mode.Farm` instead of `Mode.ApexContest` on `Bodies[0]` (`BodyClass.Apex`), and `SimHost.Ascend` into Tier 5 places the singularity at distance `>= 400f` from `Vector2.Zero`.
            
    - In `Game/Accretion.Tests/PhysicsTests.cs`:
        
        - Add `Consume_AppliesTierTapering_HigherTiersGainLessPerParticle()`.
            
- [ ] **Step 2: Implement Tier 5 Spawn Ring Offset in `SimHost.Ascend` (`SimHost.cs:326-343`)**
    
    - In `SimHost.Ascend(int id)`, after computing `Vector2 pos = ScaleRebaser.ProjectPosition(...)`:
        
        - If `newTier == ScaleTiers.MaxTier` and `pos.LengthSquared() < 420f * 420f`, push `pos` outward along its angle (or deterministic `id` angle `id * 1.570796f` if near zero) to radius `420f` so nobody spawns on top of _The Great Attractor_ at `Vector2.Zero`.
            
- [ ] **Step 3: Gate Tier 5 AI Apex Sniping & Tier 1 Early Hunting in `RivalBrain.cs`**
    
    - Add `public const uint Tier1HuntGraceTicks = 1800;` to `RivalBrain`.
        
    - In `Decide(Arena arena, int myIdx)`:
        
        - Gate `prey` selection with `bool canHunt = arena.TierIndex > 1 || arena.Tick >= Tier1HuntGraceTicks;`.
            
        - Pass `arena` into `TryFindContestTarget(arena, world, in me, out int apexIdx)`. Inside `TryFindContestTarget`, if `b.Class == BodyClass.Apex && arena.TierIndex == ScaleTiers.MaxTier && arena.Tick < 54_000`: check if any human player (`!m.IsRival && m.Alive`) is currently in `arena.Members`. If not, skip `b.Class == BodyClass.Apex` so an AI rival cannot end the match off-screen while the human player is still in Tiers 1–4.
            
- [ ] **Step 4: Implement Tier 1 Swirl Orbits & Tier Mass Tapering in `GravityWorld.cs`**
    
    - In `GravityWorld.IntegrateRange` (`line 218`), update `swirlBell` to `falloff * Math.Clamp((dist - effHorizon * 0.85f) / (effHorizon * 4.5f), 0f, 1f)` and tangential acceleration to `that * (at.Spin * 1.35f * swirlBell)`.
        
    - In `GravityWorld.Consume` (`line 364`), multiply mass gain by `float tierTaper = 1f / (1f + 0.22f * (TierIndex - 1));`.
        

### Task 4.2: Match Summary Attribution, Rival Tier-Up Warning Banner & Final Verification (`Prompt 4B`)

**Files:**

- Modify: `Game/src/TitleAndLobbyOverlay.cs` (`lines 108-145`)
    
- Modify: `Game/src/HudOverlay.cs` (`lines 215-329`)
    
- Modify: `vault/07_Milestone_2_Roadmap.md`
    
- [ ] **Step 1: Fix Match Summary Attribution in `TitleAndLobbyOverlay.cs` (`lines 120-144`)**
    
    - In `ShowMatchSummaryView(SimHost host, int playerId)`:
        
        - Differentiate `MatchOutcome.VictoryGreatAttractor` when `playerWon` is `true` vs. `false`:
            
            - `playerWon == true`: `"COSMIC CONVERGENCE // YOU CONSUMED THE GREAT ATTRACTOR"`
                
            - `playerWon == false`: `$"DEFEAT // AI RIVAL P{host.WinnerId} CONSUMED THE GREAT ATTRACTOR (TIER 5)"`
                
        - When `host.WinnerId >= 0 && host.WinnerId != playerId`, include a line showing the winning rival's final state (`$"Winner: AI Rival P{host.WinnerId} (Tier {w.TierIndex}, Mass 10^{w.Log10Mass:0.00})"`) clearly separated from `"Your Singularity (P0): Tier {s.TierIndex}..."` so your own Tier 2 stats are never mistaken for the winner's stats.
            
- [ ] **Step 2: Add Rival Tier-Ascension Warning Banner in `HudOverlay.cs`**
    
    - Track `private readonly int[] _lastRivalTiers = new int[8];` in `HudOverlay` (initialized to `1` in `Bind()`).
        
    - In `_Process`, whenever any living AI rival's `TierIndex` increases above `_lastRivalTiers[r.Id]`, call `ShowSaveWarning($"⚠ RIVAL P{r.Id} ASCENDED TO TIER {r.TierIndex} ({ScaleTiers.Names[r.TierIndex]})!", 3.5)`.
        
- [ ] **Step 3: Run Full 4-Step Verification Gate & Update Vault Roadmap**
    
    - Run `dotnet build Game/Accretion.sln --nologo -v q`
        
    - Run `dotnet test Game/Accretion.Tests --nologo -v m`
        
    - Run `dotnet test Game/Accretion.Tests -c Release --nologo -v m`
        
    - Run `C:\Godot\godot_console.exe --path Game --headless -- --smoke`
        

### Antigravity Agent Prompts for Phase 4 (Ready to Run Now)

> **Model & Effort Recommendation (Per `GEMINI.md` Section 7):**
> 
> - **Prompt 4A (Core C# Physics, Tier 5 Spawn Ring & AI Boss Gate + Unit Tests):** Open a **brand-new chat** with **Gemini 4 Argon** at **Medium** effort. Why: Starting a fresh chat prevents Argon from re-ingesting Phases 1–3's chat history, and `Medium` effort handles the deterministic `Accretion.Core` edits and xUnit tests in one pass.
>     
> - **Prompt 4B (Match Summary Attribution, Rival Ascension HUD Warning, Full Smoke Gate & Vault Docs):** Run on **Gemini 3.8 Flash** (either in your existing Flash chat or a new Flash chat). Why: Bundles the two new UI fixes from your screenshot with the mechanical CLI verification gate so zero Argon quota is spent on UI string formatting or test runner output.
>     

```
[Prompt 4A — Open a NEW CHAT with Gemini 4 Argon (Effort: Medium)]
Implement Phase 4 Core Simulation Pacing, Tier 5 Spawn Ring & AI Boss-Snipe Prevention in `Accretion.Core`:
1. Read ONLY `Game/Accretion.Core/Sim/SimHost.cs` (lines 320-346), `Game/Accretion.Core/Physics/GravityWorld.cs` (lines 195-285, 355-370), `Game/Accretion.Core/Rpg/RivalBrain.cs` (lines 10-135), `Game/Accretion.Tests/PhysicsTests.cs`, and `Game/Accretion.Tests/RpgTests.cs`. Do NOT read vault docs or `GEMINI.md`.
2. In `Game/Accretion.Core/Sim/SimHost.cs` (`Ascend`, lines 326-343):
   - When `newTier == ScaleTiers.MaxTier` and `pos.LengthSquared() < 420f * 420f`, place `pos` at radius `420f` along `pos.LengthSquared() > 1e-4f ? Vector2.Normalize(pos) : new Vector2(MathF.Cos(id * 1.570796f), MathF.Sin(id * 1.570796f))` so ascending singularities never land directly on The Great Attractor at `Vector2.Zero`.
3. In `Game/Accretion.Core/Rpg/RivalBrain.cs`:
   - Add `public const uint Tier1HuntGraceTicks = 1800;`.
   - In `Decide(Arena arena, int myIdx)`, only allow `prey` assignment when `arena.TierIndex > 1 || arena.Tick >= Tier1HuntGraceTicks`.
   - Update `TryFindContestTarget(Arena arena, GravityWorld world, in Attractor me, out int targetIdx)`: if `b.Class == BodyClass.Apex && arena.TierIndex == ScaleTiers.MaxTier && arena.Tick < 54_000`, check whether any member in `arena.Members` has `!m.IsRival && m.Alive`; if no human player is in Tier 5 yet, skip `BodyClass.Apex` so AI rivals cannot solo-end the match from Tier 5 while the player is in Tiers 1-4.
4. In `Game/Accretion.Core/Physics/GravityWorld.cs`:
   - In `IntegrateRange` (line 218), update `swirlBell` to `falloff * Math.Clamp((dist - effHorizon * 0.85f) / (effHorizon * 4.5f), 0f, 1f)` and tangential acceleration to `that * (at.Spin * 1.35f * swirlBell)`.
   - In `Consume` (line 364), multiply mass gain by `float tierTaper = 1f / (1f + 0.22f * (TierIndex - 1));`.
5. Add unit tests in `RpgTests.cs` and `PhysicsTests.cs` covering:
   - `RivalBrain_InTier1BeforeGraceTicks_FarmsInsteadOfHuntingSmallerPrey()`
   - `RivalBrain_InTier5WithoutHumanPresent_DoesNotContestGreatAttractorBeforeClimax()` (and verify `SimHost` Tier 5 ascension radius `>= 400f`)
   - `Consume_AppliesTierTapering_HigherTiersGainLessPerParticle()`
6. Run `dotnet test Game/Accretion.Tests --nologo -v m` and confirm 100% pass with 0 byte allocations in `Step()`.
```

```
[Prompt 4B — Run with Gemini 3.8 Flash after Prompt 4A finishes]
Implement the Match Summary attribution & Rival Tier-Ascension HUD warning, then run the 4-step verification gate:
1. Read ONLY `Game/src/TitleAndLobbyOverlay.cs` (lines 108-148) and `Game/src/HudOverlay.cs` (lines 35-66, 215-329). Do NOT read vault docs.
2. In `Game/src/TitleAndLobbyOverlay.cs` (`ShowMatchSummaryView`):
   - When `host.Outcome == MatchOutcome.VictoryGreatAttractor`, set `outcomeHeader` to `"COSMIC CONVERGENCE  //  YOU CONSUMED THE GREAT ATTRACTOR"` if `playerWon`, or `$"DEFEAT  //  AI RIVAL P{host.WinnerId} CONSUMED THE GREAT ATTRACTOR"` if `!playerWon`.
   - When `host.WinnerId >= 0 && host.WinnerId != playerId && host.WinnerId < host.Singularities.Count`, include a top summary line showing the winner's stats (`var w = host.Singularities[host.WinnerId]; $"Winner: AI Rival P{w.Id} ({Defs.Archetypes[(int)w.Archetype].Name}) — Tier {w.TierIndex}, Mass 10^{w.Log10Mass:0.00}"`) and label the player's own stats below it as `"Your Singularity (P0):"`.
3. In `Game/src/HudOverlay.cs`:
   - Add `private readonly int[] _lastRivalTiers = new int[8];`, initialize all entries to `1` in `Bind()`, and in `_Process()` check each living rival `r`: if `r.TierIndex > _lastRivalTiers[r.Id]`, update `_lastRivalTiers[r.Id] = r.TierIndex` and call `ShowSaveWarning($"RIVAL P{r.Id} ASCENDED TO TIER {r.TierIndex} ({ScaleTiers.Names[r.TierIndex]})!", 3.5);`.
4. Execute the mandatory 4-step verification gate:
   - `dotnet build Game/Accretion.sln --nologo -v q`
   - `dotnet test Game/Accretion.Tests --nologo -v m`
   - `dotnet test Game/Accretion.Tests -c Release --nologo -v m`
   - `C:\Godot\godot_console.exe --path Game --headless -- --smoke`
5. Append a short "M2.6 UX Clarity & Pacing Remediation" status section to `vault/07_Milestone_2_Roadmap.md` summarizing the Phase 1-4 changes and updated test count.
```