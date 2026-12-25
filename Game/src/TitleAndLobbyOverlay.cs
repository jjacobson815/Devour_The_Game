using System;
using System.Text;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// Responsive Title, Pre-Run / Multiplayer Lobby, and Match Summary overlay matching the living-tissue
/// and black-hole look. Supports keyboard, mouse, and gamepad focus navigation at 1280x720 and 1920x1080,
/// with zero per-frame allocations.
/// </summary>
public partial class TitleAndLobbyOverlay : CanvasLayer
{
    public const int FontSize = 20;
    public const int TitleFontSize = 24;
    public const int HeroFontSize = 50;

    private static readonly string[] AttrNames =
    {
        "Pull", "Radius", "Density", "Spin", "Thrust"
    };

    private static readonly string[] ArchBlurbs =
    {
        "Heavy anchor build: widest horizon, strongest pull and shed resist.",
        "Fast orbiting hunter: quick drift thrust and high orbital spin.",
        "Skill-driven caster: widest gravity well and fastest cooldowns.",
    };

    public Func<int>? ReadSavedCampaignArea { get; set; }
    public event Action? ContinueCampaignRequested;
    public event Action<bool>? OpenLobbyRequested;
    public event Action? StartTutorialDemoRequested;
    public event Action? OpenCodexRequested;
    public event Action? QuitRequested;
    public event Action? BackToTitleRequested;
    public event Action<Archetype, int, ulong, bool, ArenaRuleset>? LaunchRunRequested;
    public event Action? PlayAgainLobbyRequested;
    public event Action? ReturnToTitleRequested;

    private AudioManager? _audio;
    private AudioManager? ResolveAudio() => _audio ??= GetParent()?.GetNodeOrNull<AudioManager>("AudioManager");

    public Archetype SelectedArchetype { get; private set; } = Archetype.KerrVortex;
    public ArenaRuleset SelectedRuleset { get; private set; } = ArenaRuleset.CampaignStadium;
    public int SelectedRivalCount { get; private set; } = 3;
    public bool SelectedRivalMovement { get; private set; } = true;
    public ulong SelectedSeed { get; private set; } = 20261106UL;
    public bool IsP2PMode { get; private set; }
    public ulong ActiveLobbyId { get; private set; }
    public string RelayStatus { get; private set; } = "Local/Mock SDR Active";

    private bool _built;
    private Control _titleView = null!;
    private Control _lobbyView = null!;
    private Control _startOverView = null!;
    private Button _startOverCancel = null!;
    private Control _summaryView = null!;

    private Button _titleContinueBtn = null!;
    private Button _titleCampaignBtn = null!;
    private Button _lobbyLaunchBtn = null!;
    private Button _summaryPlayAgainBtn = null!;
    private Button _summaryContinueBtn = null!;

    private readonly Button[] _archetypeButtons = new Button[3];
    private readonly PanelContainer[] _archetypePanels = new PanelContainer[3];
    private readonly Button[] _rivalButtons = new Button[3];
    private Control _classicConfigRow = null!;
    private Button _rivalMoveToggleBtn = null!;
    private LineEdit _seedInput = null!;
    private Button _modeToggleBtn = null!;
    private Button _rulesetToggleBtn = null!;
    private Label _modeStatusLabel = null!;
    private Label _lobbyControlsStrip = null!;

    private PanelContainer _summaryPanel = null!;
    private readonly Label[] _summaryMetricValues = new Label[6];
    private Label _summaryOutcomeLabel = null!;
    private Label _summarySubtitleLabel = null!;
    private Label _summaryStatsLabel = null!;
    private Label _summaryNextStepLabel = null!;

    public override void _Ready()
    {
        Layer = 10;
        EnsureGamepadCanPressButtons();
        BuildIfNeeded();
    }

    /// <summary>Godot's default "ui_accept" has keys only, so A moved focus on every menu but never pressed a button.</summary>
    private static void EnsureGamepadCanPressButtons()
    {
        var a = new InputEventJoypadButton { Device = -1, ButtonIndex = JoyButton.A };
        if (!InputMap.ActionHasEvent("ui_accept", a)) InputMap.ActionAddEvent("ui_accept", a);
    }

    public void ConfigureDefaults(Archetype archetype, int rivalCount, ulong seed, bool rivalMovement = true)
    {
        BuildIfNeeded();
        SelectedArchetype = archetype;
        SelectedRivalCount = Mathf.Clamp(rivalCount, 1, 3);
        SelectedRivalMovement = rivalMovement;
        SelectedSeed = seed;
        _seedInput.Text = seed.ToString();
        RefreshLobbySelectionVisuals();
    }

    public void ShowTitleView()
    {
        BuildIfNeeded();
        Visible = true;
        _titleView.Visible = true;
        _startOverView.Visible = false;
        _lobbyView.Visible = false;
        _summaryView.Visible = false;
        (_titleContinueBtn.Visible ? _titleContinueBtn : _titleCampaignBtn).GrabFocus();
    }

    public void SetCampaignContinue(int area)
    {
        BuildIfNeeded();
        _titleContinueBtn.Visible = area is 1 or 2;
        _titleContinueBtn.Text = $"Continue — Area {area}";
    }

    public void ShowLobbyView(bool p2pMode = false)
    {
        BuildIfNeeded();
        IsP2PMode = p2pMode;
        Visible = true;
        _titleView.Visible = false;
        _startOverView.Visible = false;
        _lobbyView.Visible = true;
        _summaryView.Visible = false;
        RefreshLobbySelectionVisuals();
        _lobbyLaunchBtn.GrabFocus();
    }

    /// <summary>Updates the P2P Lobby ID and Valve SDR relay status displayed in the lobby mode status label.</summary>
    public void SetP2PStatus(ulong lobbyId, string relayStatus = "Local/Mock SDR Active")
    {
        ActiveLobbyId = lobbyId;
        RelayStatus = relayStatus;
        if (_modeStatusLabel != null)
        {
            _modeStatusLabel.Text = IsP2PMode
                ? (lobbyId > 0
                    ? $"P2P Lobby ID: {lobbyId} | SDR Relay: {relayStatus} (Authoritative Host Active)"
                    : "P2P Lockstep Preview: Local authoritative host active (UDP lockstep transport ready for peer binding).")
                : (SelectedRuleset == ArenaRuleset.CampaignStadium
                    ? "Campaign: Breach 3 Bio-Anchors, devour the Mitotic Leviathan, cross the rift, and destroy what waits in the Abyssal Biosphere."
                    : "Classic 5-Tier Rival Arena: Outgrow AI singularities from Cellular scale to The Great Attractor.");
        }
    }

    public void ShowMatchSummaryView(SimHost host, int playerId, string? causeOfDeath = null)
    {
        BuildIfNeeded();
        Visible = true;
        _titleView.Visible = false;
        _startOverView.Visible = false;
        _lobbyView.Visible = false;
        _summaryView.Visible = true;

        var s = host.Singularities[playerId];
        bool playerWon = host.HasWon(playerId);
        var winner = host.WinnerId >= 0 && host.WinnerId < host.Singularities.Count
            ? host.Singularities[host.WinnerId] : null;
        string winnerLabel = winner?.IsRival == true ? $"AI Rival P{host.WinnerId}" : $"Player P{host.WinnerId}";

        string outcomeHeader = host.Outcome switch
        {
            MatchOutcome.VictoryAreaCleared => host.ClearedArea >= 2
                ? "CAMPAIGN VICTORY \u2014 ABYSSAL BIOSPHERE CLEARED"
                : "AREA 1 CLEARED \u2014 CELLULAR RIFT BREACHED",
            MatchOutcome.VictoryGreatAttractor => playerWon
                ? "COSMIC CONVERGENCE \u2014 GREAT ATTRACTOR DEVOURED"
                : $"DEFEAT \u2014 {winnerLabel.ToUpperInvariant()} CLAIMED THE GREAT ATTRACTOR",
            MatchOutcome.VictoryByConsumption => playerWon
                ? "HORIZON SUPREMACY \u2014 ALL RIVALS DEVOURED"
                : $"SINGULARITY DEVOURED \u2014 WINNER: P{host.WinnerId}",
            MatchOutcome.DefeatCollapsed => "SINGULARITY COLLAPSED",
            _ => s.Alive
                ? "RUN CONCLUDED"
                : "SINGULARITY COLLAPSED",
        };

        _summaryOutcomeLabel.Text = outcomeHeader;
        Color outcomeAccent = playerWon
            ? new Color(0.36f, 0.96f, 0.72f)
            : new Color(1.00f, 0.42f, 0.38f);
        _summaryOutcomeLabel.AddThemeColorOverride("font_color", outcomeAccent);
        _summaryPanel.AddThemeStyleboxOverride("panel", BuildGlassPanelStyle(outcomeAccent));

        int clampedTier = Mathf.Clamp(s.TierIndex, 1, ScaleTiers.MaxTier);
        float sec = host.Tick / 60f;
        int mins = (int)(sec / 60f);
        float remSec = sec - mins * 60f;
        string areaLabel = host.IsCampaign
            ? (s.TierIndex <= 1 ? "Area 1: Cellular Matrix" : "Area 2: Abyssal Biosphere")
            : $"Tier {s.TierIndex}: {ScaleTiers.Names[clampedTier]}";
        int coreCount = 0;
        for (int i = 0; i < Defs.CoreSockets; i++)
            if (s.CoreSockets[i] >= 0) coreCount++;
        int synergies = 0;
        for (int i = 0; i < 5; i++)
            if ((s.SynergyFlags & (1 << i)) != 0) synergies++;

        string defaultLossLine = host.IsCampaign
            ? (s.TierIndex <= 1
                ? "Your mass fell below critical stability in the Cellular Matrix."
                : "Your mass fell below critical stability in the Abyssal Biosphere.")
            : "Your singularity collapsed below the critical mass horizon.";

        _summarySubtitleLabel.Text = playerWon
            ? "Your event horizon endured and dominated the biosphere."
            : (!string.IsNullOrEmpty(causeOfDeath)
                ? $"Cause of Collapse: {causeOfDeath}"
                : host.Outcome == MatchOutcome.VictoryGreatAttractor
                    ? "Another singularity claimed the Great Attractor."
                    : host.Outcome == MatchOutcome.VictoryByConsumption
                        ? "Another singularity won by consumption."
                        : defaultLossLine);

        var sb = new StringBuilder(256);
        if (host.WinnerId >= 0 && host.WinnerId != playerId && host.WinnerId < host.Singularities.Count)
        {
            var w = host.Singularities[host.WinnerId];
            sb.Append($"Winner: {winnerLabel} ({Defs.Archetypes[(int)w.Archetype].Name}) \u2014 Tier {w.TierIndex}\n");
        }
        sb.Append($"Reached: {areaLabel}   |   Archetype: {Defs.Archetypes[(int)s.Archetype].Name}");
        _summaryStatsLabel.Text = sb.ToString();
        _summaryMetricValues[0].Text = $"{mins:00}:{remSec:00.0}";
        _summaryMetricValues[1].Text = s.ConsumedCount.ToString();
        _summaryMetricValues[2].Text = s.Level.ToString();
        _summaryMetricValues[3].Text = s.MutationCount.ToString();
        _summaryMetricValues[4].Text = synergies.ToString();
        _summaryMetricValues[5].Text = $"{coreCount}/3";

        _summaryNextStepLabel.Text = playerWon
            ? "Next Step: Select Play Again (Lobby) to try another Archetype or World Seed."
            : !host.IsCampaign
                ? "Tip: Rail Hurl knocks gold armor off before you close in. After a Shed Hit, collect the glowing debris to win mass back."
            : (s.TierIndex >= 2
                ? "Tip: Feed on Krill & Vent Pyrite until 45% mass, use Rail Hurl & Quasar Lance on the boss, and Blink out of pulls."
                : "Tip: Strip gold armor with Lash or Rail Hurl before closing in, and collect glowing debris orbs after a Shed Hit.");

        // If this run was restored from a checkpoint, the selected ruleset on
        // the old title/lobby need not match it. Play Again follows the run just lost.
        SelectedRuleset = host.Ruleset;
        _summaryContinueBtn.Visible = host.IsCampaign && !playerWon
            && host.Outcome != MatchOutcome.Ongoing && ReadSavedCampaignArea?.Invoke() == 2;
        (_summaryContinueBtn.Visible ? _summaryContinueBtn : _summaryPlayAgainBtn).GrabFocus();
    }

    public void HideUnavailableSummaryContinue()
    {
        _summaryContinueBtn.Visible = false;
        _summaryPlayAgainBtn.GrabFocus();
    }

    public void HideAll()
    {
        Visible = false;
    }

    private void BuildIfNeeded()
    {
        if (_built) return;
        _built = true;

        var root = new Control { Name = "OverlayRoot" };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        _titleView = BuildTitleView();
        _startOverView = BuildStartOverView();
        _lobbyView = BuildLobbyView();
        _summaryView = BuildSummaryView();

        root.AddChild(_titleView);
        root.AddChild(_startOverView);
        root.AddChild(_lobbyView);
        root.AddChild(_summaryView);

        RefreshLobbySelectionVisuals();
    }

    private Control BuildTitleView()
    {
        var container = new ColorRect
        {
            Name = "TitleView",
            Color = new Color(0.010f, 0.016f, 0.038f, 0.10f),
        };
        container.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        // Keep the real Area 1 attract-mode camera and black hole visible. A left-to-right scrim
        // protects the menu typography without hiding the living arena under a full-screen panel.
        var scrim = new TextureRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Texture = new GradientTexture2D
            {
                Width = 256, Height = 1,
                FillFrom = new Vector2(0f, 0.5f), FillTo = new Vector2(1f, 0.5f),
                Gradient = new Gradient
                {
                    Offsets = new[] { 0f, 0.35f, 0.70f, 1f },
                    Colors = new[] { new Color(0.012f, 0.020f, 0.038f, 0.86f),
                        new Color(0.012f, 0.020f, 0.038f, 0.66f),
                        new Color(0.012f, 0.020f, 0.038f, 0.10f),
                        new Color(0.012f, 0.020f, 0.038f, 0.24f) }
                }
            }
        };
        scrim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        container.AddChild(scrim);

        var stage = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        stage.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        stage.AddThemeConstantOverride("margin_left", 44);
        stage.AddThemeConstantOverride("margin_right", 44);
        stage.AddThemeConstantOverride("margin_top", 24);
        stage.AddThemeConstantOverride("margin_bottom", 24);
        container.AddChild(stage);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        stage.AddChild(row);
        var center = new CenterContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        row.AddChild(center);
        row.AddChild(new Control { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(574f, 0f) };
        panel.AddThemeStyleboxOverride("panel", BuildGlassPanelStyle(new Color(0.24f, 0.84f, 0.94f, 0.72f)));
        center.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 32);
        margin.AddThemeConstantOverride("margin_right", 32);
        margin.AddThemeConstantOverride("margin_top", 28);
        margin.AddThemeConstantOverride("margin_bottom", 28);
        panel.AddChild(margin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 14);
        margin.AddChild(vbox);

        // Event-horizon crest + Title
        var emblemRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        emblemRow.AddThemeConstantOverride("separation", 16);
        vbox.AddChild(emblemRow);

        emblemRow.AddChild(new EventHorizonCrest { CustomMinimumSize = new Vector2(70f, 70f) });

        var title = MakeLabel("ACCRETION", 66);
        title.AddThemeColorOverride("font_color", new Color(0.88f, 0.97f, 1.00f));
        emblemRow.AddChild(title);

        var subtitle = MakeLabel("DEVOUR FROM CELLULAR TISSUE TO THE ABYSSAL DEEP", 16);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        subtitle.AddThemeColorOverride("font_color", new Color(1.00f, 0.80f, 0.36f));
        vbox.AddChild(subtitle);

        _titleContinueBtn = MakeButton("Continue", 480f, primary: true);
        _titleContinueBtn.Visible = false;
        _titleContinueBtn.Pressed += () => ContinueCampaignRequested?.Invoke();
        vbox.AddChild(_titleContinueBtn);

        _titleCampaignBtn = MakeButton("Single-Player Campaign", 480f, primary: true);
        _titleCampaignBtn.Pressed += () =>
        {
            IsP2PMode = false;
            SelectedRuleset = ArenaRuleset.CampaignStadium;
            OpenLobbyRequested?.Invoke(false);
        };
        vbox.AddChild(_titleCampaignBtn);

        var classicBtn = MakeButton("Classic 5-Tier Rival Arena", 480f);
        classicBtn.Pressed += () =>
        {
            IsP2PMode = false;
            SelectedRuleset = ArenaRuleset.ClassicArena;
            OpenLobbyRequested?.Invoke(false);
        };
        vbox.AddChild(classicBtn);

        var demoBtn = MakeButton("Tutorial / Demo", 480f);
        demoBtn.Pressed += () =>
        {
            IsP2PMode = false;
            SelectedRuleset = ArenaRuleset.ClassicArena;
            StartTutorialDemoRequested?.Invoke();
        };
        vbox.AddChild(demoBtn);

        var mpBtn = MakeButton("Multiplayer Lobby (P2P Preview)", 480f);
        mpBtn.Pressed += () =>
        {
            IsP2PMode = true;
            SelectedRuleset = ArenaRuleset.ClassicArena;
            OpenLobbyRequested?.Invoke(true);
        };
        vbox.AddChild(mpBtn);

        var bottomRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        bottomRow.AddThemeConstantOverride("separation", 16);
        vbox.AddChild(bottomRow);

        var codexBtn = MakeButton("Cosmic Codex", 232f);
        codexBtn.Pressed += () => OpenCodexRequested?.Invoke();
        bottomRow.AddChild(codexBtn);

        var quitBtn = MakeButton("Quit", 232f);
        quitBtn.Pressed += () => QuitRequested?.Invoke();
        bottomRow.AddChild(quitBtn);

        var footer = MakeLabel("Keyboard, Mouse & Gamepad Ready  \u2022  Enter / A to Select", 14);
        footer.HorizontalAlignment = HorizontalAlignment.Center;
        footer.AddThemeColorOverride("font_color", new Color(0.62f, 0.78f, 0.90f));
        vbox.AddChild(footer);

        return container;
    }

    private void RequestLaunch()
    {
        // Every route (title, Play Again, or switching ruleset in the lobby) passes
        // this point. Only a real single-player campaign launch can replace a save.
        if (!IsP2PMode && SelectedRuleset == ArenaRuleset.CampaignStadium
            && ReadSavedCampaignArea?.Invoke() == 2)
        {
            _lobbyView.Visible = false;
            _startOverView.Visible = true;
            _startOverCancel.GrabFocus();
            return;
        }
        LaunchSelectedRun();
    }

    private void LaunchSelectedRun()
    {
        _startOverView.Visible = false;
        if (ulong.TryParse(_seedInput.Text, out ulong parsed))
            SelectedSeed = parsed;
        var ruleset = IsP2PMode ? ArenaRuleset.ClassicArena : SelectedRuleset;
        int rivals = ruleset == ArenaRuleset.CampaignStadium ? 0 : SelectedRivalCount;
        LaunchRunRequested?.Invoke(SelectedArchetype, rivals, SelectedSeed, SelectedRivalMovement, ruleset);
    }

    private void CancelStartOver()
    {
        _startOverView.Visible = false;
        _lobbyView.Visible = true;
        _lobbyLaunchBtn.GrabFocus();
    }

    public bool IsStartOverVisible => _built && Visible && _startOverView.Visible;

    public bool TryCancelStartOver(InputEvent e)
    {
        if (!IsStartOverVisible) return false;
        if (!e.IsActionPressed("ui_cancel") && e is not InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B })
            return false;
        GetViewport().SetInputAsHandled();
        CancelStartOver();
        return true;
    }

    private Control BuildStartOverView()
    {
        var container = new ColorRect { Name = "CampaignStartOverView", Color = new Color(0.010f, 0.016f, 0.038f, 0.72f), Visible = false };
        container.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        container.AddChild(center);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(620f, 260f) };
        panel.AddThemeStyleboxOverride("panel", BuildGlassPanelStyle(new Color(0.24f, 0.84f, 0.94f, 0.72f)));
        center.AddChild(panel);
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 32);
        margin.AddThemeConstantOverride("margin_right", 32);
        margin.AddThemeConstantOverride("margin_top", 24);
        margin.AddThemeConstantOverride("margin_bottom", 24);
        panel.AddChild(margin);
        var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        column.AddThemeConstantOverride("separation", 20);
        margin.AddChild(column);
        var title = MakeLabel("Start over?", 32);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        var warning = MakeLabel("This replaces your save at the start of Area 2 with a new one at Area 1.");
        warning.HorizontalAlignment = HorizontalAlignment.Center;
        warning.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(warning);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 16);
        column.AddChild(buttons);
        _startOverCancel = MakeButton("Cancel", 200f, primary: true);
        _startOverCancel.Pressed += CancelStartOver;
        buttons.AddChild(_startOverCancel);
        var start = MakeButton("Start over", 200f);
        start.Pressed += LaunchSelectedRun;
        buttons.AddChild(start);
        // Only these two choices are visible/focusable. Keep explicit tab and d-pad
        // neighbors so the safe default cannot navigate behind the question.
        _startOverCancel.FocusNeighborLeft = _startOverCancel.FocusNeighborRight =
            _startOverCancel.FocusNext = _startOverCancel.FocusPrevious = _startOverCancel.GetPathTo(start);
        start.FocusNeighborLeft = start.FocusNeighborRight =
            start.FocusNext = start.FocusPrevious = start.GetPathTo(_startOverCancel);
        return container;
    }

    private Control BuildLobbyView()
    {
        var container = new ColorRect
        {
            Name = "LobbyView",
            Color = new Color(0.010f, 0.016f, 0.038f, 0.56f),
            Visible = false,
        };
        container.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var outerMargin = new MarginContainer();
        outerMargin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        outerMargin.AddThemeConstantOverride("margin_left", 40);
        outerMargin.AddThemeConstantOverride("margin_right", 40);
        outerMargin.AddThemeConstantOverride("margin_top", 24);
        outerMargin.AddThemeConstantOverride("margin_bottom", 24);
        container.AddChild(outerMargin);

        var lobbyCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        outerMargin.AddChild(lobbyCenter);
        var mainPanel = new PanelContainer { CustomMinimumSize = new Vector2(1140f, 0f) };
        mainPanel.AddThemeStyleboxOverride("panel", BuildGlassPanelStyle(new Color(0.24f, 0.84f, 0.94f, 0.65f)));
        lobbyCenter.AddChild(mainPanel);

        var innerMargin = new MarginContainer();
        innerMargin.AddThemeConstantOverride("margin_left", 28);
        innerMargin.AddThemeConstantOverride("margin_right", 28);
        innerMargin.AddThemeConstantOverride("margin_top", 20);
        innerMargin.AddThemeConstantOverride("margin_bottom", 20);
        mainPanel.AddChild(innerMargin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 14);
        innerMargin.AddChild(vbox);

        // Header
        var headerTitle = MakeLabel("SINGULARITY SEEDING  \u2022  CHOOSE YOUR CORE", 30);
        headerTitle.AddThemeColorOverride("font_color", new Color(0.45f, 0.96f, 0.98f));
        vbox.AddChild(headerTitle);

        // Archetype cards row (3 responsive columns — fits 1280x720 and 1920x1080)
        var cardsRow = new HBoxContainer { CustomMinimumSize = new Vector2(0f, 250f) };
        cardsRow.AddThemeConstantOverride("separation", 16);
        vbox.AddChild(cardsRow);

        for (int i = 0; i < Defs.Archetypes.Length; i++)
        {
            int idx = i;
            var arch = Defs.Archetypes[i];

            var cardPanel = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            };
            cardPanel.AddThemeStyleboxOverride("panel", BuildArchetypeCardStyle(selected: false));
            _archetypePanels[i] = cardPanel;
            cardsRow.AddChild(cardPanel);

            var cardMargin = new MarginContainer();
            cardMargin.AddThemeConstantOverride("margin_left", 16);
            cardMargin.AddThemeConstantOverride("margin_right", 16);
            cardMargin.AddThemeConstantOverride("margin_top", 14);
            cardMargin.AddThemeConstantOverride("margin_bottom", 14);
            cardPanel.AddChild(cardMargin);

            var cardVBox = new VBoxContainer();
            cardVBox.AddThemeConstantOverride("separation", 8);
            cardMargin.AddChild(cardVBox);

            var archTitle = MakeLabel(arch.Name, 22);
            archTitle.AddThemeColorOverride("font_color", new Color(0.82f, 0.96f, 1.00f));
            cardVBox.AddChild(archTitle);

            var blurb = MakeLabel(ArchBlurbs[i], 15);
            blurb.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            blurb.AddThemeColorOverride("font_color", new Color(0.76f, 0.85f, 0.94f));
            cardVBox.AddChild(blurb);

            var attrsLabel = MakeLabel($"Stats: {FormatStartAttrs(arch.StartAttrs)}", 16);
            attrsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            cardVBox.AddChild(attrsLabel);

            var modsLabel = MakeLabel($"Innate: {HudOverlay.Describe(arch.Mods)}", 16);
            modsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            modsLabel.AddThemeColorOverride("font_color", new Color(1.00f, 0.82f, 0.36f));
            modsLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            cardVBox.AddChild(modsLabel);

            var selectBtn = MakeButton($"Select {arch.Name}", 200f);
            selectBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            selectBtn.Pressed += () =>
            {
                SelectedArchetype = arch.Id;
                RefreshLobbySelectionVisuals();
            };
            _archetypeButtons[idx] = selectBtn;
            cardVBox.AddChild(selectBtn);
        }

        // Row 1: Seed + Mode + Ruleset (always fits cleanly within 1200px at 1280x720)
        var configRow1 = new HBoxContainer();
        configRow1.AddThemeConstantOverride("separation", 14);
        vbox.AddChild(configRow1);

        configRow1.AddChild(MakeLabel("Seed:", 18));

        _seedInput = new LineEdit
        {
            Text = SelectedSeed.ToString(),
            CustomMinimumSize = new Vector2(180f, 44f),
            FocusMode = Control.FocusModeEnum.All,
        };
        _seedInput.AddThemeFontSizeOverride("font_size", 18);
        _seedInput.TextChanged += text =>
        {
            if (ulong.TryParse(text, out ulong parsed))
                SelectedSeed = parsed;
        };
        configRow1.AddChild(_seedInput);

        var randBtn = MakeButton("Random", 110f);
        randBtn.CustomMinimumSize = new Vector2(110f, 44f);
        randBtn.Pressed += () =>
        {
            SelectedSeed = (ulong)GD.Randi() | ((ulong)GD.Randi() << 32);
            if (SelectedSeed == 0) SelectedSeed = 1UL;
            _seedInput.Text = SelectedSeed.ToString();
        };
        configRow1.AddChild(randBtn);

        _rulesetToggleBtn = MakeButton("Ruleset: Campaign", 230f);
        _rulesetToggleBtn.CustomMinimumSize = new Vector2(230f, 44f);
        _rulesetToggleBtn.Pressed += () =>
        {
            SelectedRuleset = SelectedRuleset == ArenaRuleset.CampaignStadium
                ? ArenaRuleset.ClassicArena
                : ArenaRuleset.CampaignStadium;
            RefreshLobbySelectionVisuals();
        };
        configRow1.AddChild(_rulesetToggleBtn);

        _modeToggleBtn = MakeButton("Mode: Single-Player", 250f);
        _modeToggleBtn.CustomMinimumSize = new Vector2(250f, 44f);
        _modeToggleBtn.Pressed += () =>
        {
            IsP2PMode = !IsP2PMode;
            if (IsP2PMode) SelectedRuleset = ArenaRuleset.ClassicArena;
            RefreshLobbySelectionVisuals();
        };
        configRow1.AddChild(_modeToggleBtn);

        // Row 2: Classic-only AI Rival config (hidden in Single-Player Campaign!)
        var classicRow = new HBoxContainer();
        classicRow.AddThemeConstantOverride("separation", 14);
        _classicConfigRow = classicRow;
        vbox.AddChild(classicRow);

        classicRow.AddChild(MakeLabel("AI Rivals:", 18));
        for (int r = 1; r <= 3; r++)
        {
            int count = r;
            var rBtn = MakeButton(count.ToString(), 56f);
            rBtn.CustomMinimumSize = new Vector2(56f, 42f);
            rBtn.Pressed += () =>
            {
                SelectedRivalCount = count;
                RefreshLobbySelectionVisuals();
            };
            _rivalButtons[r - 1] = rBtn;
            classicRow.AddChild(rBtn);
        }

        _rivalMoveToggleBtn = MakeButton("Rivals Move: ON", 240f);
        _rivalMoveToggleBtn.CustomMinimumSize = new Vector2(240f, 42f);
        _rivalMoveToggleBtn.Pressed += () =>
        {
            SelectedRivalMovement = !SelectedRivalMovement;
            RefreshLobbySelectionVisuals();
        };
        classicRow.AddChild(_rivalMoveToggleBtn);

        // Mission & quick controls strip
        _modeStatusLabel = MakeLabel("", 16);
        _modeStatusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _modeStatusLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.90f, 1.00f));
        vbox.AddChild(_modeStatusLabel);

        _lobbyControlsStrip = MakeLabel("", 14);
        _lobbyControlsStrip.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _lobbyControlsStrip.AddThemeColorOverride("font_color", new Color(0.62f, 0.78f, 0.88f));
        vbox.AddChild(_lobbyControlsStrip);

        // Bottom action bar: Back, Codex & Launch Singularity
        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 16);
        vbox.AddChild(actionRow);

        var backBtn = MakeButton("Back", 170f);
        backBtn.Pressed += () => BackToTitleRequested?.Invoke();
        actionRow.AddChild(backBtn);

        var codexLobbyBtn = MakeButton("Cosmic Codex", 210f);
        codexLobbyBtn.Pressed += () => OpenCodexRequested?.Invoke();
        actionRow.AddChild(codexLobbyBtn);

        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        actionRow.AddChild(spacer);

        _lobbyLaunchBtn = MakeButton("Launch Singularity", 300f, primary: true);
        _lobbyLaunchBtn.Pressed += RequestLaunch;
        actionRow.AddChild(_lobbyLaunchBtn);

        return container;
    }

    private Control BuildSummaryView()
    {
        var container = new ColorRect
        {
            Name = "MatchSummaryView",
            Color = new Color(0.012f, 0.018f, 0.044f, 0.65f),
            Visible = false,
        };
        container.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        container.AddChild(center);

        _summaryPanel = new PanelContainer { CustomMinimumSize = new Vector2(1040f, 0f) };
        _summaryPanel.AddThemeStyleboxOverride("panel", BuildGlassPanelStyle(new Color(0.92f, 0.36f, 0.44f, 0.80f)));
        center.AddChild(_summaryPanel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 36);
        margin.AddThemeConstantOverride("margin_right", 36);
        margin.AddThemeConstantOverride("margin_top", 28);
        margin.AddThemeConstantOverride("margin_bottom", 28);
        _summaryPanel.AddChild(margin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 14);
        margin.AddChild(vbox);

        _summaryOutcomeLabel = MakeLabel("RUN COMPLETE", 34);
        _summaryOutcomeLabel.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(_summaryOutcomeLabel);

        _summarySubtitleLabel = MakeLabel("", 18);
        _summarySubtitleLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _summarySubtitleLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _summarySubtitleLabel.AddThemeColorOverride("font_color", new Color(1.00f, 0.80f, 0.36f));
        vbox.AddChild(_summarySubtitleLabel);

        _summaryStatsLabel = MakeLabel("", 18);
        _summaryStatsLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _summaryStatsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _summaryStatsLabel.AddThemeColorOverride("font_color", new Color(0.78f, 0.88f, 0.97f));
        vbox.AddChild(_summaryStatsLabel);

        var metrics = new GridContainer { Columns = 3 };
        metrics.AddThemeConstantOverride("h_separation", 12);
        metrics.AddThemeConstantOverride("v_separation", 12);
        vbox.AddChild(metrics);
        string[] names = { "RUN TIME", "MATTER DEVOURED", "LEVEL", "MUTATIONS", "SYNERGIES", "EXOTIC CORES" };
        for (int i = 0; i < names.Length; i++)
        {
            var metric = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0f, 96f)
            };
            metric.AddThemeStyleboxOverride("panel", BuildArchetypeCardStyle(selected: false));
            metrics.AddChild(metric);
            var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            column.AddThemeConstantOverride("separation", 4);
            metric.AddChild(column);
            var value = MakeLabel("—", 34);
            value.HorizontalAlignment = HorizontalAlignment.Center;
            value.AddThemeColorOverride("font_color", new Color(0.88f, 0.98f, 1.00f));
            column.AddChild(value);
            _summaryMetricValues[i] = value;
            var caption = MakeLabel(names[i], 15);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            caption.AddThemeColorOverride("font_color", new Color(0.62f, 0.83f, 0.91f));
            column.AddChild(caption);
        }

        _summaryNextStepLabel = MakeLabel("", 16);
        _summaryNextStepLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _summaryNextStepLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _summaryNextStepLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.88f, 0.96f));
        _summaryNextStepLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        vbox.AddChild(_summaryNextStepLabel);

        _summaryContinueBtn = MakeButton("Continue from Area 2", 300f, primary: true);
        _summaryContinueBtn.Visible = false;
        _summaryContinueBtn.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        _summaryContinueBtn.Pressed += () => ContinueCampaignRequested?.Invoke();
        vbox.AddChild(_summaryContinueBtn);

        var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        btnRow.AddThemeConstantOverride("separation", 24);
        vbox.AddChild(btnRow);

        _summaryPlayAgainBtn = MakeButton("Play Again (Lobby)", 300f, primary: true);
        _summaryPlayAgainBtn.Pressed += () => PlayAgainLobbyRequested?.Invoke();
        btnRow.AddChild(_summaryPlayAgainBtn);

        var returnTitleBtn = MakeButton("Return to Title", 260f);
        returnTitleBtn.Pressed += () => ReturnToTitleRequested?.Invoke();
        btnRow.AddChild(returnTitleBtn);

        return container;
    }

    private void RefreshLobbySelectionVisuals()
    {
        if (!_built) return;

        for (int i = 0; i < _archetypeButtons.Length; i++)
        {
            bool selected = (int)SelectedArchetype == i;
            _archetypeButtons[i].Text = selected
                ? $"\u25CF Selected: {Defs.Archetypes[i].Name}"
                : $"Select {Defs.Archetypes[i].Name}";
            _archetypePanels[i].AddThemeStyleboxOverride("panel", BuildArchetypeCardStyle(selected));
        }

        for (int i = 0; i < _rivalButtons.Length; i++)
        {
            bool selected = SelectedRivalCount == (i + 1);
            _rivalButtons[i].Modulate = selected ? new Color(0.55f, 0.96f, 1.0f) : Colors.White;
        }

        if (_rivalMoveToggleBtn != null)
        {
            _rivalMoveToggleBtn.Text = SelectedRivalMovement ? "Rivals Move: ON" : "Rivals Move: OFF";
            _rivalMoveToggleBtn.Modulate = SelectedRivalMovement ? new Color(0.6f, 1.0f, 0.75f) : new Color(1.0f, 0.65f, 0.35f);
        }

        bool campaign = !IsP2PMode && SelectedRuleset == ArenaRuleset.CampaignStadium;
        _classicConfigRow.Visible = !campaign;
        _modeToggleBtn.Text = IsP2PMode ? "Mode: P2P Preview" : "Mode: Single-Player";

        if (_rulesetToggleBtn != null)
        {
            _rulesetToggleBtn.Visible = !IsP2PMode;
            _rulesetToggleBtn.Text = campaign ? "Ruleset: Campaign" : "Ruleset: Classic Arena";
        }

        _modeStatusLabel.Text = IsP2PMode
            ? (ActiveLobbyId > 0
                ? $"P2P Lobby ID: {ActiveLobbyId} | SDR Relay: {RelayStatus} (Authoritative Host Active)"
                : "P2P Lockstep Preview: Local authoritative host active (UDP lockstep transport ready for peer binding).")
            : (campaign
                ? "Campaign: Breach 3 Bio-Anchors, devour the Mitotic Leviathan, fall through the rift, and destroy what waits in the Abyssal Biosphere."
                : "Classic 5-Tier Rival Arena: Outgrow AI singularities from Cellular scale to The Great Attractor.");

        _lobbyControlsStrip.Text = campaign
            ? "Left Click: move and attack  \u2022  WASD / Left Stick: move  \u2022  E / RT Lash  \u2022  RMB / LT Rail Hurl  \u2022  Space / RB Blink  \u2022  Q / LB Implosion  \u2022  R / Y Quasar  \u2022  ESC: menu, change keys"
            : "Controls: Click LMB Move  \u2022  Q Blink  \u2022  W Implosion  \u2022  E Rail Hurl  \u2022  R Quasar  \u2022  1/2/3 Draft  \u2022  ESC / Start Pause";
    }

    private static string FormatStartAttrs(int[] attrs)
    {
        var sb = new StringBuilder(64);
        for (int i = 0; i < attrs.Length && i < AttrNames.Length; i++)
        {
            if (attrs[i] == 0) continue;
            if (sb.Length > 0) sb.Append(" \u00B7 ");
            sb.Append(AttrNames[i]).Append(" +").Append(attrs[i]);
        }
        return sb.Length > 0 ? sb.ToString() : "Balanced Baseline";
    }

    private static Label MakeLabel(string text, int size = FontSize)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 2);
        return l;
    }

    private Button MakeButton(string text, float minWidth = 220f, bool primary = false)
    {
        var b = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(minWidth, 48f),
            FocusMode = Control.FocusModeEnum.All,
        };
        b.AddThemeFontSizeOverride("font_size", FontSize);

        Color bgNorm = primary ? new Color(0.08f, 0.24f, 0.28f, 0.94f) : new Color(0.05f, 0.08f, 0.16f, 0.86f);
        Color brdNorm = primary ? new Color(0.32f, 0.94f, 0.78f, 0.92f) : new Color(0.28f, 0.62f, 0.92f, 0.58f);
        Color bgHov = primary ? new Color(0.12f, 0.34f, 0.38f, 0.98f) : new Color(0.10f, 0.17f, 0.30f, 0.96f);
        Color brdFocus = new Color(1.00f, 0.80f, 0.32f, 1.00f);

        b.AddThemeStyleboxOverride("normal", BuildGlassButtonStyle(bgNorm, brdNorm));
        b.AddThemeStyleboxOverride("hover", BuildGlassButtonStyle(bgHov, new Color(0.45f, 0.94f, 1.00f, 0.94f)));
        b.AddThemeStyleboxOverride("pressed", BuildGlassButtonStyle(new Color(0.16f, 0.42f, 0.48f, 1.0f), brdFocus));
        b.AddThemeStyleboxOverride("hover_pressed", BuildGlassButtonStyle(new Color(0.16f, 0.42f, 0.48f, 1.0f), brdFocus));
        var focus = BuildGlassButtonStyle(Colors.Transparent, brdFocus);
        focus.SetBorderWidthAll(3);
        b.AddThemeStyleboxOverride("focus", focus);
        b.AddThemeStyleboxOverride("disabled", BuildGlassButtonStyle(new Color(0.04f, 0.06f, 0.09f, 0.80f), new Color(0.26f, 0.36f, 0.43f, 0.55f)));
        b.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1.00f));
        b.MouseEntered += () => { if (Visible) ResolveAudio()?.PlayUiHover(); };
        b.FocusEntered += () => { if (Visible) ResolveAudio()?.PlayUiHover(); };
        b.Pressed += () =>
        {
            var audio = ResolveAudio();
            if (audio == null) return;
            if (primary) audio.PlayUiConfirm();
            else if (text == "Back" || text == "Quit" || text == "Return to Title") audio.PlayUiCancel();
            else audio.PlayUiClick();
        };
        return b;
    }

    private static StyleBoxFlat BuildGlassPanelStyle(Color borderColor)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(0.022f, 0.034f, 0.072f, 0.90f),
            BorderColor = borderColor,
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14,
            ShadowColor = new Color(0f, 0f, 0f, 0.62f),
            ShadowSize = 16,
        };
        sb.SetBorderWidthAll(2);
        return sb;
    }

    private static StyleBoxFlat BuildArchetypeCardStyle(bool selected)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = selected ? new Color(0.036f, 0.068f, 0.120f, 0.92f) : new Color(0.016f, 0.026f, 0.056f, 0.84f),
            BorderColor = selected ? new Color(1.00f, 0.80f, 0.34f, 0.95f) : new Color(0.50f, 0.28f, 0.84f, 0.50f),
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
        };
        sb.SetBorderWidthAll(selected ? 2 : 1);
        return sb;
    }

    private static StyleBoxFlat BuildGlassButtonStyle(Color bg, Color border)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
        };
        sb.SetBorderWidthAll(2);
        return sb;
    }

    /// <summary>Zero-allocation vector event-horizon crest for the opening screen.</summary>
    private sealed partial class EventHorizonCrest : Control
    {
        public override void _Draw()
        {
            Vector2 c = Size * 0.5f;
            float r = MathF.Min(Size.X, Size.Y) * 0.46f;
            DrawCircle(c, r, new Color(0.08f, 0.28f, 0.42f, 0.28f));
            DrawArc(c, r, 0.15f, Mathf.Pi * 1.40f, 28, new Color(0.24f, 0.88f, 0.96f, 0.92f), 2.8f, true);
            DrawArc(c, r * 0.84f, Mathf.Pi * 0.75f, Mathf.Pi * 2.15f, 28, new Color(0.68f, 0.34f, 0.98f, 0.86f), 2.2f, true);
            DrawCircle(c, r * 0.50f, Colors.Black);
            DrawArc(c, r * 0.54f, 0f, Mathf.Tau, 28, new Color(1.00f, 0.84f, 0.40f, 0.98f), 2.0f, true);
        }
    }
}
