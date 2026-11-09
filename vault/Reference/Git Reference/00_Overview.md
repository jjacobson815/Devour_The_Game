---
title: Ultimate Git Reference Guide
aliases:
  - Git Reference
  - Git Reference Guide
  - Git Playbook
  - Git Cheat Sheet
tags:
  - dev/git
  - reference
  - workflow
  - vcs
created: 2026-11-08
updated: 2026-11-08
---

# Git Reference & Architecture Playbook

Git is a content-addressable filesystem built on a Directed Acyclic Graph (DAG) of immutable snapshots. Every commit stores a pointer to a full directory tree (`tree`), metadata, parent commit SHA(s), and references to file contents (`blobs`).

## Table of Contents

1. [[01_Architecture_Revisions_and_Configuration|Architecture, Revisions & Configuration]]
   - Git Architecture & Data Flow (Mermaid DAG)
   - Revision Specifiers (Tree-ish Syntax)
   - Hardened Global Configuration (`~/.gitconfig`)
   - High-Leverage Git Aliases
2. [[02_Surgical_Staging_Branching_and_History_Rewriting|Surgical Staging, Branching & History Rewriting]]
   - Interactive Staging & Stashing (`git add -p`, stash workflows)
   - Branching & Merging (`--no-ff`, `--ff-only`, `--squash`)
   - Interactive Rebasing & Autosquash (`rebase -i`, `--fixup`)
   - Surgical Branch Transplanting (`git rebase --onto`)
   - Safe Force Pushing (`--force-with-lease`)
3. [[03_Inspection_Diffing_and_Code_Archaeology|Inspection, Diffing & Code Archaeology]]
   - Diffing Workflows & PowerShell Encoding Tips
   - Code Archaeology (`git log -S`, `-G`, `-L`, `--follow`, `git blame -w -C`)
   - Binary Search Debugging (`git bisect`)
4. [[04_Disaster_Recovery_Worktrees_and_Git_LFS|Disaster Recovery, Worktrees & Git LFS]]
   - Undo & Reset Decision Matrix (Restore, Reset, Revert, Clean)
   - Reflog Recovery (Rescuing "Lost" Commits)
   - Parallel Development with `git worktree`
   - Large Binary Asset Management (`git lfs`)
