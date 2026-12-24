using System;
using Godot;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>Sound, display and controls. Every change applies and is stored at once, so there is nothing to confirm.</summary>
public partial class OptionsOverlay : CanvasLayer
{
    private static readonly string[] Directions = { "Move Up", "Move Left", "Move Down", "Move Right" };

    public event Action? Closed;
    public event Action? ButtonHovered;
    public event Action? SoundChanged;

    private readonly PlayerSettings _settings;
    private readonly KeyButton[] _keys = new KeyButton[ControlBindings.KeyCount];
    private readonly OptionButton[] _skills = new OptionButton[ControlBindings.SlotCount];
    private HSlider _volume = null!;
    private Label _volumeText = null!;
    private CheckButton _mute = null!;
    private CheckButton _fullscreen = null!;
    private CheckButton _vsync = null!;
    private Label _classicNote = null!;

    public OptionsOverlay(PlayerSettings settings) => _settings = settings;

    public override void _Ready()
    {
        Layer = 16;
        Visible = false;
        Build();
        _settings.Controls.Changed += Refresh;
    }

    public void ShowOptions(bool isCampaign)
    {
        _classicNote.Visible = !isCampaign;
        Refresh();
        Visible = true;
        _volume.GrabFocus();
    }

    public void Close()
    {
        if (!Visible) return;
        Visible = false;
        Closed?.Invoke();
    }

    private void Refresh()
    {
        _volume.SetValueNoSignal(_settings.Volume * 100.0);
        _volumeText.Text = $"{Mathf.RoundToInt(_settings.Volume * 100f)}%";
        _mute.SetPressedNoSignal(_settings.Muted);
        _fullscreen.SetPressedNoSignal(_settings.Fullscreen);
        _vsync.SetPressedNoSignal(_settings.VSync);
        foreach (var key in _keys) key.Refresh();
        for (int i = 0; i < _skills.Length; i++) _skills[i].Select((int)_settings.Controls.ActionOf(i));
    }

    private void Build()
    {
        void Hover() => ButtonHovered?.Invoke();
        var controls = _settings.Controls;
        var column = MenuStyle.CenteredPanel(this, 1060f, out _);
        column.AddChild(MenuStyle.Label("OPTIONS", 32, MenuStyle.Cyan, centered: true));

        var sound = Row(column);
        sound.AddChild(Wide("Volume", 90f));
        _volume = new HSlider { MinValue = 0, MaxValue = 100, Step = 5, CustomMinimumSize = new Vector2(240f, 40f), FocusMode = Control.FocusModeEnum.All, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        _volume.ValueChanged += v => { _settings.SetSound((float)(v / 100.0), _settings.Muted && v < 1.0); SoundChanged?.Invoke(); Refresh(); };
        sound.AddChild(_volume);
        sound.AddChild(_volumeText = Wide("100%", 64f));
        sound.AddChild(_mute = Check("Mute", Hover, on => { _settings.SetSound(_settings.Volume, on); SoundChanged?.Invoke(); }));
        sound.AddChild(_fullscreen = Check("Fullscreen", Hover, on => _settings.SetDisplay(on, _settings.VSync)));
        sound.AddChild(_vsync = Check("V-Sync", Hover, on => _settings.SetDisplay(_settings.Fullscreen, on)));

        column.AddChild(new HSeparator());
        column.AddChild(MenuStyle.Label("CONTROLS", 22, MenuStyle.Gold, centered: true));
        column.AddChild(_classicNote = MenuStyle.Label("These are for the Campaign. Classic Arena keeps its own keys: click to move, Q, W, E, R for skills.", 16, MenuStyle.Gold, centered: true));

        var presets = Row(column);
        presets.AddChild(MenuStyle.Button("Mouse: click to move and attack", 400f, controls.UseMousePreset, Hover));
        presets.AddChild(MenuStyle.Button("Keyboard: WASD to move, click to attack", 480f, controls.UseKeyboardPreset, Hover));

        var halves = Row(column);
        halves.AddThemeConstantOverride("separation", 44);
        var slots = new GridContainer { Columns = 3 };
        slots.AddThemeConstantOverride("h_separation", 12);
        slots.AddThemeConstantOverride("v_separation", 8);
        halves.AddChild(slots);
        for (int i = 0; i < ControlBindings.SlotCount; i++)
        {
            int slot = i;
            slots.AddChild(Wide($"Skill {i + 1}", 72f));
            slots.AddChild(_keys[i] = MenuStyle.Style(new KeyButton(controls, i), 170f, 42f, 18, Hover));
            var pick = MenuStyle.Style(new OptionButton(), 250f, 42f, 18, Hover);
            foreach (string name in Keys.ActionNames) pick.AddItem(name);
            pick.ItemSelected += n => controls.Assign(slot, (SlotAction)(int)n);
            slots.AddChild(_skills[i] = pick);
        }

        var right = new VBoxContainer();
        right.AddThemeConstantOverride("separation", 14);
        halves.AddChild(right);
        var moves = new GridContainer { Columns = 2 };
        moves.AddThemeConstantOverride("h_separation", 12);
        moves.AddThemeConstantOverride("v_separation", 8);
        right.AddChild(moves);
        for (int i = 0; i < ControlBindings.MoveKeyCount; i++)
        {
            int index = ControlBindings.SlotCount + i;
            moves.AddChild(Wide(Directions[i], 120f));
            moves.AddChild(_keys[index] = MenuStyle.Style(new KeyButton(controls, index), 170f, 42f, 18, Hover));
        }
        right.AddChild(MenuStyle.Label("Shift + click: attack without walking\n1, 2, 3 or click: choose an upgrade\nMouse wheel: zoom\nTab: Codex", 16, MenuStyle.Quiet));

        column.AddChild(MenuStyle.Label("Gamepad: Left Stick move \u2022 Right Stick aim \u2022 RT Lash \u2022 LT Rail Hurl \u2022 RB Blink \u2022 LB Implosion \u2022 Y Quasar \u2022 D-Pad upgrades", 15, MenuStyle.Quiet, centered: true));
        column.AddChild(MenuStyle.Button("Back", 300f, Close, Hover, primary: true));
    }

    private static HBoxContainer Row(Container parent)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 14);
        parent.AddChild(row);
        return row;
    }

    private static Label Wide(string text, float width)
    {
        var l = MenuStyle.Label(text, 18, MenuStyle.Text);
        l.CustomMinimumSize = new Vector2(width, 0f);
        l.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return l;
    }

    private static CheckButton Check(string text, Action hovered, Action<bool> toggled)
    {
        var b = MenuStyle.Style(new CheckButton { Text = text }, 0f, 42f, 18, hovered);
        b.Toggled += on => toggled(on);
        return b;
    }
}
