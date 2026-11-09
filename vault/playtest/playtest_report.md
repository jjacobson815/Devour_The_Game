# Accretion — Live Playtest & Telemetry Report

**Session ID:** `05ed284d-a9be-43ee-8fba-d7699b9af47b`  
**Date:** November 9, 2026  
**Simulation Engine:** Accretion Core 60 Hz Deterministic Sim / Godot 4 Presentation Layer  
**Telemetry Log:** `logs/watch/watch.jsonl` (22,838 ticks logged, ~380.6 seconds / 6.34 minutes)  

---

## Executive Summary

During this live playtest, the observer tracked two distinct phases: an initial exploratory run as **KerrVortex** (surviving an early Tier 1 Rival ambush), followed by a dominant ascension run as **QuasarEngine** that scaled from Microscopic Matrix to **Tier 5: Galactic Endgame**, achieving a peak mass of **$10^{25.00}$** with **5,176 matter particles consumed** and **13 active mutations**.

A crucial visual mechanics discovery was reported and verified directly during this session: **matter particles do not orbit in Tier 1, but begin orbiting visually starting in Tier 2 and above**.

---

## 1. Run Overview & Metrics

| Metric | Run 1 (Kerr Vortex) | Run 2 (Quasar Engine — Dominant Run) |
| :--- | :--- | :--- |
| **Archetype** | Kerr Vortex | Quasar Engine |
| **Survival Duration** | 2,687 ticks (44.8s) | ~20,151 ticks (335.8s / 5.6 mins) |
| **Peak Tier** | Tier 1 (Microscopic Cellular Matrix) | **Tier 5 (Galactic Endgame)** |
| **Peak Mass ($\log_{10}$)** | $-13.12$ | **$+25.00$** |
| **Matter Consumed** | 151 particles | **5,176 particles** |
| **Max Level Achieved** | Level 4 | **Level 19** (22,563.9 Essence) |
| **Grace Respawns** | 1 triggered (Tick 1,110) | **0 triggered** (Flawless survival) |
| **Rival Kills** | 0 | 0 (Out-scaled into separate Tiers) |
| **Match Outcome** | Match Restart | **Tier 5 Sandbox Domination** |

![Final Viewport Screenshot (Tier 5 Galactic Endgame)](watch_latest.png)

---

## 2. Pacing & Mass Progression

### Tier Ascension Milestones

```mermaid
timeline
    title Quasar Engine Tier Progression
    Tick 403 : Spawn Tier 1 (Mass 10^-13.74)
    Tick 3152 : Tier 2 Ascension (Abyssal Biosphere, Mass 10^-7.00) : 45.8s elapsed
    Tick 5530 : Tier 3 Ascension (Terrestrial & Orbital Grid, Mass 10^+1.00) : 39.6s elapsed
    Tick 6399 : Tier 4 Ascension (Planetary & Stellar System, Mass 10^+9.00) : 14.5s elapsed
    Tick 12077 : Tier 5 Ascension (Galactic Endgame, Mass 10^+25.00) : Max Tier Reached
```

- **Tier 1 (Ticks 403 – 3,152 | 45.8s):** Moderate linear matter harvesting. Grid matter remains static on the floor until direct absorption.
- **Tier 2 (Ticks 3,152 – 5,530 | 39.6s):** Mass accelerated exponentially. Visual orbital capture dynamics activated around the event horizon.
- **Tier 3 (Ticks 5,530 – 6,399 | 14.5s):** The fastest tier in the run. Radius scaled from $1.00$ to $7.55$, creating an enormous pull sweep.
- **Tier 4 to Tier 5 (Ticks 6,399 – 12,077):** Mass vaulted past $10^{9}$ to max cap $10^{25}$.
- **Late Endgame Mass Shedding (Ticks 15,878 – 22,838):** When idling at maximum mass ($10^{25.00}$), subtle passive mass decay/shedding was observed, stabilizing around $10^{24.53}$ ($94.2\%$ progress).

---

## 3. Build & Draft Decisions

### Draft Queueing & Backlog Behavior
A significant architectural observation occurred during this run: **draft screens do not block matter collection or physics progression**. The player leveled continuously from Level 1 to Level 19 while the draft prompt remained on screen.

When number keys `1`, `2`, and `3` were clicked:
1. **Tick 12,458:** Picked **Dense Core** (Defense — Density +2).
2. **Tick 12,541:** Picked **Ion Thrusters** (Utility — Speed & Drift Handling).
3. The next pending draft immediately refreshed (`Horizon Plating`, `Dense Core`, `Wide Well`) without losing queued picks.

### Active Mutation Synergy Deck (13 Cards)
By Tier 5, the player possessed an endgame mutation stack:
- **Economy:** *Singular Appetite*, *Hawking Siphon*, *Dark Harvest*
- **Gravity & Area:** *Wide Well*, *Binary Seed*, *Tidal Lock*, *Frame Dragging*
- **Defense & Mass Retention:** *Dense Core*, *Horizon Plating*
- **Mobility & Kinetic:** *Ion Thrusters*, *Slingshot Drift*, *Chrono Capacitor*, *Photon Ring*, *Quasar Overdrive*

### Skill Usage Frequency
- **`Gravitational Surge` (`W` / `RB`):** Used consistently across all tiers (11+ registered activations in telemetry). Primary driver for sudden mass vacuum spikes.
- **`Quasar Jet Beam` (`R` / `RT`):** Frequently deployed in Tier 3, 4, and 5 (long cooldown: ~1,200 ticks / 20.0s).
- **`Accretion Rail-Slingshot` (`E` / `LT`):** Active in high-speed repositioning across Tier 3 (500 tick cooldown).
- **`Warp Blink` (`Q` / `LB`):** Utilized primarily in Tier 1 for tactical escape.

---

## 4. Rival Threat & Combat Encounters

```
[Tick 1093] Player Dist to Rival 1: 76.7 units  |  Player Mass: 10^-13.12  vs  Rival 1: 10^-12.18 (Δ -0.95)
[Tick 1110] CRITICAL CONTACT -> Grace Respawn Triggered! (Player log10Mass reset to -14.60)
[Tick 1230] Rival 1 Ascends to Tier 2 (log10Mass -6.23) -> Player outmatched in Run 1.
```

- **Run 1 Threat Encounter:** In the first run, Rival 1 aggressively hoarded mass, reaching $-12.18$ while the player was $-13.12$ ($\Delta -0.95$). Rival 1 closed to distance $76.7$, triggering collision and forcing the player's 1 grace respawn.
- **Run 2 Domination:** In Run 2 (Quasar Engine), the player quickly out-paced all AI rivals. By Tier 2, all rivals were left behind in Tier 1 (`dist: -1.0`, meaning inter-tier separation). In Tier 5, the mass difference reached **$+38.8$ orders of magnitude**, completely neutralizing rival threat.

---

## 5. Visual & Gameplay Observations

### 1. Visual Orbiting Mechanics (Tier 1 vs. Tier 2+)
- **Player Feedback Confirmed:** *“They orbited visually from tier 2 and up.”*
- **Observation:** In Tier 1 (*Microscopic Cellular Matrix*), particles are consumed linearly upon contact or threshold suction without visible Keplerian orbit trails. Starting at Tier 2 (*Abyssal Biosphere*), matter particles visibly enter orbital spirals around the accretion ring before falling into the singularity.
- **Design Implication:** This creates a perceptible shift in visual feedback as the player scales in mass, though adding subtle orbital micro-swirls even in Tier 1 could improve early-game juice.

### 2. Draft UI Stacking vs. Sim Real-Time Loop
- The mutation draft modal non-intrusively queues level-up choices without pausing the deterministic 60 Hz simulation.
- **UX Consideration:** Because the simulation keeps running, players who ignore or don't notice the draft can accumulate 10+ queued picks. Adding a clear badge counter (e.g. `Drafts Queued: (3)`) or pulsing prompt would clarify to the player that multiple upgrades are waiting in line.

### 3. Tier 3 Acceleration Spike
- Progression through Tier 3 took only **14.5 seconds** (869 ticks), compared to 45.8s for Tier 1 and 39.6s for Tier 2. The gravitational suction radius of Quasar Engine at Tier 3 created a chain-reaction vacuum that cleared the local arena sector almost instantly.
