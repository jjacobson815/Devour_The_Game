# Git Version Control & GitHub Remote Setup Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Initialize a local Git repository with branch `main`, establish a comprehensive `.gitignore` for Godot 4, C#/.NET, and Obsidian, create the initial baseline commit, and create/push to a private GitHub remote using `gh`.

**Architecture:** Single repository at workspace root (`Devour_The_Game/`) containing the engine-agnostic core (`Accretion.Core`), the Godot presentation project (`Game/`), agent skills (`.agents/`), and Obsidian vault (`vault/`). A root `.gitignore` prevents Godot transient caches (`.godot/`), build binaries (`bin/`, `obj/`), user IDE states, and Obsidian workspace layout caches from cluttering version control, while strictly keeping Godot `.uid` metadata and source assets tracked.

**Tech Stack:** Git 2.56, GitHub CLI (`gh`), Godot 4 .NET, C# / MSBuild.

**Spec:** User request: "I just realised there is no version control on this project. Can we get that done?" -> Confirmed: Root Git init + comprehensive `.gitignore` + initial commit + private GitHub remote.

## Global Constraints

- Never ignore or remove `.uid` files (Rule 5.2 in `GEMINI.md`).
- Ensure no build artifacts (`bin/`, `obj/`, `.godot/`) are staged in Git.
- Preserve repository verification baseline: `dotnet build`, `dotnet test`, and `godot --smoke` must pass cleanly.
- GitHub repository must be created as `private` under authenticated user `jjacobson815`.

## Review Focus

1. `.godot/` directory must not be committed to Git.
2. `bin/` and `obj/` in `Accretion.Core`, `Accretion.Tests`, and `Accretion.Game` must not be committed.
3. `.uid` files for scenes, scripts, and shaders must be tracked.
4. `vault/.obsidian/workspace.json` must be ignored.
5. GitHub remote must point to private repository on github.com/jjacobson815.

---

### Task 1: Create Comprehensive Root `.gitignore`

**Files:**
- Create: `.gitignore`
- Modify: `Game/.gitignore` (align or keep minimal)

**Steps:**
- [ ] Create root `.gitignore` covering Godot 4, C#/.NET, IDEs, Obsidian transient files, and OS junk.
- [ ] Verify `.gitignore` explicitly leaves `.uid` files tracked.

### Task 2: Initialize Git Repository

**Steps:**
- [ ] Initialize repository with `git init -b main`.
- [ ] Verify `git status` reflects untracked files properly filtered by `.gitignore` (verifying `.godot`, `bin`, `obj` are ignored).

### Task 3: Baseline Quality Verification

**Steps:**
- [ ] Run `dotnet build Game\Accretion.Game.csproj`.
- [ ] Run `dotnet test Game\Accretion.Tests\Accretion.Tests.csproj`.
- [ ] Run headless smoke verification: `C:\Godot\godot_console.exe --path Game --headless -- --smoke`.

### Task 4: Stage & Initial Commit

**Steps:**
- [ ] Stage all tracked files (`git add .`).
- [ ] Verify staged files with `git status` to ensure zero binaries/cache files.
- [ ] Commit with message: `chore: initial commit for Devour The Game (Accretion)`.

### Task 5: Create Private GitHub Remote & Push

**Steps:**
- [ ] Run `gh repo create Devour_The_Game --private --source=. --remote=origin --push`.
- [ ] Verify `git remote -v` and `gh repo view`.
