# Accretion Closed-Loop Studio & Area 1 Master Prompt Pack

**Companion Plans & Spec:**
- **Design Spec:** `docs/superpowers/specs/2026-12-06-studio-workflow-and-area1-isometric-design.md`
- **Track 1 Plan (Studio Pipeline):** `docs/superpowers/plans/2026-12-06-studio-pipeline-and-workflow-plan.md`
- **Track 2 Plan (Area 1 Isometric Template):** `docs/superpowers/plans/2026-12-06-area1-isometric-stadium-template-plan.md`

Run these stages in order (`Stage 1 -> Stage 2 -> Stage 3 -> Stage 4 -> Stage 5 Prompt A -> Stage 5 Prompt B -> Stage 6 -> Stage 7`). Every Antigravity prompt pairs the cheapest accurate Google AI Pro model/effort tier, restricts Turn-1 file reads to exact line ranges, and includes a separate-pool Claude 5.5 fallback if shared Gemini quota is tight.

---

## Stage 1 — Antigravity: Studio Pipeline, Clean `main` Checkpoint, & `Accretion_HQ` Sync

### Model & Effort
- **Surface:** Antigravity App
- **Agent:** Main Agent *(confirm in the App's bottom-left Agent selector so a restricted subagent like `hydrogen-executor` isn't left active)*
- **Primary:** Gemini 4 Hydrogen (Medium)
- **Low-Quota Fallback:** Claude Sonnet 5.5 (Medium)

### Quota & Scope Rationale
All three tasks in Track 1 are well-specified mechanical edits (Markdown rule updates, JSON/PowerShell Repomix sync scripting, and AST-checked Python workflow scaffolding), so **Gemini 4 Hydrogen (Medium)** executes them cleanly in one unsplit session while preserving **Gemini 4 Neon / Carbon** quota for `Accretion.Core` physics work.

### Copy-Paste Prompt
```text
Execute all 3 tasks in `docs/superpowers/plans/2026-12-06-studio-pipeline-and-workflow-plan.md` sequentially using `executing-plans` and `test-driven-development`.
Spec scope: Read ONLY lines 1-184 of `docs/superpowers/plans/2026-12-06-studio-pipeline-and-workflow-plan.md`; skip unrelated plans and skip re-reading already-loaded `AGENTS.md` / `GEMINI.md` until editing them in Task 1.

Objective:
1. Task 1 (lines 42-89): Write `tools/tests/verify_studio_pipeline.ps1` (`-Check Rules`), purge retired `Argon`/`3.8 Flash` references and stale quota dates from `AGENTS.md` and `GEMINI.md` (`forward_plus` renderer, `< 24,000` bytes, UTF-8 no-BOM), run the 4-step repo gate, and commit the clean M5 + BeautyCorner baseline on `main`.
2. Task 2 (lines 90-137): Create `repomix.config.json` (`< 2 MB` source-only C#/GLSL bundle, zero `.png`/`.uid`/`bin`/`obj`/`.godot`) and `tools/sync_accretion_hq.ps1` (auto-detecting Google Drive `My Drive/Accretion_HQ` or offline staging fallback, staging the 4 Flow Ingredient PNGs into `03_Flow_Ingredients/`, and syncing `04_Flow_Targets/flow_*.png` -> `.agents/artifacts/area1_targets/`).
3. Task 3 (lines 138-184): Create `tools/workflows/audit_accretion_invariants.py` and `tools/tests/test_workflow_syntax.py` (validating 4 phases, explicit JSON `schema=` on every `agent()` call, dirty-tree branch guard, zero `SimClient.cs` references, and `C:/Godot/godot_console.exe` for Gate 4).

Out of scope: Do NOT edit `Game/Accretion.Core/**`, `Game/src/**`, `Game/shaders/**`, `Game/scenes/**`, or `Game/project.godot`.

Verification (run fresh after final edit; apply `verification-before-completion`):
- `powershell -ExecutionPolicy Bypass -File tools/tests/verify_studio_pipeline.ps1 -Check All`
- `powershell -ExecutionPolicy Bypass -File .agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1`
- `powershell -ExecutionPolicy Bypass -File tools/sync_accretion_hq.ps1`
- `git status --short` (must be completely clean)
Escalation: STOP after 2 consecutive failures on the same verification gate and escalate to `neon-architect` / Gemini 4 Neon with exact commands and verbatim stderr.
```

---

## Stage 2 — Google Flow: Upload Repo Ingredients & Generate Isometric Alignment Targets

**Setup in Google Flow (`labs.google/fx/tools/flow`):**
1. Start Google Drive for Desktop (`DriveFS`) if offline, or open your synced `Accretion_HQ/03_Flow_Ingredients/` folder created by Stage 1.
2. Upload these 4 files as **Ingredients** in your Flow project:
   - **`@CavernLook`** *(Environment / Style)*: `pass2_lookdev_vfx.png` + `trabecular_iridescent_albedo.png`
   - **`@CreatureCast`** *(Subjects / Characters)*: `pass3_hero.png`
   - **`@CrystalGate`** *(Props / Objects)*: `crystal_shards.png`
3. Save your favorite generated frame from each prompt below into `Accretion_HQ/04_Flow_Targets/` using the exact filename listed, then run `powershell -ExecutionPolicy Bypass -File tools/sync_accretion_hq.ps1` so Antigravity pulls them into `.agents/artifacts/area1_targets/`.

### Prompt 2A — Isometric Football-Field Master Target (`Ingredients`)
Save output as: `Accretion_HQ/04_Flow_Targets/flow_isometric_field_target.png`
```text
High-angle 48-degree telephoto isometric 3/4 ARPG gameplay screenshot (30mm lens, zero fisheye distortion, clean UI-free frame) using @CavernLook, @CreatureCast, and @CrystalGate.

Composition & Scale:
- Tactical top-down isometric view across a navigable spongy iridescent trabecular bone-and-tissue landscape suspended over a deep bioluminescent blue-teal abyss (-18m below).
- Scale creatures in @CreatureCast as human-sized tactical ARPG enemies (~2 meters long relative to a 28m x 16m visible screen slice of a 120m x 64m arena): 3 spiky 8-legged crawling mites patrolling a curved porous trabecular ridge on the left and center, and 2 translucent glowing flagellated microbes swimming across an open abyssal chasm on the right.
- Obstacles & Landmarks: Raised porous trabecular rib walls casting crisp shadows, a narrow arched tissue bridge spanning a dark glowing chasm pit, a destructible jagged iridescent @CrystalGate blockade across a side lane, and 1 pulsing warm-amber and magenta bioluminescent Bio-Anchor Cyst tethered by a thin golden energy filament toward the right edge.
- Player Singularity (left-center): Compact ~2.2m gravitational anomaly with a razor-sharp PITCH-BLACK spherical event horizon core encircled by a tight swirling white-gold and cyan-violet plasma ring and 2 curved glowing pull tethers yanking crystal shards inward. Keep thin-film teal/magenta/violet Fresnel iridescence strictly on curved wet tissue ridges while flat walkable paths stay darker and readable for combat. Out-of-focus dark organic tendrils softly frame only the extreme top corners.
```

### Prompt 2B — Dark-Core Lensing & Bio-Anchor Shader Reference (`Lucid Glass`)
Save output as: `Accretion_HQ/04_Flow_Targets/flow_lucid_glass_vfx_target.png`
```text
Apply Lucid Glass optical refraction and thin-film prism treatment to @CavernLook and @CrystalGate from a 48-degree isometric angle:
- Center focal study: A gravitational singularity whose inner event horizon remains 100% pure pitch-black (#020306) with zero whiteout bloom inside the core, ringed by a sharp Einstein photon halo, optical screen-space background tissue warping, and refractive glass-like shockwave ripples.
- Secondary study: A pulsing translucent Bio-Anchor Cyst and destructible @CrystalGate refracting warm amber subsurface scattering against cool cyan-teal cavern caustics, giving clear shader uniform targets for roughness, clearcoat, Fresnel rim power, and lensing distortion radius.
```

### Prompt 2C — Singularity & Mitotic Boss Silhouette Progression (`Character Arc`)
Save output as: `Accretion_HQ/04_Flow_Targets/flow_character_arc_target.png`
```text
Use Character Arc with @CreatureCast and @CavernLook to generate a 4-stage isometric ARPG entity sheet on dark neutral cavern slate:
1. Stage 1 Player Singularity (2.0m Nascent): Crisp black core, single tight gold-cyan plasma ribbon, 4 orbiting crystal shards.
2. Stage 2 Player Singularity (4.2m Empowered): Larger black core with dual counter-rotating violet-gold accretion rings, sharp Einstein lensing halo, and dense orbital debris ring—never obscuring the black center.
3. Mitotic Guardian Boss Phase 1 (9.0m Intact): Massive multi-nucleated bioluminescent Leviathan organism with armored iridescent carapace plates and glowing twin inner nuclei.
4. Mitotic Guardian Boss Phase 2 (Cleavage at 50% HP): Ruptured outer membrane splitting violently into two 4.5m Mitotic Daughter organisms linked by stretched plasma-cytoplasm strands.
```

---

## Stage 3 — Gemini Notebook: Grounded Interactive Command Center & Balance Lab

**Setup in Gemini Notebook (`notebook.google.com`):**
1. Ensure Google Drive synced `Accretion_HQ/01_Codebase/repomix-accretion-core-and-game.md` and `Accretion_HQ/02_Specs_and_Vault/` (including `2026-12-06-studio-workflow-and-area1-isometric-design.md`).
2. Check **only** `repomix-accretion-core-and-game.md` and the `02_Specs_and_Vault` Markdown files in the left Sources panel (uncheck web release notes during site generation).

### Prompt 3A — Corrected `"Make Me a Site"` Solo-Dev Command Center
```text
Make me a site that turns all selected Accretion sources (`repomix-accretion-core-and-game.md`, `00_Dashboard.md`, `Accretion_2_0_Overhaul_Plan.md`, and `2026-12-06-studio-workflow-and-area1-isometric-design.md`) into an interactive solo-dev Command Center for the Godot 4.7 (`Forward+`) / C# (.NET 8) gravitational ARPG "Accretion."

## Visual Identity & Persistence
- Aesthetic: Deep cosmic-biological telemetry UI (obsidian `#070B12` surfaces, photon-ring amber `#FF8C1A`, Quasar cyan `#38D8FF`, and iridescent magenta `#C850FF` accents, monospace readouts for C# types, file paths, and tick math).
- Top KPI Strip (grounded strictly in attached sources): Active Track (`Area 1 Isometric Stadium Template`), Passing xUnit Tests (`122/122` Debug & Release baseline -> `130+` target), Core Invariant Badge (`60 Hz / 0 B Step() allocs / 0 Godot imports in Accretion.Core`), Scale Mapping (`10 sim units = 1m | 120m x 64m Stadium`), and Overall Track Completion %.
- Persist all checkboxes, slider presets, and playtest notes in `localStorage`, plus header buttons for `Export JSON` and `Copy Obsidian Status Callout`.

## View 1: Two-Track Execution & 4-Gate Command Center
- Track 1 (Studio Pipeline): Clean `main` baseline, v2.34+ `AGENTS.md`/`GEMINI.md`, `sync_accretion_hq.ps1`, Flow Target Lock, and `audit_accretion_invariants.py`.
- Track 2 (Area 1 Isometric "Three-Anchor Breach" Master Template): `CellularStadiumGenerator` (`ArenaRuleset.CampaignStadium`), `BtnLash` + chasm-safe `Phase-Shear Blink`, `0.1x` `4x2` chunked SDF `IsometricStadiumRenderer` + `Area1CreaturePool`, and `Area1ArpgHud` (`1920x1080` & `1280x800` Deck).
- Pinned 4-Gate CLI Panel with copy buttons using exact repo commands (`dotnet build Game/Accretion.sln --nologo -v q`, Debug/Release `dotnet test`, and `C:/Godot/godot_console.exe --path Game --headless -- --smoke`).

## View 2: Area 1 Isometric Football-Field Map & 5-Tier Atlas
- Interactive `120m x 64m` (`[-600, +600] x [-320, +320]` sim units) top-down diagram of Area 1 showing West Spawn Basin, 3 Braided Midfield Lanes (Abyssal Chasms, Bridges, Crystal Gates, and 3 Bio-Anchors), East Containment Seal (`X = +28m`), Mitotic Guardian (`9.0m`), and East Cellular Rift (`X = +48m`), plus tabs for Tiers 2-5 (`ClassicArena` status vs. future Isometric Template port).

## View 3: Live Physics, Chasm & Skill Cooldown Workbench
- Interactive calculators grounded in `Singularity.cs` and `Defs.cs`:
  - Compound stat pipeline: `(Base + sum Flat) * (1 + sum Increased) * prod (1 + More)`.
  - `PullThreshold` & `HorizonRadius = 3.5 * r * (1 + 0.06 * dens)` / `InfluenceRadius = (60 + 25 * r) * ...` converted live into both sim units and human meters (`0.1x`).
  - 5-Slot Campaign Action Bar table using REAL code names: Slot 1 `Gravitational Lash` (`LMB` / `BtnLash = 1 << 7`, `0.45s` / `27t`), Slot 2 `Kinetic Rail Hurl` (`RMB`, `6.0s`), Slot 3 `Phase-Shear Blink` (`Space`, `3.0s`, `18m` reach vs. `<= 14m` chasm crossing), Slot 4 `Singularity Implosion Pulse` (`Q`, `5.0s`), Slot 5 `Relativistic Quasar Lance` (`R`, `20.0s` CD / `1.5s` beam), plus all 16 Mutations and 7 Exotic Cores (`0..6`, including `Hadal Cavitation Core` and `Aegis Rail Conduit Core`).

## View 4: Real Codebase & Active Shader Registry
- Strict two-column map of REAL files from `repomix-accretion-core-and-game.md` (never invent `SimClient.cs`; networking/sim host live in `SimHost.cs`, `Packets.cs`, `SteamNetTransport.cs`).
- Active shader table distinguishing live shaders (`iridescent_tissue.gdshader`, `cavern_volumetrics.gdshader`, `vortex_plasma.gdshader`, `vortex_lensing.gdshader`, `pull_tether.gdshader`, `microbe_biolum.gdshader`, `crystal_shard.gdshader`, `organelle_3d.gdshader`, `terrain_arpg.gdshader`, `orbital_depth.gdshader`, `orbital_matter.gdshader`) from superseded legacy shaders.
```

### Prompt 3B — Gemini Notebook Python Sandbox (Area 1 Pacing & Chasm Tuning)
```text
Use Python in the Secure Cloud Computer against `Singularity.cs`, `Defs.cs`, and `2026-12-06-studio-workflow-and-area1-isometric-design.md` to model a full 4-to-6 minute Area 1 "Three-Anchor Breach" Campaign run across `120m x 64m` (`1200 x 640` sim units):
1. Plot player visual diameter (`2 * HorizonRadius * 0.1` meters), `InfluenceRadius * 0.1` meters, and `MaxSpeed * 0.1` m/s across intra-tier progress `p = 0.0 .. 1.0`, verifying the player starts near ~2.0m and reaches ~4.2m-4.8m before devouring the Mitotic Guardian without exceeding 6m corridor widths.
2. Simulate expected Dark Essence drops from 3 scout mites + 3 Bio-Anchor packs (6 mites, 4 swimmers, 12 crystal shards each) + Mitotic Guardian cleavage, plotting cumulative `Defs.EssenceForLevel(L)` (`50 * (1.28^L - 1) / 0.28`) so the player earns 3-4 non-pausing Mutation Drafts before the boss fight.
3. Output a Markdown tuning table (`Mass`, `MassResistance`, `ArmorPlates`, `EssenceYield`) ready to paste into `CellularStadiumGenerator.cs`.
```

---

## Stage 4 — Tasks in Gemini: Mobile/Voice Capture & Pre-Session Triage

**Away from Desk (`@Google Tasks` voice/chat):** Add quick notes prefixed with `Accretion:` and one tag (`[HUD]`, `[Controls]`, `[Area1]`, `[Shader]`, `[Bug]`). Before starting an Antigravity coding block, run this prompt in **Gemini (Task Mode)**:

```text
@Google Tasks Pull all open tasks prefixed with "Accretion:" and group them into 3 buckets for my next Antigravity session on `Devour_The_Game`:
1. `Accretion.Core` simulation/balance tweaks (`CellularStadiumGenerator.cs`, `Arena.cs`, `GravityWorld.cs`, `Singularity.cs`)
2. Godot Area 1 isometric visuals/shaders (`Game/src/Area1/IsometricStadiumRenderer.cs`, `Area1CreaturePool.cs`, `Game/shaders/beauty_corner/*`)
3. `Area1ArpgHud` & input feel (`Game/src/Area1/Area1ArpgHud.cs`, `GameRoot.cs`)

Output a concise checklist (< 25 lines) ranking quick high-impact playfeel wins first, and flag any item that conflicts with our Area 1 Explicit Non-Goals (no Tiers 2-5 rebuilds yet, no `Packets.cs` or `SaveCodec.cs` wire changes).
```

---

## Stage 5 — Antigravity: Area 1 Isometric Stadium Implementation (`Prompt A` / `Prompt B` Split)

### Model & Effort
- **Surface:** Antigravity App
- **Agent:** Main Agent *(confirm in the App's bottom-left Agent selector so a restricted subagent like `hydrogen-executor` isn't left active)*
- **Primary:**
  - **Prompt A (`Accretion.Core` Stadium & Controls — Tasks 1–2):** Gemini 4 Neon (High) *(or Gemini 4 Carbon (Medium))*
  - **Prompt B (`Game/src/Area1/` Isometric SDF, Rigs, & ARPG HUD — Tasks 3–4):** Gemini 4 Hydrogen (High) *(or Orchestrator (Neon) at Medium/High)*
- **Low-Quota Fallback:**
  - **Prompt A:** Claude Opus 5.5 (Medium)
  - **Prompt B:** Claude Sonnet 5.5 (High)

### Quota & Scope Rationale
Splitting Track 2 across the Core/Presentation boundary assigns deterministic 60 Hz chasm physics, zero-allocation `Step()` math, and 122-test backwards compatibility (**Prompt A**) to **Gemini 4 Neon (High)**, then hands the larger-volume Godot 3D SDF chunking, pooled creature rigs, vector HUD layout, and `--capture-area1` screenshot verification (**Prompt B**) to cheaper **Gemini 4 Hydrogen (High)** once Core contracts are locked and green.

### Prompt A — Core Simulation, Stadium Topology, & 5-Slot Controls (Tasks 1 & 2)
```text
Execute ONLY Task 1 and Task 2 of `docs/superpowers/plans/2026-12-06-area1-isometric-stadium-template-plan.md` using `test-driven-development`. Do NOT touch Task 3 or Task 4 (`Game/src/**` or `Game/shaders/**`).
Spec scope: Read ONLY lines 1-154 of `docs/superpowers/plans/2026-12-06-area1-isometric-stadium-template-plan.md` and Section 6.1-6.3 (lines 103-163) of `docs/superpowers/specs/2026-12-06-studio-workflow-and-area1-isometric-design.md`; skip all other docs and already-loaded `AGENTS.md` / `GEMINI.md`.

Objective:
1. Task 1 (lines 50-101): Implement `CellularStadiumGenerator.Generate(ulong worldSeed)` (`1200 x 640` sim units = `120m x 64m` at `10 sim units = 1m`, `HalfExtents = (600f, 320f)`, `PlayerSpawn = (-480f, 0f)`, 3 Midfield `BioticGenerator` Bio-Anchors, >= 2 `TerrainBridge` chasm spans, >= 2 `DestructibleCrust` crystal gates, East Seal at `X = 280f`, dormant `MitoticLeviathan` at `(440f, 0f)`, and East Rift at `(480f, 0f)`), `BioVisual` constants (`CrawlingMite = 70`, `FlagellateSwimmer = 71`, `CrystalShard = 72`), `ArenaRuleset.CampaignStadium` (keeping `ClassicArena` default!), `Area1Stage`, and `MatchOutcome.VictoryAreaCleared = 4`.
2. Task 2 (lines 102-154): Add `InputCmd.BtnLash = 128` (`1 << 7` in `Defs.cs:157`), `Singularity.LashCooldownTicks` (`27t`), `GravityWorld.StepGravitationalLash`, chasm-safe `ResolveBlinkEndpoint` (crosses `<= 140f` chasms onto walkable deck; clamps mid-chasm landings back to launch cliff edge), `FlagellateSwimmer` chasm flyover exemption, and `CampaignStadium`-scoped skill cooldowns.

Target files:
- Create: `Game/Accretion.Core/World/CellularStadiumGenerator.cs`, `Game/Accretion.Tests/World/CellularStadiumTests.cs`, `Game/Accretion.Tests/Rpg/CampaignControlsAndChasmTests.cs`
- Modify: `Game/Accretion.Core/World/VoronoiTissueGenerator.cs:15-26`, `Game/Accretion.Core/Rpg/Defs.cs:155-163`, `Game/Accretion.Core/Rpg/Singularity.cs:31-40,305-325`, `Game/Accretion.Core/Physics/GravityWorld.cs`, `Game/Accretion.Core/Rpg/Arena.cs`, `Game/Accretion.Core/Sim/SimHost.cs`
Out of scope (NEVER edit): `Game/Accretion.Core/Net/Packets.cs`, `Game/Accretion.Core/Save/SaveCodec.cs`, `ScaleTiers.WorldExtent`, `Defs.SkillSlots`, `Game/src/**`, `Game/shaders/**`, `Game/scenes/**`.

Verification (run fresh after final edit; apply `verification-before-completion`):
- `dotnet build Game/Accretion.sln --nologo -v q` (0 warnings, 0 errors)
- `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m` (all 122 existing + new Stadium/Controls tests PASS)
- `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m` (confirm `CampaignStadium_Step_Allocates_Zero_Bytes_Per_Tick` and `Step_Allocates_Zero_Bytes_Per_Frame` PASS)
- `C:/Godot/godot_console.exe --path Game --headless -- --smoke` (`SMOKE OK`)
Escalation: STOP after 2 consecutive failures on the same verification gate and escalate to `neon-architect` / Gemini 4 Neon with exact commands and verbatim stderr.
```

### Prompt B — Godot Isometric `0.1x` SDF Cavern, Pooled Rigs, & `Area1ArpgHud` (Tasks 3 & 4)
```text
Execute Task 3 and Task 4 of `docs/superpowers/plans/2026-12-06-area1-isometric-stadium-template-plan.md`.
Spec scope: Read ONLY lines 13-48 and lines 155-256 of `docs/superpowers/plans/2026-12-06-area1-isometric-stadium-template-plan.md`, plus reference patterns in `Game/src/BeautyCorner/OrganicCavernBuilder.cs` (lines 1-120), `Game/src/BeautyCorner/BeautyMicrobeRig.cs` (lines 1-120), and `Game/src/BeautyCorner/BeautyArpgHud.cs` (lines 1-130); skip already-loaded `AGENTS.md` / `GEMINI.md`.

Locked Prompt A Core Contracts (consume as-is; do NOT modify `Game/Accretion.Core/**`):
- `ArenaRuleset.CampaignStadium`, `Arena.Stage` (`BreachAnchors`, `HeartUnlocked`, `RiftOpen`, `Cleared`), `Arena.BioAnchorsRemaining`, `MatchOutcome.VictoryAreaCleared`
- `GravityWorld.StadiumMap` (`HalfExtents = (600f, 320f)` -> `[-60m, +60m] x [-32m, +32m]` at `0.1f` Godot scale, `EastSealWallIndex`, `RiftCenter = (480f, 0f)`, `BridgeSplines`)
- `BioVisual.CrawlingMite = 70`, `FlagellateSwimmer = 71`, `CrystalShard = 72`, `BioticGenerator = 68`, `MitoticLeviathan = 201`, `MitoticDaughter = 202`
- `InputCmd.BtnLash = 128` (`LMB` / `RT`), `Singularity.LashCooldownTicks` (`27t`)

Objective:
1. Task 3 (lines 155-201): Clamp inner `r < 0.24` alpha in `Game/shaders/beauty_corner/vortex_plasma.gdshader` so the black event horizon core never washes out; build `Game/src/Area1/IsometricStadiumRenderer.cs` (`4 x 2` chunked SDF trabecular deck + ribs, `Y = -18m` abyss volumetrics, foreground corner tendrils, `BarrierRevision`-driven Crystal Gate & East Seal fracture, 3 Bio-Anchor tether arcs, East Rift portal) and `Game/src/Area1/Area1CreaturePool.cs` (zero-alloc pooled ~2.0m 8-legged mites, ~2.2m flagellated swimmers, ~3.8m Bio-Anchors, ~9.0m Mitotic Guardian + Daughters); integrate cleanly into `ArenaView.cs` with full reset in `Init(SimHost)`.
2. Task 4 (lines 202-256): Build `Game/src/Area1/Area1ArpgHud.cs` bound to `SimHost` (Bottom-Left `Core Stability` + `Dark Essence` split globe + 5-slot `LMB/RMB/Space/Q/R` & Deck/Xbox glyph hotbar, Top-Center Objective + Target Health bar, Top-Left Cores + non-pausing `1/2/3` Draft Toast, Top-Right `1.85:1` rectangular `120m x 64m` minimap, radially offset combat numbers, and `"AREA 1 CLEARED — CELLULAR RIFT BREACHED"` overlay). Wire `GameRoot.cs` & `TitleAndLobbyOverlay.cs` (`CampaignStadium` default campaign launch, `-48°` pitch / `-12°` yaw / `30°` FOV camera at `52m` base distance, `WASD`/Stick + Cursor aim + `BtnLash`, and `--capture-area1` / `--capture-area1-deck` CLI screenshot flags).

Out of scope: Do NOT modify `Game/Accretion.Core/**`, `Game/Accretion.Tests/**`, `Game/project.godot`, or break `Game/scenes/BeautyCorner.tscn`.

Verification & Visual Diff (run fresh after final edit; apply `verification-before-completion`):
1. `dotnet build Game/Accretion.sln --nologo -v q`
2. `C:/Godot/godot_console.exe --path Game -- --capture-area1` and `C:/Godot/godot_console.exe --path Game -- --capture-area1-deck` (launch WITHOUT `--headless` so Vulkan renders real shaded frames).
3. Inspect `.agents/artifacts/area1_captures/*.png` via `read_file` against `.agents/artifacts/area1_targets/flow_*.png` (falling back to `.agents/artifacts/beauty_corner/pass2_lookdev_vfx.png` and `pass3_hero.png` if `flow_*.png` files are not present). Iterate up to 2 polish passes if core blackout, creature scale, or `1280x800` HUD non-overlap fails.
4. Run `powershell -ExecutionPolicy Bypass -File .agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1` and `C:/Godot/godot_console.exe --path Game res://scenes/BeautyCorner.tscn -- --capture-pass3`.
5. Write `.agents/artifacts/walkthroughs/area1-isometric-stadium-template.md` and run `powershell -ExecutionPolicy Bypass -File tools/sync_accretion_hq.ps1` to push the updated codebase to `Accretion_HQ`.
Escalation: STOP after 2 consecutive failures on the same verification gate and escalate to `neon-architect` / Gemini 4 Neon with exact commands and verbatim stderr.
```

---

## Stage 6 — Antigravity: Post-Sprint `/run-workflow` Invariant Audit & Auto-Fix

### Model & Effort
- **Surface:** Antigravity CLI (`agy`) *(recommended for live `Ctrl+O` workflow phase-tree monitoring and headless post-sprint execution: `agy` from repo root — or run directly in `Antigravity App`)*
- **Agent:** Main Agent
- **Primary:** Gemini 4 Hydrogen (Low) *(script pins child `research` auditors to `flash` and isolated worktree `Fixers` to `pro`)*
- **Low-Quota Fallback:** Claude Sonnet 5.5 (Low)

### Quota & Scope Rationale
The parent session only invokes `tools/workflows/audit_accretion_invariants.py` and summarizes structured JSON verdicts while the workflow script itself routes parallel read-only file audits to `flash` and reserves `pro` strictly for files with confirmed violations—keeping single-tier parent overhead minimal on **Gemini 4 Hydrogen (Low)**.

### Copy-Paste Prompt
```text
/run-workflow
Execute the saved Accretion invariant workflow script at `c:/Users/User/Desktop/Devour_The_Game/tools/workflows/audit_accretion_invariants.py` via `run_workflow(ScriptPath="c:/Users/User/Desktop/Devour_The_Game/tools/workflows/audit_accretion_invariants.py", Description="Audit Accretion zero-alloc, determinism, Core purity, and 4-step gate")`; skip reading `AGENTS.md` / `GEMINI.md` or scanning source files manually in the parent turn.

After the workflow finishes:
1. Present the Markdown verdict table (files audited, any High/Medium findings, isolated worktree branch names if Phase 3 spawned Fixers, and all 4 gate results).
2. Do NOT merge any Phase 3 worktree branches automatically (Mandatory Human Checkpoint #5)—list the exact `git diff main..<branch>` inspect command for review first.
```

---

## Stage 7 — Antigravity: Fast Post-Playtest HUD, Camera, & Feel Tweak Template

### Model & Effort
- **Surface:** Antigravity App
- **Agent:** Main Agent
- **Primary:** Gemini 4 Hydrogen (Medium)
- **Low-Quota Fallback:** Claude Sonnet 5.5 (Medium)

### Quota & Scope Rationale
Localized HUD layout, camera distance/angle, and visual polish tweaks stay strictly inside `Game/src/Area1/` and `Game/shaders/beauty_corner/` within a single cognitive tier, making **Gemini 4 Hydrogen (Medium)** fast and quota-cheap without touching `Accretion.Core`.

### Copy-Paste Prompt
```text
Apply these playtest UI / camera / feel tweaks to the Area 1 Isometric Stadium presentation layer:
1. <tweak-1: e.g., adjust camera zoom / HUD widget size / tether brightness>
2. <tweak-2: paste triaged item from Stage 4 @Google Tasks>

Read scope: Inspect ONLY the specific file(s) touched among `Game/src/Area1/Area1ArpgHud.cs`, `Game/src/Area1/IsometricStadiumRenderer.cs`, `Game/src/Area1/Area1CreaturePool.cs`, and `Game/src/GameRoot.cs`; skip `Game/Accretion.Core/**` and already-loaded `AGENTS.md` / `GEMINI.md`.
Out of scope: Do NOT modify `Game/Accretion.Core/**`, `Packets.cs`, `SaveCodec.cs`, or `Game/project.godot`. Keep `_Process` / `_Draw` zero-allocation.

Verification (run fresh after final edit; apply `verification-before-completion`):
- `dotnet build Game/Accretion.sln --nologo -v q`
- `C:/Godot/godot_console.exe --path Game -- --capture-area1` and `C:/Godot/godot_console.exe --path Game -- --capture-area1-deck`
- Inspect updated `.agents/artifacts/area1_captures/*.png` via `read_file` to confirm the visual tweak landed cleanly with zero HUD clipping at `1920x1080` and `1280x800`.
- `C:/Godot/godot_console.exe --path Game --headless -- --smoke` (`SMOKE OK`)
Escalation: STOP after 2 consecutive failures on the same gate and escalate to `neon-architect` / Gemini 4 Neon with verbatim stderr.
```
