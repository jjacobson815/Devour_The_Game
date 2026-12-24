using System;
using System.Collections.Generic;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.World;

namespace Accretion.Core.Sim;

/// <summary>
/// A simple test player for campaign runs. It follows the objective on screen, reacts about as slowly as a person and only
/// uses <see cref="InputCmd"/>, so it can do nothing a player could not. Used by pacing tests and the <c>--autoplay</c> run;
/// normal play never creates one.
/// </summary>
public sealed class CampaignPilot
{
    private const int Dim = ElevationGrid.Dim;
    /// <summary>Ticks between decisions about targets and skills: 0.2 seconds.</summary>
    private const int ReactionTicks = 12;
    /// <summary>Ticks between corrections of the stick. People steer continuously.</summary>
    private const int SteerTicks = 4;
    private const int DraftDelayTicks = 100;
    private const float LashRange = 150f;

    private DetRng _rng;
    private readonly int[] _steps = new int[Dim * Dim];
    private readonly bool[] _open = new bool[Dim * Dim];
    private readonly Queue<int> _queue = new();
    private Arena? _arena;
    private int _openKey = -1;
    private Vector2 _fieldGoal = new(float.MaxValue);
    private int _fieldAge;
    private Vector2 _goal, _move, _aim = Vector2.UnitX;
    private float _keepAway;
    private ushort _buttons;
    private int _goalAge = int.MaxValue, _draftWait;
    private Vector2 _anchorPos;
    private int _stillTicks, _wiggleTicks;
    private Vector2 _gaveUpOn = new(float.MaxValue);
    private int _gaveUpTicks;

    public CampaignPilot(ulong seed) => _rng = new DetRng(seed ^ 0x9E3779B97F4A7C15UL);

    /// <summary>Charges the Behemoth without feeding or dodging, to check that a careless player can lose.</summary>
    public bool Reckless { get; init; }

    /// <summary>What the pilot is heading for, for reports.</summary>
    public Vector2 Goal => _goal;

    public InputCmd Think(Arena arena, int index, Singularity s, uint tick)
    {
        if (!ReferenceEquals(arena, _arena))
        {
            _arena = arena;
            _openKey = -1;
            _goalAge = int.MaxValue;
            _fieldGoal = new Vector2(float.MaxValue);
        }
        var cmd = new InputCmd { Tick = tick, PlayerId = (byte)s.Id };
        var world = arena.World;
        ref readonly var me = ref world.Attractors[index];

        if (_goalAge < int.MaxValue) _goalAge++;
        _fieldAge++;
        _buttons = 0;
        if (tick % ReactionTicks == 0 && _goalAge >= 45) PickGoal(arena, in me);
        if (tick % SteerTicks == 0 && _wiggleTicks == 0) Steer(arena, in me);
        if (tick % ReactionTicks == 0 && _wiggleTicks == 0) Attack(arena, in me, s);

        _draftWait = s.DraftOpen ? _draftWait + 1 : 0;
        if (_draftWait >= DraftDelayTicks)
        {
            _buttons |= _rng.RangeInt(0, 3) switch { 0 => InputCmd.BtnDraft1, 1 => InputCmd.BtnDraft2, _ => InputCmd.BtnDraft3 };
            _draftWait = 0;
        }

        // Anyone who sees they are not moving tries another direction.
        if (Vector2.DistanceSquared(me.Position, _anchorPos) > 80f * 80f) { _anchorPos = me.Position; _stillTicks = 0; }
        else if (_move != Vector2.Zero && ++_stillTicks > 240)
        {
            _stillTicks = 0;
            _wiggleTicks = 45;
            _gaveUpOn = _goal;
            _gaveUpTicks = 1200;
            _goalAge = int.MaxValue;
            float a = _rng.Range(0f, MathF.Tau);
            _move = new Vector2(MathF.Cos(a), MathF.Sin(a));
        }
        if (_wiggleTicks > 0) _wiggleTicks--;
        if (_gaveUpTicks > 0) _gaveUpTicks--;

        cmd.Move = _move;
        cmd.Aim = _aim;
        cmd.Buttons = _buttons;
        return cmd;
    }

    private void Steer(Arena arena, in Attractor me)
    {
        Vector2 pos = me.Position;
        Vector2 to = _goal - pos;
        float dist = to.Length();
        Vector2 move;
        if (_keepAway > 0f && dist < _keepAway + 60f)
        {
            // Circle the boss at a chosen distance instead of standing in it.
            Vector2 dir = dist > 1f ? to / dist : Vector2.UnitX;
            move = new Vector2(-dir.Y, dir.X) * 0.8f + dir * Math.Clamp((dist - _keepAway) / 40f, -1.2f, 1.2f);
        }
        else move = StepTowards(arena, in me);

        if (!Reckless || arena.Abyss == null) move += AvoidHazards(arena, in me);
        _move = move.LengthSquared() > 0.01f ? Vector2.Normalize(move) : Vector2.Zero;
    }

    // ------------------------------------------------------------ goals

    private void PickGoal(Arena arena, in Attractor me)
    {
        _goalAge = 0;
        _keepAway = 0f;
        var world = arena.World;
        if (arena.Abyss is { } abyss)
        {
            if (Reckless) _goal = world.Bodies[AbyssalCampaign.BossBodyIndex].Position;
            else if (arena.AbyssStage == Area2Stage.Feed) _goal = BestFood(arena, in me);
            else
            {
                ref readonly var boss = ref world.Bodies[AbyssalCampaign.BossBodyIndex];
                _goal = boss.Position;
                bool swallow = abyss.DroneAgeTicks >= 0 && abyss.BossIntegrity <= 0f;
                _keepAway = swallow ? 0f : me.HorizonRadius + 3f * GravityWorld.HazardRadius(boss.Mass) + 45f;
            }
            return;
        }

        var stadium = arena.StadiumMap!;
        if (arena.Stage == Area1Stage.RiftOpen)
        {
            _goal = stadium.RiftCenter;
            return;
        }
        // Grow a little before taking on anything armoured, as a player would.
        if (Scale.ScaleRebaser.ProgressInTier(1, me.Log10Mass) < 0.12f)
        {
            _goal = BestFood(arena, in me);
            return;
        }
        int best = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0) continue;
            bool wanted = arena.Stage == Area1Stage.BreachAnchors ? Array.IndexOf(stadium.AnchorEntityIds, b.EntityId) >= 0 : b.Class == BodyClass.Apex;
            float d = Vector2.DistanceSquared(b.Position, me.Position);
            if (!wanted || d >= bestDist) continue;
            bestDist = d;
            best = i;
        }
        _goal = best >= 0 ? world.Bodies[best].Position : BestFood(arena, in me);
        _keepAway = best >= 0 && world.Bodies[best].MassResistance > me.PullThreshold ? me.HorizonRadius + 1.5f * GravityWorld.HazardRadius(world.Bodies[best].Mass) + 25f : 0f;
    }

    /// <summary>The body with the most food around it for the distance, among a sample of what is edible.</summary>
    private Vector2 BestFood(Arena arena, in Attractor me)
    {
        var world = arena.World;
        Vector2 best = _goal;
        float bestScore = -1f;
        for (int n = 0; n < 48; n++)
        {
            int i = _rng.RangeInt(0, Math.Max(1, world.BodyCount));
            ref readonly var c = ref world.Bodies[i];
            if (c.Alive == 0 || c.MassResistance > me.PullThreshold) continue;
            float dist = Vector2.Distance(c.Position, me.Position);
            if (dist > 700f || _gaveUpTicks > 0 && Vector2.DistanceSquared(c.Position, _gaveUpOn) < 200f * 200f) continue;
            if (arena.Abyss != null && arena.Abyss.RouteStepsFrom(c.Position, world.Topology!.Elevation) < 0) continue;
            float food = 0f;
            for (int j = i % 3; j < world.BodyCount; j += 3)
            {
                ref readonly var b = ref world.Bodies[j];
                if (b.Alive == 0 || b.MassResistance > me.PullThreshold) continue;
                if (Vector2.DistanceSquared(b.Position, c.Position) < 110f * 110f) food += MathF.Min(b.Mass, 18f);
            }
            float score = food / (dist + 130f);
            if (score <= bestScore) continue;
            bestScore = score;
            best = c.Position;
        }
        return best;
    }

    // ------------------------------------------------------------ moving

    private Vector2 StepTowards(Arena arena, in Attractor me)
    {
        var world = arena.World;
        Vector2 straight = _goal - me.Position;
        if (world.Topology == null || straight.LengthSquared() < 30f * 30f) return Normal(straight);
        var grid = world.Topology.Elevation;
        RefreshOpen(world, me.HorizonRadius);
        if (_fieldAge > 90 || Vector2.DistanceSquared(_fieldGoal, _goal) > 40f * 40f) BuildField(world, me.HorizonRadius);

        Vector2 at = me.Position;
        for (int k = 0; k < 3; k++)
        {
            int x = grid.CellCoord(at.X), y = grid.CellCoord(at.Y);
            int here = _steps[y * Dim + x];
            int bestStep = here < 0 ? int.MaxValue : here;
            Vector2 next = at;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if ((dx == 0) == (dy == 0)) continue;
                    int nx = x + dx, ny = y + dy;
                    if ((uint)nx >= Dim || (uint)ny >= Dim) continue;
                    int v = _steps[ny * Dim + nx];
                    if (v < 0 || v >= bestStep) continue;
                    bestStep = v;
                    next = ElevationGrid.CellCenter(nx, ny);
                }
            if (next == at) break;
            at = next;
        }
        Vector2 dir = Normal(at == me.Position ? straight : at - me.Position);
        // Brake sideways drift, or a fast build overshoots every narrow gap and swings past it for ever.
        Vector2 drift = me.Velocity - dir * Vector2.Dot(me.Velocity, dir);
        return Normal(dir - drift / 220f);
    }

    private static Vector2 Normal(Vector2 v) => v.LengthSquared() > 1e-4f ? Vector2.Normalize(v) : Vector2.Zero;

    /// <summary>Marks where a body of this radius fits. Rebuilt only when it has grown or a wall has broken.</summary>
    private void RefreshOpen(GravityWorld world, float radius)
    {
        int broken = 0;
        for (int w = 0; w < world.WallCount; w++) broken += world.Walls[w].Broken;
        int key = (int)(radius / 4f) * 1000 + broken;
        if (key == _openKey) return;
        _openKey = key;
        _fieldGoal = new Vector2(float.MaxValue);
        var grid = world.Topology!.Elevation;
        for (int y = 0; y < Dim; y++)
            for (int x = 0; x < Dim; x++)
            {
                var flags = grid.FlagsField[y * Dim + x];
                bool ok = (flags & CellWalkFlags.Walkable) != 0 && ((flags & CellWalkFlags.ChasmVoid) == 0 || (flags & CellWalkFlags.Bridge) != 0);
                Vector2 c = ElevationGrid.CellCenter(x, y);
                for (int w = 0; ok && w < world.WallCount; w++)
                {
                    ref readonly var wall = ref world.Walls[w];
                    if (wall.Broken != 0 || wall.Kind == WallKind.DestructibleCrust || wall.Kind == WallKind.SemiPermeableGate && radius < 12f) continue;
                    Vector2 ab = wall.End - wall.Start;
                    float lenSq = ab.LengthSquared();
                    if (lenSq < 1e-4f) continue;
                    float t = Math.Clamp(Vector2.Dot(c - wall.Start, ab) / lenSq, 0f, 1f);
                    ok = Vector2.Distance(c, wall.Start + ab * t) > MathF.Max(4f, wall.Thickness * 0.5f) + radius + 6f;
                }
                _open[y * Dim + x] = ok;
            }
    }

    private void BuildField(GravityWorld world, float radius)
    {
        _fieldGoal = _goal;
        _fieldAge = 0;
        var grid = world.Topology!.Elevation;
        Array.Fill(_steps, -1);
        _queue.Clear();
        int gx = grid.CellCoord(_goal.X), gy = grid.CellCoord(_goal.Y);
        // The target itself may sit where the player cannot stand, so start from the free cells around it.
        for (int ring = 0; ring <= 6 && _queue.Count == 0; ring++)
            for (int dy = -ring; dy <= ring; dy++)
                for (int dx = -ring; dx <= ring; dx++)
                {
                    int x = gx + dx, y = gy + dy;
                    if ((uint)x >= Dim || (uint)y >= Dim || !_open[y * Dim + x]) continue;
                    _steps[y * Dim + x] = 0;
                    _queue.Enqueue(y * Dim + x);
                }
        while (_queue.Count > 0)
        {
            int cur = _queue.Dequeue();
            int cx = cur % Dim, cy = cur / Dim;
            for (int k = 0; k < 4; k++)
            {
                int nx = cx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = cy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if ((uint)nx >= Dim || (uint)ny >= Dim) continue;
                int next = ny * Dim + nx;
                if (_steps[next] >= 0 || !_open[next]) continue;
                Vector2 from = ElevationGrid.CellCenter(nx, ny), into = ElevationGrid.CellCenter(cx, cy);
                if (!grid.CanTraverseStep(from, into, radius, out _, out _) && !(world.Campaign != null && grid.IsDropToLowerGround(from, into))) continue;
                _steps[next] = _steps[cur] + 1;
                _queue.Enqueue(next);
            }
        }
    }

    // ------------------------------------------------------------ fighting

    private static Vector2 AvoidHazards(Arena arena, in Attractor me)
    {
        var world = arena.World;
        Vector2 push = Vector2.Zero;
        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0 || b.Class is not (BodyClass.Hazard or BodyClass.Apex) || b.MassResistance <= me.PullThreshold) continue;
            Vector2 away = me.Position - b.Position;
            float gap = away.Length() - me.HorizonRadius - (b.Class == BodyClass.Apex ? 1.5f : 1f) * GravityWorld.HazardRadius(b.Mass);
            if (gap > 45f) continue;
            push += Normal(away) * (1.8f * (1f - MathF.Max(0f, gap) / 45f));
        }
        return push;
    }

    private void Attack(Arena arena, in Attractor me, Singularity s)
    {
        var world = arena.World;
        int target = -1;
        float best = 230f;
        for (int i = 0; i < world.BodyCount; i++)
        {
            ref readonly var b = ref world.Bodies[i];
            if (b.Alive == 0 || b.Class is not (BodyClass.Hazard or BodyClass.Apex or BodyClass.Tethered)) continue;
            float d = Vector2.Distance(b.Position, me.Position);
            if (b.Class == BodyClass.Apex) d *= 0.4f;
            if (d >= best) continue;
            best = d;
            target = i;
        }

        float wobble = _rng.Range(-0.10f, 0.10f);
        Vector2 aim = target >= 0 ? Normal(world.Bodies[target].Position - me.Position) : Normal(_goal - me.Position);
        if (aim == Vector2.Zero) aim = Vector2.UnitX;
        _aim = new Vector2(aim.X - aim.Y * wobble, aim.Y + aim.X * wobble);

        if (target < 0) return;
        float dist = Vector2.Distance(world.Bodies[target].Position, me.Position);
        bool boss = world.Bodies[target].Class == BodyClass.Apex;
        if (s.LashCooldownTicks == 0 && dist < LashRange) _buttons |= InputCmd.BtnLash;
        else if (boss && s.Cooldowns[(int)SkillId.QuasarJetBeam] == 0 && dist < 260f) _buttons |= InputCmd.BtnUltimate;
        else if (s.Cooldowns[2] == 0 && dist < 260f && me.OrbitCount > 0) _buttons |= InputCmd.BtnOffensive;
        else if (s.Cooldowns[1] == 0 && dist < 120f) _buttons |= InputCmd.BtnPrimary;
    }
}
