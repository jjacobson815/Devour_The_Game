---
title: 1. Architecture, Revisions & Configuration
aliases:
  - Architecture, Revisions & Configuration
  - Git Architecture
tags:
  - dev/git
  - reference
  - workflow
  - vcs
created: 2026-11-08
updated: 2026-11-08
---

[[00_Overview|← Overview]] | [[02_Surgical_Staging_Branching_and_History_Rewriting|Next: 2. Surgical Staging, Branching & History Rewriting →]]

---

# 1. Architecture, Revisions & Configuration

```mermaid
flowchart LR
    WD["Working Directory<br/>(Untracked / Modified)"]
    IDX["Staging Area / Index<br/>(.git/index)"]
    HEAD["Local Repository<br/>(HEAD / Commits)"]
    REM["Remote Repository<br/>(origin)"]

    WD -- "git add / add -p" --> IDX
    IDX -- "git commit" --> HEAD
    HEAD -- "git push" --> REM
    REM -- "git fetch" --> HEAD
    REM -- "git pull (--rebase)" --> WD
    IDX -- "git restore --staged" --> WD
    HEAD -- "git restore -s HEAD" --> WD
    HEAD -- "git reset --soft" --> IDX
    HEAD -- "git reset --mixed" --> WD
```

### Revision Specifiers (Tree-ish Syntax)

|**Specifier**|**Target**|**Structural Meaning**|
|---|---|---|
|`HEAD`|Current snapshot|Pointer to the currently checked-out branch tip or commit|
|`HEAD~1` / `HEAD~3`|Linear ancestor|First parent 1 or 3 commits back along the primary trunk|
|`HEAD^2`|Merge parent|The second parent of a merge commit (the branch that was merged in)|
|`@`|Alias for `HEAD`|Shorthand usable in commands like `git diff @~1` or `git show @`|
|`@{u}` / `@{upstream}`|Upstream branch|Tracks the remote branch linked to the current local branch (e.g., `origin/main`)|
|`HEAD@{2}`|Reflog entry|Where `HEAD` pointed 2 state changes ago in the local reflog|
|`main@{yesterday}`|Time-based ref|State of `main` at a specific timestamp (`@{2.hours.ago}`, `@{2026-11-01}`)|
|`A..B`|Reachability range|Commits reachable from `B` but **not** reachable from `A`|
|`A...B`|Symmetric difference|Commits reachable from either `A` or `B`, excluding shared history (since divergence)|

### Hardened Global Configuration (`~/.gitconfig`)

```bash
# Identity & Default Branch
git config --global user.name "Your Name"
git config --global user.email "you@example.com"
git config --global init.defaultBranch main

# Cross-Platform Line Endings
# Use 'true' on Windows (checkout CRLF, commit LF); use 'input' on Linux/WSL2/macOS
git config --global core.autocrlf true

# Rebase & Merge Ergonomics
git config --global pull.rebase true
git config --global rebase.autoStash true
git config --global rebase.autoSquash true
git config --global merge.conflictstyle zdiff3

# Reuse Recorded Resolution (remembers how you resolved identical conflicts)
git config --global rerere.enabled true

# Prune deleted remote branches automatically on fetch/pull
git config --global fetch.prune true

# Better Diff Algorithm (handles moved functions and structural blocks cleanly)
git config --global diff.algorithm histogram
git config --global diff.colorMoved zebra
```

### High-Leverage Git Aliases

```ini
[alias]
    st = status -sb
    lg = log --graph --abbrev-commit --decorate --format=format:'%C(bold blue)%h%C(reset) - %C(bold green)(%ar)%C(reset) %C(white)%s%C(reset) %C(dim white)- %an%C(reset)%C(auto)%d%C(reset)' --all
    last = log -1 HEAD --stat
    unstage = restore --staged
    amend = commit --amend --no-edit
    undo = reset --soft HEAD~1
    cleanup = "!git branch --merged | grep -v '\\*\\|main\\|master\\|develop' | xargs -n 1 git branch -d"
```

---

[[00_Overview|← Overview]] | [[02_Surgical_Staging_Branching_and_History_Rewriting|Next: 2. Surgical Staging, Branching & History Rewriting →]]
