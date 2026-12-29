# Accretion Workspace Agent Protocol

## Overview & Stack
**Accretion (*Devour The Game*)** is a 2.5D deterministic ARPG on **Godot 4.3+ (.NET 8.0 C# Mono)** and **xUnit**.
- **60 Hz Sim (Pure C#, no Godot)**: `Game/Accretion.Core/` (`SimHost.cs`, `GravityWorld.cs`, `Singularity.cs`, `Defs.cs`, `RivalBrain.cs`, `TierSpawner.cs`, `Packets.cs`, `SaveCodec.cs`).
- **Tests**: `Game/Accretion.Tests/` (`PhysicsTests.cs`, `RpgTests.cs`, `NetAndSaveTests.cs`, `PacingBalanceTests.cs`).
- **Presentation**: `Game/src/` (`GameRoot.cs`, `ArenaView.cs`, `MultiMeshBridge.cs`, `HudOverlay.cs`, `SingularityVisual.cs`), `Game/scenes/`, `Game/shaders/`.
- **Specs & Guardrails**: `vault/00_Dashboard.md`, `GEMINI.md`, `.agents/rules/workspace-guardrails.md`.

## The Web Game (`web/`) Is the Current Game
**Work on Accretion means the browser game in `web/`, unless a task names the Godot version.** `main` does not contain it. The sections on Godot below apply to `Game/` only.
- **Branches**: the test copy is `claude/levels-4-6`. The main game is `claude/max-accretion`, which changes only when Jerry says so.
- **Source**: `web/src.html` plus the parts in `web/chase/`, `web/far/`, `web/kit/`, `web/sound/`, `web/tissue.jpg` and `Game/assets/`. `web/index.html` is built from them: never edit it by hand. Run `python web/pack.py` and commit the page together with its sources.
- **Work**: start a branch from the newest `claude/levels-4-6` and open a pull request into it. Don't push to it directly.
- **Tests**, one command for all of them, about 6 minutes; name some to run only those (`node web/tests/all.cjs chase embers`):
```
npm install --no-save playwright@1.63.0 three@0.128.0 && npx playwright install chromium
python -m pip install numpy pillow
node web/tests/all.cjs
```
- GitHub runs the same command on every pull request into `claude/levels-4-6` (`.github/workflows/web-tests.yml`). A new test in `web/tests/` calls `did()` for each check and ends with `finish()` (`finish.cjs`), and goes on the list in `all.cjs` with its number of checks. Never skip or loosen a test to get a pass: say what is wrong with it in the pull request.
- **Not covered**: most tests switch the 3D drawing off, and none can judge fun, real phones, real speed or how it sounds. The recordings are not in this public repository, so on GitHub made-up tones stand in for them.
- **Reviews**: a review names the reviewer and the full commit and is written on the pull request. A new commit needs a new review, and nobody reviews their own work. All agents use the same GitHub account, so a comment there is never Jerry's approval.

## Layer 1 Routing (v2.42)
- **Orchestrator (Neon) / Gemini 4 Neon**: Default `/plan` and `/swarm` coordinator; delegates `Game/src/` presentation/shaders, tests, and 4-gate runs to **Gemini 4 Hydrogen** (escalates after 2 failures).
- **Orchestrator (Carbon) / Gemini 4 Carbon**: Deep `Game/Accretion.Core/` physics/ARPG math, save/netcode schemas, and critical audits (**Claude Opus 5.5** quota fallback).
- **Lookups & Fan-Out**: Check `.agents/artifacts/` and `docs/walkthrough.md` first; use `/btw` for read-only lookups and `/run-workflow` for multi-file sweeps.

## Build, Test & Smoke Commands
Run via `.agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1` or directly (`Game/Accretion.sln` builds all C#):
```powershell
dotnet build Game/Accretion.sln --nologo -v q
dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m
dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m
C:\Godot\godot_console.exe --path Game --headless -- --smoke
```
*Gate 4 must print `SMOKE OK`. Always run `dotnet build` before launching Godot CLI or `godot` MCP `run_project`.*

## Manual Test Cases (ON HOLD until the game is published)
**On hold since 2026-12-26, Jerry's decision, until Accretion is published on Steam or the Play Store.** Until then, do not update `docs/test-cases.csv` or its sheet, and do not ask Jerry to run the cases. Expect the file to be out of date: before the hold ends, check every case against the current game. The rules below apply again once it ends.

Jerry tests the game by hand from `docs/test-cases.csv`. It covers the web version (`web/`, the current game) and the Godot version.
- A change that adds, alters or removes something a player can see, hear or do updates `docs/test-cases.csv` **in the same pull request**, or in the same commit where work goes straight to a branch. Set `Changed` to that day.
- New cases get the next free ID. Never reuse or renumber an ID. Delete the row of a feature that is gone.
- One thing per case, plain words, exact button names, and only results you have confirmed on the build. Say known faults in the case.
- If nothing needs updating, say so in the pull request.
- After the merge, whoever has Google Drive access copies the changed rows by ID into the sheet "Accretion test cases" (Drive folder "Test cases"), columns A to H only. Result, Tested on and Notes are Jerry's: never overwrite them.

## Layer 4 & 5: Artifacts & Subagents (`.agents/agents/`)
Archive plans/audits/walkthroughs under `.agents/artifacts/`.
- `accretion-core-auditor`: Read-only static invariant & zero-alloc audit (`Game/Accretion.Core/`, `Game/src/`).
- `accretion-gatekeeper`: Sequential 4-gate build/test/smoke runner (`Game/Accretion.sln`, `Game/Accretion.Tests/`).
- `arpg-tier-balancer`: Scale tier math, RivalBrain FSM, design sync (`Game/Accretion.Core/Rpg/`, `TierSpawner.cs`, `vault/`).
- `godot-shader-ui-specialist`: 2.5D shaders, MultiMesh, Steam Deck/1080p HUD (`Game/src/`, `Game/scenes/`, `Game/shaders/`).
