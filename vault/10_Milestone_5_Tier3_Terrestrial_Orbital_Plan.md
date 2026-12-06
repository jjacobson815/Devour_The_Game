# 10 - Milestone 5 Roadmap: Tier 3 Level Design Overhaul ("Terrestrial & Orbital Grid")

> **Target Scale Tier:** Tier 3 (`ScaleTiers.WorldExtent = 1200f` / `[-1200, 1200]^2` orbital coordinate space, Sudden Death active: `HasGraceRespawn(3) == false`)  
> **Status:** Completed ✅ (Verified 2026-11-18)  
> **Architecture Approach:** Core-First 4-Slice Execution (5-Layer Agentic Framework)  
> **Model Routing:** `Gemini 4 Hydrogen (Medium/High)`, `Gemini 3.8 Flash`, `Claude Sonnet 5.5 Thinking` / `Claude Opus 5.5 Thinking`

---

## Architectural Overview

```mermaid
flowchart TD
    subgraph Core ["Accretion.Core (Deterministic 60 Hz Sim)"]
        OGG["OrbitalGridGenerator.cs\n(Tectonic Shelves, Megacity Conduits, Pylons, Defense Rings)"]
        TS["TierSpawner.cs (Tier 3)\n(Satellites, Capacitors, Tectonic Barriers, Pylons, Interceptors, EMP Mines)"]
        GW["GravityWorld.cs\n(Magnetic Tether Damping, EMP Non-Stacking Slow, 2-Phase Planetary Aegis Grid FSM)"]
        AR["Defs.cs + Singularity.cs + Arena.cs\n(Aegis Rail Conduit Core, Flux Shield, Overcharge Surge, Rail Lance)"]
        TESTS["Tier3OrbitalGridTests.cs\n(Deterministic & Zero-Alloc Verification Suite)"]
    end

    subgraph Presentation ["Godot 4 Presentation (Game/src & Game/shaders)"]
        OD["orbital_depth.gdshader (RenderPriority = -2)\n(Planetary Curvature, Megacity Grids, Ionospheric Aurora)"]
        OM["orbital_matter.gdshader (RenderPriority = -1)\n(Brushed Titanium-Ceramic & Solar-Wing PBR)"]
        MMB["MultiMeshBridge.cs\n(Tier 3 Metallic/Emissive Palette & Scales)"]
        OLM["OrbitalLandmarks.cs\n(3D Megacity Conduits, Pylon Spires, 2-Phase Aegis Grid Model)"]
        TER["TerrainMeshBuilder.cs + ArenaView.cs\n(Bastion Parapets, Solar Fins, White-Gold SunKeyLight, Cache Reset)"]
        HUD["HudOverlay.MiniMap\n(Orbital Trajectory Rings, Conduit Vectors, Pylon Diamonds, Aegis Lock-On)"]
    end

    OGG --> TS --> GW --> AR
    GW --> TESTS
    GW --> MMB --> OM
    OGG --> OLM
    OGG --> HUD
    OD --> Presentation
    TER --> Presentation
```

---

## Builder Check Resolutions

| Item | Resolution | Architectural Rationale |
|---|---|---|
| **WorldExtent & Sudden Death** | `1200f` / `HasGraceRespawn(3) == false` | Preserves spatial grid sizing and Tier 3+ Sudden Death PvP stakes. |
| **Magnetic Tether Counterplay** | Passive drift damping; disabled on `DashTicks > 0` | Enforces M4.9 Rule D11: Ram Dash (`AccretionRailSlingshot`) is the escape skill. |
| **EMP Mine Grazing** | Refresh `90`-tick slow, `-0.40f` cap, `60`-tick post-immunity | Enforces M4.9 Rules D2 & D3 to eliminate stunlock loops. |
| **Planetary Aegis Grid Boss** | Phase 1 (`205`, $M=95, R=135$) $\rightarrow$ Phase 2 (`208`, $M=55, R=75$) | Strain-driven transition (`Strain >= 0.5f` or `< 3` shield pylons alive); zero mid-tick allocations. |
| **Aegis Rail Conduit Core** | Core `Id = 6`: `DriftInc=0.35`, `RailDamageInc=0.65`, `ShedResistAdd=0.20`, `PullMore=0.15` | Compound `Flat + Increased + More` scaling without early-tier flat threshold inflation. |
| **RenderPriority & Cache Reset** | `-2` -> `-1` -> `1` -> `2` -> `3` + `Init(SimHost)` clears `OrbitalLandmarks` | Prevents phantom meshes across `StartNewRun()` / `TryLoadSession()`. |

---

## Phase 1 (Slice A): Deterministic Orbital Grid & Physics (`Accretion.Core`)

- **[NEW]** `Game/Accretion.Core/World/OrbitalGridGenerator.cs`
- **[MODIFY]** `Game/Accretion.Core/World/TierSpawner.cs` (`CosmicVisual.OrbitalCoreReactor = 208`, `GenerateTier3`, `PopulateTier3ElevationLayout`)
- **[MODIFY]** `Game/Accretion.Core/Physics/Types.cs` (`DashTicks`, `IsolationTicks`, `ParalysisTicks`, `ParalysisImmunityTicks` on `Attractor`)
- **[MODIFY]** `Game/Accretion.Core/Physics/GravityWorld.cs` (Tier 3 magnetic pylon tether damping, EMP mine slow, two-phase Planetary Aegis Grid FSM, `TriggerAegisRailLance`)
- **[MODIFY]** `Game/Accretion.Core/Rpg/Defs.cs`, `Singularity.cs`, `Arena.cs` (Exotic Core `6`, `FluxShieldTicks`, `OverchargeSurgeTicks`, `CapacitorCount`)

## Phase 2 (Slice B): Deterministic xUnit Verification (`Accretion.Tests`)

- **[NEW]** `Game/Accretion.Tests/Tier3OrbitalGridTests.cs`

## Phase 3 (Slice C): Godot 2.5D Shaders, Landmarks & Radar (`Game/src`, `Game/shaders`)

- **[NEW]** `Game/shaders/orbital_depth.gdshader`, `Game/shaders/orbital_matter.gdshader`
- **[NEW]** `Game/src/OrbitalLandmarks.cs`
- **[MODIFY]** `Game/src/ArenaView.cs`, `Game/src/MultiMeshBridge.cs`, `Game/src/TerrainMeshBuilder.cs`, `Game/src/HudOverlay.cs`

## Phase 4 (Slice D): Static Boundary Audit, 4-Gate QA & Walkthrough

- [x] `rg -n "using Godot" Game/Accretion.Core` returns `0` matches; `.gdignore` & `.uid` intact
- [x] `dotnet build Game/Accretion.sln --nologo -v q` (`0 Warning(s), 0 Error(s)`)
- [x] `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m` (`113/113` Passing Debug, `0` Skipped)
- [x] `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m` (`113/113` Passing Release, `0` Skipped)
- [x] `C:\Godot\godot_console.exe --path Game --headless -- --smoke` (`SMOKE OK ticks=600 tier=1 mass=-13.428 level=1 consumed=280` — Godot 4.7.2.stable.mono)
- [x] `C:\Godot\godot_console.exe --path Game -- --capture-docs` (5/5 `1920x1080` screenshots saved; `0` shader warnings or runtime errors in `errors.log`)
