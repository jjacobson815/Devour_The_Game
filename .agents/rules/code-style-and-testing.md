---
trigger: glob
description: "Enforces C# (.NET 8) zero-allocation 60 Hz simulation standards, xUnit deterministic testing, and Godot 4 C# / shader coding conventions."
globs: "*.cs, *.gdshader, *.tscn, *.csproj, *.sln"
---

# Code Style & Deterministic Testing Standards

## 1. Zero-Allocation 60 Hz Hot Loops (`Accretion.Core` & `Game/src`)
- Never allocate reference types on the heap inside `SimHost.Step()`, `GravityWorld.Step()`, `RivalBrain`, `MultiMeshBridge`, or `_Process()` / `_PhysicsProcess()`.
- **Banned in hot loops**: LINQ (`.Select()`, `.Where()`, `.ToList()`), closures capturing local variables, boxing of value types/enums, `foreach` over non-struct enumerators, and per-frame string interpolation/concatenation.
- **Required patterns**: Use `readonly record struct` payloads, pre-allocated arrays, `Span<T>` / `ReadOnlySpan<T>`, and hash-guarded UI updates (`_lastCoreHash`, `_lastDraftHash`) in `HudOverlay.cs`.

## 2. Entity Composition & Godot Node Safety
- Prefer strict component composition (`HitboxComponent`, `HurtboxComponent`, `HealthComponent`, `StateMachine<TActor>`) over inheritance trees.
- Never use fragile relative string lookups (`GetNode("../../Hitbox")`); use typed `[Export]` fields or `godot` MCP scene inspection.
- Preserve all `.uid` files for `.cs`, `.gdshader`, and `.tscn` files and `.gdignore` files in `Game/Accretion.Core/` and `Game/Accretion.Tests/`.

## 3. Deterministic xUnit Testing (`Game/Accretion.Tests/`)
- Any new physics behavior, scale-tier spawn rule, mutation, Exotic Core, or `RivalBrain` FSM transition requires deterministic seeded xUnit coverage.
- Run both Debug and Release configurations (`PhysicsTests.Step_Allocates_Zero_Bytes_Per_Frame` validates zero-allocation behavior in Release).
- Never skip, relax, or delete assertions to make a test suite pass.
