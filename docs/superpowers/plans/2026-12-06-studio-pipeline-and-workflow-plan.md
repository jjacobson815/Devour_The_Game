# Accretion Studio Pipeline & Automation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Stand up a clean Git baseline, v2.34+ workspace rules, a size-capped `npx repomix` + asset sync script for Google Drive (`Accretion_HQ`), and a reusable Antigravity `/run-workflow` invariant pipeline so external Google AI tools stay locked to repo truth.

**Architecture:** Clean and verify the uncommitted Milestone 5 + `BeautyCorner` working tree into a single baseline commit on `main`, refresh `AGENTS.md` and `GEMINI.md` to current v2.34+ models and `forward_plus` rendering, wire a deterministic PowerShell sync tool (`tools/sync_accretion_hq.ps1` + `repomix.config.json`) with offline staging fallback when `DriveFS` is unmounted, and ship an AST/schema-validated `/run-workflow` script (`tools/workflows/audit_accretion_invariants.py`).

**Tech Stack:** Git, PowerShell 5.1, Node.js 24 (`npx repomix`), Python 3.8+ (Antigravity `run_workflow` runtime), .NET 8 C# / Godot 4.7 (`godot_console.exe`).

**Spec:** `docs/superpowers/specs/2026-12-06-studio-workflow-and-area1-isometric-design.md` (Sections 1–5)

## Global Constraints

- Save all `.md`, `.json`, `.ps1`, and `.py` files as UTF-8 without BOM using `/` forward-slash paths where cross-platform.
- Keep `AGENTS.md` and `GEMINI.md` each strictly `< 24,000` bytes post-expansion with zero references to retired models (`Gemini 4 Argon`, `Gemini 3.8 Flash`, `Claude 4.6`, `GPT-OSS-120B`, `Gemini 3.1 Pro`) and zero hardcoded quota reset dates.
- Never run `git reset --hard`, `git clean -fdx`, or delete `.uid` / `.gdignore` files.
- Keep `repomix-accretion-core-and-game.md` strictly `< 2,097,152` bytes (`2 MB`) by excluding `*.png`, `*.jpg`, `*.mp4`, `*.uid`, `*.import`, `bin/`, `obj/`, and `.godot/`.
- Every `agent(...)` call in `tools/workflows/audit_accretion_invariants.py` must pass a valid JSON `schema` dict and never reference non-existent `SimClient.cs` or GUI `godot.exe` (must use `C:/Godot/godot_console.exe`).

## Review Focus

1. **Google Drive (`DriveFS`) unmounted (`G:\` offline) when running `sync_accretion_hq.ps1`:** Script must fall back cleanly to `$env:ACCRETION_HQ_DIR` (or `.agents/artifacts/accretion_hq_staging/`) with exit code `0` and print the staged path instead of crashing on a missing drive letter.
2. **Binary bloat in `repomix` bundle (`30+ MB` of `vault/` and `.agents/` PNGs):** `repomix.config.json` must restrict `include` to source/spec text globs and assert output file size `< 2 MB` with zero `.png` or `.uid` entries.
3. **Dirty working tree when `/run-workflow` spawns `workspace="branch"` Fixers:** Phase 1 discovery must detect uncommitted changes in the main tree and emit a clear warning / skip branch-spawning edits if uncommitted tracked files would be lost in a `HEAD` worktree clone.
4. **BOM or retired model leakage in `AGENTS.md` / `GEMINI.md`:** Rule audit test must verify zero UTF-8 BOM (`0xEF 0xBB 0xBF`), `< 24,000` bytes, `forward_plus` renderer parity with `Game/project.godot`, and zero matches for `Argon|3\.8 Flash|Claude 4\.6|GPT-OSS-120B`.
5. **Empty `04_Flow_Targets/` folder before user runs Google Flow:** `sync_accretion_hq.ps1` must create `.agents/artifacts/area1_targets/` cleanly and report `0 Flow target(s) synced (fallback active)` without throwing `ItemNotFoundException`.

---

## File Structure

- Modify: `AGENTS.md` — Update model routing table and renderer note (`forward_plus`) to v2.34+ invariants.
- Modify: `GEMINI.md` — Remove expired Nov 2026 Argon quota banner, replace retired model names with `Orchestrator (Neon)`, `Gemini 4 Carbon`, `Gemini 4 Neon`, `Gemini 4 Hydrogen`, and `Claude Opus/Sonnet 5.5` fallback.
- Create: `repomix.config.json` — Source-only Repomix configuration packing `Game/Accretion.Core/`, `Game/src/`, `Game/shaders/`, and `Game/Accretion.Tests/` into Markdown `< 2 MB`.
- Create: `tools/sync_accretion_hq.ps1` — Idempotent sync script building the Repomix bundle, mirroring `vault/` + specs, staging Flow Ingredients (`03_Flow_Ingredients/`), and pulling Flow Targets (`04_Flow_Targets/` -> `.agents/artifacts/area1_targets/`).
- Create: `tools/workflows/audit_accretion_invariants.py` — 4-phase Antigravity `/run-workflow` Python script auditing zero-alloc, determinism, and Core purity across real repo files and running `godot_console.exe` Gate 4.
- Create: `tools/tests/verify_studio_pipeline.ps1` — Deterministic PowerShell + Python verification suite exercising rule hygiene, Repomix size/exclusion invariants, offline `Accretion_HQ` sync, empty Flow target fallback, and workflow AST/schema validity.

---

### Task 1: Workspace Rule Hygiene & Clean `main` Baseline Commit

**Files:**
- Modify: `AGENTS.md:13-22,74-82`
- Modify: `GEMINI.md:107-138`
- Create: `tools/tests/verify_studio_pipeline.ps1`

**Interfaces:**
- Consumes: `Game/project.godot` (`renderer/rendering_method="forward_plus"`), `.agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1`
- Produces: Clean UTF-8 no-BOM `AGENTS.md` and `GEMINI.md` (`< 24,000` bytes each, zero retired model names) + verified baseline commit on `main`

- [ ] **Step 1: Write the failing rule-hygiene check in `tools/tests/verify_studio_pipeline.ps1`**

Create `tools/tests/verify_studio_pipeline.ps1` with `Test-RuleHygiene` asserting for both `AGENTS.md` and `GEMINI.md`:
- File length `< 24000` bytes and first 3 bytes != `0xEF, 0xBB, 0xBF` (Review Focus #4).
- Zero regex matches for `\b(Gemini 4 Argon|Orchestrator \(Argon\)|Gemini 3\.8 Flash|Claude 4\.6|GPT-OSS-120B|Gemini 3\.1)\b`.
- `AGENTS.md` contains `forward_plus` matching `Game/project.godot`.

- [ ] **Step 2: Run the rule-hygiene check to verify it fails**

Run: `powershell -ExecutionPolicy Bypass -File tools/tests/verify_studio_pipeline.ps1 -Check Rules`
Expected: FAIL reporting `Argon` / `3.8 Flash` matches in `AGENTS.md` and `GEMINI.md`.

- [ ] **Step 3: Update `AGENTS.md` and `GEMINI.md` (UTF-8 without BOM)**

- In `AGENTS.md`: Replace `Orchestrator (Argon) / Gemini 4 Argon` with `Orchestrator (Carbon) / Gemini 4 Carbon` (with `Claude Opus 5.5` low-quota fallback), replace `Gemini 3.8 Flash` with `Gemini 4 Hydrogen (Low/Medium)`, and update Engine Configuration checkpoint #4 from `renderer (mobile)` to `renderer (forward_plus)`.
- In `GEMINI.md`: Delete the expired `Temporary Quota Notice` block (`lines 109-110`) and update Section 7 (`Prompt Authoring Protocol`) to route orchestration/planning to `Orchestrator (Neon)` / `Gemini 4 Neon` / `Gemini 4 Carbon`, execution/UI/sweeps to `Gemini 4 Hydrogen`, and tight-quota fallback to `Claude Opus 5.5` / `Claude Sonnet 5.5`.

- [ ] **Step 4: Re-run rule check and full 4-gate suite, then commit clean `main` baseline**

Run:
```powershell
powershell -ExecutionPolicy Bypass -File tools/tests/verify_studio_pipeline.ps1 -Check Rules
powershell -ExecutionPolicy Bypass -File .agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1
```
Expected: `RULES OK`, `0 Warning(s)`, `0 Error(s)`, `122/122` Debug & Release xUnit pass, `SMOKE OK`.

- [ ] **Step 5: Stage and commit the clean M5 + Beauty Corner + v2.34 rule baseline on `main`**

```powershell
git add -A
git status --short
git commit -m "chore: checkpoint M5 orbital grid, beauty corner slice, and v2.34 agent rules"
```
Expected: `git status --short` outputs empty string (clean working tree ready for `workspace="branch"`).

---

### Task 2: Filtered Repomix Bundle & Google Drive `Accretion_HQ` Sync Script

**Files:**
- Create: `repomix.config.json`
- Create: `tools/sync_accretion_hq.ps1`
- Modify: `tools/tests/verify_studio_pipeline.ps1`

**Interfaces:**
- Consumes: `npx repomix`, `vault/*.md`, `docs/superpowers/specs/*.md`, `.agents/artifacts/beauty_corner/*.png`, `Game/assets/tier1/**`
- Produces: `tools/sync_accretion_hq.ps1 -TargetRoot <optional-path> [-SkipRepomix]` writing:
  - `<HQ>/01_Codebase/repomix-accretion-core-and-game.md` (`< 2 MB`)
  - `<HQ>/02_Specs_and_Vault/*.md`
  - `<HQ>/03_Flow_Ingredients/{pass2_lookdev_vfx.png, pass3_hero.png, trabecular_iridescent_albedo.png, crystal_shards.png}`
  - `<HQ>/04_Flow_Targets/` (and syncing any `flow_*.png` back into `.agents/artifacts/area1_targets/`)

- [ ] **Step 1: Add failing `Sync` tests in `tools/tests/verify_studio_pipeline.ps1`**

Add `Test-SyncAccretionHq` verifying:
- Running `tools/sync_accretion_hq.ps1` when `G:\` is offline (and `$env:ACCRETION_HQ_DIR` points to a temp test dir) exits `0` without Drive errors (Review Focus #1).
- Generated `01_Codebase/repomix-accretion-core-and-game.md` exists, is `> 50 KB` and `< 2,097,152` bytes, contains `SimHost.cs` and `BeautyArpgHud.cs`, and contains zero `.png` or `.uid` file blocks (Review Focus #2).
- `03_Flow_Ingredients/` contains all 4 Flow Ingredient PNGs, and an empty `04_Flow_Targets/` creates `.agents/artifacts/area1_targets/` cleanly with exit code `0` (Review Focus #5).
- Dropping a dummy `flow_isometric_field_target.png` into `04_Flow_Targets/` and re-running copies it into `.agents/artifacts/area1_targets/flow_isometric_field_target.png` (clean up dummy file after assertion).

- [ ] **Step 2: Run the `Sync` check to verify it fails**

Run: `powershell -ExecutionPolicy Bypass -File tools/tests/verify_studio_pipeline.ps1 -Check Sync`
Expected: FAIL (`repomix.config.json` and `tools/sync_accretion_hq.ps1` not found).

- [ ] **Step 3: Implement `repomix.config.json` and `tools/sync_accretion_hq.ps1`**

- `repomix.config.json`: `"output": { "filePath": ".agents/artifacts/repomix-accretion-core-and-game.md", "style": "markdown", "removeComments": false }`, `"include": ["Game/Accretion.Core/**/*.cs", "Game/src/**/*.cs", "Game/shaders/**/*.gdshader", "Game/Accretion.Tests/**/*.cs"]`, `"ignore": { "customPatterns": ["**/bin/**", "**/obj/**", "**/.godot/**", "**/*.uid", "**/*.png", "**/*.import"] }`.
- `tools/sync_accretion_hq.ps1`: Resolve `$TargetRoot` via parameter -> `$env:ACCRETION_HQ_DIR` -> auto-detected Google Drive `My Drive/Accretion_HQ` across `G:..Z:` -> fallback `.agents/artifacts/accretion_hq_staging`. Run `npx --yes repomix --config repomix.config.json`, assert bundle `< 2MB`, copy bundle + `vault/*.md` + `docs/superpowers/specs/*.md` + the 4 Flow Ingredient PNGs, and sync `04_Flow_Targets/flow_*.png` -> `.agents/artifacts/area1_targets/`.

- [ ] **Step 4: Run `Sync` verification test**

Run: `powershell -ExecutionPolicy Bypass -File tools/tests/verify_studio_pipeline.ps1 -Check Sync`
Expected: PASS (`SYNC OK` with bundle size printed `< 2.0 MB`).

- [ ] **Step 5: Commit Repomix config and `Accretion_HQ` sync script**

```powershell
git add repomix.config.json tools/sync_accretion_hq.ps1 tools/tests/verify_studio_pipeline.ps1 .gitignore
git commit -m "feat(tools): add filtered repomix config and Accretion_HQ Drive sync script"
```
*(Ensure `.agents/artifacts/accretion_hq_staging/` and `.agents/artifacts/repomix-accretion-core-and-game.md` are ignored in `.gitignore` so generated bundles never dirty `git status`.)*

---

### Task 3: Reusable Antigravity `/run-workflow` Invariant Script

**Files:**
- Create: `tools/workflows/audit_accretion_invariants.py`
- Create: `tools/tests/test_workflow_syntax.py`
- Modify: `tools/tests/verify_studio_pipeline.ps1`

**Interfaces:**
- Consumes: Antigravity `run_workflow` primitives (`phase`, `parallel`, `agent`, `log`, `WORKSPACES`, `args`)
- Produces: `tools/workflows/audit_accretion_invariants.py` executable via `run_workflow(ScriptPath="c:/Users/User/Desktop/Devour_The_Game/tools/workflows/audit_accretion_invariants.py", Description="Audit Accretion determinism, zero-alloc, and 4-step gate")`

- [ ] **Step 1: Write `tools/tests/test_workflow_syntax.py` and wire `-Check Workflow` in `verify_studio_pipeline.ps1`**

`test_workflow_syntax.py` parses `tools/workflows/audit_accretion_invariants.py` with `ast.parse(..., feature_version=(3, 8))` (handling top-level `await` via async wrapper) and asserts:
- Calls `phase(...)` for all 4 phases (`Discover`, `Parallel Audit`, `Isolated Worktree Fixes`, `Final Gate`).
- Every `agent(...)` AST call node includes keyword `schema=`.
- Zero occurrences of `"SimClient.cs"` or `"godot.exe"` (must use `"godot_console.exe"`).
- Includes dirty-working-tree safety check before `workspace="branch"` (Review Focus #3).

- [ ] **Step 2: Run `-Check Workflow` to verify it fails**

Run: `powershell -ExecutionPolicy Bypass -File tools/tests/verify_studio_pipeline.ps1 -Check Workflow`
Expected: FAIL (`audit_accretion_invariants.py` missing).

- [ ] **Step 3: Implement `tools/workflows/audit_accretion_invariants.py`**

Implement the 4-phase workflow script:
- **Phase 1 (`Discover`)**: `agent(type_name="research", model="flash")` inspects `git status --porcelain` + `git diff --name-only main` under `Game/Accretion.Core/` and `Game/src/`, returning `{dirty_tracked: bool, files: [str]}` (falling back to real hot-path files: `GravityWorld.cs`, `Arena.cs`, `RivalBrain.cs`, `Singularity.cs`, `SimHost.cs`, `TierSpawner.cs`, `GameRoot.cs`, `ArenaView.cs`, `MultiMeshBridge.cs`, `HudOverlay.cs`).
- **Phase 2 (`Parallel Audit`)**: `parallel(files, ...)` with `type_name="research"`, `model="flash"`, structured `schema` `{file, clean, findings: [{severity, category, line, issue, suggested_fix}]}` checking zero-alloc hot paths, determinism (`DetRng`, ascending `BodyIndex`), and zero `using Godot;` in `Accretion.Core`.
- **Phase 3 (`Isolated Worktree Fixes`)**: Skips `workspace="branch"` edits with an explicit `log("WARNING: Dirty tracked files detected; commit first before branch auto-fix")` if `dirty_tracked` is true (unless `args.get("audit_only", False)` is set); otherwise spawns `parallel` Fixers (`workspace="branch"`, `model="pro"`) running all 4 gates (`dotnet build Game/Accretion.sln --nologo -v q`, Debug `dotnet test`, Release `dotnet test`, `C:/Godot/godot_console.exe --path Game --headless -- --smoke`).
- **Phase 4 (`Final Gate`)**: Runs `accretion-gatekeeper` / `verification-auditor` (`workspace="inherit"`, `model="flash"`) when no branch fixes ran, logging a concise Markdown verdict table.

- [ ] **Step 4: Run full pipeline verification (`All` checks + 4-gate suite)**

Run:
```powershell
powershell -ExecutionPolicy Bypass -File tools/tests/verify_studio_pipeline.ps1 -Check All
powershell -ExecutionPolicy Bypass -File .agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1
```
Expected: `RULES OK`, `SYNC OK`, `WORKFLOW OK`, and `ALL 4 GATES PASSED`.

- [ ] **Step 5: Commit `/run-workflow` invariant script and tests**

```powershell
git add tools/workflows/audit_accretion_invariants.py tools/tests/test_workflow_syntax.py tools/tests/verify_studio_pipeline.ps1
git commit -m "feat(workflow): add AST-verified audit_accretion_invariants dynamic workflow"
```
