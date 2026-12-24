using System;
using System.Collections.Generic;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Scale;

namespace Accretion.Core.World;

/// <summary>
/// Campaign-only layout and boss state for Area 2 (Abyssal Biosphere). Classic matches never create one, so every rule
/// that depends on this object leaves Classic untouched.
/// </summary>
/// <remarks>
/// The shared Tier 2 generator seals the Behemoth inside canyon walls and cliffs: on most seeds nobody can walk to it.
/// The campaign therefore opens the trench around the lair, then picks an arrival point with a proven walkable route.
/// </remarks>
public sealed class AbyssalCampaign
{
    /// <summary>Canyon rock inside this distance of the lair is removed so the boss can be reached and fought in the open.</summary>
    public const float LairOpeningRadius = 330f;
    /// <summary>Arrival and respawn are never closer to the lair than this.</summary>
    public const float MinArrivalDistance = 750f;
    /// <summary>Clearance the route keeps from solid rock. Wide enough for a fully grown singularity.</summary>
    public const float RouteClearance = 70f;
    public const float ArrivalWallClearance = 80f;
    public const float ArrivalZoneClearance = 60f;
    public const float ArrivalHazardClearance = 180f;
    public const float ArrivalFoodRadius = 250f;
    private const float ArrivalMaxCoord = 1060f;

    private const int Dim = ElevationGrid.Dim;
    private static readonly int[] StepX = { 1, -1, 0, 0 };
    private static readonly int[] StepY = { 0, 0, 1, -1 };

    public readonly Vector2 LairCenter = Vector2.Zero;
    public readonly Vector2 ArrivalPoint;
    /// <summary>Walking distance to the lair in elevation cells; -1 where a grown singularity cannot walk there.</summary>
    private readonly int[] _routeSteps;

    // ---- Boss encounter state, stepped by GravityWorld ----
    public const int BossBodyIndex = 0;
    public uint BossEntityId { get; }

    /// <summary>
    /// The boss's body index while it lives, otherwise -1. Its slot is reused for ordinary matter once it is gone,
    /// so the index alone never identifies it.
    /// </summary>
    public static int BossSlot(GravityWorld world)
    {
        if (world.Campaign is not { } campaign || world.BodyCount <= BossBodyIndex) return -1;
        ref readonly var b = ref world.Bodies[BossBodyIndex];
        return b.Alive != 0 && b.EntityId == campaign.BossEntityId ? BossBodyIndex : -1;
    }
    /// <summary>False while the player is still too small: the Behemoth shrugs off everything.</summary>
    public bool BossExposed;
    /// <summary>1 = untouched, 0 = broken. Refills once when the Containment Drone emerges.</summary>
    public float BossIntegrity = 1f;
    /// <summary>Ticks since the Behemoth broke open; -1 before that.</summary>
    public int DroneAgeTicks = -1;
    internal byte LastPlates = 6;

    private AbyssalCampaign(BiomeTopology topology)
    {
        BossEntityId = topology.Entities[BossBodyIndex].EntityId;
        _routeSteps = BuildRouteField(topology, LairCenter);
        ArrivalPoint = ChooseArrival(topology);
    }

    /// <summary>Opens the lair in <paramref name="topology"/> (a copy owned by one campaign arena) and prepares the encounter.</summary>
    public static AbyssalCampaign Prepare(BiomeTopology topology)
    {
        ArgumentNullException.ThrowIfNull(topology);
        OpenLair(topology);
        return new AbyssalCampaign(topology);
    }

    public int RouteStepsFrom(Vector2 pos, ElevationGrid grid) => _routeSteps[grid.CellIndex(pos)];

    /// <summary>Center of the neighbouring cell one step nearer the lair, or <paramref name="pos"/> when no route exists.</summary>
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
            // A cell can be nearer yet sit across a cliff edge, so the step itself has to be walkable.
            Vector2 next = ElevationGrid.CellCenter(nx, ny);
            Vector2 here = ElevationGrid.CellCenter(x, y);
            if (grid.CanTraverseStep(here, next, RouteClearance, out _, out _) || grid.IsDropToLowerGround(here, next)) return next;
        }
        return pos;
    }

    private static void OpenLair(BiomeTopology topology)
    {
        var kept = new List<TerrainWallSegment>(topology.Walls.Length);
        for (int i = 0; i < topology.WallCount; i++)
        {
            var wall = topology.Walls[i];
            if (wall.Kind == WallKind.SemiPermeableGate)
            {
                // These gates let small singularities in and then trap them once they grow. In the campaign they are coral.
                wall.Kind = WallKind.DestructibleCrust;
            }
            if (wall.Kind != WallKind.SolidBasalt)
            {
                kept.Add(wall);
                continue;
            }

            Vector2 delta = wall.End - wall.Start;
            float a = delta.LengthSquared();
            float b = 2f * Vector2.Dot(wall.Start, delta);
            float c = wall.Start.LengthSquared() - LairOpeningRadius * LairOpeningRadius;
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

        if (kept.Count > topology.Walls.Length) throw new InvalidOperationException("Opening the lair produced too many wall segments.");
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
                // Coral breaks on contact, so only solid rock blocks the way.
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
                // The player walks the other way, from the neighbour towards the lair.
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
        float bestFood = -1f;
        Vector2 best = default;
        for (int y = 2; y < Dim - 2; y += 2)
            for (int x = 2; x < Dim - 2; x += 2)
            {
                if (_routeSteps[y * Dim + x] < 0) continue;
                Vector2 p = ElevationGrid.CellCenter(x, y);
                if (Vector2.Distance(p, LairCenter) < MinArrivalDistance) continue;
                if (MathF.Abs(p.X) > ArrivalMaxCoord || MathF.Abs(p.Y) > ArrivalMaxCoord) continue;
                if (!IsFlatAround(topology.Elevation, x, y)) continue;
                if (WallDistance(topology, p, solidOnly: false) < ArrivalWallClearance) continue;
                if (InsideZone(topology, p)) continue;
                float food = FoodNear(topology, p);
                if (food > bestFood)
                {
                    bestFood = food;
                    best = p;
                }
            }
        if (bestFood <= 0f) throw new InvalidOperationException($"No safe Area 2 arrival point (tier {topology.TierIndex}).");
        return best;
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

    private static bool InsideZone(BiomeTopology topology, Vector2 p)
    {
        for (int z = 0; z < topology.ZoneCount; z++)
        {
            ref readonly var zone = ref topology.Zones[z];
            if (Vector2.Distance(p, zone.Center) < zone.Radius + ArrivalZoneClearance) return true;
        }
        return false;
    }

    /// <summary>Edible mass near <paramref name="p"/>, or -1 when a hazard is too close.</summary>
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
            if (wall.Broken != 0 || (solidOnly && wall.Kind != WallKind.SolidBasalt)) continue;
            Vector2 ab = wall.End - wall.Start;
            float lenSq = ab.LengthSquared();
            float t = lenSq > 1e-6f ? Math.Clamp(Vector2.Dot(p - wall.Start, ab) / lenSq, 0f, 1f) : 0f;
            best = MathF.Min(best, Vector2.Distance(p, wall.Start + ab * t) - wall.Thickness * 0.5f);
        }
        return best;
    }
}

/// <summary>Area 2 campaign numbers. Only campaign arenas read these; Classic keeps its own values.</summary>
public static class Area2Tuning
{
    /// <summary>Progress through the area's mass band at which the player can hurt the Behemoth.</summary>
    public const float ThreatProgress = 0.45f;

    // Growth. 1 is the speed Classic uses.
    public const float GrowthScale = 0.09f;
    public const float EssenceScale = 0.15f;
    /// <summary>A level arrives at least this often even if the player eats nothing.</summary>
    public const float MaxDraftSeconds = 80f;
    /// <summary>Hitting rock faster than this costs mass. Above what builds normally steer to, so mostly a shove does it.</summary>
    public const float WallSplatSpeed = 550f;
    /// <summary>A school returns out of sight whenever fewer reachable pieces of food than this are left near the player.</summary>
    public const int FoodTarget = 600;
    public const int SchoolPeriodTicks = 45;
    public const int SchoolSize = 24;
    public const float SchoolMinDistance = 430f;
    public const float SchoolMaxDistance = 900f;

    // Damage to the boss, as fractions of one full integrity bar.
    // CampaignPilot trials: the initial proposal broke phases in ~7–17s.
    // These calibrated values keep typical phases near 25–40s.
    public const float PlateDamage = 0.04f;
    public const float RailHitDamage = 0.008f;
    public const float LanceDamagePerStrain = 0.016f;
    public const float PullDamagePerSecond = 0.008f;
    public const float LashHitDamage = 0.0025f;
    public const float PullReferenceThreshold = 16f;

    public const int PulsePeriodTicks = 180;
    public const float PulseRadius = 250f;
    public const float PulseShove = 650f;

    public const float DroneMass = 45f;
    public const byte DronePlates = 3;
    public const int DroneIntroTicks = 90;
    public const int DronePullPeriodTicks = 240;
    public const int DronePullTicks = 120;
    public const float DronePullRadius = 300f;
    public const float DronePullAccel = 700f;
    public const float DroneSpeed = 70f;
    public const float DroneLeash = 280f;

    /// <summary>Resistance no build can out-pull, even during a Quasar Lance. Kept until the boss is broken.</summary>
    public const float SealedResistance = 400f;
    public const float BrokenResistance = 0.2f;
    public const float TentacleFoodMass = 4f;
    public const float TentacleFoodResistance = 0.5f;
}
