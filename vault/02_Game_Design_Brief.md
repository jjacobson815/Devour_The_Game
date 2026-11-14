# 02 - Game Design Brief

> **Parent Document:** [[00_Dashboard]]  
> **Related Documents:** [[01_Pitch_and_Scope]] | [[03_Technical_Architecture]]

---

## 1. Core Design Pillars

1. **Gravitational Feeding (Feel the Pull):** You do not merely touch objects to collect them—matter within your gravitational vicinity is pulled off course, accelerated toward you, and swallowed across your event horizon.
2. **Exponential Scale Fantasy (Microscopic to Galactic):** Growth is tangible and dramatic. What begins as a struggle to pull in microscopic organisms eventually escalates into ripping apart star systems and devouring galaxies.
3. **Action RPG Customization:** Players shape *how* their singularity feeds, moves, and fights through RPG progression, build specialization, and active gravitational abilities.
4. **Predatory Multiplayer Tension:** In multiplayer matches, every bit of consumed matter fuels an arms race—outgrow your rival(s) to pull them into your event horizon before they devour you.

---

## 2. The Micro-Loop (Second-to-Second Gameplay)

The micro-loop governs the immediate tactile experience of controlling the entity every 5–30 seconds:

```
[Navigate Environment]
        │
        ▼
[Position Near Matter Clusters / Targets]
        │
        ▼
[Exert Gravitational Pull (Passive Field + Active ARPG Skills)]
        │
        ▼
[Matter Falls Across Event Horizon & Is Consumed]
        │
        ▼
[Gain Mass, XP, & Resource Energy + Trigger On-Consume Effects]
        │
        ▼
[Evade Larger Predators / Hazards OR Press Advantage on Rivals]
```

### Key Micro-Loop Mechanics
- **Event Horizon (Core Hitbox):** The inner radius where captured matter is permanently consumed and converted into **Mass** (governs physical size/scale, pull threshold, and health integrity) and **Dark Essence** (in-run XP and active skill energy).
- **Gravitational Influence Radius (Pull Zone):** The outer field surrounding the player. Any eligible matter (whose mass/resistance is below the player's current pull threshold) inside this radius experiences an inward acceleration vector toward the player.
- **Mass & Resistance Tiers:**
  - *Sub-Threshold Matter:* Instantly pulled in and consumed upon entering the gravitational vicinity.
  - *Tethered / Orbiting Matter:* Denser targets or resistant organisms/structures that require sustained gravitational pull or active ARPG abilities to break apart and drag across the event horizon.
  - *Over-Threshold / Hazard Entities:* Objects or rival singularities currently too massive to pull; approaching too closely or taking hazard damage triggers **Mass Shedding** (stripping outer accretion mass back into space as collectible debris), while getting pulled across a larger entity's inner **Event Horizon** (or dropping below critical minimum mass) results in fatal collapse.
- **Active Action RPG Abilities (4-Slot Loadout):** Players wield a 4-slot active gravitational skill bar mapped to **Mobility (`Space`)** (e.g., *Warp Blink*, *Slingshot Boost*), **Primary Control (`Q` / LMB)** (e.g., *Gravitational Surge*, *Repulsor Wave*), **Offensive Manipulation (`E` / RMB)** (e.g., *Accretion Rail-Slingshot*, *Tidal Shred*), and **Ultimate (`R`)** (e.g., *Quasar Jet Beam*, *Supernova Collapse*).

---

## 3. The Macro-Loop (Scale Progression & ARPG Evolution)

The macro-loop spans across a full run, campaign, or match, driving the player from the **microscopic ecosystem** to **galactic destruction** while deepening their ARPG build:

### 3.1 Scale Progression Tiers
As the player's total Mass crosses critical thresholds, the camera zooms out (see coordinate rebasing in `[[03_Technical_Architecture]]`) and the environment transitions into a higher order of magnitude:

| Tier | Scale Band | Environment / Setting | Example Matter & Threats | Stage Apex Encounter |
| :--- | :--- | :--- | :--- | :--- |
| **Tier 1** | **Microscopic Ecosystem** | **Primordial Cellular Matrix** | Organelles, bacteria, protozoa, viral swarms, bacteriophage hunters. | **Mitotic Leviathan** (dividing super-cell attempting to engulf the anomaly). |
| **Tier 2** | **Macro-Biological Scale** | **Abyssal Biosphere** | Bioluminescent plankton, deep-sea arthropods, coral structures, school swarms, abyssal predators. | **Abyssal Behemoth / Probe** (giant deep-sea organism & first automated containment drone). |
| **Tier 3** | **Terrestrial & Orbital Scale** | **Planetary Crust & Orbital Grid** | Stylized continental plates, glowing megacity grids, defense fleets, orbital satellites, magnetic containment pylons. | **Planetary Aegis Grid** (orbital defense ring attempting to stabilize/collapse your singularity). |
| **Tier 4** | **Planetary & Stellar Scale** | **Star System & Accretion Belt** | Moons, asteroid belts, gas giants, Dyson swarm fragments, main-sequence stars, high-gravity neutron stars. | **Binary Pulsar / Stellar Dreadnought** (twin neutron stars + rival primordial singularity). |
| **Tier 5** | **Galactic Endgame** | **Deep Cosmos / Galactic Cluster** | Star clusters, nebulae, dark matter filaments, spiral and elliptical galaxies, supermassive black holes. | **The Great Attractor** (apex supermassive singularity at the heart of the galactic cluster). |

### 3.2 Action RPG Progression Systems
As the player consumes matter, they progress along two interlocking axes:
1. **Physical Growth (Mass):** Directly governs scale tier, base event horizon size, and which objects/players can be consumed.
2. **ARPG Build Customization:**
   - **Core Attributes (5 Pillars):** **Gravitational Pull ($G$)** (inward acceleration force), **Influence Radius** (pull field range), **Horizon Density** (core consumption speed & mass-shedding resistance), **Orbital Velocity** (accretion disk spin & ram-dash impact damage), and **Drift Thrust** (movement & dash speed).
   - **Skill Tree / Evolutions:** **Non-Pausing Real-Time Mutation Drafts:** Leveling up via **Dark Essence** presents 3 mutation/upgrade cards on the HUD selectable instantly via `1 / 2 / 3` hotkeys without pausing real-time multiplayer or single-player momentum.
   - **Exotic Matter / Loot:** **Exotic Cores (Slottable Relics):** Consuming apex threats (e.g., Mega-Organisms, Neutron Stars, Elite Singularities) drops **Exotic Cores** that automatically socket into the singularity and apply build-defining physics modifiers (e.g., binary sub-singularities, plasma-ignited accretion disks).
   - **Lore & World-Building Integration:** **Minimalist Cosmic Horror & Environmental Containment:** The player is a rogue Primordial Micro-Singularity seeded inside a living world's ocean; each scale transition escalates the host world's and civilization's desperate attempts to contain the anomaly, complemented by collectible **Cosmic Codex** entries.

---

## 4. Session Structure

### 4.1 Competitive Multiplayer Mode (The Growth Race)
Originally the central concept for *Accretion*, multiplayer centers on a high-stakes race to outgrow and devour rival players:

1. **Pre-Match / Lobby (2–4 Players):**
   - Supports **1v1 Duels** and **Up to 4-Player Free-For-All (FFA)** (with optional AI Rival Singularities filling open slots). Players connect via Steam lobby (`[[03_Technical_Architecture]]`) and select a **Singularity Archetype** (e.g., *Schwarzschild Maw*, *Kerr Vortex*, *Quasar Engine*) + starting Active Skill before evolving their build dynamically in-match via `1/2/3` mutation drafts and Exotic Core drops.
2. **Early Game (Microscopic Scramble — Tiers 1–2):**
   - Players spawn in the **Microscopic Ecosystem** at equal starting mass.
   - Focus is on efficient farming paths, consuming high-value matter clusters, and unlocking early ARPG skills to accelerate consumption speed.
   - **Early Grace Respawn:** Suffering a fatal collapse in Tiers 1–2 triggers **1 Emergency Quantum Respawn** at the current tier floor so no player is permanently eliminated in the first 3 minutes.
3. **Mid Game (Scale Shifts & Skirmishes — Tiers 3–5 Sudden Death):**
   - Players hit scale thresholds and ascend tiers; from **Tier 3 onward**, Event Horizon consumption is **Permanent Elimination (Sudden Death)**.
   - **PvP Dynamics & Anti-Snowball / Catch-Up Mechanics:**
     - *Square-Cube Mobility Advantage:* Larger singularities exert wider gravitational pull but suffer lower agility/turn rates; smaller singularities have faster drift/dash cooldowns and can execute **Gravitational Slingshots** off the outer edge of a larger rival's gravity well to boost away.
     - *Hawking Instability Bounties:* Hitting the current Mass Leader with offensive ARPG skills (*Tidal Shred*, *Accretion Rail-Slingshot*) strips high-density **Hyper-Mass Chunks** off their accretion disk, rewarding skilled trailing players.
     - *Multi-Scale Isolation Window & Spawn Sanctuaries:* Ascending to a higher Scale Tier ($Z$-plane above) prevents directly pulling lower-tier players until they also ascend, giving trailing players a brief window to finish devouring their tier's high-value matter. Furthermore, on arrival or emergency grace respawn at a tier's fixed spawn anchor, players receive an **Isolation Window (`IsolationTicks`)** conferring full immunity against PvP duels and environmental hazards (shockwaves, convective plumes, status debuffs). Each anchor features an $\sim 80\text{f}$ **Spawn Sanctuary** extending isolation until the player moves outside the sanctuary or 10 seconds elapse.
4. **Climax & Win Conditions:**
   - **Primary — Victory by Consumption (Last Singularity Standing):** Outgrow rival player(s) sufficiently to pull them past your event horizon and devour them completely in Tiers 3–5.
   - **Secondary / Timed Climax — Devour The Great Attractor:** Upon reaching Tier 5 (or at the **15:00 match timer**), **The Great Attractor** spawns at the center of the Galactic Cluster. The first player to devour The Great Attractor (or highest Mass upon its collapse) wins, forcing a decisive endgame showdown.
   - **Target Match Duration:** **12–15 minutes**.

### 4.2 Single-Player Mode
- **Structure:** **Replayable Runs with Meta-Progression (Shared Simulation Core):** Single-player runs execute on a local 1-player host using the exact same deterministic gravitational simulation and scale-progression ruleset as Competitive Multiplayer, pitting the player against environmental threats, AI Rival Singularities, and stage apex bosses.
- **Target Session Duration:** **20–30 minutes** per full Microscopic-to-Galactic run.
- **Boss / Apex Encounters:** **Hybrid Apex Threats & Rival Singularities:** Each scale tier culminates in a Tier Apex Boss (biological leviathans in Tiers 1–2, civilization containment megastructures in Tier 3, and cosmic/primordial singularities in Tiers 4–5) alongside roaming AI Rival Singularities competing for mass.
