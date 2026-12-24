using System;
using System.Collections.Generic;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Physics;
using Accretion.Core.Sim;
using Accretion.Core.World;

namespace Accretion.Game;

/// <summary>
/// Sci-fi chamfered ARPG HUD matching the Accretion visual specification with zero per-frame heap allocations:
/// 1) Top-Center Chamfered Boss Frame (boss name and integrity)
/// 2) Top-Right Chamfered Pill Badges ("STEAM/CO-OP" &amp; "P2: C-OP/RIVAL")
/// 3) Bottom-Left ("Core_Alpha") &amp; Bottom-Right ("P2: Orbit_Nexus") Dual Radial Gauges + Angled Status Bars + Charge Pips
/// 4) Bottom-Center Trapezoidal "Core Mutations" Dock (5 slots + "Graviton Burst" &amp; "Nucleus Shear") + "SCALE: ACCRETING" Progress Bar
/// 5) World-Space Floating Combat Telemetry ("14,240 MAS CRIT", "4.2G Shift", "P2: Orbit_Nexus", "Micro-Cellular Debris")
/// </summary>
public partial class HudOverlay : CanvasLayer
{
    public const int FontSize = 22;
    public const int TitleFontSize = 26;
    private const int MutationSlotCount = 5;
    private const int CombatPoolSize = 20;

    private static readonly string[] DraftKeys = { "1 / D-Pad \u25C4", "2 / D-Pad \u25B2", "3 / D-Pad \u25BA" };
    private static readonly string[] SlotTitles = { "Graviton Burst", "Nucleus Shear", "", "", "" };

    public bool ShowRawLogMass { get; set; }
    public bool AutoDraftEnabled { get; set; }
    public string LastWarningText { get; private set; } = string.Empty;
    public Camera3D? Camera;

    private SimHost? _host;
    private int _playerId;

    // 1. Top-Center Boss Bar
    private SovereignBossBar _bossBar = null!;

    // 2. Top-Right Badges
    private CoopBadgeCluster _coopBadges = null!;

    // 3. Corner Dual Radial Gauges (Bottom-Left Core_Alpha, Bottom-Right P2: Orbit_Nexus)
    private CornerGaugeWidget _leftGauge = null!;
    private CornerGaugeWidget _rightGauge = null!;

    // 4. Bottom-Center Trapezoidal Core Mutations Dock + Scale Progress Strip
    private MutationDockWidget _mutationDock = null!;
    private readonly MutationSlotIcon[] _slotIcons = new MutationSlotIcon[MutationSlotCount];
    private ScaleStripWidget _scaleStrip = null!;

    // 5. World-Space Telemetry Layer & Pooled Combat Text
    private ThreatLayer _threats = null!;
    private readonly CombatPopup[] _combatPool = new CombatPopup[CombatPoolSize];
    private readonly Label[] _combatTopLabels = new Label[CombatPoolSize];
    private readonly Label[] _combatSubLabels = new Label[CombatPoolSize];
    private int _combatCursor;
    private double _critCooldownSeconds;
    private double _shiftCooldownSeconds;
    private int _prevPlayerConsumed;

    // Draft Cards, Notifications & Tutorial Callouts
    private Control _draftRow = null!;
    private Label _draftHeaderLabel = null!;
    private readonly PanelContainer[] _cardPanels = new PanelContainer[3];
    private readonly Label[] _cardLabels = new Label[3];
    private Label _warningLabel = null!;
    private double _warningRemainingSeconds;
    private PanelContainer _demoBannerPanel = null!;
    private PanelContainer _tutorialCalloutPanel = null!;
    private bool _tutorialVisible;
    private Label _tutorialTitleLabel = null!;
    private Label _tutorialBodyLabel = null!;
    private ProgressBar _tutorialTimerBar = null!;
    private Label _tutorialFooterLabel = null!;

    // Change-detection caches
    private int _lastTier = -1;
    private int _lastMassBucket = int.MinValue;
    private int _lastLeftHash = int.MinValue;
    private int _lastRightHash = int.MinValue;
    private int _lastBossBucket = int.MinValue;
    private bool _lastBossVisible;
    private bool _lastDraftOpen;
    private int _lastDraftHash = int.MinValue;
    private uint _lastArenaTick = uint.MaxValue;
    private bool _built;

    private struct CombatPopup
    {
        public bool Active;
        public System.Numerics.Vector2 WorldPos;
        public float OffsetY;
        public float Age;
        public float Duration;
        public bool HasSub;
    }

    public void Bind(SimHost host, int playerId)
    {
        _host = host;
        _playerId = playerId;
        _lastTier = -1;
        _lastMassBucket = int.MinValue;
        _lastLeftHash = int.MinValue;
        _lastRightHash = int.MinValue;
        _lastBossBucket = int.MinValue;
        _lastBossVisible = false;
        _lastDraftOpen = false;
        _lastDraftHash = int.MinValue;
        _lastArenaTick = uint.MaxValue;
        _critCooldownSeconds = 0.0;
        _shiftCooldownSeconds = 0.0;
        _prevPlayerConsumed = playerId >= 0 && playerId < host.Singularities.Count ? host.Singularities[playerId].ConsumedCount : 0;

        if (!_built)
        {
            _built = true;
            Build();
        }

        ClearCombatText();
        if (_draftRow != null) _draftRow.Visible = false;
        if (_demoBannerPanel != null) _demoBannerPanel.Visible = false;
        HideTutorialCallout();
    }

    public void SetTutorialDemoMode(bool active)
    {
        if (_demoBannerPanel != null) _demoBannerPanel.Visible = active;
        if (!active) HideTutorialCallout();
    }

    public void ShowTutorialCallout(string title, string body, double durationSeconds)
    {
        if (_tutorialCalloutPanel == null) return;
        _tutorialTitleLabel.Text = title;
        _tutorialBodyLabel.Text = body;
        _tutorialTimerBar.Value = durationSeconds > 0 ? 1.0 : 0.0;
        _tutorialCalloutPanel.Visible = true;
        _tutorialVisible = true;
        if (_draftRow != null) _draftRow.Visible = false;
    }

    public void UpdateTutorialCalloutTimer(double remainingSeconds, double totalSeconds)
    {
        if (_tutorialTimerBar == null) return;
        _tutorialTimerBar.Value = totalSeconds > 0 ? Math.Clamp(remainingSeconds / totalSeconds, 0.0, 1.0) : 0.0;
    }

    public void HideTutorialCallout()
    {
        _tutorialVisible = false;
        if (_tutorialCalloutPanel != null) _tutorialCalloutPanel.Visible = false;
    }

    public void ShowSaveWarning(string message, double durationSeconds = 6.0)
    {
        LastWarningText = message;
        if (_warningLabel != null)
        {
            _warningLabel.Text = $"\u26A0 {message}";
            _warningLabel.Visible = true;
            _warningRemainingSeconds = durationSeconds;
        }
    }

    public void ShowNotification(string message, double durationSeconds = 2.5)
    {
        LastWarningText = message;
        if (_warningLabel != null)
        {
            _warningLabel.Text = message;
            _warningLabel.Visible = !string.IsNullOrEmpty(message) && durationSeconds > 0.0;
            _warningRemainingSeconds = durationSeconds;
        }
    }

    public void ClearNotification()
    {
        _warningRemainingSeconds = 0;
        if (_warningLabel != null) _warningLabel.Visible = false;
    }

    public void ClearCombatText(double suppressAutoSeconds = 2.0)
    {
        for (int i = 0; i < CombatPoolSize; i++)
        {
            _combatPool[i].Active = false;
            if (_combatTopLabels[i] != null) _combatTopLabels[i].Visible = false;
            if (_combatSubLabels[i] != null) _combatSubLabels[i].Visible = false;
        }
        _critCooldownSeconds = suppressAutoSeconds;
        _shiftCooldownSeconds = suppressAutoSeconds;
    }

    public void PushSystemLog(string message, Color color)
    {
        // Kept for compatibility with GameRoot / state transitions
    }

    public void SpawnCombatText(System.Numerics.Vector2 worldXz, string text, Color color, int fontSize = 18)
    {
        SpawnTelemetryPopup(worldXz, text, color, string.Empty, color, fontSize, fontSize);
    }

    public void SpawnTelemetryPopup(
        System.Numerics.Vector2 worldXz,
        string topLine,
        Color topColor,
        string subLine,
        Color subColor,
        int topFontSize = 17,
        int subFontSize = 24,
        float duration = 1.65f)
    {
        if (!_built) return;
        int slot = _combatCursor;
        _combatCursor = (_combatCursor + 1) % CombatPoolSize;

        ref var p = ref _combatPool[slot];
        p.Active = true;
        p.WorldPos = worldXz;
        p.OffsetY = 0f;
        p.Age = 0f;
        p.Duration = duration;
        p.HasSub = !string.IsNullOrEmpty(subLine);

        var topLbl = _combatTopLabels[slot];
        topLbl.Text = topLine;
        topLbl.AddThemeFontSizeOverride("font_size", topFontSize);
        topLbl.AddThemeColorOverride("font_color", topColor);
        topLbl.Modulate = Colors.White;
        topLbl.Visible = !string.IsNullOrEmpty(topLine);

        var subLbl = _combatSubLabels[slot];
        subLbl.Text = subLine;
        subLbl.AddThemeFontSizeOverride("font_size", subFontSize);
        subLbl.AddThemeColorOverride("font_color", subColor);
        subLbl.Modulate = Colors.White;
        subLbl.Visible = p.HasSub;
    }

    private static Label MakeLabel(string text, int size = FontSize, int outline = 3)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.94f));
        l.AddThemeConstantOverride("outline_size", outline);
        return l;
    }

    private static StyleBoxFlat BuildBarStyle(Color col, Color borderCol, int borderW = 0, int radius = 3)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = col,
            BorderColor = borderCol,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
        };
        if (borderW > 0) sb.SetBorderWidthAll(borderW);
        return sb;
    }

    private static StyleBoxFlat BuildGlassStyle(Color bgCol, Color borderCol, int leftBorder = 1, int otherBorders = 1, int radius = 6, int padX = 14, int padY = 10) => new()
    {
        BgColor = bgCol,
        BorderColor = borderCol,
        BorderWidthLeft = leftBorder,
        BorderWidthRight = otherBorders,
        BorderWidthTop = otherBorders,
        BorderWidthBottom = otherBorders,
        CornerRadiusTopLeft = radius,
        CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius,
        CornerRadiusBottomRight = radius,
        ContentMarginLeft = padX,
        ContentMarginRight = padX,
        ContentMarginTop = padY,
        ContentMarginBottom = padY,
    };

    private void Build()
    {
        var root = new Control { Name = "Root" };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(root);

        // World-space telemetry layer + pooled floating combat popups
        _threats = new ThreatLayer { Name = "ThreatLayer", MouseFilter = Control.MouseFilterEnum.Ignore };
        _threats.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_threats);

        for (int i = 0; i < CombatPoolSize; i++)
        {
            var topLbl = MakeLabel("", 17, 4);
            topLbl.HorizontalAlignment = HorizontalAlignment.Center;
            topLbl.CustomMinimumSize = new Vector2(160, 24);
            topLbl.Visible = false;
            topLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
            _threats.AddChild(topLbl);
            _combatTopLabels[i] = topLbl;

            var subLbl = MakeLabel("", 24, 5);
            subLbl.HorizontalAlignment = HorizontalAlignment.Center;
            subLbl.CustomMinimumSize = new Vector2(160, 30);
            subLbl.Visible = false;
            subLbl.MouseFilter = Control.MouseFilterEnum.Ignore;
            _threats.AddChild(subLbl);
            _combatSubLabels[i] = subLbl;
        }

        // 1. Top-Center Sovereign Boss Frame
        _bossBar = new SovereignBossBar { Name = "SovereignBossBar", MouseFilter = Control.MouseFilterEnum.Ignore };
        _bossBar.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _bossBar.OffsetLeft = -380;
        _bossBar.OffsetRight = 380;
        _bossBar.OffsetTop = 10;
        _bossBar.OffsetBottom = 74;
        root.AddChild(_bossBar);

        // 2. Top-Right STEAM/CO-OP & P2: C-OP/RIVAL Badges
        _coopBadges = new CoopBadgeCluster { Name = "CoopBadges", MouseFilter = Control.MouseFilterEnum.Ignore };
        _coopBadges.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _coopBadges.OffsetLeft = -270;
        _coopBadges.OffsetRight = 0;
        _coopBadges.OffsetTop = 14;
        _coopBadges.OffsetBottom = 104;
        root.AddChild(_coopBadges);

        // 3. Bottom-Left Core_Alpha Dual Radial Gauge
        _leftGauge = new CornerGaugeWidget(isRight: false) { Name = "CoreAlphaGauge", MouseFilter = Control.MouseFilterEnum.Ignore };
        _leftGauge.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _leftGauge.OffsetLeft = 18;
        _leftGauge.OffsetRight = 460;
        _leftGauge.OffsetTop = -176;
        _leftGauge.OffsetBottom = -12;
        root.AddChild(_leftGauge);

        // 4. Bottom-Right P2: Orbit_Nexus Dual Radial Gauge
        _rightGauge = new CornerGaugeWidget(isRight: true) { Name = "OrbitNexusGauge", MouseFilter = Control.MouseFilterEnum.Ignore };
        _rightGauge.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _rightGauge.OffsetLeft = -460;
        _rightGauge.OffsetRight = -18;
        _rightGauge.OffsetTop = -176;
        _rightGauge.OffsetBottom = -12;
        root.AddChild(_rightGauge);

        // 5. Bottom-Center Core Mutations Trapezoidal Dock + Scale Strip
        BuildCenterMutationDock(root);

        // Draft, Notification & Tutorial Overlays
        BuildBannersAndDraft(root);
    }

    private void BuildCenterMutationDock(Control root)
    {
        var dockRoot = new Control { Name = "CoreMutationsRoot", MouseFilter = Control.MouseFilterEnum.Ignore };
        dockRoot.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        dockRoot.OffsetLeft = -335;
        dockRoot.OffsetRight = 335;
        dockRoot.OffsetTop = -168;
        dockRoot.OffsetBottom = -6;
        root.AddChild(dockRoot);

        _mutationDock = new MutationDockWidget { Name = "MutationDockFrame", MouseFilter = Control.MouseFilterEnum.Ignore };
        _mutationDock.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _mutationDock.OffsetLeft = -225;
        _mutationDock.OffsetRight = 225;
        _mutationDock.OffsetTop = 2;
        _mutationDock.OffsetBottom = 124;
        dockRoot.AddChild(_mutationDock);

        var dockLbl = MakeLabel("Core Mutations", 14, 3);
        dockLbl.HorizontalAlignment = HorizontalAlignment.Center;
        dockLbl.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        dockLbl.OffsetLeft = -110;
        dockLbl.OffsetRight = 110;
        dockLbl.OffsetTop = 4;
        dockLbl.OffsetBottom = 26;
        dockLbl.AddThemeColorOverride("font_color", new Color(0.86f, 0.94f, 1.0f));
        _mutationDock.AddChild(dockLbl);

        var slotsRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        slotsRow.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        slotsRow.OffsetLeft = -195;
        slotsRow.OffsetRight = 195;
        slotsRow.OffsetTop = 32;
        slotsRow.OffsetBottom = 114;
        slotsRow.AddThemeConstantOverride("separation", 10);
        _mutationDock.AddChild(slotsRow);

        for (int i = 0; i < MutationSlotCount; i++)
        {
            var col = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(68, 82),
                Alignment = BoxContainer.AlignmentMode.Begin,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            col.AddThemeConstantOverride("separation", 3);
            slotsRow.AddChild(col);

            var iconCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var icon = new MutationSlotIcon(i)
            {
                CustomMinimumSize = new Vector2(56, 56),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _slotIcons[i] = icon;
            iconCenter.AddChild(icon);
            col.AddChild(iconCenter);

            var nameLbl = MakeLabel(SlotTitles[i], 10, 2);
            nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
            nameLbl.AddThemeColorOverride("font_color", new Color(0.84f, 0.92f, 1.0f));
            col.AddChild(nameLbl);
        }

        _scaleStrip = new ScaleStripWidget { Name = "ScaleProgressStrip", MouseFilter = Control.MouseFilterEnum.Ignore };
        _scaleStrip.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _scaleStrip.OffsetLeft = -318;
        _scaleStrip.OffsetRight = 318;
        _scaleStrip.OffsetTop = -34;
        _scaleStrip.OffsetBottom = -4;
        dockRoot.AddChild(_scaleStrip);
    }

    private void BuildBannersAndDraft(Control root)
    {
        _draftRow = new VBoxContainer { CustomMinimumSize = new Vector2(960, 185), Visible = false };
        _draftRow.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _draftRow.OffsetLeft = -480;
        _draftRow.OffsetRight = 480;
        _draftRow.OffsetTop = -365;
        _draftRow.OffsetBottom = -180;
        _draftRow.AddThemeConstantOverride("separation", 8);
        root.AddChild(_draftRow);

        _draftHeaderLabel = MakeLabel("", 20, 3);
        _draftHeaderLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _draftHeaderLabel.AddThemeColorOverride("font_color", new Color(0.72f, 0.96f, 1.0f));
        _draftRow.AddChild(_draftHeaderLabel);

        var cardsBox = new HBoxContainer { CustomMinimumSize = new Vector2(960, 150) };
        cardsBox.AddThemeConstantOverride("separation", 18);
        _draftRow.AddChild(cardsBox);

        var draftCardBg = BuildGlassStyle(new Color(0.03f, 0.055f, 0.11f, 0.90f), new Color(0.25f, 0.85f, 1.0f, 0.85f), 2, 2, 8, 12, 8);
        for (int i = 0; i < 3; i++)
        {
            var card = new PanelContainer { CustomMinimumSize = new Vector2(308, 150) };
            card.AddThemeStyleboxOverride("panel", draftCardBg);
            _cardPanels[i] = card;
            _cardLabels[i] = MakeLabel("", 16, 3);
            _cardLabels[i].AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _cardLabels[i].CustomMinimumSize = new Vector2(280, 128);
            card.AddChild(_cardLabels[i]);
            cardsBox.AddChild(card);
        }

        _warningLabel = MakeLabel("", 18, 3);
        _warningLabel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _warningLabel.OffsetLeft = -420;
        _warningLabel.OffsetRight = 420;
        _warningLabel.OffsetTop = 82;
        _warningLabel.OffsetBottom = 114;
        _warningLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _warningLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.55f, 0.25f));
        _warningLabel.Visible = false;
        root.AddChild(_warningLabel);

        _demoBannerPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _demoBannerPanel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _demoBannerPanel.OffsetLeft = -460;
        _demoBannerPanel.OffsetRight = 460;
        _demoBannerPanel.OffsetTop = 82;
        _demoBannerPanel.OffsetBottom = 124;
        _demoBannerPanel.AddThemeStyleboxOverride("panel", BuildGlassStyle(new Color(0.02f, 0.05f, 0.11f, 0.88f), new Color(0.25f, 0.88f, 1.0f, 0.85f), 2, 2, 8, 12, 6));
        var bannerLbl = MakeLabel("AUTO-DEMO / TUTORIAL MODE  \u00B7  AI Controlling Singularity P0  \u00B7  Press [ESC] to Exit", 18, 3);
        bannerLbl.HorizontalAlignment = HorizontalAlignment.Center;
        bannerLbl.AddThemeColorOverride("font_color", new Color(0.65f, 0.95f, 1.0f));
        _demoBannerPanel.AddChild(bannerLbl);
        root.AddChild(_demoBannerPanel);

        _tutorialCalloutPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _tutorialCalloutPanel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _tutorialCalloutPanel.OffsetLeft = -520;
        _tutorialCalloutPanel.OffsetRight = 520;
        _tutorialCalloutPanel.OffsetTop = 132;
        _tutorialCalloutPanel.OffsetBottom = 395;
        _tutorialCalloutPanel.AddThemeStyleboxOverride("panel", BuildGlassStyle(new Color(0.025f, 0.05f, 0.11f, 0.92f), new Color(0.35f, 0.85f, 1.0f, 0.90f), 3, 2, 10, 18, 14));
        var calloutVBox = new VBoxContainer();
        calloutVBox.AddThemeConstantOverride("separation", 12);
        _tutorialCalloutPanel.AddChild(calloutVBox);

        _tutorialTitleLabel = MakeLabel("", TitleFontSize);
        _tutorialTitleLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.95f, 1.0f));
        calloutVBox.AddChild(_tutorialTitleLabel);

        _tutorialBodyLabel = MakeLabel("", FontSize);
        _tutorialBodyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tutorialBodyLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        calloutVBox.AddChild(_tutorialBodyLabel);

        _tutorialTimerBar = new ProgressBar { MinValue = 0, MaxValue = 1, Value = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 12) };
        _tutorialTimerBar.AddThemeStyleboxOverride("background", BuildBarStyle(new Color(0.025f, 0.045f, 0.09f, 0.90f), new Color(0.24f, 0.42f, 0.58f, 0.65f), 1, 3));
        _tutorialTimerBar.AddThemeStyleboxOverride("fill", BuildBarStyle(new Color(0.22f, 0.88f, 1.0f, 0.95f), Colors.Transparent));
        calloutVBox.AddChild(_tutorialTimerBar);

        _tutorialFooterLabel = MakeLabel("PAUSED  \u2014  Press [SPACE / ENTER / CLICK] to Resume   |   Press [ESC] to Exit Demo", FontSize);
        _tutorialFooterLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _tutorialFooterLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.45f));
        calloutVBox.AddChild(_tutorialFooterLabel);
        root.AddChild(_tutorialCalloutPanel);
    }

    public override void _Process(double delta)
    {
        if (_warningRemainingSeconds > 0)
        {
            _warningRemainingSeconds -= delta;
            if (_warningRemainingSeconds <= 0 && _warningLabel != null)
                _warningLabel.Visible = false;
        }
        if (_critCooldownSeconds > 0) _critCooldownSeconds -= delta;
        if (_shiftCooldownSeconds > 0) _shiftCooldownSeconds -= delta;

        if (_host == null) return;

        var s = _host.Singularities[_playerId];
        var (arena, myIdx) = _host.SlotOf(_playerId);

        // 1. Update Top-Center Abyssal Bio-Sovereign Boss Frame
        bool bossVisible = false;
        float bossIntegrity = 0f;
        for (int bi = 0; bi < arena.World.BodyCount; bi++)
        {
            if (arena.World.Bodies[bi].Alive != 0 && arena.World.Bodies[bi].Class == BodyClass.Apex)
            {
                bossVisible = true;
                _bossBar.SetBoss(arena.World.Bodies[bi].VisualType);
                bossIntegrity = arena.GetSovereignIntegrity();
                break;
            }
        }
        int bossBucket = (int)(bossIntegrity * 200f);
        if (bossVisible != _lastBossVisible || bossBucket != _lastBossBucket)
        {
            _lastBossVisible = bossVisible;
            _lastBossBucket = bossBucket;
            _bossBar.Visible = bossVisible;
            _bossBar.SetIntegrity(bossIntegrity);
        }

        // 2. Process Phase A PhysEvents for 14,240 MAS CRIT & 4.2G Shift Telemetry
        if (arena.Tick != _lastArenaTick)
        {
            _lastArenaTick = arena.Tick;
            for (int eIdx = 0; eIdx < arena.World.EventCount; eIdx++)
            {
                ref readonly var ev = ref arena.World.Events[eIdx];
                if ((ev.Kind == PhysEventKind.TidalShearCrit || ev.Kind == PhysEventKind.LensingDeflect) && _critCooldownSeconds <= 0.0)
                {
                    _critCooldownSeconds = 0.90;
                    SpawnTelemetryPopup(
                        ev.Position,
                        "-1,200",
                        new Color(1.0f, 0.94f, 0.72f),
                        "CRITICAL!",
                        new Color(1.0f, 0.56f, 0.14f),
                        18, 26, 1.75f);
                }
                else if ((ev.Kind == PhysEventKind.GravityShift || ev.Kind == PhysEventKind.PhaseShiftRebase) && _shiftCooldownSeconds <= 0.0)
                {
                    _shiftCooldownSeconds = 0.85;
                    SpawnTelemetryPopup(
                        ev.Position,
                        "4.2G",
                        new Color(0.86f, 0.96f, 1.0f),
                        "Shift",
                        new Color(0.96f, 0.82f, 0.56f),
                        16, 15, 1.85f);
                }
            }
            if (s.ConsumedCount > _prevPlayerConsumed) _prevPlayerConsumed = s.ConsumedCount;
        }

        // 3. Update Bottom-Left Core_Alpha Gauge
        float leftHp = Mathf.Clamp(0.72f + 0.28f * s.Stats.ShedResist - (s.DestabilizedTicks > 0 ? 0.35f : 0f), 0.15f, 1.0f);
        float leftEnergy = s.SurgeTicks > 0 ? 1.0f : Mathf.Clamp(0.50f + 0.50f * s.Progress, 0.2f, 1.0f);
        int leftPips = 4 - (s.Cooldowns[0] > 0 ? 1 : 0) - (s.Cooldowns[1] > 0 ? 1 : 0);
        int leftHash = ((int)(leftHp * 100f)) | (((int)(leftEnergy * 100f)) << 8) | (leftPips << 16);
        if (leftHash != _lastLeftHash)
        {
            _lastLeftHash = leftHash;
            _leftGauge.SetState("Core_Alpha", leftHp, leftEnergy, Math.Clamp(leftPips, 1, 4));
        }

        // 4. Update Bottom-Right P2: Orbit_Nexus Gauge
        Singularity? partner = null;
        for (int i = 0; i < _host.Singularities.Count; i++)
        {
            if (i != _playerId && _host.Singularities[i].Alive)
            {
                partner = _host.Singularities[i];
                break;
            }
        }
        float rightHp = partner != null ? Mathf.Clamp(0.72f + 0.28f * partner.Stats.ShedResist, 0.2f, 1.0f) : 0.82f;
        float rightEnergy = partner != null ? Mathf.Clamp(0.45f + 0.55f * partner.Progress, 0.25f, 1.0f) : 0.78f;
        int rightPips = partner != null ? (4 - (partner.Cooldowns[2] > 0 ? 1 : 0)) : 4;
        int rightHash = ((int)(rightHp * 100f)) | (((int)(rightEnergy * 100f)) << 8) | (rightPips << 16);
        if (rightHash != _lastRightHash)
        {
            _lastRightHash = rightHash;
            _rightGauge.SetState("P2: Orbit_Nexus", rightHp, rightEnergy, Math.Clamp(rightPips, 1, 4));
        }

        // 5. Update Core Mutations Dock Slots & Bottom Scale Strip
        bool burstOwned = (s.MutationMask & (1u << 15)) != 0;
        bool shearOwned = (s.MutationMask & (1u << 14)) != 0;
        _slotIcons[0].SetState(true, s.SurgeTicks > 0 || burstOwned, s.Cooldowns[1] > 0 ? s.Cooldowns[1] / (float)Math.Max(1, s.CooldownFor(1)) : 0f);
        _slotIcons[1].SetState(true, shearOwned || s.JetTicks > 0, s.Cooldowns[2] > 0 ? s.Cooldowns[2] / (float)Math.Max(1, s.CooldownFor(2)) : 0f);
        _slotIcons[2].SetState(s.MutationCount >= 3, false, 0f);
        _slotIcons[3].SetState(s.MutationCount >= 4, false, 0f);
        _slotIcons[4].SetState(false, false, 0f);

        int massBucket = (int)(s.Log10Mass * 100);
        if (massBucket != _lastMassBucket || s.TierIndex != _lastTier)
        {
            _lastMassBucket = massBucket;
            _lastTier = s.TierIndex;
            _scaleStrip.SetState(s.TierIndex, Mathf.Clamp(s.Progress, 0f, 1f));
        }

        // 6. Mutation Draft Cards
        bool showDraft = s.DraftOpen && !_tutorialVisible;
        if (_lastDraftOpen != showDraft)
        {
            _lastDraftOpen = showDraft;
            _draftRow.Visible = showDraft;
        }
        if (showDraft)
        {
            int draftHash = s.DraftChoices[0] | (s.DraftChoices[1] << 8) | (s.DraftChoices[2] << 16) | (s.PendingDrafts << 24);
            if (draftHash != _lastDraftHash)
            {
                _lastDraftHash = draftHash;
                _draftHeaderLabel.Text = $"MUTATION DRAFT ({s.PendingDrafts} Queued) \u2014 [1 / 2 / 3]  |  [F7] Slow-Mo  |  [F8] Auto";
                for (int i = 0; i < 3; i++)
                {
                    var def = Defs.Mutations[s.DraftChoices[i]];
                    Color tagCol = TagColor(def.Tag);
                    _cardPanels[i].AddThemeStyleboxOverride("panel", BuildGlassStyle(new Color(0.03f, 0.055f, 0.11f, 0.90f), tagCol, 2, 2, 8, 14, 10));
                    string tagLabel = def.Tag == MutationTag.Defense
                        ? $"DEFENSE ({Defs.SynergyCardCount(def.Tag)}-CARD SYNERGY)" : def.Tag.ToString().ToUpperInvariant();
                    _cardLabels[i].Text = $"[{DraftKeys[i]}]\n{def.Name}\n{tagLabel}\n{Describe(def.Mods)}";
                }
            }
        }

        UpdateCombatPopups(delta);

        _threats.Host = _host;
        _threats.PlayerId = _playerId;
        _threats.Camera = Camera;
        _threats.QueueRedraw();
    }

    private void UpdateCombatPopups(double delta)
    {
        if (Camera == null) return;
        float dt = (float)delta;
        for (int i = 0; i < CombatPoolSize; i++)
        {
            ref var p = ref _combatPool[i];
            if (!p.Active) continue;
            p.Age += dt;
            if (p.Age >= p.Duration)
            {
                p.Active = false;
                _combatTopLabels[i].Visible = false;
                _combatSubLabels[i].Visible = false;
                continue;
            }

            Vector3 world3 = new(p.WorldPos.X, 4.0f, p.WorldPos.Y);
            if (Camera.IsPositionBehind(world3))
            {
                _combatTopLabels[i].Visible = false;
                _combatSubLabels[i].Visible = false;
                continue;
            }
            Vector2 screenPos = Camera.UnprojectPosition(world3);
            if (screenPos.Y > GetViewport().GetVisibleRect().Size.Y - 135f)
            {
                _combatTopLabels[i].Visible = false;
                _combatSubLabels[i].Visible = false;
                continue;
            }
            float t = p.Age / p.Duration;
            p.OffsetY -= dt * 16f;
            float alpha = t < 0.15f ? t / 0.15f : Math.Clamp(1f - (t - 0.65f) / 0.35f, 0f, 1f);

            _combatTopLabels[i].Position = screenPos + new Vector2(-80f, p.OffsetY - 22f);
            _combatTopLabels[i].Modulate = new Color(1f, 1f, 1f, alpha);
            _combatTopLabels[i].Visible = !string.IsNullOrEmpty(_combatTopLabels[i].Text);

            if (p.HasSub)
            {
                _combatSubLabels[i].Position = screenPos + new Vector2(-80f, p.OffsetY - 2f);
                _combatSubLabels[i].Modulate = new Color(1f, 1f, 1f, alpha);
                _combatSubLabels[i].Visible = true;
            }
            else
            {
                _combatSubLabels[i].Visible = false;
            }
        }
    }

    public static string Describe(in Mods m)
    {
        var parts = new List<string>(6);
        if (m.PullInc != 0) parts.Add($"Pull +{m.PullInc * 100:0}%");
        if (m.InfluenceInc != 0) parts.Add($"Radius +{m.InfluenceInc * 100:0}%");
        if (m.DriftInc != 0) parts.Add($"Thrust +{m.DriftInc * 100:0}%");
        if (m.GainInc != 0) parts.Add($"Mass gain +{m.GainInc * 100:0}%");
        if (m.EssenceInc != 0) parts.Add($"Essence +{m.EssenceInc * 100:0}%");
        if (m.CooldownRed != 0) parts.Add($"CDR +{m.CooldownRed * 100:0}%");
        if (m.RailDamageInc != 0) parts.Add($"Rail dmg +{m.RailDamageInc * 100:0}%");
        if (m.JetDurationInc != 0) parts.Add($"Jet time +{m.JetDurationInc * 100:0}%");
        if (m.PullMult != 0 && m.PullMult != 1) parts.Add($"Pull x{m.PullMult:0.00}");
        if (m.InfluenceMult != 0 && m.InfluenceMult != 1) parts.Add($"Radius x{m.InfluenceMult:0.00}");
        if (m.DriftMult != 0 && m.DriftMult != 1) parts.Add($"Thrust x{m.DriftMult:0.00}");
        if (m.GainMult != 0 && m.GainMult != 1) parts.Add($"Mass gain x{m.GainMult:0.00}");
        if (m.EssenceMult != 0 && m.EssenceMult != 1) parts.Add($"Essence x{m.EssenceMult:0.00}");
        if (m.CooldownMult != 0 && m.CooldownMult != 1) parts.Add($"Cooldowns x{m.CooldownMult:0.00}");
        if (m.RailDamageMult != 0 && m.RailDamageMult != 1) parts.Add($"Rail dmg x{m.RailDamageMult:0.00}");
        if (m.JetDurationMult != 0 && m.JetDurationMult != 1) parts.Add($"Jet time x{m.JetDurationMult:0.00}");
        if (m.DensityAdd != 0) parts.Add($"Density +{m.DensityAdd:0}");
        if (m.SpinAdd != 0) parts.Add($"Spin +{m.SpinAdd:0}");
        if (m.ShedResistAdd != 0) parts.Add($"Shed resist +{m.ShedResistAdd * 100:0}%");
        if (m.ThresholdAdd != 0) parts.Add($"Pull threshold +{m.ThresholdAdd:0.0}");
        return string.Join(", ", parts);
    }

    private readonly record struct TierHudMeta(string ClassTitle, string BiosphereTitle);
    private static readonly TierHudMeta[] TierMetaTable =
    {
        new("Cellular Class", "Tier 1 Cellular Matrix"),
        new("Abyssal Class", "Tier 2 Abyssal Biosphere"),
        new("Planetary Class", "Tier 3 Orbital Defense Grid"),
        new("Stellar Class", "Tier 4 Solar Heliosphere"),
        new("Supermassive Class", "Tier 5 Supercluster Basin"),
    };

    public static string TierClassTitle(int tier) =>
        TierMetaTable[Math.Clamp(tier, ScaleTiers.MinTier, ScaleTiers.MaxTier) - 1].ClassTitle;

    private static Color TagColor(MutationTag tag) => tag switch
    {
        MutationTag.Gravity => new Color(0.45f, 0.72f, 1.0f),
        MutationTag.Spin => new Color(1.0f, 0.75f, 0.25f),
        MutationTag.Mobility => new Color(0.25f, 0.95f, 0.95f),
        MutationTag.Economy => new Color(0.32f, 0.95f, 0.58f),
        _ => new Color(1.0f, 0.38f, 0.52f),
    };

    // ---------------------------------------------------------------- Custom Chamfered HUD Widgets

    private partial class SovereignBossBar : Control
    {
        private float _integrity = 0.48f;
        private byte _visual;
        private string _name = "";
        private readonly Vector2[] _poly = new Vector2[6];
        private readonly Vector2[] _fillPoly = new Vector2[6];

        public void SetBoss(byte visualType)
        {
            if (visualType == _visual) return;
            _visual = visualType;
            _name = BossModelView.NameOf(visualType);
            QueueRedraw();
        }

        public void SetIntegrity(float integrity)
        {
            _integrity = Mathf.Clamp(integrity, 0.02f, 1.0f);
            QueueRedraw();
        }

        public override void _Draw()
        {
            var font = ThemeDB.FallbackFont;
            float w = Size.X;
            DrawStringOutline(font, new Vector2(0f, 22f), _name, HorizontalAlignment.Center, (int)w, 22, 4, new Color(0f, 0f, 0f, 0.92f));
            DrawString(font, new Vector2(0f, 22f), _name, HorizontalAlignment.Center, (int)w, 22, new Color(0.94f, 0.97f, 1.0f));

            float bx = 30f, by = 32f, bw = w - 60f, bh = 16f, ch = 8f;
            _poly[0] = new Vector2(bx + ch, by);
            _poly[1] = new Vector2(bx + bw - ch, by);
            _poly[2] = new Vector2(bx + bw, by + bh * 0.5f);
            _poly[3] = new Vector2(bx + bw - ch, by + bh);
            _poly[4] = new Vector2(bx + ch, by + bh);
            _poly[5] = new Vector2(bx, by + bh * 0.5f);

            DrawColoredPolygon(_poly, new Color(0.03f, 0.06f, 0.12f, 0.88f));

            float fillW = MathF.Max(14f, (bw - 6f) * _integrity);
            float fx = bx + 3f, fy = by + 3f, fh = bh - 6f, fch = 5f;
            _fillPoly[0] = new Vector2(fx + fch, fy);
            _fillPoly[1] = new Vector2(fx + fillW, fy);
            _fillPoly[2] = new Vector2(fx + fillW, fy + fh);
            _fillPoly[3] = new Vector2(fx + fch, fy + fh);
            _fillPoly[4] = new Vector2(fx, fy + fh * 0.5f);
            _fillPoly[5] = new Vector2(fx + fch, fy);
            DrawColoredPolygon(_fillPoly, new Color(0.86f, 0.28f, 0.24f, 0.96f));

            // Glowing orange tip accent on health bar
            DrawRect(new Rect2(fx + fillW - 4f, fy, 4f, fh), new Color(1.0f, 0.65f, 0.28f, 0.98f), true);

            // Chamfered cyan border
            Color cyanBorder = new(0.28f, 0.86f, 0.96f, 0.85f);
            for (int i = 0; i < 6; i++)
                DrawLine(_poly[i], _poly[(i + 1) % 6], cyanBorder, 1.5f, true);

            // Center diamond tick
            Vector2 mid = new(bx + bw * 0.5f, by + bh);
            DrawCircle(mid + new Vector2(0f, 2f), 3.2f, cyanBorder);
        }
    }

    private partial class CoopBadgeCluster : Control
    {
        private readonly Vector2[] _polyA = new Vector2[4];
        private readonly Vector2[] _polyB = new Vector2[4];

        public override void _Draw()
        {
            var font = ThemeDB.FallbackFont;
            float w = Size.X;

            // Pill 1: STEAM/CO-OP
            _polyA[0] = new Vector2(20f, 2f);
            _polyA[1] = new Vector2(w, 2f);
            _polyA[2] = new Vector2(w, 38f);
            _polyA[3] = new Vector2(0f, 38f);
            DrawColoredPolygon(_polyA, new Color(0.08f, 0.13f, 0.20f, 0.88f));
            DrawLine(_polyA[0], _polyA[1], new Color(0.35f, 0.78f, 0.94f, 0.75f), 1.4f, true);
            DrawLine(_polyA[0], _polyA[3], new Color(0.35f, 0.78f, 0.94f, 0.75f), 1.4f, true);
            DrawLine(_polyA[3], _polyA[2], new Color(0.35f, 0.78f, 0.94f, 0.75f), 1.4f, true);

            // Steam-style gear/crank emblem
            Vector2 sc = new(38f, 20f);
            DrawCircle(sc, 12f, new Color(0.86f, 0.92f, 0.98f, 0.92f));
            DrawCircle(sc + new Vector2(3f, -2f), 4.5f, new Color(0.08f, 0.13f, 0.20f));
            DrawLine(sc - new Vector2(8f, -5f), sc + new Vector2(3f, -2f), new Color(0.08f, 0.13f, 0.20f), 3.0f, true);
            DrawString(font, new Vector2(62f, 26f), "STEAM/CO-OP", HorizontalAlignment.Left, (int)w - 70, 17, new Color(0.92f, 0.96f, 1.0f));

            // Pill 2: P2: C-OP/RIVAL
            _polyB[0] = new Vector2(34f, 44f);
            _polyB[1] = new Vector2(w, 44f);
            _polyB[2] = new Vector2(w, 74f);
            _polyB[3] = new Vector2(18f, 74f);
            DrawColoredPolygon(_polyB, new Color(0.24f, 0.13f, 0.08f, 0.90f));
            DrawLine(_polyB[0], _polyB[3], new Color(0.92f, 0.56f, 0.28f, 0.85f), 1.5f, true);
            DrawLine(_polyB[3], _polyB[2], new Color(0.92f, 0.56f, 0.28f, 0.85f), 1.5f, true);
            DrawString(font, new Vector2(46f, 65f), "P2: C-OP/RIVAL", HorizontalAlignment.Left, (int)w - 52, 16, new Color(0.96f, 0.90f, 0.84f));
        }
    }

    private partial class CornerGaugeWidget : Control
    {
        private readonly bool _isRight;
        private string _title = "";
        private float _hp = 0.85f;
        private float _energy = 0.78f;
        private int _pips = 4;
        private readonly Vector2[] _barPoly = new Vector2[4];

        public CornerGaugeWidget(bool isRight)
        {
            _isRight = isRight;
            _title = isRight ? "P2: Orbit_Nexus" : "Core_Alpha";
        }

        public void SetState(string title, float hp, float energy, int pips)
        {
            _title = title;
            _hp = hp;
            _energy = energy;
            _pips = pips;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var font = ThemeDB.FallbackFont;
            float w = Size.X;
            float h = Size.Y;
            float r = 56f;
            Vector2 center = _isRight ? new Vector2(w - 72f, h - 66f) : new Vector2(72f, h - 66f);

            // Outer dark dial disc
            DrawCircle(center, r, new Color(0.03f, 0.05f, 0.11f, 0.88f));
            DrawArc(center, r, 0f, Mathf.Tau, 48, new Color(0.20f, 0.56f, 0.78f, 0.65f), 2.0f, true);

            if (!_isRight)
            {
                // Left Core_Alpha: cyan upper-right arc + purple lower-left arc
                DrawArc(center, r - 6f, -Mathf.Pi * 0.45f, Mathf.Pi * 0.45f, 32, new Color(0.18f, 0.88f, 1.0f, 0.95f), 9.0f, true);
                DrawArc(center, r - 6f, Mathf.Pi * 0.55f, Mathf.Pi * 1.45f, 32, new Color(0.62f, 0.34f, 1.0f, 0.95f), 9.0f, true);
                DrawArc(center, r - 17f, 0f, Mathf.Tau, 36, new Color(0.28f, 0.72f, 0.96f, 0.55f), 1.5f, true);

                DrawString(font, center + new Vector2(-42f, -3f), "Gravity &", HorizontalAlignment.Center, 84, 13, new Color(0.92f, 0.96f, 1.0f));
                DrawString(font, center + new Vector2(-42f, 14f), "Mass", HorizontalAlignment.Center, 84, 13, new Color(0.92f, 0.96f, 1.0f));

                // Small top-left icon badge
                Vector2 badgeC = center + new Vector2(-42f, -48f);
                DrawCircle(badgeC, 19f, new Color(0.04f, 0.09f, 0.15f, 0.92f));
                DrawArc(badgeC, 19f, 0f, Mathf.Tau, 28, new Color(0.24f, 0.92f, 0.78f, 0.90f), 1.8f, true);
                DrawArc(badgeC, 10f, 0f, Mathf.Tau, 20, new Color(0.24f, 0.92f, 0.78f, 0.80f), 1.4f, true);

                float bx = center.X + r + 14f;
                float bw = 220f;
                DrawStringOutline(font, new Vector2(bx, center.Y - 22f), _title, HorizontalAlignment.Left, 240, 20, 4, new Color(0f, 0f, 0f, 0.9f));
                DrawString(font, new Vector2(bx, center.Y - 22f), _title, HorizontalAlignment.Left, 240, 20, Colors.White);

                DrawSlantedBar(bx, center.Y - 6f, bw, 13f, _hp, new Color(0.68f, 0.36f, 1.0f, 0.95f), skewRight: true);
                DrawSlantedBar(bx, center.Y + 14f, bw * 0.90f, 11f, _energy, new Color(0.16f, 0.86f, 1.0f, 0.95f), skewRight: true);

                for (int p = 0; p < 4; p++)
                {
                    Color pc = p < _pips ? new Color(0.26f, 0.94f, 0.56f, 0.95f) : new Color(0.12f, 0.24f, 0.22f, 0.65f);
                    DrawRect(new Rect2(bx + p * 28f, center.Y + 34f, 22f, 7f), pc, true);
                }
            }
            else
            {
                // Right P2: Orbit_Nexus: amber-orange outer arc + cyan inner arc + green orbital target emblem
                DrawArc(center, r - 6f, -Mathf.Pi * 0.45f, Mathf.Pi * 0.65f, 32, new Color(1.0f, 0.54f, 0.16f, 0.95f), 9.0f, true);
                DrawArc(center, r - 6f, Mathf.Pi * 0.75f, Mathf.Pi * 1.45f, 24, new Color(0.18f, 0.88f, 0.78f, 0.92f), 9.0f, true);
                DrawArc(center, r - 17f, 0f, Mathf.Tau, 36, new Color(0.32f, 0.86f, 0.72f, 0.60f), 1.5f, true);

                // Green 4-way target emblem inside dial
                Color emCol = new(0.34f, 0.96f, 0.62f, 0.96f);
                DrawCircle(center, 9f, emCol);
                DrawCircle(center, 4f, new Color(0.03f, 0.05f, 0.11f));
                DrawArc(center, 18f, 0f, Mathf.Tau, 28, emCol, 2.5f, true);

                Vector2 badgeC = center + new Vector2(42f, -48f);
                DrawCircle(badgeC, 19f, new Color(0.04f, 0.09f, 0.15f, 0.92f));
                DrawArc(badgeC, 19f, 0f, Mathf.Tau, 28, new Color(0.24f, 0.92f, 0.78f, 0.90f), 1.8f, true);
                DrawArc(badgeC, 9f, 0f, Mathf.Tau, 20, new Color(0.24f, 0.92f, 0.78f, 0.80f), 1.4f, true);

                float bw = 220f;
                float bx = center.X - r - 14f - bw;
                DrawStringOutline(font, new Vector2(bx, center.Y - 22f), _title, HorizontalAlignment.Right, (int)bw, 20, 4, new Color(0f, 0f, 0f, 0.9f));
                DrawString(font, new Vector2(bx, center.Y - 22f), _title, HorizontalAlignment.Right, (int)bw, 20, Colors.White);

                DrawSlantedBar(bx, center.Y - 6f, bw, 13f, _hp, new Color(1.0f, 0.56f, 0.18f, 0.95f), skewRight: false);
                DrawSlantedBar(bx + bw * 0.10f, center.Y + 14f, bw * 0.90f, 11f, _energy, new Color(0.24f, 0.92f, 0.68f, 0.95f), skewRight: false);

                for (int p = 0; p < 4; p++)
                {
                    Color pc = p < _pips ? new Color(0.26f, 0.94f, 0.56f, 0.95f) : new Color(0.12f, 0.24f, 0.22f, 0.65f);
                    DrawRect(new Rect2(bx + bw - 22f - p * 28f, center.Y + 34f, 22f, 7f), pc, true);
                }
            }
        }

        private void DrawSlantedBar(float x, float y, float w, float h, float val, Color fillCol, bool skewRight)
        {
            float sk = skewRight ? 10f : -10f;
            _barPoly[0] = new Vector2(x, y);
            _barPoly[1] = new Vector2(x + w, y);
            _barPoly[2] = new Vector2(x + w - sk, y + h);
            _barPoly[3] = new Vector2(x - sk, y + h);
            DrawColoredPolygon(_barPoly, new Color(0.04f, 0.07f, 0.14f, 0.88f));

            float fw = MathF.Max(6f, w * val);
            if (skewRight)
            {
                _barPoly[1] = new Vector2(x + fw, y);
                _barPoly[2] = new Vector2(x + fw - sk * 0.5f, y + h);
            }
            else
            {
                float sx = x + w - fw;
                _barPoly[0] = new Vector2(sx, y);
                _barPoly[1] = new Vector2(x + w, y);
                _barPoly[2] = new Vector2(x + w - sk, y + h);
                _barPoly[3] = new Vector2(sx - sk * 0.5f, y + h);
            }
            DrawColoredPolygon(_barPoly, fillCol);
        }
    }

    private partial class MutationDockWidget : Control
    {
        private readonly Vector2[] _trap = new Vector2[6];

        public override void _Draw()
        {
            float w = Size.X;
            float h = Size.Y;
            _trap[0] = new Vector2(22f, 0f);
            _trap[1] = new Vector2(w - 22f, 0f);
            _trap[2] = new Vector2(w, h - 18f);
            _trap[3] = new Vector2(w - 14f, h);
            _trap[4] = new Vector2(14f, h);
            _trap[5] = new Vector2(0f, h - 18f);

            DrawColoredPolygon(_trap, new Color(0.03f, 0.055f, 0.12f, 0.84f));
            Color cyanEdge = new(0.24f, 0.86f, 1.0f, 0.78f);
            for (int i = 0; i < 6; i++)
                DrawLine(_trap[i], _trap[(i + 1) % 6], cyanEdge, 1.5f, true);
        }
    }

    private partial class ScaleStripWidget : Control
    {
        private int _tier = 3;
        private float _progress = 0.55f;
        private readonly Vector2[] _poly = new Vector2[6];

        public void SetState(int tier, float progress)
        {
            _tier = tier;
            _progress = progress;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var font = ThemeDB.FallbackFont;
            float w = Size.X, h = Size.Y, ch = 14f;
            _poly[0] = new Vector2(ch, 0f);
            _poly[1] = new Vector2(w - ch, 0f);
            _poly[2] = new Vector2(w, h * 0.5f);
            _poly[3] = new Vector2(w - ch, h);
            _poly[4] = new Vector2(ch, h);
            _poly[5] = new Vector2(0f, h * 0.5f);

            DrawColoredPolygon(_poly, new Color(0.03f, 0.07f, 0.14f, 0.90f));
            float fillW = MathF.Max(20f, (w - 28f) * _progress);
            DrawRect(new Rect2(14f, 4f, fillW, h - 8f), new Color(0.08f, 0.56f, 0.68f, 0.65f), true);

            Color border = new(0.28f, 0.90f, 0.98f, 0.88f);
            for (int i = 0; i < 6; i++)
                DrawLine(_poly[i], _poly[(i + 1) % 6], border, 1.6f, true);

            string bioName = TierMetaTable[Math.Clamp(_tier, ScaleTiers.MinTier, ScaleTiers.MaxTier) - 1].BiosphereTitle;
            string txt = $"SCALE: ACCRETING - {bioName}";
            DrawStringOutline(font, new Vector2(0f, 20f), txt, HorizontalAlignment.Center, (int)w, 15, 3, new Color(0f, 0f, 0f, 0.92f));
            DrawString(font, new Vector2(0f, 20f), txt, HorizontalAlignment.Center, (int)w, 15, new Color(0.92f, 0.97f, 1.0f));
        }
    }

    private partial class MutationSlotIcon : Control
    {
        private readonly int _slot;
        private readonly Texture2D? _customIcon;
        private bool _unlocked;
        private bool _active;
        private float _cdRatio;
        private int _lastHash = int.MinValue;

        public MutationSlotIcon(int slot)
        {
            _slot = slot;
            string iconPath = $"res://assets/tier1/hud/icon_skill_{slot + 1}.png";
            if (ResourceLoader.Exists(iconPath))
            {
                _customIcon = GD.Load<Texture2D>(iconPath);
            }
        }

        public void SetState(bool unlocked, bool active, float cdRatio)
        {
            int h = (unlocked ? 1 : 0) | ((active ? 1 : 0) << 1) | ((int)(cdRatio * 100f) << 2);
            if (h == _lastHash) return;
            _lastHash = h;
            _unlocked = unlocked;
            _active = active;
            _cdRatio = cdRatio;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var rect = new Rect2(Vector2.Zero, Size);
            Vector2 c = rect.GetCenter();
            DrawRect(rect, new Color(0.03f, 0.04f, 0.10f, 0.94f), true);

            if (_customIcon != null)
            {
                Color tint = _unlocked ? Colors.White : new Color(0.45f, 0.48f, 0.58f, 0.55f);
                DrawTextureRect(_customIcon, rect.Grow(-2.5f), false, tint);
            }
            else if (_slot == 0) // Graviton Burst (blazing purple/cyan beam)
            {
                DrawCircle(c, 22f, new Color(0.36f, 0.22f, 0.88f, 0.65f));
                DrawLine(c + new Vector2(-20f, 10f), c + new Vector2(18f, -10f), new Color(0.45f, 0.86f, 1.0f), 6.0f, true);
                DrawLine(c + new Vector2(-16f, 8f), c + new Vector2(18f, -10f), Colors.White, 2.5f, true);
                DrawCircle(c + new Vector2(-6f, 2f), 8f, new Color(0.76f, 0.56f, 1.0f, 0.90f));
            }
            else if (_slot == 1) // Nucleus Shear (emerald/violet double shear ring)
            {
                DrawCircle(c, 22f, new Color(0.10f, 0.52f, 0.42f, 0.58f));
                DrawArc(c, 16f, 0f, Mathf.Tau, 28, new Color(0.28f, 0.96f, 0.72f), 2.5f, true);
                DrawCircle(c + new Vector2(-7f, -5f), 5.5f, new Color(0.76f, 0.44f, 1.0f));
                DrawCircle(c + new Vector2(7f, 5f), 5.5f, new Color(0.36f, 0.95f, 0.88f));
            }
            else if (_slot == 2 || _slot == 3)
            {
                float a = _unlocked ? 0.75f : 0.28f;
                DrawArc(c, 14f, 0f, Mathf.Tau, 24, new Color(0.28f, 0.88f, 0.82f, a), 1.8f, true);
                DrawArc(c, 8f, 0f, Mathf.Tau, 20, new Color(0.42f, 0.72f, 1.0f, a), 1.4f, true);
            }

            if (_cdRatio > 0.01f)
            {
                DrawRect(new Rect2(0f, Size.Y * (1f - _cdRatio), Size.X, Size.Y * _cdRatio), new Color(0f, 0f, 0f, 0.55f), true);
            }

            Color border = _active
                ? new Color(1.00f, 0.82f, 0.36f, 0.98f)
                : (_unlocked ? new Color(0.36f, 0.84f, 1.00f, 0.86f) : new Color(0.24f, 0.30f, 0.48f, 0.58f));
            DrawRect(rect, border, false, _active ? 2.4f : 1.5f);
        }
    }

    private partial class ThreatLayer : Control
    {
        public SimHost? Host;
        public int PlayerId;
        public Camera3D? Camera;

        public override void _Draw()
        {
            if (Host == null || Camera == null) return;
            var font = ThemeDB.FallbackFont;
            var (playerArena, _) = Host.SlotOf(PlayerId);

            // Render clean world-space label "P2: Orbit_Nexus" above the active rival/co-op bubble
            for (int i = 0; i < Host.Singularities.Count; i++)
            {
                var s = Host.Singularities[i];
                if (!s.Alive || s.Id == PlayerId) continue;
                var (arena, idx) = Host.SlotOf(s.Id);
                if (arena.TierIndex != playerArena.TierIndex) continue;

                ref readonly var at = ref arena.World.Attractors[idx];
                Vector3 label3D = new(at.Position.X, 14f, at.Position.Y - MathF.Max(at.HorizonRadius * 2.6f, 38f));
                if (Camera.IsPositionBehind(label3D)) continue;

                Vector2 sp = Camera.UnprojectPosition(label3D);
                DrawStringOutline(font, sp + new Vector2(-80f, 0f), "P2: Orbit_Nexus", HorizontalAlignment.Center, 160, 13, 3, new Color(0f, 0f, 0f, 0.90f));
                DrawString(font, sp + new Vector2(-80f, 0f), "P2: Orbit_Nexus", HorizontalAlignment.Center, 160, 13, new Color(0.86f, 0.94f, 1.0f));
                break;
            }

            // Render clean world-space label "Micro-Cellular Debris" near a prominent debris/sub cluster upper-right of boss
            for (int bi = 0; bi < playerArena.World.BodyCount; bi++)
            {
                ref readonly var b = ref playerArena.World.Bodies[bi];
                if (b.Alive == 0 || (b.Class != BodyClass.Debris && b.Class != BodyClass.Sub)) continue;
                if (b.Position.X > 85f && b.Position.X < 165f && b.Position.Y < -105f)
                {
                    Vector3 d3 = new(b.Position.X, 6f, b.Position.Y);
                    if (!Camera.IsPositionBehind(d3))
                    {
                        Vector2 sp = Camera.UnprojectPosition(d3);
                        DrawStringOutline(font, sp + new Vector2(-90f, -10f), "Micro-Cellular Debris", HorizontalAlignment.Center, 180, 12, 3, new Color(0f, 0f, 0f, 0.90f));
                        DrawString(font, sp + new Vector2(-90f, -10f), "Micro-Cellular Debris", HorizontalAlignment.Center, 180, 12, new Color(0.76f, 0.88f, 0.96f, 0.92f));
                    }
                    break;
                }
            }
        }
    }
}
