---
name: verify-and-walkthrough
description: Executes the full build, lint, and test verification loop and produces a reviewable Walkthrough Artifact. Use after completing any code implementation or bug fix.
---

# Verify and Walkthrough

Standardized verification and evidence capture loop for *Accretion* (`Game/Accretion.sln`, `Game/Accretion.Tests`, and Godot 4 headless/presentation checks).

## Prerequisites
- .NET 8.0 SDK (`Game/global.json`) and Godot 4.3+ Mono binaries installed (`C:\Godot\godot_console.exe`).
- Target implementation changes saved in the working tree.

## Steps
1. **Run the 4-Gate Build, Test & Smoke Loop** using [run-verification-gate.ps1](./scripts/run-verification-gate.ps1) or execute sequentially from the workspace root:
   - Gate 1 (Compile & Compiler Warnings): `dotnet build Game/Accretion.sln --nologo -v q`
   - Gate 2 (Debug Deterministic Suite): `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m`
   - Gate 3 (Release Zero-Allocation Suite): `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m`
   - Gate 4 (Godot Headless Smoke): `C:\Godot\godot_console.exe --path Game --headless -- --smoke`
2. **Verify UI / Shader / Web Surfaces (Conditional)**:
   - If `Game/src/`, `Game/scenes/`, or `Game/shaders/` changed, run `godot` MCP `run_project` + `get_debug_output` + `stop_project` and (for HUD/visual changes) `C:\Godot\godot_console.exe --path Game -- --capture-docs`.
   - If web/HTML/CSS surfaces were modified, invoke the browser subagent per `.agents/rules/frontend-verification.md` to inspect DOM, capture screenshots, and record flows.
3. **Run Static Boundary Check (Core/Presentation)**:
   - If `Game/Accretion.Core/` or `Game/src/` changed, run `accretion-core-auditor` or confirm zero `using Godot;` imports in `Accretion.Core` and intact `.gdignore` / `.uid` files.
4. **Generate the Walkthrough Artifact**:
   - Write `walkthrough.md` to the active session artifact directory and archive a timestamped copy under `.agents/artifacts/walkthroughs/` detailing:
     - Files created/modified and architectural rationale
     - Exact verification commands executed and pass/fail telemetry
     - Visual/browser verification results (when applicable) and rollback notes

## Verification
- Zero unhandled compiler warnings, build errors, or `.uid` mismatches
- 100% pass rate across Debug and Release xUnit suites (0 skipped)
- Headless smoke output contains `SMOKE OK`
- Walkthrough Artifact and `git status` / diff summary generated for review
