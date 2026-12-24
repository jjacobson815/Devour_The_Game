using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.World;

namespace Accretion.Core.Sim;

/// <summary>What the mouse asks of the player this tick.</summary>
public struct ClickOrder
{
    public Vector2 Move;
    /// <summary>Cast the lash this tick, along <see cref="Aim"/>.</summary>
    public bool Lash;
    public Vector2 Aim;
}

/// <summary>
/// Turns mouse clicks into walking and lashing. A click on the ground walks there, around walls. A click on an enemy walks
/// into reach and lashes it. Holding the button follows the cursor or keeps attacking. It only fills in <see cref="InputCmd"/>
/// fields, so it can do nothing the keys could not. No allocations per tick.
/// </summary>
public sealed class ClickCommander
{
    /// <summary>Slightly inside the lash's real reach of 165, so that a target drifting away is still hit.</summary>
    public const float AttackRange = 145f;
    private const float ArriveDistance = 9f;
    private const float SlowDistance = 26f;
    private const int CarefulTicks = 12;
    private const int StuckTicks = 60;
    private const float StuckDistance = 8f;

    private enum Order : byte { None, Walk, Attack, Strike }

    private readonly RouteFinder _routes = new();
    private GravityWorld? _world;
    private Order _order;
    private Vector2 _goal;
    private uint _targetId;
    private int _targetIndex;
    private bool _struck;
    private Vector2 _stuckAt;
    private int _stuckTicks;

    public bool IsWalking => _order == Order.Walk;
    public Vector2 Goal => _goal;
    /// <summary>The enemy being chased or attacked, or -1.</summary>
    public int TargetIndex => _order == Order.Attack ? _targetIndex : -1;

    /// <summary>
    /// Things a lash is meant for. Whatever the player can already swallow is eaten by moving over it, so clicking that walks
    /// there; otherwise the many small bits of food would keep stopping a walk.
    /// </summary>
    public static bool IsEnemy(GravityWorld world, int index, float pullThreshold)
    {
        if ((uint)index >= (uint)world.BodyCount) return false;
        ref readonly var b = ref world.Bodies[index];
        if (b.Alive == 0 || b.Class == BodyClass.Ballistic) return false;
        if (world.StadiumMap != null && !world.StadiumMap.BossAwakened && b.VisualType == BioVisual.MitoticLeviathan) return false;
        return b.Class is BodyClass.Hazard or BodyClass.Apex || b.ArmorPlates > 0 || b.Class == BodyClass.Tethered && b.MassResistance > pullThreshold;
    }

    /// <summary>The move/attack button went down on the ground, or on the enemy at <paramref name="enemy"/> if that is not -1.</summary>
    public void Press(GravityWorld world, Vector2 point, int enemy)
    {
        EnterWorld(world);
        _struck = false;
        _stuckTicks = 0;
        if (enemy >= 0) SetTarget(world, enemy);
        else { _order = Order.Walk; _goal = point; }
    }

    /// <summary>The button went down while the player wants to stand still: lash towards the cursor.</summary>
    public void PressStandStill(GravityWorld world)
    {
        EnterWorld(world);
        _order = Order.Strike;
        _struck = false;
    }

    public void Cancel() => _order = Order.None;

    /// <summary>Forgets the walk or chase of an earlier click. A button that is still down keeps its order.</summary>
    public void StopWalking(bool held)
    {
        if (!held && _order != Order.Strike) _order = Order.None;
    }

    /// <summary>Orders for another world are dropped, but one already given for this world stays.</summary>
    private void EnterWorld(GravityWorld world)
    {
        if (ReferenceEquals(world, _world)) return;
        _world = world;
        _order = Order.None;
        _routes.Reset();
    }

    /// <param name="held">The button is still down.</param>
    /// <param name="cursor">Where the cursor is on the map.</param>
    /// <param name="hovered">The enemy under the cursor, or -1.</param>
    /// <param name="steering">Keys or a stick are moving the player, so the mouse must not.</param>
    public ClickOrder Step(Arena arena, int index, Singularity s, bool held, Vector2 cursor, int hovered, bool steering)
    {
        var world = arena.World;
        EnterWorld(world);
        _routes.Tick();
        var result = new ClickOrder();
        if (_order == Order.None) return result;

        ref readonly var me = ref world.Attractors[index];

        if (_order == Order.Strike)
        {
            Strike(ref result, s, cursor - me.Position, held);
            return result;
        }
        if (_order == Order.Attack)
        {
            if (!TargetLives(world))
            {
                // The kill ends a single click. A held button goes on with whatever is under the cursor.
                if (!held) { _order = Order.None; return result; }
                if (hovered < 0) { Strike(ref result, s, cursor - me.Position, true); return result; }
                SetTarget(world, hovered);
            }
            Vector2 to = world.Bodies[_targetIndex].Position - me.Position;
            if (steering || to.LengthSquared() <= AttackRange * AttackRange && !world.IsBlockedBySolidBasalt(me.Position, me.Position + to))
            {
                Strike(ref result, s, to, held);
                return result;
            }
            _goal = me.Position + to;
        }
        else
        {
            if (steering) { if (!held) _order = Order.None; return result; }
            if (held) _goal = cursor;
        }

        float dist = Vector2.Distance(_goal, me.Position);
        if (dist <= ArriveDistance) { if (!held) _order = Order.None; return result; }
        bool stuck = IsStuck(me.Position);
        if (stuck && !held) { _order = Order.None; return result; }
        result.Move = _routes.WalkTowards(world, in me, _goal, careful: _stuckTicks > CarefulTicks) * Math.Clamp(dist / SlowDistance, 0f, 1f);
        return result;
    }

    private void Strike(ref ClickOrder result, Singularity s, Vector2 aim, bool held)
    {
        if (_struck && !held) { _order = Order.None; return; }
        if (!ReadyToPress(s, InputCmd.BtnLash, s.LashCooldownTicks) || aim.LengthSquared() < 1e-4f) return;
        result.Lash = true;
        result.Aim = aim;
        _struck = true;
        if (!held) _order = Order.None;
    }

    /// <summary>
    /// The simulation casts when a button goes down, not while it stays down. Pressing only when the skill is ready and the
    /// button was up last tick makes a held key cast again as soon as it can.
    /// </summary>
    public static bool ReadyToPress(Singularity s, ushort button, int cooldownTicks) => cooldownTicks == 0 && (s.PrevButtons & button) == 0;

    private void SetTarget(GravityWorld world, int index)
    {
        _order = Order.Attack;
        _targetIndex = index;
        _targetId = world.Bodies[index].EntityId;
    }

    // Growing strong enough to swallow the target does not end the attack, so this does not ask IsEnemy.
    private bool TargetLives(GravityWorld world) =>
        _targetIndex < world.BodyCount && world.Bodies[_targetIndex].Alive != 0 && world.Bodies[_targetIndex].EntityId == _targetId;

    /// <summary>A goal behind something impassable is given up instead of pushing at it for ever.</summary>
    private bool IsStuck(Vector2 position)
    {
        if (_stuckTicks == 0 || Vector2.DistanceSquared(position, _stuckAt) > StuckDistance * StuckDistance)
        {
            _stuckAt = position;
            _stuckTicks = 1;
            return false;
        }
        return ++_stuckTicks > StuckTicks;
    }
}
