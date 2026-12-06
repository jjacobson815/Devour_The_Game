---
trigger: manual
description: "Manual pre-release and milestone audit checklist covering 4-gate verification, zero-allocation Release tests, SaveCodec compatibility, UID integrity, and Steam Deck 1280x800 parity. Invoke via @release-audit-checklist.md."
---

# Release & Milestone Audit Checklist

Execute every item below before tagging a milestone, cutting a Steam build, or merging a major feature branch:

## 1. Static & Architectural Audit
- [ ] Run `accretion-core-auditor` over `Game/Accretion.Core/` and `Game/src/` (`0` `[CRITICAL]` findings).
- [ ] Confirm zero `using Godot;` statements in `Game/Accretion.Core/` and verify `.gdignore` exists in both `Accretion.Core/` and `Accretion.Tests/`.
- [ ] Verify all new/renamed `.cs`, `.gdshader`, and `.tscn` files have intact `.uid` sidecars (run `godot` MCP `update_project_uids` if any scenes were edited).

## 2. 4-Gate Build, Test & Headless Smoke Verification
- [ ] `dotnet build Game/Accretion.sln --nologo -v q` -> `0 Warning(s)`, `0 Error(s)`.
- [ ] `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj --nologo -v m` -> 100% pass, 0 skipped.
- [ ] `dotnet test Game/Accretion.Tests/Accretion.Tests.csproj -c Release --nologo -v m` -> 100% pass including `PhysicsTests.Step_Allocates_Zero_Bytes_Per_Frame`.
- [ ] `C:\Godot\godot_console.exe --path Game --headless -- --smoke` -> outputs `SMOKE OK` with exit code `0`.

## 3. Save, Network & Presentation Parity
- [ ] Verify backward-compatible or explicitly migrated `SaveCodec` round-trip tests in `NetAndSaveTests.cs`.
- [ ] Verify HUD & UI overlays scale cleanly at both `1920x1080` and `1280x800` (Steam Deck) with full gamepad (`LB/RB/LT/RT/D-Pad`) and mouse/keyboard parity.
- [ ] Run `C:\Godot\godot_console.exe --path Game -- --capture-docs` (non-headless) if visual overlays or shaders changed, and attach outputs to the Walkthrough Artifact.
- [ ] Sync completed milestone checkboxes in `vault/00_Dashboard.md` and archive the Walkthrough Artifact under `.agents/artifacts/walkthroughs/`.
