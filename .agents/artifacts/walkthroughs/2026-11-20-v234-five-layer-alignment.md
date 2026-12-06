# Walkthrough: Accretion Five-Layer Alignment with Antigravity v2.34 (`five-layer-os`)

## 1. Summary of Changes

### Modified Files
- [AGENTS.md](file:///c:/Users/User/Desktop/Devour_The_Game/AGENTS.md) (`3,870 B` raw / `6,496 B` expanded with `GUARDRAILS.md` / `~1,624 tok`, UTF-8 without BOM, no YAML frontmatter):
  - Deferred generic Layer 1/2/3/5 mechanics (encoding, budgets, flat discovery, plugin packaging) to global `five-layer-os`.
  - Updated model routing to **Orchestrator (Neon) / Gemini 4 Neon** as default `/plan` coordinator/reviewer delegating edits, Godot presentation/shaders, tests, and 4-gate runs to **Gemini 4 Hydrogen**, reserving **Orchestrator (Argon) / Gemini 4 Argon** for deep `Game/Accretion.Core/` deterministic math/schema audits (honoring `@GEMINI.md` quota notices) and **Gemini 3.8 Flash** for parallel read-only scans and `vault/` updates.
  - Added v2.34 hooks for `/btw` (including integrated terminal `Ctrl+E`) and `/run-workflow` (`five-layer-os` `layer3-dynamic-workflow`).
  - Preserved Overview & Stack, sequential 4-gate commands (linking `run-verification-gate.ps1`), Layer 4 artifact persistence, Layer 5 subagent ownership table, and `@[Workspace Guardrails](GUARDRAILS.md)`.
- [swarm-orchestration.md](file:///c:/Users/User/Desktop/Devour_The_Game/.agents/rules/swarm-orchestration.md) (`2,075 B`, `trigger: model_decision`, UTF-8 without BOM):
  - Updated Manager Agent to `Orchestrator (Neon)` (listing `Orchestrator (Argon)` as optional escalation for heavy physics/architecture planning), keeping all file-ownership locks, slices, and checkpoints intact.
- [SKILL.md](file:///c:/Users/User/Desktop/Devour_The_Game/.agents/skills/swarm-worktree-dispatch/SKILL.md) (`2,481 B`, UTF-8 without BOM):
  - Updated Manager reference to `Orchestrator (Neon)` (with optional `Orchestrator (Argon)` escalation) and updated quota wording to `Pro quota`, keeping all worktree commands, file locks, and verification gates intact.

### Deleted Files
- `.agents/rules.json`: Removed because it used a `~` path (`~/.gemini/config/rules`), redundantly registered standard discovery directories (`.agents/rules` and `~/.gemini/config/rules`), and `.agents/rules/` has 0 nested subdirectories.
- `.agents/skills/skill-writer/` (`SKILL.md` and `resources/SKILL_TEMPLATE.md`): Removed because both files were byte-for-byte identical to `~/.gemini/config/skills/skill-writer/` and contained zero Accretion-specific rules or paths.

### Preserved Domain Assets (Untouched)
- [GEMINI.md](file:///c:/Users/User/Desktop/Devour_The_Game/GEMINI.md), [GUARDRAILS.md](file:///c:/Users/User/Desktop/Devour_The_Game/GUARDRAILS.md), [.agents/mcp_config.json](file:///c:/Users/User/Desktop/Devour_The_Game/.agents/mcp_config.json)
- `.agents/agents/*` (`accretion-core-auditor.md`, `accretion-gatekeeper.md`, `arpg-tier-balancer.md`, `godot-shader-ui-specialist.md`)
- Prior `.agents/artifacts/*`
- `.agents/rules/architecture-and-migrations.md`, `code-style-and-testing.md`, `frontend-verification.md`, `release-audit-checklist.md`
- `.agents/skills/verify-and-walkthrough/` (including [run-verification-gate.ps1](file:///c:/Users/User/Desktop/Devour_The_Game/.agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1)), `godot-arpg-combat-components/`, `godot-fsm-contract/`, `godot-resource-data-engine/`

---

## 2. Skill Diff Summary (`.agents/skills/` vs. `~/.gemini/config/skills/`)

| Skill | SHA-256 Status vs. Global | Domain Role | Outcome |
| :--- | :--- | :--- | :--- |
| `godot-arpg-combat-components` | Identical (`SKILL.md`) | Accretion/Godot domain | **Kept** |
| `godot-fsm-contract` | Identical (`SKILL.md`) | Accretion/Godot domain | **Kept** |
| `godot-resource-data-engine` | Identical (`SKILL.md`) | Accretion/Godot domain | **Kept** |
| `verify-and-walkthrough` | Identical (`SKILL.md`, `scripts/run-verification-gate.ps1`) | Accretion 4-gate verification | **Kept** |
| `swarm-worktree-dispatch` | Identical prior to edit; updated for `Orchestrator (Neon)` | Accretion swarm dispatch | **Kept & Updated** |
| `skill-writer` | Identical (`SKILL.md`, `resources/SKILL_TEMPLATE.md`) | Generic meta-skill (non-domain) | **Removed** |

---

## 3. Verification Results

### Encoding & BOM Check
- `AGENTS.md`: `3870 B | BOM=False`
- `.agents/rules/swarm-orchestration.md`: `2075 B | BOM=False`
- `.agents/skills/swarm-worktree-dispatch/SKILL.md`: `2481 B | BOM=False`

### Context Budget & Hygiene Audit (`audit-context-budget.py`)
1. `python "$env:USERPROFILE\.gemini\config\plugins\five-layer-os\scripts\audit-context-budget.py" --strict`:
   - `Global/Plugin always_on`: `~1255 / 4000 tokens (31.4%)`
   - `Aggregate always_on`: `~1255 / 20000 tokens (6.3%)`
   - `Findings: 0 errors, 0 warnings.` (exit code `0`)
2. `python "$env:USERPROFILE\.gemini\config\plugins\five-layer-os\scripts\audit-context-budget.py" --workspace . --strict`:
   - `Global/Plugin always_on`: `~1255 / 4000 tokens (31.4%)`
   - `Aggregate always_on`: `~4962 / 20000 tokens (24.8%)` (under the 25% / `5,000`-token ceiling)
   - `Findings: 0 errors, 0 warnings.` (exit code `0`) across global rules (`~/.gemini/AGENTS.md`, `cross-project-invariants.md`, `godot-csharp-standards.md`), `five-layer-os`, and `Devour_The_Game` workspace (`AGENTS.md`, `GEMINI.md`, and all 5 `.agents/rules/*.md` files).

*Note: An initial sandboxed run falsely scanned the already-disabled `android-cli-plugin` because `load_json_safe()` swallowed `PermissionError` when reading `~/.gemini/config/config.json` inside the sandbox, causing `is_plugin_enabled()` to fall back to `plugin.json`. Re-running with read access to `config.json` properly skipped the disabled plugin and returned exit code `0`.*

### Accretion 4-Gate Verification (`run-verification-gate.ps1`)
Executed via `powershell -NoProfile -ExecutionPolicy Bypass -File .agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1` (run outside sandbox after sandboxed `dotnet build` hit MSBuild server / registry telemetry restrictions):
- **Gate 1 (`dotnet build Game/Accretion.sln --nologo -v q`)**: `Build succeeded. 0 Warning(s), 0 Error(s)`
- **Gate 2 (`dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --no-build --nologo -v m`)**: `Passed! - Failed: 0, Passed: 122, Skipped: 0, Total: 122`
- **Gate 3 (`dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m`)**: `Passed! - Failed: 0, Passed: 122, Skipped: 0, Total: 122`
- **Gate 4 (`C:\Godot\godot_console.exe --path Game --headless -- --smoke`)**: `SMOKE OK ticks=600 tier=1 mass=-13.840 level=1 consumed=415`
- Result: `ALL 4 GATES PASSED` (exit code `0`)
