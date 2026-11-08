# Godot ARPG Agent Harness Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Configure the Godot Model Context Protocol (MCP) server, project-level architectural rules, and three domain-specific agent skills so Gemini agents in Antigravity can reliably develop Godot 4 C# ARPG systems with scene introspection and strict component architecture.

**Architecture:** 
1. Mount the locally-built `godot-mcp` into Antigravity's global `mcp_config.json` with the local Godot 4 .NET path.
2. Establish workspace-wide architectural rules in `GEMINI.md` enforcing composition over inheritance, deterministic sim separation (`Accretion.Core`), zero-allocation tick budgets, and headless validation.
3. Install three Antigravity workspace skills in `.agents/skills/`: `godot-arpg-combat-components`, `godot-resource-data-engine`, and `godot-fsm-contract` tailored for Godot 4 with C# (.NET 8).

**Tech Stack:** Godot 4 (.NET mono build 4.3+), C# / .NET 8, Node.js, Model Context Protocol (MCP), Antigravity Customization System (GEMINI.md & SKILL.md).

**Spec:** User prompt conversation brief on Godot MCP integration and ARPG architectural frameworks for Gemini agents.

## Global Constraints

- MCP config must use valid JSON with escaped Windows backslashes (`\\`) or forward slashes (`/`).
- Rules in `GEMINI.md` must not exceed the 24,000-byte per-file limit and must be tailored to Godot 4 C# (.NET 8) used by `Devour_The_Game` (`Accretion`).
- Custom skills must reside in `.agents/skills/<skill-name>/SKILL.md` with standard YAML frontmatter (`name`, `description`).
- All C# examples in skills and rules must be compatible with .NET 8 and Godot 4 C# API.

## Review Focus

1. **Path Formatting in MCP Config**: Backslashes in Windows file paths must be properly escaped (`/` or `\\\\`) to prevent JSON parsing crashes in Antigravity.
2. **Godot C# vs GDScript Alignment**: Ensure skills reflect the project's actual C# architecture (`Accretion.Core` sim + Godot Node3D bridge) rather than naive GDScript conventions.
3. **Skill Discovery Compliance**: Frontmatter `name` must be lowercase and hyphenated; `description` must clearly articulate when to invoke the skill so Antigravity's progressive disclosure activates it accurately.
4. **Non-destructive Config Editing**: Existing MCP servers in `~/.gemini/config/mcp_config.json` (`github-mcp-server`, `google-developer-knowledge`, etc.) must be preserved when adding the `godot` server.
5. **Headless Verification Command Integrity**: Rules must specify the exact commands needed to verify builds (`dotnet test` and `godot_console.exe --headless -- --smoke`).

---

### Task 1: Mount Godot MCP Server in Antigravity Configuration

**Files:**
- Modify: `C:\Users\User\.gemini\config\mcp_config.json`

**Interfaces:**
- Consumes: Node.js runtime, `C:/Users/User/Desktop/Devour_The_Game/godot-mcp/build/index.js`, `C:/Godot/godot.exe`.
- Produces: `mcpServers.godot` accessible to Antigravity sessions.

- [ ] **Step 1: Check existing `mcp_config.json` content and backup**
Verify existing entries (`github-mcp-server`, `google-developer-knowledge`, `prisma-mcp-server`, `runpod`).

- [ ] **Step 2: Add `godot` server entry to `mcp_config.json`**
Configure `godot` with:
```json
"godot": {
  "command": "node",
  "args": [
    "C:/Users/User/Desktop/Devour_The_Game/godot-mcp/build/index.js"
  ],
  "env": {
    "GODOT_PATH": "C:/Godot/godot.exe",
    "DEBUG": "false",
    "READ_ONLY_MODE": "false"
  }
}
```

- [ ] **Step 3: Validate JSON syntax and structure**
Run PowerShell script or `node -e` to confirm `mcp_config.json` parses with zero errors.

---

### Task 2: Create Workspace Project Rules (`GEMINI.md`)

**Files:**
- Create: `c:\Users\User\Desktop\Devour_The_Game\GEMINI.md`

**Interfaces:**
- Consumes: Antigravity rule discovery walking workspace root.
- Produces: Project-wide operational guidelines for any Gemini agent acting in this repository.

- [ ] **Step 1: Draft `GEMINI.md` with ARPG & Godot C# standards**
Define:
- Project structure: `Game/` (Godot presentation), `Game/Accretion.Core/` (deterministic sim), `Game/Accretion.Tests/` (unit tests), `godot-mcp/` (editor bridge).
- Rule 1: **Composition over Inheritance**: Use modular components (`HitboxComponent`, `HurtboxComponent`, `HealthComponent`, `StatsComponent`) rather than bloated entity scripts.
- Rule 2: **Deterministic Sim Separation**: Game rules, combat math, and stats live in `Accretion.Core` (engine-agnostic C#, tick-driven, zero Godot scene dependencies). Godot nodes are strictly views and input transmitters.
- Rule 3: **Data-Driven Stat Scaling**: Reactive modifier formulas: `FinalStat = (Base + ΣFlat) * (1 + ΣIncreased) * Π(1 + More)`.
- Rule 4: **Tick Budget & Zero Heap Allocations**: No heap allocations inside `_Process`, `_PhysicsProcess`, or sim tick loops. Use pooling and preallocated buffers.
- Rule 5: **Node Reference Safety**: Guard against broken node paths; inspect scene trees via `godot-mcp` or use typed exported references.
- Rule 6: **Verification Standards**: Always verify changes with `dotnet build Game\Accretion.Game.csproj`, `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj`, and `C:\Godot\godot_console.exe --path Game --headless -- --smoke`.

- [ ] **Step 2: Save `GEMINI.md` and verify file size and formatting**
Verify `GEMINI.md` is within the 24,000-byte cap and contains clean GitHub-flavored markdown.

---

### Task 3: Author Skill 1 — `godot-arpg-combat-components`

**Files:**
- Create: `c:\Users\User\Desktop\Devour_The_Game\.agents\skills\godot-arpg-combat-components\SKILL.md`

**Interfaces:**
- Consumes: Antigravity progressive disclosure skill loader.
- Produces: Step-by-step guidance for authoring decoupled combat components in Godot 4 C#.

- [ ] **Step 1: Write `SKILL.md` with YAML frontmatter**
Frontmatter:
- `name: godot-arpg-combat-components`
- `description: Use when creating or refactoring combat mechanics, damage systems, hitboxes, hurtboxes, health, or status effects in Godot 4 (C# or GDScript).`

Content:
- Architecture of Hitbox (area dealing damage), Hurtbox (area receiving damage), and Health (state).
- Concrete C# implementations for `HitboxComponent` (Node3D/Area3D) with `DamagePayload` (BaseDamage, DamageType, Knockback, Crit, SourceId).
- `HurtboxComponent` handling invulnerability frames (i-frames), team filtering, and signal forwarding.
- `HealthComponent` pure state manager emitting `Damaged(amount, type)`, `Healed(amount)`, `Died()`.
- Checklist for implementing combat interactions without circular node dependencies.

- [ ] **Step 2: Verify frontmatter syntax and directory structure**
Verify `.agents/skills/godot-arpg-combat-components/SKILL.md` is formatted properly.

---

### Task 4: Author Skill 2 — `godot-resource-data-engine`

**Files:**
- Create: `c:\Users\User\Desktop\Devour_The_Game\.agents\skills\godot-resource-data-engine\SKILL.md`

**Interfaces:**
- Consumes: Antigravity progressive disclosure skill loader.
- Produces: Step-by-step guidance for data-driven stats, item definitions, and scaling math in Godot 4 C#.

- [ ] **Step 1: Write `SKILL.md` with YAML frontmatter**
Frontmatter:
- `name: godot-resource-data-engine`
- `description: Use when designing or implementing RPG stats, item affixes, equipment, buffs, or scaling calculation pipelines in Godot 4 (C# or GDScript).`

Content:
- Stat scaling architecture: Additive vs. Compound multipliers (`FinalStat = (Base + ΣFlat) * (1 + ΣIncreased) * Π(1 + More)`).
- Data modeling in C# (`Resource` / data records) for `ItemDef`, `AffixDef`, `StatModifier`.
- How to implement `DerivedStats` recomputation without performance overhead or state pollution.
- Serialization and persistence rules (`ToDict()` / `FromDict()` or binary serialization without saving raw scene trees).
- Unit testing guidelines for stat calculations outside the engine.

- [ ] **Step 2: Verify frontmatter syntax and directory structure**
Verify `.agents/skills/godot-resource-data-engine/SKILL.md` is formatted properly.

---

### Task 5: Author Skill 3 — `godot-fsm-contract`

**Files:**
- Create: `c:\Users\User\Desktop\Devour_The_Game\.agents\skills\godot-fsm-contract\SKILL.md`

**Interfaces:**
- Consumes: Antigravity progressive disclosure skill loader.
- Produces: Standardized pattern for component-based Finite State Machines for player control and enemy AI in Godot 4 C#.

- [ ] **Step 1: Write `SKILL.md` with YAML frontmatter**
Frontmatter:
- `name: godot-fsm-contract`
- `description: Use when building or refactoring character state machines, movement controllers, enemy AI behaviors, or action sequencing in Godot 4 (C# or GDScript).`

Content:
- Component-based FSM architecture: `StateMachine` node, individual `State` child nodes/classes (`IdleState`, `MoveState`, `AttackWindupState`, `AttackActiveState`, `StunState`).
- Dependency injection pattern: States accept the controller/context (`TController`), never querying siblings via brittle hardcoded paths.
- Lifecycle methods: `Enter()`, `Exit()`, `Update(double delta)`, `PhysicsUpdate(double delta)`, `HandleInput(InputEvent @event)`.
- Transition triggers and event bus decoupling.
- Concrete Godot C# sample implementation and common pitfalls (state re-entry, missing exit cleanup).

- [ ] **Step 2: Verify frontmatter syntax and directory structure**
Verify `.agents/skills/godot-fsm-contract/SKILL.md` is formatted properly.

---

### Task 6: End-to-End Verification

**Files:**
- Test: `C:\Users\User\.gemini\config\mcp_config.json`
- Test: `c:\Users\User\Desktop\Devour_The_Game\GEMINI.md`
- Test: `c:\Users\User\Desktop\Devour_The_Game\.agents\skills\*\SKILL.md`

- [ ] **Step 1: Verify `mcp_config.json` JSON validation and path accessibility**
Run PowerShell script to load `mcp_config.json` and ensure all paths exist.

- [ ] **Step 2: Verify workspace rule and skill discovery**
Ensure all 3 skills have valid YAML frontmatter and proper folder hierarchies.

- [ ] **Step 3: Run repository verification commands**
Run:
1. `dotnet build Game\Accretion.Game.csproj`
2. `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj`
Confirm zero build or test regressions.
