using System;
using Godot;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// What the player chose in Options, kept in <c>user://settings.cfg</c>. It is separate from the save files on purpose:
/// losing it costs nothing but the choices. Scripted runs (smoke test, captures) neither read nor write it.
/// </summary>
public sealed class PlayerSettings
{
    public const string DefaultPath = "user://settings.cfg";
    private readonly string? _path;
    private bool _loading;

    public ControlBindings Controls { get; } = new();
    public float Volume { get; private set; } = 1f;
    public bool Muted { get; private set; }
    public bool Fullscreen { get; private set; }
    public bool VSync { get; private set; } = true;

    /// <param name="path">Where to keep the settings, or null to use the defaults and keep nothing.</param>
    public PlayerSettings(string? path)
    {
        _path = path;
        if (path != null) Load();
        Controls.Changed += Save;
    }

    private void Load()
    {
        var file = new ConfigFile();
        if (file.Load(_path) != Error.Ok) return; // First start.
        _loading = true;
        var volume = file.GetValue("sound", "volume", 1.0);
        if (volume.VariantType is Variant.Type.Float or Variant.Type.Int) Volume = Mathf.Clamp(volume.AsSingle(), 0f, 1f);
        Muted = file.GetValue("sound", "muted", false).AsBool();
        Fullscreen = file.GetValue("display", "fullscreen", false).AsBool();
        VSync = file.GetValue("display", "vsync", true).AsBool();
        var keys = file.GetValue("controls", "bindings", Array.Empty<int>());
        if (keys.VariantType == Variant.Type.PackedInt32Array) Controls.TryLoad(keys.AsInt32Array(), Keys.IsAllowed);
        _loading = false;
    }

    public void Save()
    {
        if (_path == null || _loading) return;
        var file = new ConfigFile();
        file.SetValue("sound", "volume", Volume);
        file.SetValue("sound", "muted", Muted);
        file.SetValue("display", "fullscreen", Fullscreen);
        file.SetValue("display", "vsync", VSync);
        file.SetValue("controls", "bindings", Controls.ToNumbers());
        var error = file.Save(_path);
        if (error != Error.Ok) GD.PushWarning($"Could not write {_path}: {error}");
    }

    public void SetSound(float volume, bool muted)
    {
        Volume = Mathf.Clamp(volume, 0f, 1f);
        Muted = muted;
        Save();
    }

    public void SetDisplay(bool fullscreen, bool vsync)
    {
        Fullscreen = fullscreen;
        VSync = vsync;
        ApplyDisplay();
        Save();
    }

    public void ApplyDisplay()
    {
        if (_path == null) return; // Captures set their own window.
        var mode = DisplayServer.WindowGetMode();
        bool isFull = mode is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        // Leave a maximised window alone.
        if (Fullscreen != isFull) DisplayServer.WindowSetMode(Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetVsyncMode(VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
    }
}

/// <summary>The bridge between Godot's input and the plain numbers in <see cref="ControlBindings"/>.</summary>
public static class Keys
{
    /// <summary>The number of the key or mouse button that just went down, or 0.</summary>
    public static int Pressed(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, Echo: false } k => (int)(k.Keycode != Key.None ? k.Keycode : k.PhysicalKeycode),
        InputEventMouseButton { Pressed: true } m => -(int)m.ButtonIndex,
        _ => 0,
    };

    public static bool IsDown(int key) => key < 0 ? Input.IsMouseButtonPressed((MouseButton)(-key)) : Input.IsKeyPressed((Key)key);

    /// <summary>Keys the game needs for itself cannot be given away: menu, upgrades, standing still, function keys and zoom.</summary>
    public static bool IsAllowed(int key)
    {
        if (key < 0) return (MouseButton)(-key) is MouseButton.Left or MouseButton.Right or MouseButton.Middle or MouseButton.Xbutton1 or MouseButton.Xbutton2;
        return (Key)key is not (Key.None or Key.Unknown or Key.Escape or Key.Tab or Key.Shift or Key.Key1 or Key.Key2 or Key.Key3 or Key.Meta or Key.Capslock or Key.Numlock)
            && !((Key)key >= Key.F1 && (Key)key <= Key.F35);
    }

    /// <summary>Short enough for the skill bar.</summary>
    public static string Label(int key) => key switch
    {
        -(int)MouseButton.Left => "LMB",
        -(int)MouseButton.Right => "RMB",
        -(int)MouseButton.Middle => "MMB",
        -(int)MouseButton.Xbutton1 => "M4",
        -(int)MouseButton.Xbutton2 => "M5",
        (int)Key.Space => "SPC",
        < 0 => "M" + -key,
        _ => OS.GetKeycodeString((Key)key).ToUpperInvariant(),
    };

    public static string LongLabel(int key) => key switch
    {
        -(int)MouseButton.Left => "Left Click",
        -(int)MouseButton.Right => "Right Click",
        -(int)MouseButton.Middle => "Middle Click",
        -(int)MouseButton.Xbutton1 => "Mouse 4",
        -(int)MouseButton.Xbutton2 => "Mouse 5",
        < 0 => "Mouse " + -key,
        _ => OS.GetKeycodeString((Key)key),
    };

    /// <summary>The key that casts a skill, for hints. Left click counts as the lash when it attacks.</summary>
    public static string LabelOf(this ControlBindings c, SlotAction action)
    {
        int slot = c.SlotOf(action);
        if (slot < 0 && action == SlotAction.Lash) slot = c.SlotOf(SlotAction.MoveAttack);
        return slot < 0 ? "(no key)" : LongLabel(c.KeyOf(slot));
    }

    /// <summary>"WASD", or the four keys if they were changed.</summary>
    public static string MoveKeysLabel(this ControlBindings c)
    {
        string up = Label(c.KeyOf(7)), left = Label(c.KeyOf(8)), down = Label(c.KeyOf(9)), right = Label(c.KeyOf(10));
        return up.Length + left.Length + down.Length + right.Length == 4 ? up + left + down + right : $"{up} {left} {down} {right}";
    }

    public static readonly string[] ActionNames =
        { "Empty", "Move / Attack", "Move Only", "Gravitational Lash", "Kinetic Rail Hurl", "Phase-Shear Blink", "Implosion Pulse", "Quasar Lance" };

    public static readonly string[] ActionHints =
    {
        "Nothing happens.",
        "Walk to the cursor. On an enemy: walk into reach and lash it.",
        "Walk to the cursor and never attack.",
        "Snap a gravitational whip to yank enemies and crack armor plates.",
        "Dash forward and sling orbiting matter as armor-breaking slugs.",
        "Snap forward across chasms with a brief 0.2s Phase Parry.",
        "Collapse orbiting matter for burst mass and a 3x pull spike.",
        "Channel a steering beam that shreds armor plates and boosts pull.",
    };
}
