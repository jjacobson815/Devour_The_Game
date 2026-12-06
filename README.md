# Accretion (Devour the Game)

You play a singularity that devours matter across five scale tiers. Built with **Godot 4 (.NET / C#)**. The deterministic simulation lives in `Accretion.Core`.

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

```
Game/
  project.godot          Godot project (main scene: scenes/Main.tscn)
  Accretion.Game.csproj  Godot C# game assembly
  src/                   Godot-side code: GameRoot, ArenaView, HudOverlay, ...
  Accretion.Core/        Engine-agnostic sim: Physics, Rpg, Scale, Sim, Net, Save
  Accretion.Tests/       Unit tests for the core sim
  scenes/  shaders/
vault/                   Design docs (Obsidian vault): pitch, GDD, architecture, milestones
```
