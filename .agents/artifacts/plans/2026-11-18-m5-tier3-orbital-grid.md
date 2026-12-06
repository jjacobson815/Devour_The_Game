# Milestone 5 Implementation Plan: Tier 3 ("Terrestrial & Orbital Grid Overhaul")

> **Target Scale Tier:** Tier 3 — *Terrestrial & Orbital Grid* (`ScaleTiers.WorldExtent = 1200f` / `[-1200, 1200]^2` coordinate space, $\log_{10} M \in [1.0, 9.0]\text{ kg}$, Sudden Death active: `HasGraceRespawn(3) == false`)  
> **Post-M4 Baseline:** `106/106` Debug & Release xUnit tests passing, 3D volumetric & multi-elevation terrain pipeline verified  
> **Status:** Approved for Sequential Execution (2026-11-18)  
> **Model Routing:** `Gemini 4 Hydrogen (Medium/High)`, `Gemini 3.8 Flash`, `Claude Sonnet 5.5 Thinking` / `Claude Opus 5.5 Thinking`

---

## 1. Architectural Overview & Slice Dependency Graph

```mermaid
flowchart TD
    subgraph SliceA ["Slice A: Accretion.Core"]
        OGG["OrbitalGridGenerator.cs\n(Tectonic Shelves, Megacity Conduits, Pylons, Defense Rings)"]
        TS["TierSpawner.cs (GenerateTier3)\n(Satellites, Capacitors, Pylons, Interceptors, EMP Mines, Citadel Elevation)"]
        GW["GravityWorld.cs\n(Magnetic Tether Damping, EMP Hazards, 2-Phase Planetary Aegis Grid FSM)"]
        RPG["Defs.cs + Singularity.cs + Arena.cs\n(Aegis Rail Conduit Core, Flux Shield, Overcharge Surge, Rail Lance)"]
    end

    subgraph SliceB ["Slice B: Accretion.Tests"]
        T3T["Tier3OrbitalGridTests.cs\n(Seed Determinism, Taxonomy, Pylon Damping vs Dash, Boss Phase 1->2, Zero-Alloc Step)"]
    end

    subgraph SliceC ["Slice C: Godot 2.5D Presentation"]
        SHD["orbital_depth.gdshader (-2) & orbital_matter.gdshader (-1)\n(Planetary Megacity Grid, Aurora & Metallic Solar-Wing PBR)"]
        OLM["OrbitalLandmarks.cs\n(3D Megacity Conduits, Induction Pylon Spires, 2-Phase Aegis Grid Model)"]
        AV["ArenaView.cs + MultiMeshBridge.cs + TerrainMeshBuilder.cs\n(Init Cache Reset, White-Gold Orbital SunKeyLight, Tier 3 Props)"]
        HUD["HudOverlay.cs (MiniMap)\n(Orbital Trajectory Rings, Conduit Vectors, Pylon Diamonds, Aegis Lock-On)"]
    end

    subgraph SliceD ["Slice D: Audit, 4-Gate QA & Vault Sync"]
        AUD["Static Boundary & Allocation Audit"]
        GK["run-verification-gate.ps1 + --capture-docs + vault/00_Dashboard.md"]
    end

    OGG --> TS --> GW --> RPG
    SliceA --> SliceB --> SliceD
    SliceA --> SliceC --> SliceD
```

---

## 2. Builder Check & Design Alignment Matrix

| Architectural Pillar | Resolution | Rationale |
| :--- | :--- | :--- |
| **Coordinate Extent** | `ScaleTiers.WorldExtent = 1200f` (`[-1200, 1200]^2`) | Matches `ScaleTiers.cs` and `AbyssalTrenchGenerator.cs` (`M4`). |
| **Visual ID Continuity** | Reuse `CosmicVisual` (`30, 31, 62, 63, 112, 113, 205`) + add `OrbitalCoreReactor = 208` | Preserves snapshot/delta and `MultiMeshBridge` ID bands. |
| **Magnetic Tether Counterplay** | Damping active on passive drift; **disabled during `DashTicks > 0`** | Honors `M4.9` Rule D11: Ram Dash is the authoritative escape tool against tether damping. |
| **EMP Mine Slow** | Refresh duration (`90` ticks), never stack (`-0.40f` cap), `60`-tick post-immunity | Honors `M4.9` Rules D2 & D3 so overlapping mines cannot create lock loops. |
| **Two-Phase Apex Boss** | Phase 1: `PlanetaryAegisGrid` (`205`, $M=95, R_{\text{mass}}=135$) $\rightarrow$ Phase 2: `OrbitalCoreReactor` (`208`, $M=55, R_{\text{mass}}=75$) | Strain-driven transition (`Strain >= 0.5f` or `< 3` shield pylons alive) without mid-tick array resizing. |
| **Exotic Core Math** | `Aegis Rail Conduit Core` (`Id = 6`) uses `DriftInc`, `RailDamageInc`, `ShedResistAdd`, `PullMore` | Strictly adheres to compound `Flat + Increased + More` stat formula. |
| **RenderPriority & Cache Reset** | `-2` (`orbital_depth`) $\rightarrow$ `-1` (`orbital_matter` / `terrain_arpg`) $\rightarrow$ `1` (`lensing` / pylons) $\rightarrow$ `2` (`SingularityVisual` / Aegis Core) $\rightarrow$ `3` (`AegisDome` / bokeh) | Preserves 5-layer depth sorting and `ArenaView.Init(SimHost)` cache clearing. |

---

## 3. Slice Breakdown & File Locks

- **Slice A (`Game/Accretion.Core/`):** `OrbitalGridGenerator.cs` *(NEW)*, `TierSpawner.cs`, `Types.cs`, `GravityWorld.cs`, `Defs.cs`, `Singularity.cs`, `Arena.cs`.
- **Slice B (`Game/Accretion.Tests/`):** `Tier3OrbitalGridTests.cs` *(NEW)*.
- **Slice C (`Game/src/`, `Game/shaders/`):** `orbital_depth.gdshader` *(NEW)*, `orbital_matter.gdshader` *(NEW)*, `OrbitalLandmarks.cs` *(NEW)*, `ArenaView.cs`, `MultiMeshBridge.cs`, `TerrainMeshBuilder.cs`, `HudOverlay.cs`.
- **Slice D (Audit, QA & Docs):** `GEMINI.md`, `AGENTS.md`, `vault/10_Milestone_5_Tier3_Terrestrial_Orbital_Plan.md`, `vault/00_Dashboard.md`, `.agents/artifacts/walkthroughs/2026-11-18-milestone-5-tier3-orbital-grid.md`.
