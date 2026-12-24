using System;
using Godot;
using Accretion.Core.Rpg;

namespace Accretion.Game;

/// <summary>
/// Responsive Cosmic Codex overlay displaying Environmental Containment Logs (Tiers 1-5),
/// all 16 Singularity Mutations, and all 7 Exotic Cores. Built once in code with zero per-frame allocations
/// and >= 22 px base font sizing for 1280x800 Steam Deck legibility.
/// </summary>
public partial class CodexOverlay : CanvasLayer
{
    public const int FontSize = 22;
    public const int TitleFontSize = 26;

    public event Action? CloseRequested;

    private bool _built;
    private Control _tiersSection = null!;
    private Control _mutationsSection = null!;
    private Control _coresSection = null!;
    private Button _tiersTabBtn = null!;
    private Button _mutationsTabBtn = null!;
    private Button _coresTabBtn = null!;

    public override void _Ready()
    {
        Layer = 20;
        BuildIfNeeded();
    }

    public void ShowCodex()
    {
        BuildIfNeeded();
        SelectSection(0);
        Visible = true;
    }

    public void HideCodex()
    {
        Visible = false;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible) return;
        if (@event.IsActionPressed("ui_cancel") ||
            (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }))
        {
            GetViewport().SetInputAsHandled();
            HideCodex();
            CloseRequested?.Invoke();
        }
    }

    private void BuildIfNeeded()
    {
        if (_built) return;
        _built = true;

        var backdrop = new ColorRect
        {
            Name = "Backdrop",
            Color = new Color(0.02f, 0.03f, 0.06f, 0.92f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);

        var outerMargin = new MarginContainer
        {
            Name = "OuterMargin",
        };
        outerMargin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        outerMargin.AddThemeConstantOverride("margin_left", 96);
        outerMargin.AddThemeConstantOverride("margin_right", 96);
        outerMargin.AddThemeConstantOverride("margin_top", 64);
        outerMargin.AddThemeConstantOverride("margin_bottom", 64);
        backdrop.AddChild(outerMargin);

        var mainPanel = new PanelContainer();
        outerMargin.AddChild(mainPanel);

        var innerMargin = new MarginContainer();
        innerMargin.AddThemeConstantOverride("margin_left", 32);
        innerMargin.AddThemeConstantOverride("margin_right", 32);
        innerMargin.AddThemeConstantOverride("margin_top", 24);
        innerMargin.AddThemeConstantOverride("margin_bottom", 24);
        mainPanel.AddChild(innerMargin);

        var rootVBox = new VBoxContainer();
        rootVBox.AddThemeConstantOverride("separation", 20);
        innerMargin.AddChild(rootVBox);

        // Header bar
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", 16);
        rootVBox.AddChild(headerRow);

        var titleLabel = MakeLabel("COSMIC CODEX  //  CONTAINMENT & SINGULARITY ARCHIVE", TitleFontSize);
        titleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        headerRow.AddChild(titleLabel);

        var closeBtn = MakeButton("Close (Esc)", 200);
        closeBtn.Pressed += () =>
        {
            HideCodex();
            CloseRequested?.Invoke();
        };
        headerRow.AddChild(closeBtn);

        // Section selector bar
        var tabRow = new HBoxContainer();
        tabRow.AddThemeConstantOverride("separation", 16);
        rootVBox.AddChild(tabRow);

        _tiersTabBtn = MakeButton($"Containment Logs (Tiers 1\u2013{Defs.CodexTiers.Length})", 420);
        _mutationsTabBtn = MakeButton($"Mutations ({Defs.Mutations.Length})", 320);
        _coresTabBtn = MakeButton($"Exotic Cores ({Defs.Cores.Length})", 320);

        _tiersTabBtn.Pressed += () => SelectSection(0);
        _mutationsTabBtn.Pressed += () => SelectSection(1);
        _coresTabBtn.Pressed += () => SelectSection(2);

        tabRow.AddChild(_tiersTabBtn);
        tabRow.AddChild(_mutationsTabBtn);
        tabRow.AddChild(_coresTabBtn);

        // Scrollable content area
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        rootVBox.AddChild(scroll);

        var contentHost = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        scroll.AddChild(contentHost);

        _tiersSection = BuildTiersSection();
        _mutationsSection = BuildMutationsSection();
        _coresSection = BuildCoresSection();

        contentHost.AddChild(_tiersSection);
        contentHost.AddChild(_mutationsSection);
        contentHost.AddChild(_coresSection);

        SelectSection(0);
    }

    private void SelectSection(int index)
    {
        _tiersSection.Visible = index == 0;
        _mutationsSection.Visible = index == 1;
        _coresSection.Visible = index == 2;

        _tiersTabBtn.Modulate = index == 0 ? new Color(0.55f, 0.9f, 1f) : Colors.White;
        _mutationsTabBtn.Modulate = index == 1 ? new Color(0.55f, 0.9f, 1f) : Colors.White;
        _coresTabBtn.Modulate = index == 2 ? new Color(0.55f, 0.9f, 1f) : Colors.White;
    }

    private static Control BuildTiersSection()
    {
        var vbox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 16);

        for (int i = 0; i < Defs.CodexTiers.Length; i++)
        {
            var entry = Defs.CodexTiers[i];
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var pad = new MarginContainer();
            pad.AddThemeConstantOverride("margin_left", 20);
            pad.AddThemeConstantOverride("margin_right", 20);
            pad.AddThemeConstantOverride("margin_top", 14);
            pad.AddThemeConstantOverride("margin_bottom", 14);
            card.AddChild(pad);

            var cardVBox = new VBoxContainer();
            cardVBox.AddThemeConstantOverride("separation", 8);
            pad.AddChild(cardVBox);

            var header = MakeLabel($"TIER {entry.TierIndex}  \u2014  {entry.Title}", TitleFontSize);
            header.AddThemeColorOverride("font_color", new Color(0.65f, 0.9f, 1.0f));
            cardVBox.AddChild(header);

            var body = MakeLabel(entry.ContainmentLog, FontSize);
            body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            cardVBox.AddChild(body);

            vbox.AddChild(card);
        }

        return vbox;
    }

    private static Control BuildMutationsSection()
    {
        var vbox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 12);

        for (int i = 0; i < Defs.Mutations.Length; i++)
        {
            var m = Defs.Mutations[i];
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var pad = new MarginContainer();
            pad.AddThemeConstantOverride("margin_left", 20);
            pad.AddThemeConstantOverride("margin_right", 20);
            pad.AddThemeConstantOverride("margin_top", 12);
            pad.AddThemeConstantOverride("margin_bottom", 12);
            card.AddChild(pad);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 24);
            pad.AddChild(row);

            var nameLbl = MakeLabel($"[{m.Id:00}] {m.Name}  ({m.Tag})", TitleFontSize);
            nameLbl.CustomMinimumSize = new Vector2(460, 0);
            nameLbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.85f, 0.45f));
            row.AddChild(nameLbl);

            string desc = m.Id >= 0 && m.Id < Defs.MutationDescriptions.Length ? Defs.MutationDescriptions[m.Id] : HudOverlay.Describe(m.Mods);
            var descLbl = MakeLabel(desc, FontSize);
            descLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            descLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(descLbl);

            vbox.AddChild(card);
        }

        return vbox;
    }

    private static Control BuildCoresSection()
    {
        var vbox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 14);

        for (int i = 0; i < Defs.Cores.Length; i++)
        {
            var c = Defs.Cores[i];
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var pad = new MarginContainer();
            pad.AddThemeConstantOverride("margin_left", 20);
            pad.AddThemeConstantOverride("margin_right", 20);
            pad.AddThemeConstantOverride("margin_top", 14);
            pad.AddThemeConstantOverride("margin_bottom", 14);
            card.AddChild(pad);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 24);
            pad.AddChild(row);

            var nameLbl = MakeLabel($"\u25CF  {c.Name}", TitleFontSize);
            nameLbl.CustomMinimumSize = new Vector2(460, 0);
            nameLbl.AddThemeColorOverride("font_color", new Color(0.75f, 0.6f, 1.0f));
            row.AddChild(nameLbl);

            string desc = c.Id >= 0 && c.Id < Defs.CoreDescriptions.Length ? Defs.CoreDescriptions[c.Id] : $"More Multiplier: {HudOverlay.Describe(c.Mods)}";
            var descLbl = MakeLabel(desc, FontSize);
            descLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            descLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(descLbl);

            vbox.AddChild(card);
        }

        return vbox;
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
            CustomMinimumSize = new Vector2(minWidth, 52),
        };
        b.AddThemeFontSizeOverride("font_size", FontSize);
        return b;
    }
}
