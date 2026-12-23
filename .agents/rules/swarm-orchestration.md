---
trigger: model_decision
description: "Apply when decomposing features for parallel /swarm execution, multi-agent teamwork, or Git worktree isolation."
---

# Swarm & Parallel Subagent Orchestration Rules

## 1. Manager-Worker Pattern
- **Manager Agent (`Orchestrator (Neon)`; optional escalation to `Orchestrator (Carbon)` for heavy physics/architecture planning)**:
  - Owns high-level objective decomposition, pure-C# interface contracts (`Defs.cs`, `Types.cs`, `Packets.cs`), Git worktree or isolated workspace creation (`workspace: "share"` or `git worktree add`), and final integration merges.
  - Publishes explicit file-ownership locks and acceptance tests before spawning workers.
- **Worker Subagents (`Gemini 4 Hydrogen` & Domain Specialists)**:
  - Execute concurrently only on orthogonal module slices with zero overlapping file writes:
    - **Slice A — Core Simulation / Balance**: `Game/Accretion.Core/` (`arpg-tier-balancer` or Hydrogen worker).
    - **Slice B — Deterministic xUnit Tests**: `Game/Accretion.Tests/` (Hydrogen worker).
    - **Slice C — Godot Presentation & Shaders**: `Game/src/`, `Game/scenes/`, `Game/shaders/` (`godot-shader-ui-specialist` or Hydrogen worker).
    - **Slice D — Static Audit & 4-Gate QA**: `accretion-core-auditor` (read-only) followed by `accretion-gatekeeper` (sequential 4-gate verifier).

### Coordinator & Escalation (v2.42)
- **Coordinator**: For Accretion, `Orchestrator (Neon)` coordinates `/swarm`, even where a global skill names `Orchestrator (Carbon)`. Use Carbon for `Game/Accretion.Core/` physics, save/netcode schemas, and critical audits.
- **Plan first**: `/swarm` starts only from an approved implementation plan.
- **Escalate after 2**: After 2 failed verification steps, a Hydrogen worker hands the task to Neon.
- **Stop after 3**: After 3 consecutive failures on the same error, all agents stop and inspect the root cause (`workspace-guardrails.md`). Escalating does not reset this count.

## 2. File-Boundary Lock Protocol
- Assign every writable file or directory exclusively to one worker in its brief.
- **Shared Config Serialization**: Never allow two parallel workers to edit `Game/Accretion.sln`, `.csproj` files, `Game/project.godot`, or the same `.tscn` / `.uid` pair simultaneously; the Manager Agent applies project-file updates sequentially during integration.

## 3. Mandatory Human Checkpoints
Stop and obtain explicit user approval before:
- Merging parallel `/swarm` branches or worktrees back into the primary branch.
- Modifying `SaveCodec` schemas, `Packets.cs` wire formats, NuGet dependencies, or external services.
- Executing `git push`, PR creation, or destructive cleanup commands.
