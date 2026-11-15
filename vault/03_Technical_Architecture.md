# 03 - Technical Architecture

> **Parent Document:** [[00_Dashboard]]  
> **Related Documents:** [[01_Pitch_and_Scope]] | [[02_Game_Design_Brief]] | [[04_Business_and_Steam]]  
> **Codebase Location:** `../Game/`

---

## 1. Repository & Directory Topology

To maintain clean separation between design/architecture documentation and game source assets:

```
<Workspace_Parent>/
├── Devour_The_Game/              # (./) Obsidian Documentation Vault
│   ├── 00_Dashboard.md
│   ├── 01_Pitch_and_Scope.md
│   ├── 02_Game_Design_Brief.md
│   ├── 03_Technical_Architecture.md
│   ├── 04_Business_and_Steam.md
│   └── _Agent_Instructions/
│       └── 00_System_Context.md
└── Game/                         # (../Game/) Godot 4 .NET Project & C# Source Code
    ├── project.godot             # Godot 4 project configuration
    ├── Accretion.sln / .csproj   # .NET 8 C# Solution & Project
    ├── src/                      # Pure C# simulation core, physics, netcode, & ARPG systems
    ├── scenes/                   # Text-based .tscn scenes (UI, Arenas, Singularities)
    ├── shaders/                  # Custom .gdshader gravitational lensing & accretion VFX
    └── assets/                   # Stylized 3D meshes, materials, & audio
```

---

## 2. Engine & Core Stack

- **Game Engine:** **Godot Engine (.NET / C# Edition)**
- **Engine LTS / Stable Version:** **Godot 4.3+ Stable (.NET 8 Runtime)**
- **Primary Programming Language:** **C# (.NET 8)** for all deterministic physics, spatial partitioning, scale-rebasing, ARPG state, and Steamworks networking; `.gdshader` (GLSL-based) for custom shaders.
- **Render Pipeline & Dimensionality:** **2.5D Top-Down in Godot 3D (`Forward+` Active Default over Vulkan & Direct3D 12; `Mobile` Future Low-Spec Fallback):** Gameplay movement, spatial partitioning, and gravitational attraction vectors execute in 2D $(X, Y)$ coordinates for maximum tactical readability and network efficiency, while rendering utilizes a 3D perspective camera (`fov = 35.0`, `far = 6000.0`), 3D `SphereMesh` GPU-instanced `MultiMeshInstance3D` batches, procedural `ArrayMesh` multi-elevation terrain, 3D displaced accretion funnels, screen-space lensing & `CanvasLayer` underwater refraction (`hint_screen_texture`), and $Z$-axis depth parallax. `Game/project.godot` activates **`Forward+`** (`renderer/rendering_method="forward_plus"`) as the active renderer to support full-scene transparent + opaque `hint_screen_texture` compositing and directional PBR shading on **Intel Iris Xe** and **Steam Deck**, with `Mobile` reserved as a future low-spec fallback preset.
- **Target Build Platforms:** Windows x64 (Primary Steam Launch), SteamOS / Linux (**Native Linux x86_64 + Proton Verified**).

---

## 3. Core Gameplay Technical Systems

Because *Accretion* features **gravitational pull across thousands of matter entities** and **scale transitions from microscopic to galactic**, two bespoke technical subsystems are required:

### 3.1 Multi-Scale Coordinate Rebasing (The "Micro-to-Galactic" Problem)
Standard 32-bit IEEE 754 floating-point numbers (`float`) lose precision rapidly when spanning from micrometers ($10^{-6}\text{ m}$) to galactic light-years ($10^{21}\text{ m}$).
- **Scale Normalization Strategy:** **Logarithmic Scale Banding with Per-Tier Normalized `float2` Coordinates:**
  - **Composite Coordinate (`TierIndex` + Local `Vector2` + `LogMass`):** Total mass is tracked as a 64-bit `double` / `Log10` exponent, while each of the 5 Scale Tiers (`TierIndex = 1..5`) maintains its own normalized 32-bit `float2` coordinate space where an active singularity's radius stays normalized within **`[1.0f, 10.0f]` world units**.
  - **World Extent (`ScaleTiers.WorldExtent = 1200f`):** The world extent is a single, uniform constant across all tiers (`[-1200.0f, +1200.0f]` units across Tiers 1–5 in `Accretion.Core`), preserving spatial hash grid sizing (`SpatialHashGrid`), bounds clamping, and coordinate predictability.
  - **Tier Ascension & Fixed Spawn Anchors:** Upon crossing the `10.0f` radius threshold in `Tier N`, the singularity ascends to `Tier N+1` with its local radius rebased to `1.0f`. Rather than legacy proportional projection (`LocalPos * 0.1f`) or tier-specific rings, every tier defines **4 deterministic spawn anchors** (one per player slot `0–3`) derived from the world seed:
    - **Tier 1:** The centres of the 4 peripheral Nursery chambers.
    - **Tier 2:** A "Pelagic Nursery" ring of 4 points at 4-fold rotational symmetry at $\sim 0.8 \times \text{extent}$ ($960\text{f}$ radius), each seeded with an equal starter krill school and pyrite cluster.
    - **Spawn Sanctuary & Grace:** Each anchor features an $\sim 80\text{f}$ sanctuary where PvP consumption is disabled during `IsolationTicks`, extended until the player moves outside the sanctuary or 10 seconds pass.
    - **Ascension & Respawn State Reset:** On ascension or emergency grace respawn, `Velocity = Vector2.Zero`, `DashTicks = 0`, and all tier-local buffs/debuffs (ATP Surge, Carapace, Pyrite surge, Paralysis, Viral tethers) are cleared. Player build modifiers, Exotic Cores, level, and mutation drafts are strictly preserved. Simultaneously, `Tier N` drops into the background $Z$-depth visual layer scaled by `0.1f`.
  - **Ascension Threshold Rebasing (Rule B):** Base `PullThreshold` rebases with local radius ($p = \log_{10}(r)$ resets from $1.0$ at tier exit back to $0.0$ at fresh tier entry, resetting base threshold from $27.2$ to $1.2$). Flat, Increased, and More build modifiers persist across tiers; flat threshold bonuses (such as Hadal Cavitation Core `ThresholdAdd = 1.0f`, Singular Appetite `+1.5f`, or Neutron Heart `+2.0f`) are scaled per tier or rewritten as Increased modifiers so Tier 2 non-boss content remains challenging and non-trivial.
  - **Multiplayer Multi-Tier Coexistence:** Because each `TierIndex` (`1..5`) maintains an independent spatial hash grid on the host, players in different scale tiers are simulated simultaneously in 32-bit `float2` SIMD without global floating-point jitter or shader precision loss on integrated GPUs.
- **Seamless Asset Streaming & LOD Transition:** As the player crosses a scale threshold (`[[02_Game_Design_Brief]]`), microscopic matter is culled/merged into background shader layers while the next macro-tier entities fade in and become physics-active.

### 3.2 Gravitational Pull Simulation Pipeline
Simulating gravitational attraction $F = G \frac{m_1 m_2}{r^2}$ (or a gameplay-tuned curve) on hundreds or thousands of simultaneous matter entities must not bottleneck the main CPU thread:
- **Simulation Architecture:** **Data-Oriented C# Struct Array (`AttractableBody[]`) + 2D Spatial Hash Grid + `.NET 8` SIMD (`Parallel.For`) Velocity Integration $\rightarrow$ `MultiMeshInstance3D` Batch Upload:**
  - **Flat Contiguous Memory:** All active matter entities in a tier reside in a cache-aligned C# struct array (`Vector2 Position`, `Vector2 Velocity`, `float MassResistance`, `byte VisualType`, `uint EntityId`), completely bypassing Godot `RigidBody3D`/`Node3D` scene-tree overhead.
  - **Gameplay-Tuned Softened Gravity + Orbital Swirl:** Each fixed tick (`60 Hz`), multi-threaded `.NET 8` `System.Numerics.Vector2` SIMD workers integrate inward radial pull plus tangential accretion-disk swirl ($\vec{a} = G \frac{M}{d^2 + \epsilon^2} \hat{r} + \omega_{\text{spin}} \hat{t}$) against active `Attractors`.
  - **Zero-Readback CPU Event Horizon Check:** Consumption (`dSq <= EventHorizonRadiusSq`) is resolved deterministically inside the CPU loop with zero GPU-to-CPU memory readback stalls.
  - **Single-Call Instanced Rendering:** Active transforms are packed into a contiguous `float[]` buffer and pushed via `RenderingServer.MultimeshSetBuffer()` once per frame, keeping integrated GPU (Intel Iris Xe / Steam Deck) draw-call overhead minimal.
  - **3D Volumetric Organelle & Multi-Part Boss `MultiMeshBridge` Pipeline (Tiers 1–2) + `OrganismVisual` Fallback:** On Tiers 1–2 (`world.TierIndex <= 2`), `MultiMeshBridge` uploads `AttractableBody` transforms onto 3D `SphereMesh` (`RadialSegments = 24`, `Rings = 16`) geometry shaded by `Game/shaders/organelle_3d.gdshader` (view-space directional key light + hemisphere ambient, subsurface scattering, wet specular highlights, flagellar undulation, and membrane wobble), paired with a secondary `QuadMesh` contact-shadow `MultiMeshInstance3D` (`ContactShadowShaderSource`, `RenderPriority = -2`). On Tier 1, `MitoticLeviathan` is rendered as a 10-part 3D MultiMesh assembly (`LeviathanSubInstanceHeadroom = 128`: translucent outer cytoplasm dome, bumped inner nucleus, mitochondria, and vacuoles). Tiers 3–5 retain 2D `PlaneMesh` billboards using `matter_disc.gdshader`. Legacy `.tscn` `OrganismVisual` scene pools (`AmoebaVisual.tscn`, `RotiferVisual.tscn`, `CiliateVisual.tscn`) remain dormant in `ArenaView` solely as a fallback when `!layer.Bridge.Is3DOrganelleLayer` (and prior 2D shaders `cytoplasm_depth.gdshader`, `abyssal_depth.gdshader`, `abyssal_matter.gdshader` are superseded).
  - **3D Volumetric Singularity, Submerged Camera & RenderPriority Ordering:**
    - `ArenaView` disables depth fog (`_env.FogEnabled = false`) and configures aqueous ambient + `SunKeyLight` directional lighting transitioning smoothly via `aqueous_factor` (`1.0` on Tiers 1–2 down to `0.0` at Tier 5).
    - **Strict Render Order:** `depth_grid.gdshader` (`RenderPriority = -2`, opaque 3-layer parallax hexagonal extracellular matrix + caustics via `INV_VIEW_MATRIX`) $\rightarrow$ `ContactShadow` (`RenderPriority = -2`, transparent) $\rightarrow$ `terrain_arpg.gdshader` (projected submerged Voronoi caustics, wet specular sheen, opaque walls) & `organelle_3d.gdshader` / `matter_disc.gdshader` (`RenderPriority = -1`) $\rightarrow$ `gravitational_lensing.gdshader` (`RenderPriority = 1`, `v_screen_scale` quad-footprint compensation) $\rightarrow$ 3D `SingularityVisual` meshes (`RenderPriority = 2`: black `HorizonMesh` sphere with Fresnel photon ring, displaced 48x48 `FunnelMesh` with `accretion_disk_3d.gdshader`, `VortexShell`, 192 pooled `CavitationBubbles`, boss dome/twin nuclei) $\rightarrow$ `foreground_bokeh_debris.gdshader` (`RenderPriority = 3`, 96 camera-space bokeh particles & rising refractive micro-bubbles) $\rightarrow$ `SubmergedLensLayer` (`CanvasLayer` at `Layer = -1` running `submerged_camera.gdshader` as `shader_type canvas_item` so `hint_screen_texture` refracts the entire composited 3D opaque + transparent frame beneath `HudOverlay` at `Layer = 1` and `CodexOverlay` at `Layer = 20`).
- **Attraction Topology:** Only **Singularities** (players, rival entities, and major gravitational hazards) act as gravity sources (`Attractors`). Ambient matter acts as lightweight `Attractable` bodies that query nearby `Attractors` via spatial partitioning.

---

## 4. Multiplayer & Networking Architecture

Since multiplayer involves players racing to outgrow and devour each other in real time:

- **Network Topology:** **Client-Hosted P2P (Listen-Host) via Valve Steam Datagram Relay (`ISteamNetworkingSockets`):** Player 1 runs the authoritative simulation loop (identical to Single-Player local host), while all packets route through Valve's SDR relay backbone for 100% automatic NAT traversal, IP privacy/DDoS protection, and \$0/month server infrastructure costs.
- **Netcode Library:** **Pure C# `Steamworks.NET` + Custom Deterministic Binary Snapshot/Delta Protocol (`System.Buffers.Binary`):** Operates directly on the flat C# simulation structs (`AttractableBody[]` and `SingularityState[]`) over `ISteamNetworkingSockets` Unreliable/Reliable lanes without scene-tree node RPC overhead.
- **Authority & State Sync Model:**
  - **Player Singularities (`30 Hz` Unreliable Sequenced):** **Client-Predicted Movement with Host Reconciliation.** Clients apply local input immediately and transmit compact `InputCmd` structs; the Host broadcasts authoritative player snapshots (`TierIndex`, `Vector2 Pos`, `Vector2 Vel`, `double Mass`, `ActiveSkillFlags`) at `30 Hz`.
  - **Ambient Matter Consumption (Deterministic Seed + Reliable Delta Events):** All peers initialize each tier from the shared `uint64` World Seed and simulate gravitational pull locally against the `2–4` synced player `Attractor` positions; the Host validates and broadcasts compact reliable delta events (`ConsumedEntityId`, `ConsumerPlayerId`, `SkillCastEvent`), keeping network traffic under `10 KB/s` per peer.
  - **PvP Event Horizon Resolution:** Host-authoritative mass comparison and distance check when two players' gravitational fields overlap.
  - **Untrusted Packet Boundary Validation (`TryDecode*`):** All network receive paths (`SimClient.Receive`, `SimHost.ReceiveInputPacket`) use non-throwing `PacketCodec.TryDecode*` (`TryRead*`) methods that validate packet headers, declared vs. actual buffer lengths, tier indices, slot bounds, and finite floating-point values (`float.IsFinite` / `double.IsFinite`), returning `false` and logging structured warnings via `ILog` rather than throwing on malformed peer input.

---

## 5. Save/Load State Architecture

### 5.1 State Separation
Save data is partitioned into two distinct layers:
1. **Profile & Meta-Progression (`profile.sav`):**
   - Unlocked ARPG classes/mutations, lifetime stats, cosmic codex/lore entries, achievement trackers, and user settings.
2. **Active Session / Run State (`session_slot_X.sav`):**
   - Current single-player scale tier, current mass, active ARPG skill build, world seed, and consumed unique entities. *(Note: Competitive multiplayer matches are ephemeral and only commit end-of-match stats to `profile.sav`).*

### 5.2 Serialization & Persistence Pipeline
- **Serialization Format:** **Dual-Mode `.NET 8` Source-Generated JSON (`System.Text.Json` `JsonSerializerContext`):**
  - **Debug Builds:** Formatted, human-readable UTF-8 JSON for rapid inspection and test-state editing.
  - **Release Builds:** GZip-compressed (`GZipStream`) payload wrapped in a binary envelope prefixed with `ACCR` magic bytes, `schema_version`, and a 32-byte **`SHA-256` HMAC/Checksum** to prevent save corruption and casual leaderboard tampering.
  - **Seed + Bitset Run Encoding:** Active runs (`session_slot_X.sav`) serialize the `uint64 WorldSeed`, `TierIndex`, `SingularityState`, AI Rival states, and a compact bitset of `ConsumedEntityIds` (`< 4 KB` compressed) for instant Steam Cloud sync.
- **Schema Versioning:** Every save file header must include `"schema_version": <int>` and a `JsonNode` migration runner (`SaveMigrator`) that logs each applied schema upgrade (`Info`) to prevent silent save drift across patches.
- **Atomic Writes, Bounded Retry & Fallback Telemetry:** Write to `*.tmp` first, validate byte integrity, rotate previous save to `*.bak`, and rename `*.tmp` to active save file. Transient I/O locks (e.g., antivirus or Steam Cloud contention) are retried up to a bounded limit (`DefaultMaxRetries = 3`) with warning logs; if all attempts fail, an error is logged and the HUD displays a player-facing save warning. On load, if the primary save is corrupt or missing, `SaveStore.Read` logs a `Warn` and falls back to `*.bak`.
- **Save Directory Path (`user://saves/<SteamID64>/`):**
  - **Windows:** `%APPDATA%/Accretion/saves/<SteamID64>/`
  - **SteamOS / Linux:** `~/.local/share/Accretion/saves/<SteamID64>/`

---

## 6. Steamworks SDK Integration Surface

Integration with Valve's Steamworks API is required for both single-player convenience and multiplayer connectivity:

- **Steamworks Wrapper Library:** **`Steamworks.NET` (Pure C# / .NET 8)** — directly compatible with stock Godot 4 `.NET` builds without requiring custom C++ engine recompilation.
- **Target Steam AppID:** `480` (Spacewar test ID during pre-onboarding) $\rightarrow$ `[PLACEHOLDER: Production Steam AppID]`

| Steamworks Interface | Planned Usage in *Accretion* | Implementation Status |
| :--- | :--- | :--- |
| **`ISteamMatchmaking`** | Lobby creation, friend invites, public match browser for Multiplayer Growth Races. | `[PLACEHOLDER: Pending]` |
| **`ISteamNetworkingSockets`** | NAT traversal, Valve SDR (Steam Datagram Relay) P2P packet transport between players. | `[PLACEHOLDER: Pending]` |
| **`ISteamRemoteStorage`** | **Steam Cloud** synchronization for `profile.sav` and single-player `session_slot_X.sav`. | `[PLACEHOLDER: Pending]` |
| **`ISteamUserStats`** | Steam Achievements (e.g., *First Galaxy Devoured*, *Consumed a Rival Player*) & Global Leaderboards (Fastest Time to Galactic Scale). | `[PLACEHOLDER: Pending]` |
| **`ISteamFriends`** | Rich Presence status (e.g., *"Tier 1: Microscopic Ecosystem"* or *"In Multiplayer Match - Stellar Scale"*) and "Join Game" overlay hooks. | `[PLACEHOLDER: Pending]` |
| **`ISteamInput` / Overlay** | Full Day-1 Twin-Stick Controller + Mouse/Keyboard parity (Left Stick move, Right Stick aim, `LB/RB/LT/RT` 4 active skills, `D-Pad Left/Up/Right` `1/2/3` mutation draft picks) and pause-on-Steam-Overlay activation. | `[PLACEHOLDER: Pending]` |

---

## 7. Performance Baselines & Target Hardware

To maintain smooth gravitational physics even when hundreds of objects spiral into the player's event horizon simultaneously:

- **Target Frame Rate:**
  - **Desktop & Integrated GPU Baseline:** `60 FPS` locked minimum (`120+ FPS` target on recommended hardware) at `1080p` / `1440p`.
  - **Physics Tick Rate:** **`60 Hz` (`16.67 ms` fixed step)** with frame-rate-independent visual transform interpolation.
- **Entity Budget:**
  - **Simultaneous Active Attractable Matter Entities:** **`2,500` active gameplay entities per tier** (`1,500` on Low/Integrated preset; `4,000` on High/Discrete GPU preset), supplemented by non-gameplay GPU background dust.
  - **Frame-Time Budget:** Total CPU frame time $\le 8.0\text{ ms}$; Gravitational simulation step $\le 1.5\text{ ms}$; Integrated GPU render step $\le 12.0\text{ ms}$.
- **Minimum Hardware Baseline (Reference Dev Machine & Handheld Target):**
  - **CPU:** **Intel Core i7-1355U** (or 4-Core / 8-Thread desktop equivalent) / **Steam Deck Zen 2 APU**
  - **GPU:** **Intel Iris Xe Integrated Graphics** / **Steam Deck RDNA 2 APU** / NVIDIA GTX 1050 Ti / AMD RX 560 (Vulkan 1.2 or Direct3D 12)
  - **RAM:** `8 GB` Minimum (`16 GB` Recommended for shared-memory integrated GPUs)
- **Steam Deck Target:** **Steam Deck Verified (`1280x800` @ Locked `60 FPS`, Day-1 Twin-Stick Controller Support, and UI font legibility $\ge 14\text{ pt}$).**

---

## 8. Observability, Error-Handling & Simulation Resilience

To ensure `Accretion.Core` remains 100% engine-agnostic (`zero Godot dependency`) while providing full diagnostic visibility across single-player saves, 60 Hz physics ticks, and untrusted P2P multiplayer packets:

1. **Structured Logging Abstraction (`Accretion.Core.Logging.ILog`):**
   - Exposes `LogLevel` (`Debug`, `Info`, `Warn`, `Error`), a subsystem `category` (`Sim`, `Net`, `Save`, `Crash`), and optional structured `LogContext` fields (`Tick`, `PlayerId`, `Tier`) plus `Exception`.
   - Defaults to `NullLog.Instance` (`Log.Current`) so unit tests and headless simulations require zero setup and incur zero steady-state allocations.
2. **Rotating File & Console Sink (`RotatingFileLog` & `GodotLog` / `CrashLogger`):**
   - `RotatingFileLog` (in `Accretion.Core.Logging`) and `GodotLog` (in `Accretion.Game`) write timestamped entries to the console (`GD.Print`) and `user://logs/errors.log`.
   - Rotates `errors.log` to `errors.log.1` when the log reaches `1 MB` (`1,000,000` bytes) so log files never grow without bound, and wraps all I/O in a thread-safe no-throw guard.
   - `CrashLogger.Install()` registers `GodotLog` as `Log.Current` and hooks `AppDomain.CurrentDomain.UnhandledException` and `TaskScheduler.UnobservedTaskException`.
3. **Tick-Level Fail-Safe & Invariant Boundaries:**
   - `GameRoot._PhysicsProcess` wraps per-tick simulation execution in a fail-safe guard: any unhandled exception is logged with `(tick, playerId, tier)`, halts the simulation (`SetPhysicsProcess(false)`), and opens a modal error dialog rather than continuing in a potentially corrupt state.
   - Key simulation boundaries (`ScaleRebaser`, `TierSpawner`, `GravityWorld`, `Arena`, `Singularity`, `SimHost`, `SimClient`) enforce invariants via guard clauses and `Debug.Assert`.
