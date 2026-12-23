---
trigger: always_on
---

# Workspace Guardrails

## Anti-Loop Constraints
- **3-Attempt Limit**: Stop after 3 consecutive failed build, test, or smoke runs on the same error; re-read diagnostics and inspect root cause rather than repeating edits.
- **No Polling Loops**: Never poll background tasks or Godot processes with `Start-Sleep` or `while` loops; rely on reactive completion or `godot` MCP `get_debug_output`.
- **Single-Change Verification**: Do not stack speculative refactors across `Game/Accretion.Core/` and `Game/src/` before verifying the C# assembly builds.

## Destructive Command Prohibitions
- **Never run**: `git reset --hard`, `git push --force`, `git clean -fdx`, or recursive deletes outside temporary scratch paths.
- **Never delete or corrupt**: Godot `.uid` sidecars, `.gdignore` markers in `Game/Accretion.Core/` and `Game/Accretion.Tests/`, or `Game/global.json`.
- **Never bypass**: Access controls, sandbox boundaries, or failing tests by skipping/weakening assertions.

## Mandatory Human Checkpoints
Pause and request explicit user approval before applying changes to:
1. **Save Schema / Envelopes**: `SaveModels.cs` or `SaveCodec.cs` binary format, SHA-256 verification, or 16 MB GZip limits.
2. **Network Wire Formats**: Packet layouts or codecs in `Game/Accretion.Core/Net/Packets.cs` and `SteamNetTransport.cs`.
3. **Dependencies & SDK**: Adding NuGet packages, editing `.csproj` targets, or changing `Game/global.json` (.NET 8.0).
4. **Engine Configuration**: Modifying `Game/project.godot` renderer (`forward_plus`), autoloads, or main scene.
5. **Swarm Merges & External Mutations**: Merging `/swarm` feature worktrees into the main working tree or mutating external services/remotes.

## Known Accretion Failure Patterns
- **Godot Leakage into Core**: Importing `using Godot;` inside `Game/Accretion.Core/` breaks pure-C# deterministic xUnit tests.
- **60 Hz Per-Tick Allocations**: LINQ (`.Select()`, `.Where()`, `.ToList()`), capturing lambdas, boxing, or string formatting inside `SimHost.Step()`, `GravityWorld.Step()`, `RivalBrain`, or `HudOverlay._Process()` fails `PhysicsTests.Step_Allocates_Zero_Bytes_Per_Frame`.
- **Stale Presentation Caches**: Failing to reset visual pools/buffers in `ArenaView`, `MultiMeshBridge`, or `HudOverlay` when `GameRoot.StartNewRun()` or `TryLoadSession()` re-instantiates `SimHost`.
- **Uncompiled Godot Launches**: Running `godot_console.exe` or `godot` MCP `run_project` after C# edits without running `dotnet build` first executes stale `.dll` assemblies.
- **Unsafe `GetNode` Strings**: Hardcoding relative paths like `GetNode("../../Hitbox")` instead of `[Export]` properties or `godot` MCP scene inspection.
