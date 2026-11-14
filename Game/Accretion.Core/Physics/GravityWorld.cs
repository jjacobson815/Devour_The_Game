using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Accretion.Core.Scale;
using Accretion.Core.World;

namespace Accretion.Core.Physics;

/// <summary>
/// Per-tier gravitational world. Fixed 60 Hz step; zero managed allocations per Step() in
/// Sequential/Pooled modes. All consumption resolves on the CPU (no GPU readback).
/// </summary>
public sealed class GravityWorld : IDisposable
{
    public const float Dt = 1f / 60f;
    public const int MaxAttractors = 8;
    public const int MaxEvents = 4096;
    public const float DragPerSecond = 0.55f;
    public const float MaxSpeed = 420f;
    public const float TetherBreakStrain = 1.0f;
    public const float MassGainPerRel = (float)(ScaleTiers.DecadesPerTier / 180.0);
    public const float EssencePerRel = 12f;
    public const float ShedDecades = 0.24f;
    public const int ShedInvulnTicks = 60;
    public const float ShedRecoveryRatio = 0.65f;
    public const int DebrisPerShed = 6;

    public readonly int TierIndex;
    public readonly AttractableBody[] Bodies;
    public int BodyCount;
    public readonly Attractor[] Attractors = new Attractor[MaxAttractors];
    public int AttractorCount;
    public readonly PhysEvent[] Events = new PhysEvent[MaxEvents];
    public int EventCount;
    public readonly SpatialHashGrid Grid;
    public ulong Tick;
    public IntegratorMode Mode = IntegratorMode.Pooled;
    public readonly TerrainWallSegment[] Walls = new TerrainWallSegment[64];
    public int WallCount;
    public readonly EnvironmentalZone[] Zones = new EnvironmentalZone[32];
    public int ZoneCount;
    public AbyssalTrenchMap? AbyssalMap { get; private set; }
    public BiomeTopology? Topology { get; private set; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SampleElevation(Vector2 pos) => Topology != null ? Topology.Elevation.SampleHeight(pos) : 0f;

    public void BindAbyssalMap(AbyssalTrenchMap map) => AbyssalMap = map;

    public void BindTopology(BiomeTopology topology)
    {
        ArgumentNullException.ThrowIfNull(topology);
        Topology = topology;
        WallCount = Math.Min(Walls.Length, topology.WallCount);
        Array.Copy(topology.Walls, Walls, WallCount);
        ZoneCount = Math.Min(Zones.Length, topology.ZoneCount);
        Array.Copy(topology.Zones, Zones, ZoneCount);
    }

    public void LoadTopology(BiomeTopology topology)
    {
        BindTopology(topology);
        LoadSpawn(topology.Entities);
    }

    public void TriggerCavitationDash(Vector2 origin, Vector2 dir, float distance, float radius = 60f, int attractorIdx = 0)
    {
        Vector2 end = origin + dir * distance;
        Vector2 ab = end - origin;
        float abLenSq = ab.LengthSquared();

        for (int w = 0; w < WallCount; w++)
        {
            ref var wall = ref Walls[w];
            if (wall.Broken != 0 || wall.Kind != WallKind.DestructibleCrust) continue;
            Vector2 mid = (wall.Start + wall.End) * 0.5f;
            if (abLenSq > 1e-4f)
            {
                float t = Math.Clamp(Vector2.Dot(mid - origin, ab) / abLenSq, 0f, 1f);
                Vector2 closeOnDash = origin + ab * t;
                if (Vector2.DistanceSquared(closeOnDash, mid) <= (radius + 60f) * (radius + 60f))
                {
                    ShatterWall(w, ref wall, attractorIdx);
                }
            }
        }

        if (AbyssalMap == null) return;
        for (int br = 0; br < AbyssalMap.BarrierCount; br++)
        {
            ref var barrier = ref AbyssalMap.Barriers[br];
            if (barrier.Broken != 0) continue;

            Vector2 mid = (barrier.Start + barrier.End) * 0.5f;
            if (abLenSq > 1e-4f)
            {
                float t = Math.Clamp(Vector2.Dot(mid - origin, ab) / abLenSq, 0f, 1f);
                Vector2 closeOnDash = origin + ab * t;
                if (Vector2.DistanceSquared(closeOnDash, mid) <= (radius + 60f) * (radius + 60f))
                {
                    barrier.Broken = 1;
                    if (barrier.FirstBodyIndex >= 0)
                    {
                        int limit = Math.Min(BodyCount, barrier.FirstBodyIndex + barrier.BodyCount);
                        for (int bi = barrier.FirstBodyIndex; bi < limit; bi++)
                        {
                            if (Bodies[bi].VisualType == AbyssalVisual.CoralMembrane)
                            {
                                Bodies[bi].Class = BodyClass.Sub;
                                Bodies[bi].MassResistance = 0.1f;
                            }
                        }
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ShatterWall(int wallIdx, ref TerrainWallSegment wall, int attractorIdx)
    {
        if (wall.Broken != 0) return;
        wall.Broken = 1;
        if (wall.FirstBodyIndex >= 0 && wall.BodySpanCount > 0)
        {
            int limit = Math.Min(BodyCount, wall.FirstBodyIndex + wall.BodySpanCount);
            for (int bi = wall.FirstBodyIndex; bi < limit; bi++)
            {
                if (Bodies[bi].Alive != 0 && Bodies[bi].Class == BodyClass.Tethered)
                {
                    Bodies[bi].Class = BodyClass.Sub;
                    Bodies[bi].MassResistance = 0.15f;
                    Bodies[bi].Anchor = -1;
                }
            }
        }
        if (AbyssalMap != null)
        {
            for (int br = 0; br < AbyssalMap.BarrierCount; br++)
            {
                ref var barrier = ref AbyssalMap.Barriers[br];
                if (barrier.Broken != 0) continue;
                bool match = (wall.FirstBodyIndex >= 0 && barrier.FirstBodyIndex == wall.FirstBodyIndex)
                    || (Vector2.DistanceSquared(barrier.Start, wall.Start) < 1e-2f && Vector2.DistanceSquared(barrier.End, wall.End) < 1e-2f);
                if (match)
                {
                    barrier.Broken = 1;
                }
            }
        }
        Emit(PhysEventKind.WallShattered, attractorIdx, wallIdx, (uint)wallIdx, BodyClass.Tethered, (byte)wall.Kind, wall.BreakThreshold);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SegmentsIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        Vector2 r = b - a;
        Vector2 s = d - c;
        float rxs = r.X * s.Y - r.Y * s.X;
        if (MathF.Abs(rxs) < 1e-6f) return false;
        Vector2 cma = c - a;
        float t = (cma.X * s.Y - cma.Y * s.X) / rxs;
        float u = (cma.X * r.Y - cma.Y * r.X) / rxs;
        return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsStaticWallChainVisual(byte v) =>
        v == BioVisual.LipidMembrane
        || v == AbyssalVisual.CoralMembrane
        || v == CosmicVisual.TectonicPlate
        || v == CosmicVisual.Moonlet
        || v == CosmicVisual.SpiralArm;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float PointToSegmentDistSq(Vector2 p, Vector2 s0, Vector2 seg, float segLenSq)
    {
        float t = segLenSq > 1e-6f ? Math.Clamp(Vector2.Dot(p - s0, seg) / segLenSq, 0f, 1f) : 0f;
        return Vector2.DistanceSquared(p, s0 + seg * t);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsBlockedBySolidBasalt(Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float abLenSq = ab.LengthSquared();
        for (int w = 0; w < WallCount; w++)
        {
            ref readonly var wall = ref Walls[w];
            if (wall.Broken != 0 || wall.Kind != WallKind.SolidBasalt) continue;
            if (SegmentsIntersect(a, b, wall.Start, wall.End)) return true;
            // Also check capsule thickness around the wall segment (closest segment-to-segment distance)
            Vector2 seg = wall.End - wall.Start;
            float segLenSq = seg.LengthSquared();
            float effR = MathF.Max(8f, wall.Thickness * 0.5f);
            float effRSq = effR * effR;
            float d0 = PointToSegmentDistSq(a, wall.Start, seg, segLenSq);
            float d1 = PointToSegmentDistSq(b, wall.Start, seg, segLenSq);
            float d2 = PointToSegmentDistSq(wall.Start, a, ab, abLenSq);
            float d3 = PointToSegmentDistSq(wall.End, a, ab, abLenSq);
            if (MathF.Min(MathF.Min(d0, d1), MathF.Min(d2, d3)) <= effRSq) return true;
        }
        return false;
    }

    /// <summary>Allocation-free line-of-sight check against unbroken SolidBasalt/DestructibleCrust segments and StealthPocket concealment.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public bool HasLineOfSight(Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float abLenSq = ab.LengthSquared();
        for (int z = 0; z < ZoneCount; z++)
        {
            ref readonly var zone = ref Zones[z];
            if (zone.Active == 0 || zone.Kind != HazardZoneKind.StealthPocket) continue;
            float t = abLenSq > 1e-6f ? Math.Clamp(Vector2.Dot(zone.Center - a, ab) / abLenSq, 0f, 1f) : 0f;
            if (Vector2.DistanceSquared(a + ab * t, zone.Center) <= zone.Radius * zone.Radius)
                return false;
        }
        for (int w = 0; w < WallCount; w++)
        {
            ref readonly var wall = ref Walls[w];
            if (wall.Broken != 0) continue;
            if (wall.Kind != WallKind.SolidBasalt && wall.Kind != WallKind.DestructibleCrust) continue;
            if (SegmentsIntersect(a, b, wall.Start, wall.End)) return false;
        }
        if (Topology != null)
        {
            float maxEndpointElev = MathF.Max(SampleElevation(a), SampleElevation(b)) + 6f;
            for (int s = 1; s <= 8; s++)
            {
                Vector2 p = a + ab * ((s - 0.5f) * 0.125f);
                int cIdx = Topology.Elevation.CellIndex(p);
                if (Topology.Elevation.HeightField[cIdx] > maxEndpointElev)
                    return false;
            }
        }
        return true;
    }

    private readonly int[] _query;
    private readonly int[] _free;
    private int _freeCount;
    private readonly float[] _ballisticOriginHeight;
    private readonly byte[] _ballisticOriginSet;
    private readonly Vector2[] _ballisticLastPos;
    private readonly Worker[] _workers;
    private readonly CountdownEvent _latch = new(1);
    private readonly int _workerCount;
    private readonly Action<int> _parallelBody;
    private readonly int _chunk;
    private DetRng _rng;
    private ulong _eventsTick = ulong.MaxValue;
    private ulong _cleaveTick;

    public GravityWorld(int tier, ulong worldSeed, int capacity = 4000, int workers = 0)
    {
        if (!ScaleTiers.IsValid(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        TierIndex = tier;
        int paddedCap = capacity + 16;
        Bodies = new AttractableBody[paddedCap];
        Grid = new SpatialHashGrid(paddedCap);
        _query = new int[paddedCap];
        _free = new int[paddedCap];
        _ballisticOriginHeight = new float[paddedCap];
        _ballisticOriginSet = new byte[paddedCap];
        _ballisticLastPos = new Vector2[paddedCap];
        _rng = new DetRng(DetRng.Mix(worldSeed ^ 0xA5A5A5A5UL, (ulong)tier));
        _workerCount = workers > 0 ? workers : Math.Max(1, Math.Min(Environment.ProcessorCount, 8));
        _workers = new Worker[_workerCount];
        for (int i = 0; i < _workerCount; i++) _workers[i] = new Worker(this);
        _chunk = 256;
        _parallelBody = c => IntegrateRange(c * _chunk, Math.Min(BodyCount, (c + 1) * _chunk));
    }

    public void LoadSpawn(SpawnEntity[] spawn)
    {
        ArgumentNullException.ThrowIfNull(spawn);
        BodyCount = Math.Min(spawn.Length, Math.Max(1, Bodies.Length - 16));
        _freeCount = 0;
        _cleaveTick = 0;
        for (int i = 0; i < BodyCount; i++)
        {
            var s = spawn[i];
            Bodies[i] = new AttractableBody
            {
                Position = s.Position, Velocity = s.Velocity, MassResistance = s.MassResistance, Mass = s.RelativeMass,
                Anchor = s.AnchorIndex, EntityId = s.EntityId, VisualType = s.VisualType, Alive = 1,
                Class = (BodyClass)(byte)s.Class,
                OrbitState = 0,
                ArmorPlates = (byte)(s.Class == MatterClass.Apex ? 6 : (s.Class == MatterClass.Hazard ? 2 : 0)),
            };
        }
    }

    public int AddAttractor(in Attractor a)
    {
        if (AttractorCount >= MaxAttractors) throw new InvalidOperationException("Cannot exceed MaxAttractors.");
        Debug.Assert(float.IsFinite(a.Position.X) && float.IsFinite(a.Position.Y), "Attractor position must be finite.");
        int i = AttractorCount++;
        Attractors[i] = a;
        Attractors[i].Id = i;
        Attractors[i].Active = 1;
        return i;
    }

    public int AliveCount()
    {
        int n = 0;
        for (int i = 0; i < BodyCount; i++) n += Bodies[i].Alive;
        return n;
    }

    // ---------------------------------------------------------------- Step

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Step()
    {
        Debug.Assert((uint)BodyCount <= (uint)Bodies.Length, "BodyCount out of bounds.");
        Debug.Assert((uint)AttractorCount <= MaxAttractors, "AttractorCount out of bounds.");
        if (_eventsTick != Tick)
        {
            EventCount = 0;
            _eventsTick = Tick;
        }
        for (int a = 0; a < AttractorCount; a++)
        {
            ref var at = ref Attractors[a];
            if (at.Active == 0) continue;
            Debug.Assert(float.IsFinite(at.Position.X) && float.IsFinite(at.Position.Y) && double.IsFinite(at.Log10Mass), "Attractor state must remain finite.");
            if (at.WallSplatTicks > 0)
            {
                at.WallSplatTicks--;
                at.Velocity *= 0.85f;
            }
            Vector2 prevPos = at.Position;
            at.Position += at.Velocity * Dt;
            at.Position = Vector2.Clamp(at.Position, new Vector2(-ScaleTiers.WorldExtent), new Vector2(ScaleTiers.WorldExtent));
            if (at.InvulnTicks > 0) at.InvulnTicks--;

            if (Topology != null && !Topology.Elevation.CanTraverseStep(prevPos, at.Position, at.HorizonRadius, out var cliffNormal, out var clampedPos))
            {
                var currentBand = Topology.Elevation.GetBand(prevPos, out _);
                var targetBand = Topology.Elevation.GetBand(at.Position, out _);
                float vDotN = Vector2.Dot(at.Velocity, cliffNormal);
                float normalSpeed = vDotN < 0f ? -vDotN : 0f;
                if (targetBand > currentBand && normalSpeed > 180f && at.InvulnTicks == 0)
                {
                    double loss = ShedDecades * 1.5 * (1.0 - at.ShedResist);
                    ShedFrom(a, loss, DebrisPerShed);
                    at.InvulnTicks = 30;
                    at.WallSplatTicks = 30;
                    Emit(PhysEventKind.ShedHit, a, -1, 0u, BodyClass.Hazard, (byte)WallKind.SolidBasalt, 0f);
                }
                if (vDotN < 0f)
                {
                    at.Velocity -= 1.5f * vDotN * cliffNormal;
                }
                at.Position = clampedPos;
            }

            // EnvironmentalZones on attractors
            for (int z = 0; z < ZoneCount; z++)
            {
                ref readonly var zone = ref Zones[z];
                if (zone.Active == 0 || zone.Radius <= 1e-4f) continue;
                Vector2 diff = at.Position - zone.Center;
                float dSq = diff.LengthSquared();
                if (dSq > zone.Radius * zone.Radius) continue;
                float d = MathF.Sqrt(dSq);
                float falloff = 1f - d / zone.Radius;
                int period = Math.Max(1, zone.PulsePeriodTicks);

                switch (zone.Kind)
                {
                    case HazardZoneKind.LinearCurrent:
                    {
                        float cycle = 0.6f + 0.4f * DetMath.Sin((2f * DetMath.Pi * (Tick + (ulong)zone.PhaseOffsetTicks)) / period);
                        at.Velocity += zone.Direction * (zone.ForceMagnitude * falloff * cycle * 35f * Dt);
                        break;
                    }
                    case HazardZoneKind.VortexEddy:
                    {
                        if (d > 1e-4f)
                        {
                            Vector2 rhat = diff / d;
                            Vector2 that = new(-rhat.Y, rhat.X);
                            at.Velocity += (that * zone.ForceMagnitude * (0.65f + 0.35f * falloff) * 30f - rhat * (zone.ForceMagnitude * 6f * falloff)) * Dt;
                        }
                        break;
                    }
                    case HazardZoneKind.CrushingPressure:
                    {
                        if ((Tick + (ulong)zone.PhaseOffsetTicks) % (ulong)period == 0 && at.OrbitCount < 4)
                        {
                            double strip = 0.08 * (1.0 - at.ShedResist);
                            if (strip > 0.0) ShedFrom(a, strip, 3);
                        }
                        break;
                    }
                    case HazardZoneKind.SolarFlareSweep:
                    {
                        if ((Tick + (ulong)zone.PhaseOffsetTicks) % (ulong)period == 0 && !IsBlockedBySolidBasalt(zone.Center, at.Position))
                        {
                            Vector2 outDir = d > 1e-4f ? diff / d : Vector2.UnitX;
                            at.Velocity += outDir * (zone.ForceMagnitude * 3.5f);
                            double strip = 0.12 * (1.0 - at.ShedResist);
                            if (strip > 0.0) ShedFrom(a, strip, 4);
                        }
                        break;
                    }
                }
            }

            // Capsule-sphere collision against unbroken Walls[0..WallCount]
            for (int w = 0; w < WallCount; w++)
            {
                ref var wall = ref Walls[w];
                if (wall.Broken != 0) continue;
                if (wall.Kind == WallKind.SemiPermeableGate && at.HorizonRadius < 12f) continue;

                Vector2 ab = wall.End - wall.Start;
                float abLenSq = ab.LengthSquared();
                if (abLenSq < 1e-4f) continue;

                float t = Math.Clamp(Vector2.Dot(at.Position - wall.Start, ab) / abLenSq, 0f, 1f);
                Vector2 closest = wall.Start + ab * t;
                Vector2 toAt = at.Position - closest;
                float distSq = toAt.LengthSquared();
                float halfThick = MathF.Max(4f, wall.Thickness * 0.5f);
                float collideDist = MathF.Max(8f, at.HorizonRadius + halfThick);

                if (distSq <= collideDist * collideDist)
                {
                    float dist = MathF.Sqrt(distSq);
                    Vector2 normal = dist > 1e-4f ? toAt / dist : Vector2.Normalize(new Vector2(-ab.Y, ab.X));
                    float vDotN = Vector2.Dot(at.Velocity, normal);
                    float normalSpeed = vDotN < 0f ? -vDotN : 0f;

                    if (wall.Kind == WallKind.DestructibleCrust)
                    {
                        wall.Strain += normalSpeed * 0.25f + at.PullThreshold * 4f;
                        if (wall.Strain >= wall.BreakThreshold || at.PullThreshold >= 3.0f || at.InvulnTicks > 0)
                        {
                            ShatterWall(w, ref wall, a);
                            continue;
                        }
                    }
                    else if (wall.Kind == WallKind.SolidBasalt && normalSpeed > 180f && at.InvulnTicks == 0)
                    {
                        // Wall-Splat: +50% bonus shed mass loss + 30-tick drag/stun
                        double loss = ShedDecades * 1.5 * (1.0 - at.ShedResist);
                        ShedFrom(a, loss, DebrisPerShed);
                        at.InvulnTicks = 30;
                        at.WallSplatTicks = 30;
                        Emit(PhysEventKind.ShedHit, a, -1, (uint)w, BodyClass.Hazard, (byte)wall.Kind, 0f);
                    }

                    if (vDotN < 0f)
                    {
                        float restitution = wall.Kind == WallKind.ReflectiveCrystal ? 1.0f : 0.5f;
                        at.Velocity -= (1f + restitution) * vDotN * normal;
                    }
                    at.Position = closest + normal * (collideDist + 0.5f);
                }
            }

            if (TierIndex == 2 && AbyssalMap != null && Topology == null)
            {
                // Vent plumes on attractors
                for (int v = 0; v < AbyssalMap.VentCount; v++)
                {
                    ref readonly var vent = ref AbyssalMap.Vents[v];
                    float d = Vector2.Distance(at.Position, vent.Position);
                    if (d <= vent.PlumeRadius && d > 1e-4f)
                    {
                        float falloff = 1f - d / vent.PlumeRadius;
                        float cycle = 0.6f + 0.4f * DetMath.Sin((2f * DetMath.Pi * (Tick + (ulong)vent.PhaseOffsetTicks)) / Math.Max(1, vent.PulsePeriodTicks));
                        Vector2 plumeImpulse = vent.PlumeDirection * (vent.PlumeForce * falloff * cycle * 35f);
                        at.Velocity += plumeImpulse * Dt;
                    }
                }

                // Coral barrier bouncing
                for (int br = 0; br < AbyssalMap.BarrierCount; br++)
                {
                    ref var barrier = ref AbyssalMap.Barriers[br];
                    if (barrier.Broken != 0) continue;

                    Vector2 ab = barrier.End - barrier.Start;
                    float abLenSq = ab.LengthSquared();
                    if (abLenSq < 1e-4f) continue;

                    float t = Math.Clamp(Vector2.Dot(at.Position - barrier.Start, ab) / abLenSq, 0f, 1f);
                    Vector2 closest = barrier.Start + ab * t;
                    Vector2 toAt = at.Position - closest;
                    float distSq = toAt.LengthSquared();
                    float collideDist = MathF.Max(8f, at.HorizonRadius + 5f);

                    if (distSq <= collideDist * collideDist)
                    {
                        float dist = MathF.Sqrt(distSq);
                        Vector2 normal = dist > 1e-4f ? toAt / dist : Vector2.Normalize(new Vector2(-ab.Y, ab.X));

                        if (at.PullThreshold >= 2.5f || at.InvulnTicks > 0)
                        {
                            barrier.Broken = 1;
                            if (barrier.FirstBodyIndex >= 0)
                            {
                                int limit = Math.Min(BodyCount, barrier.FirstBodyIndex + barrier.BodyCount);
                                for (int bi = barrier.FirstBodyIndex; bi < limit; bi++)
                                {
                                    if (Bodies[bi].VisualType == AbyssalVisual.CoralMembrane)
                                    {
                                        Bodies[bi].Class = BodyClass.Sub;
                                        Bodies[bi].MassResistance = 0.1f;
                                    }
                                }
                            }
                        }
                        else
                        {
                            float vDotN = Vector2.Dot(at.Velocity, normal);
                            if (vDotN < 0f)
                            {
                                at.Velocity -= (1f + 0.5f) * vDotN * normal;
                            }
                            at.Position = closest + normal * (collideDist + 0.5f);
                        }
                    }
                }
            }
        }

        switch (Mode)
        {
            case IntegratorMode.Sequential: IntegrateRange(0, BodyCount); break;
            case IntegratorMode.ParallelFor:
                Parallel.For(0, (BodyCount + _chunk - 1) / _chunk, _parallelBody);
                break;
            default: IntegratePooled(); break;
        }

        // Post-integrate pass: emit TetherBroken deterministically and cascade lipid weakening
        for (int i = 0; i < BodyCount; i++)
        {
            if (Bodies[i].Strain < 0f)
            {
                Bodies[i].Strain = 0f;
                if (Bodies[i].VisualType == BioVisual.LipidMembrane)
                {
                    WeakenLipidNeighbors(i);
                }
                Emit(PhysEventKind.TetherBroken, 0, i, Bodies[i].EntityId, Bodies[i].Class, Bodies[i].VisualType, Bodies[i].Mass);
            }
        }

        Grid.Rebuild(Bodies, BodyCount);
        ResolveHorizons();
        Tick++;
    }

    private void WeakenLipidNeighbors(int bi)
    {
        if (bi - 1 >= 0 && bi - 1 < BodyCount && Bodies[bi - 1].Alive != 0 && Bodies[bi - 1].VisualType == BioVisual.LipidMembrane)
        {
            ref var left = ref Bodies[bi - 1];
            left.MassResistance *= 0.55f;
            left.Strain += 0.65f * left.MassResistance;
        }
        if (bi + 1 >= 0 && bi + 1 < BodyCount && Bodies[bi + 1].Alive != 0 && Bodies[bi + 1].VisualType == BioVisual.LipidMembrane)
        {
            ref var right = ref Bodies[bi + 1];
            right.MassResistance *= 0.55f;
            right.Strain += 0.65f * right.MassResistance;
        }
    }

    private void IntegratePooled()
    {
        int per = (BodyCount + _workerCount - 1) / _workerCount;
        if (_workerCount == 1 || BodyCount < 512) { IntegrateRange(0, BodyCount); return; }
        _latch.Reset(_workerCount - 1);
        for (int w = 1; w < _workerCount; w++)
        {
            var wk = _workers[w];
            wk.Start = Math.Min(BodyCount, w * per);
            wk.End = Math.Min(BodyCount, (w + 1) * per);
            ThreadPool.UnsafeQueueUserWorkItem(wk, preferLocal: false);
        }
        IntegrateRange(0, Math.Min(BodyCount, per));
        _latch.Wait();
    }

    private sealed class Worker : IThreadPoolWorkItem
    {
        private readonly GravityWorld _w;
        public int Start, End;
        public Worker(GravityWorld w) { _w = w; }
        public void Execute()
        {
            try { _w.IntegrateRange(Start, End); }
            finally { _w._latch.Signal(); }
        }
    }

    /// <summary>SIMD (System.Numerics.Vector2) velocity integration of bodies [start,end). Writes only to bodies in range.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal void IntegrateRange(int start, int end)
    {
        const float E = ScaleTiers.WorldExtent;
        float drag = 1f - DragPerSecond * Dt;
        int na = AttractorCount;
        var bodies = Bodies;
        for (int i = start; i < end; i++)
        {
            ref var b = ref bodies[i];
            if (b.Alive == 0) continue;

            if (b.Class == BodyClass.Ballistic)
            {
                b.Position += b.Velocity * Dt;
                b.Strain -= Dt;
                if (b.Strain <= 0f)
                {
                    b.Alive = 0;
                    b.OrbitState = 0;
                }
                else
                {
                    Bounce(ref b, E);
                }
                continue;
            }

            if (b.Class == BodyClass.Apex || b.Class == BodyClass.Hazard)
            {
                if (b.VisualType == BioVisual.MitoticDaughter && b.Class == BodyClass.Apex)
                {
                    ulong elapsed = Tick >= _cleaveTick ? Tick - _cleaveTick : 0UL;
                    float basePhase = elapsed * (1.8f * Dt);
                    float phase = basePhase + (b.Anchor < 0 ? DetMath.Pi : 0f);
                    Vector2 offset = new Vector2(DetMath.Cos(phase), DetMath.Sin(phase)) * 28f;
                    Vector2 midpoint = b.Position - offset;

                    if (Tick % 90 == 0 && na > 0)
                    {
                        int nearIdx = -1;
                        float nearDistSq = float.MaxValue;
                        for (int a = 0; a < na; a++)
                        {
                            ref readonly var at = ref Attractors[a];
                            if (at.Active == 0) continue;
                            float dSq = Vector2.DistanceSquared(midpoint, at.Position);
                            if (dSq < nearDistSq)
                            {
                                nearDistSq = dSq;
                                nearIdx = a;
                            }
                        }
                        if (nearIdx >= 0 && nearDistSq > 1e-4f)
                        {
                            Vector2 toAt = Attractors[nearIdx].Position - midpoint;
                            b.Velocity = (toAt / MathF.Sqrt(nearDistSq)) * 110f;
                        }
                    }

                    b.Velocity *= drag;
                    Vector2 prevMidPos = b.Position;
                    midpoint = Vector2.Clamp(midpoint + b.Velocity * Dt, new Vector2(-E + 28f), new Vector2(E - 28f));
                    float nextPhase = basePhase + 1.8f * Dt + (b.Anchor < 0 ? DetMath.Pi : 0f);
                    b.Position = midpoint + new Vector2(DetMath.Cos(nextPhase), DetMath.Sin(nextPhase)) * 28f;
                    if (Topology != null && !Topology.Elevation.CanTraverseStep(prevMidPos, b.Position, 1.5f * HazardRadius(b.Mass), out var dCliffN, out var dClampedP))
                    {
                        float vdn = Vector2.Dot(b.Velocity, dCliffN);
                        if (vdn < 0f) b.Velocity -= 2f * vdn * dCliffN;
                        b.Position = dClampedP;
                    }
                    UpdateHazardSiphonStrain(ref b, na, applyPullVelocity: false);
                    continue;
                }

                if (b.VisualType == BioVisual.MitoticDaughter)
                {
                    float amPhase = (b.EntityId & 0x7Fu) * 0.31f + Tick * 0.025f;
                    Vector2 amDrift = new Vector2(DetMath.Cos(amPhase), DetMath.Sin(amPhase * 1.17f)) * 16f;
                    b.Velocity = Vector2.Lerp(b.Velocity, amDrift, 1.8f * Dt);
                }
                else if (b.VisualType == BioVisual.ViralCapsid)
                {
                    int targetAt = -1;
                    float bestSq = 160f * 160f;
                    for (int a = 0; a < na; a++)
                    {
                        ref readonly var at = ref Attractors[a];
                        if (at.Active == 0 || at.PullThreshold >= b.MassResistance) continue;
                        float dSq = Vector2.DistanceSquared(b.Position, at.Position);
                        if (dSq <= bestSq)
                        {
                            bestSq = dSq;
                            targetAt = a;
                        }
                    }
                    if (targetAt >= 0 && bestSq > 1e-4f)
                    {
                        float dist = MathF.Sqrt(bestSq);
                        Vector2 rhat = (Attractors[targetAt].Position - b.Position) / dist;
                        Vector2 that = new(-rhat.Y, rhat.X);
                        float desiredDist = Attractors[targetAt].HorizonRadius * 2.2f + 18f;
                        float radialSpeed = Math.Clamp((dist - desiredDist) * 2.5f, -50f, 65f);
                        b.Velocity = rhat * radialSpeed + that * 60f;
                    }
                }

                UpdateHazardSiphonStrain(ref b, na, applyPullVelocity: true);

                Vector2 prevHazPos = b.Position;
                b.Position += b.Velocity * Dt;
                Bounce(ref b, E);
                if (Topology != null && !Topology.Elevation.CanTraverseStep(prevHazPos, b.Position, (b.Class == BodyClass.Apex ? 1.5f : 1f) * HazardRadius(b.Mass), out var hCliffN, out var hClampedP))
                {
                    float vdn = Vector2.Dot(b.Velocity, hCliffN);
                    if (vdn < 0f) b.Velocity -= 2f * vdn * hCliffN;
                    b.Position = hClampedP;
                }
                for (int w = 0; w < WallCount; w++)
                {
                    ref readonly var wall = ref Walls[w];
                    if (wall.Broken != 0) continue;
                    if (b.Class != BodyClass.Apex && wall.Kind == WallKind.SemiPermeableGate) continue;
                    Vector2 ab = wall.End - wall.Start;
                    float abLenSq = ab.LengthSquared();
                    if (abLenSq < 1e-4f) continue;
                    float t = Math.Clamp(Vector2.Dot(b.Position - wall.Start, ab) / abLenSq, 0f, 1f);
                    Vector2 closest = wall.Start + ab * t;
                    Vector2 toB = b.Position - closest;
                    float distSq = toB.LengthSquared();
                    float hitR = MathF.Max(6f, wall.Thickness * 0.5f) + (b.Class == BodyClass.Apex ? 1.5f : 1f) * HazardRadius(b.Mass);
                    if (distSq <= hitR * hitR)
                    {
                        float dist = MathF.Sqrt(distSq);
                        Vector2 normal = dist > 1e-4f ? toB / dist : Vector2.Normalize(new Vector2(-ab.Y, ab.X));
                        float vDotN = Vector2.Dot(b.Velocity, normal);
                        if (vDotN < 0f) b.Velocity -= 2f * vDotN * normal;
                        b.Position = closest + normal * (hitR + 0.5f);
                    }
                }
                continue;
            }

            Vector2 acc = Vector2.Zero;
            if (b.Class == BodyClass.Sub || b.Class == BodyClass.Debris)
            {
                float wavePhase = (b.EntityId & 0x7F) * 0.25f + Tick * 0.035f + (b.Position.X * 0.008f - b.Position.Y * 0.006f);
                acc += new Vector2(DetMath.Cos(wavePhase), DetMath.Sin(wavePhase * 1.13f)) * 55f;
            }

            float pullDamp = 1.0f;
            for (int z = 0; z < ZoneCount; z++)
            {
                ref readonly var zone = ref Zones[z];
                if (zone.Active == 0 || zone.Radius <= 1e-4f) continue;
                Vector2 diff = b.Position - zone.Center;
                float dSq = diff.LengthSquared();
                if (dSq > zone.Radius * zone.Radius) continue;
                float d = MathF.Sqrt(dSq);
                float falloff = 1f - d / zone.Radius;
                int period = Math.Max(1, zone.PulsePeriodTicks);

                switch (zone.Kind)
                {
                    case HazardZoneKind.LinearCurrent:
                    {
                        float cycle = 0.6f + 0.4f * DetMath.Sin((2f * DetMath.Pi * (Tick + (ulong)zone.PhaseOffsetTicks)) / period);
                        acc += zone.Direction * (zone.ForceMagnitude * falloff * cycle * 45f);
                        break;
                    }
                    case HazardZoneKind.VortexEddy:
                    {
                        if (d > 1e-4f)
                        {
                            Vector2 rhat = diff / d;
                            Vector2 that = new(-rhat.Y, rhat.X);
                            acc += that * (zone.ForceMagnitude * (0.65f + 0.35f * falloff) * 45f) - rhat * (zone.ForceMagnitude * 12f * falloff);
                        }
                        break;
                    }
                    case HazardZoneKind.StealthPocket:
                    {
                        pullDamp = 0.40f; // 60% external-pull dampening
                        break;
                    }
                    case HazardZoneKind.SolarFlareSweep:
                    {
                        if ((Tick + (ulong)zone.PhaseOffsetTicks) % (ulong)period == 0 && !IsBlockedBySolidBasalt(zone.Center, b.Position))
                        {
                            Vector2 outDir = d > 1e-4f ? diff / d : Vector2.UnitX;
                            b.Velocity += outDir * (zone.ForceMagnitude * 3.0f);
                        }
                        break;
                    }
                }
            }

            if (TierIndex == 2 && AbyssalMap != null && Topology == null)
            {
                for (int vi = 0; vi < AbyssalMap.VentCount; vi++)
                {
                    ref readonly var vent = ref AbyssalMap.Vents[vi];
                    float dSq = (b.Position - vent.Position).LengthSquared();
                    float rSq = vent.PlumeRadius * vent.PlumeRadius;
                    if (dSq <= rSq && dSq > 1e-4f)
                    {
                        float d = MathF.Sqrt(dSq);
                        float falloff = 1f - d / vent.PlumeRadius;
                        float cycle = 0.6f + 0.4f * DetMath.Sin((2f * DetMath.Pi * (Tick + (ulong)vent.PhaseOffsetTicks)) / Math.Max(1, vent.PulsePeriodTicks));
                        acc += vent.PlumeDirection * (vent.PlumeForce * falloff * cycle * 45f);
                    }
                }
            }

            float strainGain = 0f;
            int closestAttractor = -1;
            float closestDistSq = float.MaxValue;
            float closestDist = 0f;
            Vector2 closestRhat = Vector2.Zero;
            float bodyElev = Topology != null ? Topology.Elevation.SampleHeight(b.Position) : 0f;

            for (int a = 0; a < na; a++)
            {
                ref readonly var at = ref Attractors[a];
                if (at.Active == 0) continue;
                Vector2 d = at.Position - b.Position;
                float dSq = d.LengthSquared();
                float rSq = at.InfluenceRadius * at.InfluenceRadius;
                if (dSq > rSq) continue;
                float dist = MathF.Sqrt(dSq);
                float eligible = b.MassResistance <= at.PullThreshold ? 1f : 0f;
                if (eligible == 0f) continue;

                float elevAtten = 1.0f;
                if (Topology != null)
                {
                    float dh = MathF.Abs(Topology.Elevation.SampleHeight(at.Position) - bodyElev);
                    if (dh > 8f)
                    {
                        float ex = dh - 8f;
                        elevAtten = 1f / (1f + 0.18f * ex * ex);
                    }
                }
                float effPullDamp = pullDamp * elevAtten;

                float effHorizon = MathF.Max(1.0f, at.HorizonRadius);
                float softRatio = dist < effHorizon * 3.5f ? Math.Clamp(dist / (effHorizon * 3.5f), 0.2f, 1.0f) : 1.0f;
                float effSoft = at.Softening * softRatio;
                float radial = at.PullStrength / (dSq + effSoft * effSoft);
                float falloff = 1f - dist / at.InfluenceRadius;

                Vector2 rhat = dist > 1e-4f ? d / dist : Vector2.Zero;
                if (dSq < closestDistSq)
                {
                    closestDistSq = dSq;
                    closestDist = dist;
                    closestRhat = rhat;
                    closestAttractor = a;
                }

                if (b.Class == BodyClass.Tethered)
                {
                    strainGain += (radial + 7.5f * falloff) * effPullDamp;
                    continue;
                }

                Vector2 that = new(-rhat.Y, rhat.X);
                float swirlBell = falloff * Math.Clamp((dist - effHorizon * 0.85f) / (effHorizon * 4.5f), 0f, 1f);
                float keplerBoost = 1f + MathF.Min(1.2f, effHorizon * 1.4f / MathF.Max(effHorizon, dist));
                float wellPull = (radial + (95f + 45f * falloff) * falloff) * effPullDamp;
                float swirlAccel = (at.Spin * 8.0f + 85f) * swirlBell * keplerBoost * effPullDamp;
                acc += rhat * wellPull + that * swirlAccel;
            }

            if (b.Class == BodyClass.Tethered)
            {
                if (b.VisualType == BioVisual.Mitochondrion)
                {
                    float mPhase = (b.EntityId & 0x7F) * 0.2f + Tick * 0.03f;
                    b.Position += new Vector2(DetMath.Cos(mPhase), DetMath.Sin(mPhase * 1.15f)) * (28f * Dt);
                }

                Vector2 closeThat = new(-closestRhat.Y, closestRhat.X);
                if (strainGain > 0f)
                {
                    if (closestAttractor >= 0)
                    {
                        b.Position += (closestRhat * 60f + closeThat * 50f) * Dt;
                    }
                    b.Strain += strainGain * Dt;
                }
                else
                {
                    b.Strain = MathF.Max(0f, b.Strain - 0.5f * Dt);
                }
                if (b.Strain >= b.MassResistance * TetherBreakStrain)
                {
                    b.Class = BodyClass.Sub;
                    b.Velocity = closestAttractor >= 0 ? (closeThat * 85f + closestRhat * 40f) : Vector2.Zero;
                    b.Strain = -1f;
                }
                continue;
            }

            Vector2 v = b.Velocity * drag + acc * Dt;

            if ((b.Class == BodyClass.Sub || b.Class == BodyClass.Debris) && closestAttractor >= 0)
            {
                ref readonly var domAt = ref Attractors[closestAttractor];
                float innerR = domAt.HorizonRadius * 1.15f;
                float outerR = MathF.Max(domAt.HorizonRadius * 3.2f, domAt.InfluenceRadius * 0.45f);
                if (closestDist >= innerR && closestDist <= outerR && b.MassResistance <= domAt.PullThreshold)
                {
                    b.OrbitState = 1;
                    b.Anchor = closestAttractor;
                }
                else if (closestDist > outerR * 1.25f)
                {
                    b.OrbitState = 0;
                    b.Anchor = -1;
                }

                float dampThreshold = domAt.InfluenceRadius * 0.65f;
                if (closestDist < dampThreshold && closestDistSq > 1e-6f)
                {
                    Vector2 vRel = v - domAt.Velocity;
                    float vRadial = Vector2.Dot(vRel, closestRhat);
                    Vector2 vRadVec = closestRhat * vRadial;
                    Vector2 vTanVec = vRel - vRadVec;
                    float vTanSpeed = vTanVec.Length();

                    float dampFactor = Math.Clamp(1f - (closestDist / dampThreshold), 0f, 1f);
                    float tanDamp = MathF.Max(0f, 1f - (1.8f + 3.2f * dampFactor) * Dt);
                    float bledSpeed = vTanSpeed * (1f - tanDamp);
                    vTanVec *= tanDamp;

                    float redirect = bledSpeed * (0.45f + 0.40f * dampFactor);
                    if (vRadial < 0f) vRadial *= MathF.Max(0f, 1f - 4.0f * Dt);
                    vRadial += redirect;

                    v = domAt.Velocity + closestRhat * vRadial + vTanVec;
                }
            }

            float sp = v.LengthSquared();
            if (sp > MaxSpeed * MaxSpeed) v *= MaxSpeed / MathF.Sqrt(sp);
            Vector2 prevBodyPos = b.Position;
            b.Velocity = v;
            b.Position += v * Dt;
            Bounce(ref b, E);
            if (Topology != null && !Topology.Elevation.CanTraverseStep(prevBodyPos, b.Position, 4f, out var bCliffNormal, out var bClampedPos))
            {
                float vDotN = Vector2.Dot(b.Velocity, bCliffNormal);
                if (vDotN < 0f)
                {
                    b.Velocity -= 2f * vDotN * bCliffNormal;
                }
                b.Position = bClampedPos;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateHazardSiphonStrain(ref AttractableBody b, int na, bool applyPullVelocity)
    {
        if (b.VisualType == BioVisual.MitoticLeviathan || (TierIndex == 2 && b.VisualType == AbyssalVisual.AbyssalBehemoth))
            return;

        float strainGain = 0f;
        for (int a = 0; a < na; a++)
        {
            ref readonly var at = ref Attractors[a];
            if (at.Active == 0) continue;
            Vector2 toAt = at.Position - b.Position;
            float dSq = toAt.LengthSquared();
            float infR = at.InfluenceRadius;
            if (dSq > infR * infR || infR <= 1e-4f) continue;

            float dist = MathF.Sqrt(dSq);
            float falloff = Math.Clamp(1f - dist / infR, 0f, 1f);
            float effHorizon = MathF.Max(1.0f, at.HorizonRadius);
            float horizonSpan = MathF.Max(1.0f, infR * 0.75f - effHorizon);
            float horizonProx = Math.Clamp(1f - (dist - effHorizon) / horizonSpan, 0f, 1f);
            float pullRatio = Math.Clamp(at.PullThreshold / MathF.Max(0.5f, b.MassResistance), 0.15f, 2.5f);
            bool canPull = b.MassResistance <= at.PullThreshold;

            float gain = (0.55f * falloff + 1.45f * horizonProx * horizonProx) * (canPull ? MathF.Max(1.0f, pullRatio) : pullRatio * 0.65f);
            strainGain += gain;

            if (applyPullVelocity && canPull && dist > 1e-4f)
            {
                Vector2 rhat = toAt / dist;
                Vector2 that = new(-rhat.Y, rhat.X);
                float pullAccel = (85f * falloff + 140f * horizonProx) * MathF.Min(1.6f, pullRatio);
                b.Velocity += (rhat * pullAccel + that * (35f * falloff)) * Dt;
            }
        }

        if (strainGain > 0f)
        {
            b.Strain = Math.Clamp(b.Strain + strainGain * Dt, 0f, 1.5f);
        }
        else if (b.Strain > 0f)
        {
            b.Strain = MathF.Max(0f, b.Strain - 1.2f * Dt);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Bounce(ref AttractableBody b, float e)
    {
        if (b.Position.X > e) { b.Position.X = e; b.Velocity.X = -b.Velocity.X; }
        else if (b.Position.X < -e) { b.Position.X = -e; b.Velocity.X = -b.Velocity.X; }
        if (b.Position.Y > e) { b.Position.Y = e; b.Velocity.Y = -b.Velocity.Y; }
        else if (b.Position.Y < -e) { b.Position.Y = -e; b.Velocity.Y = -b.Velocity.Y; }
    }

    public static float HazardRadius(float mass) => 1.5f * MathF.Sqrt(mass);

    /// <summary>Deterministic consumption: attractors in index order, candidates ascending by body index.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void ResolveHorizons()
    {
        for (int a = 0; a < AttractorCount; a++)
        {
            Attractors[a].OrbitCount = 0;
        }
        const float E = ScaleTiers.WorldExtent;
        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0) continue;
            if (b.Class == BodyClass.Tethered && b.Anchor >= 0 && b.Anchor < BodyCount && Bodies[b.Anchor].Alive != 0 && (!IsStaticWallChainVisual(b.VisualType) || b.Anchor == 0))
            {
                ref readonly var anchor = ref Bodies[b.Anchor];
                b.Position += anchor.Velocity * Dt;
                Vector2 toAnchor = anchor.Position - b.Position;
                float anchorDist = toAnchor.Length();
                if (anchorDist > 120f)
                {
                    b.Position += (toAnchor / anchorDist) * ((anchorDist - 120f) * 0.1f);
                }
                Bounce(ref b, E);
            }
            if (b.OrbitState == 1 && (uint)b.Anchor < (uint)AttractorCount)
            {
                Attractors[b.Anchor].OrbitCount++;
            }
        }

        // Resolve ballistic projectile collisions against TerrainWallSegments and Hazard / Apex bodies
        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0 || (b.Class != BodyClass.Ballistic && b.OrbitState != 2))
            {
                _ballisticOriginSet[bi] = 0;
                continue;
            }
            Vector2 stepDelta = b.Velocity * Dt;
            float stepLenSq = stepDelta.LengthSquared();
            Vector2 prevPos = b.Position - stepDelta;

            if (Topology != null)
            {
                if (_ballisticOriginSet[bi] == 0 || Vector2.DistanceSquared(prevPos, _ballisticLastPos[bi]) > 16f)
                {
                    _ballisticOriginSet[bi] = 1;
                    _ballisticOriginHeight[bi] = Topology.Elevation.SampleHeight(prevPos);
                }
                float sampleHeightAtOrigin = _ballisticOriginHeight[bi];
                int cellIdx = Topology.Elevation.CellIndex(b.Position);
                if (Topology.Elevation.HeightField[cellIdx] > sampleHeightAtOrigin + 6f)
                {
                    Vector2 cliffNormal = Topology.Elevation.CliffNormalField[cellIdx];
                    if (cliffNormal.LengthSquared() < 1e-4f)
                    {
                        int prevIdx = Topology.Elevation.CellIndex(prevPos);
                        cliffNormal = Topology.Elevation.CliffNormalField[prevIdx];
                    }
                    if (cliffNormal.LengthSquared() < 1e-4f)
                    {
                        Vector2 diff = prevPos - b.Position;
                        cliffNormal = diff.LengthSquared() > 1e-6f ? Vector2.Normalize(diff) : -Vector2.Normalize(b.Velocity);
                    }
                    else if (Vector2.Dot(b.Velocity, cliffNormal) > 0f)
                    {
                        cliffNormal = -cliffNormal;
                    }

                    if (Vector2.Dot(b.Velocity, cliffNormal) < 0f)
                    {
                        b.Velocity -= 2f * Vector2.Dot(b.Velocity, cliffNormal) * cliffNormal;
                    }
                    b.Position = prevPos + cliffNormal * 1.5f;
                    prevPos = b.Position;
                    stepDelta = b.Velocity * Dt;
                    stepLenSq = stepDelta.LengthSquared();
                }
            }
            _ballisticLastPos[bi] = b.Position;

            for (int w = 0; w < WallCount; w++)
            {
                ref var wall = ref Walls[w];
                if (wall.Broken != 0 || wall.Kind == WallKind.SemiPermeableGate) continue;

                Vector2 ab = wall.End - wall.Start;
                float abLenSq = ab.LengthSquared();
                if (abLenSq < 1e-4f) continue;

                float hitR = MathF.Max(8f, wall.Thickness * 0.5f + 4f);
                float hitRSq = hitR * hitR;

                float tw = Math.Clamp(Vector2.Dot(b.Position - wall.Start, ab) / abLenSq, 0f, 1f);
                Vector2 closestOnWall = wall.Start + ab * tw;
                float dSq = Vector2.DistanceSquared(b.Position, closestOnWall);

                bool hit = dSq <= hitRSq || SegmentsIntersect(prevPos, b.Position, wall.Start, wall.End);
                if (!hit && stepLenSq > 1e-4f)
                {
                    float tr = Math.Clamp(Vector2.Dot(closestOnWall - prevPos, stepDelta) / stepLenSq, 0f, 1f);
                    Vector2 closestOnRay = prevPos + stepDelta * tr;
                    tw = Math.Clamp(Vector2.Dot(closestOnRay - wall.Start, ab) / abLenSq, 0f, 1f);
                    closestOnWall = wall.Start + ab * tw;
                    if (Vector2.DistanceSquared(closestOnRay, closestOnWall) <= hitRSq) hit = true;
                }

                if (hit)
                {
                    if (wall.Kind == WallKind.DestructibleCrust)
                    {
                        wall.Strain += b.Mass * 12f;
                        int owner = (uint)b.Anchor < (uint)AttractorCount ? b.Anchor : 0;
                        if (wall.Strain >= wall.BreakThreshold)
                        {
                            ShatterWall(w, ref wall, owner);
                        }
                        b.Alive = 0;
                        b.OrbitState = 0;
                        if (_freeCount < _free.Length) _free[_freeCount++] = bi;
                        break;
                    }
                    else if (wall.Kind == WallKind.SolidBasalt || wall.Kind == WallKind.ReflectiveCrystal)
                    {
                        Vector2 wallNormal = Vector2.Normalize(new Vector2(-ab.Y, ab.X));
                        if (Vector2.Dot(prevPos - closestOnWall, wallNormal) < 0f) wallNormal = -wallNormal;
                        if (Vector2.Dot(b.Velocity, wallNormal) < 0f)
                        {
                            b.Velocity -= 2f * Vector2.Dot(b.Velocity, wallNormal) * wallNormal;
                        }
                        b.Position = closestOnWall + wallNormal * (hitR + 1f);
                        prevPos = b.Position;
                        stepDelta = b.Velocity * Dt;
                        stepLenSq = stepDelta.LengthSquared();
                        break;
                    }
                }
            }
            if (b.Alive == 0) continue;

            int n = Grid.Query(b.Position, 36f, _query);

            for (int k = 0; k < n; k++)
            {
                int hj = _query[k];
                if (hj == bi) continue;
                ref var hz = ref Bodies[hj];
                if (hz.Alive == 0 || (hz.Class != BodyClass.Hazard && hz.Class != BodyClass.Apex)) continue;

                float hitR = HazardRadius(hz.Mass) + 10f;
                float hitRSq = hitR * hitR;
                float dSq = Vector2.DistanceSquared(b.Position, hz.Position);
                if (dSq > hitRSq && stepLenSq > 1e-4f)
                {
                    float t = Math.Clamp(Vector2.Dot(hz.Position - prevPos, stepDelta) / stepLenSq, 0f, 1f);
                    Vector2 closest = prevPos + stepDelta * t;
                    dSq = Vector2.DistanceSquared(closest, hz.Position);
                }

                if (dSq <= hitRSq)
                {
                    int owner = (uint)b.Anchor < (uint)AttractorCount ? b.Anchor : 0;
                    if (hz.ArmorPlates > 0)
                    {
                        hz.ArmorPlates--;
                        hz.MassResistance *= 0.65f;
                        Emit(PhysEventKind.ArmorStripped, owner, hj, hz.EntityId, hz.Class, hz.VisualType, hz.Mass);
                    }
                    float vLen = b.Velocity.Length();
                    if (vLen > 1e-4f)
                    {
                        hz.Velocity += (b.Velocity / vLen) * 95f;
                    }
                    b.Alive = 0;
                    b.OrbitState = 0;
                    if (_freeCount < _free.Length) _free[_freeCount++] = bi;
                    Emit(PhysEventKind.BallisticHit, owner, hj, hz.EntityId, hz.Class, hz.VisualType, hz.Mass);
                    break;
                }
            }
        }

        // Mitotic Leviathan tidal strain and binary cleavage check across influence radii
        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0 || b.VisualType != BioVisual.MitoticLeviathan) continue;
            bool inAnyInfluence = false;
            for (int a = 0; a < AttractorCount; a++)
            {
                ref readonly var at = ref Attractors[a];
                if (at.Active == 0) continue;
                float dSq = Vector2.DistanceSquared(b.Position, at.Position);
                if (dSq <= at.InfluenceRadius * at.InfluenceRadius)
                {
                    inAnyInfluence = true;
                    float elevAtten = 1.0f;
                    if (Topology != null)
                    {
                        float dh = MathF.Abs(Topology.Elevation.SampleHeight(at.Position) - Topology.Elevation.SampleHeight(b.Position));
                        if (dh > 8f)
                        {
                            float ex = dh - 8f;
                            elevAtten = 1f / (1f + 0.18f * ex * ex);
                        }
                    }
                    float dist = MathF.Sqrt(dSq);
                    float proxBoost = 1f + 0.5f * Math.Clamp(1f - dist / MathF.Max(1f, at.InfluenceRadius), 0f, 1f);
                    b.Strain = Math.Clamp(b.Strain + (at.PullThreshold / MathF.Max(1e-4f, b.MassResistance)) * 0.45f * proxBoost * elevAtten * Dt, 0f, 1.5f);
                    if (b.Strain >= 0.5f)
                    {
                        CleaveMitoticLeviathan(bi, ref b);
                        break;
                    }
                }
                // Soft elongated pseudopodia engulfment pull reaching toward weaker singularities ("Flee & Out-Orbit" hazard)
                else if (Tick > 60 && dSq > 95f * 95f && dSq <= 250f * 250f && at.PullThreshold < b.MassResistance && b.Strain < 0.01f && at.Velocity.LengthSquared() > 1f)
                {
                    float dist = MathF.Sqrt(dSq);
                    float reachFactor = 1f - (dist - 95f) / 155f;
                    Vector2 toLeviathan = (b.Position - at.Position) / dist;
                    ref var mutAt = ref Attractors[a];
                    mutAt.Velocity += toLeviathan * (18f * reachFactor * Dt);
                }
            }
            if (!inAnyInfluence && b.VisualType == BioVisual.MitoticLeviathan && b.Strain > 0f)
            {
                b.Strain = MathF.Max(0f, b.Strain - 0.6f * Dt);
            }
        }

        // Abyssal Behemoth & Containment Drone handling
        if (TierIndex == 2)
        {
            for (int bi = 0; bi < BodyCount; bi++)
            {
                ref var b = ref Bodies[bi];
                if (b.Alive == 0) continue;

                if (b.VisualType == AbyssalVisual.AbyssalBehemoth)
                {
                    if (b.Strain >= 0.5f)
                    {
                        b.VisualType = AbyssalVisual.ContainmentDrone;
                        b.Mass = 45f;
                        b.MassResistance = 65f;
                        b.Strain = 0f;
                    }
                    else
                    {
                        for (int a = 0; a < AttractorCount; a++)
                        {
                            ref readonly var at = ref Attractors[a];
                            if (at.Active == 0) continue;
                            float dSq = Vector2.DistanceSquared(b.Position, at.Position);
                            if (dSq <= at.InfluenceRadius * at.InfluenceRadius)
                            {
                                b.Strain += (at.PullThreshold / MathF.Max(1e-4f, b.MassResistance)) * 0.40f * Dt;
                                if (b.Strain >= 0.5f)
                                {
                                    b.VisualType = AbyssalVisual.ContainmentDrone;
                                    b.Mass = 45f;
                                    b.MassResistance = 65f;
                                    b.Strain = 0f;
                                    break;
                                }
                            }
                        }
                    }

                    if ((Tick + 1) % 180 == 0)
                    {
                        for (int i = 0; i < BodyCount; i++)
                        {
                            if (i == bi || Bodies[i].Alive == 0) continue;
                            Vector2 diff = Bodies[i].Position - b.Position;
                            float dSq = diff.LengthSquared();
                            if (dSq <= 250f * 250f && dSq > 1e-4f)
                            {
                                float dist = MathF.Sqrt(dSq);
                                float falloff = 1f - dist / 250f;
                                Bodies[i].Velocity += (diff / dist) * (falloff * 85f);
                            }
                        }
                        for (int a = 0; a < AttractorCount; a++)
                        {
                            ref var at = ref Attractors[a];
                            if (at.Active == 0) continue;
                            Vector2 diff = at.Position - b.Position;
                            float dSq = diff.LengthSquared();
                            if (dSq <= 250f * 250f && dSq > 1e-4f)
                            {
                                float dist = MathF.Sqrt(dSq);
                                float falloff = 1f - dist / 250f;
                                at.Velocity += (diff / dist) * (falloff * 60f);
                            }
                        }
                    }
                }
                else if (b.VisualType == AbyssalVisual.ContainmentDrone)
                {
                    for (int a = 0; a < AttractorCount; a++)
                    {
                        ref var at = ref Attractors[a];
                        if (at.Active == 0) continue;
                        Vector2 toDrone = b.Position - at.Position;
                        float dSq = toDrone.LengthSquared();
                        if (dSq <= 300f * 300f && dSq > 1e-4f)
                        {
                            float dist = MathF.Sqrt(dSq);
                            float falloff = 1f - dist / 300f;
                            at.Velocity += (toDrone / dist) * (falloff * 40f * Dt);
                            at.Velocity *= MathF.Max(0f, 1f - 0.04f * falloff);
                        }
                    }
                }
            }
        }

        // Phase 3 Containment Escalation Director (single-threaded, zero-allocation)
        int leaderIdx = -1;
        float maxProgress = 0f;
        for (int a = 0; a < AttractorCount; a++)
        {
            ref readonly var at = ref Attractors[a];
            if (at.Active == 0) continue;
            float p = ScaleRebaser.ProgressInTier(TierIndex, at.Log10Mass);
            if (p > maxProgress) { maxProgress = p; leaderIdx = a; }
        }
        if (leaderIdx >= 0)
        {
            ref readonly var leader = ref Attractors[leaderIdx];
            if (maxProgress >= 0.35f && Tick % 90 == 0)
            {
                int dispatched = 0;
                const float interceptSq = 450f * 450f;
                for (int bi = 0; bi < BodyCount && dispatched < 2; bi++)
                {
                    ref var hz = ref Bodies[bi];
                    if (hz.Alive == 0 || hz.Class != BodyClass.Hazard || hz.MassResistance <= leader.PullThreshold) continue;
                    Vector2 toLeader = leader.Position - hz.Position;
                    float dSq = toLeader.LengthSquared();
                    if (dSq > 100f && dSq <= interceptSq)
                    {
                        float dist = MathF.Sqrt(dSq);
                        hz.Velocity = Vector2.Lerp(hz.Velocity, (toLeader / dist) * (35f + 25f * maxProgress), 0.35f);
                        dispatched++;
                    }
                }
            }
            if (maxProgress >= 0.75f && TierIndex <= 4 && Tick % 30 == 0)
            {
                for (int bi = 0; bi < BodyCount; bi++)
                {
                    ref var apex = ref Bodies[bi];
                    if (apex.Alive == 0 || apex.Class != BodyClass.Apex || apex.MassResistance <= leader.PullThreshold) continue;
                    Vector2 toLeader = leader.Position - apex.Position;
                    float dSq = toLeader.LengthSquared();
                    if (dSq > 100f)
                    {
                        float dist = MathF.Sqrt(dSq);
                        apex.Velocity = Vector2.Lerp(apex.Velocity, (toLeader / dist) * (38f + 22f * TierIndex), 0.25f);
                    }
                }
            }
        }

        for (int a = 0; a < AttractorCount; a++)
        {
            ref var at = ref Attractors[a];
            if (at.Active == 0) continue;

            // Active 3-tag Keystones (Spin strips orbiting armor; Gravity emits radial White Hole shockwave)
            if ((at.SynergyFlags & (1 << 1)) != 0 && Tick % 15 == 0)
            {
                int sn = Grid.Query(at.Position, at.HorizonRadius * 3.5f, _query);
                for (int sk = 0; sk < sn; sk++)
                {
                    int sbi = _query[sk];
                    ref var sb = ref Bodies[sbi];
                    if (sb.Alive != 0 && sb.OrbitState == 1 && sb.Anchor == a && sb.ArmorPlates > 0)
                    {
                        sb.ArmorPlates--;
                        sb.MassResistance *= 0.85f;
                        Emit(PhysEventKind.ArmorStripped, a, sbi, sb.EntityId, sb.Class, sb.VisualType, sb.Mass);
                    }
                }
            }
            if ((at.SynergyFlags & (1 << 0)) != 0 && Tick > 0 && Tick % 240 == 0 && at.OrbitCount >= 6)
            {
                int gn = Grid.Query(at.Position, at.InfluenceRadius, _query);
                for (int gk = 0; gk < gn; gk++)
                {
                    int gbi = _query[gk];
                    ref var gb = ref Bodies[gbi];
                    if (gb.Alive == 0) continue;
                    Vector2 diff = gb.Position - at.Position;
                    float gdSq = diff.LengthSquared();
                    if (gdSq < 1e-4f) continue;
                    Vector2 dir = diff / MathF.Sqrt(gdSq);
                    if (gb.Class == BodyClass.Hazard || gb.Class == BodyClass.Apex)
                    {
                        if (gb.MassResistance > at.PullThreshold) gb.Velocity += dir * 55f;
                    }
                    else if (gb.MassResistance <= at.PullThreshold)
                    {
                        gb.Velocity -= dir * 45f;
                    }
                }
            }

            float queryR = MathF.Max(at.HorizonRadius + 40f, at.HorizonRadius * 2.5f + 4f);
            int n = Grid.Query(at.Position, queryR, _query);
            float hSq = at.HorizonRadius * at.HorizonRadius;
            float viralRadiusSq = (at.HorizonRadius * 2.5f) * (at.HorizonRadius * 2.5f);
            for (int k = 0; k < n; k++)
            {
                int bi = _query[k];
                ref var b = ref Bodies[bi];
                if (b.Alive == 0) continue;
                float dSq = (b.Position - at.Position).LengthSquared();
                if (b.Class == BodyClass.Hazard || b.Class == BodyClass.Apex)
                {
                    if (b.MassResistance <= at.PullThreshold)
                    {
                        if (dSq <= hSq && b.VisualType != BioVisual.MitoticLeviathan && (TierIndex != 2 || b.VisualType != AbyssalVisual.AbyssalBehemoth)) Consume(a, ref at, bi, ref b);
                    }
                    else
                    {
                        if (b.VisualType == BioVisual.ViralCapsid && dSq <= viralRadiusSq)
                        {
                            at.DarkEssence = Math.Max(0.0, at.DarkEssence - 0.15);
                            at.Velocity *= MathF.Max(0f, 1f - 2.5f * Dt);
                        }

                        if (b.VisualType != BioVisual.MitoticLeviathan)
                        {
                            float hr = (b.Class == BodyClass.Apex ? 1.5f : 1f) * HazardRadius(b.Mass);
                            float rr = at.HorizonRadius + hr;
                            if (dSq <= rr * rr && at.InvulnTicks == 0) ShedHit(a, ref at, bi, ref b);
                        }
                    }
                }
                else if (b.MassResistance <= at.PullThreshold)
                {
                    bool inHorizon = dSq <= hSq;
                    if (!inHorizon && (b.Class == BodyClass.Sub || b.Class == BodyClass.Debris))
                    {
                        // Fast-moving swept segment check to prevent tunneling past the core
                        Vector2 stepDelta = b.Velocity * Dt;
                        float stepLenSq = stepDelta.LengthSquared();
                        if (stepLenSq > 1e-4f)
                        {
                            Vector2 prevPos = b.Position - stepDelta;
                            Vector2 toAttractor = at.Position - prevPos;
                            float t = Math.Clamp(Vector2.Dot(toAttractor, stepDelta) / stepLenSq, 0f, 1f);
                            Vector2 closest = prevPos + stepDelta * t;
                            if ((closest - at.Position).LengthSquared() <= hSq)
                            {
                                inHorizon = true;
                            }
                        }
                    }

                    if (inHorizon)
                    {
                        Consume(a, ref at, bi, ref b);
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void CleaveMitoticLeviathan(int bi, ref AttractableBody b)
    {
        _cleaveTick = Tick + 1;
        Vector2 center = b.Position;
        Vector2 baseVel = b.Velocity;
        b.VisualType = BioVisual.MitoticDaughter;
        b.Mass = 25f;
        b.MassResistance = 42f;
        b.Strain = 0f;
        b.Anchor = -1;
        b.OrbitState = 0;
        b.ArmorPlates = 3;
        b.Position = center + new Vector2(-28f, 0f);

        int slot = _freeCount > 0 ? _free[--_freeCount] : (BodyCount < Bodies.Length ? BodyCount++ : -1);
        if (slot >= 0)
        {
            Bodies[slot] = new AttractableBody
            {
                Position = center + new Vector2(28f, 0f),
                Velocity = baseVel,
                MassResistance = 42f,
                Mass = 25f,
                Strain = 0f,
                Anchor = bi,
                OrbitState = 0,
                ArmorPlates = 3,
                EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (int)(0x900000 + slot)),
                VisualType = BioVisual.MitoticDaughter,
                Class = BodyClass.Apex,
                Alive = 1,
            };
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Consume(int a, ref Attractor at, int bi, ref AttractableBody b, float comboMult = 1.0f)
    {
        if (Topology != null)
        {
            float dh = MathF.Abs(Topology.Elevation.SampleHeight(at.Position) - Topology.Elevation.SampleHeight(b.Position));
            if (dh > MathF.Max(10f, at.HorizonRadius * 0.65f))
                return;
        }
        if (b.OrbitState == 1 && (uint)b.Anchor < (uint)AttractorCount && Attractors[b.Anchor].OrbitCount > 0)
        {
            Attractors[b.Anchor].OrbitCount--;
        }
        b.Alive = 0;
        b.OrbitState = 0;
        if (b.VisualType == BioVisual.LipidMembrane)
        {
            WeakenLipidNeighbors(bi);
        }
        float r = ScaleRebaser.RadiusFor(TierIndex, at.Log10Mass);
        float p = Math.Clamp(ScaleRebaser.ProgressInTier(TierIndex, at.Log10Mass), 0f, 1f);
        float pExcess = MathF.Max(0f, p - 0.15f);
        float progressTaper = 1f / (1f + 1.6f * pExcess * pExcess + 0.5f * pExcess);
        float taper = MathF.Max(0.5f, 1f - 0.05f * (r - 1f));
        float tierTaper = 1f / (1f + 0.22f * (TierIndex - 1));
        float effectiveRelMass = (b.Class == BodyClass.Sub || b.Class == BodyClass.Debris) ? b.Mass : MathF.Min(b.Mass, 18f);
        at.Log10Mass += effectiveRelMass * MassGainPerRel * at.GainMultiplier * taper * tierTaper * progressTaper * comboMult;
        float essenceMult = b.VisualType == BioVisual.Lysosome ? 2.5f : 1.0f;
        bool hasEcoKeystone = (at.SynergyFlags & (1 << 3)) != 0;
        if (hasEcoKeystone) essenceMult *= 1.15f;
        at.DarkEssence += b.Mass * EssencePerRel * essenceMult;
        if (hasEcoKeystone && (b.Class == BodyClass.Hazard || b.Class == BodyClass.Apex || b.Class == BodyClass.Tethered))
        {
            float dropMass = MathF.Max(0.15f, effectiveRelMass * 0.08f);
            for (int d = 0; d < 2; d++)
            {
                int slot = _freeCount > 0 ? _free[--_freeCount] : (BodyCount < Bodies.Length ? BodyCount++ : -1);
                if (slot < 0) break;
                float ang = _rng.Range(0f, MathF.Tau);
                var dir = new Vector2(DetMath.Cos(ang), DetMath.Sin(ang));
                Bodies[slot] = new AttractableBody
                {
                    Position = b.Position + dir * MathF.Max(6f, at.HorizonRadius * 1.2f),
                    Velocity = dir * _rng.Range(35f, 80f),
                    MassResistance = 0.2f,
                    Mass = dropMass,
                    Anchor = -1,
                    EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (int)(0x850000 + slot)),
                    VisualType = 9,
                    Alive = 1,
                    Class = BodyClass.Debris,
                };
            }
        }
        if (_freeCount < _free.Length) _free[_freeCount++] = bi;
        Emit(PhysEventKind.Consumed, a, bi, b.EntityId, b.Class, b.VisualType, b.Mass);
    }

    /// <summary>Mass Shedding: strips outer accretion mass as collectible debris; knocks the attractor away.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void ShedHit(int a, ref Attractor at, int bi, ref AttractableBody hz)
    {
        if (at.PhaseParryTicks > 0)
        {
            at.PhaseParryTicks = 0;
            at.InvulnTicks = 30;
            if (hz.ArmorPlates > 0)
            {
                hz.ArmorPlates--;
                hz.MassResistance *= 0.65f;
                Emit(PhysEventKind.ArmorStripped, a, bi, hz.EntityId, hz.Class, hz.VisualType, hz.Mass);
            }
            return;
        }
        double baseShed = hz.VisualType == BioVisual.Lysosome ? ShedDecades * 1.25 : ShedDecades;
        double loss = baseShed * (1.0 - at.ShedResist);
        at.Log10Mass -= loss;
        at.InvulnTicks = ShedInvulnTicks;
        Vector2 away = at.Position - hz.Position;
        float len = away.Length();
        away = len > 1e-4f ? away / len : new Vector2(1, 0);
        float knockback = (at.SynergyFlags & (1 << 4)) != 0 ? 55f : 120f;
        at.Velocity += away * knockback;
        if (hz.VisualType == BioVisual.Lysosome || hz.VisualType == BioVisual.ViralCapsid)
        {
            hz.Alive = 0;
            if (_freeCount < _free.Length) _free[_freeCount++] = bi;
        }
        float debrisMass = (float)(loss / MassGainPerRel) * ShedRecoveryRatio / DebrisPerShed;
        for (int i = 0; i < DebrisPerShed; i++)
        {
            int slot = _freeCount > 0 ? _free[--_freeCount] : (BodyCount < Bodies.Length ? BodyCount++ : -1);
            if (slot < 0) break;
            float ang = _rng.Range(0f, MathF.Tau), sp = _rng.Range(40f, 140f);
            var dir = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
            Bodies[slot] = new AttractableBody
            {
                Position = at.Position + dir * (at.HorizonRadius * 1.5f), Velocity = dir * sp, MassResistance = 0.2f,
                Mass = debrisMass, Anchor = -1, EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (int)(0x800000 + slot)),
                VisualType = 9, Alive = 1, Class = BodyClass.Debris,
            };
        }
        Emit(PhysEventKind.ShedHit, a, bi, hz.EntityId, hz.Class, hz.VisualType, hz.Mass);
    }

    /// <summary>Strips Hyper-Mass chunks from an attractor (Hawking Instability bounty / PvP hits).</summary>
    public void ShedFrom(int a, double decades, int debrisCount)
    {
        if ((uint)a >= (uint)AttractorCount || decades <= 0 || !double.IsFinite(decades)) return;
        ref var at = ref Attractors[a];
        at.Log10Mass -= decades;
        float debrisMass = (float)(decades / MassGainPerRel) * 0.8f / Math.Max(1, debrisCount);
        for (int i = 0; i < debrisCount; i++)
        {
            int slot = _freeCount > 0 ? _free[--_freeCount] : (BodyCount < Bodies.Length ? BodyCount++ : -1);
            if (slot < 0) break;
            float ang = _rng.Range(0f, MathF.Tau), sp = _rng.Range(40f, 140f);
            var dir = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
            Bodies[slot] = new AttractableBody
            {
                Position = at.Position + dir * (at.HorizonRadius * 1.5f), Velocity = dir * sp, MassResistance = 0.2f,
                Mass = debrisMass, Anchor = -1, EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (int)(0x800000 + slot)),
                VisualType = 10, Alive = 1, Class = BodyClass.Debris,
            };
        }
    }

    public void TranslateOrbitRingAndShearWake(int attractorIdx, Vector2 oldPos, Vector2 newPos)
    {
        if ((uint)attractorIdx >= (uint)AttractorCount) return;
        if (Topology != null)
        {
            var oldBand = Topology.Elevation.GetBand(oldPos, out _);
            var newBand = Topology.Elevation.GetBand(newPos, out var newFlags);
            if ((newFlags & CellWalkFlags.Walkable) == 0 || Math.Abs((int)newBand - (int)oldBand) > 1)
            {
                Attractors[attractorIdx].Position = oldPos;
                return;
            }
            Attractors[attractorIdx].Position = newPos;
        }
        Vector2 delta = newPos - oldPos;
        Vector2 seg = delta;
        float segLenSq = seg.LengthSquared();
        bool hasMobKeystone = (Attractors[attractorIdx].SynergyFlags & (1 << 2)) != 0;
        float shearRadius = hasMobKeystone ? 96f : 48f;
        float shearRadiusSq = shearRadius * shearRadius;
        const float E = ScaleTiers.WorldExtent;

        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0) continue;

            if (b.OrbitState == 1 && b.Anchor == attractorIdx)
            {
                b.Position = Vector2.Clamp(b.Position + delta, new Vector2(-E), new Vector2(E));
                continue;
            }

            if (b.Class == BodyClass.Tethered)
            {
                float t = segLenSq > 1e-4f ? Math.Clamp(Vector2.Dot(b.Position - oldPos, seg) / segLenSq, 0f, 1f) : 0f;
                Vector2 closest = oldPos + seg * t;
                if (Vector2.DistanceSquared(b.Position, closest) <= shearRadiusSq)
                {
                    b.Class = BodyClass.Sub;
                    b.Strain = -1f;
                }
            }
            else if (hasMobKeystone && (b.Class == BodyClass.Sub || b.Class == BodyClass.Debris))
            {
                float t = segLenSq > 1e-4f ? Math.Clamp(Vector2.Dot(b.Position - oldPos, seg) / segLenSq, 0f, 1f) : 0f;
                Vector2 closest = oldPos + seg * t;
                if (Vector2.DistanceSquared(b.Position, closest) <= shearRadiusSq)
                {
                    b.Position = Vector2.Lerp(b.Position, newPos, 0.35f);
                }
            }
        }
    }

    public int CollapseOrbitRing(int attractorIdx, out float shockImpulse)
    {
        shockImpulse = 0f;
        if ((uint)attractorIdx >= (uint)AttractorCount) return 0;
        ref var at = ref Attractors[attractorIdx];
        float collapseRSq = (at.HorizonRadius * 3.2f) * (at.HorizonRadius * 3.2f);
        float shockRSq = (at.HorizonRadius * 3.5f) * (at.HorizonRadius * 3.5f);

        int count = 0;
        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref readonly var b = ref Bodies[bi];
            if (b.Alive == 0 || (b.Class != BodyClass.Sub && b.Class != BodyClass.Debris)) continue;
            bool inRing = (b.OrbitState == 1 && b.Anchor == attractorIdx) ||
                          (b.MassResistance <= at.PullThreshold && Vector2.DistanceSquared(b.Position, at.Position) <= collapseRSq);
            if (inRing) count++;
        }

        if (count > 0)
        {
            float comboMult = 1.0f + 0.06f * Math.Min(count, 15);
            for (int bi = 0; bi < BodyCount; bi++)
            {
                ref var b = ref Bodies[bi];
                if (b.Alive == 0 || (b.Class != BodyClass.Sub && b.Class != BodyClass.Debris)) continue;
                bool inRing = (b.OrbitState == 1 && b.Anchor == attractorIdx) ||
                              (b.MassResistance <= at.PullThreshold && Vector2.DistanceSquared(b.Position, at.Position) <= collapseRSq);
                if (inRing)
                {
                    Consume(attractorIdx, ref at, bi, ref b, comboMult);
                }
            }
            shockImpulse = 180f;
        }

        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0) continue;
            Vector2 away = b.Position - at.Position;
            float dSq = away.LengthSquared();
            if (dSq > shockRSq || dSq < 1e-6f) continue;

            if (b.Class == BodyClass.Hazard || b.Class == BodyClass.Apex)
            {
                b.Velocity += (away / MathF.Sqrt(dSq)) * 180f;
            }
            else if (b.Class == BodyClass.Ballistic && b.Anchor != attractorIdx)
            {
                float speed = b.Velocity.Length();
                b.Velocity = (away / MathF.Sqrt(dSq)) * MathF.Max(speed, 400f);
                b.Anchor = attractorIdx;
            }
        }

        at.OrbitCount = 0;
        return count;
    }

    public int LaunchOrbitRing(int attractorIdx, Vector2 aimDir, float launchSpeed)
    {
        if ((uint)attractorIdx >= (uint)AttractorCount) return 0;
        ref var at = ref Attractors[attractorIdx];
        float aimLen = aimDir.Length();
        aimDir = aimLen > 1e-5f ? aimDir / aimLen : new Vector2(1, 0);

        int launched = 0;
        for (int bi = 0; bi < BodyCount && launched < 6; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0 || b.OrbitState != 1 || b.Anchor != attractorIdx) continue;
            float angle = SpreadAngleForIndex(launched);
            Vector2 spreadDir = RotateVec(aimDir, angle);
            b.Class = BodyClass.Ballistic;
            b.OrbitState = 2;
            b.Anchor = attractorIdx;
            b.Strain = 1.25f;
            b.Position = at.Position + spreadDir * (at.HorizonRadius + 6f);
            b.Velocity = spreadDir * launchSpeed;
            _ballisticOriginSet[bi] = 1;
            _ballisticOriginHeight[bi] = SampleElevation(at.Position);
            _ballisticLastPos[bi] = b.Position;
            if (at.OrbitCount > 0) at.OrbitCount--;
            launched++;
        }

        if (launched == 0)
        {
            for (int k = 0; k < 3; k++)
            {
                int slot = _freeCount > 0 ? _free[--_freeCount] : (BodyCount < Bodies.Length ? BodyCount++ : -1);
                if (slot < 0) break;
                float angle = SpreadAngleForIndex(k);
                Vector2 spreadDir = RotateVec(aimDir, angle);
                Vector2 spawnPos = at.Position + spreadDir * (at.HorizonRadius + 6f);
                _ballisticOriginSet[slot] = 1;
                _ballisticOriginHeight[slot] = SampleElevation(at.Position);
                _ballisticLastPos[slot] = spawnPos;
                Bodies[slot] = new AttractableBody
                {
                    Position = spawnPos,
                    Velocity = spreadDir * launchSpeed,
                    MassResistance = 0.2f,
                    Mass = 0.5f,
                    Strain = 1.25f,
                    Anchor = attractorIdx,
                    EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (int)(0x880000 + slot)),
                    VisualType = 9,
                    Class = BodyClass.Ballistic,
                    Alive = 1,
                    OrbitState = 2,
                    ArmorPlates = 0,
                };
                launched++;
            }
        }

        return launched;
    }

    public void StepQuasarLance(int attractorIdx, Vector2 aimDir, float damageMult)
    {
        if ((uint)attractorIdx >= (uint)AttractorCount) return;
        ref var at = ref Attractors[attractorIdx];
        float aimLen = aimDir.Length();
        aimDir = aimLen > 1e-5f ? aimDir / aimLen : new Vector2(1, 0);

        at.Velocity -= aimDir * (140f * Dt);

        const float length = 580f;
        float halfWidth = MathF.Max(28f, at.HorizonRadius * 1.8f);
        float coronaRadius = at.HorizonRadius * 2.5f + 24f;
        float coronaSq = coronaRadius * coronaRadius;
        Vector2 endPos = at.Position + aimDir * length;
        Vector2 seg = endPos - at.Position;
        float segLenSq = seg.LengthSquared();

        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0 || (b.Class != BodyClass.Hazard && b.Class != BodyClass.Apex)) continue;

            float dCoronaSq = Vector2.DistanceSquared(b.Position, at.Position);
            bool inside = dCoronaSq <= coronaSq;
            if (!inside && segLenSq > 1e-4f)
            {
                float t = Math.Clamp(Vector2.Dot(b.Position - at.Position, seg) / segLenSq, 0f, 1f);
                Vector2 closest = at.Position + seg * t;
                float hr = HazardRadius(b.Mass);
                float effW = halfWidth + hr;
                if (Vector2.DistanceSquared(b.Position, closest) <= effW * effW)
                {
                    inside = true;
                }
            }

            if (inside)
            {
                float effMult = MathF.Max(0.1f, damageMult);
                b.MassResistance = MathF.Max(0.2f, b.MassResistance * MathF.Max(0f, 1f - 2.2f * effMult * Dt));
                b.Strain += 1.2f * effMult * Dt;
                if (Tick % 15 == 0 && b.ArmorPlates > 0)
                {
                    b.ArmorPlates--;
                    Emit(PhysEventKind.ArmorStripped, attractorIdx, bi, b.EntityId, b.Class, b.VisualType, b.Mass);
                }
                if (dCoronaSq <= coronaSq && dCoronaSq > 1e-4f)
                {
                    Vector2 toAt = (at.Position - b.Position) / MathF.Sqrt(dCoronaSq);
                    b.Position += toAt * (80f * Dt);
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SpreadAngleForIndex(int idx) => idx switch
    {
        0 => 0f,
        1 => 0.04f,
        2 => -0.04f,
        3 => 0.08f,
        4 => -0.08f,
        _ => 0.06f,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 RotateVec(Vector2 v, float radians)
    {
        if (radians == 0f) return v;
        float c = MathF.Cos(radians), s = MathF.Sin(radians);
        return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }

    private void Emit(PhysEventKind k, int a, int bi, uint id, BodyClass c, byte visualType, float mass)
    {
        if (_eventsTick != Tick)
        {
            EventCount = 0;
            _eventsTick = Tick;
        }
        if (EventCount >= MaxEvents) return;
        Events[EventCount++] = new PhysEvent { Kind = k, AttractorIndex = a, BodyIndex = bi, EntityId = id, BodyClass = c, VisualType = visualType, Mass = mass };
    }

    /// <summary>Order-sensitive state hash (positions + alive flags) for determinism checks.</summary>
    public ulong StateHash()
    {
        ulong h = 1469598103934665603UL;
        for (int i = 0; i < BodyCount; i++)
        {
            ref var b = ref Bodies[i];
            h = (h ^ (ulong)BitConverter.SingleToUInt32Bits(b.Position.X)) * 1099511628211UL;
            h = (h ^ (ulong)BitConverter.SingleToUInt32Bits(b.Position.Y)) * 1099511628211UL;
            h = (h ^ b.Alive) * 1099511628211UL;
        }
        return h;
    }

    public void Dispose() => _latch.Dispose();
}
