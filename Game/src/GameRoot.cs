using System.IO;
using System.Threading.Tasks;
using Godot;
using Accretion.Core.Logging;
using Accretion.Core.Net;
using Accretion.Core.Rpg;
using Accretion.Core.Physics;
using Accretion.Core.Save;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Accretion.Game.Fsm;
using Accretion.Game.States;

namespace Accretion.Game;

/// <summary>
/// Scene root: owns the local-host <see cref="SimHost"/> (same authoritative loop as online), drives it at the engine's 60 Hz
/// physics tick through the Presentation FSM (<see cref="StateMachine{GameRoot}"/>), translates ARPG point-and-click + QWERTY
/// input into <see cref="InputCmd"/>s and feeds the render bridge.
/// </summary>
public partial class GameRoot : Node3D
{
    [Export] public ulong WorldSeed = 20261106UL;
    [Export] public int RivalCount = 3;
    [Export] public Archetype PlayerArchetype = Archetype.KerrVortex;
    [Export] public bool AllowRivalMovement = true;
    [Export] public bool DraftSlowMoInSinglePlayer = false;
    [Export] public Vector3 CameraAnglesDeg = new(-58f, 0f, 0f);
    [Export] public float CameraFov = 35f;
    [Export] public Camera3D? CameraNode { get; set; }
    [Export] public ArenaView? ArenaNode { get; set; }
    [Export] public HudOverlay? HudNode { get; set; }
    [Export] public TitleAndLobbyOverlay? TitleLobbyNode { get; set; }
    [Export] public CodexOverlay? CodexNode { get; set; }

    public const int PlayerId = 0;

    private SimHost _host = null!;
    private Camera3D _cam = null!;
    private ArenaView _arena = null!;
    private HudOverlay _hud = null!;
    private Area1ArpgHud _area1Hud = null!;
    private AudioManager _audio = null!;
    private TitleAndLobbyOverlay _titleLobby = null!;
    private CodexOverlay _codex = null!;
    private StateMachine<GameRoot> _fsm = null!;

    private ushort _draftPressed;
    private ushort _skillLatch;
    private int _autoDraftDelayTicks;
    private RivalBrain? _attractBrain;
    private float _shakeTrauma;
    private float _camDistance = 520f; // doubled start height
    private float _zoom = 2f;          // doubled start height; mouse wheel adjusts
    private float _area1Zoom = 1f;
    private const float MinZoom = 0.5f, MaxZoom = 4f;
    private const float Area1BaseCamDist = 34f, Area1MinCamDist = 26f, Area1MaxCamDist = 46f;
    // Set to zero to disable all Area 1 camera shake.
    private const float Area1CameraShakeStrength = 0.65f;
    private bool _captureArea1Feedback;
    private bool _captureArea1;
    private bool _captureArea1Deck;
    private ConfirmationDialog _errorDialog = null!;
    private bool _simFaulted;
    private int _lastSavedTier = 1;
    private bool _hasMoveTarget;
    private Vector2 _moveTarget;
    private int _moveTargetTier = -1;
    private bool _smoke;
    private int _smokeTicks;
    private bool _showcaseCamOverride;
    private Vector3 _showcaseFocus;
    private float _showcaseCamDistance = 560f;
    private long _gcStart;

    private const double TutorialFreezeDurationSeconds = 7.5;
    private RivalBrain? _demoBrain;
    private bool _tutorialFrozen;
    private int _tutorialStep;
    private int _tutorialStepTicks;
    private int _tutorialPendingFreezeTicks = -1;
    private ushort _tutorialForcedButtons;
    private double _tutorialFreezeRemainingSeconds;

    private readonly struct TutorialStepDef
    {
        public readonly int WaitTicks;
        public readonly int CooldownIndex;
        public readonly ushort ForcedButton;
        public readonly int ActionDelayTicks;
        public readonly bool TriggersDraft;
        public readonly string Title;
        public readonly string Body;

        public TutorialStepDef(int waitTicks, int cooldownIndex, ushort forcedButton, int actionDelayTicks, bool triggersDraft, string title, string body)
        {
            WaitTicks = waitTicks;
            CooldownIndex = cooldownIndex;
            ForcedButton = forcedButton;
            ActionDelayTicks = actionDelayTicks;
            TriggersDraft = triggersDraft;
            Title = title;
            Body = body;
        }
    }

    private static readonly TutorialStepDef[] TutorialSteps =
    {
        new(150, -1, 0, 0, false,
            "TUTORIAL [1 / 7]  \u2014  GRAVITATIONAL ACCRETION & ORBIT RING",
            "Your singularity pulls nearby matter into a captured Orbit Ring before consuming it across your Event Horizon. Consuming matter increases your Mass (10^x toward the next Cosmic Scale Tier) and harvests Dark Essence (XP toward Level-Up Mutation Drafts)."),
        new(150, 0, InputCmd.BtnMobility, 8, false,
            "TUTORIAL [2 / 7]  \u2014  SKILL [Q / LB]: PHASE-SHEAR BLINK",
            "Teleports your singularity forward along your aim vector, carrying your entire captured Orbit Ring with you, shearing wake matter, and granting a brief 12-tick Phase Parry window against incoming impacts."),
        new(150, 1, InputCmd.BtnPrimary, 10, false,
            "TUTORIAL [3 / 7]  \u2014  SKILL [W / RB]: IMPLOSION PULSE",
            "Surges gravitational pull (3x Pull Strength, 1.5x Influence Radius for 1.5s) and violently collapses all captured Orbit Ring bodies into your horizon for an instant burst of Mass and Essence. Warning: casting with 0 orbiting bodies destabilizes your Shed Resistance!"),
        new(150, 2, InputCmd.BtnOffensive, 8, false,
            "TUTORIAL [4 / 7]  \u2014  SKILL [E / LT]: KINETIC RAIL HURL",
            "Blasts your captured Orbit Ring forward as a relativistic shotgun salvo while propelling your horizon ahead. Skimming a larger rival's gravity well grants a tangential Slingshot speed boost, and striking the Mass Leader strips bonus Hyper-Mass!"),
        new(150, 3, InputCmd.BtnUltimate, 16, false,
            "TUTORIAL [5 / 7]  \u2014  SKILL [R / RT]: QUASAR LANCE",
            "Channels a sweeping relativistic plasma beam for 3 seconds that melts high-resistance Hazards and Apex bosses while boosting your Pull Threshold by 6x and Mass Gain by 1.5x."),
        new(120, -1, 0, 2, true,
            "TUTORIAL [6 / 7]  \u2014  MUTATION DRAFTS & TAG SYNERGIES",
            "Leveling up opens a live 3-card Mutation Draft [Keys 1 / 2 / 3]. Each mutation carries a tag (Gravity, Spin, Mobility, Economy, Defense)\u2014collect 2 Defense cards or 3 cards of any other single tag to unlock its Tag Synergy bonus. Press [F7] in single-player to toggle 0.25x Draft Slow-Mo."),
        new(180, -1, 0, 0, false,
            "TUTORIAL [7 / 7]  \u2014  RIVALS, EXOTIC CORES & TIER ASCENSION",
            "Edge Threat Arrows and the Minimap mark larger rivals in RED (flee) and smaller rivals in GREEN (devour). Consuming Hazards and Tier Apexes sockets up to 3 Exotic Cores. Reaching 100% tier mass ascends your singularity through Tiers 1\u20135 toward The Great Attractor! The AI will now continue playing\u2014watch or press [ESC] anytime to exit.")
    };

    public bool IsTutorialDemoMode { get; private set; }
    public bool IsTutorialFrozen => IsTutorialDemoMode && _tutorialFrozen;
    /// <summary>True in every campaign area. They share one camera, HUD and input scheme; <see cref="ArenaView"/> picks the area to draw.</summary>
    public bool IsCampaignRun => _host?.IsCampaign == true;
    private bool IsOrbitalCampaign => IsCampaignRun && _host.SlotOf(PlayerId).Arena.Orbital != null;
    private float OrbitalCameraDistance(Singularity s) => Mathf.Max(540f, 220f + 42f * s.Stats.Radius) * _area1Zoom;

    public SimHost Host => _host;
    public HudOverlay Hud => _hud;
    public Area1ArpgHud Area1Hud => _area1Hud;
    public TitleAndLobbyOverlay TitleLobbyOverlay => _titleLobby;
    public CodexOverlay Codex => _codex;
    public StateMachine<GameRoot> Fsm => _fsm;
    public bool LobbyP2PMode { get; private set; }
    public SteamNetTransport? ActiveTransport => _host?.Transport as SteamNetTransport;
    public ISteamCloudStorage? CloudStorage { get; set; } = new MockSteamCloudStorage();

    public override void _Ready()
    {
        CrashLogger.Install();
        string[] userArgs = OS.GetCmdlineUserArgs();
        _smoke = System.Array.IndexOf(userArgs, "--smoke") >= 0;
        bool captureDocs = System.Array.IndexOf(userArgs, "--capture-docs") >= 0;
        bool captureTutorial = System.Array.IndexOf(userArgs, "--capture-tutorial") >= 0;
        _captureArea1 = System.Array.IndexOf(userArgs, "--capture-area1") >= 0;
        _captureArea1Feedback = System.Array.IndexOf(userArgs, "--capture-area1-feedback") >= 0;
        _captureArea1Deck = System.Array.IndexOf(userArgs, "--capture-area1-deck") >= 0;
        _captureAreaIndex = System.Math.Clamp(ParseIntArg(userArgs, "--capture-area"), 0, ScaleTiers.MaxTier);
        int previewTier = 0;
        for (int i = 0; i < userArgs.Length; i++)
        {
            if (userArgs[i] == "--preview-tier" && i + 1 < userArgs.Length && int.TryParse(userArgs[i + 1], out int parsedTier))
                previewTier = System.Math.Clamp(parsedTier, ScaleTiers.MinTier, ScaleTiers.MaxTier);
            else if (userArgs[i].StartsWith("--preview-tier=") && int.TryParse(userArgs[i].Substring("--preview-tier=".Length), out int parsedEqTier))
                previewTier = System.Math.Clamp(parsedEqTier, ScaleTiers.MinTier, ScaleTiers.MaxTier);
        }

        _cam = CameraNode ?? GetNode<Camera3D>("Camera3D");
        _cam.Fov = CameraFov;
        _cam.RotationDegrees = CameraAnglesDeg;
        _arena = ArenaNode ?? GetNode<ArenaView>("Arena");
        _hud = HudNode ?? GetNode<HudOverlay>("Hud");
        _area1Hud = new Area1ArpgHud { Name = "Area1ArpgHud" };
        AddChild(_area1Hud);
        _crossing = new AreaCrossing { Name = "AreaCrossing" };
        AddChild(_crossing);
        _audio = new AudioManager { Name = "AudioManager" };
        AddChild(_audio);
        InitSettings();

        _titleLobby = TitleLobbyNode ?? GetNodeOrNull<TitleAndLobbyOverlay>("TitleAndLobby") ?? CreateTitleLobbyOverlay();
        _codex = CodexNode ?? GetNodeOrNull<CodexOverlay>("Codex") ?? CreateCodexOverlay();

        _titleLobby.ConfigureDefaults(PlayerArchetype, RivalCount, WorldSeed, AllowRivalMovement);
        _codex.HideCodex();

        bool legacyCli = _smoke || captureDocs || captureTutorial || previewTier > 0 || _captureAreaIndex > 1;
        ArenaRuleset bootRuleset = legacyCli ? ArenaRuleset.ClassicArena : ArenaRuleset.CampaignStadium;
        StartNewRun(PlayerArchetype, bootRuleset == ArenaRuleset.CampaignStadium ? 0 : RivalCount, WorldSeed, false, AllowRivalMovement, bootRuleset);
        BuildErrorDialog();

        _fsm = new StateMachine<GameRoot> { Name = "PresentationFsm" };
        AddChild(_fsm);
        _fsm.RegisterState(new TitleState { Name = "TitleState" });
        _fsm.RegisterState(new LobbyState { Name = "LobbyState" });
        _fsm.RegisterState(new InRunState { Name = "InRunState" });
        _fsm.RegisterState(new MatchSummaryState { Name = "MatchSummaryState" });
        _fsm.Initialize(this);

        WireOverlayEvents();

        _gcStart = System.GC.GetAllocatedBytesForCurrentThread();

        // CRITICAL CLI FAST-PATH: bypass TitleState/LobbyState for headless smoke and doc screenshot capture
        if (_smoke || captureDocs)
        {
            _fsm.TransitionTo<InRunState>();
            CheckDocScreenshotMode();
        }
        else if (_captureArea1Feedback)
        {
            _fsm.TransitionTo<InRunState>();
            _ = RunArea1FeedbackCaptureAsync();
        }
        else if (_captureArea1 || _captureArea1Deck)
        {
            _fsm.TransitionTo<InRunState>();
            _ = RunArea1CaptureSuiteAsync(_captureArea1Deck);
        }
        else if (_captureAreaIndex > 0)
        {
            _fsm.TransitionTo<InRunState>();
            _ = RunAreaCaptureSuiteAsync(_captureAreaIndex);
        }
        else if (System.Array.IndexOf(userArgs, "--d70-capture") >= 0)
        {
            _fsm.TransitionTo<InRunState>();
            _ = D70CaptureAsync();
        }
        else if (TryRunControlsCommandLine() || TryRunPlaythroughCommandLine(userArgs) || TryRunArea2CommandLine(userArgs))
        {
        }
        else if (previewTier > 0)
        {
            _fsm.TransitionTo<InRunState>();
            SetupTierPreview(previewTier, dualDuel: true);
        }
        else if (captureTutorial)
        {
            _fsm.TransitionTo<TitleState>();
            _ = RunTutorialCaptureSuiteAsync();
        }
        else
        {
            _fsm.TransitionTo<TitleState>();
        }
    }

    private TitleAndLobbyOverlay CreateTitleLobbyOverlay()
    {
        var overlay = new TitleAndLobbyOverlay { Name = "TitleAndLobby" };
        AddChild(overlay);
        return overlay;
    }

    private CodexOverlay CreateCodexOverlay()
    {
        var overlay = new CodexOverlay { Name = "Codex" };
        AddChild(overlay);
        return overlay;
    }

    private void WireOverlayEvents()
    {
        _titleLobby.ContinueCampaignRequested += ContinueCampaign;
        _titleLobby.ReadSavedCampaignArea = () => DetectCliCaptureOrSmokeArgs()
            ? 0 : CampaignCheckpointStore.ReadSavedArea(CampaignSavePath);
        _titleLobby.OpenLobbyRequested += p2p =>
        {
            LobbyP2PMode = p2p;
            _fsm.TransitionTo<LobbyState>();
        };
        _titleLobby.OpenCodexRequested += () => _codex.ShowCodex();
        _titleLobby.StartTutorialDemoRequested += () =>
        {
            StartTutorialDemoRun();
            _fsm.TransitionTo<InRunState>();
        };
        _titleLobby.QuitRequested += () => GetTree().Quit(0);
        _titleLobby.BackToTitleRequested += () => _fsm.TransitionTo<TitleState>();
        _titleLobby.LaunchRunRequested += (arch, rivalCount, seed, rivalMovement, ruleset) =>
        {
            StartNewRun(arch, rivalCount, seed, _titleLobby.IsP2PMode, rivalMovement, ruleset);
            _fsm.TransitionTo<InRunState>();
        };
        _titleLobby.PlayAgainLobbyRequested += () => _fsm.TransitionTo<LobbyState>();
        _titleLobby.ReturnToTitleRequested += () => _fsm.TransitionTo<TitleState>();
        _area1Hud.ReplayArea1Requested += () =>
        {
            StartNewRun(PlayerArchetype, 0, WorldSeed, false, AllowRivalMovement, ArenaRuleset.CampaignStadium);
            SetActiveHudVisible(true);
        };
        _area1Hud.ReturnToTitleRequested += () => _fsm.TransitionTo<TitleState>();
    }

    public void SetActiveHudVisible(bool visible)
    {
        if (IsCampaignRun)
        {
            _hud.Visible = false;
            _area1Hud.Visible = visible;
        }
        else
        {
            _area1Hud.Visible = false;
            _hud.Visible = visible;
        }
    }

    /// <summary>
    /// Initializes a fresh deterministic <see cref="SimHost"/> with the specified archetype, rival count, seed, and ruleset,
    /// rebinding <see cref="ArenaView"/>, <see cref="HudOverlay"/>, and <see cref="Area1ArpgHud"/>.
    /// </summary>
    public void StartNewRun(Archetype archetype, int rivalCount, ulong seed, bool p2pMode = false, bool rivalMovement = true, ArenaRuleset ruleset = ArenaRuleset.CampaignStadium, bool writeCheckpoint = true)
    {
        PlayerArchetype = archetype;
        RivalCount = (ruleset == ArenaRuleset.CampaignStadium && !p2pMode) ? 0 : Mathf.Clamp(rivalCount, 1, 3);
        WorldSeed = seed;
        LobbyP2PMode = p2pMode;
        Engine.TimeScale = 1.0;
        AllowRivalMovement = rivalMovement;

        _simFaulted = false;
        _lastSavedTier = 1;
        IsTutorialDemoMode = false;
        _tutorialFrozen = false;
        _demoBrain = null;
        _tutorialStep = 0;
        _tutorialStepTicks = 0;
        _tutorialPendingFreezeTicks = -1;
        _tutorialForcedButtons = 0;
        _tutorialFreezeRemainingSeconds = 0;
        _hasMoveTarget = false;
        _moveTargetTier = -1;
        _draftPressed = 0;
        _skillLatch = 0;
        _autoDraftDelayTicks = 0;
        _area1Zoom = 1f;
        _crossing.Cancel();
        _waitForRelease = false;
        _bossBreakHold = 0;
        ReleaseMouseControls();

        _host = new SimHost(WorldSeed, TierSpawner.DefaultCount, ruleset) { Mode = IntegratorMode.Pooled, AllowRivalMovement = AllowRivalMovement, TutorialLeashMode = false };
        _host.AddSingularity(PlayerArchetype, false);
        for (int i = 0; i < RivalCount; i++)
            _host.AddSingularity((Archetype)((i + 1) % 3), true);

        if (_host.Singularities.Count > PlayerId && ruleset == ArenaRuleset.ClassicArena)
        {
            var p0 = _host.Singularities[PlayerId];
            p0.Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.1516 * ScaleTiers.DecadesPerTier;
            p0.Level = 1;
            var (pa, pi) = _host.SlotOf(PlayerId);
            p0.ToAttractor(ref pa.World.Attractors[pi]);
        }
        if (_host.Singularities.Count > 1 && ruleset == ArenaRuleset.ClassicArena)
        {
            var r0 = _host.Singularities[1];
            r0.Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.2510 * ScaleTiers.DecadesPerTier;
            r0.Level = 1;
            var (ra, ri) = _host.SlotOf(1);
            r0.ToAttractor(ref ra.World.Attractors[ri]);
        }

        _attractBrain = new RivalBrain(_host.Singularities[PlayerId], DetRng.Mix(WorldSeed, 31337UL));
        _shakeTrauma = 0f;

        if (LobbyP2PMode)
        {
            var mesh = new MockSteamRelayMesh();
            var transport = mesh.CreateTransport(PlayerId, Log.Current);
            ulong lobbyId = transport.CreateLobby(RivalCount + 1, WorldSeed, (byte)PlayerArchetype);
            _host.Transport = transport;
            _titleLobby?.SetP2PStatus(lobbyId, "Local Mock SDR Relay (Host Active)");
        }
        else
        {
            _titleLobby?.SetP2PStatus(0, "Single-Player Local Host");
        }

        ApplyRulesetCameraAndBind();
        _arena.Capture();
        SetPhysicsProcess(true);
        if (writeCheckpoint) BeginCampaignCheckpoint();
        else _campaignCheckpointActive = false;
    }

    private void ApplyRulesetCameraAndBind()
    {
        if (IsCampaignRun)
        {
            _cam.RotationDegrees = new Vector3(-48f, -12f, 0f);
            _cam.Fov = 30f;
            _camDistance = Area1BaseCamDist;
            _arena.Init(_host);
            _hud.Bind(_host, PlayerId);
            _hud.SetTutorialDemoMode(false);
            _hud.Visible = false;
            _area1Hud.Bind(_host, PlayerId, _cam, _arena.MinimapPolylines);
        }
        else
        {
            _cam.RotationDegrees = CameraAnglesDeg;
            _cam.Fov = CameraFov;
            _camDistance = 520f;
            _arena.Init(_host);
            _area1Hud.Unbind();
            _hud.Bind(_host, PlayerId);
            _hud.SetTutorialDemoMode(false);
            _hud.Camera = _cam;
        }
    }

    // ------------------------------------------------------------ Onboarding docs screenshot capture

    /// <summary>Starts the onboarding screenshot suite when launched with <c>-- --capture-docs</c>.</summary>
    private void CheckDocScreenshotMode()
    {
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--capture-docs") >= 0)
            _ = RunOnboardingScreenshotSuiteAsync();
    }

    private async Task RunTutorialCaptureSuiteAsync()
    {
        string outDir = Path.Combine(OS.GetUserDataDir(), "tutorial_capture");
        Directory.CreateDirectory(outDir);
        GD.Print($"[TutorialCapture] Saving tutorial screenshots to: {outDir}");

        await WaitFramesAsync(10);
        await CaptureViewportPngAsync(Path.Combine(outDir, "00-title-menu.png"));

        StartTutorialDemoRun();
        _fsm.TransitionTo<InRunState>();

        for (int step = 0; step < TutorialSteps.Length; step++)
        {
            int guardFrames = 0;
            while (!IsTutorialFrozen && guardFrames < 1800)
            {
                await WaitFramesAsync(1);
                guardFrames++;
            }

            if (!IsTutorialFrozen)
            {
                GD.PrintErr($"[TutorialCapture] Timeout waiting for step {step + 1} freeze.");
                break;
            }

            await WaitFramesAsync(3);
            var s = _host.Singularities[PlayerId];
            GD.Print($"[TutorialCapture] Step {step + 1}/7 frozen at tick={_host.Tick} tier={s.TierIndex} mass={s.Log10Mass:0.000} level={s.Level} draftOpen={s.DraftOpen}");
            await CaptureViewportPngAsync(Path.Combine(outDir, $"0{step + 1}-tutorial-step-{step + 1}.png"));
            ResumeTutorialFromFreeze();
        }

        await WaitPhysicsTicksAsync(30);
        var finalS = _host.Singularities[PlayerId];
        GD.Print($"[TutorialCapture] Post-tutorial autonomous tick={_host.Tick} step={_tutorialStep} draftOpen={finalS.DraftOpen} mutations={finalS.MutationCount}");
        await CaptureViewportPngAsync(Path.Combine(outDir, "08-post-tutorial-autonomous.png"));

        GD.Print("[TutorialCapture] Complete. Exiting.");
        GetTree().Quit(0);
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

        // Checkpoint 1: Initial Tier 1 Spawn (now with Abyssal-Indigo Void, 3D Cores & Chamfered HUD)
        await CaptureViewportPngAsync(Path.Combine(outDir, "step-01-tier1-initial-spawn.png"));

        // Checkpoint 2: 120 sim ticks (2 s at 60 Hz) of matter pull & lensing + active skill flares
        await WaitPhysicsTicksAsync(120);
        var player = _host.Singularities[PlayerId];
        player.SurgeTicks = 90;
        player.JetTicks = 180;
        player.RecomputeStats();
        await WaitFramesAsync(2);
        await CaptureViewportPngAsync(Path.Combine(outDir, "step-02-matter-pull-and-lensing.png"));

        // Checkpoint 3: non-pausing 3-card Mutation Draft HUD
        TriggerDebugDraftIfAvailable();
        await WaitFramesAsync(10);
        await CaptureViewportPngAsync(Path.Combine(outDir, "step-03-mutation-draft-hud.png"));
        _host.Singularities[PlayerId].PickDraft(0);

        // Checkpoint 4: Multi-Tier Parallax & Receding Depth Layer (ArenaView)
        TriggerDebugTierAscensionIfAvailable();
        await WaitPhysicsTicksAsync(20);
        await WaitFramesAsync(5);
        await CaptureViewportPngAsync(Path.Combine(outDir, "step-04-tier-ascension-parallax.png"));

        // Checkpoint 5 + 3-Frame Showcase Motion Burst matching @ideal.jpg
        SetupShowcaseBattle();
        await WaitFramesAsync(4);
        await CaptureViewportPngAsync(Path.Combine(outDir, "showcase-frame-01.png"));
        await WaitPhysicsTicksAsync(6);
        await WaitFramesAsync(2);
        await CaptureViewportPngAsync(Path.Combine(outDir, "showcase-frame-02.png"));
        await WaitPhysicsTicksAsync(6);
        await WaitFramesAsync(2);
        await CaptureViewportPngAsync(Path.Combine(outDir, "showcase-frame-03.png"));
        await CaptureViewportPngAsync(Path.Combine(outDir, "step-05-tier3-to-tier5-galactic-climax.png"));
        _showcaseCamOverride = false;

        GD.Print("[DocsCapture] All onboarding & showcase screenshots captured. Exiting.");
        GetTree().Quit(0);
    }

    private void SetupShowcaseBattle()
    {
        if (_host == null || _host.Singularities.Count <= PlayerId) return;
        const int targetTier = 3;
        var player = _host.Singularities[PlayerId];
        player.TierIndex = targetTier;
        player.Log10Mass = ScaleTiers.FloorLog10Mass(targetTier) + 0.55 * ScaleTiers.DecadesPerTier;
        player.Level = 28;
        player.MutationMask |= (1u << 14) | (1u << 15); // Nucleus Shear + Graviton Burst
        player.RecomputeMods();
        player.SurgeTicks = 0;
        player.JetTicks = 0;
        player.RecomputeStats();

        var coreAlphaPos = new System.Numerics.Vector2(-205f, 16f);
        _host.Place(PlayerId, targetTier, coreAlphaPos);
        var (arena, pIdx) = _host.SlotOf(PlayerId);
        player.ToAttractor(ref arena.World.Attractors[pIdx]);
        arena.World.Attractors[pIdx].Velocity = new System.Numerics.Vector2(18f, -12f);

        if (_host.Singularities.Count > 1)
        {
            var partner = _host.Singularities[1];
            partner.Alive = true;
            partner.TierIndex = targetTier;
            partner.Log10Mass = ScaleTiers.FloorLog10Mass(targetTier) + 0.42 * ScaleTiers.DecadesPerTier;
            partner.Level = 24;
            partner.RecomputeStats();
            var p2Pos = new System.Numerics.Vector2(225f, -42f);
            _host.Place(1, targetTier, p2Pos);
            var (p2Arena, p2Idx) = _host.SlotOf(1);
            partner.ToAttractor(ref p2Arena.World.Attractors[p2Idx]);
            p2Arena.World.Attractors[p2Idx].Velocity = new System.Numerics.Vector2(120f, -145f);
        }

        // Disable extra AI rivals in showcase so framing stays pure (Core_Alpha, Sovereign, P2: Orbit_Nexus)
        for (int i = 2; i < _host.Singularities.Count; i++)
        {
            _host.Singularities[i].Alive = false;
            var (ra, ri) = _host.SlotOf(i);
            ra.World.Attractors[ri].Active = 0;
        }
        _host.AllowRivalMovement = false;

        // Place Abyssal Bio-Sovereign dead-center at ~48% integrity (Micro-Implosion active)
        int bossIdx = -1;
        for (int bi = 0; bi < arena.World.BodyCount; bi++)
        {
            if (arena.World.Bodies[bi].Alive != 0 && arena.World.Bodies[bi].Class == BodyClass.Apex)
            {
                bossIdx = bi;
                break;
            }
        }
        if (bossIdx >= 0)
        {
            ref var boss = ref arena.World.Bodies[bossIdx];
            boss.VisualType = CosmicVisual.BinaryPulsarDreadnought;
            boss.Position = System.Numerics.Vector2.Zero;
            boss.Velocity = System.Numerics.Vector2.Zero;
            boss.Mass = 115f;
        }
        arena.SetSovereignShowcaseState(0.48f);

        // Remove distracting terrain walls right in the center arena so the void & arcs read clearly
        for (int w = 0; w < arena.World.WallCount; w++)
        {
            arena.World.Walls[w].Broken = 1;
        }
        arena.World.Topology?.SyncBrokenWalls(System.MemoryExtensions.AsSpan(arena.World.Walls, 0, arena.World.WallCount));

        // Add active LensingWell + AnnihilationPoint (4.2G Shift Gravity Chasm) + curved Graviton Burst bolts
        arena.World.AddLensingWell(new LensingWell
        {
            Position = new System.Numerics.Vector2(0f, 0f),
            Radius = 260f,
            CurvatureStrength = 6.0f,
            OwnerId = (byte)pIdx,
            TicksRemaining = 180,
        });
        arena.World.AddAnnihilationPoint(new AnnihilationPoint
        {
            Position = new System.Numerics.Vector2(138f, 102f),
            GravityShiftG = 4.2f,
            Radius = 180f,
            AttractorA = 0,
            AttractorB = 1,
            TicksRemaining = 180,
        });

        // Spawn 4 Graviton Burst ballistic comet projectiles curving cleanly from Core_Alpha into the Sovereign
        int nextBolt = 1;
        System.Numerics.Vector2[] boltStarts =
        {
            new(-132f, -26f),
            new(-102f, -14f),
            new(-76f, -6f),
            new(-36f, 118f),
        };
        System.Numerics.Vector2[] boltVels =
        {
            new(260f, -45f),
            new(265f, -55f),
            new(255f, -68f),
            new(250f, -72f),
        };
        for (int k = 0; k < 4; k++)
        {
            var pos = boltStarts[k];
            var vel = boltVels[k];
            for (int bi = nextBolt; bi < arena.World.BodyCount; bi++)
            {
                ref var b = ref arena.World.Bodies[bi];
                if (b.Class == BodyClass.Sub && b.Alive != 0)
                {
                    b.Class = BodyClass.Ballistic;
                    b.OrbitState = 2;
                    b.Anchor = pIdx;
                    b.ArmorPlates = 1;
                    b.Strain = 2.0f;
                    b.Position = pos;
                    b.Velocity = vel;
                    nextBolt = bi + 1;
                    break;
                }
            }
        }

        // Step 1 tick so ShearLines & SovereignSubScaleMode update immediately
        arena.Step();
        if (bossIdx >= 0)
        {
            ref var postBoss = ref arena.World.Bodies[bossIdx];
            postBoss.Position = System.Numerics.Vector2.Zero;
        }
        arena.SetSovereignShowcaseState(0.48f);

        _showcaseCamOverride = true;
        _showcaseFocus = Vector3.Zero;
        _showcaseCamDistance = 560f;
        _cam.RotationDegrees = new Vector3(-58f, 0f, 0f);
        _cam.GlobalPosition = _showcaseFocus + _cam.GlobalBasis.Z * _showcaseCamDistance;

        _arena.Capture();
        _hud.ClearNotification();
        _hud.ClearCombatText(2.5);

        // Stage exact signature telemetry popups matching @ideal.jpg placement
        _hud.SpawnTelemetryPopup(new System.Numerics.Vector2(34f, -118f), "14,240 MAS", new Color(1.0f, 0.94f, 0.72f), "CRIT", new Color(1.0f, 0.48f, 0.14f), 19, 27, 4.0f);
        _hud.SpawnTelemetryPopup(new System.Numerics.Vector2(108f, 12f), "", Colors.White, "CRIT", new Color(1.0f, 0.48f, 0.14f), 16, 24, 4.0f);
        _hud.SpawnTelemetryPopup(new System.Numerics.Vector2(126f, -54f), "4.2G", new Color(0.86f, 0.96f, 1.0f), "Shift", new Color(0.96f, 0.82f, 0.56f), 16, 15, 4.0f);
        _hud.SpawnTelemetryPopup(new System.Numerics.Vector2(48f, 52f), "4.2G", new Color(0.86f, 0.96f, 1.0f), "Shift", new Color(0.96f, 0.82f, 0.56f), 16, 15, 4.0f);
        _hud.SpawnTelemetryPopup(new System.Numerics.Vector2(96f, 134f), "4.2G", new Color(0.86f, 0.96f, 1.0f), "Shift", new Color(0.96f, 0.82f, 0.56f), 16, 15, 4.0f);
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
    /// <summary>
    /// Launches an AI-controlled Tutorial / Demo run with the camera centered on PlayerId 0,
    /// stepping through the 7-stage Freeze -> Explain -> Resume showcase.
    /// </summary>
    public void StartTutorialDemoRun()
    {
        StartNewRun(PlayerArchetype, RivalCount, WorldSeed, p2pMode: false, rivalMovement: true, ruleset: ArenaRuleset.ClassicArena);
        _host.TutorialLeashMode = true;
        IsTutorialDemoMode = true;
        _demoBrain = new RivalBrain(_host.Singularities[PlayerId], DetRng.Mix(WorldSeed, 777UL));
        _tutorialStep = 0;
        _tutorialStepTicks = 0;
        _tutorialPendingFreezeTicks = -1;
        _tutorialForcedButtons = 0;
        _tutorialFrozen = false;
        _tutorialFreezeRemainingSeconds = 0;
        _hud.SetTutorialDemoMode(true);
        _hud.HideTutorialCallout();
    }

    private void AdvanceTutorialDirector()
    {
        if (_tutorialStep >= TutorialSteps.Length) return;

        if (_tutorialPendingFreezeTicks > 0)
        {
            _tutorialPendingFreezeTicks--;
            if (_tutorialPendingFreezeTicks == 0)
            {
                _tutorialPendingFreezeTicks = -1;
                FreezeTutorialForCurrentStep();
            }
            return;
        }

        _tutorialStepTicks++;
        ref readonly var step = ref TutorialSteps[_tutorialStep];
        var s = _host.Singularities[PlayerId];
        bool ready = _tutorialStepTicks >= step.WaitTicks || (step.TriggersDraft && s.DraftOpen);
        if (!ready) return;

        if (step.ForcedButton != 0)
        {
            s.Cooldowns[step.CooldownIndex] = 0;
            _tutorialForcedButtons = step.ForcedButton;
            _tutorialPendingFreezeTicks = step.ActionDelayTicks;
        }
        else if (step.TriggersDraft)
        {
            if (!s.DraftOpen)
            {
                TriggerDebugDraftIfAvailable();
            }
            _tutorialPendingFreezeTicks = step.ActionDelayTicks;
        }
        else
        {
            FreezeTutorialForCurrentStep();
        }
    }

    private void FreezeTutorialForCurrentStep()
    {
        ref readonly var step = ref TutorialSteps[_tutorialStep];
        _tutorialFrozen = true;
        _tutorialFreezeRemainingSeconds = TutorialFreezeDurationSeconds;
        _hud.ShowTutorialCallout(step.Title, step.Body, TutorialFreezeDurationSeconds);
    }

    private void ResumeTutorialFromFreeze()
    {
        if (!IsTutorialFrozen) return;
        _tutorialFrozen = false;
        _tutorialFreezeRemainingSeconds = 0;
        _hud.HideTutorialCallout();
        _tutorialStep++;
        _tutorialStepTicks = 0;
        _tutorialPendingFreezeTicks = -1;
    }

    private void ExitTutorialDemoToTitle()
    {
        IsTutorialDemoMode = false;
        _tutorialFrozen = false;
        _tutorialForcedButtons = 0;
        _tutorialPendingFreezeTicks = -1;
        _tutorialFreezeRemainingSeconds = 0;
        _demoBrain = null;
        Engine.TimeScale = 1.0;
        _hud.SetTutorialDemoMode(false);
        _fsm.TransitionTo<TitleState>();
    }

    private static ushort PickBestDemoDraftButton(Singularity s)
    {
        int best = 0;
        int bestScore = int.MinValue;
        for (int i = 0; i < 3; i++)
        {
            var def = Defs.Mutations[s.DraftChoices[i]];
            int score = def.Tag is MutationTag.Gravity or MutationTag.Economy ? 2 : 1;
            if (score > bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        return best switch
        {
            0 => InputCmd.BtnDraft1,
            1 => InputCmd.BtnDraft2,
            _ => InputCmd.BtnDraft3
        };
    }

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

    /// <summary>Stages a clean cosmic preview at the given tier with an optional close-range rival duel and combat popups.</summary>
    private void SetupTierPreview(int targetTier, bool dualDuel = true, bool spawnPopups = true)
    {
        if (_host == null || _host.Singularities.Count <= PlayerId) return;
        targetTier = System.Math.Clamp(targetTier, ScaleTiers.MinTier, ScaleTiers.MaxTier);
        var player = _host.Singularities[PlayerId];
        if (!player.Alive) return;

        float playerProgress = targetTier switch
        {
            1 => 0.1516f,
            4 => 0.542f,
            5 => 0.620f,
            _ => 0.480f,
        };
        int playerLevel = targetTier switch
        {
            1 => 1,
            2 => 14,
            3 => 26,
            4 => 42,
            _ => 58,
        };

        player.TierIndex = targetTier;
        player.Log10Mass = ScaleTiers.FloorLog10Mass(targetTier) + playerProgress * ScaleTiers.DecadesPerTier;
        player.Level = playerLevel;
        player.SurgeTicks = 0;
        player.JetTicks = 0;
        player.RecomputeStats();

        var (curArena, curIdx) = _host.SlotOf(PlayerId);
        System.Numerics.Vector2 basePos = curIdx >= 0 && curIdx < curArena.World.Attractors.Length
            ? curArena.World.Attractors[curIdx].Position
            : System.Numerics.Vector2.Zero;
        System.Numerics.Vector2 playerPos = new(
            System.Math.Clamp(basePos.X, -ScaleTiers.WorldExtent * 0.45f, ScaleTiers.WorldExtent * 0.45f),
            System.Math.Clamp(basePos.Y, -ScaleTiers.WorldExtent * 0.45f, ScaleTiers.WorldExtent * 0.45f));

        _host.Place(PlayerId, targetTier, playerPos);
        var (pArena, pIdx) = _host.SlotOf(PlayerId);
        player.ToAttractor(ref pArena.World.Attractors[pIdx]);
        pArena.World.Attractors[pIdx].Velocity = System.Numerics.Vector2.Zero;
        float pHorizon = pArena.World.Attractors[pIdx].HorizonRadius;

        if (dualDuel && _host.Singularities.Count > 1 && _host.Singularities[1].Alive)
        {
            var rival1 = _host.Singularities[1];
            float rivalProgress = targetTier switch
            {
                1 => 0.2510f,
                4 => 0.820f,
                _ => System.Math.Clamp(playerProgress + 0.14f, 0.25f, 0.92f),
            };
            rival1.TierIndex = targetTier;
            rival1.Log10Mass = ScaleTiers.FloorLog10Mass(targetTier) + rivalProgress * ScaleTiers.DecadesPerTier;
            rival1.Level = targetTier == 1 ? 1 : System.Math.Max(1, playerLevel - 3);
            rival1.SurgeTicks = 0;
            rival1.JetTicks = 0;
            rival1.RecomputeStats();

            float sep = System.MathF.Max(pHorizon * 17.5f, 320f);
            System.Numerics.Vector2 rivalPos = playerPos + new System.Numerics.Vector2(-0.32f * sep, 0.94f * sep);
            _host.Place(1, targetTier, rivalPos);
            var (r1Arena, r1Idx) = _host.SlotOf(1);
            rival1.ToAttractor(ref r1Arena.World.Attractors[r1Idx]);
            r1Arena.World.Attractors[r1Idx].Velocity = System.Numerics.Vector2.Zero;
        }

        if (_host.Singularities.Count > 2 && _host.Singularities[2].Alive)
        {
            var rival2 = _host.Singularities[2];
            rival2.TierIndex = targetTier;
            rival2.Log10Mass = ScaleTiers.FloorLog10Mass(targetTier) + (targetTier == 1 ? 0.085f : 0.310f) * ScaleTiers.DecadesPerTier;
            rival2.Level = System.Math.Max(1, playerLevel - 6);
            rival2.RecomputeStats();
            _host.Place(2, targetTier, playerPos + new System.Numerics.Vector2(520f, -340f));
            var (r2Arena, r2Idx) = _host.SlotOf(2);
            rival2.ToAttractor(ref r2Arena.World.Attractors[r2Idx]);
            r2Arena.World.Attractors[r2Idx].Velocity = System.Numerics.Vector2.Zero;
        }

        if (targetTier == 1)
        {
            for (int bi = 0; bi < pArena.World.BodyCount; bi++)
            {
                ref var b = ref pArena.World.Bodies[bi];
                if (b.Alive != 0 && b.VisualType == BioVisual.MitoticLeviathan)
                {
                    b.Position = playerPos + new System.Numerics.Vector2(-155f, 35f);
                    b.Velocity = System.Numerics.Vector2.Zero;
                    b.Strain = 0f;
                    break;
                }
            }
        }

        _lastSavedTier = targetTier;
        _hasMoveTarget = false;
        _camDistance = (220f + 42f * player.Stats.Radius) * _zoom;
        _arena.Capture();
        _hud.ClearNotification();
        _hud.ClearCombatText();
        if (targetTier == 1)
        {
            _hud.PushSystemLog("[System] SingularityPrime has entered Microscopic Matrix!", new Color(0.86f, 0.94f, 1.0f));
            _hud.PushSystemLog("VoidSeeker: First to the mitotic source wins!", new Color(0.45f, 0.85f, 1.0f));
            _hud.PushSystemLog("[System] Mitotic Leviathan attempts to engulf!", new Color(1.0f, 0.42f, 0.36f));
        }
        else
        {
            _hud.PushSystemLog($"[System] SingularityPrime has reached {HudOverlay.TierClassTitle(targetTier)}!", new Color(0.86f, 0.94f, 1.0f));
            if (dualDuel)
            {
                _hud.PushSystemLog("VoidSeeker: Get away from my star system!", new Color(0.45f, 0.85f, 1.0f));
                _hud.PushSystemLog($"[System] Collapse imminent in Sector {targetTier}", new Color(1.0f, 0.36f, 0.30f));
                if (spawnPopups) SpawnPreviewCombatPopups();
            }
        }
    }

    private void SpawnPreviewCombatPopups()
    {
        if (_host == null || _host.Singularities.Count <= PlayerId) return;
        var (pArena, pIdx) = _host.SlotOf(PlayerId);
        var playerPos = pArena.World.Attractors[pIdx].Position;
        float h = System.MathF.Max(pArena.World.Attractors[pIdx].HorizonRadius, 12f);
        _hud.SpawnCombatText(playerPos + new System.Numerics.Vector2(h * 1.9f, -h * 0.2f), "+4.2e18 Tons\n+Mass Absorbed", new Color(0.96f, 0.98f, 1.0f), 15);
        _hud.SpawnCombatText(playerPos + new System.Numerics.Vector2(h * 2.2f, h * 2.1f), "GRAVITY CRIT!", new Color(1.0f, 0.84f, 0.32f), 20);
    }

    /// <summary>Handles in-run input events forwarded by <see cref="InRunState"/>.</summary>
    public void HandleRunInput(InputEvent e)
    {
        if (_codex.Visible) return;
        if (_crossing.Playing)
        {
            HandleCrossingInput(e);
            return;
        }

        if (IsTutorialDemoMode)
        {
            if (e.IsActionPressed("ui_cancel") || e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
            {
                GetViewport().SetInputAsHandled();
                ExitTutorialDemoToTitle();
                return;
            }
            if (IsTutorialFrozen && (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Space or Key.Enter or Key.KpEnter } ||
                                     e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }))
            {
                GetViewport().SetInputAsHandled();
                ResumeTutorialFromFreeze();
                return;
            }
            if (e is InputEventMouseButton { Pressed: true } demoMb && (demoMb.ButtonIndex == MouseButton.WheelUp || demoMb.ButtonIndex == MouseButton.WheelDown))
            {
                float step = demoMb.ButtonIndex == MouseButton.WheelUp ? 0.9f : 1f / 0.9f;
                _zoom = Mathf.Clamp(_zoom * step, MinZoom, MaxZoom);
            }
            else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Tab or Key.C })
            {
                _codex.ShowCodex();
            }
            return;
        }

        if (e is InputEventJoypadButton || (e is InputEventJoypadMotion jm && Mathf.Abs(jm.AxisValue) > 0.25f))
            _area1Hud.SetControllerMode(true);
        else if (e is InputEventKey || e is InputEventMouseButton)
            _area1Hud.SetControllerMode(false);

        if (IsCampaignRun)
        {
            if (e.IsActionPressed("draft_1")) _draftPressed |= InputCmd.BtnDraft1;
            else if (e.IsActionPressed("draft_2")) _draftPressed |= InputCmd.BtnDraft2;
            else if (e.IsActionPressed("draft_3")) _draftPressed |= InputCmd.BtnDraft3;
            else if (e is InputEventMouseButton { Pressed: true } mbA1)
            {
                if (mbA1.ButtonIndex == MouseButton.WheelUp || mbA1.ButtonIndex == MouseButton.WheelDown)
                {
                    float step = mbA1.ButtonIndex == MouseButton.WheelUp ? 0.92f : 1f / 0.92f;
                    _area1Zoom = Mathf.Clamp(_area1Zoom * step, Area1MinCamDist / Area1BaseCamDist, Area1MaxCamDist / Area1BaseCamDist);
                }
                else if (!TryClickHud(mbA1)) TryPressSlot(e);
            }
            else if (e is InputEventKey { Pressed: true, Echo: false } kA1)
            {
                if (TryPressSlot(e)) return;
                if (kA1.Keycode == Key.Tab || kA1.Keycode == Key.C) _codex.ShowCodex();
                else if (kA1.Keycode == Key.F7) DraftSlowMoInSinglePlayer = !DraftSlowMoInSinglePlayer;
                else if (kA1.Keycode == Key.F8) _hud.AutoDraftEnabled = !_hud.AutoDraftEnabled;
            }
            else if (e is InputEventJoypadButton { Pressed: true } jb)
            {
                if (jb.ButtonIndex == JoyButton.RightShoulder) _skillLatch |= InputCmd.BtnMobility;
                else if (jb.ButtonIndex == JoyButton.LeftShoulder) _skillLatch |= InputCmd.BtnPrimary;
                else if (jb.ButtonIndex == JoyButton.Y) _skillLatch |= InputCmd.BtnUltimate;
            }
            return;
        }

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
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Tab or Key.C })
        {
            _codex.ShowCodex();
        }
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F7 })
        {
            DraftSlowMoInSinglePlayer = !DraftSlowMoInSinglePlayer;
            _hud.ShowNotification(
                DraftSlowMoInSinglePlayer ? "DRAFT SLOW-MO: ENABLED (0.25x)" : "DRAFT SLOW-MO: DISABLED (1.0x)",
                2.5);
        }
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F6 })
        {
            if (_host != null)
            {
                _host.AllowRivalMovement = !_host.AllowRivalMovement;
                AllowRivalMovement = _host.AllowRivalMovement;
                _hud.ShowNotification(
                    AllowRivalMovement ? "RIVAL MOVEMENT: ENABLED" : "RIVAL MOVEMENT: RESTRICTED (FROZEN)",
                    2.5);
            }
        }
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 })
        {
            _hud.ShowRawLogMass = !_hud.ShowRawLogMass;
            _hud.ShowNotification(
                _hud.ShowRawLogMass ? "MASS UNITS: RAW SCIENTIFIC (10^X)" : "MASS UNITS: COSMIC (pg / kg / Mt / M\u2295 / M\u2609)",
                2.5);
        }
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F4 })
        {
            int curTier = _host.Singularities[PlayerId].TierIndex;
            int nextTier = curTier >= ScaleTiers.MaxTier ? ScaleTiers.MinTier : curTier + 1;
            SetupTierPreview(nextTier, dualDuel: true);
            _hud.ShowNotification($"PREVIEW TIER {nextTier}: {HudOverlay.TierClassTitle(nextTier)}", 2.0);
        }
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F8 })
        {
            _hud.AutoDraftEnabled = !_hud.AutoDraftEnabled;
            _hud.ShowNotification(
                _hud.AutoDraftEnabled ? "AUTO-DRAFT: ENABLED (Auto-Select Best Card)" : "AUTO-DRAFT: DISABLED (Manual [1/2/3])",
                2.5);
        }
    }

    /// <summary>Drives autonomous AI simulation behind the Title and Lobby overlays on the fixed 60 Hz physics tick.</summary>
    public void StepAttractModePhysics(double delta)
    {
        if (_simFaulted || _smoke || _host == null || _attractBrain == null) return;
        var p0 = _host.Singularities[PlayerId];
        if (!p0.Alive || _host.Outcome != MatchOutcome.Ongoing)
        {
            // A finished attract-mode host may be restarted behind the lobby.
            // This is not the player's confirmed launch and must not overwrite a checkpoint.
            StartNewRun(PlayerArchetype, RivalCount, WorldSeed, LobbyP2PMode, AllowRivalMovement, writeCheckpoint: false);
            return;
        }
        _arena.Capture();
        var (arena, idx) = _host.SlotOf(PlayerId);
        var cmd = _attractBrain.Decide(arena, idx);
        cmd.Tick = _host.Tick;
        cmd.PlayerId = PlayerId;
        if (p0.DraftOpen) cmd.Buttons |= PickBestDemoDraftButton(p0);
        _host.SubmitInput(cmd);
        _host.Step();
        _audio?.SetSimState(p0.TierIndex, p0.Progress, arena.World.Attractors[idx].OrbitCount, p0.SurgeTicks > 0, p0.JetTicks > 0, muted: true);
    }

    /// <summary>Steps one 60 Hz simulation tick when driven by <see cref="InRunState"/>.</summary>
    public void StepRunPhysics(double delta)
    {
        if (_simFaulted) return;
        try
        {
            if (IsTutorialFrozen || _crossing.Playing || HoldForBossBreak()) return;
            if (_host.Transport is SteamNetTransport steamNet)
            {
                steamNet.PumpToHost(_host);
            }

            int prevTier = _host.Singularities[PlayerId].TierIndex;
            var (prevArena, prevIdx) = _host.SlotOf(PlayerId);
            var prevPos = prevArena.World.Attractors[prevIdx].Position;
            _arena.Capture();
            _host.SubmitInput(BuildInput());
            _draftPressed = 0;
            _host.Step();
            _deathTracker.Tick(_host, PlayerId); // Before the outcome below opens the summary, which shows the cause.
            if (IsTutorialDemoMode)
            {
                AdvanceTutorialDirector();
            }

            var s = _host.Singularities[PlayerId];
            var (myArena, myIdx) = _host.SlotOf(PlayerId);
            if (IsCampaignRun) ProcessCampaignCombatEvents(myArena, myIdx);
            if (_audio != null)
            {
                int evCount = myArena.World.EventCount;
                for (int i = 0; i < evCount; i++)
                {
                    ref readonly var ev = ref myArena.World.Events[i];
                    if (ev.AttractorIndex != myIdx) continue;
                    if (ev.Kind == PhysEventKind.Consumed) _audio.PlayConsume(ev.Mass);
                    else if (ev.Kind == PhysEventKind.ShedHit)
                    {
                        _audio.PlayShedHit();
                        _shakeTrauma = Mathf.Min(1f, _shakeTrauma + 0.55f);
                    }
                }
                for (int i = 0; i < myArena.SkillEventCount; i++)
                {
                    ref readonly var sk = ref myArena.SkillEvents[i];
                    if (sk.PlayerId == PlayerId)
                    {
                        _audio.PlaySkill(sk.Slot);
                        if (sk.Slot == 1 || sk.Slot == 2)
                            _shakeTrauma = Mathf.Min(1f, _shakeTrauma + 0.18f);
                    }
                }
                if (s.TierIndex > prevTier)
                {
                    _audio.PlayAscension();
                    _shakeTrauma = Mathf.Min(1f, _shakeTrauma + 0.75f);
                }
                _audio.SetSimState(s.TierIndex, s.Progress, myArena.World.Attractors[myIdx].OrbitCount, s.SurgeTicks > 0, s.JetTicks > 0);
            }
            if (IsCampaignRun && s.TierIndex > prevTier)
            {
                // Ascend has completed; Area 2 has not stepped yet.
                SaveCampaignCheckpoint();
                BeginCrossing(prevPos, prevArena);
            }
            if (IsCampaignRun && _host.Outcome == MatchOutcome.VictoryAreaCleared && _host.WinnerId == PlayerId && s.Alive)
                RetireCampaignCheckpoint();

            // Classic autosaves retain their existing slot and cloud behavior.
            if (!_smoke && !LobbyP2PMode && !IsTutorialDemoMode && !_host.IsCampaign && s.Alive && s.TierIndex > _lastSavedTier)
            {
                _lastSavedTier = s.TierIndex;
                TrySaveSession();
            }

            if (_smoke && ++_smokeTicks >= 600)
            {
                GD.Print($"SMOKE OK ticks={_host.Tick} tier={s.TierIndex} mass={s.Log10Mass:0.000} level={s.Level} consumed={_host.Consumed[1].Count()}");
                GetTree().Quit(0);
                return;
            }

            if (!_smoke && (_host.Outcome != MatchOutcome.Ongoing || !s.Alive))
            {
                if (IsCampaignRun && _host.Outcome == MatchOutcome.VictoryAreaCleared && s.Alive)
                    return;
                _fsm.TransitionTo<MatchSummaryState>();
            }
        }
        catch (System.Exception ex)
        {
            HandleTickException(ex);
        }
    }

    /// <summary>Updates 3D arena interpolation and camera tracking.</summary>
    public void UpdateRunVisuals(double delta, bool frozen = false)
    {
        if (_simFaulted) return;
        float alpha = (frozen || IsTutorialFrozen) ? 1.0f : Mathf.Clamp((float)Engine.GetPhysicsInterpolationFraction(), 0f, 1f);
        float dt = Mathf.Clamp((float)delta, 0f, 0.05f);
        _arena.PresentationFrozen = frozen || _crossing.Playing;
        if (_crossing.Playing)
        {
            UpdateCrossing(dt);
            return;
        }
        var focus = _arena.GetFocus(PlayerId, alpha, out int tier);
        if (frozen)
        {
            // Capture the final authoritative pose without advancing the world animation or camera.
            _arena.Refresh(tier, 1f, 0f);
            return;
        }
        _arena.Refresh(tier, alpha, dt);

        var s = _host.Singularities[PlayerId];
        Engine.TimeScale = (!IsTutorialDemoMode && !LobbyP2PMode && !_smoke && DraftSlowMoInSinglePlayer && s.DraftOpen) ? 0.25 : 1.0;

        if (IsCampaignRun)
        {
            if (IsOrbitalCampaign)
            {
                // Area 3 uses ArenaView's unscaled cosmic renderer, not the miniature stadium renderer.
                _cam.RotationDegrees = CameraAnglesDeg;
                _cam.Fov = CameraFov;
                float target = OrbitalCameraDistance(s);
                _camDistance = _camDistance < 100f ? target : Mathf.Lerp(_camDistance, target, 1f - Mathf.Exp(-6f * dt));
                _cam.GlobalPosition = focus + _cam.GlobalBasis.Z * _camDistance;
                return;
            }
            float targetA1Dist = Mathf.Clamp(Area1BaseCamDist * _area1Zoom, Area1MinCamDist, Area1MaxCamDist);
            _camDistance = Mathf.Lerp(_camDistance, targetA1Dist, 1f - Mathf.Exp(-6f * dt));
            _shakeTrauma = Mathf.Max(0f, _shakeTrauma - dt * 2.0f);
            Vector3 a1Shake = Vector3.Zero;
            if (_shakeTrauma > 0.001f)
            {
                float t = (float)(Time.GetTicksMsec() * 0.045);
                float amp = _shakeTrauma * _shakeTrauma * Area1CameraShakeStrength;
                a1Shake = _cam.GlobalBasis.X * (Mathf.Sin(t * 2.3f) * amp) + _cam.GlobalBasis.Y * (Mathf.Cos(t * 3.1f) * amp);
            }
            _cam.GlobalPosition = focus + _cam.GlobalBasis.Z * _camDistance + a1Shake;
            return;
        }

        // Camera zoom follows the normalized singularity radius [1,10] along the isometric view vector.
        float targetDist = (220f + 42f * s.Stats.Radius) * _zoom;
        _camDistance = Mathf.Lerp(_camDistance, targetDist, 1f - Mathf.Exp(-3f * (float)delta));
        _shakeTrauma = Mathf.Max(0f, _shakeTrauma - (float)delta * 1.8f);
        Vector3 shakeOff = Vector3.Zero;
        if (_shakeTrauma > 0.001f)
        {
            float t = (float)(Time.GetTicksMsec() * 0.045);
            float amp = _shakeTrauma * _shakeTrauma * (s.Stats.Radius * 1.4f + 5f);
            shakeOff = _cam.GlobalBasis.X * (Mathf.Sin(t * 2.3f) * amp) + _cam.GlobalBasis.Y * (Mathf.Cos(t * 3.1f) * amp);
        }
        if (_showcaseCamOverride)
        {
            _cam.GlobalPosition = _showcaseFocus + _cam.GlobalBasis.Z * _showcaseCamDistance;
        }
        else
        {
            _cam.GlobalPosition = focus + _cam.GlobalBasis.Z * _camDistance + shakeOff;
        }
        if (IsTutorialFrozen)
        {
            _tutorialFreezeRemainingSeconds -= delta;
            _hud.UpdateTutorialCalloutTimer(_tutorialFreezeRemainingSeconds, TutorialFreezeDurationSeconds);
            if (_tutorialFreezeRemainingSeconds <= 0)
            {
                ResumeTutorialFromFreeze();
            }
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
        if (_host == null || LobbyP2PMode || _host.IsCampaign) return false;
        uint? tick = _host.Tick;
        int? tier = _host.Singularities.Count > PlayerId
            ? _host.Singularities[PlayerId].TierIndex
            : null;
        try
        {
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

            if (CloudStorage != null && CloudStorage.IsCloudEnabled)
            {
                string remoteName = Path.GetFileName(savePath);
                SaveStore.SyncToCloud(savePath, remoteName, CloudStorage, Log.Current);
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

    /// <summary>Attempts to restore a missing or corrupted session save from Steam Cloud storage.</summary>
    public bool TryRestoreSessionFromCloud(int slot = 0, string? overridePath = null)
    {
        if (CloudStorage == null || !CloudStorage.IsCloudEnabled) return false;
        string savePath = overridePath ?? Path.Combine(ProjectSettings.GlobalizePath("user://saves"), $"session_slot_{slot}.sav");
        string remoteName = Path.GetFileName(savePath);
        return SaveStore.TryRestoreFromCloud(savePath, remoteName, CloudStorage, Log.Current);
    }

    /// <summary>
    /// Loads a saved single-player session from disk, falling back to Steam Cloud restoration if the local save
    /// and backup are missing or corrupt.
    /// </summary>
    public bool TryLoadSession(out SessionData? loadedData, int slot = 0, string? overridePath = null)
    {
        loadedData = null;
        string savePath = overridePath ?? Path.Combine(ProjectSettings.GlobalizePath("user://saves"), $"session_slot_{slot}.sav");

        // If local save is missing, attempt restoration from Steam Cloud before loading
        if (!File.Exists(savePath) && !File.Exists(savePath + ".bak"))
        {
            TryRestoreSessionFromCloud(slot, overridePath);
        }

        try
        {
            loadedData = SaveCodec.Load(savePath, SaveCodec.DecodeSession, Log.Current);
            return true;
        }
        catch (System.Exception ex) when (ex is SaveCorruptException or FileNotFoundException)
        {
            // Primary and .bak failed; attempt restoration from Steam Cloud
            if (TryRestoreSessionFromCloud(slot, overridePath))
            {
                try
                {
                    loadedData = SaveCodec.Load(savePath, SaveCodec.DecodeSession, Log.Current);
                    return true;
                }
                catch (System.Exception cloudEx)
                {
                    Log.Error("Save", $"Failed loading session '{savePath}' after Steam Cloud restoration.", cloudEx);
                }
            }
            Log.Warn("Save", $"Could not load session '{savePath}': {ex.Message}");
            return false;
        }
    }

    /// <summary>Loads and resumes a saved session, rebinding SimHost, ArenaView, and HudOverlay.</summary>
    public bool TryResumeSavedSession(int slot = 0, string? overridePath = null)
    {
        if (!TryLoadSession(out var data, slot, overridePath) || data == null ||
            data.Ruleset != (int)ArenaRuleset.ClassicArena) return false;
        _host = SessionSerializer.Restore(data);
        _simFaulted = false;
        _lastSavedTier = _host.Singularities.Count > PlayerId ? _host.Singularities[PlayerId].TierIndex : 1;
        ApplyRulesetCameraAndBind();
        _arena.Capture();
        SetPhysicsProcess(true);
        return true;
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

        if (IsCampaignRun)
        {
            return _pilot != null ? PilotInput() : BuildCampaignInput();
        }

        var s = _host.Singularities[PlayerId];
        if (IsTutorialDemoMode)
        {
            var (demoArena, demoIdx) = _host.SlotOf(PlayerId);
            cmd = _demoBrain!.Decide(demoArena, demoIdx);
            cmd.Tick = _host.Tick;
            cmd.PlayerId = PlayerId;

            if (_tutorialStep < 5)
            {
                cmd.Buttons = 0;
            }

            if (_tutorialForcedButtons != 0)
            {
                cmd.Buttons |= _tutorialForcedButtons;
                _tutorialForcedButtons = 0;
            }

            var demoSingularity = _host.Singularities[PlayerId];
            if (demoSingularity.DraftOpen && _tutorialStep > 5)
            {
                cmd.Buttons |= PickBestDemoDraftButton(demoSingularity);
            }
            return cmd;
        }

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
        if (_hud.AutoDraftEnabled && s.DraftOpen)
        {
            _autoDraftDelayTicks++;
            if (_autoDraftDelayTicks >= 75) // 1.25s at 60 Hz
            {
                b |= PickBestDemoDraftButton(s);
                _autoDraftDelayTicks = 0;
            }
        }
        else
        {
            _autoDraftDelayTicks = 0;
        }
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
    private bool TryGetMouseWorldPos(out Vector2 worldXz) =>
        TryGetScreenWorldPos(GetViewport().GetMousePosition(), out worldXz);

    private bool TryGetScreenWorldPos(Vector2 screenPosition, out Vector2 worldXz)
    {
        var from = _cam.ProjectRayOrigin(screenPosition);
        var dir = _cam.ProjectRayNormal(screenPosition);
        if (Mathf.Abs(dir.Y) < 1e-4f) { worldXz = Vector2.Zero; return false; }
        float t = -from.Y / dir.Y;
        if (t < 0f) { worldXz = Vector2.Zero; return false; }
        Vector3 hit = from + dir * t;
        worldXz = new Vector2(hit.X, hit.Z);
        return true;
    }

    private InputCmd BuildCampaignInput()
    {
        var cmd = new InputCmd { Tick = _host.Tick, PlayerId = PlayerId };
        float camYawRad = Mathf.DegToRad(_cam.RotationDegrees.Y);

        Vector2 joyMove = Input.GetVector("move_left", "move_right", "move_up", "move_down");
        Vector2 rawMove = joyMove.LengthSquared() > 0.04f ? joyMove : MoveKeys();
        var click = StepMouseControls(steering: rawMove != Vector2.Zero);
        Vector2 mv = rawMove != Vector2.Zero ? rawMove.Rotated(-camYawRad) : new Vector2(click.Move.X, click.Move.Y);
        cmd.Move = new System.Numerics.Vector2(mv.X, mv.Y);

        Vector2 stick = Input.GetVector("aim_left", "aim_right", "aim_up", "aim_down");
        Vector2 aim;
        if (stick.LengthSquared() >= 0.09f)
        {
            aim = stick.Rotated(-camYawRad);
        }
        else if (TryGetMouseWorldPos(out var hitMeters))
        {
            var (arena, idx) = _host.SlotOf(PlayerId);
            var p = arena.World.Attractors[idx].Position;
            float simPerWorld = arena.Orbital != null ? 1f : 10f;
            aim = new Vector2(hitMeters.X * simPerWorld - p.X, hitMeters.Y * simPerWorld - p.Y);
        }
        else
        {
            aim = mv;
        }
        if (click.Lash) aim = new Vector2(click.Aim.X, click.Aim.Y);
        if (aim.LengthSquared() < 1e-4f) aim = Vector2.Right;
        cmd.Aim = new System.Numerics.Vector2(aim.X, aim.Y);

        ushort b = (ushort)(_draftPressed | _skillLatch | HeldSkills());
        _skillLatch = 0;
        if (StillHoldingFromCrossing()) return cmd;
        if (click.Lash || Input.GetJoyAxis(0, JoyAxis.TriggerRight) > 0.5f)
            b |= InputCmd.BtnLash;
        if (Input.GetJoyAxis(0, JoyAxis.TriggerLeft) > 0.5f)
            b |= InputCmd.BtnOffensive;
        if (Input.IsJoyButtonPressed(0, JoyButton.RightShoulder))
            b |= InputCmd.BtnMobility;
        if (Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder))
            b |= InputCmd.BtnPrimary;
        if (Input.IsJoyButtonPressed(0, JoyButton.Y))
            b |= InputCmd.BtnUltimate;

        cmd.Buttons = b;
        return cmd;
    }

    private void ProcessCampaignCombatEvents(Arena arena, int attractorIndex)
    {
        if (_area1Hud.RecordCombatEvents(arena, attractorIndex))
            _shakeTrauma = Mathf.Min(1f, _shakeTrauma + .35f);
        ProcessAbyssEvents(arena, attractorIndex);
    }

    // Explicit CLI-only exercise: actual Core lash events, not fake popup calls.
    // Keep simulation frozen during screen evidence; restart validates pool reset.
    private async Task RunArea1FeedbackCaptureAsync()
    {
        try
        {
            string gameDir = ProjectSettings.GlobalizePath("res://");
            string outDir = Path.GetFullPath(Path.Combine(gameDir, "..", ".agents", "artifacts", "area1_captures"));
            Directory.CreateDirectory(outDir);
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetSize(new Vector2I(1920, 1080));
            GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
            await WaitFramesAsync(6);
            _fsm.SetPhysicsProcess(false);
            var (arena, index) = _host.SlotOf(PlayerId);
            var world = arena.World;
            var playerPos = world.Attractors[index].Position;
            int target = -1;
            for (int i = 0; i < world.BodyCount; i++)
            {
                var b = world.Bodies[i];
                if (b.Alive != 0 && b.VisualType == BioVisual.CrawlingMite && b.ArmorPlates >= 2)
                {
                    target = i;
                    break;
                }
            }
            if (target < 0) throw new System.InvalidOperationException("No armored mite in capture world");
            // Place an existing real target within the lash cone in the spawn
            // basin; normal play never runs this diagnostic setup.
            world.Bodies[target].Position = playerPos + new System.Numerics.Vector2(145f, 0f);
            world.Bodies[target].Velocity = System.Numerics.Vector2.Zero;
            _arena.Capture();
            _host.Step();
            // Real lash invokes the Core's own armor stripping and event emission.
            int first = world.StepGravitationalLash(index, System.Numerics.Vector2.UnitX);
            int second = world.StepGravitationalLash(index, System.Numerics.Vector2.UnitX);
            int strips = 0;
            for (int i = 0; i < world.EventCount; i++)
                if (world.Events[i].Kind == PhysEventKind.ArmorStripped && world.Events[i].AttractorIndex == index) strips++;
            if (first < 0 || second != first || strips != 2) throw new System.InvalidOperationException($"Expected two real armor strip events, got {strips} (hits {first},{second})");
            long allocBefore = System.GC.GetAllocatedBytesForCurrentThread();
            ProcessCampaignCombatEvents(arena, index);
            long hitBytes = System.GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            // The regular production event path consumes each tick only once.
            ProcessCampaignCombatEvents(arena, index);
            _arena.Capture();
            await WaitFramesAsync(1);
            await CaptureViewportPngAsync(Path.Combine(outDir, "area1_combat_feedback_1080p.png"));
            int bars = _area1Hud.DrawnHitBars, flashes = _area1Hud.DrawnHitFlashes, numbers = _area1Hud.DrawnDamageNumbers;
            if (bars != 1 || flashes != 1 || numbers != strips || hitBytes != 0) throw new System.InvalidOperationException($"Expected visible feedback: bars={bars} flashes={flashes} numbers={numbers} bytes={hitBytes}");
            // Reused body slot: a different identity must not inherit the old bar or flash.
            world.Bodies[first].EntityId ^= 1u;
            await WaitFramesAsync(1);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (_area1Hud.DrawnHitBars != 0 || _area1Hud.DrawnHitFlashes != 0)
                throw new System.InvalidOperationException("Stale feedback attached to a different entity");
            StartNewRun(PlayerArchetype, 0, WorldSeed, false, AllowRivalMovement, ArenaRuleset.CampaignStadium);
            if (_area1Hud.HasActiveCombatFeedback || _area1Hud.DrawnDamageNumbers != 0 || _area1Hud.DrawnHitBars != 0 || _area1Hud.DrawnHitFlashes != 0 || _shakeTrauma != 0f)
                throw new System.InvalidOperationException("Stale combat feedback after StartNewRun");
            await WaitFramesAsync(2);
            await CaptureViewportPngAsync(Path.Combine(outDir, "area1_combat_feedback_reset_1080p.png"));
            GD.Print($"D06 FEEDBACK OK realArmorEvents={strips} bars={bars} flashes={flashes} damageNumbers={numbers} hitBytes={hitBytes} identityReuse=0 reset=0");
            GetTree().Quit(0);
        }
        catch (System.Exception ex)
        {
            GD.PushError($"D06 FEEDBACK FAILED: {ex}");
            GetTree().Quit(1);
        }
    }

    private async Task RunArea1CaptureSuiteAsync(bool deckMode)
    {
        string gameDir = ProjectSettings.GlobalizePath("res://");
        string outDir = Path.GetFullPath(Path.Combine(gameDir, "..", ".agents", "artifacts", "area1_captures"));
        Directory.CreateDirectory(outDir);

        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        // Explicit capture modifier only; the existing deck capture keeps 1280x800 by default.
        bool deck1080p = deckMode && System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--capture-area1-deck-1080p") >= 0;
        Vector2I targetRes = deckMode && !deck1080p ? new Vector2I(1280, 800) : new Vector2I(1920, 1080);
        DisplayServer.WindowSetSize(targetRes);
        GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
        await WaitFramesAsync(6);

        var arena = _host.GetArena(ScaleTiers.MinTier);
        var player = _host.Singularities[PlayerId];

        if (deckMode)
        {
            // Capture-only keyboard variant; normal input remains unchanged.
            bool deckKeyboard = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--capture-area1-deck-kbm") >= 0;
            _area1Hud.SetControllerMode(!deckKeyboard);
            BreakAllBioAnchorsAndOpenSanctum(arena);
            player.Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.72 * ScaleTiers.DecadesPerTier;
            player.SocketCore(0);
            player.SocketCore(3);
            player.RecomputeMods();
            player.RecomputeStats();
            _host.Place(PlayerId, 1, new System.Numerics.Vector2(358f, 18f));
            TriggerDebugDraftIfAvailable();
            _arena.Capture();
            await WaitPhysicsTicksAsync(4);
            await WaitFramesAsync(6);
            CheckArea1CaptureProjection(-1);
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--area1-draft-audit") >= 0)
            {
                try
                {
                    _area1Hud.AuditDraftCards(new Vector2(1280f, 720f));
                    _area1Hud.AuditDraftCards(new Vector2(1280f, 800f));
                    _area1Hud.AuditDraftCards(new Vector2(1920f, 1080f));
                    AuditDraftInputBindings(!deckKeyboard);
                }
                catch (System.Exception ex)
                {
                    GD.PushError("D36 AUDIT FAILED: " + ex);
                    GetTree().Quit(1);
                    return;
                }
            }
            string captureName = deck1080p ? "area1_deck_draft_1080p" : "area1_deck_draft_1280x800";
            await CaptureViewportPngAsync(Path.Combine(outDir, captureName + (deckKeyboard ? "_kbm" : "") + ".png"));
            GetTree().Quit(0);
            return;
        }

        // 1. Spawn Basin (1920x1080)
        await WaitFramesAsync(10);
        CheckArea1CaptureProjection(-2);
        await CaptureViewportPngAsync(Path.Combine(outDir, "area1_spawn_1080p.png"));

        // 2. Midfield Anchor Combat (1920x1080)
        player.Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.42 * ScaleTiers.DecadesPerTier;
        player.SurgeTicks = 60;
        player.RecomputeStats();
        _host.Place(PlayerId, 1, new System.Numerics.Vector2(168f, -14f));
        _arena.Capture();
        _host.SubmitInput(new InputCmd
        {
            Tick = _host.Tick,
            PlayerId = PlayerId,
            Move = new System.Numerics.Vector2(0.8f, 0.2f),
            Aim = new System.Numerics.Vector2(1f, 0.2f),
            Buttons = InputCmd.BtnLash,
        });
        _host.Step();
        ProcessCampaignCombatEvents(arena, _host.SlotOf(PlayerId).Item2);
        await WaitPhysicsTicksAsync(6);
        await WaitFramesAsync(6);
        await CaptureViewportPngAsync(Path.Combine(outDir, "area1_midfield_combat_1080p.png"));

        // 3. Boss & East Rift (1920x1080)
        BreakAllBioAnchorsAndOpenSanctum(arena);
        player.Log10Mass = ScaleTiers.FloorLog10Mass(1) + 0.78 * ScaleTiers.DecadesPerTier;
        player.RecomputeStats();
        _host.Place(PlayerId, 1, new System.Numerics.Vector2(358f, 16f));
        _arena.Capture();
        _host.SubmitInput(new InputCmd
        {
            Tick = _host.Tick,
            PlayerId = PlayerId,
            Move = new System.Numerics.Vector2(0.8f, -0.1f),
            Aim = new System.Numerics.Vector2(1f, -0.15f),
            Buttons = InputCmd.BtnLash,
        });
        _host.Step();
        ProcessCampaignCombatEvents(arena, _host.SlotOf(PlayerId).Item2);
        await WaitPhysicsTicksAsync(6);
        await WaitFramesAsync(6);
        await CaptureViewportPngAsync(Path.Combine(outDir, "area1_boss_rift_1080p.png"));
        // Optional presentation-only evidence: all map corners at maximum zoom-out.
        // This executes only from the explicit CLI capture suite, never during play.
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--capture-area1-corners") >= 0 &&
            arena.StadiumMap is { } map)
        {
            _area1Zoom = Area1MaxCamDist / Area1BaseCamDist;
            _camDistance = Area1MaxCamDist;
            var half = map.HalfExtents;
            for (int corner = 0; corner < 4; corner++)
            {
                float x = ((corner & 1) == 0 ? -1f : 1f) * (half.X - 30f);
                float z = ((corner & 2) == 0 ? -1f : 1f) * (half.Y - 30f);
                _host.Place(PlayerId, 1, new System.Numerics.Vector2(x, z));
                _arena.Capture();
                await WaitPhysicsTicksAsync(2);
                await WaitFramesAsync(8);
                CheckArea1CaptureProjection(corner);
                await CaptureViewportPngAsync(Path.Combine(outDir, $"area1_corner_{corner}_1080p.png"));
            }
        }

        GetTree().Quit(0);
    }

    // CLI capture-only: feed the actual campaign input handler one keyboard
    // and one gamepad event per choice, inspect its latch, then restore it.
    private void AuditDraftInputBindings(bool controllerMode)
    {
        ushort saved = _draftPressed;
        try
        {
            for (int i = 0; i < 3; i++)
            {
                ushort expected = i == 0 ? InputCmd.BtnDraft1 : i == 1 ? InputCmd.BtnDraft2 : InputCmd.BtnDraft3;
                _draftPressed = 0;
                var key = new InputEventKey { PhysicalKeycode = (Key)(49 + i), Pressed = true };
                HandleRunInput(key);
                bool keyboardOk = _draftPressed == expected && !_area1Hud.IsControllerMode;
                _draftPressed = 0;
                var pad = new InputEventJoypadButton { ButtonIndex = (JoyButton)(i == 0 ? 13 : i == 1 ? 11 : 14), Pressed = true };
                HandleRunInput(pad);
                bool padOk = _draftPressed == expected && _area1Hud.IsControllerMode;
                if (!keyboardOk || !padOk) throw new System.InvalidOperationException($"D36 draft input {i + 1} mismatch");
                GD.Print($"D36 INPUT PASS choice={i + 1} keyboard={keyboardOk} controller={padOk} latch={expected}");
            }
        }
        finally
        {
            _draftPressed = saved;
            _area1Hud.SetControllerMode(controllerMode);
        }
    }

    // CLI-only validation of the same mouse ray intersection used in BuildCampaignInput.
    // The stick transform is checked against camera axes, and corner rays against the abyss floor.
    private void CheckArea1CaptureProjection(int corner)
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        float maxError = 0f;
        float maxFloorX = 0f;
        float maxFloorZ = 0f;
        bool valid = true;
        for (int i = 0; i < 4; i++)
        {
            Vector2 screen = new((i & 1) == 0 ? 0f : size.X, (i & 2) == 0 ? 0f : size.Y);
            if (!TryGetScreenWorldPos(screen, out Vector2 ground))
                valid = false;
            else
                maxError = Mathf.Max(maxError, _cam.UnprojectPosition(new Vector3(ground.X, 0f, ground.Y)).DistanceTo(screen));
            Vector3 origin = _cam.ProjectRayOrigin(screen);
            Vector3 ray = _cam.ProjectRayNormal(screen);
            float floorT = Mathf.Abs(ray.Y) < 1e-4f ? -1f : (-23f - origin.Y) / ray.Y;
            if (floorT < 0f)
                valid = false;
            else
            {
                Vector3 hit = origin + ray * floorT;
                maxFloorX = Mathf.Max(maxFloorX, Mathf.Abs(hit.X));
                maxFloorZ = Mathf.Max(maxFloorZ, Mathf.Abs(hit.Z));
            }
        }
        float yaw = Mathf.DegToRad(_cam.RotationDegrees.Y);
        Vector2 cameraRight = new Vector2(_cam.GlobalBasis.X.X, _cam.GlobalBasis.X.Z).Normalized();
        Vector2 cameraDown = new Vector2(_cam.GlobalBasis.Z.X, _cam.GlobalBasis.Z.Z).Normalized();
        float stickRight = Vector2.Right.Rotated(-yaw).Dot(cameraRight);
        float stickDown = Vector2.Down.Rotated(-yaw).Dot(cameraDown);
        bool passed = valid && maxError < 0.5f && maxFloorX <= 160f && maxFloorZ <= 130f &&
            stickRight > 0.999f && stickDown > 0.999f;
        GD.Print($"[Area1Capture] {(passed ? "PASS" : "FAIL")} corner={corner} mouseErrorPx={maxError:F3} floorAbs=({maxFloorX:F2},{maxFloorZ:F2}) stickDot=({stickRight:F4},{stickDown:F4})");
    }

    private static void BreakAllBioAnchorsAndOpenSanctum(Arena arena)
    {
        var map = arena.StadiumMap;
        if (map == null) return;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].VisualType == BioVisual.BioticGenerator)
                arena.World.Bodies[i].Alive = 0;
        }
        arena.Step();
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].VisualType == BioVisual.MitoticLeviathan)
            {
                arena.World.Bodies[i].Strain = 0.22f;
                arena.World.Bodies[i].ArmorPlates = 4;
                break;
            }
        }
    }

    /// <summary>Projects the mouse onto the XZ gameplay plane and returns the direction from the player.</summary>
    private Vector2 MouseAim()
    {
        if (!TryGetMouseWorldPos(out var hit)) return Vector2.Zero;
        var (arena, idx) = _host.SlotOf(PlayerId);
        var p = arena.World.Attractors[idx].Position;
        return new Vector2(hit.X - p.X, hit.Y - p.Y);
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
