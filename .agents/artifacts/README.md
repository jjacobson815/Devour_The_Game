# Workspace Artifacts (`/.agents/artifacts/`)

This directory stores persistent, cross-session engineering artifacts so follow-up sessions on `Orchestrator (Argon)`, `Gemini 4 Hydrogen`, or `Gemini 3.8 Flash` can chain context via `@`-mentions instead of re-indexing the entire repository.

## Subdirectory Convention
- `plans/` — Approved implementation plans and decomposition specs (`YYYY-MM-DD-<slug>.md`).
- `walkthroughs/` — Completed verification summaries, command telemetry, and screenshot references (`YYYY-MM-DD-<slug>.md`).
- `audits/` — Output reports from `accretion-core-auditor` or `@release-audit-checklist.md`.

## Usage Protocol
1. Keep runtime scratch logs inside the Antigravity session artifact directory (`<appDataDir>/brain/<conversation-id>/`); archive finalized plans and walkthroughs here when changes land in the repository.
2. At the start of a related subtask session, `@`-mention the relevant file in `.agents/artifacts/` or `@docs/walkthrough.md` to restore state with minimal tokens.
