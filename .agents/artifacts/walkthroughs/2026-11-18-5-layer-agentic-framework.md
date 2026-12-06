# Walkthrough: 5-Layer Progressive Agentic Framework (Google AI Pro Edition)

## 1. Summary of Scaffolded Architecture

The **5-Layer Progressive Agentic Framework** has been implemented across **Accretion (`Devour_The_Game`)** and the global `~/.gemini/` configuration baseline, tailored to the repository's **Godot 4.7.2 (.NET 8.0 C# Mono)** + **xUnit** + **Obsidian `vault/`** architecture. No legacy `.agents/workflows/` or `.claude/` directories were present, so no `.bak` conversions were required.

### 5-Layer File Tree

```text
C:/Users/User/.gemini/                                        # Global Machine Baseline
├── AGENTS.md                                                 # Always-on cross-project workflow & Argon/Hydrogen routing (1,563 B)
└── config/rules/
    ├── cross-project-invariants.md                           # trigger: always_on (750 B)
    └── godot-csharp-standards.md                             # trigger: glob ("*.cs, *.gd, *.gdshader, *.tscn, project.godot") (1,392 B)

C:/Users/User/Desktop/Devour_The_Game/                        # Workspace Root
├── AGENTS.md                                                 # Layer 1 & 2 always-on protocol, no YAML frontmatter (3,555 B)
├── GUARDRAILS.md                                             # Shared guardrails included via @[Workspace Guardrails](GUARDRAILS.md) (2,664 B)
├── GEMINI.md                                                 # Existing workspace engineering & prompt rules (8,264 B, preserved)
└── .agents/
    ├── rules.json                                            # Layer 2 manifest (inherits ~/.gemini/config/rules, registers .agents/rules)
    ├── mcp_config.json                                       # Layer 5 MCP config (godot + git-inspector stdio, google-developer-knowledge serverUrl, disabledTools)
    ├── rules/
    │   ├── code-style-and-testing.md                         # Layer 2: trigger: glob ("*.cs, *.gdshader, *.tscn, *.csproj, *.sln") (1,834 B)
    │   ├── architecture-and-migrations.md                    # Layer 2: trigger: model_decision (2,072 B)
    │   ├── release-audit-checklist.md                        # Layer 2: trigger: manual (2,021 B)
    │   ├── frontend-verification.md                          # Layer 4: trigger: glob (Godot HUD/shader + Browser Subagent protocol) (2,243 B)
    │   └── swarm-orchestration.md                            # Layer 5: trigger: model_decision (Manager-Worker + file locks) (1,989 B)
    ├── skills/
    │   ├── skill-writer/
    │   │   ├── SKILL.md                                      # Layer 3 meta-skill
    │   │   └── resources/SKILL_TEMPLATE.md
    │   ├── verify-and-walkthrough/
    │   │   ├── SKILL.md                                      # Layer 3 4-gate verification & walkthrough skill
    │   │   └── scripts/run-verification-gate.ps1
    │   ├── swarm-worktree-dispatch/
    │   │   └── SKILL.md                                      # Layer 3 Git worktree / parallel subagent dispatch skill
    │   ├── godot-arpg-combat-components/SKILL.md             # Existing (preserved)
    │   ├── godot-fsm-contract/SKILL.md                       # Existing (preserved)
    │   └── godot-resource-data-engine/SKILL.md               # Existing (preserved)
    ├── artifacts/
    │   ├── README.md                                         # Layer 4 persistent session chaining convention (plans/, walkthroughs/, audits/)
    │   └── walkthroughs/
    │       └── 2026-11-18-5-layer-agentic-framework.md       # Archived copy of this walkthrough
    └── agents/                                               # Existing specialized subagents (preserved)
        ├── accretion-core-auditor.md
        ├── accretion-gatekeeper.md
        ├── arpg-tier-balancer.md
        └── godot-shader-ui-specialist.md
```

---

## 2. Context Budget & `always_on` Token Allocation

Verified via `verify_framework.ps1`:

| Rule File | Scope | Trigger | Size (Bytes) | Words | Est. Tokens (`bytes/4`) | % of 20k Budget |
| :--- | :--- | :--- | ---: | ---: | ---: | ---: |
| [GEMINI.md](file:///C:/Users/User/Desktop/Devour_The_Game/GEMINI.md) | Workspace | Always-On | 8,264 B | 1,098 | ~2,066 | 10.33% |
| [AGENTS.md](file:///C:/Users/User/Desktop/Devour_The_Game/AGENTS.md) | Workspace | Always-On | 3,555 B | 416 | ~889 | 4.45% |
| [GUARDRAILS.md](file:///C:/Users/User/Desktop/Devour_The_Game/GUARDRAILS.md) | Workspace (included) | Always-On | 2,664 B | 318 | ~666 | 3.33% |
| [AGENTS.md](file:///C:/Users/User/.gemini/AGENTS.md) | Global | Always-On | 1,563 B | 206 | ~391 | 1.96% |
| [cross-project-invariants.md](file:///C:/Users/User/.gemini/config/rules/cross-project-invariants.md) | Global | `always_on` | 750 B | 89 | ~188 | 0.94% |
| **Total `always_on`** | **Global + Workspace** | **Always-On** | **16,796 B** | **2,127** | **~4,199** | **21.00%** |

- **`AGENTS.md` + `GUARDRAILS.md` expanded**: **6,219 B (~1,555 est. tokens)** — well under the **3,000-token** target and **24,000-byte** per-file cap.
- **Aggregate `always_on` consumption**: **21.00%** of the **20,000-token** budget (below the `< 25%` / `5,000`-token ceiling).
- **On-Demand / Progressive Disclosure Rules** (`0` upfront `always_on` tokens):
  - `code-style-and-testing.md` (`glob`, 1,834 B)
  - `architecture-and-migrations.md` (`model_decision`, 2,072 B)
  - `release-audit-checklist.md` (`manual`, 2,021 B)
  - `frontend-verification.md` (`glob`, 2,243 B)
  - `swarm-orchestration.md` (`model_decision`, 1,989 B)
  - `~/.gemini/config/rules/godot-csharp-standards.md` (`glob`, 1,392 B)

---

## 3. Verification Telemetry

### Check 1: Framework Structure, Frontmatter, JSON & Budget Audit
Executed `verify_framework.ps1` after all file edits:
- All 7 rules (`.agents/rules/*.md` and `~/.gemini/config/rules/*.md`) passed YAML frontmatter validation (`trigger` in `{always_on, model_decision, glob, manual}`, quoted `description`, quoted `globs` when `trigger=glob`, `< 24,000` bytes).
- Both `AGENTS.md` and `~/.gemini/AGENTS.md` confirmed free of YAML frontmatter.
- `.agents/rules.json` and `.agents/mcp_config.json` parsed cleanly; `0` deprecated `url` or `httpUrl` keys found.
- All 6 `SKILL.md` files in `.agents/skills/` passed `name` and `description` frontmatter checks.
- Output: `ALL FRAMEWORK VALIDATIONS PASSED` (exit code `0`).

### Check 2: Accretion 4-Gate Verification Suite
Executed [run-verification-gate.ps1](file:///C:/Users/User/Desktop/Devour_The_Game/.agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1):

| Gate | Command | Result | Key Metrics |
| :--- | :--- | :--- | :--- |
| **Gate 1 (Build)** | `dotnet build Game/Accretion.sln --nologo -v q` | **PASS** | `0 Warning(s)`, `0 Error(s)` (9.61 s) |
| **Gate 2 (Debug Tests)** | `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --no-build --nologo -v m` | **PASS** | `Failed: 0, Passed: 106, Skipped: 0, Total: 106` (1 s) |
| **Gate 3 (Release Tests)** | `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m` | **PASS** | `Failed: 0, Passed: 106, Skipped: 0, Total: 106` (1 s) |
| **Gate 4 (Headless Smoke)** | `C:\Godot\godot_console.exe --path Game --headless -- --smoke` | **PASS** | `SMOKE OK ticks=600 tier=1 mass=-13.428 level=1 consumed=280` (Godot 4.7.2.stable.mono) |

*(Note: Both verification commands ran outside the terminal sandbox with `BypassSandbox: true` because reading `~/.gemini/AGENTS.md`, .NET CLI telemetry/NuGet access, and Godot headless execution required host filesystem/registry access; `run-verification-gate.ps1` sets `DOTNET_CLI_TELEMETRY_OPTOUT=1`.)*

---

## 4. Slash Commands to Test Each Layer

Run these commands in Antigravity (`agy` CLI, IDE, or Antigravity App) to verify each layer live:

| Layer | Command / Prompt | Expected Behavior |
| :--- | :--- | :--- |
| **Layer 1** | `/plan <feature description>` | Generates an Implementation Plan Artifact before touching any files, following `AGENTS.md` Argon/Hydrogen routing. |
| **Layer 2** | `/context` | Displays loaded rules and confirms total `always_on` rules consume `< 25%` of the 20,000-token budget, with `glob`/`model_decision`/`manual` rules deferred. |
| **Layer 2 (Manual)** | `@release-audit-checklist.md` | Injects the manual release audit checklist on demand into the active turn. |
| **Layer 3 & 4** | `/verify-and-walkthrough` | Executes the 4-gate build/test/smoke script (`run-verification-gate.ps1`) and produces a structured Walkthrough Artifact. |
| **Layer 5 (MCP)** | `/mcp` | Lists `godot` and `git-inspector` MCP servers (and disabled `google-developer-knowledge`), with `disabledTools` filtered out. |
| **Layer 5 (Swarm)** | `/swarm-worktree-dispatch` (or `/swarm`) | Partitions work into orthogonal slices with file-ownership locks and isolated workspaces under `swarm-orchestration.md`. |


---

## 5. Phase 5 Verification Archive: 3D Volumetric, Submerged Camera & Tier 2 `ng` HUD Overhaul (2026-11-18)

Executed via `/verify-and-walkthrough` against `.agents/rules/frontend-verification.md` to close the pending 2026-11-14 verification checklist item.

### 5.1 4-Gate Build, Test & Smoke Telemetry (`run-verification-gate.ps1`)
Executed `powershell -ExecutionPolicy Bypass -File .agents/skills/verify-and-walkthrough/scripts/run-verification-gate.ps1`:

| Gate | Command | Result | Observed Output |
| :--- | :--- | :--- | :--- |
| **Gate 1 (Build)** | `dotnet build Game/Accretion.sln --nologo -v q` | **PASS** | `Build succeeded. 0 Warning(s), 0 Error(s)` (2.25 s) |
| **Gate 2 (Debug Tests)** | `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --no-build --nologo -v m` | **PASS** | `Failed: 0, Passed: 106, Skipped: 0, Total: 106` (2 s) |
| **Gate 3 (Release Tests)** | `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m` | **PASS** | `Failed: 0, Passed: 106, Skipped: 0, Total: 106` (1 s) |
| **Gate 4 (Headless Smoke)** | `C:\Godot\godot_console.exe --path Game --headless -- --smoke` | **PASS** | `SMOKE OK ticks=600 tier=1 mass=-13.428 level=1 consumed=280` (Godot 4.7.2.stable.mono) |

- **Core/Presentation Boundary**: `rg -n "using Godot" Game/Accretion.Core` returned `0` matches.

### 5.2 Visual Capture, Logs & `frontend-verification.md` Audit (`--capture-docs`)
Executed `C:\Godot\godot_console.exe --path Game -- --capture-docs` (Vulkan 1.4.323 Forward+, `Intel(R) Iris(R) Xe Graphics`), saving 5 `1920x1080` PNGs under `vault/Onboarding/assets/screenshots/` with zero shader compilation warnings or runtime exceptions in stdout or `C:/Users/User/AppData/Roaming/Godot/app_userdata/Accretion/logs/errors.log`:

1. **Shader `RenderPriority` & Layer Ordering Verified**:
   - `depth_grid.gdshader` (`ArenaView.cs:258`) & `ContactShadowShaderSource` (`MultiMeshBridge.cs:217`): `RenderPriority = -2`
   - `organelle_3d.gdshader` / `matter_disc.gdshader` (`MultiMeshBridge.cs:181`) & `terrain_arpg.gdshader` (`TerrainMeshBuilder.cs:97,551`): `RenderPriority = -1`
   - `gravitational_lensing.gdshader` (`SingularityVisual.cs:285`, `SingularityVisual.tscn:12`): `RenderPriority = 1`
   - `HorizonMesh`, `FunnelMesh` (`accretion_disk_3d.gdshader`), `VortexShell`, `CavitationBubbles` (`SingularityVisual.cs:294-442`, `SingularityVisual.tscn:21`): `RenderPriority = 2`
   - `BossDomeMesh` (`SingularityVisual.cs:474`) & `foreground_bokeh_debris.gdshader` (`ArenaView.cs:775`): `RenderPriority = 3`
   - `SubmergedLensLayer` (`CanvasLayer` `Layer = -1`, `Control.LayoutPreset.FullRect` in `ArenaView.cs:730`) renders `submerged_camera.gdshader` (`shader_type canvas_item`) beneath `HudOverlay` (`Layer = 1`) and `CodexOverlay` (`Layer = 20`).
2. **Screenshot Visual Inspection (`1920x1080`)**:
   - `step-01-tier1-initial-spawn.png`: Confirmed 3D `SphereMesh` organelles with SSS/specular highlights and ground contact shadows, 3D `MitoticLeviathan` multi-part cell (top-left), parallax sunken hex matrix (`depth_grid.gdshader`), lipid membrane walls (`terrain_arpg.gdshader` caustics), 3D `SingularityVisual` horizon sphere + accretion funnel, diagonal submerged god-rays, and unobstructed HUD anchors (`Control.LayoutPreset`).
   - `step-02-matter-pull-and-lensing.png`: Confirmed gravitational lensing distortion, active skill flares (`Implosion Pulse`, `Quasar Lance`), and `+0.9 pg` / `GRAVITY CRIT!` floating popups.
   - `step-03-mutation-draft-hud.png`: Confirmed non-pausing 3-card Mutation Draft HUD with keyboard/gamepad parity (`[1 / D-Pad ◄]`, `[2 / D-Pad ▲]`, `[3 / D-Pad ►]`).
   - `step-04-tier-ascension-parallax.png`: Confirmed Tier 2 Abyssal Biosphere 3D volumetric fauna, Abyssal Behemoth dome with inner silhouettes, trench barriers, bathymetric sonar radar, and Tier 2 `ng` HUD/popup units (`5.1 ng` leaderboard, `5.16 ng / 100.00 ng` mass bar, `+0.9 ng` / `+Mass Absorbed` popup).
   - `step-05-tier3-to-tier5-galactic-climax.png`: Confirmed Tier 4 dual singularity duel (`SingularityPrime` vs `VoidSeeker`) with 3D cavitation bubbles, accretion funnels, and scientific `kg` HUD (`5.38e26 kg / 10.0e26 kg`). *(Minor observation: `GameRoot.cs:703` `SpawnPreviewCombatPopups()` debug-preview helper still uses a hardcoded `"+4.2e18 Tons"` string for the Tier 4 screenshot preview, while live `HudOverlay.FormatAbsorbedMassPopup` uses `ng`/`kg`.)*

### 5.3 Documentation Updates
- Checked off Phase 5 checklist & updated test baseline to `106/106` (Debug & Release) in:
  - `vault/09_Milestone_4_Tier2_Abyssal_Biosphere_Plan.md`
  - `vault/00_Dashboard.md`
  - `vault/08_Milestone_3_Tier1_Cellular_Matrix_Plan.md`
  - `docs/walkthrough.md`
