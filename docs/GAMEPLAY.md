# Beauty Corner — Gameplay & Tuning

## Loop

You are a **singularity vortex** in a microscopic tissue cavern. Steer it near microbes, which ambient gravity pulls in and slowly
damages. Burst them down with five abilities. Consumed microbes refund HP and mana and respawn 2.2 s later. Microbes fight back:
any microbe within 4.2 u lashes the vortex on its own timer. Let HP reach zero and the singularity **collapses**, re-forming
3 s later (see Survival below).

## Inputs (`BeautyCornerController._UnhandledInput` + `StepInteractive`)

| Input | Interactive play | Showcase (F5) |
|---|---|---|
| `WASD` / arrows (polled with `Input.IsKeyPressed`) | Steer the vortex | Camera sway |
| `LMB` press on a microbe | Lock it and cast slot 1 | – |
| `LMB` press on a hotbar slot | Cast that slot | – |
| `LMB` hold on empty space | Drag-steer toward the cursor | – |
| `RMB` | Lock the hovered microbe and cast slot 2 | – |
| `1` / `Q` | Slot 1 | – |
| `2` | Slot 2 | – |
| `3` / `E` / `Space` | Slot 3 | `Space`: skip timeline +1.25 s |
| `4` / `R` | Slot 4 | – |
| `5` / `T` | Slot 5 | – |
| Wheel up / down | Zoom offset −0.85 / +0.85, clamped to [`ZoomMin` −4.0, `ZoomMax` +1.6] | same |
| `F1` / `C` | Clay render toggle | same |
| `F2` / `F3` / `F4` | Toggle ForegroundFrame / CavernArena / BackgroundAbyss | same |
| `F5` | Switch to showcase | Switch to play (resets microbes) |
| `H` / `Tab` | Toggle HUD / controls hint | same |
| `F6` (dev) | God mode toggle (no damage taken; HUD shows `GOD MODE (F6)`) | same |
| `F7` (dev) | Take a 25 % hit (respects god mode and shield) | – |
| `F8` | Render quality Auto → High → Fast (see ARCHITECTURE §6) | same |
| `Esc` | Quit | Quit |

## Abilities (`TryCastAbility`)

A cast requires `cooldown == 0` and `mana ≥ cost`. The primary target is the hovered microbe, then the locked one, then the nearest alive one.

| Slot | Name | Cooldown | Mana | Targets | HP damage (fraction) | Extra |
|---|---|---|---|---|---|---|
| 1 | Gravity Lance | 0.45 s | 0.06 | primary | 0.18 | cyan tether 0.55 s |
| 2 | Tidal Shear | 2.8 s | 0.14 | 2 nearest ≤ 16 u (primary first) | 0.28 each | gold + violet tethers |
| 3 | Implosion Pulse | 5.0 s | 0.22 | 4 nearest ≤ 16 u | 0.35 each | strongest yank (1.75) |
| 4 | Bio-Siphon | 6.0 s | 0.12 | 3 nearest ≤ 16 u | 0.22 each | **+0.16 player HP** |
| 5 | Solar Annihilation | 7.5 s | 0.28 | primary | 0.48 | second CRIT flare |

Total mana for a full rotation: 0.82. Mana regenerates at 0.11/s, so a full rotation every 7.5 s is sustainable.

**Ambient accretion:** the two nearest microbes within 5.5 u are tethered and pulled every frame. Every 0.75 s, the nearest
microbe within 2.35 u takes 0.09 damage.

**On kill:** player +0.08 HP and +0.16 mana. The microbe is hidden for 2.2 s, then respawns at full HP.

## Survival (finding F-05)

| Rule | Value (`BeautyCornerController` public consts) |
|---|---|
| Retaliation range | `RetaliationRadius` 4.2 u (3D distance from microbe anchor to vortex) |
| Lash damage | mites (0–3) `MiteLashDamage` 0.07 → `-210`; swimmers (4–7) `SwimmerLashDamage` 0.05 → `-150` |
| Lash interval | 2.1 s + 0.19 s × microbe index; first lash staggered 1.2 s + 0.23 s × index; 0.8 s wind-up when re-entering range |
| Player HP regen | +0.025/s (paused while collapsed) |
| Collapse | at HP 0: vortex shrinks, steering and abilities lock, ambient pull pauses, overlay "SINGULARITY COLLAPSED / Re-forming in N s" for `CollapseDuration` 3 s |
| Re-form | full HP and mana, cooldowns cleared, vortex back at (3.8, 0.3), microbes reset, `RespawnInvulnerability` 2 s shield (HUD `SHIELDED` tag) |

Feedback: crimson lash tethers from the attacker, a red screen-edge vignette, and a red damage number over the vortex.

Measured in the playtest: active play (scenarios 01–14) ends around 0.6–0.7 HP with no collapse. Idling next to a
4-microbe crowd loses about 0.16–0.24 HP per 7 s (passive kills and regen included), so collapse comes in roughly 30 s.

## Microbes (`BeautyMicrobeRig`, `TotalMicrobeCount = 8`)

| Index | Kind | Movement | Max pull offset |
|---|---|---|---|
| 0–3 | Spiky 8-legged mites | Crawl along the bridge splines (upper or lower spur) | 1.45 u |
| 4–7 | Translucent flagellated swimmers | Bob and swim in open water, attracted to the vortex | 2.85 u |

Pull offsets decay by `exp(-2.2·dt)`. On entering interactive mode, microbe 2 starts at 0.86 HP and the rest start at 1.0.
18 crystal shards orbit the vortex but cannot be targeted.

## HUD (`BeautyArpgHud`)

- **Bottom-left:** split crimson/cyan HP-mana globe, 5-slot hotbar (46 px slots) with cooldown sweeps and numbers, buff and XP tray.
- **Top-centre:** "Target Health" frame for the hovered target, or the locked one if nothing is hovered.
- **Top-left:** 2 passive slots.
- **Top-right:** 146 px minimap with cavern contours from `OrganicCavernBuilder.TopologyPolylines`, enemy pips by type, and a vortex marker.
- **Cursor:** glowing cyan/gold reticle that turns crimson/gold when it is over an enemy.
- **Bottom-right:** controls hint pill (`Tab`).

**Floating combat text (interactive play)** shows the HP actually removed (capped at what the target had left) × `DisplayMaxHp` 3000,
rounded to 10:

| Source | Shown |
|---|---|
| Ambient accretion tick | `-270` |
| Gravity Lance | `-540` |
| Bio-Siphon | `-660` per target |
| Tidal Shear | `-840` per target |
| Implosion Pulse | `-1,050` (primary target in gold crit style: `-1,050!`) |
| Solar Annihilation | `-1,440!` |
| Killing blow | `-N CONSUMED` (mint) |
| Damage taken by the vortex | red `-210` (mite) / `-150` (swimmer) above the vortex |

Crit styling is presentation only; there is no crit damage multiplier. Labels stack without overlapping each other or HP bars
(findings F-06/F-07). The F5 showcase timeline still uses its fixed decorative table so the scripted captures stay reproducible.
