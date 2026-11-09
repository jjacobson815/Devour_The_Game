---
title: 4. Disaster Recovery, Worktrees & Git LFS
aliases:
  - Disaster Recovery, Worktrees & Git LFS
  - Git Recovery and Worktrees
tags:
  - dev/git
  - reference
  - workflow
  - vcs
created: 2026-11-08
updated: 2026-11-08
---

[[03_Inspection_Diffing_and_Code_Archaeology|← 3. Inspection, Diffing & Code Archaeology]] | [[00_Overview|Overview]]

---

# 4. Disaster Recovery, Worktrees & Git LFS

### Undo & Reset Decision Matrix

|**Scenario**|**Command**|**Working Dir**|**Index (Staged)**|**Commit History**|
|---|---|---|---|---|
|Unstage a file without losing edits|`git restore --staged <file>`|Untouched|Reverted to `HEAD`|Untouched|
|Discard local unstaged edits in a file|`git restore <file>`|Overwritten|Untouched|Untouched|
|Overwrite file with version from another commit|`git restore -s <sha> <file>`|Overwritten|Untouched|Untouched|
|Undo last commit, keep changes staged|`git reset --soft HEAD~1`|Untouched|Preserved|Rewound 1 commit|
|Undo last commit, keep changes unstaged|`git reset --mixed HEAD~1`|Preserved|Cleared to `HEAD~1`|Rewound 1 commit|
|Destroy last commit and all uncommitted work|`git reset --hard HEAD~1`|**Wiped**|**Wiped**|Rewound 1 commit|
|Undo a pushed commit safely via a new inverse commit|`git revert <sha>`|Updated|Updated|Appends 1 commit|
|Preview removal of untracked files and directories|`git clean -fdn`|Untouched|Untouched|Untouched|
|Permanently delete untracked files and directories|`git clean -fd`|**Deletes untracked**|Untouched|Untouched|

### Reflog Recovery (Rescuing "Lost" Commits)

> [!DANGER] Before Running `git gc`
> Unreferenced commits from a `git reset --hard` or botched `rebase` remain in `.git/objects` for at least 30 days (`gc.reflogExpireUnreachable`) unless manually pruned.

```bash
# 1. View the chronological ledger of every state HEAD has pointed to locally
git reflog

# 2. Inspect the state you want to recover (e.g., HEAD@{4} or its raw SHA)
git show HEAD@{4}

# 3. Rescue Option A: Reset current branch back to that exact state
git reset --hard HEAD@{4}

# 4. Rescue Option B: Create a rescue branch at that commit without touching current work
git branch rescue/lost-work HEAD@{4}
```

### Parallel Development with `git worktree`

Check out multiple branches simultaneously in sibling directories tied to the same `.git` object store—no stashing or re-cloning required:

```bash
# Check out an existing branch into a sibling directory
git worktree add ../hotfix-build hotfix/crash-on-load

# Create a new branch and check it out in a new sibling directory simultaneously
git worktree add -b feat/shader-pass ../shader-experiment main

# List all active worktrees
git worktree list

# Remove a worktree cleanly once finished
git worktree remove ../hotfix-build
```

### Large Binary Asset Management (`git lfs`)

```bash
# Initialize Git LFS hooks in the repository
git lfs install

# Track binary formats (writes rules to .gitattributes—always commit .gitattributes!)
git lfs track "*.png" "*.wav" "*.ogg" "*.blend" "*.fbx" "*.glb" "*.pck"
git add .gitattributes

# List all file patterns currently governed by LFS and view tracked files
git lfs track
git lfs ls-files

# File Locking (prevents binary merge conflicts on unmergeable scenes/assets)
git lfs track "*.tscn" --lockable
git lfs lock assets/models/boss_rig.blend
git lfs locks
git lfs unlock assets/models/boss_rig.blend

# Retroactively migrate existing large binaries out of standard Git history into LFS
git lfs migrate import --include="*.wav,*.blend" --everything
```

---

[[03_Inspection_Diffing_and_Code_Archaeology|← 3. Inspection, Diffing & Code Archaeology]] | [[00_Overview|Overview]]
