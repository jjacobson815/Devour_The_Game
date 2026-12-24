using System;

namespace Accretion.Core.Sim;

/// <summary>What a slot on the skill bar does. The numbers are written to the settings file, so never reorder them.</summary>
public enum SlotAction : byte { None = 0, MoveAttack = 1, Move = 2, Lash = 3, RailHurl = 4, Blink = 5, Implosion = 6, Quasar = 7 }

/// <summary>
/// Which key or mouse button belongs to each slot of the campaign skill bar, and which skill sits in it. The same skill may
/// sit in several slots, but every key does one thing. Keys are plain numbers: positive for keyboard keys, negative for
/// mouse buttons (left is -1, right -2, middle -3).
/// </summary>
public sealed class ControlBindings
{
    public const int SlotCount = 7;
    /// <summary>Up, left, down, right.</summary>
    public const int MoveKeyCount = 4;
    public const int KeyCount = SlotCount + MoveKeyCount;
    public const int ActionCount = 8;

    // 'W', 'A', 'S', 'D', 'Q', 'E', 'R' and space have the same number in Godot as in ASCII.
    private static readonly int[] DefaultKeys = { -1, -2, -3, ' ', 'Q', 'E', 'R', 'W', 'A', 'S', 'D' };
    private static readonly SlotAction[] MouseActions =
        { SlotAction.MoveAttack, SlotAction.RailHurl, SlotAction.None, SlotAction.Blink, SlotAction.Implosion, SlotAction.Lash, SlotAction.Quasar };
    private static readonly SlotAction[] KeyboardActions =
        { SlotAction.Lash, SlotAction.RailHurl, SlotAction.None, SlotAction.Blink, SlotAction.Implosion, SlotAction.None, SlotAction.Quasar };

    private readonly int[] _keys = (int[])DefaultKeys.Clone();
    private readonly SlotAction[] _actions = (SlotAction[])MouseActions.Clone();

    public event Action? Changed;

    /// <summary>The key of a slot (0 to 6) or of a movement direction (7 to 10).</summary>
    public int KeyOf(int index) => _keys[index];
    public SlotAction ActionOf(int slot) => _actions[slot];

    public void Assign(int slot, SlotAction action)
    {
        _actions[slot] = action;
        Changed?.Invoke();
    }

    /// <summary>Gives a key to a slot or direction. If something else had it, the two trade keys, so nothing loses its key.</summary>
    public void SetKey(int index, int key)
    {
        if (key == 0) return;
        int other = Array.IndexOf(_keys, key);
        if (other >= 0) _keys[other] = _keys[index];
        _keys[index] = key;
        Changed?.Invoke();
    }

    /// <summary>Left click walks and attacks. The movement keys work too.</summary>
    public void UseMousePreset() => Use(MouseActions);

    /// <summary>The game's first layout: left click always lashes, and only the keys move.</summary>
    public void UseKeyboardPreset() => Use(KeyboardActions);

    private void Use(SlotAction[] actions)
    {
        DefaultKeys.CopyTo(_keys, 0);
        actions.CopyTo(_actions, 0);
        Changed?.Invoke();
    }

    /// <summary>The first slot holding a skill, or -1. For hints that name a key.</summary>
    public int SlotOf(SlotAction action) => Array.IndexOf(_actions, action);

    /// <summary>All keys, then all actions.</summary>
    public int[] ToNumbers()
    {
        var numbers = new int[KeyCount + SlotCount];
        _keys.CopyTo(numbers, 0);
        for (int i = 0; i < SlotCount; i++) numbers[KeyCount + i] = (int)_actions[i];
        return numbers;
    }

    /// <summary>Reads <see cref="ToNumbers"/> back. A damaged or hand-edited list changes nothing and returns false.</summary>
    public bool TryLoad(int[]? numbers, Func<int, bool>? isAllowedKey = null)
    {
        if (numbers == null || numbers.Length != KeyCount + SlotCount) return false;
        for (int i = 0; i < KeyCount; i++)
            if (numbers[i] == 0 || Array.IndexOf(numbers, numbers[i], 0, KeyCount) != i || isAllowedKey != null && !isAllowedKey(numbers[i])) return false;
        for (int i = KeyCount; i < numbers.Length; i++)
            if (numbers[i] < 0 || numbers[i] >= ActionCount) return false;
        Array.Copy(numbers, _keys, KeyCount);
        for (int i = 0; i < SlotCount; i++) _actions[i] = (SlotAction)numbers[KeyCount + i];
        Changed?.Invoke();
        return true;
    }
}
