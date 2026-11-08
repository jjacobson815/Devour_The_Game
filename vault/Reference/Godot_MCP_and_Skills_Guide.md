# Godot MCP & Skills Reference Guide

> **Purpose:** Practical handbook for using the **Godot Model Context Protocol (MCP) Server** (`godot-mcp`) and our repository's **Godot 4 Architecture Skills** (`.agents/skills/`) when building ***Accretion***.  
> **Vault Path:** `vault/Reference/Godot_MCP_and_Skills_Guide.md`  
> **Related Rules:** `[[../_Agent_Instructions/00_System_Context]]` | `GEMINI.md`

---

## 1. Overview: How MCP & Skills Work Together

In this repository, your AI assistant has two complementary layers of Godot intelligence:

1. **The Godot MCP Server (`godot` MCP / `godot-mcp/`) — *The Hands & Eyes***  
   Allows the assistant to inspect your Godot project metadata, create and modify `.tscn` scenes, add/edit/remove nodes, manage Godot 4.4+ UIDs, launch the editor, run the project, and read live debug console output.
2. **Godot Architectural Skills (`.agents/skills/`) — *The Blueprints & Guardrails***  
   Specialized instruction manuals that automatically load when you ask the AI to build combat systems, state machines, or RPG stat/affix pipelines. They ensure generated C# code obeys `GEMINI.md` rules (strict composition, zero circular coupling, compound ARPG math, and zero per-tick heap allocations).

---

## 2. Using the Godot MCP Server (`godot`)

The `godot` MCP server is pre-configured and connected to `godot-mcp/build/index.js` using `C:\Godot\godot_console.exe`. You do **not** need to type JSON or CLI commands yourself—simply ask the assistant in natural language, or reference the tool name directly if you want precision.

> [!IMPORTANT]
> **C# Compilation Rule:** Before running the project via MCP (`run_project`) after editing `.cs` scripts, the C# assembly must be compiled with `dotnet build Game\Accretion.Game.csproj`.

### 2.1 Available MCP Tools Cheat Sheet

| Category | Tool Name | What It Does | Example Prompt to Use It |
| :--- | :--- | :--- | :--- |
| **System & Discovery** | `get_godot_version` | Checks the active Godot binary version. | *"Check what Godot version the MCP server is using."* |
| | `list_projects` | Finds Godot projects (`project.godot`) in a directory. | *"List all Godot projects in this workspace."* |
| | `get_project_info` | Returns project name, Godot version, and file counts (scenes, scripts, assets). | *"Inspect the Game project info using the Godot MCP."* |
| **Execution & Debugging** | `launch_editor` | Opens the Godot 4 GUI editor for `Game/`. | *"Launch the Godot editor for our Game folder."* |
| | `run_project` | Runs the game (or a specific `.tscn` scene) in debug mode and captures stdout/stderr. | *"Run the project via Godot MCP and check for startup errors."* |
| | `get_debug_output` | Fetches the latest console logs and runtime errors from the running instance. | *"Grab the debug output from the running Godot instance."* |
| | `stop_project` | Terminates the currently running Godot game process. | *"Stop the running Godot project."* |
| **Scene & Node Authoring** | `create_scene` | Creates a new `.tscn` scene with a specified root node type (e.g., `Node3D`, `Control`). | *"Create a new scene `scenes/BossArena.tscn` with a `Node3D` root."* |
| | `add_node` | Adds a child node to an existing scene with optional initial properties. | *"Add an `Area3D` node named `Hurtbox` to `scenes/Rival.tscn`."* |
| | `edit_node` | Modifies properties (position, scale, modulate, script, etc.) on a node in a `.tscn` file. | *"Use `edit_node` to move `Camera3D` in `Main.tscn` to `(0, 25, 0)`."* |
| | `remove_node` | Deletes a node from a scene cleanly. | *"Remove the temporary `TestMesh` node from `Main.tscn`."* |
| | `save_scene` | Saves scene changes or duplicates a scene to a new variant path (`newPath`). | *"Save `scenes/Arena.tscn` as a new variant `scenes/Arena_Tier4.tscn`."* |
| **Assets & 3D** | `load_sprite` | Assigns a texture resource into a `Sprite2D` node. | *"Load `assets/icons/quasar.png` into the `IconSprite` node."* |
| | `export_mesh_library` | Converts a 3D scene into a `.tres` `MeshLibrary` for `GridMap`. | *"Export `scenes/OrbitalProps.tscn` to a MeshLibrary."* |
| **UID Integrity (Godot 4.4+)** | `get_uid` | Reads the `uid://...` identifier for any project resource or script. | *"Get the Godot UID for `src/GameRoot.cs`."* |
| | `update_project_uids` | Resaves resources to repair broken or missing UID references across the project. | *"Run `update_project_uids` to make sure all scene UID links are valid."* |

### 2.2 Best-Practice Workflows with Godot MCP

1. **Creating & Wiring Scenes Without Opening the Editor**
   - Ask the assistant: *"Use the Godot MCP tools to create `scenes/HazardZone.tscn` with a `Node3D` root, add an `Area3D` child named `Hitbox`, and verify its UID."*
   - The assistant will call `create_scene` $\rightarrow$ `add_node` $\rightarrow$ `get_uid` automatically.
2. **Live Runtime Debugging Loop**
   - When diagnosing a presentation bug in `Game/src/`:
     1. Compile C#: `dotnet build Game\Accretion.Game.csproj`
     2. Call `run_project` (with `projectPath: "Game"`).
     3. Call `get_debug_output` to inspect Godot's runtime print statements and shader/node errors.
     4. Call `stop_project` when finished.
3. **Protecting UID Metadata**
   - In Godot 4.4+, every `.cs` script, `.gdshader`, and `.tscn` has a paired `.uid` or embedded `uid://` reference. Whenever files are moved or renamed, ask the assistant to run `update_project_uids` via MCP so scene references never break.

---

## 3. Using the Godot Architectural Skills (`.agents/skills/`)

Our workspace includes three custom Godot 4 C# skills located in `.agents/skills/` (plus general development workflow skills). The AI assistant automatically reads a skill's `SKILL.md` whenever your prompt matches its domain, or you can **explicitly name the skill** in your prompt to enforce its patterns.

> [!TIP]
> **Sim vs. Presentation Boundary (`GEMINI.md` Rule #1):**  
> Remember that `Game/Accretion.Core/` is our engine-agnostic 60 Hz deterministic simulation (pure C#, zero Godot dependencies), while `Game/src/` is our Godot 4 presentation layer. When using these skills, keep authoritative math/stats in `Accretion.Core` and visual/node wrappers in `Game/src/`.

---

### 3.1 `godot-arpg-combat-components`
- **Location:** `.agents/skills/godot-arpg-combat-components/SKILL.md`
- **When It Triggers:** Creating or refactoring combat mechanics, damage systems, hitboxes, hurtboxes, health management, or status effects.
- **Core Architecture Enforced:**
  - **Zero Circular Coupling:** Attackers never call `enemy.TakeDamage()` directly.
  - **`DamagePayload` (`readonly record struct`):** Stack-allocated payload (`Amount`, `DamageType`, `KnockbackVector`, `IsCritical`, `AttackerId`) so combat ticks cause **zero heap allocations**.
  - **`HitboxComponent` (`Area3D`):** Attached to hazards/attacks; builds payloads and emits `HitDelivered`.
  - **`HurtboxComponent` (`Area3D`):** Validates team/faction IDs, manages invulnerability timers (i-frames), and forwards valid payloads inward.
  - **`HealthComponent`:** Pure state manager emitting `Damaged`, `Healed`, `HealthChanged`, and `Died` with zero UI/audio coupling.
- **How to Invoke It in Prompts:**
  - *"Using the `godot-arpg-combat-components` skill, create a solar flare hazard hitbox and hurtbox setup for Tier 4."*
  - *"Refactor rival collision damage to use a stack-allocated `DamagePayload` and decoupled `HealthComponent`."*

---

### 3.2 `godot-fsm-contract`
- **Location:** `.agents/skills/godot-fsm-contract/SKILL.md`
- **When It Triggers:** Building or refactoring character state machines, movement controllers, AI rival behaviors, boss phases, or multi-stage skill animations (windup $\rightarrow$ active $\rightarrow$ recovery).
- **Core Architecture Enforced:**
  - **Strict State Isolation:** Each state is a dedicated class inheriting from `State<TActor>` (`Enter()`, `Exit()`, `Update(double delta)`, `PhysicsUpdate(double delta)`, `HandleInput(InputEvent)`).
  - **Dependency Injection Over Node Paths:** States receive `Actor` and `Machine` via `Init(TActor actor, StateMachine<TActor> machine)`—never via fragile `GetNode("../../Player")` strings.
  - **Re-Entrance Guard & Clean Exit Guarantee:** `StateMachine<TActor>` blocks recursive transition stack overflows (`_isTransitioning`), and every `Exit()` kills active tweens or timers started in `Enter()`.
- **How to Invoke It in Prompts:**
  - *"Follow `godot-fsm-contract` to build an AI state machine for Apex Containment Units (Patrol $\rightarrow$ TelegraphWindup $\rightarrow$ GravitationalBeam $\rightarrow$ Cooldown)."*
  - *"Add a `WarpBlinkState` to the singularity presentation controller using our FSM contract."*

---

### 3.3 `godot-resource-data-engine`
- **Location:** `.agents/skills/godot-resource-data-engine/SKILL.md`
- **When It Triggers:** Designing RPG attributes, mutation draft cards, Exotic Core relics, item affixes, buffs, save/load DTOs, or stat scaling calculators.
- **Core Architecture Enforced:**
  - **Canonical ARPG Compound Scaling Formula:**
    $$\text{FinalStat} = \left(\text{Base} + \sum \text{Flat}\right) \times \left(1 + \sum \text{Increased}\right) \times \prod \left(1 + \text{More}\right)$$
  - **Data-Driven Definitions:** Pure C# data definitions (`MutationCardDef`, `StatModifier` structs in `Accretion.Core`) paired with optional Godot `[GlobalClass] Resource` wrappers (`ItemDefinitionResource`) for Inspector tweaking.
  - **Dirty-Flag Caching:** Recompute `DerivedStats` only when mutations/relics change—**never** allocate or recalculate stat lists inside the 60 Hz `SimHost.Tick()` or `_Process()`.
  - **Deterministic DTO Serialization:** Save/load state using pure `readonly record struct` DTOs rather than serializing Godot scene trees.
- **How to Invoke It in Prompts:**
  - *"Use `godot-resource-data-engine` to add 3 new Tier 3 mutation cards with `Increased` pull radius and `More` slingshot damage, plus xUnit tests."*
  - *"Design an Exotic Core relic resource definition and link it to `DerivedStats` using the compound scaling pipeline."*

---

## 4. Combining MCP + Skills: End-to-End Recipe

Here is an example prompt that combines **both** systems in a single workflow:

> *"I want to add an **Orbital Defense Turret** hazard for Tier 3.*  
> *1. Follow `godot-fsm-contract` and `godot-arpg-combat-components` to write the C# components (`TurretIdleState`, `TurretFireState`, and `HitboxComponent`).*  
> *2. Follow `godot-resource-data-engine` to define its base damage and scaling in `Defs.cs`.*  
> *3. Use the `godot` MCP tools (`create_scene`, `add_node`, `edit_node`) to assemble `Game/scenes/OrbitalTurret.tscn`, compile the C# project, and verify with `run_project` and the headless smoke test."*

---

## 5. Mandatory Verification Checklist

Whenever you or the AI finish a task using Godot MCP or skills, always run the 3-step verification gate defined in `GEMINI.md`:

```powershell
# 1. Compile C# Assemblies
dotnet build Game\Accretion.Game.csproj

# 2. Run Deterministic Core Unit Tests
dotnet test Game\Accretion.Tests\Accretion.Tests.csproj

# 3. Run Headless Godot Smoke Verification (expects "SMOKE OK")
C:\Godot\godot_console.exe --path Game --headless -- --smoke
```
