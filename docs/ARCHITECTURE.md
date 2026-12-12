# Beauty Corner — Architecture

Beauty Corner is a **presentation-only sandbox**. There is no authoritative simulation, networking or save data: all
gameplay state (vortex position, cooldowns, mana, microbe HP) lives in `BeautyCornerController` and is stepped from
`_Process`. Everything in the scene is generated procedurally at `_Ready`. There are no imported meshes or textures.

- **Engine:** Godot 4.7.2 .NET, `Godot.NET.Sdk/4.7.2`, `net8.0`, nullable enabled, `AllowUnsafeBlocks`.
- **Renderer:** Forward+ (Vulkan) on desktop: `renderer/rendering_method="forward_plus"`, `config/features` tag `"Forward Plus"`.
  Mobile exports use `rendering_method.mobile="mobile"`. Mobile was benchmarked on desktop (F-08): about 15–30 % less GPU time,
  but visibly weaker glow on the vortex core, tethers and hit flares, plus more pore aliasing. Forward+ is kept for the beauty target.
  Test Mobile any time with `godot --rendering-method mobile`.
- **Namespace:** `Accretion.Game` for every class.
- **Dependencies:** `Godot` and the BCL only (`System`, `System.IO`, `System.Collections.Generic`, `System.Threading.Tasks`).

## 1. Scene tree (`Game/scenes/BeautyCorner.tscn`)

```text
BeautyCorner                Node3D        BeautyCornerController.cs   (root; owns all gameplay state)
├── WorldEnvironment                      ACES tonemap (white 5.5), glow (HDR threshold 0.9), depth fog 11.5→36 m
├── LightingRig
│   ├── SunKeyLight         DirectionalLight3D  cool cyan-white, energy 1.35, shadows
│   ├── VortexCoreLight     OmniLight3D         warm gold, energy 4.5, follows the vortex
│   ├── CavernRimLight      OmniLight3D         violet-magenta rim at (-6.5,-1,3)
│   └── AbyssBackLight      OmniLight3D         cyan-teal back light at (0.5,4.5,-9)
├── CameraRig/Camera3D      fov 38°, pos (0,2.2,16.5) looking at (0,-0.3,0)
├── ForegroundFrame         filled by MacroDepthStack    (layer 1: dark out-of-focus tendrils, porous right rib)
├── CavernArena             filled by OrganicCavernBuilder (layer 2: SDF tissue bridges + arches)
├── BackgroundAbyss         filled by MacroDepthStack    (layer 3: recessed walls, mist curtains, god-rays)
├── BeautySingularity       Node3D   BeautySingularity.cs     (core, plasma, lensing, tethers, motes)
├── MicrobeSystem           Node3D   BeautyMicrobeRig.cs      (4 mites, 4 swimmers, 18 crystal shards)
├── CombatFeedback          Node3D   BeautyCombatFeedback.cs  (hit flares, HP bars, combat text)
└── BeautyArpgHud           CanvasLayer (Layer 2)  BeautyArpgHud.cs
```

The controller's `[Export]` node paths (`Camera`, `ForegroundFrame`, `CavernArena`, …) are wired in the `.tscn`, and
`_Ready` falls back to `GetNodeOrNull` by name.

## 2. Components

| File | Lines | Type | Responsibility |
|---|---|---|---|
| `BeautyCornerController.cs` | ~1010 | `Node3D` | Boot order, input, the interactive step, ability resolution, showcase timeline, clay/layer toggles, CLI capture modes, playtest hooks |
| `OrganicCavernBuilder.cs` | 859 | plain class | 3D SDF → Naive Surface Nets → Taubin smoothing. Builds watertight bridges, arches and fenestrated trabecular webbing, bakes AO/curvature/thinness into vertex colours, exposes spline samplers and minimap `TopologyPolylines` |
| `MacroDepthStack.cs` | 288 | plain class | Foreground framing tendrils and background abyss enclosure, mist and god-ray quads. `UpdateParallax(cameraDelta)` shifts layers for macro-lens depth |
| `BeautyLookDev.cs` | 107 | plain class | Swaps clay materials for `iridescent_tissue` look-dev materials (hero + background variants). Pushes `u_vortex_pos` / `u_time` each frame. `SetClayOverride` |
| `BeautySingularity.cs` | 449 | `Node3D` | Pitch-black horizon core, two-layer HDR plasma disc, screen-space lensing quad, up to 8 curved Bézier pull tethers (24 segments each), 180 motes, an occlusion x-ray ring (`OcclusionXray`), surge pulses |
| `BeautyMicrobeRig.cs` | 1213 | `Node3D` | 4 articulated 8-legged mites crawling along bridge splines, 4 flagellated swimmers (nucleus, organelles, 3 whip flagella), 18 orbiting shards. Holds per-microbe HP, pull offsets and respawn timers |
| `BeautyCombatFeedback.cs` | 734 | `Node3D` | Pool of 4 additive sunburst flare quads, custom-drawn overhead HP/status bars, 6 pooled floating combat-text labels (real damage from pre-built string tables, greedy oldest-first overlap resolution against labels and HP bars), target-lock brackets and hover ring |
| `BeautyArpgHud.cs` | 1264 | `CanvasLayer` | Vector-drawn HUD: split HP/mana globe, red damage vignette, collapse overlay with countdown, SHIELDED and GOD MODE tags (`SetPlayerStatus`), 5-slot hotbar with cooldown sweeps, buff/XP tray, top-centre Target Health, 2 passive slots, minimap with cavern contours and enemy pips, ARPG cursor reticle, controls hint. `HitTestHotbarSlot` |
| `BeautyPlaytestDriver.cs` | 667 | `Node` | **Test only.** Input-injecting playtest added on `--playtest`. See [TESTING.md](TESTING.md) |

### Boot order (`BeautyCornerController._Ready`)

1. Resolve node references and lights, then point the camera at `(0,-0.3,0)`.
2. Load `clay_audit`, `foreground_tendril` and `cavern_volumetrics` shaders.
3. `OrganicCavernBuilder.Build(CavernArena, clay)`. This is the heaviest step: it generates SDF meshes on the main thread.
4. `MacroDepthStack.Build(ForegroundFrame, BackgroundAbyss, …)`.
5. `BeautyLookDev.ApplyLookDev(...)`, which replaces the clay materials with iridescent tissue straight away.
6. `Singularity.Init()`, `Microbes.Init()`, `CombatFeedback.Init(camera, microbes)`, `ArpgHud.Init(cavern polylines)`.
7. Branch on the CLI:
   - `--capture-pass1|2|3|interactive`: run the scripted capture sequence, then quit. Pass 1 calls
     `ApplyClayMode(false, useLookDev: false)` so its macro-lit frame bypasses the look-dev overrides.
   - `--playtest`: add a `BeautyPlaytestDriver` child, then continue as interactive.
   - Otherwise: interactive mode. Fit the window inside the usable screen rect and force a visible arrow cursor.

## 3. Frame loop

`_Process(delta)` clamps `dt ≤ 0.05`, reads the cursor (`PlaytestCursorOverride ?? viewport mouse`), then:

**Interactive (`StepInteractive`)**
0. Survival timers: fade the damage flash, tick the post-respawn shield, count down a collapse (re-form at 0). Scale the singularity down while collapsed.
1. Tick the 5 cooldowns. Regenerate mana (+0.11/s) and HP (+0.025/s).
2. Steering: WASD/arrows set a normalised desired velocity (5.8 u/s X, 5.2 u/s Y). Otherwise a held LMB drag projects
   the cursor onto the `z = -1.2` plane and seeks it at ≤ 6.8 u/s. Velocity is lerped (`dt·10`), and the position is clamped to
   **X ∈ [-5.6, 7.2], Y ∈ [-2.5, 3.2]** (public consts `VortexMinX/MaxX/MinY/MaxY`). Zoom is clamped to
   [`ZoomMin` −4.0, `ZoomMax` +1.6] in steps of `ZoomStep` 0.85. Both limits were tightened after playtest findings F-02 and F-04.
3. Push the vortex position to the singularity, the vortex light, the look-dev shaders and the microbe rig.
4. Camera follow plus sway, then `_zoomOffset` dolly and foreground parallax.
5. `Microbes.UpdateInteractive`, then `StepRetaliation` (microbes within 4.2 u lash the vortex on per-microbe timers → `DamagePlayer`; HP 0 starts a collapse), then hover pick (screen distance < 58 px), then auto re-lock to the nearest alive microbe.
6. Tethers: cast tethers count down. Two ambient tethers attach to the nearest microbes within 5.5 u and apply pull impulses.
   Every 0.75 s a microbe within 2.35 u takes 9 % ambient "accretion" damage. Crimson `hostile` tethers show recent lashes.
   Ambient pull, tethers and passive damage pause while collapsed.
7. Feed `CombatFeedback.UpdateInteractiveFeedback` and `ArpgHud.SetInteractiveHudExtras` / `SetPlayerStatus` / `UpdateHudState`.

**Showcase (`StepShowcase`)** runs a deterministic 10 s looping timeline (`TimelineDuration`). Microbes, tethers, combat
text and HUD values are pure functions of `t`, which is what makes the `--capture-pass3` frames reproducible.

`_UnhandledInput` handles mouse motion/buttons/wheel and key presses (no echo). The full mapping is in [GAMEPLAY.md](GAMEPLAY.md).

## 4. Shared world contracts

**World frame.** At `z = 0` the visible frustum is X ∈ [-10.2, 10.2], Y ∈ [-6.0, 5.4] (the minimap uses ±10.2 × ±5.5).
The default vortex focal well is `(3.8, 0.3, -1.2)`.

**Bridge splines** (defined in `OrganicCavernBuilder`; mites crawl along these):

| Spline | Points |
|---|---|
| Upper-left ledge spur | (-8.5,2.2,-1.2) → (-5.6,1.9,0.4) → (-2.8,1.4,0.8) → (-1.8,-0.8,1.6) |
| Lower-left spur | (-8.8,-3.0,2.4) → (-5.2,-2.0,2.0) → (-1.8,-0.8,1.6) |
| Main sweeping arch | (-1.8,-0.8,1.6) → (0.8,-1.9,1.4) → (3.6,-3.0,1.8) → (6.8,-2.0,1.0) → (9.2,-0.2,0.2) |
| Top canopy arch | (-9.0,5.2,1.5) → (-3.5,4.6,0.5) → (2.5,4.5,-0.5) → (8.8,4.8,1.2) |

**Vertex colour channels** (baked by the SDF mesher, read by `clay_audit` / `iridescent_tissue` / `foreground_tendril`):

| Channel | Meaning |
|---|---|
| `COLOR.r` | Cavity AO (0 = deep pore or underside, 1 = exposed crest) |
| `COLOR.g` | Ridge / convex curvature mask |
| `COLOR.b` | Membrane thinness, which drives back-lit subsurface scattering |
| `COLOR.a` | Zone tag: 0 foreground tendril, 0.5 mid-ground iridescent bridge, 1 warm back-lit porous rib |

## 5. Shader catalogue (`Game/shaders/beauty_corner/`)

| Shader | Used by | Render mode | Key uniforms |
|---|---|---|---|
| `clay_audit` | Cavern and depth stack in clay mode | opaque, Burley + GGX | `u_base_value`, `u_ao_floor`, `u_pore_scale`, `u_pore_depth`, `u_rim_boost` |
| `iridescent_tissue` | `BeautyLookDev` (hero + background) | opaque | `u_irid_strength`, `u_sss_strength`, `u_ao_power`, `u_pore_scale`, `u_vortex_pos`, `u_time`, `u_is_background` |
| `foreground_tendril` | Foreground framing | opaque | `u_tint`, `u_rim_tint`, `u_backlight_tint`, `u_backlight_strength`, `u_clay_mode` |
| `cavern_volumetrics` | Mist curtains, god-rays | unshaded, mix, no depth write | `is_god_ray`, `mist_color_deep/glow`, `ray_color`, `density`, `time_offset`, `clay_mode` |
| `vortex_plasma` | Singularity disc (2 layers) | unshaded, mix | `u_layer_mode` (0 core + inner spiral, 1 halo + sparks), `u_tilt`, `u_intensity`, `u_spin_speed`, `u_horizon_radius` |
| `vortex_lensing` | Screen-space lens quad | unshaded, mix | `strength`, `horizon_radius`, `chromatic`, `swirl_strength`, `ring_tint` |
| `vortex_xray` | `OcclusionXray` billboard on the singularity | unshaded, mix, **depth test off**, reads `hint_depth_texture` | `u_ring_color`, `u_core_color`, `u_ring_radius`, `u_ring_width`, `u_opacity`, `u_occlusion_bias`. Draws a dashed cyan ring only where opaque geometry is ≥ 0.15 m in front of the vortex (F-03) |
| `pull_tether` | Tether ribbons | unshaded, **additive** | `u_p0/u_p1/u_p2` (quadratic Bézier), `u_width`, `u_color_outer`, `u_intensity` |
| `microbe_biolum` | Mites and swimmers | opaque or translucent | `u_color_primary/secondary/rim`, `u_emission_strength`, `u_rim_power`, `u_cell_scale`, `u_pulse_speed`, `u_hit_flash`, `u_translucent` |
| `crystal_shard` | Orbiting shards | opaque | `u_cyan_tint`, `u_violet_tint`, `u_core_white`, `u_glow_strength` |

Shaders and scripts are referenced by `res://` path. Their `.uid` sidecars were first generated by the Godot import on this branch and are committed. Uniform names are cached as `static readonly StringName`
fields so per-frame `SetShaderParameter` calls don't allocate.

## 6. Performance rules (zero-allocation contract)

- No LINQ anywhere in `src/BeautyCorner/`.
- `.ToArray()`, string interpolation and `new` collections only appear in one-time `Init()`/`Build()` code, CLI capture
  logging, or `BeautyPlaytestDriver` (test only, never instantiated in normal play).
- Per-frame code (`_Process`, `StepInteractive`, `StepShowcase`, `UpdateInteractive*`, `_Draw`) uses pre-sized arrays, `Span<T>`,
  static string tables (combat numbers, cooldown labels `CooldownTableSize = 100`) and cached `StringName`s.
- `PlaytestCursorOverride` is a `Vector2?`, a nullable struct, so reading it doesn't allocate.

### Measured cost and render quality (F-09)

`-- --bench` (`BeautyBenchDriver`) measures frame time and **GPU time** (`ViewportSetMeasureRenderTime`) with one feature off at
a time, plus triangle counts and startup timings. Reports are written to `.agents/artifacts/beauty_corner/bench/bench_report_<renderer>.md`.

Findings on Intel Iris Xe at 1280×720, Forward+:
- The iGPU is limited by pixel count: 3D scale 0.75 saves about 30 % of GPU time.
- Nearly all of the original cost was `iridescent_tissue`. It evaluated the pore field 4 times per pixel (value plus 3
  finite-difference taps, each two 27-cell Voronoi lookups) on the cavern and the full-screen background dome.
- Lights, shadows, glow, fog and the vortex effects cost 0.1–1.7 ms each.

The fix is a quality switch on the tissue shader (`u_fast_pore_normals`, set through `BeautyLookDev.SetFastPoreNormals`):

| Quality | Pore normals | GPU ms | Notes |
|---|---|---|---|
| High | original finite differences (4 evaluations) | ≈ 40 | Signed-off look: the dense dark-pit sparkle comes from the 0.035 step aliasing the fine octave |
| Fast | exact analytic gradient from the same Voronoi pass (1 evaluation) | ≈ 17 | Same pore pattern and palette; smoother, glossier dimples |

`RenderQuality.Auto` (default) starts at High, averages GPU time over 60 frames after a 1.5 s warm-up, and drops to Fast above
`AutoQualityGpuBudgetMs` (22 ms). It decides once, so it never flip-flops. `--quality=high|fast|auto` or `F8` overrides it. All
`--capture-*` modes force High, so the scripted screenshots stay comparable with the baseline.

**Startup:** `BuildSurfaceNetsMesh` samples its SDF field (about 280k samples for the hero cavern) and bakes per-vertex colours with
`Parallel.For`. The callbacks are pure functions of position and each sample writes its own index, so the mesh is identical
(clay capture diff 1.2/255 = noise). Startup went from 5.2 s to 0.9 s on 12 cores. `_Ready` logs the per-step timings.

Screenshot frames take about 140 ms because of GPU readback; that's expected.

## 7. Extending the slice

- **New ability:** add a cooldown and mana cost to `AbilityCooldownDurations` / `AbilityManaCosts` (fixed size 5, matching the
  HUD's 5 slots). Add a `case` in `TryCastAbility` that uses `FindNearestAliveMicrobes`, `AssignCastTether` and `ApplyInteractiveDamage`,
  and bind a key in `_UnhandledInput`. Widening past 5 slots means changing `BeautyArpgHud` slot layout and `_slotRects`.
- **New microbe type:** extend `BeautyMicrobeRig` (`TotalMicrobeCount` is a `const` used to size controller scratch arrays). Keep
  `GetMicrobeAnchor`, `IsMicrobeAlive`, `DamageMicrobe` and `ApplyPullImpulse` semantics. Return a new `GetMicrobeType` id so the minimap colours it.
- **New geometry:** write an SDF and mesh it with the reusable Surface Nets path in `OrganicCavernBuilder` (also used by
  `MacroDepthStack` for the porous rib). Bake the four vertex-colour channels so both clay and look-dev shaders work.
- **New debug toggle:** add a key in `_UnhandledInput` and a matching check in `BeautyPlaytestDriver.ScenarioDebugToggles`.
- **Always:** run `tools/run-playtests.ps1` and compare the captures against `baseline_2026-12-02/`.
