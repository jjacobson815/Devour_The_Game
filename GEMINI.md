# Devour The Game (Accretion) — Agent Rules & Engineering Guidelines

This repository contains **Accretion**, a 2.5D deterministic ARPG built with **Godot 4 (.NET / C#)**. All Gemini and Antigravity agents working in this codebase must adhere strictly to the following rules.

---

## 1. Architectural Topology & Sim Boundary

1. **Simulation vs. Presentation Separation**:
   - `Game/Accretion.Core/` is an **engine-agnostic, deterministic, tick-based simulation** (60 Hz). It contains no Godot node dependencies, no scene references, and no engine-specific rendering code.
   - `Game/src/` (`GameRoot.cs`, `ArenaView.cs`, `HudOverlay.cs`, `MultiMeshBridge.cs`) is the **Godot presentation layer**. Godot nodes only observe simulation state, render visuals/shaders, play audio, and translate player input into simulation input commands (`InputCmd`).
   - **Never** put combat resolution, physics math, or RPG progression inside Godot node scripts when it belongs in `Accretion.Core`.

2. **Assembly & Directory Map**:
   - `Game/Accretion.Core/`: Authoritative simulation logic (`SimHost`, `Singularity`, `Arena`, `Defs`, `DerivedStats`).
   - `Game/Accretion.Tests/`: Unit tests for deterministic simulation.
   - `Game/src/`: Godot C# nodes bridging the simulation to Godot 4.
   - `Game/scenes/`: Godot scene files (`.tscn`).
   - `Game/shaders/`: Custom Godot shaders (`.gdshader`).
   - `C:/Godot/godot-mcp/`: Local Godot Model Context Protocol server.

3. **SimHost Lifecycle & Presentation Cache Discipline**:
   - Presentation managers (`ArenaView`, `MultiMeshBridge`, `HudOverlay`) must never retain stale references or cached visual layers across `SimHost` re-instantiations.
   - When a run launches, resets, or reloads (`GameRoot.StartNewRun()`, `TryLoadSession()`), all cached presentation layers, visuals, and interpolator buffers must be explicitly cleared or rebound in `Init()` to prevent rendering a phantom/frozen world while the active simulation advances.

---

## 2. Entity Design: Strict Composition over Inheritance

1. **No Monolithic Entities**:
   - Do not bloat character or enemy scripts with movement, health, inventory, combat, and rendering all in one file.
   - Deep inheritance trees (e.g. `Entity -> Monster -> EliteMonster -> VoidMonster`) are prohibited.

2. **Component Standard for Combat**:
   - **`HitboxComponent` (Area3D / Node3D)**: Holds a readonly damage payload (`Amount`, `DamageType`, `Knockback`, `CritRoll`, `OwnerId`). Emits overlap signals. Never modifies target health directly.
   - **`HurtboxComponent` (Area3D / Node3D)**: Receives overlap notifications, validates faction/invulnerability frames, and forwards valid payloads to the entity's health/damage receiver.
   - **`HealthComponent` / Sim Health**: Pure state manager. Emits `Damaged`, `Healed`, and `Died`. Contains zero movement or rendering logic.

---

## 3. Reactive Stat Scaling Pipeline

1. **Compound Modifier Formula**:
   - All character stats, item modifiers, mutation cards, and affixes must follow standard ARPG compound scaling:
     $$\text{FinalStat} = \left(\text{Base} + \sum \text{Flat}\right) \times \left(1 + \sum \text{Increased}\right) \times \prod \left(1 + \text{More}\right)$$
   - Base attributes must never be destructively overwritten by temporary buffs or modifiers. Recompute `DerivedStats` when modifiers change (dirty flag or on-event).

2. **Data-Driven Definitions**:
   - Items, affixes, archetype definitions, and mutations must be structured as data definitions (Godot `Resource` or deterministic C# data structs in `Defs.cs`), not hardcoded procedural branches.

---

## 4. Performance Budget & Zero Heap Allocations

1. **No Allocations in High-Frequency Loops**:
   - The game runs at a fixed 60 Hz physics/sim tick with hundreds to thousands of simulated particles/matter discs.
   - **Zero heap allocations** inside `SimHost.Tick()`, `_Process()`, `_PhysicsProcess()`, or inner update loops.
   - Avoid LINQ (`.Select()`, `.Where()`, `.ToList()`), lambda expressions capturing local variables, boxing of structs/enums, and string concatenation in per-frame or per-tick methods.
2. **Buffer & Object Pooling**:
   - Reuse pre-allocated arrays, spans (`Span<T>` / `ReadOnlySpan<T>`), and object pools for visual markers and projectiles (`MultiMeshBridge`).

---

## 5. Node Safety & Scene Introspection

1. **No Unchecked String Node Paths**:
   - Never write fragile string node paths like `GetNode<Node>("Sprite2D")` or `GetNode("../../Hitbox")` without verifying the scene hierarchy.
   - Use typed export fields (`[Export] public Node3D VisualRoot`) or query the scene tree using the `godot-mcp` server tools (`get_scene_tree`, `get_project_info`).
2. **UIDs and Resource Integrity**:
   - Preserve `.uid` files for shaders, scenes, and C# scripts. Never delete or mismatch Godot 4 UID metadata.

---

## 6. Mandatory Verification Checklist

Before completing any task or claiming code is ready:
1. **Compile C# Assemblies**:
   ```powershell
   dotnet build Game\Accretion.Game.csproj
   ```
2. **Run Core Unit Tests**:
   ```powershell
   dotnet test Game\Accretion.Tests\Accretion.Tests.csproj
   ```
3. **Run Headless Smoke Verification** (when modifying engine integration or simulation loops):
   ```powershell
   C:\Godot\godot_console.exe --path Game --headless -- --smoke
   ```
   *Expected output: Contains `SMOKE OK`.*

---

## 7. Prompt Authoring Protocol (Model, Effort & Argon Quota Optimization)

> **Temporary Quota Notice (remove after 2026-11-21 03:13 EST / 6d 7h from 2026-11-14 20:13 EST):** Weekly **Gemini 4 Argon** quota is nearly exhausted until then. Do **not** recommend **Gemini 4 Argon** or **Orchestrator (Argon)** in prompts until the reset; substitute **Claude Opus 4.6** / **Claude Sonnet 4.6** for heavy architectural/sim work and **Gemini 4 Hydrogen** or **Gemini 3.8 Flash** for presentation, CLI, and docs. This note can be deleted once quota resets.

Whenever the user asks you to write, generate, or prepare a prompt for another agent or session, you **MUST** always include **Model** and **Reasoning Effort** recommendations alongside the prompt, and **optimize all prompts to conserve weekly Gemini 4 Argon quota**:
1. **Current Antigravity Model Lineup Only** (never recommend deprecated models like `Gemini 3.1 Pro`):
   - **Multi-Step Orchestration / Delegating to Subagents & Workflows:** Recommend **Orchestrator (Argon)** when a task spans multiple subsystems or benefits from an orchestrator delegating mechanical/research steps to lighter subagents while reserving Argon reasoning for high-level coordination.
   - **Heavy / Architectural / Multi-File C# & Deterministic Sim Tasks:** Recommend **Gemini 4 Argon** (or **Orchestrator (Argon)** / **Claude Opus 4.6** / **Claude Sonnet 4.6**) with **Medium** (default for well-specified specs) or **High** effort.
   - **Well-Specified C# Implementation / Godot 3D & Shader Wiring / UI & Presentation (`Game/src/`):** Recommend **Gemini 4 Hydrogen** (**Medium** effort) when you want Gemini 4 coding accuracy on C#, Godot 3D nodes, shaders, or HUD updates while conserving heavy **Gemini 4 Argon** quota.
   - **Fast / Routine Edits / Web Research Subagents / CLI Verification / Docs:** Recommend **Gemini 3.8 Flash** (or **Gemini 4 Hydrogen** / **Gemini 4 Argon** at **Low** effort).
2. **Argon Quota-Saving Rules for Prompt Design:**
   - **Split Multi-Phase Tasks:** Whenever a task mixes complex C# architecture/math with mechanical Godot wiring, CLI test runs, or vault documentation updates, split it into **Prompt A (Gemini 4 Argon — Medium)** for the core simulation/math and **Prompt B (Gemini 4 Hydrogen — Medium, or Gemini 3.8 Flash)** for Godot presentation wiring, shaders, HUD, smoke tests, and doc updates.
   - **Inline Specs & Restrict File Reads:** Never tell an Argon agent to read broad vault docs, dashboards, or `GEMINI.md` (which is already in the system prompt). Inline the exact requirements, formulas, and struct signatures into the prompt and list the exact target files (and line ranges) to read so Turn-1 context tokens stay minimal.
   - Explain briefly (1–2 sentences) why that model + effort pairing and split protects Argon quota while matching the task's complexity.
