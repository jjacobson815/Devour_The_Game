# 06 - Milestone 1 Code Review & Remediation Handoff

> **Parent Document:** [[00_Dashboard]] | **Related:** [[05_Milestone_1_Progress]] · [[02_Game_Design_Brief]] · [[03_Technical_Architecture]]  
> **Target Codebase:** `../Game/` (`Accretion.sln`, `Accretion.Core/`, `Accretion.Tests/`, `src/`, `scenes/`, `shaders/`)  
> **Status:** Completed & Verified (M1.8 — 39/39 Tests Passing)

---

## 🎯 Agent Instructions (Read First)

You are picking up the **Milestone 1 Remediation Pass** for ***Accretion***.
1. Follow `[[_Agent_Instructions/00_System_Context]]` (`./vault/_Agent_Instructions/00_System_Context.md`) and `superpowers:receiving-code-review` + `superpowers:verification-before-completion`.
2. Implement the **12 fixes (`#1–#12`)** below in logical batches (Core Net/Save $\rightarrow$ Core Physics/RPG $\rightarrow$ Godot View/HUD/Shaders $\rightarrow$ Hygiene & Tests).
3. Add unit tests in `Game/Accretion.Tests/` covering every fix in `Accretion.Core`.
4. Before claiming completion, run all three verification commands from the workspace root and confirm 0 warnings, 0 errors, all tests passing in Debug & Release, and `SMOKE OK`:
   ```powershell
   dotnet build Game/Accretion.sln --nologo -v q
   dotnet test Game/Accretion.Tests --nologo -v m
   dotnet test Game/Accretion.Tests -c Release --nologo -v m
   & "C:\Godot\godot.exe" --headless --path Game -- --smoke | Out-Host
   ```
5. Update `./vault/05_Milestone_1_Progress.md` with the updated test count and closed gaps.

---

## 🔴 Batch 1: Critical Fixes (`#1–#4`)

### Fix #1: Packet Buffer Bounds & Chunked `ConsumeDelta` Broadcast
- **Files:** `Game/Accretion.Core/Sim/SimHost.cs` (lines 51–56, 118, 121–140, 186–203), `Game/Accretion.Core/Net/Packets.cs` (lines 37–135)
- **Problem:**
  1. `SimHost._deltas` holds up to `512` `ConsumeDelta` items (`512 * 5 + 7 = 2,567` bytes), but `_buf` is `PacketCodec.MaxPacket` (`1,200` bytes). If `> 238` entities are consumed between broadcasts, `PacketCodec.WriteConsume` throws `IndexOutOfRangeException`.
  2. When `Transport == null`, `_deltaCount` and `_skillCount` accumulate in `CollectEvents` and are never reset.
  3. `PacketCodec.ReadInput`, `ReadSnapshot`, `ReadConsume`, and `ReadSkills` do not validate `ReadOnlySpan<byte> d` length or output `Span<T> items` capacity.
- **Required Fix:**
  - In `SimHost.Step()` / `Broadcast()`: if `Transport == null`, reset `_deltaCount = 0; _skillCount = 0;` each step. When broadcasting `_deltas`, chunk writes into slices of at most `200` items (`<= 1,007` bytes per packet) so every packet stays strictly `<= PacketCodec.MaxPacket` (`1,200` bytes).
  - In `PacketCodec`: clamp/validate `count` against both `items.Length` and remaining bytes in `d` (throw `ArgumentException` or clamp safely so truncated packets cannot throw `IndexOutOfRangeException`).
- **Test to Add (`NetAndSaveTests.cs`):** Consume 400+ entities in a single broadcast window over `LoopbackTransport` and assert all deltas arrive intact without buffer overflow.

### Fix #2: `SimClient` Local Gravity Step, Attractor Sync & Boundary Clamp
- **Files:** `Game/Accretion.Core/Sim/SimHost.cs` (lines 207–280)
- **Problem:**
  1. Per `03_Technical_Architecture.md` §4, clients must simulate ambient matter pull locally against synced player `Attractor` positions from snapshots. Currently `SimClient` never populates `GravityWorld.Attractors` or calls `w.Step()`.
  2. `SimClient.Predict` (line 270) does not clamp `PredictedPos` to `[-ScaleTiers.WorldExtent, +ScaleTiers.WorldExtent]`, whereas `GravityWorld.Step()` clamps at line 104.
- **Required Fix:**
  - In `SimClient.Predict`: clamp `PredictedPos` using `Vector2.Clamp(PredictedPos, new Vector2(-ScaleTiers.WorldExtent), new Vector2(ScaleTiers.WorldExtent))`.
  - Add `public void Step()` on `SimClient` (and update `Receive` on `PacketType.Snapshot`) so each active tier's `GravityWorld` syncs its `Attractors` from `Latest` snapshots (deriving `PullStrength`, `InfluenceRadius`, `HorizonRadius`, `Spin`, `PullThreshold`, `Softening` from a helper or `SingularitySnapshot` mass/flags, with `HorizonRadius = 0` on client so only host consumption deltas kill seed matter) and steps the local `GravityWorld`.
- **Test to Add (`NetAndSaveTests.cs`):** Step `SimClient` alongside `SimHost` and verify client ambient bodies accelerate toward synced attractor positions while authoritative consumption remains controlled by `ConsumeDelta`.

### Fix #3: Endgame Climax (*The Great Attractor*), Match Timer (`15:00`), and Win/Loss State
- **Files:** `Game/Accretion.Core/Sim/SimHost.cs`, `Game/Accretion.Core/Rpg/Arena.cs`, `Game/Accretion.Core/World/TierSpawner.cs` (lines 69–77), `Game/Accretion.Core/Physics/GravityWorld.cs` (line 162), `Game/src/HudOverlay.cs`
- **Problem:**
  1. No match outcome state exists when a player dies in Tier 3+ (`Alive == false`), eliminates all rivals (*Last Singularity Standing*), reaches the `15:00` (`54,000` ticks at 60 Hz) match climax timer, or devours *The Great Attractor* in Tier 5 (`02_Game_Design_Brief.md` §4.1.4).
  2. All Apex entities in `TierSpawner.Generate` spawn in a random far corner and never move (`if (b.Class == BodyClass.Apex) continue;` in `GravityWorld.cs:162`).
- **Required Fix:**
  - **Tier 1–4 Apex Orbit / Patrol & Tier 5 Great Attractor:**
    - In `TierSpawner.Generate`: for `tier == 5` (*The Great Attractor*), spawn the Apex at `Vector2.Zero` (center of the Galactic Cluster). For `tier < 5`, give the Apex a slow orbital/patrol velocity (`Velocity` tangential to center) and allow `BodyClass.Apex` in `GravityWorld.IntegrateRange` to move/orbit or bounce within the arena rather than skipping integration completely.
    - At `Tick == 54_000` (`15:00` @ 60 Hz) in `SimHost.Step()`, if no singularity has reached Tier 5 yet, trigger the timed climax in the highest active tier (spawning/activating *The Great Attractor* at `Vector2.Zero` in that arena, or flagging `ClimaxActive = true`).
  - **Win/Loss State Tracking in `SimHost`:**
    - Add `public enum MatchOutcome : byte { Ongoing = 0, VictoryByConsumption = 1, VictoryGreatAttractor = 2, DefeatCollapsed = 3 }` (and `public int WinnerId = -1; public MatchOutcome Outcome = MatchOutcome.Ongoing;` on `SimHost`).
    - When `BodyClass.Apex` is consumed in Tier 5 (or when the climax Great Attractor is consumed), set `WinnerId = consumer.Id` and `Outcome = MatchOutcome.VictoryGreatAttractor`.
    - When `Singularities.Count > 1` and only 1 singularity remains `Alive` in Tiers 3–5, set `WinnerId = survivor.Id` and `Outcome = MatchOutcome.VictoryByConsumption`.
    - Display the active match outcome / climax status clearly on `HudOverlay._stateLabel` (or a dedicated center/top banner label).
- **Test to Add (`RpgTests.cs`):** Verify devouring *The Great Attractor* in Tier 5 sets `Outcome == MatchOutcome.VictoryGreatAttractor` and `WinnerId`, and eliminating the last rival in Tier 3+ sets `Outcome == MatchOutcome.VictoryByConsumption`.

### Fix #4: `SessionSerializer.Restore` Slot Leak & Open Mutation Draft Persistence
- **Files:** `Game/Accretion.Core/Save/SaveCodec.cs` (lines 130–165), `Game/Accretion.Core/Save/SaveModels.cs` (lines 26–42), `Game/Accretion.Core/Sim/SimHost.cs` (lines 75–86, 157–167), `Game/Accretion.Core/Rpg/Arena.cs` (lines 49–66)
- **Problem:**
  1. `SessionSerializer.Restore` calls `host.AddSingularity(...)` (which always joins `Arena(1)`) and then `host.Place(s.Id, ss.Tier, ...)` (which detaches from `Arena(1)` if `ss.Tier != 1`), leaving dead dummy `Singularity(-1)` entries in `Arena(1).Members` and wasting `GravityWorld.Attractors` slots (`MaxAttractors = 8`).
  2. `SingularitySave` does not persist `PendingDrafts` or `Kills`, so saving while a mutation draft is open loses all unpicked drafts upon restore (`Level` was already incremented, so `OpenDraft()` is never re-triggered).
- **Required Fix:**
  - Add an overload `SimHost.AddSingularity(Archetype arch, bool rival, int startTier, Vector2? startPos = null)` so `SessionSerializer.Restore` places each restored singularity directly into `GetArena(ss.Tier)` at `(ss.PosX, ss.PosY)` without touching `Arena(1)`.
  - Also update `Arena.Join` to reuse any inactive/detached slot (`Members[i].Id == -1 && World.Attractors[i].Active == 0`) before appending a new attractor slot.
  - Add `[JsonPropertyName("pending_drafts")] public int PendingDrafts { get; set; }` and `[JsonPropertyName("kills")] public int Kills { get; set; }` to `SingularitySave`; on `Restore`, restore `PendingDrafts` and `Kills`, and if `s.PendingDrafts > 0`, call `s.EnsureDraftOpen()` (or trigger `OpenDraft()`) so open drafts survive save/load.
- **Test to Add (`NetAndSaveTests.cs`):** Save and restore a session where a singularity is in Tier 3 with `DraftOpen == true`; assert `Arena(1)` has `0` dummy members and the restored singularity in Tier 3 still has `DraftOpen == true` with identical `DraftChoices`.

---

## 🟠 Batch 2: Important Fixes (`#5–#9`)

### Fix #5: Tethered Matter Orbiting Its Anchor & `PhysEventKind.TetherBroken` Emission
- **Files:** `Game/Accretion.Core/Physics/GravityWorld.cs` (lines 184–196, 219–253), `Game/Accretion.Core/World/TierSpawner.cs` (lines 90–103)
- **Problem:**
  1. `TierSpawner` sets `AnchorIndex` on `Tethered` bodies, copied to `b.Anchor` in `GravityWorld.LoadSpawn`, but `IntegrateRange` never reads `b.Anchor`. When the anchor `Hazard` moves, the tethered matter stays frozen at its initial spawn position.
  2. When `b.Strain >= b.MassResistance * TetherBreakStrain`, `b.Class` changes to `BodyClass.Sub` inside `IntegrateRange` without emitting `PhysEventKind.TetherBroken`.
- **Required Fix:**
  - In `GravityWorld.IntegrateRange`: while `b.Class == BodyClass.Tethered`, if `b.Anchor >= 0 && b.Anchor < BodyCount && bodies[b.Anchor].Alive != 0`, apply the anchor's velocity displacement (`bodies[b.Anchor].Velocity * Dt`) and gentle spring/orbital keeping toward `bodies[b.Anchor].Position` (clamped/bounced to `±E`) so tethered clusters travel with their host Hazard/Apex until broken free.
  - When a tether reaches break strain (`b.Strain >= b.MassResistance * TetherBreakStrain`), either resolve the transition & `Emit(PhysEventKind.TetherBroken, ...)` deterministically inside `ResolveHorizons()` (single-threaded) or flag `b.Strain = -1f` in `IntegrateRange` and emit `PhysEventKind.TetherBroken` in a deterministic post-pass before `ResolveHorizons()`.
- **Test to Add (`PhysicsTests.cs`):** Verify a `Tethered` body follows a moving `Hazard` anchor until an attractor breaks its tether, emitting `PhysEventKind.TetherBroken`.

### Fix #6: Cross-Tier Parallax Registration, `focus` Uniform, Cross-Tier Rivals & Multi-Scale Isolation Window
- **Files:** `Game/src/ArenaView.cs` (lines 36, 44–60, 74–125), `Game/shaders/depth_grid.gdshader`, `Game/Accretion.Core/Sim/SimHost.cs` (line 142), `Game/src/HudOverlay.cs` (lines 171–198)
- **Problem:**
  1. `ArenaView` never passes `FocusPos` to `depth_grid.gdshader`'s `focus` uniform.
  2. `ArenaView.Refresh` scales background layer `focusTier - k` by `0.1^k` AND pushes it to `Y = -300 * k` under a perspective camera at `Y = +180..450`, which adds perspective foreshortening ($\sim 0.375\times$) on top of the $0.1\times$ scale.
  3. Rivals in a higher tier (`tier > focusTier`) are invisible on both `ArenaView` and `HudOverlay`, and ascending to a new tier grants no post-ascension isolation grace ticks (`Multi-Scale Isolation Window`, `02_Game_Design_Brief.md` §4.1.3).
- **Required Fix:**
  - Store the `ShaderMaterial` reference on `ArenaView.Layer` and set `mat.SetShaderParameter("focus", new Vector2(FocusPos.X, FocusPos.Y))` (scaled appropriately per layer) each frame.
  - Keep background layers close in $Y$ (e.g., `LayerSpacing = 4f` with `layer_alpha` fade `1.0 / 0.45 / 0.2` on `depth_grid.gdshader`) OR compensate `layer.Root.Scale` by `(camHeight - layerY) / camHeight` around `FocusPos` so the $10\times$ coordinate projection aligns under the perspective camera.
  - In `SimHost.Ascend`: grant the ascending singularity a brief post-ascension isolation grace window (`InvulnTicks = 180` / 3 seconds on its new `Attractor` + a `Singularity.IsolationTicks = 180` guard in `Arena.ResolveDuels()`).
  - In `HudOverlay.ThreatLayer._Draw`: include rivals in *other* tiers by projecting their position into the player's tier via `ScaleRebaser.ProjectPosition(rp, ra.TierIndex, arena.TierIndex)` and annotating their tier (`T{ra.TierIndex}`) on the edge arrow label.

### Fix #7: Lensing vs. Accretion Disk Horizon Radius & `mobile` Renderer Sort Priority
- **Files:** `Game/src/SingularityVisual.cs` (lines 35–46), `Game/scenes/SingularityVisual.tscn`, `Game/shaders/gravitational_lensing.gdshader`, `Game/src/ArenaView.cs` (lines 49–55), `Game/src/MultiMeshBridge.cs` (lines 40–42)
- **Problem:**
  1. `SingularityVisual.UpdateVisual` scales `Disk` to `9 * R` (half-extent `4.5 * R`, `horizon_radius = 0.22` $\rightarrow$ `0.99 * R`), but scales `Lens` to `24 * R` (half-extent `12 * R`, `horizon_radius = 0.12` $\rightarrow$ `1.44 * R`), making the black lensing hole 44% larger than the physics event horizon and swallowing the inner accretion photon ring.
  2. `depth_grid.gdshader` and `matter_disc.gdshader` both write `ALPHA` at `render_priority = 0`, which can sort after or conflict with `hint_screen_texture` backbuffer copy on Godot's `mobile` renderer.
- **Required Fix:**
  - Set `gravitational_lensing.gdshader` default `horizon_radius = 0.0833` (`1.0 / 12.0`, so `0.0833 * 12 * R == 1.0 * R`, matching the exact physics `horizonRadius` and inner photon ring).
  - Set explicit `RenderPriority` ordering: `depth_grid` material at `RenderPriority = -2`, `matter_disc` material at `RenderPriority = -1`, `Lens` (`hint_screen_texture`) at `RenderPriority = 1`, and `Disk` (`blend_add`) at `RenderPriority = 2`.

### Fix #8: Aspect-Ratio Anchoring (`1280x800` Steam Deck) & Zero-Allocation Steady State in `HudOverlay`
- **Files:** `Game/src/HudOverlay.cs` (lines 48–199)
- **Problem:**
  1. `HudOverlay.Build` hardcodes `1920x1080` coordinates (`1920 - 420`, `1080 - 150`, `center = (960, 540)`), which drift off-anchor under `window/stretch/aspect="expand"` on `1280x800` (16:10 Steam Deck, virtual canvas `1920x1200`).
  2. `HudOverlay._Process` updates `_coreLabels` unconditionally every frame, rebuilds `_cardLabels` every frame while `DraftOpen` is true, and `ThreatLayer._Draw` allocates `new Vector2[3]` and `$"{dist:0}"` every frame.
- **Required Fix:**
  - Anchor `top` (`TopLeft`), `cores` (`TopRight`), `skills` (`BottomWide` / `CenterBottom`), and `_draftRow` (`CenterBottom`) using Godot `Control.LayoutPreset` + offsets so they adapt cleanly to both `1920x1080` (16:9) and `1280x800` (16:10).
  - In `ThreatLayer._Draw`: use `GetViewportRect().Size * 0.5f` for `center` and half-extents, reuse a cached `Vector2[3]` field for `DrawColoredPolygon`, and only redraw/format when positions or buckets change.
  - Guard `_coreLabels` and `_cardLabels` updates with change detection (track `_lastCoreHash` and `_lastDraftHash` / `_lastDraftOpen`) so steady-state `_Process` allocates zero strings.

### Fix #9: Log-Domain Mass Scaling Consistency (`ScaleRebaser.AddLog10` / Tier-Relative Scaling)
- **Files:** `Game/Accretion.Core/Physics/GravityWorld.cs` (lines 20, 255–262), `Game/Accretion.Core/Scale/CompositeCoord.cs` (lines 46–57)
- **Problem:** `ScaleRebaser.AddLog10` and `SubLog10` exist in `CompositeCoord.cs` but are unused in `GravityWorld`. Meanwhile `GravityWorld.Consume` adds `b.Mass * MassGainPerRel` directly to `at.Log10Mass` with no tapering as the singularity grows within a tier.
- **Required Fix:**
  - Either taper `MassGainPerRel` gently by current within-tier radius/progress OR document/wire `ScaleRebaser.AddLog10` for linear-mass transfers (such as PvP consumption in `Arena.ResolveDuels`), ensuring all existing progression and time-to-ascend balance tests pass cleanly.

---

## 🟡 Batch 3: Minor Fixes & Repo Hygiene (`#10–#12`)

### Fix #10: Authenticate `schema_version` in Release Envelope & Cap GZip Decompression Size
- **Files:** `Game/Accretion.Core/Save/SaveCodec.cs` (lines 36–70)
- **Required Fix:**
  - Include the 4-byte `schema_version` header (or full `Magic + schema_version + payload`) in the `SHA-256` hash calculation in `Wrap`/`Unwrap`, verify `schema_version >= 1` on `Unwrap`, and enforce a decompression cap (e.g., `MaxDecompressedBytes = 16 * 1024 * 1024`) when reading from `GZipStream` to prevent decompression bombs.

### Fix #11: Mouse Aim Relative to Player Attractor Position
- **Files:** `Game/src/GameRoot.cs` (lines 97–107)
- **Required Fix:**
  - In `GameRoot.MouseAim()`, compute the direction from the player's actual current physics position (`var (arena, idx) = _host.SlotOf(PlayerId); var p = arena.World.Attractors[idx].Position; return new Vector2(hit.X - p.X, hit.Z - p.Y);`) instead of `_cam.GlobalPosition`.

### Fix #12: Clean Up `.csproj.old`, `.cs.uid` Files, `.gdignore`, and `GravityWorld.Dispose`
- **Files:** `Game/Accretion.Game.csproj.old`, `Game/Accretion.Core/.gdignore`, `Game/Accretion.Tests/.gdignore`, `Game/Accretion.Core/Physics/GravityWorld.cs`
- **Required Fix:**
  - Delete `Game/Accretion.Game.csproj.old` and all `*.cs.uid` files inside `Game/Accretion.Core/` and `Game/Accretion.Tests/`.
  - Create empty `.gdignore` files in `Game/Accretion.Core/.gdignore` and `Game/Accretion.Tests/.gdignore` so Godot 4.7.2 does not generate `.uid` files inside pure-C# test/library folders.
  - Implement `IDisposable` on `GravityWorld` to dispose `_latch` (`CountdownEvent`).
