# Accretion Workspace Agent Protocol

## Overview & Stack
**Accretion (*Devour The Game*)** is a 2.5D deterministic ARPG on **Godot 4.3+ (.NET 8.0 C# Mono)** and **xUnit**.
- **Authoritative 60 Hz Sim (Pure C#, zero Godot APIs)**: `@Game/Accretion.Core/` (`SimHost.cs`, `GravityWorld.cs`, `Singularity.cs`, `Defs.cs`, `RivalBrain.cs`, `TierSpawner.cs`, `Packets.cs`, `SaveCodec.cs`).
- **Deterministic Tests**: `@Game/Accretion.Tests/` (`PhysicsTests.cs`, `RpgTests.cs`, `NetAndSaveTests.cs`, `PacingBalanceTests.cs`).
- **Godot Presentation Layer**: `@Game/src/` (`GameRoot.cs`, `ArenaView.cs`, `MultiMeshBridge.cs`, `HudOverlay.cs`, `SingularityVisual.cs`), `@Game/scenes/`, `@Game/shaders/`.
- **Design Vault & Canonical Specs**: `@vault/00_Dashboard.md`, `@GEMINI.md`.

## Layer 1 & v2.34 Workflow Hooks
Generic Layer 1/2/3/5 mechanics (encoding, context budgets, flat discovery, plugin packaging) defer to global `five-layer-os`. Accretion-specific mappings:
- **Model Routing (v2.34)**:
  - **Orchestrator (Neon) / Gemini 4 Neon**: Default `/plan` coordinator and reviewer; delegates file edits, Godot presentation/shaders (`Game/src/`, `Game/scenes/`, `Game/shaders/`), test scaffolding, and 4-gate runs to **Gemini 4 Hydrogen** (auto-escalates back to Neon after 2 failed verification steps).
  - **Orchestrator (Carbon) / Gemini 4 Carbon**: Reserve for deep `Game/Accretion.Core/` deterministic physics/ARPG math, save/netcode schema reviews, and critical diff audits (with **Claude Opus 5.5** fallback when Gemini quota is tight).
  - **Gemini 4 Hydrogen (`Low`/`Medium`)**: Parallel read-only sweeps, scoped edits, and `vault/` documentation updates.
- **Artifact Chaining (`/plan`)**: Read prior plans/walkthroughs in `@.agents/artifacts/` and `@docs/walkthrough.md` before re-scanning the repository.
- **Mid-Task Lookups (`/btw`)**: Use `/btw` (or `Ctrl+E` from integrated terminal output) for read-only lookups (`Defs.cs` formulas, test logs, Godot smoke output) without interrupting active execution.
- **Dynamic Fan-Out (`/run-workflow`)**: Use `/run-workflow` (via `five-layer-os` `layer3-dynamic-workflow`) for deterministic multi-file boundary/zero-alloc sweeps across `Game/Accretion.Core/` and `Game/src/` or staged test-then-fix pipelines.

## Build, Test & Smoke Commands
Run sequentially from repository root via `.agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1` or directly (`Game/Accretion.sln` builds all C# assemblies):
```powershell
dotnet build Game/Accretion.sln --nologo -v q
dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m
dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m
C:\Godot\godot_console.exe --path Game --headless -- --smoke
```
*Gate 4 must print `SMOKE OK`. Always run `dotnet build` before launching Godot CLI or `godot` MCP `run_project`.*

## Layer 4: Artifact Persistence & Walkthrough Contract
- Archive cross-session plans, audits, and verification walkthroughs under `@.agents/artifacts/` (`plans/`, `walkthroughs/`, `audits/`).
- Every completed implementation task must output a **Walkthrough Artifact** listing modified files, architectural rationale, exact command outputs, and UI/browser verification results (when applicable).

## Layer 5: Subagent Module Ownership (`.agents/agents/`)
| Subagent | Owned Scope | Mode / Role |
| :--- | :--- | :--- |
| `accretion-core-auditor` | `Game/Accretion.Core/`, `Game/src/` | Read-only static invariant & zero-alloc audit |
| `accretion-gatekeeper` | `Game/Accretion.sln`, `Game/Accretion.Tests/` | Sequential 4-gate build/test/smoke runner |
| `arpg-tier-balancer` | `Game/Accretion.Core/Rpg/`, `TierSpawner.cs`, `vault/` | Scale tier math, RivalBrain FSM, design sync |
| `godot-shader-ui-specialist` | `Game/src/`, `Game/scenes/`, `Game/shaders/` | 2.5D shaders, MultiMesh, Steam Deck/1080p HUD |

@[Workspace Guardrails](GUARDRAILS.md)