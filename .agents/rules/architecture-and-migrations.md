---
trigger: model_decision
description: "Apply when modifying Accretion.Core vs. Game/src architectural boundaries, compound ARPG stat formulas, multi-scale coordinate rebasing, SaveCodec schema versions, or network packet serialization."
---

# Architecture Boundaries & Schema Migrations

## 1. Simulation vs. Presentation Boundary
- `Game/Accretion.Core/` is strictly engine-agnostic (`0` `using Godot;` imports). Authoritative physics, combat resolution, RPG scaling, rival AI, and save/network codecs live here.
- `Game/src/` is presentation-only: reads snapshot/sim state, pushes `RenderingServer.MultimeshSetBuffer` updates, plays audio, and forwards `InputCmd` structures.
- When `GameRoot.StartNewRun()` or `TryLoadSession()` re-instantiates `SimHost`, presentation managers (`ArenaView`, `MultiMeshBridge`, `HudOverlay`) must clear and rebind all cached visual layers and interpolator buffers in `Init()`.

## 2. Compound ARPG Stat Pipeline & Scale Invariants
- All stats, mutations, and Exotic Cores in `Singularity.RecomputeStats()` and `Defs.cs` must compute via:
  $$\text{FinalStat} = \left(\text{Base} + \sum \text{Flat}\right) \times \left(1 + \sum \text{Increased}\right) \times \prod \left(1 + \text{More}\right)$$
- Recompute `DerivedStats` only on dirty flags/events—never destructively overwrite base attributes.
- Maintain multi-scale bounds: `Log10Mass` in `[-15..25]`, arena clamping in `[-1000.0f, +1000.0f]`, radius `[1.0f, 10.0f]` ascension rebasing, and `180` ticks of ascension isolation.

## 3. SaveCodec & Network Wire Migrations (Human Checkpoint Required)
- Stop for human approval before altering `SaveCodec` / `SaveModels` or `Packets.cs` wire schemas.
- Preserve SHA-256 envelope checks and the `16 MB` GZip decompression cap in `SaveCodec`.
- Keep `SimClient.Receive` and `SimHost.ReceiveInput` strictly non-throwing (`PacketCodec.TryDecode*` / `TryRead*`, finite float/double guards, `ConsumeDelta` chunk caps `<= 200` items / `<= 1,200` bytes).
- Update matching architectural specs in `vault/` before or alongside Core changes.
