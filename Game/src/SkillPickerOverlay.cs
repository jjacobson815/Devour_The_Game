using System;
using Godot;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>Opens above a clicked slot of the skill bar to choose its skill or its key. The game waits while it is open.</summary>
public partial class SkillPickerOverlay : CanvasLayer
{
    public event Action? ButtonHovered;
    public event Action? Picked;

    private readonly ControlBindings _controls;
    private readonly Button[] _choices = new Button[ControlBindings.ActionCount];
    private int _slot;
    private PanelContainer _panel = null!;
    private Label _title = null!;
    private Label _hint = null!;
    private KeyButton _key = null!;

    public SkillPickerOverlay(ControlBindings controls) => _controls = controls;

    public override void _Ready()
    {
        Layer = 14;
        Visible = false;
        Build();
        _controls.Changed += Refresh;
    }

    /// <param name="above">The slot on screen.</param>
    public void Open(int slot, Rect2 above)
    {
        _slot = slot;
        _key.Index = slot;
        Refresh();
        _hint.Text = Keys.ActionHints[(int)_controls.ActionOf(slot)];
        Visible = true;
        _panel.ResetSize();
        _panel.Position = new Vector2(above.Position.X, above.Position.Y - 12f - _panel.Size.Y);
        _choices[(int)_controls.ActionOf(slot)].GrabFocus();
    }

    public void Close() => Visible = false;

    private void Refresh()
    {
        _key.Refresh();
        _title.Text = "SKILL FOR " + Keys.LongLabel(_controls.KeyOf(_slot)).ToUpperInvariant();
        for (int i = 0; i < _choices.Length; i++) _choices[i].SetPressedNoSignal(i == (int)_controls.ActionOf(_slot));
    }

    private void Build()
    {
        void Hover() => ButtonHovered?.Invoke();
        var outside = new ColorRect { Color = new Color(0f, 0f, 0f, 0.35f), MouseFilter = Control.MouseFilterEnum.Stop };
        outside.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        outside.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true }) Close(); };
        AddChild(outside);
        _panel = new PanelContainer { CustomMinimumSize = new Vector2(400f, 0f) };
        _panel.AddThemeStyleboxOverride("panel", MenuStyle.PanelBox());
        AddChild(_panel);
        var column = MenuStyle.Column(_panel, 18, 14, 6);
        column.AddChild(_title = MenuStyle.Label("", 20, MenuStyle.Cyan, centered: true));

        for (int i = 0; i < _choices.Length; i++)
        {
            // "Empty" is the first action but belongs at the end of the list.
            int action = (i + 1) % _choices.Length;
            var b = MenuStyle.Style(new Button { Text = Keys.ActionNames[action], ToggleMode = true, Alignment = HorizontalAlignment.Left }, 364f, 40f, 18, Hover);
            b.Pressed += () => { _controls.Assign(_slot, (SlotAction)action); Picked?.Invoke(); Close(); };
            b.MouseEntered += () => _hint.Text = Keys.ActionHints[action];
            b.FocusEntered += () => _hint.Text = Keys.ActionHints[action];
            column.AddChild(_choices[action] = b);
        }
        _hint = MenuStyle.Label("", 15, MenuStyle.Quiet);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.CustomMinimumSize = new Vector2(364f, 44f);
        column.AddChild(_hint);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        column.AddChild(row);
        var label = MenuStyle.Label("Change key:", 18, MenuStyle.Text);
        label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(label);
        row.AddChild(_key = MenuStyle.Style(new KeyButton(_controls, 0), 240f, 42f, 18, Hover));
    }
}
