using System;
using Godot;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>The look shared by the pause, options and skill windows.</summary>
internal static class MenuStyle
{
    public static readonly Color Cyan = new(0.42f, 0.96f, 0.98f);
    public static readonly Color Gold = new(1.00f, 0.82f, 0.38f);
    public static readonly Color Text = new(0.88f, 0.94f, 1.0f);
    public static readonly Color Quiet = new(0.62f, 0.76f, 0.88f);
    private static readonly Color Focus = new(1.00f, 0.80f, 0.32f);

    public static Label Label(string text, int size, Color color, bool centered = false)
    {
        var l = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 3);
        if (centered) l.HorizontalAlignment = HorizontalAlignment.Center;
        return l;
    }

    public static T Style<T>(T b, float minWidth, float height, int fontSize, Action? hovered, bool primary = false) where T : Button
    {
        b.CustomMinimumSize = new Vector2(minWidth, height);
        b.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        b.FocusMode = Control.FocusModeEnum.All;
        b.AddThemeFontSizeOverride("font_size", fontSize);
        Color fill = primary ? new Color(0.08f, 0.24f, 0.28f, 0.94f) : new Color(0.05f, 0.08f, 0.16f, 0.88f);
        Color edge = primary ? new Color(0.32f, 0.94f, 0.78f, 0.92f) : new Color(0.32f, 0.62f, 0.88f, 0.65f);
        Color lit = primary ? new Color(0.12f, 0.34f, 0.38f, 0.98f) : new Color(0.10f, 0.16f, 0.28f, 0.96f);
        b.AddThemeStyleboxOverride("normal", Box(fill, edge, 8, 2, 12));
        b.AddThemeStyleboxOverride("hover", Box(lit, new Color(0.45f, 0.96f, 1.00f, 0.95f), 8, 2, 12));
        b.AddThemeStyleboxOverride("pressed", Box(new Color(0.16f, 0.42f, 0.48f), Focus, 8, 2, 12));
        b.AddThemeStyleboxOverride("hover_pressed", Box(new Color(0.16f, 0.42f, 0.48f), Focus, 8, 2, 12));
        b.AddThemeStyleboxOverride("focus", Box(new Color(0f, 0f, 0f, 0f), Focus, 8, 2, 12));
        b.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1.00f));
        if (hovered != null)
        {
            b.MouseEntered += () => { if (b.IsVisibleInTree()) hovered(); };
            b.FocusEntered += () => { if (b.IsVisibleInTree()) hovered(); };
        }
        return b;
    }

    public static Button Button(string text, float minWidth, Action pressed, Action? hovered, bool primary = false)
    {
        var b = Style(new Button { Text = text }, minWidth, 48f, 20, hovered, primary);
        b.Pressed += pressed;
        return b;
    }

    public static StyleBoxFlat Box(Color fill, Color edge, int corner, int border, int padding = 0)
    {
        var sb = new StyleBoxFlat { BgColor = fill, BorderColor = edge, ContentMarginLeft = padding, ContentMarginRight = padding };
        sb.SetCornerRadiusAll(corner);
        sb.SetBorderWidthAll(border);
        return sb;
    }

    public static StyleBoxFlat PanelBox()
    {
        var sb = Box(new Color(0.024f, 0.036f, 0.074f, 0.96f), new Color(0.28f, 0.86f, 0.94f, 0.86f), 14, 2);
        sb.ShadowColor = new Color(0f, 0f, 0f, 0.65f);
        sb.ShadowSize = 18;
        return sb;
    }

    /// <summary>Dims the game, blocks clicks to it, and centers one panel. Returns the panel's column.</summary>
    public static VBoxContainer CenteredPanel(CanvasLayer layer, float width, out ColorRect backdrop)
    {
        backdrop = new ColorRect { Color = new Color(0.012f, 0.018f, 0.044f, 0.78f), MouseFilter = Control.MouseFilterEnum.Stop };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(backdrop);
        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.AddChild(center);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(width, 0f) };
        panel.AddThemeStyleboxOverride("panel", PanelBox());
        center.AddChild(panel);
        return Column(panel, 32, 26, 14);
    }

    public static VBoxContainer Column(Container parent, int side, int top, int gap)
    {
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_left", side);
        pad.AddThemeConstantOverride("margin_right", side);
        pad.AddThemeConstantOverride("margin_top", top);
        pad.AddThemeConstantOverride("margin_bottom", top);
        parent.AddChild(pad);
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", gap);
        pad.AddChild(column);
        return column;
    }
}

/// <summary>Shows the key of a slot or direction. Press it, then press the new key. Escape keeps the old one.</summary>
internal sealed partial class KeyButton : Button
{
    private readonly ControlBindings _controls;
    private bool _listening;

    /// <summary>The slot (0 to 6) or direction (7 to 10) as in <see cref="ControlBindings.KeyOf"/>.</summary>
    public int Index { get; set; }

    public KeyButton(ControlBindings controls, int index)
    {
        _controls = controls;
        Index = index;
        ClipText = true;
        SetProcessInput(false);
        Pressed += () => Listen(true);
        VisibilityChanged += () => { if (!IsVisibleInTree()) Listen(false); };
    }

    public void Refresh() { if (!_listening) Text = Keys.LongLabel(_controls.KeyOf(Index)); }

    private void Listen(bool on)
    {
        _listening = on;
        SetProcessInput(on);
        if (on) Text = "Press a key...";
        else Refresh();
    }

    // Runs before the menus see the event, so Escape or a click here never closes a window.
    public override void _Input(InputEvent e)
    {
        if (!_listening) return;
        if (e is InputEventJoypadButton { Pressed: true }) { Listen(false); return; }
        if (e is not (InputEventKey or InputEventMouseButton)) return;
        GetViewport().SetInputAsHandled();
        int key = Keys.Pressed(e);
        if (key == 0) return;
        if (key == (int)Key.Escape) { Listen(false); return; }
        if (!Keys.IsAllowed(key)) { Text = "Used by the game"; return; }
        Listen(false);
        _controls.SetKey(Index, key);
    }
}
