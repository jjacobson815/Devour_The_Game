# 01 - Pitch and Scope

> **Parent Document:** [[00_Dashboard]]  
> **Related Documents:** [[02_Game_Design_Brief]] | [[03_Technical_Architecture]] | [[04_Business_and_Steam]]

---

## 1. High-Concept Pitch & The Hook

### Elevator Pitch
***Accretion*** is a gravitational **Action RPG** with competitive **Multiplayer** where you play as a ravenous singularity-like entity that feeds on matter through gravitational pull. Starting in a **microscopic ecosystem**, you pull nearby matter across your event horizon, evolve your gravitational abilities, and scale across orders of magnitude until you are **devouring entire galaxies**—or racing against rival players to outgrow and consume each other first.

### Core Hook
- **Tactile Gravitational Consumption:** Unlike standard collision-based "eat-to-grow" games, feeding is driven by **gravitational pull**—everything within your sphere of influence bends, orbits, and spirals into you.
- **Microscopic-to-Galactic Scale Fantasy:** Experience an exponential power trip that begins at the cellular/microscopic level and culminates in swallowing stars, nebulae, and galaxies.
- **Action RPG Build Craft Meets Arena Growth Racing:** Customize how your gravity behaves (pull strength, event horizon radius, orbital slingshots, Hawking radiation bursts) and test your build in high-intensity multiplayer growth races where the ultimate prize is devouring the other player(s).

---

## 2. Target Steam Tags

Steam's discovery algorithm relies heavily on the top 5–10 tags matching well-performing genre clusters.

### Primary Genre & Mechanical Tags (Top 5)
1. **Action RPG**
2. **Physics**
3. **Multiplayer** / **PvP**
4. **Destruction**
5. **Top-Down Action** / **Action Roguelike**

### Secondary Theme & Feature Tags (Tags 6–15)
- **Sci-Fi** / **Space**
- **Singleplayer**
- **Online Competitive PvP** (Head-to-Head & Free-For-All Growth Races; Singleplayer uses the same simulation against AI Rivals)
- **Character Customization** (Build/Gravitational Skill Customization)
- **Arcade**
- **Fast-Paced**
- **2.5D** / **3D** (2D Top-Down Gameplay Plane with 3D Meshes, Depth Parallax & Lensing Shaders)
- **Indie**

---

## 3. Market Comparables

Understanding where *Accretion* sits in the Steam landscape helps anchor player expectations, pricing, and visual polish:

| Comparable Title | Shared DNA with *Accretion* | How *Accretion* Differentiates |
| :--- | :--- | :--- |
| ***Katamari Damacy REROLL*** / ***The Wonderful End of the World*** | Exponential scale progression; absorbing every object in the environment to cross size thresholds. | Uses **gravitational physics** (orbital pull, event horizons) rather than sticky-ball rolling; integrates **Action RPG progression** and **competitive PvP**. |
| ***Spore*** (Cell & Space Stages) / ***Everything*** | Journey from a **microscopic ecosystem** to **galactic/cosmic scale**. | Focused strictly on continuous gravitational Action RPG combat and growth mechanics rather than switching into RTS/civilization management mini-games. |
| ***Osmos*** / ***Solar 2*** | Orbital mechanics, gravitational attraction, absorbing smaller motes/celestial bodies while avoiding larger predators. | Faster-paced **Action RPG** build customization, multi-scale transitions from micro to macro, and dedicated **multiplayer** head-to-head racing. |
| ***Agar.io*** / ***Hole.io*** | Immediate readability of "grow bigger than your rival to eat them" multiplayer tension. | Built as a premium PC Steam title with deep **Action RPG** builds, rich physics feedback, multi-tier scale shifts, and no mobile free-to-play monetization bloat. |
| ***Risk of Rain 2*** / ***Nova Drift*** | Real-time in-run mutation drafting, slottable passive Exotic Cores, and physics-modifying build synergies that escalate exponentially without pausing multiplayer action. | Replaces humanoid/ship weapon combat with singularity physics, orbital accretion disks, and mass-manipulation abilities. |

---

## 4. Scope Strategy & MVP Definition

Because *Accretion* combines **multi-scale single-player progression** with **competitive multiplayer** (which was originally the central idea), strict phasing is critical:

- **Primary Scope Decision:** **Network-Ready Shared Core (Single-Player/AI Vertical Slice in Milestone 1 $\rightarrow$ Online Competitive PvP in Milestone 2):** Architect the core simulation (`Attractors` + `Attractables` + deterministic seeded spawning) to be network-authoritative from Day 1 so Single-Player runs as a local 1-player host. Milestone 1 proves out the full gameplay loop and scale transitions in replayable Single-Player runs against AI Rival Singularities, unlocking Online Competitive PvP in Milestone 2 with zero netcode rewrite.
- **Core Vertical Slice Goal:** Prove that pulling matter via gravity, leveling up ARPG stats, transitioning seamlessly across at least **two distinct scale tiers**, and devouring a rival entity feels visceral and replayable in a 10–15 minute loop.
- **Target Setting Count for v1.0:** **5 Continuous Scale Tiers** (*Tier 1: Microscopic Cellular Matrix* $\rightarrow$ *Tier 2: Macro-Biological / Abyssal Biosphere* $\rightarrow$ *Tier 3: Terrestrial & Orbital Infrastructure* $\rightarrow$ *Tier 4: Planetary & Stellar System* $\rightarrow$ *Tier 5: Galactic Endgame*).
- **Lore & Narrative Scope:** **Minimalist Cosmic Horror + Environmental Containment Escalation & Codex:** The player is a rogue Primordial Micro-Singularity seeded in a living world's biosphere; narrative unfolds dynamically through escalating environmental resistance (immune cells $\rightarrow$ planetary magnetic containment grids $\rightarrow$ stellar defense dreadnoughts) and an optional **Cosmic Codex**.

---

## 5. Explicit Non-Goals (Scope Creep Defense)

To ensure *Accretion* ships on time as a polished commercial Steam release, the following are **explicitly out of scope** unless formally amended via an architectural review in `[[00_Dashboard]]`:

1. **No Genre-Switching Mini-Games (The "Spore Trap"):** Every scale tier—from microscopic to galactic—must use the **same core gravitational Action RPG mechanics**. We will NOT build separate RTS, city-builder, or diplomacy systems at planetary/galactic tiers.
2. **No Complex Humanoid Character Rigging or Dialogue Trees:** The player is a gravitational being/singularity. Narrative and lore (Minimalist Cosmic Horror delivered via environmental containment escalation and Codex entries) will never require lip-synced NPCs, branching dialogue cutscenes, or skeletal melee animations.
3. **No True Scientific $O(N^2)$ N-Body Astrophysics Simulation:** Gravity is a **gameplay mechanic first**. Only major singularities (players/bosses/elites) exert primary gravitational pull on ambient matter; ambient matter particles do not all gravitationally attract each other when doing so degrades frame rate or gameplay clarity.
4. **No Persistent MMO World or Dedicated Server Hosting Infrastructure at Launch:** Multiplayer will consist of session-based matches (**2–4 players per match**: 1v1 Duel and 4-Player Free-For-All with AI Rival fill) rather than a 100-player persistent server requiring 24/7 cloud devops maintenance.
5. **No Procedural Universe Generation Beyond Gameplay Needs:** Environments exist to provide dense, readable, satisfying matter to devour and tactical hazards to navigate—not empty, astronomically accurate light-years of void.
6. **No Photorealistic Architectural Asset Bloat in Mid-Scale Tiers:** Tiers 2–3 (*Abyssal Biosphere* and *Terrestrial & Orbital Infrastructure*) will use stylized, readable geometric/bioluminescent silhouettes (tectonic plates, glowing megacity grids, modular orbital rings) rather than hundreds of bespoke high-poly buildings or realistic human props.
