using System;
using Godot;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;
using NumVec2 = System.Numerics.Vector2;

namespace Accretion.Game;

/// <summary>
/// The parts of the campaign HUD a mouse can touch: the skill slots and the upgrade cards. Also marks the enemy under the
/// cursor and the spot a click sent the player to. Labels are made when a binding changes, never while drawing.
/// </summary>
public partial class Area1ArpgHud
{
    // Pictures beyond the five skills, which are 0 to 4 in GetSlotCooldown's order.
    private const int IconMoveAttack = -1, IconMove = 5, IconEmpty = 6;
    private const float SimToWorld = IsometricStadiumRenderer.SimToWorldScale;

    private ControlBindings? _bindings;
    private readonly string[] _slotKeys = new string[ControlBindings.SlotCount];
    private readonly string[] _slotTips = new string[ControlBindings.SlotCount];

    /// <summary>The enemy under the cursor, or -1.</summary>
    public int HoveredEnemy { get; set; } = -1;
    /// <summary>The enemy a click was given for, or -1.</summary>
    public int ClickedEnemy { get; set; } = -1;
    /// <summary>Off while the choices for a slot are open and would cover the tip.</summary>
    public bool ShowSlotTips { get; set; } = true;
    public bool ShowWalkGoal { get; set; }
    public NumVec2 WalkGoal { get; set; }

    private int SlotsShown => _useControllerGlyphs ? KeycapPad.Length : ControlBindings.SlotCount;

    public void BindControls(ControlBindings bindings)
    {
        _bindings = bindings;
        bindings.Changed += RefreshSlotLabels;
        RefreshSlotLabels();
    }

    private void RefreshSlotLabels()
    {
        for (int i = 0; i < _slotKeys.Length; i++)
        {
            _slotKeys[i] = Keys.Label(_bindings!.KeyOf(i));
            _slotTips[i] = Keys.ActionNames[(int)_bindings.ActionOf(i)] + "  \u2022  click to change";
        }
        RefreshFeedbackKeys(_bindings!);
    }

    private int SkillShown(int slot) => _useControllerGlyphs || _bindings == null ? slot : _bindings.ActionOf(slot) switch
    {
        SlotAction.MoveAttack => IconMoveAttack,
        SlotAction.Move => IconMove,
        SlotAction.Lash => 0,
        SlotAction.RailHurl => 1,
        SlotAction.Blink => 2,
        SlotAction.Implosion => 3,
        SlotAction.Quasar => 4,
        _ => IconEmpty,
    };

    private Vector2 ViewSize => _surface?.Size ?? Vector2.Zero;
    private static float HudScale(Vector2 view) => Mathf.Clamp(Mathf.Min(view.X / 1920f, view.Y / 1080f), 0.68f, 1.15f);

    // Same numbers as DrawBottomLeft: margin 18, globe 108, gap 12, key badge 15 + 3, slot 48, gap 6.
    private static Rect2 SlotRect(Vector2 view, int slot)
    {
        float sc = HudScale(view);
        return new Rect2((18f + 108f + 12f + slot * 54f) * sc, view.Y - (18f + 15f + 3f + 48f) * sc, 48f * sc, 48f * sc);
    }

    public Rect2 SlotRect(int slot) => SlotRect(ViewSize, slot);

    /// <summary>The skill slot at a point on screen, its key badge included, or -1.</summary>
    public int SlotAt(Vector2 point)
    {
        if (!Visible || _useControllerGlyphs) return -1;
        Vector2 view = ViewSize;
        for (int i = 0; i < SlotsShown; i++)
        {
            Rect2 r = SlotRect(view, i);
            r.Size += new Vector2(0f, 18f * HudScale(view));
            if (r.HasPoint(point)) return i;
        }
        return -1;
    }

    /// <summary>The upgrade card at a point on screen, or -1.</summary>
    public int DraftCardAt(Vector2 point)
    {
        if (!Visible || _host == null || !_host.Singularities[_playerId].DraftOpen) return -1;
        Vector2 view = ViewSize;
        for (int i = 0; i < 3; i++)
            if (DraftCardRect(view, HudScale(view), i).HasPoint(point)) return i;
        return -1;
    }

    /// <summary>
    /// The enemy drawn under a point on screen, or -1. Creatures stand on raised ground, so this compares where they are
    /// drawn, not where the cursor touches the floor. <paramref name="floor"/> only skips the ones that are far away.
    /// </summary>
    public int EnemyAt(Arena arena, Vector2 point, NumVec2 floor)
    {
        if (_cam == null || !IsInstanceValid(_cam)) return -1;
        var world = arena.World;
        float pull = _host == null ? 0f : world.Attractors[_host.SlotOf(_playerId).Item2].PullThreshold;
        int best = -1;
        float bestScore = 1f;
        for (int i = 0; i < world.BodyCount; i++)
        {
            if (NumVec2.DistanceSquared(world.Bodies[i].Position, floor) > 220f * 220f || !ClickCommander.IsEnemy(world, i, pull)) continue;
            if (!OnScreen(arena, world, i, out Vector2 at, out float radius)) continue;
            float score = at.DistanceTo(point) / radius;
            if (score >= bestScore) continue;
            bestScore = score;
            best = i;
        }
        return best;
    }

    private bool OnScreen(Arena arena, GravityWorld world, int body, out Vector2 at, out float radius)
    {
        ref readonly var b = ref world.Bodies[body];
        float scale = arena.Orbital == null ? SimToWorld : 1f;
        float size = arena.Orbital == null ? DrawnRadius(in b, arena.Abyss != null) : GravityWorld.HazardRadius(b.Mass);
        var center = new Vector3(b.Position.X * scale, world.SampleElevation(b.Position) * scale + MathF.Max(size * 0.5f, 0.5f), b.Position.Y * scale);
        at = default;
        radius = 0f;
        if (_cam!.IsPositionBehind(center)) return false;
        at = _cam.UnprojectPosition(center);
        radius = MathF.Max(at.DistanceTo(_cam.UnprojectPosition(center + _cam.GlobalBasis.X * size)) * 1.15f, 26f * HudScale(ViewSize));
        return true;
    }

    /// <summary>Roughly half the size of a creature as drawn, in meters. The models are much larger than what the simulation collides with.</summary>
    private static float DrawnRadius(in AttractableBody b, bool area2)
    {
        // Models are longer than wide, so the circle is a little smaller than half their length.
        const float ofLength = 0.4f;
        if (area2) return MathF.Max(ofLength * AbyssalStageRenderer.DrawnLength(in b) * SimToWorld, 0.5f);
        // As built in Area1CreaturePool.
        return b.VisualType switch
        {
            BioVisual.MitoticLeviathan => 3.4f,
            BioVisual.MitoticDaughter => 1.7f,
            BioVisual.BioticGenerator => 1.6f,
            _ => MathF.Max(ofLength * Area1CreaturePool.DrawnLength(b.VisualType), 0.75f),
        };
    }

    private void DrawMouseTargets(Control c, Arena arena, GravityWorld world, float sc)
    {
        if (_useControllerGlyphs || _cam == null || !IsInstanceValid(_cam)) return;
        int marked = ClickedEnemy >= 0 ? ClickedEnemy : HoveredEnemy;
        if ((uint)marked < (uint)world.BodyCount && world.Bodies[marked].Alive != 0 && OnScreen(arena, world, marked, out Vector2 at, out float radius))
        {
            var tint = new Color(1f, 0.36f, 0.28f, ClickedEnemy >= 0 ? 0.95f : 0.65f);
            for (int k = 0; k < 4; k++)
                c.DrawArc(at, radius, k * Mathf.Pi * 0.5f + 0.35f, k * Mathf.Pi * 0.5f + 1.22f, 10, tint, 2.4f * sc, true);
        }
        if (!ShowWalkGoal) return;
        float scale = arena.Orbital == null ? SimToWorld : 1f;
        var goal = new Vector3(WalkGoal.X * scale, world.SampleElevation(WalkGoal) * scale + 0.05f, WalkGoal.Y * scale);
        if (_cam.IsPositionBehind(goal)) return;
        Vector2 spot = _cam.UnprojectPosition(goal);
        float pulse = 0.5f + 0.5f * MathF.Sin(_elapsed * 9f);
        // Flattened like the floor it lies on.
        c.DrawSetTransform(spot, 0f, new Vector2(1f, 0.6f));
        c.DrawArc(Vector2.Zero, (11f + 5f * pulse) * sc, 0f, Mathf.Tau, 24, new Color(0.45f, 0.95f, 1f, 0.9f), 2.4f * sc, true);
        c.DrawCircle(Vector2.Zero, 3.5f * sc, new Color(0.9f, 1f, 1f, 0.9f));
        c.DrawSetTransform(Vector2.Zero);
    }

    private static void DrawWalkIcon(Control c, Vector2 ctr, float r, float sc, bool attacks)
    {
        // A cursor arrow; the attacking one is red and carries the lash.
        Color tint = attacks ? new Color(1f, 0.46f, 0.34f, 0.96f) : new Color(0.45f, 0.95f, 1f, 0.96f);
        Vector2 tip = ctr + new Vector2(-r * 0.55f, -r * 0.85f);
        Vector2 low = ctr + new Vector2(-r * 0.55f, r * 0.55f), side = ctr + new Vector2(r * 0.5f, r * 0.15f), notch = ctr + new Vector2(-r * 0.12f, r * 0.2f);
        float w = 2.4f * sc;
        c.DrawLine(tip, low, tint, w, true);
        c.DrawLine(low, notch, tint, w, true);
        c.DrawLine(notch, side, tint, w, true);
        c.DrawLine(side, tip, tint, w, true);
        c.DrawLine(notch, ctr + new Vector2(r * 0.3f, r * 0.95f), tint, w, true);
        if (attacks) c.DrawLine(ctr + new Vector2(r * 0.1f, -r * 0.35f), ctr + new Vector2(r * 0.95f, -r * 0.95f), new Color(0.22f, 0.86f, 1f, 0.92f), 3f * sc, true);
    }

    private void DrawSlotTip(Control c, Font font, Vector2 view, float sc)
    {
        int slot = ShowSlotTips ? SlotAt(c.GetLocalMousePosition()) : -1;
        if (slot < 0) return;
        int size = Math.Max(13, Mathf.RoundToInt(16f * sc));
        // Above the status tray.
        Vector2 at = SlotRect(view, 0).Position - new Vector2(0f, 54f * sc);
        c.DrawStringOutline(font, at, _slotTips[slot], HorizontalAlignment.Left, -1, size, 4, ColTextOutline);
        c.DrawString(font, at, _slotTips[slot], HorizontalAlignment.Left, -1, size, ColTextGold);
    }
}
