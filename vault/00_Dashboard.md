# 00 - Accretion: Project Dashboard (MoC)

> **Project Title:** *Accretion* (Formerly: *Devour*)  
> **Genre:** Gravitational Action RPG (Single-Player & Competitive Multiplayer)  
> **Target Platform:** PC (Steam)  
> **Vault Root:** `./` | **Game Source Root:** `../Game/`  
> **Agent Entry Point:** Read `../AGENTS.md` and `../GEMINI.md` first for build/test gates, model routing, and architectural boundaries.

---

## 🗺️ Map of Content (MoC)

### Core Documentation
- **[[01_Pitch_and_Scope]]** — Elevator pitch, core hook, target Steam tags, market comparables, MVP boundaries, and explicit non-goals.
- **[[02_Game_Design_Brief]]** — Core pillars, gravitational feeding mechanics, micro/macro gameplay loops, microscopic-to-galactic scale progression, and session structures.
- **[[03_Technical_Architecture]]** — Engine selection, scale-rebasing & gravitational physics architecture, multiplayer netcode, save/load systems, Steamworks SDK surface, and performance baselines.
- **[[05_Milestone_1_Progress]]** — Milestone 1 Playable Vertical Slice checkpoint tracker (`M1.1–M1.9`), verification log, error-handling/logging hardening summary, and launch playbook.
- **[[06_M1_Remediation_Handoff]]** — Milestone 1 Code Review findings (`#1–#12`) and execution handoff spec.
- **[[07_Milestone_2_Roadmap]]** — Milestone 2 roadmap (`M2.1–M2.5` Complete): compound ARPG stat scaling refactor (`M2.1`), decoupled combat payloads & Rival AI FSM expansion (`M2.2`), `godot`-MCP-authored Lobby/Codex UI (`M2.3`), Steamworks P2P networking & Steam Cloud adapter (`M2.4`), and visual polish, 1280x800 Deck HUD & 5-tier review suite (`M2.5`).
- **[[08_Milestone_3_Tier1_Cellular_Matrix_Plan]]** — Milestone 3 Level Design Overhaul (Complete; upgraded 2026-11-14 to 3D Volumetric & Submerged Camera pipeline): deterministic Voronoi cellular tissue environment with chained lipid membranes, biological organelle taxonomy, Mitotic Leviathan cleavage encounter, 3D `organelle_3d.gdshader` `SphereMesh` organelles & 10-part 3D boss, parallax hexagonal `depth_grid.gdshader`, `SubmergedLensLayer`, and bio-chemical radar.
- **[[09_Milestone_4_Tier2_Abyssal_Biosphere_Plan]]** — Milestone 4 Level Design Overhaul (Complete; 3D Volumetric & `ng` HUD Revision Verified 2026-11-18): deterministic serpentine abyssal trench, hydrothermal chimneys with convective plumes, breakable coral barriers, schooling krill, armored isopods, stinging siphonophores, two-phase Abyssal Behemoth to Containment Drone encounter, unified `organelle_3d.gdshader` / `depth_grid.gdshader` / `terrain_arpg.gdshader` 3D submerged presentation, bathymetric sonar radar, Tier 2 `ng` HUD/popup units, and Hadal Cavitation Core.
- **[[10_Milestone_5_Tier3_Terrestrial_Orbital_Plan]]** — Milestone 5 Level Design Overhaul (Complete; Verified 2026-11-18): deterministic orbital defense rings, tectonic megacity shelves, power conduits & magnetic containment pylons (`OrbitalGridGenerator.cs`), Tier 3 entity taxonomy (`TierSpawner.GenerateTier3`), magnetic tether damping with Ram Dash escape & non-stacking EMP slow, two-phase Planetary Aegis Grid to Orbital Core Reactor boss FSM (`GravityWorld.cs`), Aegis Rail Conduit Core (`Defs.cs`), `orbital_depth.gdshader` / `orbital_matter.gdshader`, `OrbitalLandmarks.cs` 3D procedural meshes, and orbital telemetry radar (`HudOverlay.MiniMap`).
- **[[04_Business_and_Steam]]** — LLC formation, business banking, Steam Direct onboarding, tax/legal checklists, and exact Steam capsule/library asset specifications.

### Active / Post-M5 Initiatives & Recent Artifacts
- **Accretion 2.0 Overhaul:** `../Accretion_2_0_Overhaul_Plan.md` — Master gameplay, 2.5D world & active physics combat overhaul specification.
- **Studio Pipeline & Area 1 Isometric Master Template:** `../.agents/artifacts/plans/2026-12-06-studio-and-area1-index.md` — Index linking the Studio Pipeline (`Accretion_HQ` sync), Area 1 Isometric Stadium template plan, and design spec in `../docs/superpowers/`.
- **Beauty Corner Vertical Slice:** `../.agents/artifacts/plans/beauty-corner-vertical-slice.md` — Scene contract & lookdev plan for `Game/scenes/BeautyCorner.tscn`.
- **Recent Walkthroughs & Specs:** `../.agents/artifacts/walkthroughs/` (post-M2.5 walkthroughs, Area 1, Beauty Corner, Web/WASM bridge) and `../docs/superpowers/` (historical specs & plans).

### Current Milestone Status (Milestone 5 Complete ✅)
> [!NOTE] Milestone Phase: **Milestone 5 (Tier 3 Terrestrial & Orbital Grid Overhaul)** — Complete
> - [x] **M5.1**: Deterministic Orbital Grid Generator (`OrbitalGridGenerator.cs` — `WorldExtent = 1200f`, Sudden Death `HasGraceRespawn(3) == false`, 3 defense rings, 9 tectonic shelves, 8 megacity conduits, 16 magnetic pylons, 16 barrier segments)
> - [x] **M5.2**: Tier 3 Entity Taxonomy & Multi-Elevation Citadel (`TierSpawner.GenerateTier3`, `PopulateTier3ElevationLayout`)
> - [x] **M5.3**: Magnetic Containment Tether Damping (Ram Dash D11 escape), Non-Stacking EMP Slow (D2/D3), Two-Phase Planetary Aegis Grid to Orbital Core Reactor FSM (`GravityWorld.cs`)
> - [x] **M5.4**: Aegis Rail Conduit Core (`Id = 6`), Flux Shield & Overcharge Surge Compound Buffs, and Rail Lance Dash (`Defs.cs`, `Singularity.cs`, `Arena.cs`)
> - [x] **M5.5**: Tier 3 Shaders (`orbital_depth.gdshader`, `orbital_matter.gdshader`), `OrbitalLandmarks.cs` 3D Meshes, `MultiMeshBridge.cs` & `TerrainMeshBuilder.cs` Tier 3 Prop Kits, and `ArenaView.Init(SimHost)` Cache Reset
> - [x] **M5.6**: Orbital Telemetry Radar (`HudOverlay.MiniMap` — zero-alloc cached rings, conduits, pylon diamonds, Aegis lock-on reticle)
> - [x] **M5.7**: Deterministic & Zero-Allocation xUnit Suite (`Tier3OrbitalGridTests.cs` — `113/113` Debug & Release tests passing)
> - [x] **M5.8**: Static Core Boundary Audit (`0` Godot imports in `Accretion.Core`), 4-Gate Verification (`SMOKE OK`), and Forward+ `--capture-docs` Visual Check (`0` errors)

<details>
<summary>Previous Milestone Status: Milestone 4 (Complete ✅)</summary>

> - [x] **M4.0–M4.8**: Abyssal Biosphere Core, 3D Volumetric & `ng` HUD Overhaul (`106/106` Debug & Release tests, `SMOKE OK`, 5/5 `--capture-docs` PNGs verified)
> - [ ] **M4.9**: Design Revision — threshold rebasing, Ram Dash timer split, per-slot spawn anchors (docs done, implementation pending) ([2026-11-14-tier1-tier2-design-review-v2.md](file:///c:/Users/User/Desktop/Devour_The_Game/docs/superpowers/specs/2026-11-14-tier1-tier2-design-review-v2.md))

</details>

### AI & Workflow Governance
- **[[_Agent_Instructions/00_System_Context]]** — Living rulebook and operational protocol for AI coding/production assistants working in this repository.
- **[[Reference/Godot_MCP_and_Skills_Guide]]** — Practical reference guide for using the Godot MCP server (`godot-mcp`) and our Godot 4 C# architectural skills (`godot-arpg-combat-components`, `godot-fsm-contract`, `godot-resource-data-engine`).

---

## 📌 Project Premise Summary

In ***Accretion***, the player controls a singularity-like entity that feeds on matter through gravitational pull to grow. Any matter entering its gravitational vicinity falls toward and is consumed by the player. Framed as an **Action RPG**, the experience spans extreme orders of magnitude—ideally starting in a **microscopic ecosystem** and scaling up until the player is **devouring entire galaxies** by the endgame. Alongside single-player progression, **competitive multiplayer** (originally the central concept) pits players against one another in a high-stakes race to outgrow and devour rival singularities.

---

## ✅ Architectural & Pre-Production Decision Checklist

Use this checklist to track foundational `[PLACEHOLDER]` decisions across the vault. Resolve these one by one in dedicated sessions.

### Phase 1: Scope & Game Design (`[[01_Pitch_and_Scope]]` & `[[02_Game_Design_Brief]]`)
- [x] **Resolve Title & Trademark Strategy:** Evaluate *Devour* against existing Steam titles (e.g., co-op horror game *DEVOUR*) and lock in final commercial title (***Accretion***).
- [x] **Define Primary Mode & MVP Priority:** Lock **Network-Ready Shared Core** architecture—Milestone 1 targets **Single-Player Replayable Runs (vs. AI Rival Singularities)** running on a local host simulation, unlocking **Online Competitive PvP** in Milestone 2 without a netcode rewrite.
- [x] **Lock Camera & Dimensionality:** Lock **2.5D Top-Down**—2D $(X, Y)$ gameplay and gravitational physics plane rendered in a 3D perspective pipeline with 3D meshes, gravitational lensing shaders, and $Z$-depth parallax across scale transitions.
- [x] **Define Action RPG Systems:** Lock **Real-Time Arena ARPG / Action Roguelite** systems—Pre-run Singularity Archetypes, 4-slot active gravitational skill bar (`Space`/`Q`/`E`/`R`), non-pausing `1/2/3` hotkey mutation drafts, Exotic Core relic drops from apex targets, 5 core gravitational attributes, and unified *Mass = Size + Health (Mass Shedding)* mechanics.
- [x] **Establish Scale Tier Milestones:** Lock **5-Tier Continuous Escalation** (*Tier 1: Microscopic Cellular Matrix* $\rightarrow$ *Tier 2: Macro-Biological / Abyssal Biosphere* $\rightarrow$ *Tier 3: Terrestrial & Orbital Infrastructure* $\rightarrow$ *Tier 4: Planetary & Stellar System* $\rightarrow$ *Tier 5: Galactic Endgame*) with Minimalist Cosmic Horror / Environmental Containment lore.
- [x] **Specify Multiplayer Match Rules:** Lock **2–4 Player Cap** (1v1 Duel & 4-Player FFA with AI Rival fill), **12–15 minute** target match duration, Tier 1–2 single respawn grace $\rightarrow$ Tier 3+ Sudden Death consumption, **The Great Attractor** climax objective, and Slingshot / Mass-Shedding bounty catch-up mechanics.

### Phase 2: Technical Architecture (`[[03_Technical_Architecture]]`)
- [x] **Select Game Engine & LTS Version:** Lock **Godot 4.3+ Stable (`.NET 8 / C#` Edition, tested on `4.7.2`)** with **3D `Forward+` active pipeline** (`renderer/rendering_method="forward_plus"` in `Game/project.godot`, over Vulkan / Direct3D 12; `Mobile` reserved as a future low-spec fallback preset), supporting `CanvasLayer` `hint_screen_texture` post-processing, PBR lighting, and GPU-instanced 3D batches on integrated GPUs (Intel Iris Xe / Steam Deck) and discrete GPUs.
- [x] **Design Continuous Scale-Rebasing Architecture:** Lock **Logarithmic Scale Banding + Per-Tier Normalized `float2` Coordinates** (`TierIndex [1..5]` + Local `Vector2` in `[-1000, +1000]` where Singularity radius stays in `[1.0f, 10.0f]` units per tier + `double`/`Log10` Mass), supporting simultaneous multi-tier PvP without floating-point jitter.
- [x] **Design Gravitational Physics Pipeline:** Lock **Data-Oriented C# Struct Array (`AttractableBody[]`) + 2D Spatial Hash Grid + `.NET 8` SIMD (`Parallel.For`) Velocity Integration** on CPU with single-call `MultiMeshInstance3D` GPU buffer uploads (avoiding node overhead and GPU-to-CPU readback stalls).
- [x] **Select Multiplayer Networking Stack:** Lock **Client-Hosted P2P over Valve Steam Datagram Relay (`ISteamNetworkingSockets`)** using pure C# **`Steamworks.NET`** + a custom deterministic C# binary snapshot/delta protocol (`30 Hz` client-predicted player sync + deterministic world seed + host-authoritative consumption ID deltas).
- [x] **Define Save/Load & Serialization Schema:** Lock **Dual-Mode `.NET 8` Source-Generated JSON (`System.Text.Json`)** (human-readable UTF-8 JSON in Debug; GZip-compressed + `SHA-256` checksummed `ACCR` binary envelope in Release) encoding deterministic world seed + consumed entity bitsets in `user://saves/<SteamID64>/`.
- [x] **Establish Hardware & Performance Baselines:** Lock **`60 Hz` Fixed Physics Tick** (with visual interpolation), **`2,500` Active `Attractable` Entities** (`1,500–4,000` scalable preset), **Intel Core i7-1355U + Intel Iris Xe / Steam Deck APU** as official minimum hardware baseline, and **Steam Deck Verified (`1280x800 @ 60 FPS`)** with Day-1 Twin-Stick Controller + KB/M parity.

### Phase 3: Business & Steam Operations (`[[04_Business_and_Steam]]`)
- [ ] **Complete Corporate Formation:** Register LLC, obtain EIN, and open dedicated business bank account.
- [ ] **Complete Steamworks Onboarding:** Pay \$100 Steam Direct fee, complete tax/banking verification, and claim Steam AppID.
- [ ] **Commission Storefront Capsule Art:** Prepare initial graphical assets for the Coming Soon page to begin collecting wishlists early.
