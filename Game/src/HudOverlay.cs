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
/// Five-zone cosmic ARPG HUD built with pre-allocated controls and zero per-frame heap allocations:
/// 1) Top-Left Singularity Unit Frame + Circular Radar
/// 2) Top-Right Borderless GRAVITATIONAL DOMINANCE Leaderboard & ACTIVE OBJECTIVES
/// 3) Bottom-Center 5-Slot 64x64 Icon Skill Dock + 620px Glowing Cyan MASS Bar (+ Draft Cards)
/// 4) Bottom-Left 3-Line Ring-Buffered System & Rival Telemetry Feed
/// 5) World-Space [Lv. X] Nameplates, Slim HP Bars & Pooled 16-Label Floating Combat Text
/// </summary>
public partial class HudOverlay : CanvasLayer
{
    public const int FontSize = 22;
    public const int TitleFontSize = 26;
    private const int SkillSlotCount = 5;
    private const int CombatPoolSize = 16;
    private const int LogLineCount = 3;

    private static readonly string[] SkillKeyCaps = { "Q", "W", "E", "R", "RMB" };
    private static readonly string[] SkillShortTitles =
    {
        "Phase-Shear Blink",
        "Implosion Pulse",
        "Kinetic Rail Hurl",
        "Quasar Lance",
        "Gravity Spike",
    };
    private static readonly string[] RivalNames = { "VoidSeeker", "EventHorizon_99", "QuasarMaw_07" };
    private static readonly string[] DraftKeys = { "1 / D-Pad \u25C4", "2 / D-Pad \u25B2", "3 / D-Pad \u25BA" };

    public bool ShowRawLogMass { get; set; }
    public bool AutoDraftEnabled { get; set; }

    private SimHost? _host;
    private int _playerId;

    // Zone 1: Top-Left Unit Frame + Radar
    private SingularityEmblem _emblem = null!;
    private ProgressBar _hpBar = null!, _armorSubBar = null!, _pullBar = null!;
    private readonly CoreSocketBadge[] _coreBadges = new CoreSocketBadge[3];
    private MiniMap _miniMap = null!;

    // Zone 2: Top-Right Leaderboard & Objectives
    private readonly Label[] _lbNameLabels = new Label[3];
    private readonly Label[] _lbMassLabels = new Label[3];
    private readonly Label[] _objLabels = new Label[3];
    private readonly int[] _rankIndices = new int[8];

    // Zone 3: Bottom-Center 5-Slot Skill Dock + Mass Evolution Bar + Draft Cards
    private readonly SkillSlotIcon[] _skillIcons = new SkillSlotIcon[SkillSlotCount];
    private readonly Label[] _skillTitleLabels = new Label[SkillSlotCount];
    private ProgressBar _massBar = null!;
    private Label _massBarLabel = null!;
    private Control _draftRow = null!;
    private Label _draftHeaderLabel = null!;
    private readonly PanelContainer[] _cardPanels = new PanelContainer[3];
    private readonly Label[] _cardLabels = new Label[3];

    // Zone 4: Bottom-Left System Log Ring Buffer
    private readonly Label[] _logLabels = new Label[LogLineCount];
    private readonly string[] _logTexts = new string[LogLineCount];
    private readonly Color[] _logColors = new Color[LogLineCount];
    private int _logHead;

    // Zone 5: World-Space Overlay, Nameplates & Floating Combat Text Pool
    private ThreatLayer _threats = null!;
    private readonly Label[] _combatLabels = new Label[CombatPoolSize];
    private readonly CombatPopup[] _combatPool = new CombatPopup[CombatPoolSize];
    private int _combatCursor;
    private float _absorbAccumMass;
    private double _absorbBatchTimer;
    private int _prevPlayerConsumed;
    private int _prevPlayerSurgeTicks;
    private int _prevPlayerJetTicks;
    private double _tauntCooldownSeconds;

    // Banners & Tutorial Callout
    private Label _warningLabel = null!;
    private double _warningRemainingSeconds;
    public string LastWarningText { get; private set; } = string.Empty;
    private PanelContainer _demoBannerPanel = null!;
    private PanelContainer _tutorialCalloutPanel = null!;
    private bool _tutorialVisible;
    private Label _tutorialTitleLabel = null!;
    private Label _tutorialBodyLabel = null!;
    private ProgressBar _tutorialTimerBar = null!;
    private Label _tutorialFooterLabel = null!;

    // Styles & Change-Detection State
    private StyleBoxFlat _barBgStyle = null!;
    private StyleBoxFlat _draftCardBg = null!;
    private readonly int[] _lastRivalTiers = new int[8];
    private int _lastTier = -1, _lastLevel = -1, _lastMassBucket = int.MinValue, _lastPullBucket = int.MinValue;
    private int _lastConsumed = -1, _lastCoreHash = int.MinValue, _lastLbHash = int.MinValue, _lastObjBucket = int.MinValue;
    private bool _lastDraftOpen;
    private int _lastDraftHash = int.MinValue;
    private bool _lastRawMass;
    private MatchOutcome _lastOutcome = (MatchOutcome)255;
    private uint _lastArenaTick = uint.MaxValue;
    private bool _built;
    public Camera3D? Camera;

    private struct CombatPopup
    {
        public bool Active;
        public System.Numerics.Vector2 WorldPos;
        public float OffsetY;
        public float Age;
        public float Duration;
        public Color BaseColor;
    }

    public void Bind(SimHost host, int playerId)
    {
        _host = host;
        _playerId = playerId;
        Array.Fill(_lastRivalTiers, 1);
        _lastTier = -1;
        _lastLevel = -1;
        _lastMassBucket = int.MinValue;
        _lastPullBucket = int.MinValue;
        _lastConsumed = -1;
        _lastCoreHash = int.MinValue;
        _lastLbHash = int.MinValue;
        _lastObjBucket = int.MinValue;
        _lastDraftOpen = false;
        _lastDraftHash = int.MinValue;
        _lastOutcome = (MatchOutcome)255;
        _lastArenaTick = uint.MaxValue;
        _absorbAccumMass = 0f;
        _absorbBatchTimer = 0.0;
        _prevPlayerConsumed = playerId >= 0 && playerId < host.Singularities.Count ? host.Singularities[playerId].ConsumedCount : 0;
        _prevPlayerSurgeTicks = 0;
        _prevPlayerJetTicks = 0;
        _tauntCooldownSeconds = 0.0;

        if (!_built)
        {
            _built = true;
            Build();
        }

        for (int i = 0; i < CombatPoolSize; i++)
        {
            _combatPool[i].Active = false;
            if (_combatLabels[i] != null) _combatLabels[i].Visible = false;
        }

        SeedInitialSystemLog();

        if (_draftRow != null) _draftRow.Visible = false;
        if (_demoBannerPanel != null) _demoBannerPanel.Visible = false;
        HideTutorialCallout();
    }

    public void SetTutorialDemoMode(bool active)
    {
        if (_demoBannerPanel != null)
            _demoBannerPanel.Visible = active;
        if (!active)
            HideTutorialCallout();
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
        double ratio = totalSeconds > 0 ? Math.Clamp(remainingSeconds / totalSeconds, 0.0, 1.0) : 0.0;
        _tutorialTimerBar.Value = ratio;
    }

    public void HideTutorialCallout()
    {
        _tutorialVisible = false;
        if (_tutorialCalloutPanel != null)
            _tutorialCalloutPanel.Visible = false;
    }

    /// <summary>Displays a player-facing warning banner (e.g. when a save operation fails after retries).</summary>
    public void ShowSaveWarning(string message, double durationSeconds = 6.0)
    {
        LastWarningText = message;
        if (_warningLabel != null)
        {
            _warningLabel.Text = $"\u26A0 {message}";
            _warningLabel.Visible = true;
            _warningRemainingSeconds = durationSeconds;
        }
        PushSystemLog($"[System] {message}", new Color(1.0f, 0.45f, 0.35f));
    }

    /// <summary>Displays a player-facing banner notification (e.g. gameplay mode or debug toggle).</summary>
    public void ShowNotification(string message, double durationSeconds = 2.5)
    {
        LastWarningText = message;
        if (_warningLabel != null)
        {
            _warningLabel.Text = message;
            _warningLabel.Visible = !string.IsNullOrEmpty(message) && durationSeconds > 0.0;
            _warningRemainingSeconds = durationSeconds;
        }
        if (!string.IsNullOrEmpty(message))
            PushSystemLog($"[System] {message}", new Color(0.78f, 0.94f, 1.0f));
    }

    public void ClearNotification()
    {
        _warningRemainingSeconds = 0;
        if (_warningLabel != null) _warningLabel.Visible = false;
    }

    public void ClearCombatText()
    {
        for (int i = 0; i < CombatPoolSize; i++)
        {
            _combatPool[i].Active = false;
            if (_combatLabels[i] != null) _combatLabels[i].Visible = false;
        }
    }

    public void PushSystemLog(string message, Color color)
    {
        if (!_built || string.IsNullOrEmpty(message)) return;
        for (int i = 0; i < LogLineCount; i++)
        {
            if (string.Equals(_logTexts[i], message, StringComparison.Ordinal)) return;
        }
        _logTexts[_logHead] = message;
        _logColors[_logHead] = color;
        _logHead = (_logHead + 1) % LogLineCount;
        RefreshSystemLogLabels();
    }

    public void SpawnCombatText(System.Numerics.Vector2 worldXz, string text, Color color, int fontSize = 18)
    {
        if (!_built) return;
        int slot = _combatCursor;
        _combatCursor = (_combatCursor + 1) % CombatPoolSize;

        ref var p = ref _combatPool[slot];
        p.Active = true;
        p.WorldPos = worldXz;
        p.OffsetY = -8f - (slot & 3) * 18f;
        p.Age = 0f;
        p.Duration = 1.15f;
        p.BaseColor = color;

        var lbl = _combatLabels[slot];
        lbl.Text = text;
        lbl.AddThemeFontSizeOverride("font_size", fontSize);
        lbl.AddThemeColorOverride("font_color", color);
        lbl.Modulate = Colors.White;
        lbl.Visible = true;
    }

    private void SeedInitialSystemLog()
    {
        int tier = (_host != null && _playerId >= 0 && _playerId < _host.Singularities.Count)
            ? _host.Singularities[_playerId].TierIndex
            : 1;
        if (tier == 1)
        {
            _logTexts[0] = "[System] SingularityPrime has entered Microscopic Matrix!";
            _logColors[0] = new Color(0.86f, 0.94f, 1.0f);
            _logTexts[1] = "VoidSeeker: First to the mitotic source wins!";
            _logColors[1] = new Color(0.45f, 0.85f, 1.0f);
            _logTexts[2] = "[System] Mitotic Leviathan attempts to engulf!";
            _logColors[2] = new Color(1.0f, 0.42f, 0.36f);
        }
        else
        {
            string classTitle = TierClassTitle(tier);
            _logTexts[0] = $"[System] SingularityPrime has reached {classTitle}!";
            _logColors[0] = new Color(0.86f, 0.94f, 1.0f);
            _logTexts[1] = "VoidSeeker: Get away from my star system!";
            _logColors[1] = new Color(0.45f, 0.85f, 1.0f);
            _logTexts[2] = $"[System] Collapse imminent in Sector {tier}";
            _logColors[2] = new Color(1.0f, 0.42f, 0.36f);
        }
        _logHead = 0;
        RefreshSystemLogLabels();
    }

    private void RefreshSystemLogLabels()
    {
        for (int i = 0; i < LogLineCount; i++)
        {
            int idx = (_logHead + i) % LogLineCount;
            if (_logLabels[i] != null)
            {
                _logLabels[i].Text = _logTexts[idx] ?? string.Empty;
                _logLabels[i].AddThemeColorOverride("font_color", _logColors[idx]);
            }
        }
    }

    private static Label MakeLabel(string text, int size = FontSize, int outline = 3)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.92f));
        l.AddThemeConstantOverride("outline_size", outline);
        return l;
    }

    private static StyleBoxFlat BuildBorderlessPanel(Color bgCol, int radius = 6, int padX = 12, int padY = 8) => new()
    {
        BgColor = bgCol,
        CornerRadiusTopLeft = radius,
        CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius,
        CornerRadiusBottomRight = radius,
        ContentMarginLeft = padX,
        ContentMarginRight = padX,
        ContentMarginTop = padY,
        ContentMarginBottom = padY,
    };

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

    private void Build()
    {
        _barBgStyle = BuildBarStyle(new Color(0.025f, 0.045f, 0.09f, 0.90f), new Color(0.24f, 0.42f, 0.58f, 0.65f), 1, 3);
        _draftCardBg = BuildGlassStyle(new Color(0.03f, 0.055f, 0.11f, 0.90f), new Color(0.25f, 0.85f, 1.0f, 0.85f), 2, 2, 8, 12, 8);

        var root = new Control { Name = "Root" };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(root);

        // Zone 5 Base Layer: World-Space Entity Nameplates + Edge Indicators
        _threats = new ThreatLayer { Name = "ThreatLayer", MouseFilter = Control.MouseFilterEnum.Ignore };
        _threats.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_threats);

        // Pooled 16-label Floating Combat Text inside ThreatLayer
        for (int i = 0; i < CombatPoolSize; i++)
        {
            var lbl = MakeLabel("", 18, 4);
            lbl.Visible = false;
            lbl.MouseFilter = Control.MouseFilterEnum.Ignore;
            _threats.AddChild(lbl);
            _combatLabels[i] = lbl;
        }

        // Zone 1: Top-Left Singularity Unit Frame + Circular Radar
        BuildZone1TopLeft(root);

        // Zone 2: Top-Right Borderless Leaderboard & Active Objectives
        BuildZone2TopRight(root);

        // Zone 3: Bottom-Center 5-Slot Square Icon Skill Dock + 620px Mass Bar + Draft Selector
        BuildZone3BottomCenter(root);

        // Zone 4: Bottom-Left System & Rival Telemetry Feed
        BuildZone4BottomLeft(root);

        // Centered Notification & Tutorial Overlays
        BuildBannersAndTutorial(root);
    }

    private void BuildZone1TopLeft(Control root)
    {
        var unitRoot = new Control { Name = "UnitFrame", MouseFilter = Control.MouseFilterEnum.Ignore };
        unitRoot.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        unitRoot.OffsetLeft = 18;
        unitRoot.OffsetTop = 14;
        unitRoot.OffsetRight = 350;
        unitRoot.OffsetBottom = 112;
        root.AddChild(unitRoot);

        _emblem = new SingularityEmblem
        {
            Name = "SingularityEmblem",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(0, 4),
            Size = new Vector2(84, 84),
        };
        unitRoot.AddChild(_emblem);

        var barsCol = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(96, 4),
            CustomMinimumSize = new Vector2(226, 86),
        };
        barsCol.AddThemeConstantOverride("separation", 4);
        unitRoot.AddChild(barsCol);

        // 3 Compact Exotic Core Socket Icon Badges
        var coresRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        coresRow.AddThemeConstantOverride("separation", 6);
        barsCol.AddChild(coresRow);
        for (int i = 0; i < 3; i++)
        {
            var badge = new CoreSocketBadge
            {
                CustomMinimumSize = new Vector2(24, 24),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _coreBadges[i] = badge;
            coresRow.AddChild(badge);
        }

        // Top Bar: Crimson Structural Integrity / Mass Health (#D9383A)
        _hpBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Value = 0.85,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(216, 14),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _hpBar.AddThemeStyleboxOverride("background", BuildBarStyle(new Color(0.08f, 0.03f, 0.04f, 0.88f), new Color(0.45f, 0.52f, 0.62f, 0.75f), 1, 2));
        _hpBar.AddThemeStyleboxOverride("fill", BuildBarStyle(new Color(0.851f, 0.220f, 0.227f, 0.96f), Colors.Transparent, 0, 2));
        barsCol.AddChild(_hpBar);

        // Slim secondary integrity sub-bar
        _armorSubBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Value = 0.72,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(150, 6),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _armorSubBar.AddThemeStyleboxOverride("background", BuildBarStyle(new Color(0.03f, 0.05f, 0.09f, 0.80f), new Color(0.32f, 0.42f, 0.54f, 0.55f), 1, 2));
        _armorSubBar.AddThemeStyleboxOverride("fill", BuildBarStyle(new Color(0.23f, 0.56f, 0.65f, 0.92f), Colors.Transparent, 0, 2));
        barsCol.AddChild(_armorSubBar);

        var pullLbl = MakeLabel("GRAVITY-PULL", 12, 2);
        pullLbl.AddThemeColorOverride("font_color", new Color(0.68f, 0.82f, 0.96f));
        barsCol.AddChild(pullLbl);

        // Bottom Bar: Cyan Gravitational Pull Power / Surge (#00D2FF)
        _pullBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Value = 0.72,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(180, 11),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _pullBar.AddThemeStyleboxOverride("background", BuildBarStyle(new Color(0.02f, 0.06f, 0.12f, 0.88f), new Color(0.28f, 0.56f, 0.76f, 0.75f), 1, 2));
        _pullBar.AddThemeStyleboxOverride("fill", BuildBarStyle(new Color(0.0f, 0.824f, 1.0f, 0.96f), Colors.Transparent, 0, 2));
        barsCol.AddChild(_pullBar);

        // Circular Polar Radar directly below unit frame (150x150)
        _miniMap = new MiniMap
        {
            Name = "MiniMap",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(MiniMap.MapSize, MiniMap.MapSize),
        };
        _miniMap.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        _miniMap.OffsetLeft = 18;
        _miniMap.OffsetTop = 120;
        _miniMap.OffsetRight = 18 + MiniMap.MapSize;
        _miniMap.OffsetBottom = 120 + MiniMap.MapSize;
        root.AddChild(_miniMap);
    }

    private void BuildZone2TopRight(Control root)
    {
        // GRAVITATIONAL DOMINANCE Leaderboard
        var lbPanel = new PanelContainer { Name = "LeaderboardPanel", MouseFilter = Control.MouseFilterEnum.Ignore };
        lbPanel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        lbPanel.OffsetLeft = -364;
        lbPanel.OffsetRight = -18;
        lbPanel.OffsetTop = 16;
        lbPanel.OffsetBottom = 136;
        lbPanel.AddThemeStyleboxOverride("panel", BuildBorderlessPanel(new Color(0.024f, 0.038f, 0.07f, 0.45f), 6, 14, 10));
        root.AddChild(lbPanel);

        var lbVBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        lbVBox.AddThemeConstantOverride("separation", 4);
        lbPanel.AddChild(lbVBox);

        var lbHeader = MakeLabel("GRAVITATIONAL DOMINANCE", 15, 3);
        lbHeader.AddThemeColorOverride("font_color", new Color(0.92f, 0.96f, 1.0f));
        lbVBox.AddChild(lbHeader);

        for (int i = 0; i < 3; i++)
        {
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 8);
            lbVBox.AddChild(row);

            var nameLbl = MakeLabel("", 14, 2);
            nameLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var massLbl = MakeLabel("", 14, 2);
            massLbl.HorizontalAlignment = HorizontalAlignment.Right;

            _lbNameLabels[i] = nameLbl;
            _lbMassLabels[i] = massLbl;
            row.AddChild(nameLbl);
            row.AddChild(massLbl);
        }

        // ACTIVE OBJECTIVES Block
        var objPanel = new PanelContainer { Name = "ObjectivesPanel", MouseFilter = Control.MouseFilterEnum.Ignore };
        objPanel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        objPanel.OffsetLeft = -364;
        objPanel.OffsetRight = -18;
        objPanel.OffsetTop = 148;
        objPanel.OffsetBottom = 278;
        objPanel.AddThemeStyleboxOverride("panel", BuildBorderlessPanel(new Color(0.024f, 0.038f, 0.07f, 0.45f), 6, 14, 10));
        root.AddChild(objPanel);

        var objVBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        objVBox.AddThemeConstantOverride("separation", 5);
        objPanel.AddChild(objVBox);

        var objHeader = MakeLabel("ACTIVE OBJECTIVES", 15, 3);
        objHeader.AddThemeColorOverride("font_color", new Color(0.92f, 0.96f, 1.0f));
        objVBox.AddChild(objHeader);

        for (int i = 0; i < 3; i++)
        {
            var lbl = MakeLabel("", 13, 2);
            lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            lbl.CustomMinimumSize = new Vector2(318, 0);
            lbl.AddThemeColorOverride("font_color", new Color(0.80f, 0.87f, 0.95f));
            _objLabels[i] = lbl;
            objVBox.AddChild(lbl);
        }
    }

    private void BuildZone3BottomCenter(Control root)
    {
        var dockRoot = new Control { Name = "BottomSkillDock", MouseFilter = Control.MouseFilterEnum.Ignore };
        dockRoot.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        dockRoot.OffsetLeft = -320;
        dockRoot.OffsetRight = 320;
        dockRoot.OffsetTop = -152;
        dockRoot.OffsetBottom = -10;
        root.AddChild(dockRoot);

        // 5-Slot Row of 64x64 Icon Frames
        var slotsRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        slotsRow.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        slotsRow.OffsetLeft = -245;
        slotsRow.OffsetRight = 245;
        slotsRow.OffsetTop = 0;
        slotsRow.OffsetBottom = 104;
        slotsRow.AddThemeConstantOverride("separation", 8);
        dockRoot.AddChild(slotsRow);

        var keyBadgeStyle = BuildGlassStyle(new Color(0.03f, 0.05f, 0.10f, 0.92f), new Color(0.45f, 0.58f, 0.72f, 0.75f), 1, 1, 3, 6, 1);

        for (int i = 0; i < SkillSlotCount; i++)
        {
            var slotCol = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(90, 102),
                Alignment = BoxContainer.AlignmentMode.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            slotCol.AddThemeConstantOverride("separation", 3);
            slotsRow.AddChild(slotCol);

            var keyCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var keyPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            keyPanel.AddThemeStyleboxOverride("panel", keyBadgeStyle);
            var keyLbl = MakeLabel(SkillKeyCaps[i], 11, 2);
            keyLbl.HorizontalAlignment = HorizontalAlignment.Center;
            keyLbl.AddThemeColorOverride("font_color", new Color(0.86f, 0.93f, 1.0f));
            keyPanel.AddChild(keyLbl);
            keyCenter.AddChild(keyPanel);
            slotCol.AddChild(keyCenter);

            var iconCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var icon = new SkillSlotIcon(i)
            {
                CustomMinimumSize = new Vector2(64, 64),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _skillIcons[i] = icon;
            iconCenter.AddChild(icon);
            slotCol.AddChild(iconCenter);

            var titleLbl = MakeLabel(SkillShortTitles[i], 11, 2);
            titleLbl.HorizontalAlignment = HorizontalAlignment.Center;
            titleLbl.AddThemeColorOverride("font_color", new Color(0.82f, 0.90f, 0.98f));
            _skillTitleLabels[i] = titleLbl;
            slotCol.AddChild(titleLbl);
        }

        // Full-Width 620px Glowing Cyan MASS Bar
        _massBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Value = 0.5,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(620, 26),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _massBar.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _massBar.OffsetLeft = -310;
        _massBar.OffsetRight = 310;
        _massBar.OffsetTop = -28;
        _massBar.OffsetBottom = -2;
        _massBar.AddThemeStyleboxOverride("background", BuildBarStyle(new Color(0.02f, 0.06f, 0.12f, 0.88f), new Color(0.25f, 0.88f, 1.0f, 0.90f), 1, 4));
        _massBar.AddThemeStyleboxOverride("fill", BuildBarStyle(new Color(0.04f, 0.52f, 0.72f, 0.94f), Colors.Transparent, 0, 3));
        dockRoot.AddChild(_massBar);

        _massBarLabel = MakeLabel("MASS: 5.42e26 kg / 10.0e26 kg (NEXT EVOLUTION)", 14, 2);
        _massBarLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _massBarLabel.VerticalAlignment = VerticalAlignment.Center;
        _massBarLabel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _massBarLabel.AddThemeColorOverride("font_color", Colors.White);
        _massBarLabel.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.95f));
        _massBarLabel.AddThemeConstantOverride("outline_size", 2);
        _massBarLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.85f));
        _massBarLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        _massBarLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        _massBar.AddChild(_massBarLabel);

        // Compact 3-Card Mutation Draft Selector above the Skill Dock
        _draftRow = new VBoxContainer { CustomMinimumSize = new Vector2(960, 185), Visible = false };
        _draftRow.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _draftRow.OffsetLeft = -480;
        _draftRow.OffsetRight = 480;
        _draftRow.OffsetTop = -345;
        _draftRow.OffsetBottom = -160;
        _draftRow.AddThemeConstantOverride("separation", 8);
        root.AddChild(_draftRow);

        _draftHeaderLabel = MakeLabel("", 20, 3);
        _draftHeaderLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _draftHeaderLabel.AddThemeColorOverride("font_color", new Color(0.72f, 0.96f, 1.0f));
        _draftRow.AddChild(_draftHeaderLabel);

        var cardsBox = new HBoxContainer { CustomMinimumSize = new Vector2(960, 150) };
        cardsBox.AddThemeConstantOverride("separation", 18);
        _draftRow.AddChild(cardsBox);

        for (int i = 0; i < 3; i++)
        {
            var card = new PanelContainer { CustomMinimumSize = new Vector2(308, 150) };
            card.AddThemeStyleboxOverride("panel", _draftCardBg);
            _cardPanels[i] = card;
            _cardLabels[i] = MakeLabel("", 16, 3);
            _cardLabels[i].AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _cardLabels[i].CustomMinimumSize = new Vector2(280, 128);
            card.AddChild(_cardLabels[i]);
            cardsBox.AddChild(card);
        }
    }

    private void BuildZone4BottomLeft(Control root)
    {
        var logPanel = new PanelContainer { Name = "SystemLogPanel", MouseFilter = Control.MouseFilterEnum.Ignore };
        logPanel.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        logPanel.OffsetLeft = 18;
        logPanel.OffsetRight = 548;
        logPanel.OffsetTop = -92;
        logPanel.OffsetBottom = -14;
        logPanel.AddThemeStyleboxOverride("panel", BuildGlassStyle(new Color(0.02f, 0.035f, 0.065f, 0.38f), new Color(0.0f, 0.824f, 1.0f, 0.90f), 3, 0, 3, 12, 8));
        root.AddChild(logPanel);

        var vbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 3);
        logPanel.AddChild(vbox);

        for (int i = 0; i < LogLineCount; i++)
        {
            var lbl = MakeLabel("", 14, 2);
            lbl.ClipText = true;
            lbl.CustomMinimumSize = new Vector2(510, 20);
            _logLabels[i] = lbl;
            vbox.AddChild(lbl);
        }
    }

    private void BuildBannersAndTutorial(Control root)
    {
        // Top-center notification / warning banner
        _warningLabel = MakeLabel("", 18, 3);
        _warningLabel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _warningLabel.OffsetLeft = -420;
        _warningLabel.OffsetRight = 420;
        _warningLabel.OffsetTop = 76;
        _warningLabel.OffsetBottom = 108;
        _warningLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _warningLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.55f, 0.25f));
        _warningLabel.Visible = false;
        root.AddChild(_warningLabel);

        // Top-center Auto-Demo / Tutorial banner
        _demoBannerPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _demoBannerPanel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _demoBannerPanel.OffsetLeft = -460;
        _demoBannerPanel.OffsetRight = 460;
        _demoBannerPanel.OffsetTop = 18;
        _demoBannerPanel.OffsetBottom = 64;
        _demoBannerPanel.AddThemeStyleboxOverride("panel", BuildGlassStyle(new Color(0.02f, 0.05f, 0.11f, 0.88f), new Color(0.25f, 0.88f, 1.0f, 0.85f), 2, 2, 8, 12, 6));
        var bannerMargin = new MarginContainer();
        bannerMargin.AddThemeConstantOverride("margin_left", 18);
        bannerMargin.AddThemeConstantOverride("margin_right", 18);
        bannerMargin.AddThemeConstantOverride("margin_top", 6);
        bannerMargin.AddThemeConstantOverride("margin_bottom", 6);
        _demoBannerPanel.AddChild(bannerMargin);
        var bannerLabel = MakeLabel("AUTO-DEMO / TUTORIAL MODE  \u00B7  AI Controlling Singularity P0  \u00B7  Press [ESC] to Exit", 20, 3);
        bannerLabel.HorizontalAlignment = HorizontalAlignment.Center;
        bannerLabel.AddThemeColorOverride("font_color", new Color(0.65f, 0.95f, 1.0f));
        bannerMargin.AddChild(bannerLabel);
        root.AddChild(_demoBannerPanel);

        // Upper-middle Freeze-Explain tutorial callout card
        _tutorialCalloutPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _tutorialCalloutPanel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _tutorialCalloutPanel.OffsetLeft = -520;
        _tutorialCalloutPanel.OffsetRight = 520;
        _tutorialCalloutPanel.OffsetTop = 110;
        _tutorialCalloutPanel.OffsetBottom = 385;
        _tutorialCalloutPanel.AddThemeStyleboxOverride("panel", BuildGlassStyle(new Color(0.025f, 0.05f, 0.11f, 0.92f), new Color(0.35f, 0.85f, 1.0f, 0.90f), 3, 2, 10, 14, 10));
        var calloutMargin = new MarginContainer();
        calloutMargin.AddThemeConstantOverride("margin_left", 24);
        calloutMargin.AddThemeConstantOverride("margin_right", 24);
        calloutMargin.AddThemeConstantOverride("margin_top", 18);
        calloutMargin.AddThemeConstantOverride("margin_bottom", 18);
        _tutorialCalloutPanel.AddChild(calloutMargin);

        var calloutVBox = new VBoxContainer();
        calloutVBox.AddThemeConstantOverride("separation", 12);
        calloutMargin.AddChild(calloutVBox);

        _tutorialTitleLabel = MakeLabel("", TitleFontSize);
        _tutorialTitleLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.95f, 1.0f));
        calloutVBox.AddChild(_tutorialTitleLabel);

        _tutorialBodyLabel = MakeLabel("", FontSize);
        _tutorialBodyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tutorialBodyLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        calloutVBox.AddChild(_tutorialBodyLabel);

        _tutorialTimerBar = new ProgressBar { MinValue = 0, MaxValue = 1, Value = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 12) };
        _tutorialTimerBar.AddThemeStyleboxOverride("background", _barBgStyle);
        _tutorialTimerBar.AddThemeStyleboxOverride("fill", BuildBarStyle(new Color(0.22f, 0.88f, 1.0f, 0.95f), Colors.Transparent));
        calloutVBox.AddChild(_tutorialTimerBar);

        _tutorialFooterLabel = MakeLabel("PAUSED  \u2014  Press [SPACE / ENTER / CLICK] to Resume   |   Press [ESC] to Exit Demo", FontSize);
        _tutorialFooterLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _tutorialFooterLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.45f));
        calloutVBox.AddChild(_tutorialFooterLabel);

        root.AddChild(_tutorialCalloutPanel);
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

    private static string DescribeCompact(in Mods m)
    {
        if (m.PullInc != 0) return $"+{m.PullInc * 100:0}% Pull Force";
        if (m.InfluenceInc != 0) return $"+{m.InfluenceInc * 100:0}% Pull Radius";
        if (m.DriftInc != 0) return $"+{m.DriftInc * 100:0}% Drift Thrust";
        if (m.GainInc != 0) return $"+{m.GainInc * 100:0}% Mass Gain";
        if (m.EssenceInc != 0) return $"+{m.EssenceInc * 100:0}% Dark Essence";
        if (m.CooldownRed != 0) return $"+{m.CooldownRed * 100:0}% Cooldown Haste";
        if (m.RailDamageInc != 0) return $"+{m.RailDamageInc * 100:0}% Lance Power";
        if (m.JetDurationInc != 0) return $"+{m.JetDurationInc * 100:0}% Quasar Duration";
        if (m.DensityAdd != 0) return $"+{m.DensityAdd:0} Horizon Density";
        if (m.SpinAdd != 0) return $"+{m.SpinAdd:0} Orbital Spin";
        if (m.ShedResistAdd != 0) return $"+{m.ShedResistAdd * 100:0}% Shed Armor";
        if (m.ThresholdAdd != 0) return $"+{m.ThresholdAdd:0.0} Pull Threshold";
        return Describe(m);
    }

    private static string SingularityDisplayName(int id, int playerId, bool forLeaderboard = false)
    {
        if (id == playerId) return forLeaderboard ? "SingularityPrime (YOU)" : "SingularityPrime";
        int rivalIdx = id > playerId ? id - 1 : id;
        return RivalNames[Math.Clamp(rivalIdx, 0, RivalNames.Length - 1)];
    }

    private readonly record struct TierHudMeta(string ClassTitle, string ObjectiveDevour, string NextShortTitle);

    private static readonly TierHudMeta[] TierMetaTable =
    {
        new("Cellular Class", "DEVOUR CELLULAR MATRIX", "ABYSSAL"),
        new("Abyssal Class", "DEVOUR ABYSSAL BIOSPHERE", "PLANETARY"),
        new("Planetary Class", "DEVOUR HELIX ASTEROID BELT", "STELLAR"),
        new("Stellar Class", "DEVOUR STELLAR CORONA", "SUPERMASSIVE"),
        new("Supermassive Class", "DEVOUR GALACTIC CORE", "GREAT ATTRACTOR"),
    };

    private static TierHudMeta GetTierMeta(int tier) =>
        TierMetaTable[Math.Clamp(tier, ScaleTiers.MinTier, ScaleTiers.MaxTier) - 1];

    public static string TierClassTitle(int tier) => GetTierMeta(tier).ClassTitle;

    private static string NextTierShortTitle(int tier) => GetTierMeta(tier).NextShortTitle;

    private const float Tier2MaxMassNg = 100.0f;

    private static int TierScientificExponent(int tier) =>
        18 + Math.Clamp(tier, ScaleTiers.MinTier, ScaleTiers.MaxTier) * 2;

    private static string FormatTierMicroMass(double scaledVal, string unit, bool twoDecimals)
    {
        if (twoDecimals) return $"{scaledVal:0.00} {unit}";
        double floor1 = Math.Floor(scaledVal * 10.0 + 1e-6) * 0.1;
        return $"{floor1:0.0} {unit}";
    }

    private static string FormatScientificKg(int tier, double log10Mass, float progress, bool raw, bool twoDecimals)
    {
        if (raw) return $"10^{log10Mass:0.00}";
        if (tier == 1)
        {
            double pg = Math.Clamp(progress * Singularity.Tier1MaxMassPg, 0.01, Singularity.Tier1MaxMassPg);
            return FormatTierMicroMass(pg, "pg", twoDecimals);
        }
        if (tier == 2)
        {
            double ng = Math.Clamp(progress * Tier2MaxMassNg, 0.01, Tier2MaxMassNg);
            return FormatTierMicroMass(ng, "ng", twoDecimals);
        }
        int exp = TierScientificExponent(tier);
        double mantissa = Math.Clamp(progress * 10.0, 0.5, 9.99);
        return twoDecimals ? $"{mantissa:0.00}e{exp} kg" : $"{mantissa:0.0}e{exp} kg";
    }

    private static string FormatNextTierMass(int tier, bool raw)
    {
        if (raw)
            return $"10^{ScaleTiers.FloorLog10Mass(Math.Min(tier + 1, ScaleTiers.MaxTier)):0.00}";
        if (tier == 1) return $"{Singularity.Tier1MaxMassPg:0.00} pg";
        if (tier == 2) return $"{Tier2MaxMassNg:0.00} ng";
        return $"10.0e{TierScientificExponent(tier)} kg";
    }

    private static string FormatAbsorbedMassPopup(int tier, float accumMass, bool raw)
    {
        if (raw)
        {
            double dexGain = Math.Clamp(accumMass * 0.04, 0.01, 0.25);
            return $"+{dexGain:0.00} dex\n+Mass Absorbed";
        }
        if (tier == 1)
        {
            double pgGain = Math.Clamp(accumMass * 0.45, 0.2, 4.8);
            return $"+{pgGain:0.0} pg\n+Mass Absorbed";
        }
        if (tier == 2)
        {
            double ngGain = Math.Clamp(accumMass * 0.45, 0.2, 4.8);
            return $"+{ngGain:0.0} ng\n+Mass Absorbed";
        }
        int exp = TierScientificExponent(tier) - 1;
        double kgDelta = Math.Clamp(accumMass * 0.85, 1.1, 9.8);
        return $"+{kgDelta:0.0}e{exp} kg\n+Mass Absorbed";
    }

    private static Color TagColor(MutationTag tag) => tag switch
    {
        MutationTag.Gravity => new Color(0.45f, 0.72f, 1.0f),
        MutationTag.Spin => new Color(1.0f, 0.75f, 0.25f),
        MutationTag.Mobility => new Color(0.25f, 0.95f, 0.95f),
        MutationTag.Economy => new Color(0.32f, 0.95f, 0.58f),
        _ => new Color(1.0f, 0.38f, 0.52f),
    };

    private static StyleBoxFlat BuildDraftCardStyle(Color borderCol)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.055f, 0.11f, 0.90f),
            BorderColor = borderCol,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
        sb.SetBorderWidthAll(2);
        return sb;
    }

    public override void _Process(double delta)
    {
        if (_warningRemainingSeconds > 0)
        {
            _warningRemainingSeconds -= delta;
            if (_warningRemainingSeconds <= 0 && _warningLabel != null)
                _warningLabel.Visible = false;
        }
        if (_tauntCooldownSeconds > 0)
        {
            _tauntCooldownSeconds -= delta;
        }

        if (_host == null) return;

        var s = _host.Singularities[_playerId];
        var (arena, myIdx) = _host.SlotOf(_playerId);
        var myPos = arena.World.Attractors[myIdx].Position;

        // 1. Check rival ascensions & proximity taunts
        for (int i = 0; i < _host.Singularities.Count; i++)
        {
            var r = _host.Singularities[i];
            if (r.Id == _playerId || !r.Alive) continue;
            if (r.Id >= 0 && r.Id < _lastRivalTiers.Length && r.TierIndex > _lastRivalTiers[r.Id])
            {
                _lastRivalTiers[r.Id] = r.TierIndex;
                string rName = SingularityDisplayName(r.Id, _playerId);
                ShowSaveWarning($"{rName} ASCENDED TO TIER {r.TierIndex} ({ScaleTiers.Names[r.TierIndex]})!", 3.5);
            }
            if (_tauntCooldownSeconds <= 0.0 && r.TierIndex == s.TierIndex)
            {
                var (ra, ri) = _host.SlotOf(r.Id);
                float distSq = System.Numerics.Vector2.DistanceSquared(myPos, ra.World.Attractors[ri].Position);
                if (distSq < 280f * 280f)
                {
                    _tauntCooldownSeconds = 18.0;
                    string taunt = s.TierIndex == 1
                        ? "First to the mitotic source wins!"
                        : "Get away from my star system!";
                    PushSystemLog($"{SingularityDisplayName(r.Id, _playerId)}: {taunt}", new Color(0.45f, 0.85f, 1.0f));
                }
            }
        }

        // 2. Check player ascension log
        if (_lastTier > 0 && s.TierIndex > _lastTier)
        {
            PushSystemLog($"[System] SingularityPrime has reached {TierClassTitle(s.TierIndex)}!", new Color(0.86f, 0.94f, 1.0f));
        }

        // 3. Process simulation events & skill casts for telemetry log and combat text
        if (arena.Tick != _lastArenaTick)
        {
            _lastArenaTick = arena.Tick;
            for (int cIdx = 0; cIdx < arena.CoreDropCount; cIdx++)
            {
                ref readonly var drop = ref arena.CoreDrops[cIdx];
                if (drop.SingularityId == _playerId)
                    ShowNotification($"EXOTIC CORE SOCKETED: {Defs.Cores[drop.CoreId].Name}");
            }

            float frameAbsorbed = 0f;
            for (int eIdx = 0; eIdx < arena.World.EventCount; eIdx++)
            {
                ref readonly var ev = ref arena.World.Events[eIdx];
                if (ev.AttractorIndex != myIdx) continue;
                if (ev.Kind == PhysEventKind.Consumed)
                {
                    frameAbsorbed += ev.Mass;
                    if (ev.BodyClass == BodyClass.Apex || ev.BodyClass == BodyClass.Hazard)
                    {
                        SpawnCombatText(myPos + new System.Numerics.Vector2(18f, -16f), "GRAVITY CRIT!", new Color(1.0f, 0.85f, 0.35f), 20);
                    }
                }
                else if (ev.Kind == PhysEventKind.ShedHit)
                {
                    ShowNotification("MASS SHED! Target resistance > Pull Power");
                    SpawnCombatText(myPos, "MASS SHED!", new Color(1.0f, 0.32f, 0.28f), 18);
                }
                else if (ev.Kind == PhysEventKind.ArmorStripped)
                {
                    ShowNotification("ARMOR PLATE SHATTERED!", 1.2);
                }
            }

            if (s.ConsumedCount > _prevPlayerConsumed)
            {
                _prevPlayerConsumed = s.ConsumedCount;
                _absorbAccumMass += Math.Max(0.5f, frameAbsorbed);
            }

            if ((s.SurgeTicks > 0 && _prevPlayerSurgeTicks == 0) || (s.JetTicks > 0 && _prevPlayerJetTicks == 0))
            {
                SpawnCombatText(myPos + new System.Numerics.Vector2(14f, 14f), "GRAVITY CRIT!", new Color(1.0f, 0.84f, 0.32f), 20);
            }
            _prevPlayerSurgeTicks = s.SurgeTicks;
            _prevPlayerJetTicks = s.JetTicks;
        }

        // Batch mass-absorption floating combat text (zero per-frame string allocs)
        _absorbBatchTimer += delta;
        if (_absorbAccumMass >= 2.0f && _absorbBatchTimer >= 0.40)
        {
            Color popupCol = s.TierIndex switch
            {
                1 => new Color(0.75f, 1.0f, 0.94f),
                2 => new Color(0.72f, 0.96f, 1.0f),
                _ => new Color(0.95f, 0.98f, 1.0f),
            };
            SpawnCombatText(
                myPos + new System.Numerics.Vector2(24f, 8f),
                FormatAbsorbedMassPopup(s.TierIndex, _absorbAccumMass, ShowRawLogMass),
                popupCol,
                15);
            _absorbAccumMass = 0f;
            _absorbBatchTimer = 0.0;
        }

        // 4. Update Zone 1 Unit Frame Bars & Exotic Core Socket Badges
        float hpRatio = Mathf.Clamp(0.72f + 0.28f * s.Stats.ShedResist - (s.DestabilizedTicks > 0 ? 0.35f : 0f), 0.15f, 1.0f);
        _hpBar.Value = hpRatio;
        _armorSubBar.Value = Mathf.Clamp(0.45f + s.Stats.ShedResist * 0.65f, 0.1f, 1.0f);

        float pullValue = s.SurgeTicks > 0 ? 1.0f : Mathf.Clamp(0.42f + 0.58f * s.Progress, 0.2f, 1.0f);
        int pullBucket = (int)(pullValue * 100f);
        if (pullBucket != _lastPullBucket)
        {
            _lastPullBucket = pullBucket;
            _pullBar.Value = pullValue;
        }

        int coreHash = (s.CoreSockets[0] + 1) | ((s.CoreSockets[1] + 1) << 8) | ((s.CoreSockets[2] + 1) << 16);
        if (coreHash != _lastCoreHash)
        {
            _lastCoreHash = coreHash;
            for (int i = 0; i < 3; i++)
            {
                _coreBadges[i].SetSocketed(s.CoreSockets[i] >= 0);
            }
        }

        // 5. Update Zone 3 Full-Width Mass Bar
        int massBucket = (int)(s.Log10Mass * 100);
        if (massBucket != _lastMassBucket || s.TierIndex != _lastTier || _lastRawMass != ShowRawLogMass)
        {
            _lastMassBucket = massBucket;
            float prog = Mathf.Clamp(s.Progress, 0f, 1f);
            _massBar.Value = prog;
            string curMass = FormatScientificKg(s.TierIndex, s.Log10Mass, prog, ShowRawLogMass, twoDecimals: true);
            string nextMass = FormatNextTierMass(s.TierIndex, ShowRawLogMass);
            _massBarLabel.Text = $"MASS: {curMass} / {nextMass} (NEXT EVOLUTION)";
        }

        // 6. Update Zone 2 Leaderboard (zero-allocation insertion sort over <= 8 singularities)
        UpdateLeaderboardAndObjectives(s);

        // 7. Update Zone 3 5-Slot Skill Cooldown Overlays
        for (int i = 0; i < 4; i++)
        {
            int total = Math.Max(1, s.CooldownFor(i));
            int cd = s.Cooldowns[i];
            bool isActive = (i == 1 && s.SurgeTicks > 0) || (i == 3 && s.JetTicks > 0);
            float cdRatio = cd > 0 ? Mathf.Clamp(cd / (float)total, 0f, 1f) : 0f;
            float cdSec = cd * (1f / 60f);
            _skillIcons[i].SetState(isActive, cdRatio, cdSec);
        }
        // Slot 4: RMB Gravity Spike / Impulse Thrust indicator
        bool rmbMoving = arena.World.Attractors[myIdx].Velocity.LengthSquared() > 2500f;
        _skillIcons[4].SetState(rmbMoving, 0f, 0f);

        // 8. Update Mutation Draft Cards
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
                    int tagCount = 0;
                    for (int m = 0; m < Defs.Mutations.Length; m++)
                    {
                        if (Defs.Mutations[m].Tag == def.Tag && ((s.MutationMask & (1UL << m)) != 0))
                            tagCount++;
                    }
                    Color tagCol = TagColor(def.Tag);
                    _cardPanels[i].AddThemeStyleboxOverride("panel", BuildDraftCardStyle(tagCol));
                    int filled = Math.Min(tagCount, 3);
                    string pips = new string('\u25CF', filled) + new string('\u25CB', 3 - filled);
                    string keystoneNote = tagCount >= 2 ? " \u2605" : "";
                    _cardLabels[i].Text = $"[{DraftKeys[i]}]\n{def.Name}\n{def.Tag.ToString().ToUpperInvariant()}  {pips}{keystoneNote}\n{DescribeCompact(def.Mods)}";
                }
            }
        }

        // Track last values after checks
        _lastTier = s.TierIndex;
        _lastLevel = s.Level;
        _lastConsumed = s.ConsumedCount;
        _lastRawMass = ShowRawLogMass;
        _lastOutcome = _host.Outcome;

        // 9. Animate Zone 5 Pooled Floating Combat Text (zero allocations)
        UpdateCombatPopups(delta);

        // 10. Queue redraw on ThreatLayer & MiniMap
        _threats.Host = _host;
        _threats.PlayerId = _playerId;
        _threats.Camera = Camera;
        _threats.QueueRedraw();

        _miniMap.Host = _host;
        _miniMap.PlayerId = _playerId;
        _miniMap.Camera = Camera;
        _miniMap.QueueRedraw();
    }

    private static bool HasAliveMitoticBoss(GravityWorld world)
    {
        if (world.BodyCount > 0 && world.Bodies[0].Alive != 0 && world.Bodies[0].VisualType == BioVisual.MitoticLeviathan)
            return true;
        for (int i = 1; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive != 0 && b.VisualType == BioVisual.MitoticLeviathan)
                return true;
        }
        return false;
    }

    private void UpdateLeaderboardAndObjectives(Singularity player)
    {
        if (_host == null) return;
        int count = Math.Min(_host.Singularities.Count, _rankIndices.Length);
        int aliveN = 0;
        for (int i = 0; i < count; i++)
        {
            if (_host.Singularities[i].Alive)
                _rankIndices[aliveN++] = i;
        }

        // Insertion sort descending by Log10Mass
        for (int i = 1; i < aliveN; i++)
        {
            int key = _rankIndices[i];
            double keyMass = _host.Singularities[key].Log10Mass;
            int j = i - 1;
            while (j >= 0 && _host.Singularities[_rankIndices[j]].Log10Mass < keyMass)
            {
                _rankIndices[j + 1] = _rankIndices[j];
                j--;
            }
            _rankIndices[j + 1] = key;
        }

        bool showMitoticBossRow = player.TierIndex == 1 && HasAliveMitoticBoss(_host.GetArena(ScaleTiers.MinTier).World);
        int lbHash = aliveN ^ (showMitoticBossRow ? 0x5A5A : 0) ^ (player.TierIndex << 20);
        for (int i = 0; i < Math.Min(3, aliveN); i++)
        {
            var sig = _host.Singularities[_rankIndices[i]];
            lbHash = (lbHash * 397) ^ (_rankIndices[i] * 31 + (int)(sig.Log10Mass * 100.0) + sig.TierIndex * 1000);
        }

        if (lbHash != _lastLbHash || _lastRawMass != ShowRawLogMass)
        {
            _lastLbHash = lbHash;
            for (int row = 0; row < 3; row++)
            {
                if (row == 2 && showMitoticBossRow)
                {
                    Color bossCol = new Color(1.0f, 0.48f, 0.32f);
                    _lbNameLabels[row].Text = "3. Mitotic Leviathan (BOSS)";
                    _lbMassLabels[row].Text = ShowRawLogMass ? "10^-9.35" : $"{Singularity.MitoticLeviathanMassPg:0.0} pg";
                    _lbNameLabels[row].AddThemeColorOverride("font_color", bossCol);
                    _lbMassLabels[row].AddThemeColorOverride("font_color", bossCol);
                    _lbNameLabels[row].Visible = true;
                    _lbMassLabels[row].Visible = true;
                }
                else if (row < aliveN)
                {
                    int sid = _rankIndices[row];
                    var sig = _host.Singularities[sid];
                    bool isPlayer = sid == _playerId;
                    Color rowCol = isPlayer ? new Color(1.0f, 0.835f, 0.310f) : new Color(0.88f, 0.93f, 0.98f);
                    _lbNameLabels[row].Text = $"{row + 1}. {SingularityDisplayName(sid, _playerId, forLeaderboard: true)}";
                    _lbMassLabels[row].Text = FormatScientificKg(sig.TierIndex, sig.Log10Mass, Mathf.Clamp(sig.Progress, 0f, 1f), ShowRawLogMass, twoDecimals: false);
                    _lbNameLabels[row].AddThemeColorOverride("font_color", rowCol);
                    _lbMassLabels[row].AddThemeColorOverride("font_color", rowCol);
                    _lbNameLabels[row].Visible = true;
                    _lbMassLabels[row].Visible = true;
                }
                else
                {
                    _lbNameLabels[row].Visible = false;
                    _lbMassLabels[row].Visible = false;
                }
            }
        }

        int pct = Math.Clamp((int)(player.Progress * 100f), 0, 100);
        int topRivalId = -1;
        for (int i = 0; i < aliveN; i++)
        {
            if (_rankIndices[i] != _playerId)
            {
                topRivalId = _rankIndices[i];
                break;
            }
        }

        int objHash = pct | (player.TierIndex << 8) | ((topRivalId + 1) << 16) | ((player.ApexConsumedInTier ? 1 : 0) << 24) | (showMitoticBossRow ? (1 << 25) : 0);
        if (objHash != _lastObjBucket)
        {
            _lastObjBucket = objHash;
            var meta = GetTierMeta(player.TierIndex);
            _objLabels[0].Text = $"- {meta.ObjectiveDevour} ({pct}% Completed)";
            if (player.TierIndex == 1)
            {
                _objLabels[1].Text = showMitoticBossRow ? "- ESCAPE MITOTIC LEVIATHAN" : "- ABSORB MITOTIC DAUGHTERS";
            }
            else if (topRivalId >= 0)
            {
                string rivalUpper = SingularityDisplayName(topRivalId, _playerId).ToUpperInvariant();
                _objLabels[1].Text = $"- SURPASS {rivalUpper}";
            }
            else
            {
                _objLabels[1].Text = "- ELIMINATE ALL SECTOR RIVALS";
            }
            _objLabels[2].Text = $"- EVOLVE TO {meta.NextShortTitle} TIER";
        }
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
                _combatLabels[i].Visible = false;
                continue;
            }

            Vector3 world3 = new(p.WorldPos.X, 1.5f, p.WorldPos.Y);
            if (Camera.IsPositionBehind(world3))
            {
                _combatLabels[i].Visible = false;
                continue;
            }
            Vector2 screenPos = Camera.UnprojectPosition(world3);
            float t = p.Age / p.Duration;
            p.OffsetY -= dt * 36f;
            _combatLabels[i].Position = screenPos + new Vector2(18f, p.OffsetY);
            float alpha = t < 0.2f ? t / 0.2f : Math.Clamp(1f - (t - 0.55f) / 0.45f, 0f, 1f);
            _combatLabels[i].Modulate = new Color(1f, 1f, 1f, alpha);
            _combatLabels[i].Visible = true;
        }
    }

    /// <summary>Custom circular singularity portrait emblem for Top-Left Unit Frame.</summary>
    private partial class SingularityEmblem : Control
    {
        public override void _Draw()
        {
            Vector2 c = Size * 0.5f;
            float r = MathF.Min(Size.X, Size.Y) * 0.46f;

            // Deep outer halo + metallic frame bezel
            DrawCircle(c, r, new Color(0.03f, 0.05f, 0.11f, 0.92f));
            DrawArc(c, r, 0f, Mathf.Tau, 48, new Color(0.32f, 0.72f, 0.96f, 0.85f), 2.5f, true);
            DrawArc(c, r - 4f, 0f, Mathf.Tau, 48, new Color(0.55f, 0.45f, 0.92f, 0.45f), 1.5f, true);

            // Stylized tilted spiral accretion ring
            DrawSetTransform(c, -0.35f, new Vector2(1.18f, 0.42f));
            DrawArc(Vector2.Zero, r * 0.88f, 0f, Mathf.Tau, 40, new Color(0.85f, 0.65f, 0.98f, 0.78f), 4.5f, true);
            DrawArc(Vector2.Zero, r * 0.70f, 0f, Mathf.Tau, 40, new Color(0.45f, 0.85f, 1.0f, 0.92f), 2.5f, true);
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

            // Pitch-black Schwarzschild event horizon core + photon rim
            DrawCircle(c, r * 0.48f, Colors.Black);
            DrawArc(c, r * 0.49f, 0f, Mathf.Tau, 32, new Color(1.0f, 0.88f, 0.68f, 0.90f), 1.6f, true);
        }
    }

    /// <summary>Compact 24x24 Exotic Core socket badge.</summary>
    private partial class CoreSocketBadge : Control
    {
        private bool _socketed;

        public void SetSocketed(bool socketed)
        {
            if (_socketed == socketed) return;
            _socketed = socketed;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var rect = new Rect2(Vector2.Zero, Size);
            Vector2 c = rect.GetCenter();
            DrawRect(rect, _socketed ? new Color(0.05f, 0.11f, 0.22f, 0.92f) : new Color(0.03f, 0.05f, 0.09f, 0.78f), true);
            Color border = _socketed ? new Color(0.35f, 0.88f, 1.0f, 0.95f) : new Color(0.28f, 0.36f, 0.48f, 0.65f);
            DrawRect(rect, border, false, 1.5f);
            if (_socketed)
            {
                DrawCircle(c, 6.5f, new Color(0.42f, 0.56f, 1.0f, 0.45f));
                DrawCircle(c, 3.2f, new Color(0.85f, 0.96f, 1.0f, 0.98f));
            }
            else
            {
                DrawArc(c, 4.5f, 0f, Mathf.Tau, 16, new Color(0.38f, 0.48f, 0.60f, 0.55f), 1.2f, true);
            }
        }
    }

    /// <summary>64x64 procedural cosmic skill slot icon with radial cooldown sweep overlay.</summary>
    private partial class SkillSlotIcon : Control
    {
        private readonly int _slot;
        private bool _active;
        private float _cdRatio;
        private float _cdSeconds;
        private int _lastHash = int.MinValue;
        private readonly Vector2[] _triBuf = new Vector2[3];

        public SkillSlotIcon(int slot)
        {
            _slot = slot;
        }

        public void SetState(bool active, float cdRatio, float cdSeconds)
        {
            int h = (active ? 1 : 0) | ((int)(cdRatio * 200f) << 2) | ((int)(cdSeconds * 10f) << 12);
            if (h == _lastHash) return;
            _lastHash = h;
            _active = active;
            _cdRatio = cdRatio;
            _cdSeconds = cdSeconds;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var rect = new Rect2(Vector2.Zero, Size);
            Vector2 c = rect.GetCenter();
            DrawRect(rect, new Color(0.025f, 0.045f, 0.095f, 0.94f), true);

            // Procedural icon artwork per slot
            switch (_slot)
            {
                case 0: // Q: Phase-Shear Blink (Cyan starburst rift)
                    DrawCircle(c, 22f, new Color(0.10f, 0.35f, 0.85f, 0.35f));
                    DrawCircle(c, 12f, new Color(0.25f, 0.78f, 1.0f, 0.60f));
                    DrawLine(c - new Vector2(20f, 0f), c + new Vector2(20f, 0f), new Color(0.75f, 0.96f, 1.0f), 2.2f, true);
                    DrawLine(c - new Vector2(0f, 20f), c + new Vector2(0f, 20f), new Color(0.75f, 0.96f, 1.0f), 2.2f, true);
                    DrawCircle(c, 5.5f, Colors.White);
                    break;
                case 1: // W: Implosion Pulse (Golden-cyan event horizon surge)
                    DrawCircle(c, 24f, new Color(0.10f, 0.45f, 0.85f, 0.35f));
                    DrawArc(c, 19f, 0f, Mathf.Tau, 32, new Color(0.35f, 0.88f, 1.0f, 0.95f), 2.8f, true);
                    DrawArc(c, 13f, 0f, Mathf.Tau, 28, new Color(1.0f, 0.82f, 0.38f, 0.92f), 2.0f, true);
                    DrawCircle(c, 9.5f, Colors.Black);
                    break;
                case 2: // E: Kinetic Rail Hurl (Blue-violet spiral salvo)
                    DrawCircle(c, 23f, new Color(0.18f, 0.24f, 0.85f, 0.42f));
                    DrawArc(c, 19f, 0.2f, Mathf.Pi + 0.5f, 24, new Color(0.45f, 0.65f, 1.0f, 0.92f), 3.0f, true);
                    DrawArc(c, 19f, Mathf.Pi + 0.2f, Mathf.Tau + 0.5f, 24, new Color(0.72f, 0.48f, 1.0f, 0.92f), 3.0f, true);
                    DrawCircle(c, 7.5f, Colors.Black);
                    break;
                case 3: // R: Quasar Lance (Purple-magenta supernova core)
                    DrawCircle(c, 24f, new Color(0.55f, 0.18f, 0.82f, 0.45f));
                    DrawCircle(c, 15f, new Color(0.88f, 0.38f, 1.0f, 0.65f));
                    DrawArc(c, 17f, 0f, Mathf.Tau, 32, new Color(1.0f, 0.72f, 1.0f, 0.85f), 1.8f, true);
                    DrawCircle(c, 6.5f, new Color(1.0f, 0.95f, 1.0f));
                    break;
                default: // RMB: Gravity Spike (Diagonal violet-cyan thrust lance)
                    DrawCircle(c, 22f, new Color(0.28f, 0.20f, 0.68f, 0.38f));
                    DrawLine(c + new Vector2(-18f, 18f), c + new Vector2(18f, -18f), new Color(0.55f, 0.88f, 1.0f), 4.0f, true);
                    DrawLine(c + new Vector2(-12f, 12f), c + new Vector2(16f, -16f), Colors.White, 2.0f, true);
                    DrawCircle(c + new Vector2(12f, -12f), 5.0f, new Color(0.85f, 0.62f, 1.0f));
                    break;
            }

            // Radial cooldown sweep overlay (zero-alloc triangle fan)
            if (_cdRatio > 0.01f)
            {
                const int segs = 24;
                int activeSegs = Math.Clamp((int)MathF.Ceiling(_cdRatio * segs), 1, segs);
                float startA = -Mathf.Pi * 0.5f;
                Color sweepColor = new Color(0.01f, 0.02f, 0.05f, 0.74f);
                _triBuf[0] = c;
                Vector2 prev = c + new Vector2(Mathf.Cos(startA), Mathf.Sin(startA)) * 31f;
                for (int k = 1; k <= activeSegs; k++)
                {
                    float ang = startA + (k / (float)segs) * Mathf.Tau * _cdRatio;
                    Vector2 next = c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 31f;
                    _triBuf[1] = prev;
                    _triBuf[2] = next;
                    DrawColoredPolygon(_triBuf, sweepColor);
                    prev = next;
                }
                DrawString(ThemeDB.FallbackFont, c + new Vector2(-12f, 5f), $"{_cdSeconds:0.0}", HorizontalAlignment.Center, 24, 14, new Color(0.88f, 0.94f, 1.0f));
            }

            // Frame border
            Color border = _active
                ? new Color(1.0f, 0.84f, 0.25f, 0.98f)
                : (_cdRatio > 0.01f ? new Color(0.25f, 0.34f, 0.48f, 0.75f) : new Color(0.25f, 0.84f, 1.0f, 0.90f));
            DrawRect(rect, border, false, _active ? 2.5f : 1.8f);
        }
    }

    /// <summary>150x150 circular polar radar below the top-left unit frame.</summary>
    private partial class MiniMap : Control
    {
        public const float MapSize = 150f;
        public const float Range = 520f;
        public SimHost? Host;
        public int PlayerId;
        public Camera3D? Camera;

        public override void _Draw()
        {
            var rect = new Rect2(Vector2.Zero, new Vector2(MapSize, MapSize));
            var c = rect.GetCenter();
            float radius = MapSize * 0.5f - 3f;

            DrawCircle(c, radius, new Color(0.02f, 0.04f, 0.09f, 0.72f));
            DrawArc(c, radius, 0, Mathf.Tau, 48, new Color(0.35f, 0.65f, 0.88f, 0.82f), 1.6f, true);
            DrawArc(c, radius * 0.66f, 0, Mathf.Tau, 40, new Color(0.35f, 0.60f, 0.82f, 0.28f), 1.0f, true);
            DrawArc(c, radius * 0.33f, 0, Mathf.Tau, 32, new Color(0.35f, 0.60f, 0.82f, 0.24f), 1.0f, true);
            DrawLine(c - new Vector2(radius, 0), c + new Vector2(radius, 0), new Color(0.35f, 0.60f, 0.82f, 0.20f), 1.0f);
            DrawLine(c - new Vector2(0, radius), c + new Vector2(0, radius), new Color(0.35f, 0.60f, 0.82f, 0.20f), 1.0f);

            if (Host == null) return;
            var me = Host.Singularities[PlayerId];
            var (arena, myIdx) = Host.SlotOf(PlayerId);
            var myPos = arena.World.Attractors[myIdx].Position;
            float radarRange = arena.TierIndex <= 2 ? 850f : Range;

            float yaw = Camera != null ? -Mathf.DegToRad(Camera.RotationDegrees.Y) : 0f;
            float cosYaw = Camera != null ? Mathf.Cos(yaw) : 1f;
            float sinYaw = Camera != null ? Mathf.Sin(yaw) : 0f;
            float scaleFactor = radius / radarRange;
            float maxLenSq = (radius - 4f) * (radius - 4f);

            // High-mass cluster & planetoid blips
            var bodies = arena.World.Bodies;
            int bodyCount = arena.World.BodyCount;
            for (int i = 0; i < bodyCount; i += 4)
            {
                ref var b = ref bodies[i];
                if (b.Alive == 0) continue;
                float dx = b.Position.X - myPos.X;
                float dz = b.Position.Y - myPos.Y;
                float rx = (dx * cosYaw - dz * sinYaw) * scaleFactor;
                float rz = (dx * sinYaw + dz * cosYaw) * scaleFactor;
                var off = new Vector2(rx, rz);
                if (off.LengthSquared() > maxLenSq) continue;

                if (b.VisualType == BioVisual.MitoticLeviathan)
                    DrawCircle(c + off, 4.2f, new Color(1.0f, 0.45f, 0.28f, 0.95f));
                else if (b.Class == BodyClass.Apex || b.Class == BodyClass.Hazard)
                    DrawCircle(c + off, 2.8f, arena.TierIndex == 1 ? new Color(0.28f, 0.96f, 0.78f, 0.88f) : new Color(1.0f, 0.82f, 0.25f, 0.88f));
                else if (b.Class == BodyClass.Tethered)
                    DrawCircle(c + off, 1.8f, arena.TierIndex == 1 ? new Color(0.22f, 0.86f, 0.65f, 0.55f) : new Color(0.42f, 0.78f, 1.0f, 0.55f));
            }

            // Rival singularity blips
            for (int i = 0; i < Host.Singularities.Count; i++)
            {
                var r = Host.Singularities[i];
                if (r.Id == PlayerId || !r.Alive) continue;
                var (ra, ri) = Host.SlotOf(r.Id);
                var rp = ra.World.Attractors[ri].Position;
                if (ra.TierIndex != arena.TierIndex)
                    rp = ScaleRebaser.ProjectPosition(rp, ra.TierIndex, arena.TierIndex);
                var off = new Vector2(rp.X - myPos.X, rp.Y - myPos.Y).Rotated(yaw) * scaleFactor;
                float len = off.Length();
                if (len > radius - 5f && len > 1e-4f) off = off / len * (radius - 5f);
                bool larger = r.Log10Mass - me.Log10Mass >= Singularity.MinMassMarginDecades;
                Color rCol = larger ? new Color(1.0f, 0.24f, 0.24f) : new Color(1.0f, 0.52f, 0.24f);
                DrawCircle(c + off, 4.5f, rCol);
                DrawArc(c + off, 7.5f, 0f, Mathf.Tau, 16, new Color(rCol.R, rCol.G, rCol.B, 0.45f), 1.0f, true);
            }

            // Cyan player center blip
            DrawCircle(c, 4.5f, new Color(0.0f, 0.92f, 1.0f));
            DrawArc(c, 7.5f, 0f, Mathf.Tau, 16, new Color(0.0f, 0.92f, 1.0f, 0.45f), 1.0f, true);
        }
    }

    /// <summary>World-space entity nameplates ([Lv. X] Name + slim crimson HP bar) with zero per-frame allocations.</summary>
    private partial class ThreatLayer : Control
    {
        public SimHost? Host;
        public int PlayerId;
        public Camera3D? Camera;
        private readonly string[] _cachedNameplates = new string[8];
        private readonly int[] _cachedLevels = { -1, -1, -1, -1, -1, -1, -1, -1 };

        public override void _Draw()
        {
            if (Host == null || Camera == null) return;
            var font = ThemeDB.FallbackFont;
            var player = Host.Singularities[PlayerId];
            var (playerArena, _) = Host.SlotOf(PlayerId);

            for (int i = 0; i < Host.Singularities.Count; i++)
            {
                var s = Host.Singularities[i];
                if (!s.Alive) continue;
                var (arena, idx) = Host.SlotOf(s.Id);
                if (arena.TierIndex != playerArena.TierIndex) continue;

                ref readonly var at = ref arena.World.Attractors[idx];
                // Project world position slightly up/back on the isometric view plane so nameplate sits cleanly above accretion disk
                Vector3 center3D = new(at.Position.X, 1.2f, at.Position.Y);
                if (Camera.IsPositionBehind(center3D)) continue;

                Vector2 centerScreen = Camera.UnprojectPosition(center3D);
                float worldR = MathF.Max(at.HorizonRadius * 3.2f, 14f);
                Vector3 topEdge3D = center3D + Camera.GlobalBasis.Y * worldR;
                Vector2 topEdgeScreen = Camera.UnprojectPosition(topEdge3D);
                float screenLift = MathF.Max(34f, MathF.Abs(centerScreen.Y - topEdgeScreen.Y) + 18f);
                Vector2 barPos = centerScreen + new Vector2(-52f, -screenLift);

                int dispLevel = s.TierIndex == 1
                    ? Math.Max(1, s.Level)
                    : (s.Level >= 10 ? s.Level : Math.Max(1, s.TierIndex * 10 + s.Level));
                if (s.Id < _cachedLevels.Length && _cachedLevels[s.Id] != dispLevel)
                {
                    _cachedLevels[s.Id] = dispLevel;
                    _cachedNameplates[s.Id] = $"[Lv. {dispLevel}] {SingularityDisplayName(s.Id, PlayerId)}";
                }
                string labelText = s.Id < _cachedNameplates.Length ? _cachedNameplates[s.Id] : string.Empty;

                // Centered [Lv. X] Nameplate with crisp black outline
                Vector2 textPos = barPos + new Vector2(-68f, -8f);
                DrawStringOutline(font, textPos, labelText, HorizontalAlignment.Center, 240, 15, 4, new Color(0f, 0f, 0f, 0.92f));
                DrawString(font, textPos, labelText, HorizontalAlignment.Center, 240, 15, Colors.White);

                // Slim crimson HP bar directly beneath nameplate
                float hpRatio = Mathf.Clamp(0.72f + 0.28f * s.Stats.ShedResist - (s.DestabilizedTicks > 0 ? 0.35f : 0f), 0.15f, 1.0f);
                var bgRect = new Rect2(barPos, new Vector2(104f, 7f));
                var fillRect = new Rect2(barPos + new Vector2(1f, 1f), new Vector2(102f * hpRatio, 5f));
                DrawRect(bgRect, new Color(0.06f, 0.03f, 0.05f, 0.85f), true);
                DrawRect(fillRect, new Color(0.851f, 0.220f, 0.227f, 0.96f), true);
                DrawRect(bgRect, new Color(0.45f, 0.54f, 0.64f, 0.72f), false, 1.0f);
            }
        }
    }
}
