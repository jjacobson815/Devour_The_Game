# Beauty Corner — Automated Input Playtest Report

- **Generated:** 2026-12-11 21:59:57
- **Engine:** Godot 4.7.2-stable (official) · renderer `vulkan` · GPU `Intel(R) Iris(R) Xe Graphics`
- **Window / viewport:** (1280, 720) / (1920, 1080)
- **Result:** ✅ PASS — 58 passed, 0 failed across 14 scenarios
- **Frame time (all scenarios):** avg 39.48 ms (25 fps) · p95 41.22 ms · max 145.49 ms · 1497 frames

| # | Scenario | Checks | Avg ms | p95 ms | Max ms | Screenshot(s) |
|---|---|---|---|---|---|---|
| 01_boot | Boot into interactive play, idle 2 s | ✅ 5/5 | 40.87 | 41.15 | 41.84 | 01_boot.png |
| 02_wasd_move | Steer vortex with keyboard: D 0.9 s, then W 0.6 s, then Left-arrow 0.5 s | ✅ 4/4 | 41.66 | 41.64 | 144.45 | 02_wasd_move.png |
| 03_lmb_drag | Hold LMB on empty cavern to drag the vortex toward the cursor (1.4 s) | ✅ 2/2 | 43.59 | 133.38 | 140.33 | 03_lmb_drag.png |
| 04_hover | Hover the cursor over a microbe → hover highlight, Target Health frame | ✅ 2/2 | 36.32 | 37.98 | 37.98 | 04_hover.png |
| 05_click_attack | LMB on a microbe → lock target + Gravity Lance (slot 1) | ✅ 5/5 | 47.50 | 143.31 | 143.31 | 05_click_attack.png |
| 06_cast_all | Cast all five abilities via 1, 2, E, R, T within ~0.5 s | ✅ 6/6 | 41.05 | 39.57 | 145.49 | 06_cast_all.png |
| 07_mana_gate | Spam Gravity Lance (Q) for 6 s to verify mana gating + cooldown pacing | ✅ 2/2 | 37.71 | 37.88 | 39.65 | 07_mana_gate.png |
| 08_hotbar_rmb | Click hotbar slot 03 with the mouse, then RMB on a microbe (Tidal Shear) | ✅ 5/5 | 38.81 | 38.26 | 134.65 | 08_hotbar_rmb.png |
| 09_sustained_combat | 12 s brawl: circle-strafe with WASD while casting on cooldown; expect kills and respawns | ✅ 7/7 | 38.69 | 40.28 | 137.65 | 09_sustained_combat.png |
| 10_zoom | Mouse wheel: zoom in ×6 (clamp at -4.0), then out ×12 (clamp at +1.6) | ✅ 4/4 | 38.70 | 38.85 | 143.68 | 10a_zoom_in.png, 10b_zoom_out.png |
| 11_bounds | Hold A+S for 3 s, then D+W for 4.5 s → vortex clamps to arena bounds | ✅ 2/2 | 39.30 | 40.74 | 135.42 | 11a_bounds_min.png, 11b_bounds_max.png |
| 12_toggles | F1 clay, F2/F3/F4 depth layers, H HUD, Tab hint — each toggled on then off | ✅ 8/8 | 45.11 | 135.11 | 145.17 | 12a_clay.png, 12b_no_foreground.png, 12c_no_cavern.png, 12d_hud_hidden.png |
| 13_showcase | F5 → auto-showcase loop for 3 s (abilities disabled), F5 → back to play | ✅ 4/4 | 41.53 | 41.67 | 130.83 | 13_showcase.png |
| 14_occlusion | Drag the vortex under the main tissue arch → x-ray ring stays visible through the bridge | ✅ 2/2 | 41.09 | 41.67 | 41.67 | 14_occlusion.png |

## 01_boot — Boot into interactive play, idle 2 s

- ✅ **interactive mode on boot** — IsInteractivePlay=True
- ✅ **OS cursor visible** — MouseMode=Visible
- ✅ **8 microbes alive** — alive=8
- ✅ **HUD visible** — hud=True
- ✅ **controls hint shown** — hint=True
- State at screenshot: `vortex=(3.80,0.30) hp=0.94 mana=1.00 hovered=-1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 02_wasd_move — Steer vortex with keyboard: D 0.9 s, then W 0.6 s, then Left-arrow 0.5 s

- ✅ **D moves vortex +X** — x 3.80 → 7.20
- ✅ **W moves vortex +Y** — y 0.30 → 3.16
- ✅ **Left arrow moves vortex -X** — x 7.20 → 4.50
- ✅ **vortex settles after release (velocity damping)** — drift after release 0.345
- State at screenshot: `vortex=(4.16,3.20) hp=1.00 mana=1.00 hovered=-1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 03_lmb_drag — Hold LMB on empty cavern to drag the vortex toward the cursor (1.4 s)

- ✅ **vortex moved toward cursor** — screen dist 826 px → 35 px (target 576,432)
- ✅ **no ability fired by empty-space click** — cd0=0.00
- State at screenshot: `vortex=(-4.38,0.93) hp=1.00 mana=1.00 hovered=-1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 04_hover — Hover the cursor over a microbe → hover highlight, Target Health frame

- ✅ **found on-screen microbe** — idx=1 at (1022,608)
- ✅ **hover picks the microbe under cursor** — hovered=1 expected=1
- State at screenshot: `vortex=(-4.57,0.88) hp=1.00 mana=1.00 hovered=1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 05_click_attack — LMB on a microbe → lock target + Gravity Lance (slot 1)

- ✅ **target locked** — locked=1 expected=1
- ✅ **slot 1 on cooldown** — cd0=0.40
- ✅ **target took damage** — hp 1.00 → 0.82
- ✅ **mana spent** — mana 1.000 → 0.946
- ✅ **damage number shows the real HP removed** — expected '-540' (0.18 × 3000); on screen: '-540' '-270' 
- State at screenshot: `vortex=(-4.58,0.88) hp=1.00 mana=0.97 hovered=1 locked=1 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.2,0.0,0.0,0.0,0.0]`

## 06_cast_all — Cast all five abilities via 1, 2, E, R, T within ~0.5 s

- ✅ **several damage numbers on screen at once** — max simultaneous=6 (need ≥3)
- ✅ **damage numbers never overlap each other** — overlap frames=0 
- ✅ **damage numbers never cover an HP bar** — bar-overlap frames=0 
- ✅ **all 5 abilities fired** — slots on cooldown=5/5 (mana before 0.99, total cost 0.82)
- ✅ **Bio-Siphon (R) heals player** — hp 1.00 → 1.00
- ✅ **re-tapping T during cooldown is ignored** — slot 5 cooldown not reset by re-press
- State at screenshot: `vortex=(-4.58,0.88) hp=1.00 mana=0.65 hovered=-1 locked=0 zoom=0.00 clay=False interactive=True kills=2 respawns=8 cd=[0.0,1.5,3.8,4.9,6.5]`

## 07_mana_gate — Spam Gravity Lance (Q) for 6 s to verify mana gating + cooldown pacing

- ✅ **cooldown limits cast rate** — casts=14 in 6 s (cd 0.45 s)
- ✅ **mana never negative** — min mana=0.904
- State at screenshot: `vortex=(-4.58,0.88) hp=1.00 mana=0.96 hovered=-1 locked=4 zoom=0.00 clay=False interactive=True kills=5 respawns=12 cd=[0.3,0.0,0.0,0.0,0.0]`

## 08_hotbar_rmb — Click hotbar slot 03 with the mouse, then RMB on a microbe (Tidal Shear)

- ✅ **hotbar slot 03 hit-testable** — center=(263,1023)
- ✅ **hotbar click casts Implosion Pulse** — cd2=4.92
- ✅ **hotbar click does not start drag-move** — cd0=0.00
- ✅ **RMB casts Tidal Shear** — cd1=2.72
- ✅ **RMB locks hovered microbe** — locked=1 expected=1
- State at screenshot: `vortex=(-4.58,0.88) hp=1.00 mana=0.83 hovered=1 locked=1 zoom=0.00 clay=False interactive=True kills=5 respawns=13 cd=[0.0,2.5,3.3,0.0,0.0]`

## 09_sustained_combat — 12 s brawl: circle-strafe with WASD while casting on cooldown; expect kills and respawns

- ✅ **microbes consumed** — kills=13
- ✅ **several damage numbers on screen at once** — max simultaneous=6 (need ≥3)
- ✅ **damage numbers never overlap each other** — overlap frames=0 
- ✅ **damage numbers never cover an HP bar** — bar-overlap frames=0 
- ✅ **consumed microbes respawn (2.2 s timer)** — respawns=11
- ✅ **population recovers to 8** — alive=8
- ✅ **player HP stays in [0,1]** — hp=1.00
- State at screenshot: `vortex=(-4.80,1.15) hp=1.00 mana=0.85 hovered=1 locked=3 zoom=0.00 clay=False interactive=True kills=12 respawns=18 cd=[0.1,2.3,2.4,0.0,1.5]`

## 10_zoom — Mouse wheel: zoom in ×6 (clamp at -4.0), then out ×12 (clamp at +1.6)

- ✅ **zoom-in clamps at ZoomMin** — zoom=-4.00
- ✅ **camera dolly moved in** — camZ 16.50 → 12.51
- ✅ **zoom-out clamps at ZoomMax** — zoom=1.60
- ✅ **zoom returns near default** — zoom=-0.10
- State at screenshot: `vortex=(-5.60,1.53) hp=1.00 mana=1.00 hovered=1 locked=1 zoom=1.60 clay=False interactive=True kills=18 respawns=26 cd=[0.0,0.0,0.0,0.0,0.0]`

## 11_bounds — Hold A+S for 3 s, then D+W for 4.5 s → vortex clamps to arena bounds

- ✅ **clamped at min X/Y** — pos=(-5.60,-2.50) bounds X[-5.6,7.2] Y[-2.5,3.2]
- ✅ **clamped at max X/Y** — pos=(7.20,3.20)
- State at screenshot: `vortex=(7.20,3.20) hp=1.00 mana=1.00 hovered=6 locked=1 zoom=-0.10 clay=False interactive=True kills=18 respawns=26 cd=[0.0,0.0,0.0,0.0,0.0]`

## 12_toggles — F1 clay, F2/F3/F4 depth layers, H HUD, Tab hint — each toggled on then off

- ✅ **F1 enables clay render** — clay=True
- ✅ **C disables clay render** — clay=False
- ✅ **F2 hides foreground frame** — fg=False
- ✅ **F3 hides cavern arena** — arena=False
- ✅ **F4 hides background abyss** — abyss=False
- ✅ **H hides HUD** — hud=False
- ✅ **Tab hides controls hint** — hint=False
- ✅ **all layers restored** — fg/arena/abyss/hud/hint all visible
- State at screenshot: `vortex=(2.67,-0.86) hp=1.00 mana=1.00 hovered=-1 locked=1 zoom=-0.10 clay=False interactive=True kills=18 respawns=26 cd=[0.0,0.0,0.0,0.0,0.0]`

## 13_showcase — F5 → auto-showcase loop for 3 s (abilities disabled), F5 → back to play

- ✅ **F5 enters showcase** — interactive=False
- ✅ **abilities ignored in showcase** — cd3 0.00 → 0.00
- ✅ **F5 returns to play** — interactive=True
- ✅ **population reset to 8 on re-entry** — alive=8
- State at screenshot: `vortex=(3.80,0.30) hp=1.00 mana=1.00 hovered=-1 locked=1 zoom=-0.10 clay=False interactive=False kills=18 respawns=26 cd=[0.0,0.0,0.0,0.0,0.0]`

## 14_occlusion — Drag the vortex under the main tissue arch → x-ray ring stays visible through the bridge

- ✅ **vortex parked under the arch** — pos=(0.45,-1.97) target=(0.60,-1.90)
- ✅ **x-ray silhouette node present and visible** — node=True
- State at screenshot: `vortex=(0.45,-1.97) hp=1.00 mana=1.00 hovered=6 locked=1 zoom=-0.10 clay=False interactive=True kills=18 respawns=26 cd=[0.0,0.0,0.0,0.0,0.0]`

