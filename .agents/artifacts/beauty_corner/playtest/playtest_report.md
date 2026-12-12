# Beauty Corner — Automated Input Playtest Report

- **Generated:** 2026-12-11 21:46:29
- **Engine:** Godot 4.7.2-stable (official) · renderer `vulkan` · GPU `Intel(R) Iris(R) Xe Graphics`
- **Window / viewport:** (1280, 720) / (1920, 1080)
- **Result:** ✅ PASS — 51 passed, 0 failed across 14 scenarios
- **Frame time (all scenarios):** avg 39.54 ms (25 fps) · p95 42.96 ms · max 150.00 ms · 1495 frames

| # | Scenario | Checks | Avg ms | p95 ms | Max ms | Screenshot(s) |
|---|---|---|---|---|---|---|
| 01_boot | Boot into interactive play, idle 2 s | ✅ 5/5 | 40.42 | 40.55 | 40.61 | 01_boot.png |
| 02_wasd_move | Steer vortex with keyboard: D 0.9 s, then W 0.6 s, then Left-arrow 0.5 s | ✅ 4/4 | 41.23 | 41.46 | 142.63 | 02_wasd_move.png |
| 03_lmb_drag | Hold LMB on empty cavern to drag the vortex toward the cursor (1.4 s) | ✅ 2/2 | 43.63 | 138.45 | 145.30 | 03_lmb_drag.png |
| 04_hover | Hover the cursor over a microbe → hover highlight, Target Health frame | ✅ 2/2 | 36.11 | 37.43 | 37.43 | 04_hover.png |
| 05_click_attack | LMB on a microbe → lock target + Gravity Lance (slot 1) | ✅ 4/4 | 47.92 | 150.00 | 150.00 | 05_click_attack.png |
| 06_cast_all | Cast all five abilities via 1, 2, E, R, T within ~0.5 s | ✅ 3/3 | 41.71 | 140.49 | 144.11 | 06_cast_all.png |
| 07_mana_gate | Spam Gravity Lance (Q) for 6 s to verify mana gating + cooldown pacing | ✅ 2/2 | 37.28 | 37.50 | 38.05 | 07_mana_gate.png |
| 08_hotbar_rmb | Click hotbar slot 03 with the mouse, then RMB on a microbe (Tidal Shear) | ✅ 5/5 | 38.50 | 37.72 | 135.07 | 08_hotbar_rmb.png |
| 09_sustained_combat | 12 s brawl: circle-strafe with WASD while casting on cooldown; expect kills and respawns | ✅ 4/4 | 38.47 | 40.00 | 142.59 | 09_sustained_combat.png |
| 10_zoom | Mouse wheel: zoom in ×6 (clamp at -4.0), then out ×12 (clamp at +1.6) | ✅ 4/4 | 39.71 | 43.12 | 140.87 | 10a_zoom_in.png, 10b_zoom_out.png |
| 11_bounds | Hold A+S for 3 s, then D+W for 4.5 s → vortex clamps to arena bounds | ✅ 2/2 | 39.77 | 44.44 | 140.93 | 11a_bounds_min.png, 11b_bounds_max.png |
| 12_toggles | F1 clay, F2/F3/F4 depth layers, H HUD, Tab hint — each toggled on then off | ✅ 8/8 | 45.58 | 138.40 | 146.48 | 12a_clay.png, 12b_no_foreground.png, 12c_no_cavern.png, 12d_hud_hidden.png |
| 13_showcase | F5 → auto-showcase loop for 3 s (abilities disabled), F5 → back to play | ✅ 4/4 | 43.26 | 49.95 | 139.23 | 13_showcase.png |
| 14_occlusion | Drag the vortex under the main tissue arch → x-ray ring stays visible through the bridge | ✅ 2/2 | 41.56 | 42.52 | 42.92 | 14_occlusion.png |

## 01_boot — Boot into interactive play, idle 2 s

- ✅ **interactive mode on boot** — IsInteractivePlay=True
- ✅ **OS cursor visible** — MouseMode=Visible
- ✅ **8 microbes alive** — alive=8
- ✅ **HUD visible** — hud=True
- ✅ **controls hint shown** — hint=True
- State at screenshot: `vortex=(3.80,0.30) hp=0.94 mana=1.00 hovered=-1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 02_wasd_move — Steer vortex with keyboard: D 0.9 s, then W 0.6 s, then Left-arrow 0.5 s

- ✅ **D moves vortex +X** — x 3.80 → 7.20
- ✅ **W moves vortex +Y** — y 0.30 → 3.13
- ✅ **Left arrow moves vortex -X** — x 7.20 → 4.61
- ✅ **vortex settles after release (velocity damping)** — drift after release 0.352
- State at screenshot: `vortex=(4.26,3.20) hp=1.00 mana=1.00 hovered=-1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 03_lmb_drag — Hold LMB on empty cavern to drag the vortex toward the cursor (1.4 s)

- ✅ **vortex moved toward cursor** — screen dist 835 px → 35 px (target 576,432)
- ✅ **no ability fired by empty-space click** — cd0=0.00
- State at screenshot: `vortex=(-4.37,0.93) hp=1.00 mana=1.00 hovered=-1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 04_hover — Hover the cursor over a microbe → hover highlight, Target Health frame

- ✅ **found on-screen microbe** — idx=1 at (1021,607)
- ✅ **hover picks the microbe under cursor** — hovered=1 expected=1
- State at screenshot: `vortex=(-4.57,0.88) hp=1.00 mana=1.00 hovered=1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 05_click_attack — LMB on a microbe → lock target + Gravity Lance (slot 1)

- ✅ **target locked** — locked=1 expected=1
- ✅ **slot 1 on cooldown** — cd0=0.40
- ✅ **target took damage** — hp 1.00 → 0.82
- ✅ **mana spent** — mana 1.000 → 0.946
- State at screenshot: `vortex=(-4.58,0.88) hp=1.00 mana=0.97 hovered=1 locked=1 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.2,0.0,0.0,0.0,0.0]`

## 06_cast_all — Cast all five abilities via 1, 2, E, R, T within ~0.5 s

- ✅ **all 5 abilities fired** — slots on cooldown=5/5 (mana before 0.99, total cost 0.82)
- ✅ **Bio-Siphon (R) heals player** — hp 1.00 → 1.00
- ✅ **re-tapping T during cooldown is ignored** — slot 5 cooldown not reset by re-press
- State at screenshot: `vortex=(-4.58,0.88) hp=1.00 mana=0.58 hovered=-1 locked=0 zoom=0.00 clay=False interactive=True kills=2 respawns=8 cd=[0.0,2.1,4.4,5.5,7.2]`

## 07_mana_gate — Spam Gravity Lance (Q) for 6 s to verify mana gating + cooldown pacing

- ✅ **cooldown limits cast rate** — casts=12 in 6 s (cd 0.45 s)
- ✅ **mana never negative** — min mana=0.935
- State at screenshot: `vortex=(-4.58,0.88) hp=1.00 mana=0.96 hovered=-1 locked=0 zoom=0.00 clay=False interactive=True kills=4 respawns=12 cd=[0.2,0.0,0.0,0.0,0.0]`

## 08_hotbar_rmb — Click hotbar slot 03 with the mouse, then RMB on a microbe (Tidal Shear)

- ✅ **hotbar slot 03 hit-testable** — center=(263,1023)
- ✅ **hotbar click casts Implosion Pulse** — cd2=4.93
- ✅ **hotbar click does not start drag-move** — cd0=0.00
- ✅ **RMB casts Tidal Shear** — cd1=2.73
- ✅ **RMB locks hovered microbe** — locked=1 expected=1
- State at screenshot: `vortex=(-4.58,0.88) hp=1.00 mana=1.00 hovered=1 locked=1 zoom=0.00 clay=False interactive=True kills=6 respawns=12 cd=[0.0,2.5,3.3,0.0,0.0]`

## 09_sustained_combat — 12 s brawl: circle-strafe with WASD while casting on cooldown; expect kills and respawns

- ✅ **microbes consumed** — kills=11
- ✅ **consumed microbes respawn (2.2 s timer)** — respawns=11
- ✅ **population recovers to 8** — alive=8
- ✅ **player HP stays in [0,1]** — hp=1.00
- State at screenshot: `vortex=(-5.00,1.11) hp=1.00 mana=0.98 hovered=1 locked=3 zoom=0.00 clay=False interactive=True kills=12 respawns=18 cd=[0.1,2.4,2.4,0.1,1.6]`

## 10_zoom — Mouse wheel: zoom in ×6 (clamp at -4.0), then out ×12 (clamp at +1.6)

- ✅ **zoom-in clamps at ZoomMin** — zoom=-4.00
- ✅ **camera dolly moved in** — camZ 16.50 → 12.52
- ✅ **zoom-out clamps at ZoomMax** — zoom=1.60
- ✅ **zoom returns near default** — zoom=-0.10
- State at screenshot: `vortex=(-5.00,1.41) hp=1.00 mana=1.00 hovered=-1 locked=0 zoom=1.60 clay=False interactive=True kills=17 respawns=25 cd=[0.0,0.0,0.0,0.0,0.0]`

## 11_bounds — Hold A+S for 3 s, then D+W for 4.5 s → vortex clamps to arena bounds

- ✅ **clamped at min X/Y** — pos=(-5.60,-2.50) bounds X[-5.6,7.2] Y[-2.5,3.2]
- ✅ **clamped at max X/Y** — pos=(7.20,3.20)
- State at screenshot: `vortex=(7.20,3.20) hp=1.00 mana=1.00 hovered=6 locked=0 zoom=-0.10 clay=False interactive=True kills=17 respawns=25 cd=[0.0,0.0,0.0,0.0,0.0]`

## 12_toggles — F1 clay, F2/F3/F4 depth layers, H HUD, Tab hint — each toggled on then off

- ✅ **F1 enables clay render** — clay=True
- ✅ **C disables clay render** — clay=False
- ✅ **F2 hides foreground frame** — fg=False
- ✅ **F3 hides cavern arena** — arena=False
- ✅ **F4 hides background abyss** — abyss=False
- ✅ **H hides HUD** — hud=False
- ✅ **Tab hides controls hint** — hint=False
- ✅ **all layers restored** — fg/arena/abyss/hud/hint all visible
- State at screenshot: `vortex=(2.59,-0.93) hp=1.00 mana=1.00 hovered=-1 locked=0 zoom=-0.10 clay=False interactive=True kills=17 respawns=25 cd=[0.0,0.0,0.0,0.0,0.0]`

## 13_showcase — F5 → auto-showcase loop for 3 s (abilities disabled), F5 → back to play

- ✅ **F5 enters showcase** — interactive=False
- ✅ **abilities ignored in showcase** — cd3 0.00 → 0.00
- ✅ **F5 returns to play** — interactive=True
- ✅ **population reset to 8 on re-entry** — alive=8
- State at screenshot: `vortex=(3.80,0.30) hp=1.00 mana=1.00 hovered=-1 locked=0 zoom=-0.10 clay=False interactive=False kills=17 respawns=25 cd=[0.0,0.0,0.0,0.0,0.0]`

## 14_occlusion — Drag the vortex under the main tissue arch → x-ray ring stays visible through the bridge

- ✅ **vortex parked under the arch** — pos=(0.45,-1.97) target=(0.60,-1.90)
- ✅ **x-ray silhouette node present and visible** — node=True
- State at screenshot: `vortex=(0.45,-1.97) hp=1.00 mana=1.00 hovered=6 locked=0 zoom=-0.10 clay=False interactive=True kills=17 respawns=25 cd=[0.0,0.0,0.0,0.0,0.0]`

