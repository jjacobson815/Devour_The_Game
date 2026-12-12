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
| `--playtest` (13 scenarios, 48 assertions) | ✅ **48/48 pass**, exit 0 on both runs after the harness fix. After the F-01…F-04 fixes: 14 scenarios, 51/51. After F-06/F-07: 14 scenarios, 58/58. After F-05: 15 scenarios, 76/76. After F-08–F-10: **15 scenarios, 80/80 pass** |
| Frame time (playtest, all scenarios) | avg **38.8 ms (≈26 fps)**, p95 40.5 ms, max 148 ms (screenshot readback frames) |

The first playtest run had one failure in my own harness: diagonal movement is normalised, so 3.5 s of D+W didn't cover the
14-unit X span. I lengthened the hold to 4.5 s. It was not a game bug.

All core interactions work as designed: keyboard and drag steering, hover and lock targeting, the five abilities with correct
cooldown and mana gating, hotbar click-to-cast, kill → refund → 2.2 s respawn, zoom clamps, arena bounds, every debug toggle,
and switching between showcase and play. The findings below cover **presentation, UX and tooling**, not broken mechanics. All ten findings (F-01 … F-10) have since been fixed on this branch. See the Follow-up fixes section.

## Findings

| ID | Severity | Area | Finding | Evidence | Suggested fix |
|---|---|---|---|---|---|
| F-01 | ~~Medium~~ **Fixed** | Capture tooling | `--capture-pass1`'s "macro lit" frame showed the Pass 2 iridescent look-dev materials instead of the Pass 1 macro look. `_Ready` applied look-dev unconditionally, and `ApplyClayMode(false)` always re-applied it through `BeautyLookDev.SetClayOverride` (mean abs diff 74.8/255 vs. baseline). **Fix:** `ApplyClayMode(bool clay, bool useLookDev = true)`. Pass 1 passes `useLookDev: false`, so the cavern and background walls fall back to their own macro-lit materials. Interactive F1/C toggling is unchanged. Diff vs. baseline is now **9.1** (noise level), and all gates still pass. | [pass1_macro_lit.png](../.agents/artifacts/beauty_corner/pass1_macro_lit.png) vs. [baseline](../.agents/artifacts/beauty_corner/baseline_2026-12-02/pass1_macro_lit.png) | Done |
| F-02 | ~~Medium~~ **Fixed** | Camera | Max zoom-out (+4.5) showed the edges of the world: the end of the cavern shell, flat background slabs and the full orange foreground blob. **Fix:** `ZoomMax` = +1.6 (two wheel steps out). The 10b screenshot shows no shell edges. | [10b_zoom_out.png](../.agents/artifacts/beauty_corner/playtest/10b_zoom_out.png) | Done |
| F-03 | ~~Medium~~ **Fixed** | Readability | The vortex (z = −1.2) disappeared behind the main bridge arch (z ≈ 1.4–1.8). **Fix:** new `vortex_xray.gdshader` on an `OcclusionXray` billboard. It renders with depth testing off and compares its view depth against the depth buffer, so a dashed cyan ring appears **only** on the covered arc. No CPU cost, no allocations. The scripted hero captures are unchanged (baseline diffs 5.1–6.6). New playtest scenario 14 covers it. | [14_occlusion.png](../.agents/artifacts/beauty_corner/playtest/14_occlusion.png) | Done |
| F-04 | ~~Low~~ **Fixed** | Bounds | At the old minimum bound (−6.8, −3.1), the vortex sat under the dark foreground tendril next to the HP globe. **Fix:** `VortexMinX` = −5.6, `VortexMinY` = −2.5. The max bound (7.2, 3.2) was already readable and is unchanged. | [11a_bounds_min.png](../.agents/artifacts/beauty_corner/playtest/11a_bounds_min.png) | Done |
| F-05 | ~~Low (design)~~ **Fixed** | Gameplay | Nothing damaged the player, so there was no fail state and Bio-Siphon's heal did nothing. **Fix:** microbes within 4.2 u lash the vortex on staggered per-microbe timers (mites 0.07, swimmers 0.05 HP), with crimson tethers, a red edge vignette and red damage numbers. At HP 0 the singularity collapses: it shrinks, input locks, and an overlay counts down 3 s; it then re-forms at the focal well with full HP/mana, reset microbes and a 2 s shield. Dev keys: F6 god mode, F7 25 % self-hit. Tuning note: at 0.045/0.03, passive kills and regen fully cancelled idle damage; 0.07/0.05 makes idling lethal in about 30 s while active play stays around 0.6 HP. | [15a](../.agents/artifacts/beauty_corner/playtest/15a_taking_damage.png) · [15b](../.agents/artifacts/beauty_corner/playtest/15b_collapsed.png) · [15c](../.agents/artifacts/beauty_corner/playtest/15c_reformed.png) | Done |
| F-06 | ~~Low~~ **Fixed** | Combat feedback | Floating combat numbers were a fixed decorative table (`-540`, `-1,200`, `CRITICAL!`, …), unrelated to real damage. **Fix:** in interactive play each popup shows the HP actually removed (overkill excluded) × `DisplayMaxHp` (3000), rounded to 10. Gravity Lance 0.18 → `-540`, Tidal Shear `-840`, Implosion `-1,050` (primary target gets crit styling `!`), Bio-Siphon `-660`, Solar Annihilation `-1,440!`, ambient `-270`, kills `-N CONSUMED`. Strings come from three pre-built 301-entry tables, so a hit allocates nothing. There is no crit damage multiplier: crit styling marks the heavy hits. The showcase timeline keeps its original text so the scripted captures are unchanged. | [06_cast_all.png](../.agents/artifacts/beauty_corner/playtest/06_cast_all.png) | Done |
| F-07 | ~~Low~~ **Fixed** | Combat feedback | During bursts, combat text stacked and covered HP bars. **Fix:** labels are reused free-or-oldest, never from a fixed slot. Each hit gets a small horizontal stagger. Every frame, labels are placed oldest first: a younger label moves up past older labels and drawn HP bars, or downward if it would hit the top margin. The playtest now checks every frame. | [09_sustained_combat.png](../.agents/artifacts/beauty_corner/playtest/09_sustained_combat.png) | Done |
| F-08 | ~~Info~~ **Fixed** | Config | `project.godot` used `forward_plus` while `config/features` listed `"Mobile"`. **Decision after benchmarking both** (`--bench`, Iris Xe): Mobile used about 15–30 % less GPU time (32.5 vs 40.1 ms at High, 11.8 vs 16.8 ms at Fast), but the hero shot visibly lost glow on the vortex core, tethers and hit flares, and pores aliased more. Forward+ is kept for desktop. The feature tag now says `"Forward Plus"`, and `rendering_method.mobile="mobile"` covers real mobile exports. | `.agents/artifacts/beauty_corner/bench/bench_report_{forward_plus,mobile}.md` | Done |
| F-09 | ~~Info~~ **Fixed** | Performance | About 26 fps on the iGPU and a 5.2 s synchronous `_Ready`. **Measured** with the new `--bench`: pixel-bound, dominated by `iridescent_tissue` evaluating its pore field 4× per pixel. Cavern SDF build took 5.0 s. **Fix:** (1) a quality switch. High keeps the original finite-difference normals (the signed-off look). Fast uses the exact analytic gradient from the same Voronoi pass: 40 → 17 ms GPU, a smoother and glossier pore surface with the same pattern. (2) Auto picks Fast when measured GPU time exceeds 22 ms; F8 / `--quality=` override; captures force High. (3) `Parallel.For` SDF sampling and colour baking: startup 5.2 → 0.9 s with an identical mesh. | bench reports; playtest avg 39.5 → 19.2 ms | Done |
| F-10 | ~~Info~~ **Fixed** | Capture tooling | `--capture-interactive` logged `hovered=-1` because it sampled hover after the cast had pulled the microbe away. **Fix:** it logs `hoveredAtCast=1 hoveredAfterPull=-1`. | log line | Done |

## Follow-up fixes (same day)

| Finding | Commit summary | Verification |
|---|---|---|
| F-01 | `ApplyClayMode(clay, useLookDev)`; Pass 1 bypasses look-dev | `pass1_macro_lit` baseline diff 74.8 → 9.1 |
| F-02 | `ZoomMax` 4.5 → 1.6 | scenario 10 asserts the clamp; 10b screenshot shows no world edges |
| F-03 | `vortex_xray.gdshader` depth-compared occlusion ring | scenario 14 + screenshot; hero captures unchanged |
| F-04 | `VortexMinX` −6.8 → −5.6, `VortexMinY` −3.1 → −2.5 | scenario 11 asserts the clamp against the public consts |
| F-06 | Real damage numbers: HP removed (capped at remaining HP) × `DisplayMaxHp` 3000, from pre-built string tables; crit styling for heavy hits, `-N CONSUMED` on kills | scenario 05 asserts the exact popup text (`-540` for 0.18) |
| F-05 | Microbe retaliation lashes (range 4.2 u, mites 0.07 / swimmers 0.05), collapse at HP 0 with 3 s re-form and 2 s shield, HUD vignette/overlay/tags, F6 god mode and F7 dev hit | scenario 15 (18 checks); active play survives scenarios 01–14 at about 0.6 HP; idling in a crowd loses about 0.2 HP per 7 s |
| F-08 | Kept Forward+ for desktop after benchmarking Mobile (faster, but visibly weaker glow); fixed the `config/features` tag to `"Forward Plus"`; added `rendering_method.mobile="mobile"` for mobile exports | bench reports for both renderers |
| F-09 | `--bench` profiler; tissue shader quality switch (High = original 4-tap finite differences, Fast = exact analytic gradient, 2.4× cheaper); Auto picks by measured GPU time (budget 22 ms), F8 / `--quality=` override; parallel SDF meshing | GPU 40 → 17 ms in Fast; High captures unchanged (diff 4.6–5.5 vs previous commit); startup 5.2 → 0.9 s with identical mesh (clay diff 1.2) |
| F-10 | `--capture-interactive` logs `hoveredAtCast` and `hoveredAfterPull` | log now reads `hoveredAtCast=1 hoveredAfterPull=-1` |
| F-07 | Oldest/free label reuse, small horizontal stagger, greedy oldest-first placement against other labels and HP bars | per-frame monitor in scenarios 06 and 09: up to 6 numbers on screen, **0** overlapping frames, **0** frames covering an HP bar |

After these fixes the full `run-playtests.ps1` passes: 0 warnings, 4 capture modes OK, **80/80** playtest assertions across 15 scenarios. The playtest average frame time dropped from 39.5 ms to **19.2 ms** (Auto picked Fast on the iGPU).
Average frame time is 39.5 ms, the same as before within run-to-run noise.

## Scenario results (original run, before fixes)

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
| ![](../.agents/artifacts/beauty_corner/playtest/10a_zoom_in.png) **10a** Zoom in (−4.0) | ![](../.agents/artifacts/beauty_corner/playtest/10b_zoom_out.png) **10b** Zoom out (now +1.6, F-02 fixed): no world edges |
| ![](../.agents/artifacts/beauty_corner/playtest/11a_bounds_min.png) **11a** Min bound (now −5.6, −2.5, F-04 fixed): clear of tendril, x-ray ring through the spur | ![](../.agents/artifacts/beauty_corner/playtest/11b_bounds_max.png) **11b** Max bound |
| ![](../.agents/artifacts/beauty_corner/playtest/12a_clay.png) **12a** F1 clay render | ![](../.agents/artifacts/beauty_corner/playtest/12c_no_cavern.png) **12c** F3 cavern hidden: abyss + vortex only |
| ![](../.agents/artifacts/beauty_corner/playtest/12d_hud_hidden.png) **12d** H: HUD hidden | ![](../.agents/artifacts/beauty_corner/playtest/13_showcase.png) **13** F5 auto-showcase |
| ![](../.agents/artifacts/beauty_corner/playtest/14_occlusion.png) **14** Vortex under the main arch: x-ray ring only on the covered arc (F-03 fixed) | ![](../.agents/artifacts/beauty_corner/playtest/15a_taking_damage.png) **15a** Microbes lashing the vortex: red `-210` popups, edge vignette (F-05) |
| ![](../.agents/artifacts/beauty_corner/playtest/15b_collapsed.png) **15b** HP 0: SINGULARITY COLLAPSED, re-form countdown | ![](../.agents/artifacts/beauty_corner/playtest/15c_reformed.png) **15c** Re-formed at the focal well, full HP, SHIELDED tag |

### Scripted captures (`.agents/artifacts/beauty_corner/`)

| | |
|---|---|
| ![](../.agents/artifacts/beauty_corner/pass1_clay.png) **Pass 1** clay | ![](../.agents/artifacts/beauty_corner/pass2_lookdev_vfx.png) **Pass 2** look-dev + singularity VFX |
| ![](../.agents/artifacts/beauty_corner/pass3_hero.png) **Pass 3** hero beat (t = 3.65 s) | ![](../.agents/artifacts/beauty_corner/interactive_user_test.png) **Interactive** capture |
