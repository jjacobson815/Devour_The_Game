---
title: 3. Inspection, Diffing & Code Archaeology
aliases:
  - Inspection, Diffing & Code Archaeology
  - Git Diff and Bisect
tags:
  - dev/git
  - reference
  - workflow
  - vcs
created: 2026-11-08
updated: 2026-11-08
---

[[02_Surgical_Staging_Branching_and_History_Rewriting|← 2. Surgical Staging, Branching & History Rewriting]] | [[00_Overview|Overview]] | [[04_Disaster_Recovery_Worktrees_and_Git_LFS|Next: 4. Disaster Recovery, Worktrees & Git LFS →]]

---

# 3. Inspection, Diffing & Code Archaeology

### Diffing Workflows

```bash
# Unstaged changes (Working Directory vs. Index)
git diff

# Staged changes (Index vs. HEAD)
git diff --cached

# Compare two commits (e.g., previous commit to latest commit) and save to a UTF-8 file
git diff HEAD~1 HEAD > diff.txt

# Show only changed filenames and status (A=Added, M=Modified, D=Deleted, R=Renamed)
git diff --name-status HEAD~1 HEAD

# Summary of insertions/deletions per file between branches
git diff --stat main...HEAD

# Word-level inline diff (ideal for prose, Markdown, or long strings)
git diff --word-diff
```

> [!TIP] PowerShell Encoding Note
> In Windows PowerShell 5.1, `>` defaults to `UTF-16LE`. To write clean UTF-8 without BOM when piping diffs on Windows, either run `git diff HEAD~1 HEAD --output=diff.txt` (native Git flag) or use `git diff HEAD~1 HEAD | Out-File -FilePath diff.txt -Encoding utf8`.

### Code Archaeology (Finding When & Why Code Changed)

```bash
# Pickaxe Search: Find commits that added or removed a specific string/identifier (change in occurrence count)
git log -S "CalculateGravitationalPull" -p

# Regex Search: Find commits where added/removed lines match a regular expression
git log -G "rebasingThreshold\s*=" -p

# Function / Line Evolution: Trace the full history of a specific function or line range in a file
git log -L :StepSimulation:src/Physics/Simulation.cs
git log -L 45,90:src/Physics/Simulation.cs

# Track a file across renames, showing patches
git log --follow -p -- path/to/file.cs

# Blame ignoring whitespace (-w) and tracking code moved/copied across files (-C -C -C)
git blame -w -C -C -C path/to/file.cs
```

### Binary Search Debugging (`git bisect`)

```bash
# 1. Start bisect session, mark current HEAD as broken, and mark a known working commit/tag
git bisect start
git bisect bad HEAD
git bisect good v0.2.0

# 2. Option A: Test manually at each step and mark 'git bisect good' or 'git bisect bad'
# 2. Option B: Automate completely with a test command (exit code 0 = good, 1..127 = bad, 125 = skip)
git bisect run dotnet test --filter "FullyQualifiedName~PhysicsTests"

# 3. Return HEAD to original branch once the culprit commit is identified
git bisect reset
```

---

[[02_Surgical_Staging_Branching_and_History_Rewriting|← 2. Surgical Staging, Branching & History Rewriting]] | [[00_Overview|Overview]] | [[04_Disaster_Recovery_Worktrees_and_Git_LFS|Next: 4. Disaster Recovery, Worktrees & Git LFS →]]
