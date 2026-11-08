using System.IO;
using System.Threading.Tasks;
using Godot;
using Accretion.Core.Logging;
using Accretion.Core.Rpg;
using Accretion.Core.Physics;
using Accretion.Core.Save;
using Accretion.Core.Scale;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// Scene root: owns the local-host <see cref="SimHost"/> (same authoritative loop as online), drives it at the engine's 60 Hz
/// physics tick, translates ARPG point-and-click + QWERTY input into <see cref="InputCmd"/>s and feeds the render bridge.
/// </summary>
public partial class GameRoot : Node3D
{
    [Export] public ulong WorldSeed = 20261106UL;
    [Export] public int RivalCount = 3;
    [Export] public Archetype PlayerArchetype = Archetype.KerrVortex;
    [Export] public Vector3 CameraAnglesDeg = new(-40f, 45f, 0f);
    [Export] public float CameraFov = 35f;
    [Export] public Camera3D? CameraNode { get; set; }
    [Export] public ArenaView? ArenaNode { get; set; }
    [Export] public HudOverlay? HudNode { get; set; }

    private SimHost _host = null!;
    private const int PlayerId = 0;
    private Camera3D _cam = null!;
    private ArenaView _arena = null!;
    private HudOverlay _hud = null!;
    private ushort _draftPressed;
    private ushort _skillLatch;
    private float _camDistance = 520f; // doubled start height
    private float _zoom = 2f;          // doubled start height; mouse wheel adjusts
    private const float MinZoom = 0.5f, MaxZoom = 4f;
    private ConfirmationDialog _restartDialog = null!;
    private ConfirmationDialog _errorDialog = null!;
    private bool _deathPrompted;
    private bool _simFaulted;
    private int _lastSavedTier = 1;
    private bool _hasMoveTarget;
    private Vector2 _moveTarget;
    private int _moveTargetTier = -1;
    private bool _smoke;
    private int _smokeTicks;
    private long _gcStart;

    public override void _Ready()
    {
        CrashLogger.Install();
        _smoke = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--smoke") >= 0;
        _host = new SimHost(WorldSeed) { Mode = IntegratorMode.Pooled };
        _host.AddSingularity(PlayerArchetype, false);
        for (int i = 0; i < RivalCount; i++) _host.AddSingularity((Archetype)((i + 1) % 3), true);

        _cam = CameraNode ?? GetNode<Camera3D>("Camera3D");
        _cam.Fov = CameraFov;
        _cam.RotationDegrees = CameraAnglesDeg; // Diablo/PoE isometric angle (-40 pitch, 45 yaw)
        _arena = ArenaNode ?? GetNode<ArenaView>("Arena");
        _hud = HudNode ?? GetNode<HudOverlay>("Hud");
        _arena.Init(_host);
        _hud.Bind(_host, PlayerId);
        _hud.Camera = _cam;
        _arena.Capture();
        BuildRestartDialog();
        BuildErrorDialog();
        _gcStart = System.GC.GetAllocatedBytesForCurrentThread();
        CheckDocScreenshotMode();
    }

    // ------------------------------------------------------------ Onboarding docs screenshot capture

    /// <summary>Starts the onboarding screenshot suite when launched with <c>-- --capture-docs</c>.</summary>
    private void CheckDocScreenshotMode()
    {
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--capture-docs") >= 0)
            _ = RunOnboardingScreenshotSuiteAsync();
    }

    private async Task RunOnboardingScreenshotSuiteAsync()
    {
        // Resolve ../vault/Onboarding/assets/screenshots relative to Game/project.godot
        string gameDir = ProjectSettings.GlobalizePath("res://");
        string outDir = Path.GetFullPath(Path.Combine(gameDir, "..", "vault", "Onboarding", "assets", "screenshots"));
        Directory.CreateDirectory(outDir);
        GD.Print($"[DocsCapture] Saving onboarding screenshots to: {outDir}");

        // Let initial scene, MultiMeshBridge, and shaders warm up
        await WaitFramesAsync(15);

        // Checkpoint 1: Initial Tier 1 Spawn, Depth Grid, Accretion Disk & HUD Overlay
        await CaptureViewportPngAsync(Path.Combine(outDir, "step-01-tier1-initial-spawn.png"));

        // Checkpoint 2: 120 sim ticks (2 s at 60 Hz) of matter pull & lensing
        await WaitPhysicsTicksAsync(120);
        await CaptureViewportPngAsync(Path.Combine(outDir, "step-02-matter-pull-and-lensing.png"));

        // Checkpoint 3: non-pausing 3-card Mutation Draft HUD
        TriggerDebugDraftIfAvailable();
        await WaitFramesAsync(10);
        await CaptureViewportPngAsync(Path.Combine(outDir, "step-03-mutation-draft-hud.png"));

        // Checkpoint 4: Multi-Tier Parallax & Receding Depth Layer (ArenaView)
        TriggerDebugTierAscensionIfAvailable();
        await WaitFramesAsync(20);
        await CaptureViewportPngAsync(Path.Combine(outDir, "step-04-tier-ascension-parallax.png"));

        GD.Print("[DocsCapture] All 4 onboarding screenshots captured. Exiting.");
        GetTree().Quit(0);
    }

    private async Task CaptureViewportPngAsync(string fullPath)
    {
        // Wait until the RenderingServer has finished drawing all shader passes & HUD this frame
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

        using Image img = GetViewport().GetTexture().GetImage();
        Error err = img.SavePng(fullPath);
        GD.Print(err == Error.Ok
            ? $"[DocsCapture] Saved: {Path.GetFileName(fullPath)} ({img.GetWidth()}x{img.GetHeight()})"
            : $"[DocsCapture] ERROR saving {fullPath}: {err}");
    }

    private async Task WaitFramesAsync(int frameCount)
    {
        for (int i = 0; i < frameCount; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task WaitPhysicsTicksAsync(int tickCount)
    {
        for (int i = 0; i < tickCount; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    /// <summary>Grants exactly enough Dark Essence for the next level so the player's draft opens.</summary>
    private void TriggerDebugDraftIfAvailable()
    {
        var s = _host.Singularities[PlayerId];
        if (!s.Alive || s.DraftOpen) return;
        s.DarkEssence = System.Math.Max(s.DarkEssence, Defs.EssenceForLevel(s.Level + 1));
        s.AddEssence(0); // runs the level-up loop and opens the 3-card draft
    }

    /// <summary>
    /// Pushes the player's mass just past the next tier floor; the next <see cref="SimHost.Step"/> flags
    /// AscendPending and SimHost rebases the player into the next arena (position * 0.1, radius -> 1).
    /// </summary>
    private void TriggerDebugTierAscensionIfAvailable()
    {
        var s = _host.Singularities[PlayerId];
        if (!s.Alive || s.TierIndex >= ScaleTiers.MaxTier) return;
        s.Log10Mass = ScaleTiers.FloorLog10Mass(s.TierIndex + 1) + 0.05 * ScaleTiers.DecadesPerTier;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("draft_1")) _draftPressed |= InputCmd.BtnDraft1;
        else if (e.IsActionPressed("draft_2")) _draftPressed |= InputCmd.BtnDraft2;
        else if (e.IsActionPressed("draft_3")) _draftPressed |= InputCmd.BtnDraft3;
        else if (e.IsActionPressed("skill_mobility"))
        {
            _skillLatch |= InputCmd.BtnMobility;
            _hasMoveTarget = false;
        }
        else if (e.IsActionPressed("skill_primary")) _skillLatch |= InputCmd.BtnPrimary;
        else if (e.IsActionPressed("skill_offensive")) _skillLatch |= InputCmd.BtnOffensive;
        else if (e.IsActionPressed("skill_ultimate")) _skillLatch |= InputCmd.BtnUltimate;
        else if (e is InputEventMouseButton { Pressed: true } mb && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown))
        {
            float step = mb.ButtonIndex == MouseButton.WheelUp ? 0.9f : 1f / 0.9f;
            _zoom = Mathf.Clamp(_zoom * step, MinZoom, MaxZoom);
        }
        else if (e.IsActionPressed("move_click") && TryGetMouseWorldPos(out var hit))
        {
            _moveTarget = hit;
            _hasMoveTarget = true;
            _moveTargetTier = _host.Singularities[PlayerId].TierIndex;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_simFaulted) return;
        try
        {
            _arena.Capture();
            _host.SubmitInput(BuildInput());
            _draftPressed = 0;
            _host.Step();

            var s = _host.Singularities[PlayerId];
            if (!_smoke && s.Alive && s.TierIndex > _lastSavedTier)
            {
                _lastSavedTier = s.TierIndex;
                TrySaveSession();
            }

            if (_smoke && ++_smokeTicks >= 600)
            {
                GD.Print($"SMOKE OK ticks={_host.Tick} tier={s.TierIndex} mass={s.Log10Mass:0.000} level={s.Level} consumed={_host.Consumed[1].Count()}");
                GetTree().Quit(0);
            }
        }
        catch (System.Exception ex)
        {
            HandleTickException(ex);
        }
    }

    private void HandleTickException(System.Exception ex)
    {
        _simFaulted = true;
        SetPhysicsProcess(false);
        uint? tick = _host?.Tick;
        int? tier = (_host != null && _host.Singularities.Count > PlayerId)
            ? _host.Singularities[PlayerId].TierIndex
            : null;
        Log.Error("Sim", "Unhandled exception in physics tick; halting simulation.", ex, tick: tick, playerId: PlayerId, tier: tier);

        if (_smoke)
        {
            GetTree().Quit(1);
            return;
        }

        _errorDialog.DialogText =
            $"The simulation encountered a fatal error and has been stopped to prevent state corruption.\n\n" +
            $"Tick: {tick?.ToString() ?? "N/A"}  |  Tier: {tier?.ToString() ?? "N/A"}\n" +
            $"Error: {ex.GetType().Name}: {ex.Message}\n" +
            $"Log: {CrashLogger.LogPath}";
        _errorDialog.PopupCentered();
    }

    /// <summary>Saves the active session with bounded retries; shows a player warning on the HUD if all retries fail.</summary>
    public bool TrySaveSession(int slot = 0, string? overridePath = null)
    {
        uint? tick = _host?.Tick;
        int? tier = (_host != null && _host.Singularities.Count > PlayerId)
            ? _host.Singularities[PlayerId].TierIndex
            : null;
        try
        {
            if (_host == null) return false;
            string savePath = overridePath ?? Path.Combine(ProjectSettings.GlobalizePath("user://saves"), $"session_slot_{slot}.sav");
            var data = SessionSerializer.Capture(_host);
            byte[] encoded = SaveCodec.Encode(data);
            if (!SaveStore.TryWriteAtomic(savePath, encoded, out string? error, SaveStore.DefaultMaxRetries, retryDelayMs: 20, log: Log.Current))
            {
                string msg = $"Failed to save session (slot {slot}): {error}";
                Log.Warn("Save", msg, tick: tick, playerId: PlayerId, tier: tier);
                _hud?.ShowSaveWarning(msg);
                return false;
            }
            Log.Info("Save", $"Saved session to '{savePath}'.", tick: tick, playerId: PlayerId, tier: tier);
            return true;
        }
        catch (System.Exception ex)
        {
            string msg = $"Failed to save session (slot {slot}): {ex.Message}";
            Log.Error("Save", msg, ex, tick: tick, playerId: PlayerId, tier: tier);
            _hud?.ShowSaveWarning(msg);
            return false;
        }
    }

    private InputCmd BuildInput()
    {
        var cmd = new InputCmd { Tick = _host.Tick, PlayerId = PlayerId };
        if (_smoke)
        {
            float t = _host.Tick * 0.02f;
            cmd.Move = new System.Numerics.Vector2(Mathf.Cos(t), Mathf.Sin(t));
            cmd.Aim = cmd.Move;
            cmd.Buttons = (ushort)(InputCmd.BtnPrimary | (_host.Tick % 90 == 0 ? InputCmd.BtnMobility : 0) | _draftPressed | InputCmd.BtnDraft1);
            return cmd;
        }

        var s = _host.Singularities[PlayerId];
        if (_moveTargetTier != s.TierIndex) _hasMoveTarget = false;

        bool holdingClick = Input.IsActionPressed("move_click") || Input.IsMouseButtonPressed(MouseButton.Left);
        if (holdingClick && TryGetMouseWorldPos(out var cursorHit))
        {
            _moveTarget = cursorHit;
            _hasMoveTarget = true;
            _moveTargetTier = s.TierIndex;
        }

        float camYawRad = Mathf.DegToRad(_cam.RotationDegrees.Y);
        Vector2 joyMove = Input.GetVector("move_left", "move_right", "move_up", "move_down");
        Vector2 mv = Vector2.Zero;
        if (joyMove.LengthSquared() > 0.04f)
        {
            _hasMoveTarget = false;
            mv = joyMove.Rotated(-camYawRad);
        }
        else if (_hasMoveTarget)
        {
            var (arena, idx) = _host.SlotOf(PlayerId);
            var p = arena.World.Attractors[idx].Position;
            Vector2 toTarget = new(_moveTarget.X - p.X, _moveTarget.Y - p.Y);
            float dist = toTarget.Length();
            if (holdingClick)
            {
                mv = dist > 1e-3f ? (toTarget / dist) * Mathf.Clamp(dist / 8f, 0f, 1f) : Vector2.Zero;
            }
            else if (dist <= 6f)
            {
                _hasMoveTarget = false;
            }
            else
            {
                mv = (toTarget / dist) * Mathf.Clamp(dist / 20f, 0f, 1f);
            }
        }

        cmd.Move = new System.Numerics.Vector2(mv.X, mv.Y);
        Vector2 stick = Input.GetVector("aim_left", "aim_right", "aim_up", "aim_down");
        Vector2 aim = stick.LengthSquared() >= 0.09f ? stick.Rotated(-camYawRad) : MouseAim();
        if (aim.LengthSquared() < 1e-4f) aim = mv;
        cmd.Aim = new System.Numerics.Vector2(aim.X, aim.Y);

        ushort b = (ushort)(_draftPressed | _skillLatch);
        _skillLatch = 0;
        if (Input.IsActionPressed("skill_mobility")) b |= InputCmd.BtnMobility;
        if (Input.IsActionPressed("skill_primary")) b |= InputCmd.BtnPrimary;
        if (Input.IsActionPressed("skill_offensive")) b |= InputCmd.BtnOffensive;
        if (Input.IsActionPressed("skill_ultimate")) b |= InputCmd.BtnUltimate;
        if ((b & InputCmd.BtnMobility) != 0 && !holdingClick)
        {
            _hasMoveTarget = false;
        }
        cmd.Buttons = b;
        return cmd;
    }

    /// <summary>Intersects the mouse ray with the Y=0 XZ gameplay plane.</summary>
    private bool TryGetMouseWorldPos(out Vector2 worldXz)
    {
        var mp = GetViewport().GetMousePosition();
        var from = _cam.ProjectRayOrigin(mp);
        var dir = _cam.ProjectRayNormal(mp);
        if (Mathf.Abs(dir.Y) < 1e-4f) { worldXz = Vector2.Zero; return false; }
        float t = -from.Y / dir.Y;
        if (t < 0f) { worldXz = Vector2.Zero; return false; }
        var hit = from + dir * t;
        worldXz = new Vector2(hit.X, hit.Z);
        return true;
    }

    /// <summary>Projects the mouse onto the XZ gameplay plane and returns the direction from the player.</summary>
    private Vector2 MouseAim()
    {
        if (!TryGetMouseWorldPos(out var hit)) return Vector2.Zero;
        var (arena, idx) = _host.SlotOf(PlayerId);
        var p = arena.World.Attractors[idx].Position;
        return new Vector2(hit.X - p.X, hit.Y - p.Y);
    }

    public override void _Process(double delta)
    {
        if (_simFaulted) return;
        float alpha = (float)Engine.GetPhysicsInterpolationFraction();
        var focus = _arena.GetFocus(PlayerId, alpha, out int tier);
        _arena.Refresh(tier, alpha);

        // Camera zoom follows the normalized singularity radius [1,10] along the isometric view vector.
        var s = _host.Singularities[PlayerId];
        float targetDist = (220f + 42f * s.Stats.Radius) * _zoom;
        _camDistance = Mathf.Lerp(_camDistance, targetDist, 1f - Mathf.Exp(-3f * (float)delta));
        _cam.GlobalPosition = focus + _cam.GlobalBasis.Z * _camDistance;

        if (!_smoke && !s.Alive && !_deathPrompted)
        {
            _deathPrompted = true;
            _restartDialog.PopupCentered();
        }
    }

    private void BuildRestartDialog()
    {
        _restartDialog = new ConfirmationDialog
        {
            Title = "Singularity Consumed",
            DialogText = "Your singularity has been consumed.\nRestart the game?",
            OkButtonText = "Restart",
            CancelButtonText = "Stay",
            Exclusive = true,
        };
        _restartDialog.Confirmed += () => GetTree().ReloadCurrentScene();
        _restartDialog.Canceled += () => { };
        AddChild(_restartDialog);
    }

    private void BuildErrorDialog()
    {
        _errorDialog = new ConfirmationDialog
        {
            Title = "Simulation Halted — Error",
            DialogText = "An unexpected simulation error occurred.",
            OkButtonText = "Restart",
            CancelButtonText = "Close",
            Exclusive = true,
        };
        _errorDialog.Confirmed += () => GetTree().ReloadCurrentScene();
        _errorDialog.Canceled += () => { };
        AddChild(_errorDialog);
    }
}
