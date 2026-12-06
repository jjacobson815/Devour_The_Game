# Beauty Corner Vertical Slice — Internal Execution Plan

## Scene Tree Contract (`Game/scenes/BeautyCorner.tscn`)
```text
BeautyCorner (Node3D, script: res://src/BeautyCorner/BeautyCornerController.cs)
├── WorldEnvironment (Environment: ACES tonemap_mode=3, tonemap_white=5.5, glow_enabled=true, glow_normalized=true, glow_intensity=0.85, glow_strength=1.1, glow_bloom=0.18, glow_hdr_threshold=0.90, depth fog blue-teal Color(0.04, 0.12, 0.22))
├── LightingRig (Node3D)
│   ├── SunKeyLight (DirectionalLight3D: cool cyan-white Color(0.75, 0.94, 1.0), energy=1.35, shadows=true)
│   ├── VortexCoreLight (OmniLight3D at (3.8, 0.3, 0.2): warm gold-amber Color(1.0, 0.78, 0.42), energy=4.5, range=18.0, attenuation=1.1)
│   ├── CavernRimLight (OmniLight3D at (-6.5, -1.0, 3.0): violet-magenta Color(0.68, 0.32, 0.95), energy=2.0, range=16.0)
│   └── AbyssBackLight (OmniLight3D at (0.5, 4.5, -9.0): deep cyan-teal Color(0.22, 0.72, 0.92), energy=2.8, range=28.0)
├── CameraRig (Node3D)
│   └── Camera3D (current=true, fov=38.0, near=0.2, far=200.0, pos=(0.0, 2.2, 16.5), look_at=(0.0, -0.3, 0.0))
├── ForegroundFrame (Node3D — populated by MacroDepthStack)
├── CavernArena (Node3D — populated by OrganicCavernBuilder)
├── BackgroundAbyss (Node3D — populated by MacroDepthStack)
├── BeautySingularity (Node3D, Pass 2)
├── MicrobeSystem (Node3D, Pass 3)
├── CombatFeedback (Node3D, Pass 3)
└── BeautyArpgHud (CanvasLayer, Pass 3)
```

## Shared World Coordinates & Vertex Color Contract
- **Visible Frustum at z=0**: X in `[-10.2, +10.2]`, Y in `[-6.0, +5.4]`.
- **Singularity Focal Well**: `(3.8, 0.3, -1.2)`.
- **Playable Curved Tissue Bridge Splines**:
  - Upper-Left Ledge Spur: `(-8.5, 2.2, -1.2) -> (-5.6, 1.9, 0.4) -> (-2.8, 1.4, 0.8) -> (-1.8, -0.8, 1.6)`
  - Lower-Left Spur: `(-8.8, -3.0, 2.4) -> (-5.2, -2.0, 2.0) -> (-1.8, -0.8, 1.6)`
  - Main Sweeping Bridge Arch: `(-1.8, -0.8, 1.6) -> (0.8, -1.9, 1.4) -> (3.6, -3.0, 1.8) -> (6.8, -2.0, 1.0) -> (9.2, -0.2, 0.2)`
  - Top Cavern Canopy Arch: `(-9.0, 5.2, 1.5) -> (-3.5, 4.6, 0.5) -> (2.5, 4.5, -0.5) -> (8.8, 4.8, 1.2)`
- **Vertex Color Channels (`COLOR`)**:
  - `COLOR.r` = Baked Cavity AO (`0.0` deep pores/undersides, `1.0` exposed crests)
  - `COLOR.g` = Ridge/Curvature mask (`1.0` convex ridges/arch rims/pore lips, `0.0` flats)
  - `COLOR.b` = Membrane Thinness / Backlit SSS mask (`1.0` thin webs & right porous arches)
  - `COLOR.a` = Layer/Zone tag (`0.0` foreground tendril, `0.5` midground iridescent bridge, `1.0` warm backlit porous rib/arch)
- **Screenshot Output**: `.agents/artifacts/beauty_corner/`

## Disjoint Parallel File Ownership
- **Coordinator**: `Game/scenes/BeautyCorner.tscn`, `Game/src/BeautyCorner/BeautyCornerController.cs`, Pass 1 builders & shaders (`OrganicCavernBuilder.cs`, `MacroDepthStack.cs`, `clay_audit.gdshader`, `cavern_volumetrics.gdshader`, `foreground_tendril.gdshader`)
- **Pass 2 Worker A**: `Game/shaders/beauty_corner/iridescent_tissue.gdshader`, `Game/src/BeautyCorner/BeautyLookDev.cs`
- **Pass 2 Worker B**: `Game/src/BeautyCorner/BeautySingularity.cs`, `Game/shaders/beauty_corner/vortex_plasma.gdshader`, `Game/shaders/beauty_corner/vortex_lensing.gdshader`, `Game/shaders/beauty_corner/pull_tether.gdshader`
- **Pass 3 Worker C**: `Game/src/BeautyCorner/BeautyMicrobeRig.cs`, `Game/src/BeautyCorner/BeautyCombatFeedback.cs`, `Game/shaders/beauty_corner/microbe_biolum.gdshader`, `Game/shaders/beauty_corner/crystal_shard.gdshader`
- **Pass 3 Worker D**: `Game/src/BeautyCorner/BeautyArpgHud.cs`
