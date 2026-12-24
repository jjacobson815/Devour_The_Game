# Accretion (`Devour_The_Game`)

[![Engine: Godot 4 (.NET / C#)](https://img.shields.io/badge/Godot_4-.NET_%2F_C%23-478CBF?logo=godotengine&logoColor=white)](#requirements)
[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](#requirements)
[![Architecture: Deterministic Core](https://img.shields.io/badge/Architecture-Deterministic_Core-2ea44f)](#engineering-highlights)

You play a singularity that devours matter across five scale tiers—from sub-atomic/cellular arenas up to cosmic scale. Built with **Godot 4 (.NET / C#)**, featuring an engine-agnostic deterministic simulation core (`Accretion.Core`), a chunked SDF isometric stadium renderer, and automated headless smoke + visual regression capture pipelines.

| Midfield Combat (1080p) | Boss Rift Encounter | Non-Blocking Mutation Draft |
| :---: | :---: | :---: |
| ![Midfield Combat](docs/screenshots/area1-midfield-combat.jpg) | ![Boss Rift](docs/screenshots/area1-boss-rift.jpg) | ![Mutation Draft](docs/screenshots/area1-mutation-draft.jpg) |

---

## Engineering Highlights

- **Decoupled Deterministic Core (`Game/Accretion.Core/`):** Pure C#/.NET 8 simulation separating physics, RPG scaling, progression tiers, save state, and networking boundaries from Godot scene/rendering presentation (`Game/src/`), enabling fast standalone `dotnet test` execution without launching the engine.
- **Chunked SDF Isometric Renderer:** Custom `4×2` welded signed-distance-field (SDF) isometric stadium rendering with pooled entity/creature rigs and responsive ARPG HUD controls supporting both mouse/keyboard and gamepad parity (desktop 1080p & 1280×800 Steam Deck layouts).
- **Automated Verification & Visual Capture Pipeline:** Headless 600-tick scripted gameplay smoke test (`--headless -- --smoke`) paired with deterministic screenshot capture commands (`--capture-area1`, `--capture-area1-deck`, `--capture-docs`) for regression validation.

---

## Requirements

| Tool | Version |
|---|---|
| Godot Engine, **.NET (mono) build** | 4.3+ (tested on 4.7.2) at `C:\Godot\godot.exe` |
| .NET SDK | 8.0 (pinned in `Game/global.json`) |

## Run the game

From the repository root (PowerShell):

```powershell
dotnet build Game\Accretion.sln            # compile all C# assemblies (game + tests)
C:\Godot\godot.exe --path Game             # launch the game window
```

If your terminal is already inside `Game\`, drop the `Game\` prefix:

```powershell
dotnet build Accretion.Game.csproj
C:\Godot\godot.exe --path .
```

> Launching from the command line does **not** compile C# for you. Run `dotnet build` again after you change code.
> You can also open `Game/project.godot` in the Godot editor and press **F5**. The editor builds automatically.

## Controls

### Campaign

| Action | Keyboard / Mouse | Gamepad |
|---|---|---|
| Move | Left click the ground (hold to follow the cursor), or `W` `A` `S` `D` | Left stick |
| Attack (Gravitational Lash) | Left click an enemy (hold to repeat), `Shift` + left click, or `E` | RT |
| Rail Hurl | Right click | LT |
| Blink | `Space` | RB |
| Implosion Pulse | `Q` | LB |
| Quasar Lance | `R` | Y |
| Pick upgrade 1 / 2 / 3 | Click it, or `1` / `2` / `3` | D-Pad ◄ / ▲ / ► |
| Menu with options and exit | `Esc` | Start |

Click a slot of the skill bar to change its skill or its key. Options has the same settings, and a one-click layout for
players who prefer WASD with left click always attacking. Choices are kept in `user://settings.cfg`.

### Classic Arena

| Action | Keyboard / Mouse | Gamepad |
|---|---|---|
| Move | Left click (point-and-click or hold to follow cursor) | Left stick |
| Aim | Mouse cursor (or arrow keys) | Right stick |
| Warp Blink (mobility) | `Q` | LB |
| Gravitational Surge (primary) | `W` | RB |
| Accretion Rail-Slingshot (offensive) | `E` | LT |
| Quasar Jet Beam (ultimate) | `R` | RT |
| Pick mutation card 1 / 2 / 3 | `1` / `2` / `3` | D-Pad ◄ / ▲ / ► |

The mutation draft does **not** pause the game. Pick a card while you keep playing.

## Command-line modes

Put user arguments after `--`:

```powershell
# Headless 600-tick smoke test with scripted input; prints "SMOKE OK ..." and exits
C:\Godot\godot_console.exe --path Game --headless -- --smoke

# Capture the 4 onboarding screenshots to vault/Onboarding/assets/screenshots/ and exit
# (needs a real window; do not use --headless)
C:\Godot\godot_console.exe --path Game -- --capture-docs

# Capture the tutorial flow screenshots and exit
C:\Godot\godot_console.exe --path Game -- --capture-tutorial

# Check the campaign controls and the Escape menu with real mouse and key events; prints "CONTROLS OK"
# (also works with --headless, but then takes no pictures)
C:\Godot\godot_console.exe --path Game -- --capture-controls

# Capture Area 1 Isometric Stadium screenshots (1080p desktop & 1280x800 Steam Deck)
C:\Godot\godot_console.exe --path Game -- --capture-area1
C:\Godot\godot_console.exe --path Game -- --capture-area1-deck

# Launch directly into a specific scale tier (e.g. tier 1..5) for previewing
C:\Godot\godot.exe --path Game -- --preview-tier 1
```

`godot_console.exe` prints log output to the terminal. `godot.exe` does not.

## Run the tests

```powershell
dotnet test Game\Accretion.Tests\Accretion.Tests.csproj
dotnet test Game\Accretion.Tests\Accretion.Tests.csproj -c Release
```

## Project layout

```text
Game/
  project.godot          Godot project (main scene: scenes/Main.tscn)
  Accretion.Game.csproj  Godot C# game assembly
  src/                   Godot-side presentation: GameRoot, Area1 SDF renderer, HUD, ...
  Accretion.Core/        Engine-agnostic deterministic sim: Physics, Rpg, Scale, Sim, Net, Save
  Accretion.Tests/       Unit tests for the deterministic core sim
  scenes/  shaders/
docs/screenshots/        Verified gameplay captures
vault/                   Design docs (Obsidian vault): pitch, GDD, architecture, milestones
```
