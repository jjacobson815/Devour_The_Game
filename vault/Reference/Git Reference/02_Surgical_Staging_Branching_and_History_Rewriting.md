---
title: 2. Surgical Staging, Branching & History Rewriting
aliases:
  - Surgical Staging, Branching & History Rewriting
  - Git Branching and Rebasing
tags:
  - dev/git
  - reference
  - workflow
  - vcs
created: 2026-11-08
updated: 2026-11-08
---

[[01_Architecture_Revisions_and_Configuration|← 1. Architecture, Revisions & Configuration]] | [[00_Overview|Overview]] | [[03_Inspection_Diffing_and_Code_Archaeology|Next: 3. Inspection, Diffing & Code Archaeology →]]

---

# 2. Surgical Staging, Branching & History Rewriting

### Interactive Staging & Stashing

```bash
# Stage hunks interactively (y=yes, n=no, s=split into smaller hunks, e=manual edit)
git add -p

# Discard unstaged changes in a specific file hunk-by-hunk
git restore -p path/to/file.cs

# Stash tracked AND untracked files with a descriptive message
git stash push -u -m "WIP: physics rebasing refactor"

# Stash only unstaged changes (keep currently staged changes in the index)
git stash push --keep-index -m "Isolate staged commit for testing"

# Inspect a stash diff without applying it
git stash show -p stash@{0}

# Apply and drop latest stash (use 'apply' instead of 'pop' to keep it in the stash list)
git stash pop

# Spin a stash directly into a new branch and drop the stash entry
git stash branch feat/extracted-wip stash@{0}
```

### Branching & Merging

```bash
# Create and switch to a new branch
git switch -c feat/combat-telemetry

# Return to the previously checked-out branch (like 'cd -')
git switch -

# Merge feature branch preserving branch topology (always creates a merge commit)
git merge --no-ff feat/combat-telemetry

# Merge only if it can fast-forward cleanly; abort otherwise
git merge --ff-only feat/combat-telemetry

# Collapse an entire feature branch into the working tree/index as a single uncommitted change set
git merge --squash feat/combat-telemetry
```

### Interactive Rebasing & Autosquash

> [!WARNING] Golden Rule of Rebasing
> Never rebase commits that have been pushed to a shared branch other developers pull from. Rewriting local or personal feature-branch history is safe; pushing rewritten personal branches requires `git push --force-with-lease`.

```bash
# Rewrite the last 5 commits (pick, reword, edit, squash, fixup, drop)
git rebase -i HEAD~5

# Create a fixup commit targeting a specific earlier commit SHA
git commit --fixup <target-sha>

# Automatically reorder and fold all --fixup and --squash commits into their targets
git rebase -i --autosquash main
```

### Surgical Branch Transplanting (`git rebase --onto`)

If branch `feat-b` was accidentally branched off `feat-a` instead of `main`, transplant only `feat-b`'s commits onto `main`:

```bash
# Syntax: git rebase --onto <new-base> <old-base> <branch-to-move>
git rebase --onto main feat-a feat-b
```

### Safe Force Pushing

```bash
# Fails safely if the remote branch received new commits you haven't fetched yet
git push --force-with-lease

# Even safer (Git 2.30+): also verifies the remote tip was actually integrated into your local reflog
git push --force-with-lease --force-if-includes
```

---

[[01_Architecture_Revisions_and_Configuration|← 1. Architecture, Revisions & Configuration]] | [[00_Overview|Overview]] | [[03_Inspection_Diffing_and_Code_Archaeology|Next: 3. Inspection, Diffing & Code Archaeology →]]
