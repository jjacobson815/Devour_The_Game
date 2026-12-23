# Antigravity rule-loading check

**Status: not yet run.** This has to be done inside Antigravity on the PC. Expected results come from the files in this repo and the Antigravity docs, read on 2026-12-22.

## Steps

1. Open `C:/Users/User/source/repos/Devour_The_Game` as the project. The old Desktop copy no longer exists.
2. App: open **Settings**, select the project under **Projects**, and scroll to **Customizations**. IDE: open the **...** menu on the agent side panel, select **Customizations**, then the **Rules** tab.
3. For global rules, open **Plugins** > **Installed** > **Skills & Rules** and filter to **Rules**.
4. Compare with the table below and fill in the last column.

## Expected in this repo

| File | Activation | Loaded? |
| --- | --- | --- |
| `AGENTS.md` | Workspace guide | |
| `GEMINI.md` | Workspace guide | |
| `.agents/rules/workspace-guardrails.md` | `always_on` | |
| `.agents/rules/code-style-and-testing.md` | `glob` (C#, shaders, scenes, projects) | |
| `.agents/rules/frontend-verification.md` | `glob` (HUD, visuals, scenes, shaders, web) | |
| `.agents/rules/architecture-and-migrations.md` | `model_decision` | |
| `.agents/rules/swarm-orchestration.md` | `model_decision` | |
| `.agents/rules/release-audit-checklist.md` | `manual` | |

The root `GUARDRAILS.md` is not in a location the docs list for rules. Its text is covered by `workspace-guardrails.md`.

## Also confirm

- The global baseline shown is v2.42.
- `swarm-worktree-dispatch` comes from this repo, not the global copy. The docs say a workspace skill wins over a global skill of the same name, so the coordinator should be Neon.
- Rules do not replace each other; every rule found is loaded. If a global rule names a different coordinator, both will be visible to the agent and the global rule needs its own fix.

## Sources

- https://antigravity.google/docs/rules.md
- https://antigravity.google/docs/customization-discovery.md
