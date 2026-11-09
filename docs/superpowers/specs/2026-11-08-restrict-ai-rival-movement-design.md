# Design Doc: Restrict AI Rival Movement Toggle

## 1. Intent & Context
In *Accretion*, AI rivals use predictive steering (`RivalBrain`) and warp blink mobility to aggressively hunt, contest apex matter, and vacuum up high-density matter across the arena. For new or casual players, rivals quickly outgrow and devour the player. This feature adds a toggle to restrict AI rivals from moving, turning them into stationary gravitational wells so players can learn, explore, and grow at their own pace.

## 2. Goals & Non-Goals
- **Goals:**
  - Add a toggle button to the Seeding Lobby configuration row: `Rivals Move: ON` $\leftrightarrow$ `Rivals Move: OFF (Restricted)`.
  - Add an in-run toggle hotkey (<kbd>F6</kbd>) allowing the player to freeze or unfreeze rival movement mid-match.
  - Display a brief HUD message when toggled in-run (`Rival Movement Restricted (Frozen)` / `Rival Movement Enabled`).
  - When restricted: rivals emit zero move inputs, do not use mobility blink skills, and their physical velocity is clamped to zero.
  - Maintain zero allocations per tick in `Accretion.Core` and strict sim determinism.
- **Non-Goals:**
  - Disabling rival gravity wells completely (they remain active singularities that consume matter drifting directly into their horizon).
  - Altering player movement mechanics or other game modes.
- **Anti-Goals:**
  - No heap allocations or LINQ in `SimHost.Tick()`, `Arena.Step()`, or `RivalBrain.Decide()`.
  - No breaking of existing unit tests or headless smoke test.

## 3. Approaches Considered
- **Option A (Selected): Lobby Toggle + In-Run Hotkey (<kbd>F6</kbd>) with HUD feedback.** Provides pre-game configuration and on-the-fly adjustment if a player finds themselves suddenly overwhelmed during a match.
- **Option B: Lobby Toggle Only.** Simpler, but lacks the flexibility to save a run in progress without restarting.

## 4. Architectural Implementation

### 4.1 Authoritative Simulation (`Game/Accretion.Core/`)
1. **`SimHost`**:
   - Add property `public bool AllowRivalMovement { get; set; } = true;`.
   - Propagate `AllowRivalMovement` to all active arenas when set or when new arenas spawn.
2. **`Arena`**:
   - Add property `public bool AllowRivalMovement { get; set; } = true;`.
   - In `ApplyMovement(int i, Singularity s, in InputCmd cmd)`:
     If `s.IsRival && !AllowRivalMovement`, set `at.Velocity = Vector2.Zero;`.
3. **`RivalBrain`**:
   - In `Decide(Arena arena, int myIdx)`:
     If `!arena.AllowRivalMovement`:
       - `cmd.Move = Vector2.Zero;`
       - `cmd.Buttons &= ~InputCmd.BtnMobility;` (prevent WarpBlink).
4. **Unit Tests (`Accretion.Tests/`)**:
   - Add unit test in `RpgTests.cs` verifying that with `AllowRivalMovement = false`, `RivalBrain.Decide` emits zero movement and `Arena.Step` keeps the rival attractor stationary.

### 4.2 Presentation Layer (`Game/src/`)
1. **`TitleAndLobbyOverlay`**:
   - Add toggle button `_rivalMoveToggleBtn` on `configRow` (next to AI Rivals and World Seed).
   - Label: `Rivals Move: ON` (accent green) $\leftrightarrow$ `Rivals Move: OFF (Stationary)` (accent amber/red).
   - Expose `public bool SelectedRivalMovement { get; private set; } = true;`.
   - Update `LaunchRunRequested` event to include `bool allowRivalMovement`.
2. **`GameRoot`**:
   - Store `public bool AllowRivalMovement { get; set; } = true;`.
   - In `StartNewRun(...)`, assign `_host.AllowRivalMovement = allowRivalMovement`.
   - In `HandleRunInput(InputEvent e)`:
     When <kbd>F6</kbd> is pressed, toggle `_host.AllowRivalMovement = !_host.AllowRivalMovement`, sync property, and show banner via `_hud.ShowWarning(_host.AllowRivalMovement ? "RIVAL MOVEMENT: ENABLED" : "RIVAL MOVEMENT: RESTRICTED (FROZEN)", 2.5);`.
