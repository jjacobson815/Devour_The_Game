# Beauty Corner — Automated Input Playtest Report

- **Generated:** 2026-12-11 21:30:20
- **Engine:** Godot 4.7.2-stable (official) · renderer `vulkan` · GPU `Intel(R) Iris(R) Xe Graphics`
- **Window / viewport:** (1280, 720) / (1920, 1080)
- **Result:** ✅ PASS — 48 passed, 0 failed across 13 scenarios
- **Frame time (all scenarios):** avg 38.79 ms (26 fps) · p95 40.48 ms · max 147.61 ms · 1467 frames

| # | Scenario | Checks | Avg ms | p95 ms | Max ms | Screenshot(s) |
|---|---|---|---|---|---|---|
| 01_boot | Boot into interactive play, idle 2 s | ✅ 5/5 | 40.39 | 40.64 | 41.95 | 01_boot.png |
| 02_wasd_move | Steer vortex with keyboard: D 0.9 s, then W 0.6 s, then Left-arrow 0.5 s | ✅ 4/4 | 40.74 | 40.82 | 129.80 | 02_wasd_move.png |
| 03_lmb_drag | Hold LMB on empty cavern to drag the vortex toward the cursor (1.4 s) | ✅ 2/2 | 43.34 | 140.72 | 145.20 | 03_lmb_drag.png |
| 04_hover | Hover the cursor over a microbe → hover highlight, Target Health frame | ✅ 2/2 | 35.90 | 37.87 | 37.87 | 04_hover.png |
| 05_click_attack | LMB on a microbe → lock target + Gravity Lance (slot 1) | ✅ 4/4 | 50.14 | 141.05 | 141.05 | 05_click_attack.png |
| 06_cast_all | Cast all five abilities via 1, 2, E, R, T within ~0.5 s | ✅ 3/3 | 44.12 | 132.02 | 146.70 | 06_cast_all.png |
| 07_mana_gate | Spam Gravity Lance (Q) for 6 s to verify mana gating + cooldown pacing | ✅ 2/2 | 37.22 | 37.50 | 37.61 | 07_mana_gate.png |
| 08_hotbar_rmb | Click hotbar slot 03 with the mouse, then RMB on a microbe (Tidal Shear) | ✅ 5/5 | 38.44 | 37.52 | 135.10 | 08_hotbar_rmb.png |
| 09_sustained_combat | 12 s brawl: circle-strafe with WASD while casting on cooldown; expect kills and respawns | ✅ 4/4 | 38.11 | 39.40 | 147.61 | 09_sustained_combat.png |
| 10_zoom | Mouse wheel: zoom in ×5 (clamp at -4.0), then out ×12 (clamp at +4.5) | ✅ 3/3 | 37.92 | 37.79 | 142.70 | 10a_zoom_in.png, 10b_zoom_out.png |
| 11_bounds | Hold A+S for 3 s, then D+W for 4.5 s → vortex clamps to arena bounds | ✅ 2/2 | 38.32 | 40.00 | 135.96 | 11a_bounds_min.png, 11b_bounds_max.png |
| 12_toggles | F1 clay, F2/F3/F4 depth layers, H HUD, Tab hint — each toggled on then off | ✅ 8/8 | 42.82 | 137.13 | 140.94 | 12a_clay.png, 12b_no_foreground.png, 12c_no_cavern.png, 12d_hud_hidden.png |
| 13_showcase | F5 → auto-showcase loop for 3 s (abilities disabled), F5 → back to play | ✅ 4/4 | 40.82 | 41.67 | 134.72 | 13_showcase.png |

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
- ✅ **Left arrow moves vortex -X** — x 7.20 → 4.56
- ✅ **vortex settles after release (velocity damping)** — drift after release 0.349
- State at screenshot: `vortex=(4.21,3.20) hp=1.00 mana=1.00 hovered=-1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 03_lmb_drag — Hold LMB on empty cavern to drag the vortex toward the cursor (1.4 s)

- ✅ **vortex moved toward cursor** — screen dist 831 px → 32 px (target 576,432)
- ✅ **no ability fired by empty-space click** — cd0=0.00
- State at screenshot: `vortex=(-4.42,0.92) hp=1.00 mana=1.00 hovered=-1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 04_hover — Hover the cursor over a microbe → hover highlight, Target Health frame

- ✅ **found on-screen microbe** — idx=1 at (1022,607)
- ✅ **hover picks the microbe under cursor** — hovered=1 expected=1
- State at screenshot: `vortex=(-4.60,0.88) hp=1.00 mana=1.00 hovered=1 locked=2 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.0,0.0,0.0,0.0,0.0]`

## 05_click_attack — LMB on a microbe → lock target + Gravity Lance (slot 1)

- ✅ **target locked** — locked=1 expected=1
- ✅ **slot 1 on cooldown** — cd0=0.40
- ✅ **target took damage** — hp 1.00 → 0.82
- ✅ **mana spent** — mana 1.000 → 0.945
- State at screenshot: `vortex=(-4.60,0.87) hp=1.00 mana=0.97 hovered=1 locked=1 zoom=0.00 clay=False interactive=True kills=0 respawns=8 cd=[0.2,0.0,0.0,0.0,0.0]`

## 06_cast_all — Cast all five abilities via 1, 2, E, R, T within ~0.5 s

- ✅ **all 5 abilities fired** — slots on cooldown=5/5 (mana before 0.99, total cost 0.82)
- ✅ **Bio-Siphon (R) heals player** — hp 1.00 → 1.00
- ✅ **re-tapping T during cooldown is ignored** — slot 5 cooldown not reset by re-press
- State at screenshot: `vortex=(-4.60,0.87) hp=1.00 mana=0.59 hovered=-1 locked=0 zoom=0.00 clay=False interactive=True kills=2 respawns=8 cd=[0.0,2.1,4.4,5.6,7.2]`

## 07_mana_gate — Spam Gravity Lance (Q) for 6 s to verify mana gating + cooldown pacing

- ✅ **cooldown limits cast rate** — casts=12 in 6 s (cd 0.45 s)
- ✅ **mana never negative** — min mana=0.934
- State at screenshot: `vortex=(-4.60,0.87) hp=1.00 mana=0.96 hovered=-1 locked=0 zoom=0.00 clay=False interactive=True kills=4 respawns=12 cd=[0.2,0.0,0.0,0.0,0.0]`

## 08_hotbar_rmb — Click hotbar slot 03 with the mouse, then RMB on a microbe (Tidal Shear)

- ✅ **hotbar slot 03 hit-testable** — center=(263,1023)
- ✅ **hotbar click casts Implosion Pulse** — cd2=4.93
- ✅ **hotbar click does not start drag-move** — cd0=0.00
- ✅ **RMB casts Tidal Shear** — cd1=2.73
- ✅ **RMB locks hovered microbe** — locked=1 expected=1
- State at screenshot: `vortex=(-4.60,0.87) hp=1.00 mana=1.00 hovered=1 locked=1 zoom=0.00 clay=False interactive=True kills=6 respawns=12 cd=[0.0,2.5,3.3,0.0,0.0]`

## 09_sustained_combat — 12 s brawl: circle-strafe with WASD while casting on cooldown; expect kills and respawns

- ✅ **microbes consumed** — kills=10
- ✅ **consumed microbes respawn (2.2 s timer)** — respawns=10
- ✅ **population recovers to 8** — alive=8
- ✅ **player HP stays in [0,1]** — hp=1.00
- State at screenshot: `vortex=(-5.21,0.43) hp=1.00 mana=0.78 hovered=-1 locked=1 zoom=0.00 clay=False interactive=True kills=11 respawns=18 cd=[0.1,2.3,2.4,0.1,1.6]`

## 10_zoom — Mouse wheel: zoom in ×5 (clamp at -4.0), then out ×12 (clamp at +4.5)

- ✅ **zoom-in clamps at -4.0** — zoom=-4.00
- ✅ **camera dolly moved in** — camZ 16.50 → 12.52
- ✅ **zoom-out clamps at +4.5** — zoom=4.50
- State at screenshot: `vortex=(-5.95,0.74) hp=1.00 mana=1.00 hovered=-1 locked=1 zoom=4.50 clay=False interactive=True kills=16 respawns=24 cd=[0.0,0.0,0.0,0.0,0.0]`

## 11_bounds — Hold A+S for 3 s, then D+W for 4.5 s → vortex clamps to arena bounds

- ✅ **clamped at min X/Y** — pos=(-6.80,-3.10) bounds X[-6.8,7.2] Y[-3.1,3.2]
- ✅ **clamped at max X/Y** — pos=(7.20,3.20)
- State at screenshot: `vortex=(7.20,3.20) hp=1.00 mana=1.00 hovered=6 locked=1 zoom=0.25 clay=False interactive=True kills=16 respawns=24 cd=[0.0,0.0,0.0,0.0,0.0]`

## 12_toggles — F1 clay, F2/F3/F4 depth layers, H HUD, Tab hint — each toggled on then off

- ✅ **F1 enables clay render** — clay=True
- ✅ **C disables clay render** — clay=False
- ✅ **F2 hides foreground frame** — fg=False
- ✅ **F3 hides cavern arena** — arena=False
- ✅ **F4 hides background abyss** — abyss=False
- ✅ **H hides HUD** — hud=False
- ✅ **Tab hides controls hint** — hint=False
- ✅ **all layers restored** — fg/arena/abyss/hud/hint all visible
- State at screenshot: `vortex=(2.62,-0.91) hp=1.00 mana=1.00 hovered=-1 locked=1 zoom=0.25 clay=False interactive=True kills=16 respawns=24 cd=[0.0,0.0,0.0,0.0,0.0]`

## 13_showcase — F5 → auto-showcase loop for 3 s (abilities disabled), F5 → back to play

- ✅ **F5 enters showcase** — interactive=False
- ✅ **abilities ignored in showcase** — cd3 0.00 → 0.00
- ✅ **F5 returns to play** — interactive=True
- ✅ **population reset to 8 on re-entry** — alive=8
- State at screenshot: `vortex=(3.80,0.30) hp=1.00 mana=1.00 hovered=-1 locked=1 zoom=0.25 clay=False interactive=False kills=16 respawns=24 cd=[0.0,0.0,0.0,0.0,0.0]`

