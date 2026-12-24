using System;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// Responsive Title, Pre-Run / Multiplayer Lobby, and Match Summary overlay.
/// Built in code with zero per-frame allocations and >= 22 px base font sizing for 1280x800 Steam Deck legibility.
/// </summary>
public partial class TitleAndLobbyOverlay : CanvasLayer
{
    public const int FontSize = 22;
    public const int TitleFontSize = 26;
    public const int HeroFontSize = 48;

    private static readonly string[] AttrNames =
    {
        "Pull", "Radius", "Density", "Spin", "Thrust"
    };

    public event Action<bool>? OpenLobbyRequested;
    public event Action? StartTutorialDemoRequested;
    public event Action? OpenCodexRequested;
    public event Action? QuitRequested;
    public event Action? BackToTitleRequested;
    public event Action<Archetype, int, ulong, bool, ArenaRuleset>? LaunchRunRequested;
    public event Action? PlayAgainLobbyRequested;
    public event Action? ReturnToTitleRequested;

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
    private Control _summaryView = null!;

    private readonly Button[] _archetypeButtons = new Button[3];
    private readonly PanelContainer[] _archetypePanels = new PanelContainer[3];
    private readonly Button[] _rivalButtons = new Button[3];
    private Button _rivalMoveToggleBtn = null!;
    private LineEdit _seedInput = null!;
    private Button _modeToggleBtn = null!;
    private Button _rulesetToggleBtn = null!;
    private Label _modeStatusLabel = null!;

    private Label _summaryOutcomeLabel = null!;
    private Label _summaryStatsLabel = null!;

    public override void _Ready()
    {
        Layer = 10;
        BuildIfNeeded();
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
        _lobbyView.Visible = false;
        _summaryView.Visible = false;
    }

    public void ShowLobbyView(bool p2pMode = false)
    {
        BuildIfNeeded();
        IsP2PMode = p2pMode;
        Visible = true;
        _titleView.Visible = false;
        _lobbyView.Visible = true;
        _summaryView.Visible = false;
        RefreshLobbySelectionVisuals();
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
                : "Single-Player Local Host: Deterministic 60 Hz simulation with AI singularity rivals.";
        }
    }

    public void ShowMatchSummaryView(SimHost host, int playerId)
    {
        BuildIfNeeded();
        Visible = true;
        _titleView.Visible = false;
        _lobbyView.Visible = false;
        _summaryView.Visible = true;

        var s = host.Singularities[playerId];
        bool playerWon = (host.Outcome == MatchOutcome.VictoryByConsumption || host.Outcome == MatchOutcome.VictoryGreatAttractor || host.Outcome == MatchOutcome.VictoryAreaCleared)
                         && host.WinnerId == playerId;

        string outcomeHeader = host.Outcome switch
        {
            MatchOutcome.VictoryAreaCleared => host.ClearedArea >= 2
                ? "ABYSSAL BIOSPHERE CLEARED  //  CONTAINMENT DRONE DESTROYED"
                : "AREA 1 CLEARED  //  CELLULAR RIFT BREACHED",
            MatchOutcome.VictoryGreatAttractor => playerWon
                ? "COSMIC CONVERGENCE  //  YOU CONSUMED THE GREAT ATTRACTOR"
                : $"DEFEAT  //  AI RIVAL P{host.WinnerId} CONSUMED THE GREAT ATTRACTOR",
            MatchOutcome.VictoryByConsumption => playerWon
                ? "HORIZON SUPREMACY  //  ALL RIVALS CONSUMED"
                : $"SINGULARITY CONSUMED  //  WINNER: P{host.WinnerId}",
            MatchOutcome.DefeatCollapsed => "GRAVITATIONAL COLLAPSE  //  HORIZON SHATTERED",
            _ => s.Alive
                ? $"RUN CONCLUDED  //  OUTCOME: {host.Outcome}"
                : $"SINGULARITY CONSUMED  //  WINNER: P{host.WinnerId}",
        };

        _summaryOutcomeLabel.Text = outcomeHeader;
        _summaryOutcomeLabel.Modulate = (playerWon && s.Alive)
            ? new Color(0.55f, 0.95f, 0.65f)
            : new Color(1.0f, 0.55f, 0.45f);

        int clampedTier = Mathf.Clamp(s.TierIndex, 1, ScaleTiers.MaxTier);
        if (host.WinnerId >= 0 && host.WinnerId != playerId && host.WinnerId < host.Singularities.Count)
        {
            var w = host.Singularities[host.WinnerId];
            _summaryStatsLabel.Text =
                $"Winner: AI Rival P{w.Id} ({Defs.Archetypes[(int)w.Archetype].Name}) — Tier {w.TierIndex}, Mass 10^{w.Log10Mass:0.00}\n" +
                $"Your Singularity (P0):\n" +
                $"Archetype: {Defs.Archetypes[(int)s.Archetype].Name}\n" +
                $"Final Scale Tier: Tier {s.TierIndex} ({ScaleTiers.Names[clampedTier]})\n" +
                $"Final Mass: 10^{s.Log10Mass:0.00}   |   Level: {s.Level}\n" +
                $"Matter & Rivals Consumed: {s.ConsumedCount}   |   Ticks Survived: {host.Tick}";
        }
        else
        {
            _summaryStatsLabel.Text =
                $"Outcome: {host.Outcome}   |   Winner: P{host.WinnerId}\n" +
                $"Archetype: {Defs.Archetypes[(int)s.Archetype].Name}\n" +
                $"Final Scale Tier: Tier {s.TierIndex} ({ScaleTiers.Names[clampedTier]})\n" +
                $"Final Mass: 10^{s.Log10Mass:0.00}   |   Level: {s.Level}\n" +
                $"Matter & Rivals Consumed: {s.ConsumedCount}   |   Ticks Survived: {host.Tick}";
        }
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
        _lobbyView = BuildLobbyView();
        _summaryView = BuildSummaryView();

        root.AddChild(_titleView);
        root.AddChild(_lobbyView);
        root.AddChild(_summaryView);

        RefreshLobbySelectionVisuals();
    }

    private Control BuildTitleView()
    {
        var container = new ColorRect
        {
            Name = "TitleView",
            Color = new Color(0.02f, 0.03f, 0.06f, 0.25f),
        };
        container.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        container.AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(680, 520) };
        panel.AddThemeStyleboxOverride("panel", BuildGlassPanelStyle(new Color(0.28f, 0.72f, 1.0f, 0.55f)));
        center.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 48);
        margin.AddThemeConstantOverride("margin_right", 48);
        margin.AddThemeConstantOverride("margin_top", 40);
        margin.AddThemeConstantOverride("margin_bottom", 40);
        panel.AddChild(margin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 20);
        margin.AddChild(vbox);

        var title = MakeLabel("ACCRETION", HeroFontSize);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.AddThemeColorOverride("font_color", new Color(0.7f, 0.9f, 1.0f));
        vbox.AddChild(title);

        var subtitle = MakeLabel("DETERMINISTIC SINGULARITY ARPG  //  TIERS 1\u20135", FontSize);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        subtitle.AddThemeColorOverride("font_color", new Color(0.75f, 0.78f, 0.88f));
        vbox.AddChild(subtitle);

        var singleBtn = MakeButton("Single-Player Campaign", 520);
        singleBtn.Modulate = new Color(0.65f, 1.0f, 0.82f);
        singleBtn.Pressed += () =>
        {
            IsP2PMode = false;
            SelectedRuleset = ArenaRuleset.CampaignStadium;
            OpenLobbyRequested?.Invoke(false);
        };
        vbox.AddChild(singleBtn);

        var classicBtn = MakeButton("Classic 5-Tier Rival Arena", 520);
        classicBtn.Pressed += () =>
        {
            IsP2PMode = false;
            SelectedRuleset = ArenaRuleset.ClassicArena;
            OpenLobbyRequested?.Invoke(false);
        };
        vbox.AddChild(classicBtn);

        var demoBtn = MakeButton("Tutorial / Demo", 520);
        demoBtn.Modulate = new Color(0.65f, 0.95f, 1.0f);
        demoBtn.Pressed += () =>
        {
            IsP2PMode = false;
            SelectedRuleset = ArenaRuleset.ClassicArena;
            StartTutorialDemoRequested?.Invoke();
        };
        vbox.AddChild(demoBtn);

        var mpBtn = MakeButton("Multiplayer Lobby (P2P Preview)", 520);
        mpBtn.Pressed += () =>
        {
            IsP2PMode = true;
            SelectedRuleset = ArenaRuleset.ClassicArena;
            OpenLobbyRequested?.Invoke(true);
        };
        vbox.AddChild(mpBtn);

        var codexBtn = MakeButton("Cosmic Codex", 520);
        codexBtn.Pressed += () => OpenCodexRequested?.Invoke();
        vbox.AddChild(codexBtn);

        var quitBtn = MakeButton("Quit", 520);
        quitBtn.Pressed += () => QuitRequested?.Invoke();
        vbox.AddChild(quitBtn);

        return container;
    }

    private Control BuildLobbyView()
    {
        var container = new ColorRect
        {
            Name = "LobbyView",
            Color = new Color(0.02f, 0.03f, 0.06f, 0.35f),
            Visible = false,
        };
        container.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var outerMargin = new MarginContainer();
        outerMargin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        outerMargin.AddThemeConstantOverride("margin_left", 80);
        outerMargin.AddThemeConstantOverride("margin_right", 80);
        outerMargin.AddThemeConstantOverride("margin_top", 48);
        outerMargin.AddThemeConstantOverride("margin_bottom", 48);
        container.AddChild(outerMargin);

        var mainPanel = new PanelContainer();
        mainPanel.AddThemeStyleboxOverride("panel", BuildGlassPanelStyle(new Color(0.28f, 0.72f, 1.0f, 0.45f)));
        outerMargin.AddChild(mainPanel);

        var innerMargin = new MarginContainer();
        innerMargin.AddThemeConstantOverride("margin_left", 32);
        innerMargin.AddThemeConstantOverride("margin_right", 32);
        innerMargin.AddThemeConstantOverride("margin_top", 28);
        innerMargin.AddThemeConstantOverride("margin_bottom", 28);
        mainPanel.AddChild(innerMargin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 20);
        innerMargin.AddChild(vbox);

        // Header
        var headerRow = new HBoxContainer();
        vbox.AddChild(headerRow);

        var headerTitle = MakeLabel("SINGULARITY SEEDING LOBBY  //  SELECT ARCHETYPE & WORLD PARAMETERS", TitleFontSize);
        headerTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        headerRow.AddChild(headerTitle);

        // Archetype cards row (3 columns)
        var cardsRow = new HBoxContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        cardsRow.AddThemeConstantOverride("separation", 20);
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
            _archetypePanels[i] = cardPanel;
            cardsRow.AddChild(cardPanel);

            var cardMargin = new MarginContainer();
            cardMargin.AddThemeConstantOverride("margin_left", 20);
            cardMargin.AddThemeConstantOverride("margin_right", 20);
            cardMargin.AddThemeConstantOverride("margin_top", 18);
            cardMargin.AddThemeConstantOverride("margin_bottom", 18);
            cardPanel.AddChild(cardMargin);

            var cardVBox = new VBoxContainer();
            cardVBox.AddThemeConstantOverride("separation", 12);
            cardMargin.AddChild(cardVBox);

            var archTitle = MakeLabel(arch.Name, TitleFontSize);
            archTitle.AddThemeColorOverride("font_color", new Color(0.7f, 0.9f, 1.0f));
            cardVBox.AddChild(archTitle);

            var attrsText = FormatStartAttrs(arch.StartAttrs);
            var attrsLabel = MakeLabel($"Starting Attributes:\n{attrsText}", FontSize);
            attrsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            cardVBox.AddChild(attrsLabel);

            var modsLabel = MakeLabel($"Innate Modifiers:\n{HudOverlay.Describe(arch.Mods)}", FontSize);
            modsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            modsLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.85f, 0.45f));
            modsLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            cardVBox.AddChild(modsLabel);

            var selectBtn = MakeButton($"Select {arch.Name}", 260);
            selectBtn.Pressed += () =>
            {
                SelectedArchetype = arch.Id;
                RefreshLobbySelectionVisuals();
            };
            _archetypeButtons[idx] = selectBtn;
            cardVBox.AddChild(selectBtn);
        }

        // Match configuration row (Rival count, Seed, Mode toggle)
        var configRow = new HBoxContainer();
        configRow.AddThemeConstantOverride("separation", 24);
        vbox.AddChild(configRow);

        // AI Rival Count (1-3)
        var rivalBox = new HBoxContainer();
        rivalBox.AddThemeConstantOverride("separation", 10);
        rivalBox.AddChild(MakeLabel("AI Rivals:", FontSize));
        for (int r = 1; r <= 3; r++)
        {
            int count = r;
            var rBtn = MakeButton(count.ToString(), 72);
            rBtn.Pressed += () =>
            {
                SelectedRivalCount = count;
                RefreshLobbySelectionVisuals();
            };
            _rivalButtons[r - 1] = rBtn;
            rivalBox.AddChild(rBtn);
        }
        configRow.AddChild(rivalBox);

        // AI Rival Movement Toggle (Enabled / Restricted)
        _rivalMoveToggleBtn = MakeButton("Rivals Move: ON", 260);
        _rivalMoveToggleBtn.Pressed += () =>
        {
            SelectedRivalMovement = !SelectedRivalMovement;
            RefreshLobbySelectionVisuals();
        };
        configRow.AddChild(_rivalMoveToggleBtn);

        // World Seed input + Randomize
        var seedBox = new HBoxContainer();
        seedBox.AddThemeConstantOverride("separation", 10);
        seedBox.AddChild(MakeLabel("World Seed:", FontSize));

        _seedInput = new LineEdit
        {
            Text = SelectedSeed.ToString(),
            CustomMinimumSize = new Vector2(220, 52),
        };
        _seedInput.AddThemeFontSizeOverride("font_size", FontSize);
        _seedInput.TextChanged += text =>
        {
            if (ulong.TryParse(text, out ulong parsed))
                SelectedSeed = parsed;
        };
        seedBox.AddChild(_seedInput);

        var randBtn = MakeButton("Random", 140);
        randBtn.Pressed += () =>
        {
            SelectedSeed = (ulong)GD.Randi() | ((ulong)GD.Randi() << 32);
            if (SelectedSeed == 0) SelectedSeed = 1UL;
            _seedInput.Text = SelectedSeed.ToString();
        };
        seedBox.AddChild(randBtn);
        configRow.AddChild(seedBox);

        // Mode toggle (Single-Player Local Host vs Host/Join P2P Lobby)
        _modeToggleBtn = MakeButton("Mode: Single-Player Local Host", 360);
        _modeToggleBtn.Pressed += () =>
        {
            IsP2PMode = !IsP2PMode;
            if (IsP2PMode) SelectedRuleset = ArenaRuleset.ClassicArena;
            RefreshLobbySelectionVisuals();
        };
        configRow.AddChild(_modeToggleBtn);

        _rulesetToggleBtn = MakeButton("Campaign", 260);
        _rulesetToggleBtn.Pressed += () =>
        {
            SelectedRuleset = SelectedRuleset == ArenaRuleset.CampaignStadium
                ? ArenaRuleset.ClassicArena
                : ArenaRuleset.CampaignStadium;
            RefreshLobbySelectionVisuals();
        };
        configRow.AddChild(_rulesetToggleBtn);

        _modeStatusLabel = MakeLabel("", FontSize);
        _modeStatusLabel.AddThemeColorOverride("font_color", new Color(0.75f, 0.85f, 1.0f));
        vbox.AddChild(_modeStatusLabel);

        // Bottom action bar: Back & Launch Singularity
        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 24);
        vbox.AddChild(actionRow);

        var backBtn = MakeButton("Back", 240);
        backBtn.Pressed += () => BackToTitleRequested?.Invoke();
        actionRow.AddChild(backBtn);

        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        actionRow.AddChild(spacer);

        var codexLobbyBtn = MakeButton("Cosmic Codex", 260);
        codexLobbyBtn.Pressed += () => OpenCodexRequested?.Invoke();
        actionRow.AddChild(codexLobbyBtn);

        var launchBtn = MakeButton("Launch Singularity", 360);
        launchBtn.Modulate = new Color(0.6f, 1.0f, 0.75f);
        launchBtn.Pressed += () =>
        {
            if (ulong.TryParse(_seedInput.Text, out ulong parsed))
                SelectedSeed = parsed;
            var ruleset = IsP2PMode ? ArenaRuleset.ClassicArena : SelectedRuleset;
            int rivals = ruleset == ArenaRuleset.CampaignStadium ? 0 : SelectedRivalCount;
            LaunchRunRequested?.Invoke(SelectedArchetype, rivals, SelectedSeed, SelectedRivalMovement, ruleset);
        };
        actionRow.AddChild(launchBtn);

        return container;
    }

    private Control BuildSummaryView()
    {
        var container = new ColorRect
        {
            Name = "MatchSummaryView",
            Color = new Color(0.02f, 0.03f, 0.06f, 0.86f),
            Visible = false,
        };
        container.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        container.AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(880, 460) };
        center.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 40);
        margin.AddThemeConstantOverride("margin_right", 40);
        margin.AddThemeConstantOverride("margin_top", 36);
        margin.AddThemeConstantOverride("margin_bottom", 36);
        panel.AddChild(margin);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 24);
        margin.AddChild(vbox);

        _summaryOutcomeLabel = MakeLabel("MATCH COMPLETE", TitleFontSize);
        _summaryOutcomeLabel.HorizontalAlignment = HorizontalAlignment.Center;
        vbox.AddChild(_summaryOutcomeLabel);

        _summaryStatsLabel = MakeLabel("", FontSize);
        _summaryStatsLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _summaryStatsLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        vbox.AddChild(_summaryStatsLabel);

        var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        btnRow.AddThemeConstantOverride("separation", 28);
        vbox.AddChild(btnRow);

        var playAgainBtn = MakeButton("Play Again (Lobby)", 340);
        playAgainBtn.Modulate = new Color(0.6f, 1.0f, 0.75f);
        playAgainBtn.Pressed += () => PlayAgainLobbyRequested?.Invoke();
        btnRow.AddChild(playAgainBtn);

        var returnTitleBtn = MakeButton("Return to Title", 340);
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
            _archetypeButtons[i].Modulate = selected ? new Color(0.55f, 0.95f, 1.0f) : Colors.White;
            _archetypePanels[i].Modulate = selected ? new Color(1.0f, 1.0f, 1.0f) : new Color(0.82f, 0.82f, 0.88f);
        }

        for (int i = 0; i < _rivalButtons.Length; i++)
        {
            bool selected = SelectedRivalCount == (i + 1);
            _rivalButtons[i].Modulate = selected ? new Color(0.55f, 0.95f, 1.0f) : Colors.White;
        }

        if (_rivalMoveToggleBtn != null)
        {
            _rivalMoveToggleBtn.Text = SelectedRivalMovement
                ? "Rivals Move: ON"
                : "Rivals Move: OFF (Stationary)";
            _rivalMoveToggleBtn.Modulate = SelectedRivalMovement
                ? new Color(0.6f, 1.0f, 0.75f)
                : new Color(1.0f, 0.65f, 0.35f);
        }

        _modeToggleBtn.Text = IsP2PMode
            ? "Mode: Host/Join P2P Lobby"
            : "Mode: Single-Player Local Host";
        if (_rulesetToggleBtn != null)
        {
            bool campaign = !IsP2PMode && SelectedRuleset == ArenaRuleset.CampaignStadium;
            _rulesetToggleBtn.Visible = !IsP2PMode;
            _rulesetToggleBtn.Text = campaign ? "Ruleset: Campaign" : "Ruleset: Classic Arena";
            _rulesetToggleBtn.Modulate = campaign ? new Color(0.55f, 0.95f, 1.0f) : Colors.White;
        }
        _modeStatusLabel.Text = IsP2PMode
            ? (ActiveLobbyId > 0
                ? $"P2P Lobby ID: {ActiveLobbyId} | SDR Relay: {RelayStatus} (Authoritative Host Active)"
                : "P2P Lockstep Preview: Local authoritative host active (UDP lockstep transport ready for peer binding).")
            : (SelectedRuleset == ArenaRuleset.CampaignStadium
                ? "Campaign: breach the Bio-Anchors, devour the Mitotic Guardian, fall through the rift and destroy what waits in the Abyssal Biosphere."
                : "Classic 5-Tier Rival Arena: Deterministic 60 Hz simulation with AI singularity rivals.");
    }

    private static string FormatStartAttrs(int[] attrs)
    {
        var sb = new System.Text.StringBuilder(64);
        for (int i = 0; i < attrs.Length && i < AttrNames.Length; i++)
        {
            if (attrs[i] == 0) continue;
            if (sb.Length > 0) sb.Append("  \u00B7  ");
            sb.Append(AttrNames[i]).Append(" +").Append(attrs[i]);
        }
        return sb.Length > 0 ? sb.ToString() : "Balanced Baseline";
    }

    private static Label MakeLabel(string text, int size = FontSize)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 4);
        return l;
    }

    private static Button MakeButton(string text, float minWidth = 240f)
    {
        var b = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(minWidth, 54),
        };
        b.AddThemeFontSizeOverride("font_size", FontSize);
        b.AddThemeStyleboxOverride("normal", BuildGlassButtonStyle(new Color(0.06f, 0.10f, 0.19f, 0.78f), new Color(0.28f, 0.62f, 0.95f, 0.55f)));
        b.AddThemeStyleboxOverride("hover", BuildGlassButtonStyle(new Color(0.11f, 0.19f, 0.34f, 0.90f), new Color(0.45f, 0.88f, 1.0f, 0.90f)));
        b.AddThemeStyleboxOverride("pressed", BuildGlassButtonStyle(new Color(0.15f, 0.28f, 0.48f, 0.95f), new Color(0.65f, 0.95f, 1.0f, 1.0f)));
        return b;
    }

    private static StyleBoxFlat BuildGlassPanelStyle(Color borderColor)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(0.03f, 0.05f, 0.10f, 0.64f),
            BorderColor = borderColor,
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14,
        };
        sb.SetBorderWidthAll(2);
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
}
