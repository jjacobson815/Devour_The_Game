using System;
using System.Collections.Generic;
using System.Numerics;
using Accretion.Core.Physics;

namespace Accretion.Core.Sim;

/// <summary>
/// Finds the way around walls and chasms to a point on the map, for click-to-move and for <see cref="CampaignPilot"/>.
/// Allocates only when created and while its queue first grows.
/// </summary>
public sealed class RouteFinder
{
    private const int Dim = ElevationGrid.Dim;

    /// <summary>How far ahead along a route a walk may look for a short cut.</summary>
    private const int SightCells = 12;

    private readonly int[] _steps = new int[Dim * Dim];
    private readonly bool[] _open = new bool[Dim * Dim];
    private readonly Queue<int> _queue = new(1024);
    private int _openKey = -1;
    private Vector2 _fieldGoal = new(float.MaxValue);
    private int _fieldAge;

    /// <summary>Forgets the map. Call when the player changes area.</summary>
    public void Reset()
    {
        _openKey = -1;
        _fieldGoal = new Vector2(float.MaxValue);
    }

    /// <summary>Counts one simulation tick, so that an old route is worked out again.</summary>
    public void Tick() => _fieldAge++;

    /// <summary>The direction to steer right now to reach <paramref name="goal"/>, or zero when there.</summary>
    public Vector2 StepTowards(GravityWorld world, in Attractor me, Vector2 goal)
    {
        Vector2 straight = goal - me.Position;
        if (world.Topology == null || straight.LengthSquared() < 30f * 30f) return Normal(straight);
        var grid = world.Topology.Elevation;
        RefreshOpen(world, me.HorizonRadius);
        if (_fieldAge > 90 || Vector2.DistanceSquared(_fieldGoal, goal) > 40f * 40f) BuildField(world, me.HorizonRadius, goal);

        Vector2 at = me.Position;
        for (int k = 0; k < 3; k++)
        {
            Vector2 next = Downhill(world, at, anyStep: true);
            if (next == at) break;
            at = next;
        }
        return Steady(Normal(at == me.Position ? straight : at - me.Position), in me);
    }

    /// <summary>
    /// Like <see cref="StepTowards"/>, but walks as a person would: straight at the goal, or at the furthest point of the
    /// route in plain sight. <paramref name="careful"/> takes one cell at a time, to get off a corner.
    /// </summary>
    public Vector2 WalkTowards(GravityWorld world, in Attractor me, Vector2 goal, bool careful)
    {
        Vector2 straight = goal - me.Position;
        if (world.Topology == null || straight.LengthSquared() < 30f * 30f) return Normal(straight);
        var grid = world.Topology.Elevation;
        RefreshOpen(world, me.HorizonRadius);
        if (!careful && IsClear(world, me.Position, goal, me.HorizonRadius)) return Steady(Normal(straight), in me);
        if (_fieldAge > 90 || Vector2.DistanceSquared(_fieldGoal, goal) > 40f * 40f)
        {
            BuildField(world, me.HorizonRadius, goal);
            if (_steps[grid.CellIndex(me.Position)] < 0 && Downhill(world, me.Position) == me.Position)
            {
                // No way there, so go to the nearest place that can be reached. Remember the asked goal, or this runs every tick.
                BuildField(world, me.HorizonRadius, NearestReachable(world, me.Position, me.HorizonRadius, goal));
                _fieldGoal = goal;
            }
        }

        Vector2 ahead = Downhill(world, me.Position);
        if (_steps[grid.CellIndex(me.Position)] == 0) return Vector2.Zero; // As near as the map allows.
        if (ahead == me.Position) return Steady(Normal(straight), in me);
        Vector2 at = ahead;
        for (int k = 0; !careful && k < SightCells; k++)
        {
            Vector2 next = Downhill(world, at);
            if (next == at || !IsClear(world, me.Position, next, me.HorizonRadius)) break;
            ahead = at = next;
        }
        return Steady(Normal(ahead - me.Position), in me);
    }

    /// <summary>The middle of the neighbouring cell one step nearer the goal, or <paramref name="at"/> itself at the end of the route.</summary>
    /// <param name="anyStep">Do not check that the step is walkable. A cell can be nearer the goal and yet sit across a cliff.</param>
    private Vector2 Downhill(GravityWorld world, Vector2 at, bool anyStep = false)
    {
        var grid = world.Topology!.Elevation;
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
                if (v < 0 || v >= bestStep || !anyStep && !CanStep(world, ElevationGrid.CellCenter(x, y), ElevationGrid.CellCenter(nx, ny), 0f)) continue;
                bestStep = v;
                next = ElevationGrid.CellCenter(nx, ny);
            }
        return next;
    }

    /// <summary>Brakes sideways drift, or a fast build overshoots every narrow gap and swings past it for ever.</summary>
    private static Vector2 Steady(Vector2 dir, in Attractor me)
    {
        Vector2 drift = me.Velocity - dir * Vector2.Dot(me.Velocity, dir);
        return Normal(dir - drift / 220f);
    }

    private static Vector2 Normal(Vector2 v) => v.LengthSquared() > 1e-4f ? Vector2.Normalize(v) : Vector2.Zero;

    private static bool CanStep(GravityWorld world, Vector2 from, Vector2 to, float radius)
    {
        var grid = world.Topology!.Elevation;
        return grid.CanTraverseStep(from, to, radius, out _, out _) || (world.Campaign != null || world.Orbital != null) && grid.IsDropToLowerGround(from, to);
    }

    private bool IsClear(GravityWorld world, Vector2 from, Vector2 to, float radius)
    {
        var grid = world.Topology!.Elevation;
        Vector2 delta = to - from;
        int samples = Math.Max(1, (int)MathF.Ceiling(delta.Length() / (ElevationGrid.CellSize * 0.5f)));
        Vector2 previous = from;
        for (int i = 1; i <= samples; i++)
        {
            Vector2 p = from + delta * ((float)i / samples);
            if (!_open[grid.CellIndex(p)] || !CanStep(world, previous, p, radius)) return false;
            previous = p;
        }
        return true;
    }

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

    private void BuildField(GravityWorld world, float radius, Vector2 goal)
    {
        _fieldGoal = goal;
        _fieldAge = 0;
        var grid = world.Topology!.Elevation;
        Array.Fill(_steps, -1);
        _queue.Clear();
        int gx = grid.CellCoord(goal.X), gy = grid.CellCoord(goal.Y);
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
                if (!CanStep(world, from, into, radius)) continue;
                _steps[next] = _steps[cur] + 1;
                _queue.Enqueue(next);
            }
        }
    }

    /// <summary>The place nearest to <paramref name="goal"/> among all that can be walked to from here. Overwrites the route.</summary>
    private Vector2 NearestReachable(GravityWorld world, Vector2 from, float radius, Vector2 goal)
    {
        var grid = world.Topology!.Elevation;
        Array.Fill(_steps, -1);
        _queue.Clear();
        int start = grid.CellIndex(from);
        _steps[start] = 0;
        _queue.Enqueue(start);
        Vector2 best = goal;
        float bestDist = float.MaxValue;
        while (_queue.Count > 0)
        {
            int cur = _queue.Dequeue();
            int cx = cur % Dim, cy = cur / Dim;
            Vector2 here = ElevationGrid.CellCenter(cx, cy);
            float d = Vector2.DistanceSquared(here, goal);
            if (d < bestDist) { bestDist = d; best = here; }
            for (int k = 0; k < 4; k++)
            {
                int nx = cx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = cy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if ((uint)nx >= Dim || (uint)ny >= Dim) continue;
                int next = ny * Dim + nx;
                if (_steps[next] >= 0 || !_open[next] || !CanStep(world, here, ElevationGrid.CellCenter(nx, ny), radius)) continue;
                _steps[next] = _steps[cur] + 1;
                _queue.Enqueue(next);
            }
        }
        return best;
    }
}
