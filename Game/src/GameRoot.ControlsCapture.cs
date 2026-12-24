using System.IO;
using System.Threading.Tasks;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Save;
using Accretion.Core.Sim;
using Accretion.Game.States;
using Godot;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// <c>--capture-controls</c> plays with real mouse and key events: walks, attacks, changes a skill and a key, takes an upgrade
/// card and goes through the Escape menu. It fails if anything does not react, and takes pictures unless headless.
/// </summary>
public partial class GameRoot
{
    private static bool CapturingControls => System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--capture-controls") >= 0;

    private bool TryRunControlsCommandLine()
    {
        if (!CapturingControls) return false;
        _ = RunCaptureAsync(CaptureControlsAsync);
        return true;
    }

    private async Task CaptureControlsAsync(string outDir)
    {
        GetWindow().Size = new Vector2I(1920, 1080); // A headless window starts tiny.
        _fsm.TransitionTo<InRunState>();
        await WaitFramesAsync(30);
        var s = _host.Singularities[PlayerId];
        var world = PlayerArena.World;
        NumVec2 Here() => world.Attractors[_host.SlotOf(PlayerId).Item2].Position;

        // One click on the ground, button released, walks there.
        NumVec2 goal = Here() + new NumVec2(120f, 0f);
        await MouseAsync(ScreenOf(goal), MouseButton.Left, true);
        await MouseAsync(ScreenOf(goal), MouseButton.Left, false);
        Check(_clicks.IsWalking, "a click on the ground starts a walk");
        await PictureAsync(outDir, "controls_01_walking");
        for (int i = 0; i < 180 && _clicks.IsWalking; i++) await WaitFramesAsync(1);
        Check(NumVec2.Distance(Here(), goal) < 30f, $"the walk arrives ({NumVec2.Distance(Here(), goal):0} away)");

        // A click on an enemy out of reach walks up to it and lashes.
        int enemy = -1;
        for (int i = 0; i < world.BodyCount && enemy < 0; i++)
            if (ClickCommander.IsEnemy(world, i, world.Attractors[0].PullThreshold) && world.Bodies[i].ArmorPlates > 0 && System.MathF.Abs(world.Bodies[i].Position.X) < 300f) enemy = i;
        NumVec2 beside = world.Bodies[enemy].Position + new NumVec2(-165f, 0f);
        _host.Place(PlayerId, 1, beside);
        await WaitFramesAsync(5);
        Vector2 at = Vector2.Zero;
        Check(_area1Hud.EnemyAt(PlayerArena, at = ScreenOf(world.Bodies[enemy].Position), world.Bodies[enemy].Position) >= 0, "the enemy is found under the cursor");
        await MouseAsync(at, null, false);
        await WaitFramesAsync(2);
        await PictureAsync(outDir, "controls_02_enemy_under_cursor");
        at = ScreenOf(world.Bodies[enemy].Position);
        await MouseAsync(at, MouseButton.Left, true);
        await MouseAsync(at, MouseButton.Left, false);
        bool lashed = false;
        for (int i = 0; i < 240 && !lashed; i++) { await WaitFramesAsync(1); lashed = s.LashCooldownTicks > 0; }
        Check(lashed, "a click on an enemy lashes it");

        // Skill bar: put the Quasar Lance on the middle button, then change that slot's key to F.
        await ClickAsync(_area1Hud.SlotRect(2).GetCenter());
        Check(IsPickingSkill, "a click on a skill slot opens its choices");
        uint before = _host.Tick;
        await WaitFramesAsync(20);
        Check(_host.Tick == before, "the game waits meanwhile");
        await PictureAsync(outDir, "controls_03_skill_choice");
        await PressAsync("Quasar Lance");
        Check(!IsPickingSkill && Settings.Controls.ActionOf(2) == SlotAction.Quasar, "the choice is taken");
        await ClickAsync(ScreenOf(Here() + new NumVec2(60f, 0f)), MouseButton.Middle);
        await WaitFramesAsync(3);
        Check(s.Cooldowns[3] > 0, "the middle button casts the Quasar Lance");
        await ClickAsync(_area1Hud.SlotRect(2).GetCenter());
        await PressAsync("Middle Click");
        await KeyAsync(Key.F);
        Check(IsPickingSkill && Settings.Controls.KeyOf(2) == (int)Key.F, "a pressed key becomes the slot's key");
        await KeyAsync(Key.Escape);
        Check(!IsPickingSkill && !_runPaused, "Escape closes the choices");
        s.Cooldowns[3] = 0;
        await KeyAsync(Key.F);
        await WaitFramesAsync(3);
        Check(s.Cooldowns[3] > 0, "the new key casts it");

        // A skill pressed in the instant before the choices or the codex open must not fire when they close.
        s.Cooldowns[1] = 0;
        at = _area1Hud.SlotRect(2).GetCenter();
        await MouseAsync(at, null, false);
        PressKey(Key.Q, true);
        PressMouse(at, MouseButton.Left, true);
        await WaitFramesAsync(2);
        PressMouse(at, MouseButton.Left, false);
        PressKey(Key.Q, false);
        await WaitFramesAsync(2);
        Check(IsPickingSkill && s.Cooldowns[1] == 0, "the choices open before the skill is cast");
        await KeyAsync(Key.Escape);
        await WaitFramesAsync(5);
        Check(!IsPickingSkill && s.Cooldowns[1] == 0, "closing the choices casts nothing");
        PressKey(Key.Q, true);
        await KeyAsync(Key.Tab);
        PressKey(Key.Q, false);
        Check(_codex.Visible && s.Cooldowns[1] == 0, "the codex opens before the skill is cast");
        await WaitFramesAsync(2);
        _codex.HideCodex();
        await WaitFramesAsync(5);
        Check(s.Cooldowns[1] == 0, "closing the codex casts nothing");

        // An upgrade card can be clicked.
        s.AddEssence(Defs.EssenceForLevel(s.Level + 1));
        await WaitFramesAsync(3);
        int cards = s.MutationCount;
        Vector2 card = new(GetViewport().GetVisibleRect().Size.X * 0.5f, 0f);
        for (float y = 0f; y < 1080f && _area1Hud.DraftCardAt(card) != 1; y += 10f) card.Y = y;
        await ClickAsync(card);
        await WaitFramesAsync(3);
        Check(s.MutationCount == cards + 1, "a click takes an upgrade card");

        // Escape menu.
        await KeyAsync(Key.Escape);
        Check(_runPaused, "Escape opens the menu");
        before = _host.Tick;
        await WaitFramesAsync(20);
        Check(_host.Tick == before, "the menu stops the game");
        await PictureAsync(outDir, "controls_04_menu");
        await PressAsync("Options");
        await PictureAsync(outDir, "controls_05_options");
        await PressAsync("Keyboard: WASD to move, click to attack");
        Check(Settings.Controls.ActionOf(0) == SlotAction.Lash, "the keyboard layout puts the lash on left click");
        await PressAsync("Mouse: click to move and attack");
        Check(Settings.Controls.ActionOf(0) == SlotAction.MoveAttack && Settings.Controls.KeyOf(2) == -(int)MouseButton.Middle, "the mouse layout is back");
        await KeyAsync(Key.Escape);
        Check(_runPaused && _pauseOverlay!.Visible, "Escape goes from options to the menu");
        await PressAsync("Restart Run");
        Check(_pauseOverlay!.Question.Contains("not saved"), "without a save the menu promises nothing");
        await KeyAsync(Key.Escape);
        await KeyAsync(Key.Escape);
        await KeyAsync(Key.Escape);
        await PressAsync("Exit Game");
        await PictureAsync(outDir, "controls_06_exit_question");
        await KeyAsync(Key.Escape);
        Check(_runPaused && _pauseOverlay!.Visible, "Escape drops the question");
        await KeyAsync(Key.Escape);
        Check(!_runPaused, "Escape resumes");
        before = _host.Tick;
        await WaitFramesAsync(20);
        Check(_host.Tick > before, "the game goes on");

        // A skill key held through the rift must not cast on arrival. Letting go and pressing again casts once.
        BreakAllBioAnchorsAndOpenSanctum(PlayerArena);
        for (int i = 0; i < world.BodyCount; i++)
            if (world.Bodies[i].Class == BodyClass.Apex) world.Bodies[i].Alive = 0;
        _host.Place(PlayerId, 1, new NumVec2(415f, 24f));
        await WaitFramesAsync(20);
        PressKey(Key.Q, true);
        await WaitFramesAsync(3);
        Check(s.Cooldowns[1] > 0, "a held key casts its skill");
        // Arriving in Area 2 writes a real save, to a file of its own.
        _campaignSaveForChecks = Path.Combine(ProjectSettings.GlobalizePath("user://saves_check"), "campaign.sav");
        _campaignCheckpointActive = true;
        _host.Place(PlayerId, 1, new NumVec2(446f, 18f));
        for (int i = 0; i < 60 && !IsCrossing; i++) await WaitFramesAsync(1);
        Check(IsCrossing, "the fall into Area 2 starts");
        while (IsCrossing) await WaitFramesAsync(1);
        s.Cooldowns[1] = 0;
        await WaitFramesAsync(30);
        Check(s.TierIndex == 2 && s.Cooldowns[1] == 0, "a key held through the fall does not cast on arrival");
        PressKey(Key.Q, false);
        await WaitFramesAsync(5);
        Check(s.Cooldowns[1] == 0, "letting go does not cast either");
        PressKey(Key.Q, true);
        int casts = 0, last = 0;
        for (int i = 0; i < 30; i++)
        {
            await WaitFramesAsync(1);
            if (s.Cooldowns[1] > last) casts++;
            last = s.Cooldowns[1];
        }
        PressKey(Key.Q, false);
        Check(casts == 1, $"a new press casts once ({casts})");

        await CheckSaveQuestionsAsync();

        const string file = "user://settings_check.cfg";
        var saved = new PlayerSettings(file);
        saved.SetSound(0.35f, true);
        saved.Controls.Assign(6, SlotAction.MoveAttack);
        saved.Controls.SetKey(6, (int)Key.G);
        var loaded = new PlayerSettings(file);
        DirAccess.RemoveAbsolute(file);
        Check(loaded.Muted && Mathf.IsEqualApprox(loaded.Volume, 0.35f) && loaded.Controls.KeyOf(6) == (int)Key.G && loaded.Controls.ActionOf(6) == SlotAction.MoveAttack, "settings are still there after a restart");
        GD.Print("CONTROLS OK");
    }

    /// <summary>The menu's questions against real saves, good and failed. Starts with a save at Area 2.</summary>
    private async Task CheckSaveQuestionsAsync()
    {
        string save = _campaignSaveForChecks!, folder = Path.GetDirectoryName(save)!;
        async Task Says(string button, string expected, bool unsaved, string what)
        {
            await KeyAsync(Key.Escape);
            await PressAsync(button);
            string question = _pauseOverlay!.Question;
            Check(question.Contains(expected) && question.Contains("not saved") == unsaved, what);
            await KeyAsync(Key.Escape);
            await KeyAsync(Key.Escape);
        }
        void Restart() => StartNewRun(PlayerArchetype, 0, WorldSeed, false, AllowRivalMovement, _host.Ruleset);
        try
        {
            await Says("Exit Game", "back to the start of Area 2", unsaved: false, "leaving says where Continue goes");
            await Says("Restart Run", "replaces your save at the start of Area 2", unsaved: false, "restarting warns that it replaces the save");

            // The save breaks while the menu is open, on the way back from the options.
            byte[] good = File.ReadAllBytes(save), broken = (byte[])good.Clone();
            broken[^1] ^= 0xFF;
            await KeyAsync(Key.Escape);
            await PressAsync("Options");
            File.WriteAllBytes(save, broken);
            await KeyAsync(Key.Escape);
            await PressAsync("Exit Game");
            Check(!_pauseOverlay!.Question.Contains("Area") && _pauseOverlay.Question.Contains("not saved"), "a save that broke during the run is not promised");
            Check(System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(save), broken), "the menu leaves the broken file alone");
            await KeyAsync(Key.Escape);
            await KeyAsync(Key.Escape);

            // A second copy of the game saves its own run in the same area.
            var other = SaveCodec.DecodeSession(good);
            other.Tick += 60;
            byte[] others = SaveCodec.Encode(other);
            File.WriteAllBytes(save, others);
            await Says("Exit Game", "still have an earlier save at the start of Area 2", unsaved: true, "another run's save in the same area is not taken for this run's");
            Check(System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(save), others), "the menu leaves the other run's save alone");

            // Only the backup is left, as after a crash in the middle of a write. Continue would load it.
            File.Delete(save);
            File.WriteAllBytes(save + ".bak", good);
            await Says("Exit Game", "back to the start of Area 2", unsaved: false, "this run's save is recognized in the backup");
            File.WriteAllBytes(save, good);

            Directory.CreateDirectory(save + ".tmp"); // A folder in its place blocks the write and leaves the old save alone.
            Restart();
            await WaitFramesAsync(5);
            await Says("Restart Run", "replaces your earlier save at the start of Area 2", unsaved: true, "a failed write still warns about the older save");
            await Says("Exit Game", "still have an earlier save at the start of Area 2", unsaved: true, "leaving an unsaved run names the older save");
            RetireCampaignCheckpoint();
            Check(CheckCampaignSave() == (2, false), "a save that could not be removed after a win is still known");

            Directory.Delete(save + ".tmp");
            Restart();
            await WaitFramesAsync(5);
            await Says("Restart Run", "back to the start of Area 1", unsaved: false, "a good write replaces the older save");
            RetireCampaignCheckpoint();
            Check(CheckCampaignSave() == (0, false), "a win removes the save");
        }
        finally
        {
            _campaignSaveForChecks = null;
            _campaignCheckpointActive = false;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new System.InvalidOperationException("Failed: " + what);
        GD.Print("CONTROLS PASS " + what);
    }

    private Vector2 ScreenOf(NumVec2 p) => _cam.UnprojectPosition(new Vector3(p.X, PlayerArena.World.SampleElevation(p), p.Y) * IsometricStadiumRenderer.SimToWorldScale);

    private async Task MouseAsync(Vector2 at, MouseButton? button, bool down)
    {
        GetViewport().WarpMouse(at);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        await WaitFramesAsync(1);
        if (button is { } b) PressMouse(at, b, down);
        await WaitFramesAsync(2);
    }

    private static void PressMouse(Vector2 at, MouseButton button, bool down) =>
        Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = down });

    private async Task ClickAsync(Vector2 at, MouseButton button = MouseButton.Left)
    {
        await MouseAsync(at, button, true);
        await MouseAsync(at, button, false);
    }

    private static void PressKey(Key key, bool down) => Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });

    private async Task KeyAsync(Key key)
    {
        PressKey(key, true);
        await WaitFramesAsync(2);
        PressKey(key, false);
        await WaitFramesAsync(2);
    }

    private Task PictureAsync(string outDir, string name) =>
        DisplayServer.GetName() == "headless" ? Task.CompletedTask : CaptureViewportPngAsync(Path.Combine(outDir, name + ".png"));
}
