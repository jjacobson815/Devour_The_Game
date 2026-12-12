# Beauty Corner — Playtest Report (2026-12-11)

**Branch:** `claude/beaty-corner-worktree-playtests-d4f20c` (isolated Beauty Corner build)
**Machine:** Windows 11, Intel Iris Xe (Vulkan, Forward+), Godot 4.7.2-stable .NET, .NET SDK 8.0.4xx
**Runner:** `tools/run-playtests.ps1`. Raw machine report: [`playtest_report.md`](../.agents/artifacts/beauty_corner/playtest/playtest_report.md) / [`.json`](../.agents/artifacts/beauty_corner/playtest/playtest_report.json)

## Summary

| Gate | Result |
|---|---|
| `dotnet build Game/BeautyCorner.sln` | ✅ 0 warnings, 0 errors (standalone, no `Accretion.Core` reference) |
| Godot `--headless --import` | ✅ |
| `--capture-pass1` / `pass2` / `pass3` / `interactive` | ✅ all exit 0, 11 PNGs (1280×720) |
| `--playtest` (13 scenarios, 48 assertions) | ✅ **48/48 pass**, exit 0 on both runs after the harness fix |
| Frame time (playtest, all scenarios) | avg **38.8 ms (≈26 fps)**, p95 40.5 ms, max 148 ms (screenshot readback frames) |

The first playtest run had one failure in my own harness: diagonal movement is normalised, so 3.5 s of D+W didn't cover the
14-unit X span. I lengthened the hold to 4.5 s. It was not a game bug.

All core interactions work as designed: keyboard and drag steering, hover and lock targeting, the five abilities with correct
cooldown and mana gating, hotbar click-to-cast, kill → refund → 2.2 s respawn, zoom clamps, arena bounds, every debug toggle,
and switching between showcase and play. The findings below cover **presentation, UX and tooling**, not broken mechanics. F-01 has since been fixed on this branch.

## Findings

| ID | Severity | Area | Finding | Evidence | Suggested fix |
|---|---|---|---|---|---|
| F-01 | ~~Medium~~ **Fixed** | Capture tooling | `--capture-pass1`'s "macro lit" frame showed the Pass 2 iridescent look-dev materials instead of the Pass 1 macro look. `_Ready` applied look-dev unconditionally, and `ApplyClayMode(false)` always re-applied it through `BeautyLookDev.SetClayOverride` (mean abs diff 74.8/255 vs. baseline). **Fix:** `ApplyClayMode(bool clay, bool useLookDev = true)`. Pass 1 passes `useLookDev: false`, so the cavern and background walls fall back to their own macro-lit materials. Interactive F1/C toggling is unchanged. Diff vs. baseline is now **9.1** (noise level), and all gates still pass. | [pass1_macro_lit.png](../.agents/artifacts/beauty_corner/pass1_macro_lit.png) vs. [baseline](../.agents/artifacts/beauty_corner/baseline_2026-12-02/pass1_macro_lit.png) | Done |
| F-02 | Medium | Camera | Max zoom-out (+4.5) shows the edges of the world: the rectangular end of the cavern shell, flat background slabs and the full orange foreground blob. The macro-lens illusion breaks. | [10b_zoom_out.png](../.agents/artifacts/beauty_corner/playtest/10b_zoom_out.png) | Clamp zoom-out to about +1.5, or extend the background enclosure and foreground frame |
| F-03 | Medium | Readability | The vortex sits at z = −1.2, behind the main bridge arch (z ≈ 1.4–1.8). When steered under the arch it is mostly hidden, with only its flare showing through. Players lose track of their own avatar. | [06_cast_all.png](../.agents/artifacts/beauty_corner/playtest/06_cast_all.png), [04_hover.png](../.agents/artifacts/beauty_corner/playtest/04_hover.png) | Draw a silhouette or outline pass for the vortex when occluded, or fade the occluding tissue near it |
| F-04 | Low | Bounds | At the minimum bound (−6.8, −3.1), the vortex is under the dark foreground tendril and next to the HP globe, so it is barely visible. | [11a_bounds_min.png](../.agents/artifacts/beauty_corner/playtest/11a_bounds_min.png) | Raise the min X/Y clamp (for example X ≥ −5.8, Y ≥ −2.6) or make the bounds follow the visible frame |
| F-05 | Low (design) | Gameplay | Nothing damages the player, so HP stays at 1.00 for the whole session (HP regenerates and kills heal). Bio-Siphon's heal and the HP half of the globe have nothing to do. | Playtest state lines: `hp=1.00` throughout | Add a microbe retaliation or contact-damage source before balancing abilities |
| F-06 | Low | Combat feedback | Floating combat numbers are a fixed decorative table (`-540`, `-1,200`, `CRITICAL!`, …), unrelated to the real damage fractions (0.09–0.48). | `BeautyCombatFeedback.CombatStrings` | Format real damage into a pre-allocated `char` buffer to keep zero-alloc |
| F-07 | Low | Combat feedback | During burst casts, combat text stacks and overlaps overhead HP bars (for example "890540-1,200" run together). | [09_sustained_combat.png](../.agents/artifacts/beauty_corner/playtest/09_sustained_combat.png), [06_cast_all.png](../.agents/artifacts/beauty_corner/playtest/06_cast_all.png) | Per-slot vertical stagger or a collision nudge for active labels |
| F-08 | Info | Config | `project.godot` uses `renderer/rendering_method="forward_plus"` while `config/features` lists `"Mobile"`, and the original brief targeted the Mobile renderer. Performance numbers here are Forward+. | `Game/project.godot` | Decide on one renderer, then re-measure (Mobile is likely faster on iGPUs and the Steam Deck) |
| F-09 | Info | Performance | About 26 fps steady on Intel Iris Xe at a 1280×720 window. That is below 60 fps, but on an integrated GPU. Screenshot frames reach about 140 ms (expected readback). Cavern SDF generation runs synchronously in `_Ready`. | Report table below | Profile on the target GPU and Steam Deck. Consider caching the generated cavern `ArrayMesh` to a `.res` |
| F-10 | Info | Capture tooling | `--capture-interactive` logs `hovered=-1` even though it places the cursor on microbe 1. The cast yanks the microbe away from the cursor before the log line. Correct behaviour, misleading log. The new `--playtest` scenario 04 checks hover properly (`hovered=1 expected=1`). | log line | Log the hover state before casting |

## Scenario results (latest run)

| # | Scenario | Checks | Avg ms | p95 ms | Max ms |
|---|---|---|---|---|---|
| 01 | Boot + idle | ✅ 5/5 | 42.4 | 46.0 | 47.6 |
| 02 | Keyboard steering | ✅ 4/4 | 42.2 | 46.1 | 141.2 |
| 03 | LMB drag steering | ✅ 2/2 | 43.6 | 140.9 | 150.0 |
| 04 | Hover target | ✅ 2/2 | 41.2 | 52.2 | 52.2 |
| 05 | Click attack | ✅ 4/4 | 49.0 | 136.4 | 136.4 |
| 06 | Cast all 5 | ✅ 3/3 | 42.0 | 142.3 | 144.3 |
| 07 | Mana/cooldown gate | ✅ 2/2 | 41.2 | 48.9 | 51.7 |
| 08 | Hotbar click + RMB | ✅ 5/5 | 42.1 | 46.3 | 150.0 |
| 09 | 12 s sustained combat (10–11 kills, 10–12 respawns) | ✅ 4/4 | 38.3 | 40.0 | 137.1 |
| 10 | Zoom clamps | ✅ 3/3 | 38.2 | 38.2 | 138.4 |
| 11 | Arena bounds | ✅ 2/2 | 38.4 | 40.0 | 144.8 |
| 12 | Debug toggles | ✅ 8/8 | 43.9 | 137.5 | 144.5 |
| 13 | Showcase ⇄ play | ✅ 4/4 | 40.5 | 40.6 | 135.4 |

(Per-scenario timings are from the first passing run. The final `run-playtests.ps1` run that produced the screenshots below averaged 38.8 ms overall; its per-scenario numbers are in the machine report. Runs vary by about ±2 ms.)

## Screenshot gallery

### Input playtest (`.agents/artifacts/beauty_corner/playtest/`)

| | |
|---|---|
| ![](../.agents/artifacts/beauty_corner/playtest/01_boot.png) **01** Boot: HUD, minimap, controls hint, reticle | ![](../.agents/artifacts/beauty_corner/playtest/03_lmb_drag.png) **03** LMB drag: vortex converging on cursor |
| ![](../.agents/artifacts/beauty_corner/playtest/04_hover.png) **04** Hover: reticle on mite, Target Health frame | ![](../.agents/artifacts/beauty_corner/playtest/05_click_attack.png) **05** Click attack: Gravity Lance tether and hit flare |
| ![](../.agents/artifacts/beauty_corner/playtest/06_cast_all.png) **06** All five abilities: cooldown sweeps 2.1/4.4/5.6/7.2 | ![](../.agents/artifacts/beauty_corner/playtest/09_sustained_combat.png) **09** Sustained combat mid-brawl |
| ![](../.agents/artifacts/beauty_corner/playtest/10a_zoom_in.png) **10a** Zoom in (−4.0) | ![](../.agents/artifacts/beauty_corner/playtest/10b_zoom_out.png) **10b** Zoom out (+4.5): world edges visible (F-02) |
| ![](../.agents/artifacts/beauty_corner/playtest/11a_bounds_min.png) **11a** Min bound: vortex hidden by tendril (F-04) | ![](../.agents/artifacts/beauty_corner/playtest/11b_bounds_max.png) **11b** Max bound |
| ![](../.agents/artifacts/beauty_corner/playtest/12a_clay.png) **12a** F1 clay render | ![](../.agents/artifacts/beauty_corner/playtest/12c_no_cavern.png) **12c** F3 cavern hidden: abyss + vortex only |
| ![](../.agents/artifacts/beauty_corner/playtest/12d_hud_hidden.png) **12d** H: HUD hidden | ![](../.agents/artifacts/beauty_corner/playtest/13_showcase.png) **13** F5 auto-showcase |

### Scripted captures (`.agents/artifacts/beauty_corner/`)

| | |
|---|---|
| ![](../.agents/artifacts/beauty_corner/pass1_clay.png) **Pass 1** clay | ![](../.agents/artifacts/beauty_corner/pass2_lookdev_vfx.png) **Pass 2** look-dev + singularity VFX |
| ![](../.agents/artifacts/beauty_corner/pass3_hero.png) **Pass 3** hero beat (t = 3.65 s) | ![](../.agents/artifacts/beauty_corner/interactive_user_test.png) **Interactive** capture |
