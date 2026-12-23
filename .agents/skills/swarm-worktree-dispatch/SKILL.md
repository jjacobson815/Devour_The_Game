---
name: swarm-worktree-dispatch
description: Creates isolated Git worktrees or shared workspaces, defines orthogonal file ownership locks, and dispatches parallel subagents. Use when parallelizing multi-module features or running /swarm workflows.
---

# Swarm Worktree Dispatch

Standardizes parallel multi-agent execution under `.agents/rules/swarm-orchestration.md` without merge conflicts or wasted Pro quota.

## Prerequisites
- Clean or explicitly stashed Git working tree (`git status --short`).
- Approved Implementation Plan Artifact defining shared C# contracts (`Defs.cs`, `Types.cs`, `Packets.cs`) upfront.
- Defined orthogonal file-ownership map so no two workers write to the same file.

## Steps
1. **Define File-Ownership Locks**:
   - Partition the plan into non-overlapping slices:
     - Worker A (`arpg-tier-balancer` / Hydrogen): `Game/Accretion.Core/`
     - Worker B (Hydrogen): `Game/Accretion.Tests/`
     - Worker C (`godot-shader-ui-specialist` / Hydrogen): `Game/src/`, `Game/scenes/`, `Game/shaders/`
     - Manager (`Orchestrator (Neon)`; optional escalation to `Orchestrator (Carbon)` for heavy physics/architecture planning): Sequentially owns `.csproj`, `.sln`, `project.godot`, and shared contracts.
2. **Provision Isolated Workspaces**:
   - Prefer Antigravity native `swarm` (`workspace: "share"` for concurrent builds/edits) or `invoke_subagent` (`Workspace: "share"` / `"branch"`).
   - When using manual Git worktrees from the repo root:
     ```powershell
     git worktree add ../wt-core -b feat/core-slice
     git worktree add ../wt-tests -b feat/tests-slice
     git worktree add ../wt-ui -b feat/ui-slice
     ```
3. **Dispatch Workers with Inlined Specs**:
   - Include exact struct signatures, target file paths, and non-goals in each worker brief so workers do not re-read broad vault docs.
   - Assign `accretion-core-auditor` (read-only, `Workspace: "inherit"`) to audit core/presentation boundaries once slices complete.
4. **Human Checkpoint & Integration**:
   - Present the unified diff and slice audit results to the user for approval before merging branches.
   - Merge slices sequentially, run `verify-and-walkthrough`, and prune temporary worktrees (`git worktree remove ../wt-*`).

## Verification
- Zero overlapping modified files across concurrent worker briefs
- `accretion-core-auditor` reports zero `[CRITICAL]` findings post-integration
- All 4 gates pass via `verify-and-walkthrough` after final merge and cleanup
