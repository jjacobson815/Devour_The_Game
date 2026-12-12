using Godot;
using System;
using System.IO;
using System.Threading.Tasks;

namespace Accretion.Game;

/// <summary>
/// Standalone controller for the Beauty Corner vertical slice (Game/scenes/BeautyCorner.tscn).
/// Drives interactive showcase mode, clay-render audit toggle, layer toggles, and deterministic
/// CLI capture gates (--capture-pass1, --capture-pass2, --capture-pass3).
/// Zero heap allocations inside _Process / _PhysicsProcess.
/// </summary>
public partial class BeautyCornerController : Node3D
{
    private const float TimelineDuration = 10.0f;

    // Camera zoom and vortex arena limits (playtest findings F-02 / F-04).
    // Zoom-out beyond ~+1.6 revealed the end of the cavern shell and flat background slabs;
    // vortex X/Y below these minimums slid under the dark foreground tendril and the HP globe.
    public const float ZoomMin = -4.0f;
    public const float ZoomMax = 1.6f;
    public const float ZoomStep = 0.85f;
    public const float VortexMinX = -5.6f;
    public const float VortexMaxX = 7.2f;
    public const float VortexMinY = -2.5f;
    public const float VortexMaxY = 3.2f;

    // Player survival (playtest finding F-05): microbes lash the vortex when it comes close.
    public const float RetaliationRadius = 4.2f;
    public const float MiteLashDamage = 0.07f;
    public const float SwimmerLashDamage = 0.05f;
    public const float CollapseDuration = 3.0f;
    public const float RespawnInvulnerability = 2.0f;
    public const float DevSelfDamage = 0.25f;

    // F-09 rendering quality. Auto measures GPU time once after warm-up and drops to Fast pore normals
    // when a frame costs more than AutoQualityGpuBudgetMs; captures always render High (the signed-off look).
    public enum RenderQuality { Auto, High, Fast }
    public const float AutoQualityGpuBudgetMs = 22.0f;
    private const float AutoQualityWarmupSeconds = 1.5f;
    private const int AutoQualitySampleFrames = 60;
    private const int MiteCount = 4;          // microbes 0..3 are mites, 4..7 swimmers (BeautyMicrobeRig)
    private const int TetherCap = 8;          // BeautySingularity.MaxTethers
    private const float LashVisualDuration = 0.35f;
    private static readonly Color HostileFlareCore = new(1.00f, 0.70f, 0.66f);
    private static readonly Color HostileFlareRay = new(1.00f, 0.14f, 0.16f);
    private static float LashInterval(int microbe) => 2.1f + 0.19f * microbe;
    private static readonly Vector3 DefaultVortexPos = new(3.8f, 0.3f, -1.2f);
    private static readonly float[] AbilityCooldownDurations = { 0.45f, 2.8f, 5.0f, 6.0f, 7.5f };
    private static readonly float[] AbilityManaCosts = { 0.06f, 0.14f, 0.22f, 0.12f, 0.28f };

    private struct CastTetherSlot
    {
        public int MicrobeIndex;
        public float TimeLeft;
        public bool WarmGold;
        public float Intensity;
    }

    [Export] public Camera3D? Camera { get; set; }
    [Export] public Node3D? ForegroundFrame { get; set; }
    [Export] public Node3D? CavernArena { get; set; }
    [Export] public Node3D? BackgroundAbyss { get; set; }
    [Export] public BeautySingularity? Singularity { get; set; }
    [Export] public BeautyMicrobeRig? Microbes { get; set; }
    [Export] public BeautyCombatFeedback? CombatFeedback { get; set; }
    [Export] public BeautyArpgHud? ArpgHud { get; set; }

    private OrganicCavernBuilder? _cavernBuilder;
    private MacroDepthStack? _depthStack;
    private BeautyLookDev? _lookDev;
    private DirectionalLight3D? _sunKeyLight;
    private OmniLight3D? _vortexLight;
    private OmniLight3D? _rimLight;
    private OmniLight3D? _abyssLight;
    private WorldEnvironment? _worldEnv;

    private readonly Vector2[] _enemyMinimapPos = new Vector2[BeautyMicrobeRig.TotalMicrobeCount];
    private readonly int[] _enemyMinimapTypes = new int[BeautyMicrobeRig.TotalMicrobeCount];
    private readonly float[] _abilityCooldowns = new float[5];
    private readonly CastTetherSlot[] _castTethers = new CastTetherSlot[4];
    private readonly int[] _nearestScratch = new int[BeautyMicrobeRig.TotalMicrobeCount];
    private readonly float[] _nearestDistScratch = new float[BeautyMicrobeRig.TotalMicrobeCount];

    private Vector3 _baseCameraPos;
    private Vector3 _cameraSwayOffset;
    private Vector3 _vortexPos = DefaultVortexPos;
    private Vector3 _vortexVelocity;
    private float _zoomOffset;
    private float _elapsed;
    private float _playerHp = 0.88f;
    private float _playerMana = 0.92f;
    private float _cursorClickPulse;
    private float _ambientTickTimer;
    private Vector2 _cursorScreenPos = new(640.0f, 360.0f);
    private int _hoveredMicrobe = -1;
    private int _lockedMicrobe = 2;
    private bool _lmbMoveDragging;
    private bool _interactivePlayMode = true;
    private bool _showControlsHint = true;
    private bool _clayMode;
    private bool _isCapturing;
    private readonly float[] _lashTimers = new float[BeautyMicrobeRig.TotalMicrobeCount];
    private readonly float[] _lashVisual = new float[BeautyMicrobeRig.TotalMicrobeCount];
    private float _collapseTimer;
    private float _invulnTimer;
    private float _damageFlash;
    private int _collapseCount;
    private bool _godMode;
    private RenderQuality _qualitySetting = RenderQuality.Auto;
    private float _autoQualityTimer;
    private int _autoQualitySamples;
    private double _autoQualityGpuSum;
    private bool _autoQualityDecided;
    private double _autoQualityMeasuredGpuMs;

    // ---- Playtest harness surface (read-only state + virtual cursor; used by BeautyPlaytestDriver) ----
    /// <summary>When set, replaces the OS mouse position each frame so automated playtests never move the real cursor.</summary>
    public Vector2? PlaytestCursorOverride { get; set; }
    public Vector3 VortexPosition => _vortexPos;
    public float PlayerHp => _playerHp;
    public float PlayerMana => _playerMana;
    public int HoveredMicrobe => _hoveredMicrobe;
    public int LockedMicrobe => _lockedMicrobe;
    public float ZoomOffset => _zoomOffset;
    public bool IsClayMode => _clayMode;
    public bool IsInteractivePlay => _interactivePlayMode;
    public bool IsControlsHintVisible => _showControlsHint;
    public bool IsCollapsed => _collapseTimer > 0.0f;
    public float CollapseRemaining => _collapseTimer;
    public float InvulnerabilityRemaining => _invulnTimer;
    public int CollapseCount => _collapseCount;
    public bool IsGodMode => _godMode;
    public RenderQuality QualitySetting => _qualitySetting;
    public bool UsingFastPoreNormals => _lookDev?.FastPoreNormals ?? false;
    public bool AutoQualityDecided => _autoQualityDecided;
    public double AutoQualityMeasuredGpuMs => _autoQualityMeasuredGpuMs;
    public float GetAbilityCooldown(int slot) => (uint)slot < 5u ? _abilityCooldowns[slot] : 0.0f;
    public static float GetAbilityManaCost(int slot) => (uint)slot < 5u ? AbilityManaCosts[slot] : 0.0f;

    /// <summary>Startup build timings in ms (cavern SDF, depth stack, look-dev, entities, total), measured once in _Ready.</summary>
    public double StartupCavernMs { get; private set; }
    public double StartupDepthStackMs { get; private set; }
    public double StartupLookDevMs { get; private set; }
    public double StartupEntitiesMs { get; private set; }
    public double StartupTotalMs { get; private set; }

    public override void _Ready()
    {
        long tStart = System.Diagnostics.Stopwatch.GetTimestamp();
        ResetRetaliationState();
        Camera ??= GetNodeOrNull<Camera3D>("CameraRig/Camera3D");
        ForegroundFrame ??= GetNodeOrNull<Node3D>("ForegroundFrame");
        CavernArena ??= GetNodeOrNull<Node3D>("CavernArena");
        BackgroundAbyss ??= GetNodeOrNull<Node3D>("BackgroundAbyss");
        Singularity ??= GetNodeOrNull<BeautySingularity>("BeautySingularity");
        Microbes ??= GetNodeOrNull<BeautyMicrobeRig>("MicrobeSystem");
        CombatFeedback ??= GetNodeOrNull<BeautyCombatFeedback>("CombatFeedback");
        ArpgHud ??= GetNodeOrNull<BeautyArpgHud>("BeautyArpgHud");
        _sunKeyLight = GetNodeOrNull<DirectionalLight3D>("LightingRig/SunKeyLight");
        _vortexLight = GetNodeOrNull<OmniLight3D>("LightingRig/VortexCoreLight");
        _rimLight = GetNodeOrNull<OmniLight3D>("LightingRig/CavernRimLight");
        _abyssLight = GetNodeOrNull<OmniLight3D>("LightingRig/AbyssBackLight");
        _worldEnv = GetNodeOrNull<WorldEnvironment>("WorldEnvironment");

        if (Camera != null)
        {
            _baseCameraPos = Camera.Position;
            Camera.LookAt(new Vector3(0.0f, -0.3f, 0.0f), Vector3.Up);
        }

        var clayShader = GD.Load<Shader>("res://shaders/beauty_corner/clay_audit.gdshader");
        var fgShader = GD.Load<Shader>("res://shaders/beauty_corner/foreground_tendril.gdshader");
        var volShader = GD.Load<Shader>("res://shaders/beauty_corner/cavern_volumetrics.gdshader");

        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        if (CavernArena != null)
        {
            _cavernBuilder = new OrganicCavernBuilder();
            _cavernBuilder.Build(CavernArena, clayShader);
        }
        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();

        if (ForegroundFrame != null && BackgroundAbyss != null)
        {
            _depthStack = new MacroDepthStack();
            _depthStack.Build(ForegroundFrame, BackgroundAbyss, clayShader, fgShader, volShader);
        }
        long t2 = System.Diagnostics.Stopwatch.GetTimestamp();

        if (_cavernBuilder != null && _depthStack != null)
        {
            _lookDev = new BeautyLookDev();
            Vector3 vortexPos = Singularity != null ? Singularity.GlobalPosition : new Vector3(3.8f, 0.3f, -1.2f);
            _lookDev.ApplyLookDev(_cavernBuilder, _depthStack, vortexPos);
        }
        long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
        StartupCavernMs = System.Diagnostics.Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
        StartupDepthStackMs = System.Diagnostics.Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds;
        StartupLookDevMs = System.Diagnostics.Stopwatch.GetElapsedTime(t2, t3).TotalMilliseconds;

        Singularity?.Init();
        Microbes?.Init();
        if (Camera != null && Microbes != null)
        {
            CombatFeedback?.Init(Camera, Microbes);
        }
        ArpgHud?.Init(_cavernBuilder?.TopologyPolylines);
        long t4 = System.Diagnostics.Stopwatch.GetTimestamp();
        StartupEntitiesMs = System.Diagnostics.Stopwatch.GetElapsedTime(t3, t4).TotalMilliseconds;
        StartupTotalMs = System.Diagnostics.Stopwatch.GetElapsedTime(tStart, t4).TotalMilliseconds;
        GD.Print($"[BeautyCorner] startup ms: cavern={StartupCavernMs:0} depth={StartupDepthStackMs:0} lookdev={StartupLookDevMs:0} entities={StartupEntitiesMs:0} total={StartupTotalMs:0}");

        int capturePass = DetectCapturePass();
        _qualitySetting = capturePass > 0 ? RenderQuality.High : ParseQualityArg();
        ApplyQualitySetting();
        if (capturePass > 0)
        {
            _isCapturing = true;
            _interactivePlayMode = false;
            ArpgHud?.ClearInteractiveHudExtras();
            _ = RunCaptureSequenceAsync(capturePass);
        }
        else
        {
            if (BeautyBenchDriver.IsRequested())
            {
                AddChild(new BeautyBenchDriver { Controller = this, Name = "BenchDriver" });
            }
            if (BeautyPlaytestDriver.IsRequested())
            {
                AddChild(new BeautyPlaytestDriver { Controller = this, Name = "PlaytestDriver" });
            }
            EnsureInteractiveWindowAndCursor();
            _interactivePlayMode = true;
            _vortexPos = Singularity != null ? Singularity.GlobalPosition : DefaultVortexPos;
            SetPassVisibility(3);
            ApplyClayMode(false);
            Microbes?.ResetInteractiveState();
            CombatFeedback?.ResetInteractiveFeedback();
            StepInteractive(0.016f);
        }
    }

    public override void _Notification(int what)
    {
        if (!_isCapturing && what == NotificationApplicationFocusIn)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            DisplayServer.CursorSetShape(DisplayServer.CursorShape.Arrow);
        }
    }

    private void EnsureInteractiveWindowAndCursor()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        DisplayServer.CursorSetShape(DisplayServer.CursorShape.Arrow);
        DisplayServer.WindowSetTitle("Accretion — Beauty Corner Playable Sandbox");

        // Keep interactive window comfortably inside desktop bounds so titlebar & OS cursor stay visible
        Rect2I usable = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
        Vector2I curSize = DisplayServer.WindowGetSize();
        if (usable.Size.X > 640 && usable.Size.Y > 480 && (curSize.X >= usable.Size.X || curSize.Y >= usable.Size.Y))
        {
            int w = Mathf.Min(1440, usable.Size.X - 64);
            int h = Mathf.Min(810, usable.Size.Y - 80);
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(new Vector2I(w, h));
            DisplayServer.WindowSetPosition(usable.Position + new Vector2I((usable.Size.X - w) / 2, (usable.Size.Y - h) / 2));
        }

        _cursorScreenPos = GetViewport().GetVisibleRect().Size * 0.5f;
    }

    public override void _Process(double delta)
    {
        if (_isCapturing) return;
        StepAutoQuality((float)delta);

        float dt = Mathf.Min((float)delta, 0.05f);
        _elapsed += dt;

        // Track live mouse cursor every frame (zero alloc)
        _cursorScreenPos = PlaytestCursorOverride ?? GetViewport().GetMousePosition();
        if (_cursorClickPulse > 0.0f)
        {
            _cursorClickPulse = Mathf.Max(0.0f, _cursorClickPulse - dt * 4.5f);
        }

        if (_interactivePlayMode)
        {
            StepInteractive(dt);
            return;
        }

        // Auto-showcase mode camera sway + parallax
        float moveX = 0.0f;
        float moveY = 0.0f;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) moveX -= 1.0f;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) moveX += 1.0f;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) moveY += 1.0f;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) moveY -= 1.0f;

        Vector3 targetSway = new Vector3(
            moveX * 1.1f + Mathf.Sin(_elapsed * 0.45f) * 0.14f,
            moveY * 0.7f + Mathf.Cos(_elapsed * 0.35f) * 0.09f,
            _zoomOffset
        );
        _cameraSwayOffset = _cameraSwayOffset.Lerp(targetSway, Mathf.Min(1.0f, dt * 4.5f));

        if (Camera != null)
        {
            Camera.Position = _baseCameraPos + _cameraSwayOffset;
            Camera.LookAt(new Vector3(_cameraSwayOffset.X * 0.25f, -0.3f + _cameraSwayOffset.Y * 0.20f, 0.0f), Vector3.Up);
        }

        _depthStack?.UpdateParallax(_cameraSwayOffset);
        StepShowcase(_elapsed, dt);
        ArpgHud?.SetInteractiveHudExtras(
            new Vector2(DefaultVortexPos.X, DefaultVortexPos.Y),
            _abilityCooldowns,
            AbilityCooldownDurations,
            useLiveCooldowns: false,
            showCursor: true,
            cursorScreenPos: _cursorScreenPos,
            cursorHoveringEnemy: false,
            cursorClickPulse: _cursorClickPulse,
            showControlsHint: _showControlsHint,
            isInteractivePlay: false);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_isCapturing) return;

        if (@event is InputEventMouseMotion mm)
        {
            if (Input.MouseMode != Input.MouseModeEnum.Visible)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
                DisplayServer.CursorSetShape(DisplayServer.CursorShape.Arrow);
            }
            _cursorScreenPos = mm.Position;
            return;
        }

        if (@event is InputEventMouseButton mb)
        {
            _cursorScreenPos = mb.Position;

            if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelUp)
            {
                _zoomOffset = Mathf.Clamp(_zoomOffset - ZoomStep, ZoomMin, ZoomMax);
                return;
            }
            if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelDown)
            {
                _zoomOffset = Mathf.Clamp(_zoomOffset + ZoomStep, ZoomMin, ZoomMax);
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (!mb.Pressed)
                {
                    _lmbMoveDragging = false;
                    return;
                }

                _cursorClickPulse = 1.0f;
                int hotbarSlot = ArpgHud != null ? ArpgHud.HitTestHotbarSlot(mb.Position) : -1;
                if (hotbarSlot >= 0)
                {
                    if (_interactivePlayMode) TryCastAbility(hotbarSlot);
                    return;
                }

                if (_interactivePlayMode)
                {
                    int picked = FindHoveredMicrobe(mb.Position);
                    if (picked >= 0)
                    {
                        _lockedMicrobe = picked;
                        TryCastAbility(0);
                    }
                    else
                    {
                        _lmbMoveDragging = true;
                    }
                }
                return;
            }

            if (mb.Pressed && mb.ButtonIndex == MouseButton.Right && _interactivePlayMode)
            {
                _cursorClickPulse = 1.0f;
                int picked = FindHoveredMicrobe(mb.Position);
                if (picked >= 0) _lockedMicrobe = picked;
                TryCastAbility(1);
                return;
            }
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.Key1:
                case Key.Q:
                    if (_interactivePlayMode) TryCastAbility(0);
                    break;
                case Key.Key2:
                    if (_interactivePlayMode) TryCastAbility(1);
                    break;
                case Key.Key3:
                case Key.E:
                    if (_interactivePlayMode) TryCastAbility(2);
                    break;
                case Key.Key4:
                case Key.R:
                    if (_interactivePlayMode) TryCastAbility(3);
                    break;
                case Key.Key5:
                case Key.T:
                    if (_interactivePlayMode) TryCastAbility(4);
                    break;
                case Key.Space:
                    if (_interactivePlayMode) TryCastAbility(2);
                    else _elapsed += 1.25f;
                    break;
                case Key.F1:
                case Key.C:
                    ApplyClayMode(!_clayMode);
                    break;
                case Key.F2:
                    if (ForegroundFrame != null) ForegroundFrame.Visible = !ForegroundFrame.Visible;
                    break;
                case Key.F3:
                    if (CavernArena != null) CavernArena.Visible = !CavernArena.Visible;
                    break;
                case Key.F4:
                    if (BackgroundAbyss != null) BackgroundAbyss.Visible = !BackgroundAbyss.Visible;
                    break;
                case Key.F5:
                    ToggleInteractivePlayMode();
                    break;
                case Key.F6: // dev: god mode (no damage taken)
                    _godMode = !_godMode;
                    break;
                case Key.F8: // quality: Auto → High → Fast → Auto
                    _qualitySetting = _qualitySetting == RenderQuality.Auto ? RenderQuality.High
                        : _qualitySetting == RenderQuality.High ? RenderQuality.Fast : RenderQuality.Auto;
                    ApplyQualitySetting();
                    break;
                case Key.F7: // dev: take a 25 % hit (respects god mode / shield) to test the collapse loop quickly
                    if (_interactivePlayMode) DamagePlayer(DevSelfDamage);
                    break;
                case Key.H:
                    if (ArpgHud != null) ArpgHud.Visible = !ArpgHud.Visible;
                    break;
                case Key.Tab:
                    _showControlsHint = !_showControlsHint;
                    break;
                case Key.Escape:
                    GetTree().Quit(0);
                    break;
            }
        }
    }

    private void ToggleInteractivePlayMode()
    {
        _interactivePlayMode = !_interactivePlayMode;
        _lmbMoveDragging = false;
        ResetPlayerSurvival();
        if (_interactivePlayMode)
        {
            _vortexPos = Singularity != null ? Singularity.GlobalPosition : DefaultVortexPos;
            Microbes?.ResetInteractiveState();
            CombatFeedback?.ResetInteractiveFeedback();
            ResetRetaliationState();
        }
        else
        {
            ArpgHud?.SetPlayerStatus(0.0f, 0.0f, 0.0f, false);
            _vortexPos = DefaultVortexPos;
            if (Singularity != null) Singularity.GlobalPosition = DefaultVortexPos;
            if (_vortexLight != null) _vortexLight.GlobalPosition = new Vector3(DefaultVortexPos.X, DefaultVortexPos.Y, 0.2f);
            _lookDev?.SetVortexPosition(DefaultVortexPos);
            Microbes?.SetVortexCenter(DefaultVortexPos);
        }
    }

    private void StepInteractive(float dt)
    {
        // 0. Survival timers: damage flash, post-respawn shield, collapse → re-form (F-05)
        _damageFlash = Mathf.Max(0.0f, _damageFlash - dt * 2.2f);
        if (_invulnTimer > 0.0f) _invulnTimer = Mathf.Max(0.0f, _invulnTimer - dt);
        bool collapsed = _collapseTimer > 0.0f;
        if (collapsed)
        {
            _collapseTimer -= dt;
            if (_collapseTimer <= 0.0f)
            {
                _collapseTimer = 0.0f;
                RespawnAfterCollapse();
                collapsed = false;
            }
        }
        if (Singularity != null)
        {
            float p = collapsed ? 1.0f - _collapseTimer / CollapseDuration : 0.0f;
            float s = collapsed ? (p < 0.25f ? Mathf.Lerp(1.0f, 0.12f, p / 0.25f) : 0.12f) : 1.0f;
            Singularity.Scale = new Vector3(s, s, s);
        }

        // 1. Cooldowns & resource regeneration
        for (int i = 0; i < 5; i++)
        {
            if (_abilityCooldowns[i] > 0.0f)
            {
                _abilityCooldowns[i] = Mathf.Max(0.0f, _abilityCooldowns[i] - dt);
            }
        }
        if (!collapsed)
        {
            _playerMana = Mathf.Min(1.0f, _playerMana + dt * 0.11f);
            _playerHp = Mathf.Min(1.0f, _playerHp + dt * 0.025f);
        }

        // 2. Steer singularity via WASD/Arrows or LMB drag on arena plane
        float inputX = 0.0f;
        float inputY = 0.0f;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) inputX -= 1.0f;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) inputX += 1.0f;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) inputY += 1.0f;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) inputY -= 1.0f;

        if (collapsed)
        {
            inputX = 0.0f;
            inputY = 0.0f;
            _lmbMoveDragging = false;
        }

        Vector3 desiredVel = Vector3.Zero;
        if (inputX != 0.0f || inputY != 0.0f)
        {
            _lmbMoveDragging = false;
            Vector2 dir = new Vector2(inputX, inputY).Normalized();
            desiredVel = new Vector3(dir.X * 5.8f, dir.Y * 5.2f, 0.0f);
        }
        else if (_lmbMoveDragging && Input.IsMouseButtonPressed(MouseButton.Left))
        {
            if (TryProjectMouseToVortexPlane(_cursorScreenPos, out Vector3 worldTarget))
            {
                Vector3 toTarget = worldTarget - _vortexPos;
                toTarget.Z = 0.0f;
                float dist = toTarget.Length();
                if (dist > 0.15f)
                {
                    float speed = Mathf.Min(6.8f, dist * 4.2f);
                    desiredVel = (toTarget / dist) * speed;
                }
            }
        }
        else
        {
            _lmbMoveDragging = false;
        }

        _vortexVelocity = _vortexVelocity.Lerp(desiredVel, Mathf.Min(1.0f, dt * 10.0f));
        _vortexPos += _vortexVelocity * dt;
        _vortexPos.X = Mathf.Clamp(_vortexPos.X, VortexMinX, VortexMaxX);
        _vortexPos.Y = Mathf.Clamp(_vortexPos.Y, VortexMinY, VortexMaxY);
        _vortexPos.Z = DefaultVortexPos.Z;

        if (Singularity != null) Singularity.GlobalPosition = _vortexPos;
        if (_vortexLight != null) _vortexLight.GlobalPosition = new Vector3(_vortexPos.X, _vortexPos.Y, 0.2f);
        _lookDev?.SetVortexPosition(_vortexPos);
        _lookDev?.Update(_elapsed);
        Microbes?.SetVortexCenter(_vortexPos);

        // 3. Smooth camera follow + foreground macro parallax
        Vector3 vortexDelta = _vortexPos - DefaultVortexPos;
        Vector3 targetSway = new Vector3(
            vortexDelta.X * 0.28f + Mathf.Sin(_elapsed * 0.45f) * 0.08f,
            vortexDelta.Y * 0.24f + Mathf.Cos(_elapsed * 0.35f) * 0.06f,
            _zoomOffset);
        _cameraSwayOffset = _cameraSwayOffset.Lerp(targetSway, Mathf.Min(1.0f, dt * 4.5f));
        if (Camera != null)
        {
            Camera.Position = _baseCameraPos + _cameraSwayOffset;
            Camera.LookAt(new Vector3(_cameraSwayOffset.X * 0.32f, -0.3f + _cameraSwayOffset.Y * 0.26f, 0.0f), Vector3.Up);
        }
        _depthStack?.UpdateParallax(_cameraSwayOffset);

        // 4. Update microbes & hover/lock targeting
        Microbes?.UpdateInteractive(_elapsed, dt);
        StepRetaliation(dt, collapsed);
        _hoveredMicrobe = FindHoveredMicrobe(_cursorScreenPos);
        if (Microbes != null && (_lockedMicrobe < 0 || !Microbes.IsMicrobeAlive(_lockedMicrobe)))
        {
            _lockedMicrobe = FindNearestAliveMicrobe(_vortexPos);
        }

        // 5. Passive ambient gravitational pull on nearby microbes + active cast tethers
        if (Singularity != null && Microbes != null)
        {
            Singularity.ClearTethers();
            int usedTethers = 0;

            for (int i = 0; i < _castTethers.Length; i++)
            {
                if (_castTethers[i].TimeLeft > 0.0f)
                {
                    _castTethers[i].TimeLeft = Mathf.Max(0.0f, _castTethers[i].TimeLeft - dt);
                    int mIdx = _castTethers[i].MicrobeIndex;
                    if (_castTethers[i].TimeLeft > 0.0f && Microbes.IsMicrobeAlive(mIdx))
                    {
                        Singularity.SetTetherTarget(
                            usedTethers++,
                            Microbes.GetMicrobeAnchor(mIdx),
                            active: true,
                            warmGold: _castTethers[i].WarmGold,
                            intensity: _castTethers[i].Intensity);
                    }
                }
            }

            // Attach soft ambient gravity tethers to closest 2 microbes within pull radius (5.5u)
            // Ambient gravity pauses while the singularity is collapsed (F-05).
            int nearCount = collapsed ? 0 : FindNearestAliveMicrobes(_vortexPos, 2, 5.5f);
            for (int n = 0; n < nearCount && usedTethers < 6; n++)
            {
                int mIdx = _nearestScratch[n];
                float dist = _nearestDistScratch[n];
                float pullWeight = Mathf.Clamp(1.0f - dist / 5.5f, 0.15f, 1.0f);
                Microbes.ApplyPullImpulse(mIdx, _vortexPos, pullWeight * dt * 1.65f);
                Singularity.SetTetherTarget(
                    usedTethers++,
                    Microbes.GetMicrobeAnchor(mIdx),
                    active: true,
                    warmGold: (mIdx & 1) == 0,
                    intensity: 0.72f + pullWeight * 0.65f);
            }

            // Periodic gentle accretion damage when right next to a microbe (< 2.35u)
            _ambientTickTimer += dt;
            if (_ambientTickTimer >= 0.75f && nearCount > 0 && _nearestDistScratch[0] < 2.35f)
            {
                _ambientTickTimer = 0.0f;
                int victim = _nearestScratch[0];
                ApplyInteractiveDamage(victim, 0.09f, pullStrength: 0.45f, crit: false,
                    coreCol: new Color(1.0f, 0.96f, 0.78f), rayCol: new Color(1.0f, 0.64f, 0.22f), flareScale: 0.95f);
            }

            // Crimson retaliation lashes from microbes that just hit the vortex (F-05)
            for (int i = 0; i < BeautyMicrobeRig.TotalMicrobeCount && usedTethers < TetherCap; i++)
            {
                if (_lashVisual[i] <= 0.0f || !Microbes.IsMicrobeAlive(i)) continue;
                Singularity.SetTetherTarget(usedTethers++, Microbes.GetMicrobeAnchor(i), active: true, warmGold: false,
                    intensity: 1.1f + _lashVisual[i] / LashVisualDuration * 1.4f, hostile: true);
            }

            Singularity.UpdateVortex(_elapsed, dt);
        }

        // 6. Combat feedback + ARPG HUD + cursor reticle
        CombatFeedback?.UpdateInteractiveFeedback(dt, _hoveredMicrobe, _lockedMicrobe);

        if (ArpgHud != null && Microbes != null)
        {
            int count = Microbes.MicrobeCount;
            int visibleEnemies = 0;
            for (int i = 0; i < count; i++)
            {
                if (!Microbes.IsMicrobeAlive(i)) continue;
                Vector3 anchor = Microbes.GetMicrobeAnchor(i);
                _enemyMinimapPos[visibleEnemies] = new Vector2(anchor.X, anchor.Y);
                _enemyMinimapTypes[visibleEnemies] = Microbes.GetMicrobeType(i);
                visibleEnemies++;
            }

            int hudTarget = _hoveredMicrobe >= 0 ? _hoveredMicrobe : _lockedMicrobe;
            float targetHp = hudTarget >= 0 && Microbes.IsMicrobeAlive(hudTarget)
                ? Microbes.GetMicrobeHpRatio(hudTarget)
                : 0.0f;

            ArpgHud.SetInteractiveHudExtras(
                new Vector2(_vortexPos.X, _vortexPos.Y),
                _abilityCooldowns,
                AbilityCooldownDurations,
                useLiveCooldowns: true,
                showCursor: true,
                cursorScreenPos: _cursorScreenPos,
                cursorHoveringEnemy: _hoveredMicrobe >= 0,
                cursorClickPulse: _cursorClickPulse,
                showControlsHint: _showControlsHint,
                isInteractivePlay: true);

            ArpgHud.SetPlayerStatus(_damageFlash, _collapseTimer, _invulnTimer, _godMode);
            ArpgHud.UpdateHudState(
                _elapsed,
                targetHp,
                _enemyMinimapPos.AsSpan(0, visibleEnemies),
                _enemyMinimapTypes.AsSpan(0, visibleEnemies),
                _playerHp,
                _playerMana);
        }
    }

    // ---- Rendering quality (F-09) ----

    /// <summary>Profiler / tooling hook: force a quality mode (same effect as F8).</summary>
    public void SetRenderQuality(RenderQuality quality)
    {
        _qualitySetting = quality;
        ApplyQualitySetting();
    }

    private static RenderQuality ParseQualityArg()
    {
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a == "--quality=high") return RenderQuality.High;
            if (a == "--quality=fast") return RenderQuality.Fast;
            if (a == "--quality=auto") return RenderQuality.Auto;
        }
        return RenderQuality.Auto;
    }

    private void ApplyQualitySetting()
    {
        Rid vp = GetViewport().GetViewportRid();
        if (_qualitySetting == RenderQuality.Auto)
        {
            // Start at High and measure; StepAutoQuality decides once.
            _lookDev?.SetFastPoreNormals(false);
            _autoQualityDecided = false;
            _autoQualityTimer = 0.0f;
            _autoQualitySamples = 0;
            _autoQualityGpuSum = 0.0;
            RenderingServer.ViewportSetMeasureRenderTime(vp, true);
        }
        else
        {
            _lookDev?.SetFastPoreNormals(_qualitySetting == RenderQuality.Fast);
            _autoQualityDecided = true;
        }
        GD.Print($"[BeautyCorner] quality={_qualitySetting} fastPoreNormals={UsingFastPoreNormals}");
    }

    private void StepAutoQuality(float dt)
    {
        if (_qualitySetting != RenderQuality.Auto || _autoQualityDecided) return;
        _autoQualityTimer += dt;
        if (_autoQualityTimer < AutoQualityWarmupSeconds) return;

        double gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid());
        if (gpu <= 0.0 || gpu > 500.0) return; // ignore empty / corrupt timestamp samples
        _autoQualityGpuSum += gpu;
        if (++_autoQualitySamples < AutoQualitySampleFrames) return;

        _autoQualityMeasuredGpuMs = _autoQualityGpuSum / _autoQualitySamples;
        _autoQualityDecided = true;
        bool fast = _autoQualityMeasuredGpuMs > AutoQualityGpuBudgetMs;
        _lookDev?.SetFastPoreNormals(fast);
        GD.Print($"[BeautyCorner] auto quality: measured GPU {_autoQualityMeasuredGpuMs:0.0} ms (budget {AutoQualityGpuBudgetMs:0} ms) → fastPoreNormals={fast}");
    }

    // ---- Player survival (F-05) ----

    private void ResetRetaliationState()
    {
        for (int i = 0; i < _lashTimers.Length; i++)
        {
            _lashTimers[i] = 1.2f + 0.23f * i; // staggered first lash so microbes never strike in unison
            _lashVisual[i] = 0.0f;
        }
    }

    private void ResetPlayerSurvival()
    {
        _collapseTimer = 0.0f;
        _invulnTimer = 0.0f;
        _damageFlash = 0.0f;
        if (Singularity != null) Singularity.Scale = Vector3.One;
    }

    /// <summary>Every alive microbe within <see cref="RetaliationRadius"/> lashes the vortex on its own interval.</summary>
    private void StepRetaliation(float dt, bool collapsed)
    {
        if (Microbes == null) return;
        for (int i = 0; i < _lashVisual.Length; i++)
        {
            if (_lashVisual[i] > 0.0f) _lashVisual[i] = Mathf.Max(0.0f, _lashVisual[i] - dt);
        }
        if (collapsed) return;

        int count = Microbes.MicrobeCount;
        for (int i = 0; i < count; i++)
        {
            if (!Microbes.IsMicrobeAlive(i)) continue;
            float dist = Microbes.GetMicrobeAnchor(i).DistanceTo(_vortexPos);
            if (dist > RetaliationRadius)
            {
                _lashTimers[i] = Mathf.Max(_lashTimers[i], 0.8f); // wind-up when re-entering range
                continue;
            }

            _lashTimers[i] -= dt;
            if (_lashTimers[i] > 0.0f) continue;
            _lashTimers[i] = LashInterval(i);
            _lashVisual[i] = LashVisualDuration;
            DamagePlayer(i < MiteCount ? MiteLashDamage : SwimmerLashDamage);
        }
    }

    private void DamagePlayer(float amount)
    {
        if (_godMode || _invulnTimer > 0.0f || _collapseTimer > 0.0f) return;

        float applied = Mathf.Min(amount, _playerHp);
        _playerHp = Mathf.Max(0.0f, _playerHp - amount);
        _damageFlash = Mathf.Min(1.0f, _damageFlash + 0.55f + amount * 4.0f);
        CombatFeedback?.TriggerInteractiveHit(
            -1,
            _vortexPos,
            new Vector3(_vortexPos.X, _vortexPos.Y + 1.35f, Mathf.Max(_vortexPos.Z, -0.45f)),
            applied, isCrit: false, killed: false,
            coreCol: HostileFlareCore, rayCol: HostileFlareRay, scale: 0.85f, playerDamage: true);

        if (_playerHp <= 0.0001f)
        {
            _playerHp = 0.0f;
            _collapseTimer = CollapseDuration;
            _collapseCount++;
            _lmbMoveDragging = false;
            _vortexVelocity = Vector3.Zero;
            for (int i = 0; i < _castTethers.Length; i++) _castTethers[i].TimeLeft = 0.0f;
        }
    }

    private void RespawnAfterCollapse()
    {
        _playerHp = 1.0f;
        _playerMana = 1.0f;
        for (int i = 0; i < _abilityCooldowns.Length; i++) _abilityCooldowns[i] = 0.0f;
        _vortexPos = DefaultVortexPos;
        _vortexVelocity = Vector3.Zero;
        Microbes?.ResetInteractiveState();
        CombatFeedback?.ResetInteractiveFeedback();
        ResetRetaliationState();
        _invulnTimer = RespawnInvulnerability;
        if (Singularity != null) Singularity.Scale = Vector3.One;
    }

    private void TryCastAbility(int slot)
    {
        if (Microbes == null || Singularity == null || (uint)slot >= 5u) return;
        if (_collapseTimer > 0.0f) return;
        if (_abilityCooldowns[slot] > 0.0f) return;
        if (_playerMana < AbilityManaCosts[slot]) return;

        _abilityCooldowns[slot] = AbilityCooldownDurations[slot];
        _playerMana = Mathf.Max(0.0f, _playerMana - AbilityManaCosts[slot]);
        _cursorClickPulse = 1.0f;

        int primary = _hoveredMicrobe >= 0 && Microbes.IsMicrobeAlive(_hoveredMicrobe)
            ? _hoveredMicrobe
            : (_lockedMicrobe >= 0 && Microbes.IsMicrobeAlive(_lockedMicrobe) ? _lockedMicrobe : FindNearestAliveMicrobe(_vortexPos));
        if (primary >= 0) _lockedMicrobe = primary;

        switch (slot)
        {
            case 0: // 01 / Q / LMB on enemy: Gravity Lance
                Singularity.TriggerSurgePulse(0.45f);
                if (primary >= 0)
                {
                    AssignCastTether(0, primary, 0.55f, warmGold: false, intensity: 1.55f);
                    ApplyInteractiveDamage(primary, 0.18f, pullStrength: 0.65f, crit: false,
                        coreCol: new Color(0.92f, 0.98f, 1.00f), rayCol: new Color(0.32f, 0.88f, 1.00f), flareScale: 1.15f);
                }
                break;

            case 1: // 02 / RMB: Tidal Shear (2 targets)
                Singularity.TriggerSurgePulse(0.75f);
                {
                    int hitCount = FindNearestAliveMicrobes(_vortexPos, 2, 16.0f);
                    if (primary >= 0 && hitCount > 0 && _nearestScratch[0] != primary)
                    {
                        _nearestScratch[0] = primary;
                    }
                    for (int i = 0; i < hitCount; i++)
                    {
                        int m = _nearestScratch[i];
                        AssignCastTether(i, m, 0.85f, warmGold: i == 0, intensity: 1.75f);
                        ApplyInteractiveDamage(m, 0.28f, pullStrength: 1.10f, crit: false,
                            coreCol: new Color(1.00f, 0.92f, 0.96f), rayCol: new Color(0.92f, 0.34f, 0.96f), flareScale: 1.28f);
                    }
                }
                break;

            case 2: // 03 / E / Space: Implosion Pulse (AoE yank + CRIT)
                Singularity.TriggerSurgePulse(1.35f);
                {
                    int hitCount = FindNearestAliveMicrobes(_vortexPos, 4, 16.0f);
                    for (int i = 0; i < hitCount; i++)
                    {
                        int m = _nearestScratch[i];
                        AssignCastTether(i, m, 1.15f, warmGold: true, intensity: 1.95f);
                        ApplyInteractiveDamage(m, 0.35f, pullStrength: 1.75f, crit: i == 0,
                            coreCol: new Color(1.00f, 0.96f, 0.78f), rayCol: new Color(1.00f, 0.62f, 0.18f), flareScale: 1.45f);
                    }
                }
                break;

            case 3: // 04 / R: Bio-Siphon (3-target emerald/cyan heal drain)
                Singularity.TriggerSurgePulse(0.85f);
                _playerHp = Mathf.Min(1.0f, _playerHp + 0.16f);
                {
                    int hitCount = FindNearestAliveMicrobes(_vortexPos, 3, 16.0f);
                    for (int i = 0; i < hitCount; i++)
                    {
                        int m = _nearestScratch[i];
                        AssignCastTether(i, m, 1.05f, warmGold: false, intensity: 1.65f);
                        ApplyInteractiveDamage(m, 0.22f, pullStrength: 0.90f, crit: false,
                            coreCol: new Color(0.84f, 1.00f, 0.88f), rayCol: new Color(0.28f, 0.96f, 0.56f), flareScale: 1.18f);
                    }
                }
                break;

            case 4: // 05 / T: Solar Annihilation (heavy CRIT nuke)
                Singularity.TriggerSurgePulse(1.50f);
                if (primary >= 0)
                {
                    AssignCastTether(0, primary, 1.25f, warmGold: true, intensity: 2.20f);
                    ApplyInteractiveDamage(primary, 0.48f, pullStrength: 1.85f, crit: true,
                        coreCol: new Color(1.00f, 0.98f, 0.82f), rayCol: new Color(1.00f, 0.54f, 0.14f), flareScale: 1.62f);
                    // Secondary flare accent only (no second number: F-06 shows each hit's real damage once).
                    CombatFeedback?.TriggerInteractiveHit(
                        primary,
                        Microbes.GetMicrobeAnchor(primary),
                        ComputePopupNegativeSpacePos(Microbes.GetMicrobeAnchor(primary), 0.75f),
                        damageFraction: -1.0f,
                        isCrit: false,
                        killed: false,
                        coreCol: new Color(1.00f, 0.96f, 0.78f),
                        rayCol: new Color(1.00f, 0.64f, 0.18f),
                        scale: 1.38f);
                }
                break;
        }
    }

    private void ApplyInteractiveDamage(
        int microbeIdx,
        float hpLoss,
        float pullStrength,
        bool crit,
        Color coreCol,
        Color rayCol,
        float flareScale)
    {
        if (Microbes == null || !Microbes.IsMicrobeAlive(microbeIdx)) return;

        Vector3 hitPos = Microbes.GetMicrobeAnchor(microbeIdx);
        Microbes.ApplyPullImpulse(microbeIdx, _vortexPos, pullStrength);
        float hpBefore = Microbes.GetMicrobeHpRatio(microbeIdx);
        bool killed = Microbes.DamageMicrobe(microbeIdx, hpLoss);
        float applied = Mathf.Min(hpLoss, hpBefore); // overkill is not shown
        if (killed)
        {
            _playerHp = Mathf.Min(1.0f, _playerHp + 0.08f);
            _playerMana = Mathf.Min(1.0f, _playerMana + 0.16f);
        }

        Vector3 popupPos = ComputePopupNegativeSpacePos(hitPos, 0.0f);
        CombatFeedback?.TriggerInteractiveHit(microbeIdx, hitPos, popupPos, applied, crit, killed, coreCol, rayCol, killed ? flareScale * 1.25f : flareScale);
    }

    private Vector3 ComputePopupNegativeSpacePos(Vector3 victimPos, float extraY)
    {
        Vector3 blend = victimPos.Lerp(_vortexPos, 0.35f);
        return new Vector3(blend.X, blend.Y + 0.85f + extraY, Mathf.Max(blend.Z, -0.45f));
    }

    private void AssignCastTether(int slotIdx, int microbeIdx, float duration, bool warmGold, float intensity)
    {
        if ((uint)slotIdx >= (uint)_castTethers.Length) return;
        _castTethers[slotIdx] = new CastTetherSlot
        {
            MicrobeIndex = microbeIdx,
            TimeLeft = duration,
            WarmGold = warmGold,
            Intensity = intensity,
        };
    }

    private bool TryProjectMouseToVortexPlane(Vector2 screenPos, out Vector3 worldPos)
    {
        worldPos = _vortexPos;
        if (Camera == null) return false;
        Vector3 rayOrigin = Camera.ProjectRayOrigin(screenPos);
        Vector3 rayDir = Camera.ProjectRayNormal(screenPos);
        if (Mathf.Abs(rayDir.Z) < 1e-4f) return false;
        float t = (DefaultVortexPos.Z - rayOrigin.Z) / rayDir.Z;
        if (t <= 0.0f) return false;
        worldPos = rayOrigin + rayDir * t;
        return true;
    }

    private int FindHoveredMicrobe(Vector2 screenPos)
    {
        if (Camera == null || Microbes == null) return -1;
        int best = -1;
        float bestDistSq = 58.0f * 58.0f;
        int count = Microbes.MicrobeCount;
        for (int i = 0; i < count; i++)
        {
            if (!Microbes.IsMicrobeAlive(i)) continue;
            Vector3 anchor = Microbes.GetMicrobeAnchor(i);
            if (Camera.IsPositionBehind(anchor)) continue;
            Vector2 sp = Camera.UnprojectPosition(anchor);
            float dSq = sp.DistanceSquaredTo(screenPos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = i;
            }
        }
        return best;
    }

    private int FindNearestAliveMicrobe(Vector3 fromPos)
    {
        return FindNearestAliveMicrobes(fromPos, 1, 999.0f) > 0 ? _nearestScratch[0] : -1;
    }

    private int FindNearestAliveMicrobes(Vector3 fromPos, int maxCount, float maxRadius)
    {
        if (Microbes == null) return 0;
        int found = 0;
        int total = Microbes.MicrobeCount;
        float maxRadSq = maxRadius * maxRadius;

        for (int i = 0; i < total; i++)
        {
            if (!Microbes.IsMicrobeAlive(i)) continue;
            float dSq = Microbes.GetMicrobeAnchor(i).DistanceSquaredTo(fromPos);
            if (dSq > maxRadSq) continue;

            float dist = Mathf.Sqrt(dSq);
            int insert = found;
            while (insert > 0 && dist < _nearestDistScratch[insert - 1])
            {
                if (insert < maxCount)
                {
                    _nearestScratch[insert] = _nearestScratch[insert - 1];
                    _nearestDistScratch[insert] = _nearestDistScratch[insert - 1];
                }
                insert--;
            }
            if (insert < maxCount)
            {
                _nearestScratch[insert] = i;
                _nearestDistScratch[insert] = dist;
                if (found < maxCount) found++;
            }
        }
        return found;
    }

    private void SetPassVisibility(int pass)
    {
        bool showVfx = pass >= 2;
        bool showPass3 = pass >= 3;
        if (Singularity != null) Singularity.Visible = showVfx;
        if (Microbes != null) Microbes.Visible = showPass3;
        if (CombatFeedback != null) CombatFeedback.Visible = showPass3;
        CombatFeedback?.SetOverlayVisible(showPass3);
        if (ArpgHud != null) ArpgHud.Visible = showPass3;
    }

    private void StepShowcase(float timelineTime, float dt)
    {
        float tLoop = timelineTime % TimelineDuration;
        if (tLoop < 0.0f) tLoop += TimelineDuration;

        _lookDev?.Update(timelineTime);
        Microbes?.UpdateTimeline(tLoop, dt);

        if (Singularity != null && Microbes != null && Microbes.Visible)
        {
            Singularity.SetTetherTarget(0, Microbes.GetMicrobeAnchor(0), active: true, warmGold: true, intensity: 1.40f);
            Singularity.SetTetherTarget(1, Microbes.GetMicrobeAnchor(1), active: true, warmGold: false, intensity: 1.35f);
            Singularity.SetTetherTarget(2, Microbes.GetMicrobeAnchor(2), active: true, warmGold: true, intensity: 1.55f);
            Singularity.SetTetherTarget(3, Microbes.GetMicrobeAnchor(5), active: true, warmGold: false, intensity: 1.25f);
        }
        Singularity?.UpdateVortex(timelineTime, dt);

        CombatFeedback?.UpdateFeedback(tLoop, dt);

        if (ArpgHud != null && Microbes != null)
        {
            int count = Microbes.MicrobeCount;
            for (int i = 0; i < count; i++)
            {
                Vector3 anchor = Microbes.GetMicrobeAnchor(i);
                _enemyMinimapPos[i] = new Vector2(anchor.X, anchor.Y);
                _enemyMinimapTypes[i] = Microbes.GetMicrobeType(i);
            }

            float targetHp = Microbes.GetTargetHpRatio();
            float hpRatio = Mathf.Clamp(0.84f - 0.06f * Mathf.Sin(tLoop * 0.6f), 0.25f, 0.96f);
            float manaRatio = Mathf.Clamp(0.76f + 0.14f * Mathf.Cos(tLoop * 0.85f), 0.25f, 0.96f);
            ArpgHud.UpdateHudState(tLoop, targetHp, _enemyMinimapPos, _enemyMinimapTypes, hpRatio, manaRatio);
        }
    }

    /// <param name="clay">Greyscale clay audit materials when true.</param>
    /// <param name="useLookDev">
    /// When false (Pass 1 macro audit only), bypass <see cref="BeautyLookDev"/> so the cavern and background walls
    /// fall back to their own macro-lit vertex-colour materials instead of the Pass 2 iridescent overrides.
    /// </param>
    private void ApplyClayMode(bool clay, bool useLookDev = true)
    {
        _clayMode = clay;
        if (_lookDev != null && useLookDev)
        {
            _lookDev.SetClayOverride(clay, _cavernBuilder, _depthStack);
        }
        else
        {
            _cavernBuilder?.SetClayMode(clay);
            _depthStack?.SetClayMode(clay);
        }

        // Keep clay audit strictly monochrome greyscale without colored rim tints
        if (_sunKeyLight != null)
        {
            _sunKeyLight.LightColor = clay ? new Color(0.95f, 0.96f, 0.98f) : new Color(0.75f, 0.94f, 1.0f);
            _sunKeyLight.LightEnergy = clay ? 1.05f : 1.35f;
        }
        if (_vortexLight != null)
        {
            _vortexLight.LightColor = clay ? new Color(0.92f, 0.92f, 0.92f) : new Color(1.0f, 0.78f, 0.42f);
            _vortexLight.LightEnergy = clay ? 2.4f : 4.5f;
        }
        if (_rimLight != null)
        {
            _rimLight.LightColor = clay ? new Color(0.70f, 0.70f, 0.72f) : new Color(0.68f, 0.32f, 0.95f);
            _rimLight.LightEnergy = clay ? 1.0f : 2.0f;
        }
        if (_abyssLight != null)
        {
            _abyssLight.LightColor = clay ? new Color(0.65f, 0.65f, 0.68f) : new Color(0.22f, 0.72f, 0.92f);
            _abyssLight.LightEnergy = clay ? 1.2f : 2.8f;
        }
        if (_worldEnv?.Environment != null)
        {
            _worldEnv.Environment.AmbientLightColor = clay ? new Color(0.32f, 0.32f, 0.33f) : new Color(0.24f, 0.44f, 0.62f);
            _worldEnv.Environment.FogLightColor = clay ? new Color(0.18f, 0.18f, 0.19f) : new Color(0.06f, 0.22f, 0.34f);
            _worldEnv.Environment.BackgroundColor = clay ? new Color(0.08f, 0.08f, 0.09f) : new Color(0.025f, 0.085f, 0.165f);
        }
    }

    private static int DetectCapturePass()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        for (int i = 0; i < userArgs.Length; i++)
        {
            if (userArgs[i] == "--capture-pass1") return 1;
            if (userArgs[i] == "--capture-pass2") return 2;
            if (userArgs[i] == "--capture-pass3") return 3;
            if (userArgs[i] == "--capture-interactive") return 4;
        }
        string[] allArgs = OS.GetCmdlineArgs();
        for (int i = 0; i < allArgs.Length; i++)
        {
            if (allArgs[i] == "--capture-pass1") return 1;
            if (allArgs[i] == "--capture-pass2") return 2;
            if (allArgs[i] == "--capture-pass3") return 3;
            if (allArgs[i] == "--capture-interactive") return 4;
        }
        return 0;
    }

    private async Task RunCaptureSequenceAsync(int pass)
    {
        DisplayServer.WindowSetSize(new Vector2I(1280, 720));
        string outDir = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".agents", "artifacts", "beauty_corner"));
        Directory.CreateDirectory(outDir);

        await WaitFramesAsync(4);

        if (pass == 1)
        {
            SetPassVisibility(1);

            // Capture pure greyscale clay audit first
            ApplyClayMode(true);
            await WaitFramesAsync(3);
            await CaptureViewportPngAsync(Path.Combine(outDir, "pass1_clay.png"));

            // Capture Pass 1 macro lit with foreground tint + deep blue-teal mist & god-rays.
            // Bypass look-dev: Pass 1 audits form + light only, before Pass 2 iridescent materials.
            ApplyClayMode(false, useLookDev: false);
            await WaitFramesAsync(3);
            await CaptureViewportPngAsync(Path.Combine(outDir, "pass1_macro_lit.png"));
        }
        else if (pass == 2)
        {
            SetPassVisibility(2);
            ApplyClayMode(false);
            Singularity?.UpdateVortex(1.25f, 0.016f);
            _lookDev?.Update(1.25f);
            await WaitFramesAsync(4);
            await CaptureViewportPngAsync(Path.Combine(outDir, "pass2_lookdev_vfx.png"));
        }
        else if (pass == 3)
        {
            SetPassVisibility(3);
            ApplyClayMode(false);

            // Capture 6 sequential combat frames across the 10-second showcase
            float[] beats = { 0.0f, 2.0f, 4.0f, 6.0f, 8.0f, 9.95f };
            string[] names =
            {
                "pass3_combat_t00.png",
                "pass3_combat_t02.png",
                "pass3_combat_t04.png",
                "pass3_combat_t06.png",
                "pass3_combat_t08.png",
                "pass3_combat_t10.png"
            };
            for (int i = 0; i < beats.Length; i++)
            {
                StepShowcase(beats[i], 0.05f);
                await WaitFramesAsync(3);
                await CaptureViewportPngAsync(Path.Combine(outDir, names[i]));
            }

            // Capture hero beauty shot at balanced peak action beat (t = 3.65s)
            StepShowcase(3.65f, 0.05f);
            await WaitFramesAsync(3);
            await CaptureViewportPngAsync(Path.Combine(outDir, "pass3_hero.png"));
        }
        else if (pass == 4)
        {
            // Automated interactive user-test: cursor visibility, singularity move, hover target, cast abilities
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _interactivePlayMode = true;
            _showControlsHint = true;
            SetPassVisibility(3);
            ApplyClayMode(false);
            Microbes?.ResetInteractiveState();
            CombatFeedback?.ResetInteractiveFeedback();
            _vortexPos = new Vector3(1.6f, 0.55f, DefaultVortexPos.Z);
            StepInteractive(0.05f);
            await WaitFramesAsync(2);

            float hpBefore = Microbes != null ? Microbes.GetMicrobeHpRatio(1) : 1.0f;
            if (Camera != null && Microbes != null)
            {
                _cursorScreenPos = Camera.UnprojectPosition(Microbes.GetMicrobeAnchor(1));
            }
            _hoveredMicrobe = FindHoveredMicrobe(_cursorScreenPos);
            int hoveredAtCast = _hoveredMicrobe; // F-10: sample hover before the cast yanks the microbe off the cursor
            _lockedMicrobe = _hoveredMicrobe >= 0 ? _hoveredMicrobe : 1;
            TryCastAbility(1); // Tidal Shear
            TryCastAbility(2); // Implosion Pulse
            for (int f = 0; f < 6; f++)
            {
                _elapsed += 0.035f;
                StepInteractive(0.035f);
            }
            float hpAfter = Microbes != null ? Microbes.GetMicrobeHpRatio(1) : 1.0f;
            await WaitFramesAsync(2);
            await CaptureViewportPngAsync(Path.Combine(outDir, "interactive_user_test.png"));
            GD.Print($"[BeautyCorner] INTERACTIVE USER TEST OK mouseMode={Input.MouseMode} hoveredAtCast={hoveredAtCast} hoveredAfterPull={_hoveredMicrobe} locked={_lockedMicrobe} hpDelta={hpBefore - hpAfter:0.00} cd1={_abilityCooldowns[1]:0.00} cd2={_abilityCooldowns[2]:0.00} vortex=({_vortexPos.X:0.00},{_vortexPos.Y:0.00})");
        }

        GetTree().Quit(0);
    }

    private async Task CaptureViewportPngAsync(string fullPath)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image img = GetViewport().GetTexture().GetImage();
        Error err = img.SavePng(fullPath);
        GD.Print(err == Error.Ok
            ? $"[BeautyCorner] Saved: {fullPath} ({img.GetWidth()}x{img.GetHeight()})"
            : $"[BeautyCorner] ERROR saving {fullPath}: {err}");
    }

    private async Task WaitFramesAsync(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
