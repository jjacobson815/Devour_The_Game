# Accretion Studio Pipeline & Area 1 Isometric Master Template — Design Specification

**Date:** 2026-12-06
**Status:** Draft (Pending Human Partner Approval)
**Scope:** Two-Track Project — (1) Closed-Loop Google AI Studio Pipeline (`Repo ↔ Google Drive ↔ Gemini Notebook ↔ Google Flow ↔ Tasks ↔ Antigravity`) and (2) Area 1 ("Microscopic Cellular Matrix") Isometric Football-Field Master Template on Authoritative `Accretion.Core`.

---

## 1. Intent & Why

Solo development on *Accretion* has two bottlenecks:
1. **Fragmented Tooling & Context Drift:** External planning in Gemini / Gemini Notebook had no live ground-truth connection to the C# codebase, causing hallucinated file paths (`SimClient.cs`), outdated shader/skill names, unmounted Google Drive paths, and worktree collisions against an uncommitted working tree.
2. **Visual Sandbox vs. Real Gameplay Gap:** The Dec 2 `BeautyCorner.tscn` vertical slice nailed the target electron-microscope aesthetic (thin-film iridescent porous trabecular tissue, articulated mites and flagellated swimmers, violent plasma singularity with pull tethers, and 4-cluster ARPG HUD), but sits in a tiny `20m × 11m` side-on (`8.6°` tilt) showcase disconnected from `Accretion.Core`. Meanwhile, playable Area 1 (`Main.tscn`) still renders boxy Voronoi beams, debug rings, and a placeholder sci-fi HUD over a zoomed-out `2400 × 2400` grid with no clear spatial push or win condition.

This design locks the **closed-loop studio workflow** first so every external tool stays grounded in real repo state, then promotes `BeautyCorner`'s exact art kit, creature rigs, and ARPG HUD onto an **isometric football-field (`120m × 64m`) obstacle landscape** running natively on deterministic 60 Hz `Accretion.Core` with an unmistakable **Three-Anchor Breach** win condition—establishing Area 1 as the reusable blueprint for Areas 2–5.

---

## 2. Goals, Non-Goals, and Anti-Goals

### Goals
- **Clean Git & Rule Baseline:** Commit the 70+ dirty M5 + Beauty Corner files onto a verified `main` checkpoint and align `AGENTS.md` / `GEMINI.md` with current v2.34+ models (`Neon`, `Carbon`, `Hydrogen`, `Claude 5.5` fallback) and `forward_plus` rendering so Git worktrees (`workspace="branch"`) and Orchestrator runs work cleanly.
- **Automated Context Sync (`Accretion_HQ`):** Ship a one-command PowerShell sync script (`tools/sync_accretion_hq.ps1`) + `repomix.config.json` that mounts/verifies Google Drive (`DriveFS`), packs source-only C#/GLSL (`< 2 MB`, excluding binary PNGs/builds), and mirrors `vault/` docs + `BeautyCorner` reference renders into `Accretion_HQ/` for Gemini Notebook and Google Flow.
- **Visual Target Lock via Google Flow:** Use existing repo renders and textures as **Google Flow Ingredients** (`@AssetName`) + **Lucid Glass** + **Character Arc** to generate canonical `48°` isometric Area 1 target frames stored in `.agents/artifacts/area1_targets/`, audited side-by-side by Antigravity after every Godot `--capture-area1` pass.
- **Reusable Invariant Automation (`/run-workflow`):** Ship a repo-accurate `tools/workflows/audit_accretion_invariants.py` dynamic workflow script verifying zero-allocation hot paths, determinism, Core boundary purity, and the 4-step `godot_console.exe` verification gate.
- **Isometric Football-Field Area 1 (`120m × 64m`):** Transform Area 1 into a `48°` pitch / `30°` telephoto isometric landscape (`10 sim units = 1 meter` -> `X ∈ [-600, +600]`, `Y ∈ [-320, +320]`, framing `~28m × 16m` per screen) populated with `~2.0m` person-sized crawling mites and flagellated swimmers, trabecular obstacle lanes, abyssal chasms, and destructible crystal-membrane gates.
- **Clear "Three-Anchor Breach" Win Condition:** Structure Area 1 West-to-East: rupture **3 Midfield Bio-Anchors** to drop the East containment membrane, awaken and devour the `~9m` **Mitotic Guardian**, and breach the Area 1 Rift (tracked live at Top-Center HUD).
- **Authoritative ARPG Controls & HUD:** Wire tactile edge-triggered Twin-Stick / ARPG controls (`WASD` inertial drift + cursor aim, `LMB` Tether Pull, `RMB` Kinetic Hurl, `Space` Phase-Blink across narrow chasms, `Q` Implosion Pulse, `R` Quasar Lance, `1/2/3` non-pausing Mutation Drafts) and bind `BeautyArpgHud` directly to `SimHost` state (`1920×1080` & `1280×800` Steam Deck safe).

### Non-Goals (Out of Scope for This Plan)
- Implementing Areas 2–5 isometric level rebuilds (Tiers 2–3 keep their existing generators and tests passing untouched while Area 1 locks the template).
- Modifying `SaveCodec.cs` binary format or `Packets.cs` network wire layouts (Mandatory Human Checkpoints #1 and #2 remain untouched).
- Full Steam trailer assembly in Flow Agent (reserved until Area 1 gameplay capture is complete).

### Anti-Goals (Failure Even If It Compiles)
- Building another disconnected Godot-only showcase scene that duplicates combat/health math outside `Accretion.Core`.
- Zooming the camera back out to abstract dots where mites no longer read as person-sized (`~2m`) creatures.
- Packing `30+ MB` of screenshots or `.godot/` cache into `repomix-output.md` and polluting Gemini Notebook's context window.
- Blinding white vortex bloom washing out the black event horizon or making combat numbers unreadable.

---

## 3. Hard Constraints

1. **Pure-C# Deterministic Core:** Zero `using Godot;` inside `Game/Accretion.Core/`. All physics/combat/objective state uses `DetRng` and fixed 60 Hz ticks.
2. **Zero Per-Tick / Per-Frame Heap Allocations:** `PhysicsTests.Step_Allocates_Zero_Bytes_Per_Frame` (`0 B` in `GravityWorld.Step()` / `SimHost.Step()`) and zero per-frame `new`, LINQ, closures, or string formatting in Godot `_Process` / `_PhysicsProcess` / `_Draw`.
3. **Existing Test & Tier Compatibility:** `ScaleTiers.WorldExtent = 1200f` remains unchanged globally so all `122/122` existing Debug/Release xUnit tests across Tiers 1–3 continue passing; Area 1's rectangular `[-600, +600] × [-320, +320]` stadium bounds live cleanly on Area 1's `CellularStadiumMap` / `BiomeTopology`.
4. **SimHost Cache Discipline:** `ArenaView`, creature rig pools, and `BeautyArpgHud` must reset all cached references cleanly on `GameRoot.StartNewRun()` and `TryLoadSession()`.
5. **Preserve Benchmark:** `Game/scenes/BeautyCorner.tscn` and `Game/src/BeautyCorner/*` stay intact (or refactored cleanly without breaking `--capture-pass3`) as a visual regression baseline.
6. **Mandatory 4-Step Gate:** Every code phase must pass `dotnet build Game/Accretion.sln`, Debug `dotnet test`, Release `dotnet test`, and `C:/Godot/godot_console.exe --path Game --headless -- --smoke` (`SMOKE OK`), plus non-headless Vulkan `--capture-area1` visual inspection against Flow target frames.

---

## 4. Approaches Considered

1. **Approach 1 (Selected — "Three-Anchor Breach" on Authoritative `Accretion.Core`):** West-to-East `120m × 64m` stadium push (`Spawn Basin -> 3 Midfield Bio-Anchors + Chasm/Crystal Obstacles -> East Containment Seal -> Mitotic Guardian -> Rift Breach`) driven by `Accretion.Core` (`Prompt A`) and rendered via an isometric port of the `BeautyCorner` SDF cavern, creature rigs, and ARPG HUD in `Main.tscn` (`Prompt B`). Chosen because it delivers *Diablo/Hades*-style forward momentum, gives obstacles tactical purpose, and locks the real deterministic engine template once.
2. **Approach 2 (Rejected — "Critical Mass Extraction" Open Arena):** Looping `120m × 64m` arena filling a `0–100%` bar to spawn a midfield boss. Rejected because it reduces obstacles to kiting pillars rather than territory to breach.
3. **Approach 3 (Rejected — Isometric Spike Inside Standalone `BeautyCorner.tscn`):** Building the `120m × 64m` level in Godot-only scripts first. Rejected because it violates the Core/Presentation boundary and creates throwaway combat code incompatible with Mutation Drafts, saves, and Tiers 2–5.

---

## 5. Track 1 Design — Closed-Loop Google AI Studio Pipeline

### 5.1 Repository Baseline & Rule Hygiene
- Create a clean Git checkpoint commit on `main` capturing completed Milestone 5 + `BeautyCorner` (`122/122` tests green) before any `workspace="branch"` workflow executes.
- Update `AGENTS.md` and `GEMINI.md` to remove retired `Gemini 4 Argon` / `Gemini 3.8 Flash` references and expired quota dates, align routing to `Orchestrator (Neon)`, `Gemini 4 Carbon`, `Gemini 4 Neon`, `Gemini 4 Hydrogen`, and `Claude Opus/Sonnet 5.5` fallback, and record `forward_plus` as the active `project.godot` renderer.

### 5.2 Google Drive `Accretion_HQ` Live Context Bus (`tools/sync_accretion_hq.ps1`)
- Auto-detects mounted Google Drive (`DriveFS`, launching `C:/Program Files/Google/Drive File Stream/.../GoogleDriveFS.exe` or falling back to a configurable `$env:ACCRETION_HQ_DIR` staging path until Drive mounts).
- Runs `npx repomix --config repomix.config.json` packing **only** `Game/Accretion.Core/**/*.cs`, `Game/src/**/*.cs`, `Game/shaders/**/*.gdshader`, and `Game/Accretion.Tests/**/*.cs` (excluding `*.png`, `*.uid`, `*.import`, `bin/`, `obj/`, `.godot/`) into `Accretion_HQ/01_Codebase/repomix-accretion-core-and-game.md`.
- Mirrors `vault/*.md` + `docs/superpowers/specs/*.md` into `Accretion_HQ/02_Specs_and_Vault/`, exports key `BeautyCorner` renders + `Game/assets/tier1/` sheets into `Accretion_HQ/03_Flow_Ingredients/`, and pulls any new Flow target frames from `Accretion_HQ/04_Flow_Targets/` back into `.agents/artifacts/area1_targets/`.

### 5.3 Google Flow Asset-to-Target Alignment Loop
Google Flow supports uploading existing project visuals as **Ingredients** (`@AssetName`) categorized as **Environments/Styles**, **Subjects/Characters**, and **Props/Objects**:
1. **Upload Repo Ingredients to Flow (`Accretion_HQ/03_Flow_Ingredients/`):**
   - `@CavernLook` *(Style/Environment)*: `.agents/artifacts/beauty_corner/pass2_lookdev_vfx.png` + `Game/assets/tier1/terrain/trabecular_iridescent_albedo.png`
   - `@CreatureCast` *(Subjects)*: `.agents/artifacts/beauty_corner/pass3_hero.png` (`8-legged spiky mites` + `translucent flagellated swimmers`)
   - `@CrystalGate` *(Props)*: `Game/assets/tier1/entities/crystal_shards.png`
2. **Generate 3 Canonical Alignment Targets in Flow:**
   - **Target A — Isometric Field Master Shot (`Ingredients`):** Prompt `@CavernLook`, `@CreatureCast`, and `@CrystalGate` from a `48°` high-angle telephoto isometric ARPG camera showing walkable iridescent trabecular bridges, glowing blue-teal chasm drop-offs, a crystal-membrane gate, a glowing amber-magenta **Bio-Anchor Cyst**, and person-sized mites/swimmers around a dark-centered white-gold singularity vortex -> save as `.agents/artifacts/area1_targets/flow_isometric_field_target.png`.
   - **Target B — Lensing & Bio-Anchor Shader Reference (`Lucid Glass`):** Feed `@CavernLook` + `@CrystalGate` through **Lucid Glass** to lock optical refraction, photon-ring contrast (keeping the center event horizon pitch-black, fixing `BeautyCorner`'s whiteout center), and Bio-Anchor tether glow -> save as `flow_lucid_glass_vfx_target.png`.
   - **Target C — Singularity & Boss Silhouette Progression (`Character Arc`):** Feed `@CreatureCast` / vortex into **Character Arc** to visualize clear silhouette evolution from `2.0m` Nascent Vortex -> `4.5m` Mature Singularity, plus intact vs. ruptured **Mitotic Guardian** phases -> save as `flow_character_arc_target.png`.
3. **Closed-Loop Antigravity Audit (With Fallback Safety — `Builder's Call`):** Between Track 1 and Track 2 visual passes, the human partner runs the Flow prompts and `tools/sync_accretion_hq.ps1` pulls `flow_*.png` into `.agents/artifacts/area1_targets/`. Every Godot visual pass (`--capture-area1`) saves rendered screenshots to `.agents/artifacts/area1_captures/` and inspects them side-by-side via `read_file` against `.agents/artifacts/area1_targets/flow_*.png`—automatically falling back to `.agents/artifacts/beauty_corner/pass2_lookdev_vfx.png` and `pass3_hero.png` if any `flow_*.png` has not yet been dropped in so execution never deadlocks.

### 5.4 Gemini Notebook, Tasks & `/run-workflow`
- **Gemini Notebook ("Make Me a Site"):** Updated prompt grounded in real `Defs.cs` skill/core names, `122+` test count, active `organelle_3d` / `iridescent_tissue` / `orbital_*` shaders, and the Area 1 Isometric Milestone tracker.
- **Tasks in Gemini:** Lightweight capture queue (`@Google Tasks`) tagged `[HUD]`, `[Controls]`, `[Area1-Feel]`, or `[Bug]` triaged into discrete Antigravity phase prompts at the start of a coding session.
- **Antigravity `/run-workflow` (`tools/workflows/audit_accretion_invariants.py`):** Valid Python dynamic workflow using `phase()`, `parallel()`, `type_name="research"` (`model="flash"`) for discovery/audits across real `Accretion.Core` + `Game/src` files (no `SimClient.cs`), `workspace="branch"` (`model="pro"`) for isolated fixes once `main` is clean, and `C:/Godot/godot_console.exe --path Game --headless -- --smoke` for Gate 4.

---

## 6. Track 2 Design — Area 1 Isometric "Three-Anchor Breach" Master Template

### 6.1 Unified Spatial Scale & Isometric Camera Math (`Builder's Call`)
`Singularity.cs` already computes `HorizonRadius = 3.5f * r` (`~4.4` sim units at spawn) and `InfluenceRadius = 60f + 25f * r` (`~91.5` sim units). Mapping **`10 sim units = 1 human meter`** aligns existing physics math with the football-field vision with zero `Singularity.cs` formula breakage:
- **2D Sim Plane to 3D Godot Mapping:** Sim `(X, Y)` maps to Godot `(X * 0.1f, HeightY, Y * 0.1f)` in meters (`1 Godot unit = 1 meter = 10 sim units`), matching `BeautyCorner`'s shader world-scale directly!
- **Arena Bounds ("Football Field"):** `120m × 64m` (`X_sim ∈ [-600f, +600f]`, `Y_sim ∈ [-320f, +320f]`; `X_3d ∈ [-60m, +60m]`, `Z_3d ∈ [-32m, +32m]`), fitting cleanly inside `ScaleTiers.WorldExtent = 1200f`.
- **Entity Sizes:**
  - Player Singularity: starts `~2.0m` visual diameter (`r = 1.26`), grows to `~4.5m` (`r ≈ 4.0–5.0` at Area 1 completion; `Builder's Call`: clamp visual vortex mesh scale smoothly so it stays grounded in the corridors rather than swallowing the screen).
  - Crawling Mites (`~2.0m` carapace+legs) & Flagellated Swimmers (`~2.2m` body+flagella): person-sized tactical enemies.
  - Midfield Bio-Anchor Cysts (`~3.8m` pulsing anchored structures) & Destructible Crystal Gates (`~6m` wide barrier spans).
  - East End-Zone Boss (**Mitotic Guardian**): `~9.0m` multi-nucleated biomechanoid organism.
- **Isometric Camera Rig (`Main.tscn` / `GameRoot.cs` Area 1 Preset):**
  - Pitch: `-48°` on X, slight `-12°` Y yaw (`Builder's Call`: subtle diagonal yaw gives stronger 3D wall relief on trabecular bridges than dead-flat `0°` yaw while keeping West-to-East intuition clear), `FOV = 30°` telephoto perspective.
  - Default framing height shows `~28m × 16m` (`280 × 160` sim units) per viewport (`~4.3` screens wide × `4.0` screens tall across the `120m × 64m` field), with smooth damped follow + subtle mousewheel tactical zoom (`22m` close inspect to `36m` wide combat view).

### 6.2 Stadium Layout, Obstacles & Creature Ecology (`CellularStadiumGenerator.cs`)
To keep all `122/122` existing unit tests and Classic Rival Arena mode (`new Arena(1, seed)`) untouched (`Builder's Call`), `Arena` introduces `public enum ArenaRuleset : byte { ClassicArena = 0, CampaignStadium = 1 }` (`ClassicArena` remains the default constructor argument; `Main.tscn` New Campaign Run launches `CampaignStadium` with `RivalCount = 0`).

Deterministic seed-driven generator in `Game/Accretion.Core/World/CellularStadiumGenerator.cs` producing `CellularStadiumMap` + `BiomeTopology` when `Ruleset == ArenaRuleset.CampaignStadium` in Tier 1:
1. **West End Zone (`X ∈ [-60m, -32m]` — Spawn Basin):** Enclosed trabecular terrace with `0` abyss holes, dense crystal-nutrient clusters, and 2–3 lone scout mites so the player learns movement, Tether Pull, and Kinetic Hurl safely in the first 15 seconds.
2. **Midfield (`X ∈ [-32m, +28m]` — Three Braided Lanes):**
   - **North High Ridge**, **Center Fenestrated Bridge**, and **South Sunken Arch** separated by **Abyssal Chasms** (`HazardZone` / impassable pit to walking units and non-blinking player; Flagellated Swimmers can cross chasms freely, while Crawling Mites and the player route over bridges or `Space` Phase-Blink across narrow `<= 14m` gaps) and **Porous Trabecular Rib Walls** (`WallKind.SolidBasalt` blocking line-of-sight and movement).
   - **Destructible Crystal-Membrane Gates (`WallKind.DestructibleCrust`):** Span key lane shortcuts; shattered by **Kinetic Rail Hurl (`RMB`)**, **Quasar Lance (`R`)**, or high-speed ramming (`TriggerCavitationDash`), bursting into consumable crystal shards.
   - **3 Bioluminescent Bio-Anchors (`BodyClass.Tethered` / dedicated `ObjectiveAnchor` flag, `VisualType = BioVisual.BioticGenerator`):** Positioned one each in North Pocket, Center Crossroads, and South Grotto, guarded by mixed Mite + Swimmer packs. Each intact Bio-Anchor projects a visible golden-magenta tether beam feeding the **East Containment Seal** (`SemiPermeableGate` / indestructible shield wall at `X = +28m`).
3. **East End Zone (`X ∈ [+28m, +60m]` — The Heart Sanctum & Win Condition):**
   - **Phase 1 (`BioAnchorsRemaining > 0`):** East Containment Seal blocks entry at `X = +28m`. Destroying/devouring each Bio-Anchor triggers a distinct audio/screen pulse, updates Top-Center HUD (`Rupture Bio-Anchors: 1/3 -> 2/3 -> 3/3`), and dims one seal tether.
   - **Phase 2 (`BioAnchorsRemaining == 0` -> Boss Awakening):** At `3/3`, the East Containment Seal shatters (`BarrierRevision++`) and awakens the **Mitotic Guardian (`~9m` Apex)** in the Heart Sanctum (`X = +44m, Z = 0m`). At `50%` integrity, it cleaves off two aggressive `~4.5m` **Mitotic Daughters** + swimmer reinforcements.
   - **Phase 3 (Clear Win Condition — Rift Breach):** Devouring the Mitotic Guardian's core spawns/opens the **Cellular Rift Portal** at `X = +48m` (`Area1Stage.RiftOpen`). Entering the Rift (`dist <= 4.5m` / `45` sim units) triggers `MatchOutcome.VictoryAreaCleared` (`Area1Stage.Cleared`) and presents a crisp **"AREA 1 CLEARED — CELLULAR RIFT BREACHED"** Run Victory Summary (`Builder's Call`: cleanly concludes the Campaign vertical slice rather than transitioning into un-ported 1.0 Tier 2; Tier 1->2 live ascension hooks onto this exact Rift trigger once Area 2 adopts the isometric template).

### 6.3 Active ARPG Controls & Combat Feel (`InputCmd`, `Arena.cs`, `GameRoot.cs`)
- **Movement & Aiming (`Builder's Call` — Hybrid Twin-Stick + Optional LMB Move):**
  - Default **WASD / Left Stick** moves with crisp responsive low-end acceleration + subtle mass inertia; **Mouse Cursor / Right Stick** aims skills and highlights hovered targets (`Target Health` locks onto hovered/attacked elite, anchor, or boss). *(Holding Shift+LMB or toggling "Click-to-Move" in settings remains supported via `GameRoot`.)*
  - **Edge-Triggered Casts (`JustPressed`):** Fix `Arena.cs` so holding skill buttons no longer auto-fires cooldowns on tick `0`.
- **5-Slot Action Mapping (Wire-Safe `Defs.SkillSlots = 4` + Primary Lash Bit — `Builder's Call`):**
  To preserve `Defs.SkillSlots == 4`, `Packets.cs` (`Mandatory Human Checkpoint #2`), and all `122/122` existing `RpgTests` assertions untouched, `LMB` Gravitational Lash binds to `InputCmd.BtnLash = 1 << 7` (inside the existing 16-bit `ushort Buttons` mask, avoiding `BtnDraft1..3` on bits `4..6`) with `LashCooldownTicks` on `Singularity`, while Slots `2..5` map to `Defs.SkillId` `0..3` (with Campaign-mode timing tuning scoped to `ArenaRuleset.CampaignStadium`):
  1. **Slot 1 (`LMB` / `RT` — `BtnLash`: Gravitational Lash / Tether Pull):** Short-cooldown (`0.45s` / `27t`) focused directional pull tether (`pull_tether.gdshader`) that yanks targeted mites/shards into your orbital capture band and strips outer chitin.
  2. **Slot 2 (`RMB` / `LT` — `SkillId.AccretionRailSlingshot` ["Kinetic Rail Hurl"]):** Launches captured orbital shards/debris along aim as high-velocity ballistic slugs that shatter **Crystal Gates**, strip Bio-Anchor/Boss armor, and knock back mites.
  3. **Slot 3 (`Space` / `RB` — `SkillId.WarpBlink` ["Phase-Shear Blink"]):** Directional `18m` (`180` sim units) phase dash (`3.0s` CD) that **clears narrow Abyssal Chasms** and dodges boss cleaves (`12`-tick Phase Parry).
  4. **Slot 4 (`Q` / `LB` — `SkillId.GravitationalSurge` ["Singularity Implosion Pulse"]):** Collapses orbiting debris (`5.0s` CD in Campaign) for burst Core Stability recovery + radial shockwave knockback.
  5. **Slot 5 (`R` / `Y` — `SkillId.QuasarJetBeam` ["Relativistic Quasar Lance"]):** Sweeping `1.5s` plasma beam (`20.0s` CD in Campaign) dealing heavy thermal shear to Bio-Anchors, Crystal Gates, and the Mitotic Guardian.
- **Singularity Visual Readability Fix:** Clamp `vortex_plasma.gdshader` inner radial alpha so the center event horizon stays **crisp pitch-black** (fixing the whiteout center seen in `BeautyCorner`), and anchor floating damage numbers (`-540`, `CRITICAL!`, `ANCHOR RUPTURED!`) radially outside the bright core rim.

### 6.4 Unified ARPG HUD (`Area1ArpgHud` / Promoted `BeautyArpgHud`)
Replaces legacy `HudOverlay` widgets during Area 1 play while keeping zero per-frame allocations (`1920×1080` desktop & `1280×800` Steam Deck safe):
1. **Bottom-Left Split Globe + 5-Slot Hotbar:**
   - **Left Crimson-Amber Half = Core Stability (HP):** Maps to `Singularity` horizon integrity above `CriticalMassFloor` (shedding mass from hits visibly drains it; devouring matter restores it).
   - **Right Quasar-Cyan Half = Dark Essence / Surge Fuel:** Maps to active essence/orbital charge + slim **Mutation Level XP Bar** directly above the 5-slot gravitational icon hotbar (`LMB`, `RMB`, `Space`, `Q`, `R` — switching dynamically to Xbox/Deck glyphs when a controller is active).
2. **Top-Center Objective Banner + Target/Boss Frame:**
   - Persistent crisp objective pill: `OBJECTIVE: Rupture Bio-Anchors (1/3)` -> `OBJECTIVE: Breach Heart Sanctum & Devour Mitotic Guardian` -> `RIFT OPEN — Enter Rift to Ascend`.
   - Below it: locked `Target Health` bar (showing Mite/Swimmer/Bio-Anchor/Mitotic Guardian name, HP, armor pips, and status icons).
3. **Top-Left Passive / Exotic Core & Non-Pausing Draft Drawer:**
   - Compact socketed Exotic Core / Synergy badges, expanding cleanly on level-up into the non-pausing `1 / 2 / 3` (`D-Pad Left/Up/Right`) 3-card **Mutation Draft** toast without blocking center-screen combat.
4. **Top-Right Stadium Minimap (`120m × 64m` Rectangular Aspect):**
   - Widescreen `~1.85:1` rectangular frame matching the football field's `120m × 64m` proportions—rendering trabecular bridge contours, dark chasm pits, pulsing gold diamonds for remaining **Bio-Anchors**, cyan Crystal Gates, color-coded Mite/Swimmer dots, and the East Sanctum Boss icon.

---

## 7. Builder's Calls vs. Left to Implementer

### Explicit Builder's Calls (Check These During Review)
1. **Coordinate Scale (`10 sim units = 1 meter`):** Keeps all `Singularity.cs` radii/forces and all `122` existing unit tests intact while giving `Main.tscn` Area 1 exact `120m × 64m` (`[-600, +600] × [-320, +320]`) football-field geometry.
2. **Camera Angle (`-48°` Pitch, `-12°` Yaw, `30°` Telephoto FOV):** Eliminates perspective distortion so creatures stay `~2m` person-sized across the screen while showing vertical chasm depth and thin-film Fresnel ridge highlights.
3. **WASD + Mouse Aim Default (with Controller Parity & Optional Click-to-Move):** Matches modern isometric ARPGs (*Hades*, *Path of Exile 2*, *V Rising*) far better for directional tether/rail/lance skillshots than pure click-to-move, while keeping `BeautyArpgHud`'s 5-slot bar mapped to `LMB / RMB / Space / Q / R`.
4. **Opt-In `ArenaRuleset.CampaignStadium` & Clean Area 1 Rift Victory:** `Main.tscn` Campaign launches `ArenaRuleset.CampaignStadium` (`RivalCount = 0`), concluding in an unmistakable **"AREA 1 CLEARED — RIFT BREACHED"** victory screen upon entering the East Rift rather than dropping into un-ported 1.0 Tier 2. Default `new Arena(1, seed)` remains `ClassicArena` so all `122/122` existing unit tests and PvP Rival rulesets stay 100% green.
5. **Wire-Safe 5th Action (`BtnLash = 1 << 7`):** Keeps `Defs.SkillSlots = 4` and `Packets.cs` untouched while giving the player a true 5-slot ARPG bar (`LMB` Lash + 4 core skills).
6. **Chunked SDF Surface Nets (`4 × 2` Grid Chunks) & Non-Blocking Flow Target Fallback:** Building the `120m × 64m` trabecular field as 8 local SDF chunks (`30m × 32m` each) keeps load time `< 250 ms`; `--capture-area1` audits diff against `.agents/artifacts/area1_targets/flow_*.png` once synced from Google Flow, falling back to `BeautyCorner`'s `pass2_lookdev_vfx.png` / `pass3_hero.png` if a Flow image hasn't been added yet.

### Left to the Implementer
- Exact spline control points for the 3 braided Midfield lanes within the `[-32m, +28m]` band (provided all 3 Bio-Anchors, >= 2 chasm bridges, and >= 2 destructible crystal gates are reachable and verified by unit test).
- Exact procedural vector icon vertices for the 5 gravitational hotbar icons (`Lash`, `Rail Hurl`, `Phase-Blink`, `Implosion`, `Quasar Lance`).
- Exact Repomix ignore globs beyond binary/build exclusions to keep `repomix-accretion-core-and-game.md` under `1.5 MB`.
