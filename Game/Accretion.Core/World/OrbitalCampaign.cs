using System;
using System.Collections.Generic;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Scale;

namespace Accretion.Core.World;

/// <summary>
/// Campaign-only layout and boss state for Area 3 (Orbital Defense Grid). Classic matches and runs with
/// <see cref="Accretion.Core.Sim.SimHost.FinalCampaignArea"/> &lt; 3 never create one, leaving Classic and Area 1-2 untouched.
/// </summary>
public sealed class OrbitalCampaign
{
    /// <summary>Solid walls inside this radius of the central citadel are clipped so the boss basin stays open.</summary>
    public const float CitadelOpeningRadius = 250f;
    /// <summary>Arrival is never closer to the central citadel than this.</summary>
    public const float MinArrivalDistance = 760f;
    /// <summary>Clearance the route keeps from solid barriers.</summary>
    public const float RouteClearance = 60f;
    public const float ArrivalWallClearance = 70f;
    public const float ArrivalZoneClearance = 50f;
    public const float ArrivalHazardClearance = 180f;
    public const float ArrivalFoodRadius = 280f;
    private const float ArrivalMaxCoord = 1080f;

    private const int Dim = ElevationGrid.Dim;
    private static readonly int[] StepX = { 1, -1, 0, 0 };
    private static readonly int[] StepY = { 0, 0, 1, -1 };

    public readonly Vector2 CitadelCenter = Vector2.Zero;
    public readonly Vector2 ArrivalPoint;
    /// <summary>Walking distance to the citadel in elevation cells; -1 where a singularity cannot walk there.</summary>
    private readonly int[] _routeSteps;

    // ---- Boss encounter state, stepped by GravityWorld ----
    public const int BossBodyIndex = 0;
    public uint BossEntityId { get; }

    /// <summary>
    /// The boss's body index while it lives, otherwise -1. Slot 0 can be reused after consumption,
    /// so entity identity is always verified.
    /// </summary>
    public static int BossSlot(GravityWorld world)
    {
        if (world.Orbital is not { } campaign || world.BodyCount <= BossBodyIndex) return -1;
        ref readonly var b = ref world.Bodies[BossBodyIndex];
        return b.Alive != 0 && b.EntityId == campaign.BossEntityId ? BossBodyIndex : -1;
    }

    /// <summary>False while the player is still charging up in the outer belt: the Aegis Grid shrugs off hits.</summary>
    public bool BossExposed;
    /// <summary>1 = untouched, 0 = broken. Refills once when the Orbital Core Reactor emerges.</summary>
    public float BossIntegrity = 1f;
    /// <summary>Ticks since the Planetary Aegis Grid shattered into the Orbital Core Reactor; -1 during Phase 1.</summary>
    public int ReactorAgeTicks = -1;
    /// <summary>Ticks until the next Phase 1 repulsor pulse (0 on fire tick, -1 when not in Phase 1 or unexposed).</summary>
    public int NextPulseTicksRemaining = -1;
    /// <summary>Ticks until the next Phase 2 EMP shockwave (0 on fire tick, -1 when not in Phase 2).</summary>
    public int NextEmpTicksRemaining = -1;

    /// <summary>True during the 45-tick telegraph window before a Phase 1 repulsor pulse.</summary>
    public bool PulseWarningActive =>
        ReactorAgeTicks < 0 && BossExposed && NextPulseTicksRemaining > 0 && NextPulseTicksRemaining <= Area3Tuning.PulseWarningTicks;

    /// <summary>True during the 60-tick telegraph window before a Phase 2 EMP shockwave.</summary>
    public bool EmpWarningActive =>
        ReactorAgeTicks >= 0 && NextEmpTicksRemaining > 0 && NextEmpTicksRemaining <= Area3Tuning.EmpWarningTicks;

    internal byte LastPlates = 6;
    internal int LastShieldPylons = 8;

    private OrbitalCampaign(BiomeTopology topology)
    {
        BossEntityId = topology.Entities[BossBodyIndex].EntityId;
        _routeSteps = BuildRouteField(topology, CitadelCenter);
        ArrivalPoint = ChooseArrival(topology);
    }

    /// <summary>Opens the central citadel in <paramref name="topology"/> and prepares the Area 3 encounter.</summary>
    public static OrbitalCampaign Prepare(BiomeTopology topology)
    {
        ArgumentNullException.ThrowIfNull(topology);
        OpenCitadel(topology);
        return new OrbitalCampaign(topology);
    }

    public int RouteStepsFrom(Vector2 pos, ElevationGrid grid) => _routeSteps[grid.CellIndex(pos)];

    /// <summary>Center of the neighbouring cell one step nearer the citadel, or <paramref name="pos"/> when no route exists.</summary>
    public Vector2 NextRoutePoint(Vector2 pos, ElevationGrid grid)
    {
        int x = grid.CellCoord(pos.X), y = grid.CellCoord(pos.Y);
        int best = _routeSteps[y * Dim + x];
        if (best <= 0) return pos;
        for (int k = 0; k < 4; k++)
        {
            int nx = x + StepX[k], ny = y + StepY[k];
            if ((uint)nx >= Dim || (uint)ny >= Dim) continue;
            if (_routeSteps[ny * Dim + nx] != best - 1) continue;
            Vector2 next = ElevationGrid.CellCenter(nx, ny);
            Vector2 here = ElevationGrid.CellCenter(x, y);
            if (grid.CanTraverseStep(here, next, RouteClearance, out _, out _) || grid.IsDropToLowerGround(here, next)) return next;
        }
        return pos;
    }

    private static void OpenCitadel(BiomeTopology topology)
    {
        var kept = new List<TerrainWallSegment>(topology.Walls.Length);
        for (int i = 0; i < topology.WallCount; i++)
        {
            var wall = topology.Walls[i];
            if (wall.Kind == WallKind.SemiPermeableGate)
                wall.Kind = WallKind.DestructibleCrust;

            if (wall.Kind == WallKind.DestructibleCrust)
            {
                kept.Add(wall);
                continue;
            }

            Vector2 delta = wall.End - wall.Start;
            float a = delta.LengthSquared();
            float b = 2f * Vector2.Dot(wall.Start, delta);
            float c = wall.Start.LengthSquared() - CitadelOpeningRadius * CitadelOpeningRadius;
            float disc = b * b - 4f * a * c;
            if (a < 1e-4f || disc <= 0f)
            {
                kept.Add(wall);
                continue;
            }
            float root = MathF.Sqrt(disc);
            float enter = (-b - root) / (2f * a), leave = (-b + root) / (2f * a);
            if (leave <= 0f || enter >= 1f)
            {
                kept.Add(wall);
                continue;
            }
            if (enter > 0f)
            {
                var head = wall;
                head.End = wall.Start + delta * enter;
                kept.Add(head);
            }
            if (leave < 1f)
            {
                var tail = wall;
                tail.Start = wall.Start + delta * leave;
                kept.Add(tail);
            }
        }

        if (kept.Count > topology.Walls.Length) throw new InvalidOperationException("Opening the citadel produced too many wall segments.");
        Array.Clear(topology.Walls);
        for (int i = 0; i < kept.Count; i++) topology.Walls[i] = kept[i];
        topology.WallCount = kept.Count;
    }

    private static int[] BuildRouteField(BiomeTopology topology, Vector2 goal)
    {
        var grid = topology.Elevation;
        var open = new bool[Dim * Dim];
        for (int y = 0; y < Dim; y++)
            for (int x = 0; x < Dim; x++)
            {
                int idx = y * Dim + x;
                var flags = grid.FlagsField[idx];
                bool walkable = (flags & CellWalkFlags.Walkable) != 0
                    && ((flags & CellWalkFlags.ChasmVoid) == 0 || (flags & CellWalkFlags.Bridge) != 0);
                open[idx] = walkable && WallDistance(topology, ElevationGrid.CellCenter(x, y), solidOnly: true) >= RouteClearance;
            }

        var steps = new int[Dim * Dim];
        Array.Fill(steps, -1);
        var queue = new Queue<int>();
        int start = grid.CellIndex(goal);
        steps[start] = 0;
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            int cx = cur % Dim, cy = cur / Dim;
            Vector2 to = ElevationGrid.CellCenter(cx, cy);
            for (int k = 0; k < 4; k++)
            {
                int nx = cx + StepX[k], ny = cy + StepY[k];
                if ((uint)nx >= Dim || (uint)ny >= Dim) continue;
                int next = ny * Dim + nx;
                if (steps[next] >= 0 || !open[next]) continue;
                Vector2 from = ElevationGrid.CellCenter(nx, ny);
                if (!grid.CanTraverseStep(from, to, RouteClearance, out _, out _) && !grid.IsDropToLowerGround(from, to)) continue;
                steps[next] = steps[cur] + 1;
                queue.Enqueue(next);
            }
        }
        return steps;
    }

    private Vector2 ChooseArrival(BiomeTopology topology)
    {
        if (TryFindArrival(topology, MinArrivalDistance, requireFood: true, out var best)) return best;
        if (TryFindArrival(topology, MinArrivalDistance * 0.75f, requireFood: false, out best)) return best;
        throw new InvalidOperationException($"No safe Area 3 arrival point (tier {topology.TierIndex}).");
    }

    private bool TryFindArrival(BiomeTopology topology, float minDist, bool requireFood, out Vector2 best)
    {
        float bestFood = -1f;
        best = default;
        for (int y = 2; y < Dim - 2; y += 2)
            for (int x = 2; x < Dim - 2; x += 2)
            {
                if (_routeSteps[y * Dim + x] < 0) continue;
                Vector2 p = ElevationGrid.CellCenter(x, y);
                if (Vector2.Distance(p, CitadelCenter) < minDist) continue;
                if (MathF.Abs(p.X) > ArrivalMaxCoord || MathF.Abs(p.Y) > ArrivalMaxCoord) continue;
                if (!IsFlatAround(topology.Elevation, x, y)) continue;
                if (WallDistance(topology, p, solidOnly: false) < ArrivalWallClearance) continue;
                if (InsideHazardZone(topology, p)) continue;
                float food = FoodNear(topology, p);
                if (food < 0f) continue;
                if (requireFood && food <= 0f) continue;
                if (food > bestFood)
                {
                    bestFood = food;
                    best = p;
                }
            }
        return bestFood >= 0f;
    }

    private static bool IsFlatAround(ElevationGrid grid, int x, int y)
    {
        const CellWalkFlags uneven = CellWalkFlags.ChasmVoid | CellWalkFlags.CliffEdge | CellWalkFlags.Ramp | CellWalkFlags.Bridge;
        var band = grid.BandField[y * Dim + x];
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int idx = (y + dy) * Dim + x + dx;
                if (grid.BandField[idx] != band || (grid.FlagsField[idx] & uneven) != 0) return false;
            }
        return true;
    }

    private static bool InsideHazardZone(BiomeTopology topology, Vector2 p)
    {
        for (int z = 0; z < topology.ZoneCount; z++)
        {
            ref readonly var zone = ref topology.Zones[z];
            if (zone.Kind is HazardZoneKind.StealthPocket or HazardZoneKind.LinearCurrent) continue;
            if (Vector2.Distance(p, zone.Center) < zone.Radius + ArrivalZoneClearance) return true;
        }
        return false;
    }

    private static float FoodNear(BiomeTopology topology, Vector2 p)
    {
        float food = 0f;
        foreach (var e in topology.Entities)
        {
            float d = Vector2.Distance(e.Position, p);
            if (e.Class == MatterClass.Hazard && d < ArrivalHazardClearance) return -1f;
            if (e.Class == MatterClass.SubThreshold && d < ArrivalFoodRadius) food += e.RelativeMass;
        }
        return food;
    }

    /// <summary>Distance from <paramref name="p"/> to the nearest wall surface.</summary>
    public static float WallDistance(BiomeTopology topology, Vector2 p, bool solidOnly)
    {
        float best = float.MaxValue;
        for (int w = 0; w < topology.WallCount; w++)
        {
            ref readonly var wall = ref topology.Walls[w];
            if (wall.Broken != 0) continue;
            if (solidOnly && wall.Kind == WallKind.DestructibleCrust) continue;
            Vector2 ab = wall.End - wall.Start;
            float lenSq = ab.LengthSquared();
            float t = lenSq > 1e-6f ? Math.Clamp(Vector2.Dot(p - wall.Start, ab) / lenSq, 0f, 1f) : 0f;
            best = MathF.Min(best, Vector2.Distance(p, wall.Start + ab * t) - wall.Thickness * 0.5f);
        }
        return best;
    }
}

/// <summary>Area 3 campaign numbers. Only campaign Area 3 arenas read these; Classic Tier 3 keeps its own values.</summary>
public static class Area3Tuning
{
    /// <summary>Progress through Area 3's mass band at which the player can damage the Planetary Aegis Grid.</summary>
    public const float ChargeProgress = 0.35f;

    public const float GrowthScale = 0.065f;
    public const float EssenceScale = 0.20f;
    /// <summary>Passive essence drip in Area 3 guarantees a level at least this often during the boss fight.</summary>
    public const float MaxDraftSeconds = 75f;
    /// <summary>Campaign wall-splat threshold (Classic Tier 3 is 420f).</summary>
    public const float WallSplatSpeed = 600f;

    public const int FoodTarget = 520;
    public const int DebrisPeriodTicks = 45;
    public const int DebrisBatchSize = 24;
    public const float DebrisMinDistance = 420f;
    public const float DebrisMaxDistance = 900f;

    // Damage to the boss, as fractions of one full integrity bar.
    public const float PlateDamage = 0.05f;
    public const float ShieldPylonBreakDamage = 0.14f;
    public const float RailHitDamage = 0.014f;
    public const float LanceDamagePerStrain = 0.012f;
    public const float PullDamagePerSecond = 0.009f;
    public const float LashHitDamage = 0.005f;
    public const float PullReferenceThreshold = 18f;

    // Phase 1: Planetary Aegis Grid repulsor pulse
    public const int PulsePeriodTicks = 180;
    public const int PulseWarningTicks = 45;
    public const float PulseRadius = 280f;
    public const float PulseShove = 42f;
    public const float PulseSubPullRadius = 320f;
    public const float PulseSubPullImpulse = 45f;

    // Phase 2: Orbital Core Reactor EMP shockwave (proposed in B6: 240t period, 60t warning, 60t slowness)
    public const int ReactorIntroTicks = 60;
    public const int EmpPeriodTicks = 240;
    public const int EmpWarningTicks = 60;
    public const float EmpRadius = 190f;
    public const float EmpShove = 35f;
    public const int EmpParalysisTicks = 60;
    public const float TractorRadius = 210f;
    public const float TractorAccel = 24f;
    public const float TractorDrag = 0.04f;
    public const float BrokenReactorPullSpeed = 110f;

    /// <summary>Resistance kept while the current boss phase still has integrity.</summary>
    public const float SealedResistance = 400f;
    public const float BrokenResistance = 0.2f;
}
