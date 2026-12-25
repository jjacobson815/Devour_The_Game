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
    public const int MaxShearLines = 16;
    public const float ShearWidth = 28f;
    public const int MaxLensingWells = 8;
    public const int MaxAnnihilationPoints = 8;
    public const int TrailHistoryLen = 32;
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
    public readonly TidalShearSegment[] ShearLines = new TidalShearSegment[MaxShearLines];
    public int ShearLineCount;
    public readonly LensingWell[] LensingWells = new LensingWell[MaxLensingWells];
    public int LensingWellCount;
    public readonly AnnihilationPoint[] AnnihilationPoints = new AnnihilationPoint[MaxAnnihilationPoints];
    public int AnnihilationPointCount;
    public readonly Vector2[] OrbitalTrails = new Vector2[MaxAttractors * TrailHistoryLen];
    public readonly byte[] OrbitalTrailCounts = new byte[MaxAttractors];
    public readonly byte[] OrbitalTrailHeads = new byte[MaxAttractors];
    public readonly SpatialHashGrid Grid;
    // A real post-plate lash on the Area 2 boss contributes only to its current tick.
    private ulong _campaignLashTick = ulong.MaxValue;
    private int _campaignLashHits;
    public ulong Tick;
    public IntegratorMode Mode = IntegratorMode.Pooled;
    public readonly TerrainWallSegment[] Walls = new TerrainWallSegment[64];
    public int WallCount;
    public readonly EnvironmentalZone[] Zones = new EnvironmentalZone[32];
    public int ZoneCount;
    // Which zone last really took mass from each attractor, and when. For the HUD only: never read by the simulation, saved or sent.
    private readonly ulong[] _zoneStripTick = CreateNeverStripped();
    private readonly HazardZoneKind[] _zoneStripKind = new HazardZoneKind[MaxAttractors];
    public AbyssalTrenchMap? AbyssalMap { get; private set; }
    public OrbitalGridMap? OrbitalMap { get; private set; }
    public CellularStadiumMap? StadiumMap { get; private set; }
    /// <summary>Area 2 campaign state; null in Classic matches and in every other area.</summary>
    public AbyssalCampaign? Campaign { get; private set; }
    public OrbitalCampaign? Orbital { get; private set; }
    public BiomeTopology? Topology { get; private set; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SampleElevation(Vector2 pos) => Topology != null ? Topology.Elevation.SampleHeight(pos) : 0f;

    public void BindAbyssalMap(AbyssalTrenchMap map) => AbyssalMap = map;
    public void BindOrbitalMap(OrbitalGridMap map) => OrbitalMap = map;
    public void BindStadiumMap(CellularStadiumMap map) => StadiumMap = map;
    public void BindAbyssalCampaign(AbyssalCampaign campaign) => Campaign = campaign;
    public void BindOrbitalCampaign(OrbitalCampaign campaign) => Orbital = campaign;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector2 ClampToBounds(Vector2 pos)
    {
        if (StadiumMap != null)
        {
            Vector2 h = StadiumMap.HalfExtents;
            return Vector2.Clamp(pos, -h, h);
        }
        return Vector2.Clamp(pos, new Vector2(-ScaleTiers.WorldExtent), new Vector2(ScaleTiers.WorldExtent));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void BounceInBounds(ref AttractableBody b)
    {
        if (StadiumMap != null)
        {
            float ex = StadiumMap.HalfExtents.X;
            float ey = StadiumMap.HalfExtents.Y;
            if (b.Position.X > ex) { b.Position.X = ex; b.Velocity.X = -b.Velocity.X; }
            else if (b.Position.X < -ex) { b.Position.X = -ex; b.Velocity.X = -b.Velocity.X; }
            if (b.Position.Y > ey) { b.Position.Y = ey; b.Velocity.Y = -b.Velocity.Y; }
            else if (b.Position.Y < -ey) { b.Position.Y = -ey; b.Velocity.Y = -b.Velocity.Y; }
            return;
        }
        Bounce(ref b, ScaleTiers.WorldExtent);
    }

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
        if (OrbitalMap != null)
        {
            for (int br = 0; br < OrbitalMap.BarrierCount; br++)
            {
                ref var barrier = ref OrbitalMap.Barriers[br];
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

    /// <summary>Open the scripted Area 1 seal after the completed physics step.
    /// Keep all events already emitted by that step, including the final anchor's consumption.</summary>
    internal void OpenStadiumSealAfterStep(int wallIdx, int attractorIdx)
    {
        if (StadiumMap == null || (uint)wallIdx >= (uint)WallCount) return;
        ref var wall = ref Walls[wallIdx];
        if (wall.Broken != 0) return;
        wall.Broken = 1;
        Topology?.BreakWall(wallIdx);
        AppendEvent(PhysEventKind.WallShattered, attractorIdx, wallIdx, (uint)wallIdx,
            BodyClass.Tethered, (byte)wall.Kind, wall.BreakThreshold, (wall.Start + wall.End) * 0.5f, 0f);
    }

    /// <summary>Aegis Rail Conduit Core dash lance: shatters Tier 3 barriers, strains Apex targets, and magnetizes debris.</summary>
    public void TriggerAegisRailLance(Vector2 origin, Vector2 dir, float distance = 180f, float halfWidth = 55f, int attractorIdx = 0)
    {
        float dLen = dir.Length();
        Vector2 nDir = dLen > 1e-5f ? dir / dLen : Vector2.UnitX;
        Vector2 end = origin + nDir * distance;
        Vector2 ab = end - origin;
        float abLenSq = ab.LengthSquared();
        if (abLenSq <= 1e-4f) return;

        float wallRadiusSq = (halfWidth + 24f) * (halfWidth + 24f);
        for (int w = 0; w < WallCount; w++)
        {
            ref var wall = ref Walls[w];
            if (wall.Broken != 0 || wall.Kind != WallKind.DestructibleCrust) continue;
            Vector2 mid = (wall.Start + wall.End) * 0.5f;
            float t = Math.Clamp(Vector2.Dot(mid - origin, ab) / abLenSq, 0f, 1f);
            Vector2 close = origin + ab * t;
            if (Vector2.DistanceSquared(close, mid) <= wallRadiusSq)
            {
                ShatterWall(w, ref wall, attractorIdx);
            }
        }

        float bodyRadiusSq = halfWidth * halfWidth;
        float apexRadiusSq = (halfWidth + 24f) * (halfWidth + 24f);
        float pullRadiusSq = 90f * 90f;

        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0) continue;
            float t = Math.Clamp(Vector2.Dot(b.Position - origin, ab) / abLenSq, 0f, 1f);
            Vector2 close = origin + ab * t;
            float dSq = Vector2.DistanceSquared(b.Position, close);

            if (b.Class == BodyClass.Tethered && (b.VisualType == OrbitalVisual.TectonicPlateNode || b.VisualType == OrbitalVisual.MagneticPylon) && dSq <= bodyRadiusSq)
            {
                b.Class = BodyClass.Sub;
                b.MassResistance = 0.15f;
                b.Anchor = -1;
            }
            else if (b.Class == BodyClass.Apex && dSq <= apexRadiusSq)
            {
                b.Strain = Math.Clamp(b.Strain + 0.35f, 0f, 1.5f);
            }
            else if (b.Class == BodyClass.Sub && dSq <= pullRadiusSq)
            {
                Vector2 toOrigin = origin - b.Position;
                float lenSq = toOrigin.LengthSquared();
                if (lenSq > 1e-4f)
                {
                    b.Velocity += (toOrigin / MathF.Sqrt(lenSq)) * 95f;
                }
            }
        }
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
    private static bool SegmentsIntersectPoint(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out Vector2 intersection)
    {
        Vector2 r = b - a;
        Vector2 s = d - c;
        float rxs = r.X * s.Y - r.Y * s.X;
        if (MathF.Abs(rxs) < 1e-6f)
        {
            intersection = default;
            return false;
        }
        Vector2 cma = c - a;
        float t = (cma.X * s.Y - cma.Y * s.X) / rxs;
        float u = (cma.X * r.Y - cma.Y * r.X) / rxs;
        if (t >= 0f && t <= 1f && u >= 0f && u <= 1f)
        {
            intersection = a + r * t;
            return true;
        }
        intersection = default;
        return false;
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
    public bool IsBlockedBySolidBasalt(Vector2 a, Vector2 b)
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

    /// <summary>Allocation-free 8-step elevation occlusion check along segment ab.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsOccludedByElevation(Vector2 a, Vector2 b)
    {
        if (Topology == null) return false;
        Vector2 ab = b - a;
        float maxEndpointElev = MathF.Max(SampleElevation(a), SampleElevation(b)) + 6f;
        var grid = Topology.Elevation;
        for (int s = 1; s <= 8; s++)
        {
            Vector2 p = a + ab * ((s - 0.5f) * 0.125f);
            int cIdx = grid.CellIndex(p);
            if (grid.HeightField[cIdx] > maxEndpointElev)
                return true;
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
        if (IsOccludedByElevation(a, b))
            return false;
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
    private readonly TidalShearSegment[] _lashShearLines = new TidalShearSegment[MaxAttractors];
    private int _lashShearLineCount;
    private ulong _lashShearTick = ulong.MaxValue;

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

        // Initialize the latch's lazily allocated blocking-wait lock before simulation.
        // The count is still one and no worker can signal it, so this wait times out.
        _ = _latch.Wait(1);
    }

    public void LoadSpawn(SpawnEntity[] spawn)
    {
        ArgumentNullException.ThrowIfNull(spawn);
        BodyCount = Math.Min(spawn.Length, Math.Max(1, Bodies.Length - 16));
        _freeCount = 0;
        _cleaveTick = 0;
        _campaignLashTick = ulong.MaxValue;
        _campaignLashHits = 0;
        for (int i = 0; i < BodyCount; i++)
        {
            var s = spawn[i];
            Bodies[i] = new AttractableBody
            {
                Position = s.Position, Velocity = s.Velocity, MassResistance = s.MassResistance, Mass = s.RelativeMass,
                Anchor = s.AnchorIndex, EntityId = s.EntityId, VisualType = s.VisualType, Alive = 1,
                Class = (BodyClass)(byte)s.Class,
                OrbitState = 0,
                ArmorPlates = s.InitialArmorPlates ?? (byte)(s.Class == MatterClass.Apex ? 6 : (s.Class == MatterClass.Hazard || s.VisualType == BioVisual.BioticGenerator ? 2 : 0)),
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
        OrbitalTrailCounts[i] = 0;
        OrbitalTrailHeads[i] = 0;
        return i;
    }

    public int AddLensingWell(in LensingWell well)
    {
        if (LensingWellCount < MaxLensingWells)
        {
            int idx = LensingWellCount++;
            LensingWells[idx] = well;
            return idx;
        }
        // Replace the oldest/shortest remaining well
        int replaceIdx = 0;
        ushort minTicks = LensingWells[0].TicksRemaining;
        for (int i = 1; i < MaxLensingWells; i++)
        {
            if (LensingWells[i].TicksRemaining < minTicks)
            {
                minTicks = LensingWells[i].TicksRemaining;
                replaceIdx = i;
            }
        }
        LensingWells[replaceIdx] = well;
        return replaceIdx;
    }

    public int AddAnnihilationPoint(in AnnihilationPoint pt)
    {
        if (AnnihilationPointCount < MaxAnnihilationPoints)
        {
            int idx = AnnihilationPointCount++;
            AnnihilationPoints[idx] = pt;
            return idx;
        }
        int replaceIdx = 0;
        ushort minTicks = AnnihilationPoints[0].TicksRemaining;
        for (int i = 1; i < MaxAnnihilationPoints; i++)
        {
            if (AnnihilationPoints[i].TicksRemaining < minTicks)
            {
                minTicks = AnnihilationPoints[i].TicksRemaining;
                replaceIdx = i;
            }
        }
        AnnihilationPoints[replaceIdx] = pt;
        return replaceIdx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector2 GetOrbitalTrailPoint(int attractorIdx, int ageOffset)
    {
        int count = OrbitalTrailCounts[attractorIdx];
        if (count <= 0 || ageOffset < 0 || ageOffset >= count) return Vector2.Zero;
        int head = OrbitalTrailHeads[attractorIdx];
        int slot = (head - 1 - ageOffset + TrailHistoryLen * 2) % TrailHistoryLen;
        return OrbitalTrails[attractorIdx * TrailHistoryLen + slot];
    }

    internal int SpawnDynamicBody(in AttractableBody body)
    {
        int slot = _freeCount > 0 ? _free[--_freeCount] : (BodyCount < Bodies.Length ? BodyCount++ : -1);
        if (slot < 0) return -1;
        Bodies[slot] = body;
        return slot;
    }

    public int AliveCount()
    {
        int n = 0;
        for (int i = 0; i < BodyCount; i++) n += Bodies[i].Alive;
        return n;
    }

    // ---------------------------------------------------------------- Step

    private float WallSplatSpeed => Campaign != null ? Area2Tuning.WallSplatSpeed : Orbital != null ? Area3Tuning.WallSplatSpeed : 420f;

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
            at.Position = ClampToBounds(at.Position);
            if (at.InvulnTicks > 0) at.InvulnTicks--;

            if (Topology != null && !Topology.Elevation.CanTraverseStep(prevPos, at.Position, at.HorizonRadius, out var cliffNormal, out var clampedPos)
                && !((Campaign != null || Orbital != null) && Topology.Elevation.IsDropToLowerGround(prevPos, at.Position)))
            {
                var currentBand = Topology.Elevation.GetBand(prevPos, out _);
                var targetBand = Topology.Elevation.GetBand(at.Position, out _);
                float vDotN = Vector2.Dot(at.Velocity, cliffNormal);
                float normalSpeed = vDotN < 0f ? -vDotN : 0f;
                if (targetBand > currentBand && normalSpeed > WallSplatSpeed && at.InvulnTicks == 0)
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
                Vector2 blockedTo = at.Position;
                at.Position = clampedPos;
                if (Campaign != null || Orbital != null) SlidePastCorner(ref at, prevPos, blockedTo);
            }

            // EnvironmentalZones on attractors
            ElevationBand atZoneBand = ElevationBand.LowerBasin;
            CellWalkFlags atZoneFlags = CellWalkFlags.Walkable;
            if (Topology != null && ZoneCount > 0)
            {
                atZoneBand = Topology.Elevation.GetBand(at.Position, out atZoneFlags);
            }
            for (int z = 0; z < ZoneCount; z++)
            {
                ref readonly var zone = ref Zones[z];
                if (zone.Active == 0 || zone.Radius <= 1e-4f) continue;
                if (Topology != null && zone.Kind != HazardZoneKind.SolarFlareSweep && atZoneBand != zone.Band && (atZoneFlags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) == 0)
                    continue;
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
                            if (strip > 0.0) StripByZone(a, strip, 3, zone.Kind);
                        }
                        break;
                    }
                    case HazardZoneKind.SolarFlareSweep:
                    {
                        if ((Tick + (ulong)zone.PhaseOffsetTicks) % (ulong)period == 0 && !IsBlockedBySolidBasalt(zone.Center, at.Position) && !IsOccludedByElevation(zone.Center, at.Position))
                        {
                            Vector2 outDir = d > 1e-4f ? diff / d : Vector2.UnitX;
                            at.Velocity += outDir * (zone.ForceMagnitude * 3.5f);
                            double strip = 0.12 * (1.0 - at.ShedResist);
                            if (strip > 0.0) StripByZone(a, strip, 4, zone.Kind);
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
                    else if (wall.Kind == WallKind.SolidBasalt && normalSpeed > WallSplatSpeed && at.InvulnTicks == 0)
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

            if (TierIndex == 3)
            {
                const float pylonRadius = 140f;
                const float pylonRadiusSq = pylonRadius * pylonRadius;
                float dashHitR = at.HorizonRadius + 18f;
                float dashHitRSq = dashHitR * dashHitR;

                for (int bi = 0; bi < BodyCount; bi++)
                {
                    ref var b = ref Bodies[bi];
                    if (b.Alive == 0 || b.Class != BodyClass.Tethered) continue;

                    if (at.DashTicks > 0 && (b.VisualType == OrbitalVisual.TectonicPlateNode || b.VisualType == OrbitalVisual.MagneticPylon))
                    {
                        float dSqDash = Vector2.DistanceSquared(at.Position, b.Position);
                        if (dSqDash <= dashHitRSq)
                        {
                            b.MassResistance *= 0.55f;
                            b.Strain += 0.70f * b.MassResistance;
                            if (b.Strain >= b.MassResistance * TetherBreakStrain)
                            {
                                b.Class = BodyClass.Sub;
                                b.Anchor = -1;
                                b.Strain = -1f;
                            }
                        }
                    }

                    if (b.VisualType == OrbitalVisual.MagneticPylon && at.IsolationTicks == 0 && at.DashTicks == 0)
                    {
                        Vector2 toPylon = b.Position - at.Position;
                        float dSq = toPylon.LengthSquared();
                        if (dSq <= pylonRadiusSq && dSq > 1e-4f)
                        {
                            float dist = MathF.Sqrt(dSq);
                            float falloff = 1f - dist / pylonRadius;
                            at.Velocity += (toPylon / dist) * (18f * falloff * Dt);
                            at.Velocity *= 0.94f;
                        }
                    }
                }
            }
        }

        StepLensingAndAnnihilationTimers();
        RecordAttractorTrailsAndDetectInterference();
        BuildTidalShearLines();

        switch (Mode)
        {
            case IntegratorMode.Sequential: IntegrateRange(0, BodyCount); break;
            case IntegratorMode.ParallelFor:
                Parallel.For(0, (BodyCount + _chunk - 1) / _chunk, _parallelBody);
                break;
            default: IntegratePooled(); break;
        }

        ApplyTidalShearAndAnnihilationEffects();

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
                // Geodesic deflection by active LensingWells
                float bSpeedSq = b.Velocity.LengthSquared();
                if (bSpeedSq > 1e-4f && LensingWellCount > 0)
                {
                    float bSpeed = MathF.Sqrt(bSpeedSq);
                    for (int lw = 0; lw < LensingWellCount; lw++)
                    {
                        ref readonly var well = ref LensingWells[lw];
                        if (well.TicksRemaining == 0 || well.Radius <= 1e-4f) continue;
                        Vector2 toWell = well.Position - b.Position;
                        float dSq = toWell.LengthSquared();
                        if (dSq > 1e-4f && dSq <= well.Radius * well.Radius)
                        {
                            Vector2 vNorm = b.Velocity / bSpeed;
                            Vector2 perp = new(-vNorm.Y, vNorm.X);
                            bool isFriendly = b.Anchor == well.OwnerId;
                            if (isFriendly)
                            {
                                if (Vector2.Dot(perp, toWell) < 0f) perp = -perp;
                            }
                            else
                            {
                                if (Vector2.Dot(perp, toWell) > 0f) perp = -perp;
                            }
                            Vector2 bent = Vector2.Normalize(vNorm + perp * (well.CurvatureStrength * Dt));
                            b.Velocity = bent * bSpeed;
                            b.ArmorPlates |= 1; // mark as gravitationally lensed
                            vNorm = bent;
                        }
                    }
                }

                b.Position += b.Velocity * Dt;
                b.Strain -= Dt;
                if (b.Strain <= 0f)
                {
                    b.Alive = 0;
                    b.OrbitState = 0;
                }
                else
                {
                    BounceInBounds(ref b);
                }
                continue;
            }

            if (b.Class == BodyClass.Apex || b.Class == BodyClass.Hazard)
            {
                if (StadiumMap != null && !StadiumMap.BossAwakened && b.VisualType == BioVisual.MitoticLeviathan)
                {
                    b.Velocity = Vector2.Zero;
                    continue;
                }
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
                    if (StadiumMap != null)
                    {
                        Vector2 mh = StadiumMap.HalfExtents - new Vector2(28f);
                        midpoint = Vector2.Clamp(midpoint + b.Velocity * Dt, -mh, mh);
                    }
                    else
                    {
                        midpoint = Vector2.Clamp(midpoint + b.Velocity * Dt, new Vector2(-E + 28f), new Vector2(E - 28f));
                    }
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
                BounceInBounds(ref b);
                if (!CanBodyTraverseElevation(in b, prevHazPos, b.Position, (b.Class == BodyClass.Apex ? 1.5f : 1f) * HazardRadius(b.Mass), out var hCliffN, out var hClampedP))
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
            ElevationBand bodyZoneBand = ElevationBand.LowerBasin;
            CellWalkFlags bodyZoneFlags = CellWalkFlags.Walkable;
            if (Topology != null && ZoneCount > 0)
            {
                bodyZoneBand = Topology.Elevation.GetBand(b.Position, out bodyZoneFlags);
            }
            for (int z = 0; z < ZoneCount; z++)
            {
                ref readonly var zone = ref Zones[z];
                if (zone.Active == 0 || zone.Radius <= 1e-4f) continue;
                if (Topology != null && zone.Kind != HazardZoneKind.SolarFlareSweep && bodyZoneBand != zone.Band && (bodyZoneFlags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) == 0)
                    continue;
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
                        if ((Tick + (ulong)zone.PhaseOffsetTicks) % (ulong)period == 0 && !IsBlockedBySolidBasalt(zone.Center, b.Position) && !IsOccludedByElevation(zone.Center, b.Position))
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

            // Apply Gravity Chasm (AnnihilationPoint) 4.2G gravity warping
            for (int ap = 0; ap < AnnihilationPointCount; ap++)
            {
                ref readonly var pt = ref AnnihilationPoints[ap];
                if (pt.TicksRemaining == 0 || pt.Radius <= 1e-4f) continue;
                Vector2 toPt = pt.Position - b.Position;
                float dSq = toPt.LengthSquared();
                if (dSq > 1e-4f && dSq <= pt.Radius * pt.Radius)
                {
                    float dist = MathF.Sqrt(dSq);
                    float falloff = 1f - dist / pt.Radius;
                    Vector2 rhat = toPt / dist;
                    Vector2 that = new(-rhat.Y, rhat.X);
                    acc += rhat * (220f * pt.GravityShiftG * falloff) + that * (140f * pt.GravityShiftG * falloff);
                }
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
            BounceInBounds(ref b);
            if (!CanBodyTraverseElevation(in b, prevBodyPos, b.Position, 4f, out var bCliffNormal, out var bClampedPos))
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
        if (b.VisualType == BioVisual.MitoticLeviathan
            || ((Campaign != null || Orbital != null) && b.Class == BodyClass.Apex)
            || (TierIndex == 2 && b.VisualType == AbyssalVisual.AbyssalBehemoth)
            || (TierIndex == 3 && b.VisualType == OrbitalVisual.PlanetaryAegisGrid))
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
                BounceInBounds(ref b);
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
                if (hz.Alive == 0 || (hz.Class != BodyClass.Hazard && hz.Class != BodyClass.Apex && hz.VisualType != BioVisual.BioticGenerator)) continue;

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
                    bool wasLensed = (b.ArmorPlates & 1) != 0;
                    if (hz.ArmorPlates > 0)
                    {
                        hz.ArmorPlates--;
                        hz.MassResistance *= 0.65f;
                        Emit(PhysEventKind.ArmorStripped, owner, hj, hz.EntityId, hz.Class, hz.VisualType, hz.Mass, hz.Position);
                    }
                    if (wasLensed)
                    {
                        hz.MassResistance = MathF.Max(0.35f, hz.MassResistance * 0.78f);
                        hz.Strain = Math.Clamp(hz.Strain + 0.25f, 0f, 1.5f);
                        Emit(PhysEventKind.LensingDeflect, owner, hj, hz.EntityId, hz.Class, hz.VisualType, hz.Mass, b.Position, 14240f);
                        Emit(PhysEventKind.TidalShearCrit, owner, hj, hz.EntityId, hz.Class, hz.VisualType, hz.Mass, hz.Position, 14240f);
                    }
                    float vLen = b.Velocity.Length();
                    if (vLen > 1e-4f)
                    {
                        hz.Velocity += (b.Velocity / vLen) * 95f;
                    }
                    b.Alive = 0;
                    b.OrbitState = 0;
                    if (_freeCount < _free.Length) _free[_freeCount++] = bi;
                    Emit(PhysEventKind.BallisticHit, owner, hj, hz.EntityId, hz.Class, hz.VisualType, hz.Mass, hz.Position);
                    break;
                }
            }
        }

        // Mitotic Leviathan tidal strain and binary cleavage check across influence radii
        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0 || b.VisualType != BioVisual.MitoticLeviathan) continue;
            if (StadiumMap != null && !StadiumMap.BossAwakened) continue;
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
                    // Campaign cleavage is decided once, after the completed tick in
                    // Arena, so its armor and minimum readable fight duration cannot be bypassed.
                    if (StadiumMap == null && b.Strain >= 0.5f)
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
        if (Campaign != null)
        {
            ReturnSchools();
            StepCampaignBoss(Campaign);
        }
        else if (TierIndex == 2)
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

        // Planetary Aegis Grid -> Orbital Core Reactor two-phase encounter (Tier 3)
        if (Orbital != null)
        {
            ReturnOrbitalDebris();
            StepOrbitalCampaignBoss(Orbital);
        }
        else if (TierIndex == 3)
        {
            StepTier3PlanetaryAegisGrid();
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
            if (maxProgress >= 0.75f && TierIndex <= 4 && Tick % 30 == 0 && Campaign == null && Orbital == null)
            {
                for (int bi = 0; bi < BodyCount; bi++)
                {
                    ref var apex = ref Bodies[bi];
                    if (apex.Alive == 0 || apex.Class != BodyClass.Apex || apex.MassResistance <= leader.PullThreshold) continue;
                    if (StadiumMap != null && !StadiumMap.BossAwakened) continue;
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
                        // The Area 1 campaign teaches armor stripping before devouring.
                        // Classic authority and Area 2's cracked-drone consumption stay unchanged.
                        if (dSq <= hSq
                            && (StadiumMap == null || b.ArmorPlates == 0)
                            && b.VisualType != BioVisual.MitoticLeviathan
                            && (TierIndex != 2 || b.VisualType != AbyssalVisual.AbyssalBehemoth)
                            && (TierIndex != 3 || b.VisualType != OrbitalVisual.PlanetaryAegisGrid))
                            Consume(a, ref at, bi, ref b);
                    }
                    else
                    {
                        if (b.VisualType == BioVisual.ViralCapsid && dSq <= viralRadiusSq)
                        {
                            at.DarkEssence = Math.Max(0.0, at.DarkEssence - 0.15);
                            at.Velocity *= MathF.Max(0f, 1f - 2.5f * Dt);
                        }
                        if (b.VisualType == OrbitalVisual.EmpContainmentMine && at.IsolationTicks == 0 && at.ParalysisImmunityTicks == 0)
                        {
                            float empR = at.HorizonRadius + HazardRadius(b.Mass) + 10f;
                            if (dSq <= empR * empR)
                            {
                                at.ParalysisTicks = 90;
                            }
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

    /// <summary>
    /// Area 2 campaign boss. Only the Behemoth's body (body 0) is the boss; its tentacles share the visual id but never
    /// turn into drones. All damage goes through one integrity bar so no single skill can skip a phase.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void StepCampaignBoss(AbyssalCampaign campaign)
    {
        ref var boss = ref Bodies[AbyssalCampaign.BossBodyIndex];
        if (boss.Alive == 0 || boss.EntityId != campaign.BossEntityId || boss.Class != BodyClass.Apex) return;
        bool isDrone = campaign.DroneAgeTicks >= 0;
        if (isDrone) campaign.DroneAgeTicks++;

        bool vulnerable = campaign.BossExposed && (!isDrone || campaign.DroneAgeTicks > Area2Tuning.DroneIntroTicks);
        if (vulnerable)
        {
            float damage = Math.Max(0, campaign.LastPlates - boss.ArmorPlates) * Area2Tuning.PlateDamage;
            if (_campaignLashTick == Tick) damage += _campaignLashHits * Area2Tuning.LashHitDamage;
            damage += MathF.Max(0f, boss.Strain) * Area2Tuning.LanceDamagePerStrain;
            for (int e = 0; e < EventCount; e++)
                if (Events[e].Kind == PhysEventKind.BallisticHit && Events[e].BodyIndex == AbyssalCampaign.BossBodyIndex) damage += Area2Tuning.RailHitDamage;
            for (int a = 0; a < AttractorCount; a++)
            {
                ref readonly var at = ref Attractors[a];
                if (at.Active == 0) continue;
                float dist = Vector2.Distance(boss.Position, at.Position);
                if (dist > at.InfluenceRadius) continue;
                float closeness = 0.5f + 0.5f * (1f - dist / at.InfluenceRadius);
                float strength = MathF.Min(2f, at.PullThreshold / Area2Tuning.PullReferenceThreshold);
                damage += Area2Tuning.PullDamagePerSecond * strength * closeness * Dt;
            }
            campaign.BossIntegrity = MathF.Max(0f, campaign.BossIntegrity - damage);
        }
        else
        {
            boss.ArmorPlates = campaign.LastPlates;
        }
        boss.Strain = 0f;
        campaign.LastPlates = boss.ArmorPlates;

        if (!isDrone)
        {
            boss.MassResistance = Area2Tuning.SealedResistance;
            HoldBehemothInLair(campaign, ref boss);
            if ((Tick + 1) % Area2Tuning.PulsePeriodTicks == 0) EmitCampaignPulse(in boss);
            if (campaign.BossIntegrity <= 0f) BreakBehemoth(campaign, ref boss);
            return;
        }

        bool broken = campaign.BossIntegrity <= 0f;
        boss.MassResistance = broken ? Area2Tuning.BrokenResistance : Area2Tuning.SealedResistance;
        StepContainmentDrone(campaign, ref boss, broken);
    }

    /// <summary>
    /// Brings schools back somewhere the player cannot see, so the sea never runs empty and a slow or unlucky player can
    /// always keep growing.
    /// </summary>
    private void ReturnSchools()
    {
        if (Tick % Area2Tuning.SchoolPeriodTicks != 0 || Topology == null) return;
        int eater = 0;
        while (eater < AttractorCount && Attractors[eater].Active == 0) eater++;
        if (eater >= AttractorCount) return;
        Vector2 near = Attractors[eater].Position;
        const float range = Area2Tuning.SchoolMaxDistance;
        int food = 0;
        for (int i = 0; i < BodyCount; i++)
            if (Bodies[i].Alive != 0 && Bodies[i].Class == BodyClass.Sub && Vector2.DistanceSquared(Bodies[i].Position, near) < range * range
                && Campaign!.RouteStepsFrom(Bodies[i].Position, Topology.Elevation) >= 0) food++;
        if (food >= Area2Tuning.FoodTarget) return;

        for (int attempt = 0; attempt < 8; attempt++)
        {
            var center = new Vector2(_rng.Range(-1080f, 1080f), _rng.Range(-1080f, 1080f));
            Topology.Elevation.GetBand(center, out var flags);
            if ((flags & CellWalkFlags.Walkable) == 0 || (flags & CellWalkFlags.ChasmVoid) != 0 || Campaign!.RouteStepsFrom(center, Topology.Elevation) < 0) continue;
            bool seen = false, wanted = false;
            for (int a = 0; a < AttractorCount; a++)
            {
                if (Attractors[a].Active == 0) continue;
                float d = Vector2.Distance(center, Attractors[a].Position);
                seen |= d < Area2Tuning.SchoolMinDistance;
                wanted |= d < Area2Tuning.SchoolMaxDistance;
            }
            if (seen || !wanted) continue;

            float heading = _rng.Range(0f, MathF.Tau);
            var drift = new Vector2(DetMath.Cos(heading), DetMath.Sin(heading)) * 14f;
            for (int k = 0; k < Area2Tuning.SchoolSize; k++)
            {
                int slot = _freeCount > 0 ? _free[--_freeCount] : (BodyCount < Bodies.Length ? BodyCount++ : -1);
                if (slot < 0) return;
                bool rich = k % 8 == 0;
                Bodies[slot] = new AttractableBody
                {
                    Position = ClampToBounds(center + new Vector2(_rng.Range(-70f, 70f), _rng.Range(-70f, 70f))),
                    Velocity = drift,
                    MassResistance = rich ? _rng.Range(0.4f, 0.8f) : _rng.Range(0.1f, 0.4f),
                    Mass = rich ? _rng.Range(1.2f, 2.0f) : _rng.Range(0.1f, 0.3f),
                    Anchor = -1,
                    EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (int)(0x900000 + (int)(Tick % 0x1000) * 64 + k)),
                    VisualType = rich ? AbyssalVisual.VentPyrite : AbyssalVisual.SchoolingKrill,
                    Alive = 1,
                    Class = BodyClass.Sub,
                };
            }
            return;
        }
    }

    private void HoldBehemothInLair(AbyssalCampaign campaign, ref AttractableBody boss)
    {
        const float maxSway = 40f;
        Vector2 offset = boss.Position - campaign.LairCenter;
        float len = offset.Length();
        if (len > maxSway) boss.Position = campaign.LairCenter + offset * (maxSway / len);
        boss.Velocity = boss.Velocity * 0.92f - offset * (3f * Dt);
    }

    private void EmitCampaignPulse(in AttractableBody boss)
    {
        for (int i = 0; i < BodyCount; i++)
        {
            ref var b = ref Bodies[i];
            if (i == AbyssalCampaign.BossBodyIndex || b.Alive == 0 || b.Class == BodyClass.Tethered) continue;
            Vector2 away = b.Position - boss.Position;
            float dist = away.Length();
            if (dist > Area2Tuning.PulseRadius || dist < 1e-2f) continue;
            b.Velocity += (away / dist) * ((1f - dist / Area2Tuning.PulseRadius) * 85f);
        }
        for (int a = 0; a < AttractorCount; a++)
        {
            ref var at = ref Attractors[a];
            if (at.Active == 0 || at.IsolationTicks > 0 || at.PhaseParryTicks > 0) continue;
            Vector2 away = at.Position - boss.Position;
            float dist = away.Length();
            if (dist > Area2Tuning.PulseRadius || dist < 1e-2f) continue;
            at.Velocity += (away / dist) * ((1f - dist / Area2Tuning.PulseRadius) * Area2Tuning.PulseShove);
        }
        Emit(PhysEventKind.BossPulse, -1, AbyssalCampaign.BossBodyIndex, boss.EntityId, boss.Class, boss.VisualType, boss.Mass, boss.Position, Area2Tuning.PulseRadius);
    }

    private void BreakBehemoth(AbyssalCampaign campaign, ref AttractableBody boss)
    {
        for (int i = 0; i < BodyCount; i++)
        {
            ref var limb = ref Bodies[i];
            if (i == AbyssalCampaign.BossBodyIndex || limb.Alive == 0 || limb.VisualType != AbyssalVisual.AbyssalBehemoth) continue;
            if (limb.Class == BodyClass.Tethered)
            {
                Vector2 away = limb.Position - boss.Position;
                float len = away.Length();
                limb.Velocity = (len > 1e-3f ? away / len : Vector2.UnitX) * 90f;
                limb.Anchor = -1;
                limb.OrbitState = 0;
            }
            limb.Class = BodyClass.Sub;
            limb.Strain = 0f;
            limb.Mass = Area2Tuning.TentacleFoodMass;
            limb.MassResistance = Area2Tuning.TentacleFoodResistance;
        }

        boss.VisualType = AbyssalVisual.ContainmentDrone;
        boss.Mass = Area2Tuning.DroneMass;
        boss.ArmorPlates = Area2Tuning.DronePlates;
        boss.Velocity = Vector2.Zero;
        campaign.LastPlates = boss.ArmorPlates;
        campaign.BossIntegrity = 1f;
        campaign.DroneAgeTicks = 0;
        for (int a = 0; a < AttractorCount; a++)
            if (Attractors[a].Active != 0) Attractors[a].InvulnTicks = Math.Max(Attractors[a].InvulnTicks, Area2Tuning.DroneIntroTicks);
        Emit(PhysEventKind.BossShellBroken, -1, AbyssalCampaign.BossBodyIndex, boss.EntityId, boss.Class, boss.VisualType, boss.Mass, boss.Position);
    }

    private void StepContainmentDrone(AbyssalCampaign campaign, ref AttractableBody drone, bool broken)
    {
        if (campaign.DroneAgeTicks <= Area2Tuning.DroneIntroTicks)
        {
            drone.Velocity = Vector2.Zero;
            return;
        }

        int target = -1;
        float targetDist = float.MaxValue;
        for (int a = 0; a < AttractorCount; a++)
        {
            if (Attractors[a].Active == 0) continue;
            float d = Vector2.Distance(Attractors[a].Position, drone.Position);
            if (d < targetDist) { targetDist = d; target = a; }
        }

        Vector2 home = campaign.LairCenter - drone.Position;
        float homeDist = home.Length();
        Vector2 desired = homeDist > 1f ? home / homeDist * MathF.Min(Area2Tuning.DroneSpeed, homeDist) : Vector2.Zero;
        if (target >= 0 && targetDist > 1e-2f)
        {
            Vector2 toTarget = (Attractors[target].Position - drone.Position) / targetDist;
            if (broken && targetDist <= Area2Tuning.DronePullRadius) desired = toTarget * 160f; // a cracked drone falls in
            else if (Vector2.Distance(Attractors[target].Position, campaign.LairCenter) <= Area2Tuning.DroneLeash + 120f && homeDist < Area2Tuning.DroneLeash)
                desired = toTarget * Area2Tuning.DroneSpeed;
        }
        drone.Velocity = Vector2.Lerp(drone.Velocity, desired, 0.06f);
        // Rock must never hold the drone where the player cannot follow, or the run could not be finished. A cracked drone,
        // or one dragged out of its lair, therefore also flies straight over walls and ledges.
        if (broken || homeDist > Area2Tuning.DroneLeash) drone.Position += desired * Dt;

        if (broken || !DronePullActive(campaign)) return;
        for (int a = 0; a < AttractorCount; a++)
        {
            ref var at = ref Attractors[a];
            if (at.Active == 0 || at.DashTicks > 0 || at.IsolationTicks > 0 || at.PhaseParryTicks > 0) continue;
            Vector2 toDrone = drone.Position - at.Position;
            float dist = toDrone.Length();
            if (dist > Area2Tuning.DronePullRadius || dist < 1e-2f) continue;
            float falloff = 1f - dist / Area2Tuning.DronePullRadius;
            at.Velocity += (toDrone / dist) * ((0.35f + 0.65f * falloff) * Area2Tuning.DronePullAccel * Dt);
        }
    }

    /// <summary>The drone drags its prey in for the last half of every cycle; the first half is the warning.</summary>
    public static bool DronePullActive(AbyssalCampaign campaign) =>
        campaign.DroneAgeTicks > Area2Tuning.DroneIntroTicks && DronePullPhase(campaign) >= Area2Tuning.DronePullPeriodTicks - Area2Tuning.DronePullTicks;

    /// <summary>Ticks into the drone's current pull cycle.</summary>
    public static int DronePullPhase(AbyssalCampaign campaign) =>
        Math.Max(0, campaign.DroneAgeTicks - Area2Tuning.DroneIntroTicks) % Area2Tuning.DronePullPeriodTicks;

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void StepOrbitalCampaignBoss(OrbitalCampaign campaign)
    {
        ref var boss = ref Bodies[OrbitalCampaign.BossBodyIndex];
        if (boss.Alive == 0 || boss.EntityId != campaign.BossEntityId || boss.Class != BodyClass.Apex) return;

        bool isReactor = campaign.ReactorAgeTicks >= 0;
        if (isReactor) campaign.ReactorAgeTicks++;

        int totalShieldSlots = 0;
        int aliveShields = 0;
        if (!isReactor)
        {
            boss.Position = Vector2.Zero;
            boss.Velocity = Vector2.Zero;
            float basePhase = (Tick + 1) * (0.85f * Dt);
            for (int si = 0; si < BodyCount; si++)
            {
                if (si == OrbitalCampaign.BossBodyIndex) continue;
                ref var shield = ref Bodies[si];
                if (shield.Anchor == OrbitalCampaign.BossBodyIndex && shield.VisualType == OrbitalVisual.MagneticPylon)
                {
                    totalShieldSlots++;
                    if (shield.Alive != 0 && shield.Class == BodyClass.Tethered)
                    {
                        float ang = basePhase + (aliveShields * (MathF.Tau / 8f));
                        shield.Position = new Vector2(DetMath.Cos(ang), DetMath.Sin(ang)) * 95f;
                        shield.Velocity = Vector2.Zero;
                        aliveShields++;
                    }
                }
            }
        }

        bool vulnerable = campaign.BossExposed && (!isReactor || campaign.ReactorAgeTicks > Area3Tuning.ReactorIntroTicks);
        if (vulnerable)
        {
            float damage = Math.Max(0, campaign.LastPlates - boss.ArmorPlates) * Area3Tuning.PlateDamage;
            if (!isReactor && aliveShields < campaign.LastShieldPylons)
                damage += (campaign.LastShieldPylons - aliveShields) * Area3Tuning.ShieldPylonBreakDamage;
            if (_campaignLashTick == Tick) damage += _campaignLashHits * Area3Tuning.LashHitDamage;
            damage += MathF.Max(0f, boss.Strain) * Area3Tuning.LanceDamagePerStrain;
            for (int e = 0; e < EventCount; e++)
                if (Events[e].Kind == PhysEventKind.BallisticHit && Events[e].BodyIndex == OrbitalCampaign.BossBodyIndex)
                    damage += Area3Tuning.RailHitDamage;
            for (int a = 0; a < AttractorCount; a++)
            {
                ref readonly var at = ref Attractors[a];
                if (at.Active == 0) continue;
                float dist = Vector2.Distance(boss.Position, at.Position);
                if (dist > at.InfluenceRadius) continue;
                float closeness = 0.5f + 0.5f * (1f - dist / at.InfluenceRadius);
                float strength = MathF.Min(2f, at.PullThreshold / Area3Tuning.PullReferenceThreshold);
                damage += Area3Tuning.PullDamagePerSecond * strength * closeness * Dt;
            }
            campaign.BossIntegrity = MathF.Max(0f, campaign.BossIntegrity - damage);
        }
        else
        {
            boss.ArmorPlates = campaign.LastPlates;
        }
        boss.Strain = 0f;
        campaign.LastPlates = boss.ArmorPlates;
        if (!isReactor) campaign.LastShieldPylons = aliveShields;

        if (!isReactor)
        {
            boss.MassResistance = Area3Tuning.SealedResistance;
            campaign.NextEmpTicksRemaining = -1;
            if (campaign.BossExposed)
            {
                int pulsePhase = (int)((Tick + 1) % Area3Tuning.PulsePeriodTicks);
                campaign.NextPulseTicksRemaining = pulsePhase == 0 ? 0 : Area3Tuning.PulsePeriodTicks - pulsePhase;
                if (pulsePhase == 0) EmitOrbitalPulse(in boss);
            }
            else
            {
                campaign.NextPulseTicksRemaining = -1;
            }

            bool shieldsDepleted = totalShieldSlots >= 3 && aliveShields < 3;
            if (campaign.BossIntegrity <= 0f || shieldsDepleted)
            {
                TransitionToOrbitalCoreReactor(OrbitalCampaign.BossBodyIndex, ref boss);
                campaign.ReactorAgeTicks = 0;
                campaign.BossIntegrity = 1f;
                campaign.LastPlates = boss.ArmorPlates;
                campaign.NextPulseTicksRemaining = -1;
                campaign.NextEmpTicksRemaining = Area3Tuning.EmpPeriodTicks;
                Emit(PhysEventKind.BossShellBroken, -1, OrbitalCampaign.BossBodyIndex, boss.EntityId, boss.Class, boss.VisualType, boss.Mass, boss.Position);
            }
            return;
        }

        // Phase 2: Orbital Core Reactor
        campaign.NextPulseTicksRemaining = -1;
        bool broken = campaign.BossIntegrity <= 0f;
        boss.MassResistance = broken ? Area3Tuning.BrokenResistance : Area3Tuning.SealedResistance;
        if (broken)
        {
            boss.ArmorPlates = 0;
            campaign.NextEmpTicksRemaining = -1;
            // The broken reactor can be devoured: stop the scripted orbit and let the nearest
            // active singularity draw it in. No live tractor or EMP remains after its integrity reaches zero.
            int nearest = -1;
            float best = Area3Tuning.TractorRadius * Area3Tuning.TractorRadius;
            for (int a = 0; a < AttractorCount; a++)
            {
                if (Attractors[a].Active == 0) continue;
                float dSq = Vector2.DistanceSquared(boss.Position, Attractors[a].Position);
                if (dSq >= best) continue;
                best = dSq;
                nearest = a;
            }
            Vector2 delta = nearest < 0 ? Vector2.Zero : Attractors[nearest].Position - boss.Position;
            float distance = delta.Length();
            boss.Velocity = distance > 1e-4f
                ? delta / distance * MathF.Min(Area3Tuning.BrokenReactorPullSpeed, distance / Dt)
                : Vector2.Zero;
            boss.Position += boss.Velocity * Dt;
            return;
        }

        float phase = (Tick + 1) * (0.65f * Dt);
        Vector2 targetPos = new Vector2(DetMath.Cos(phase), DetMath.Sin(phase)) * 90f;
        boss.Velocity = (targetPos - boss.Position) / Dt;
        boss.Position = targetPos;

        const float railRadiusSq = Area3Tuning.TractorRadius * Area3Tuning.TractorRadius;
        for (int a = 0; a < AttractorCount; a++)
        {
            ref var at = ref Attractors[a];
            if (at.Active == 0 || at.IsolationTicks > 0 || at.DashTicks > 0) continue;
            Vector2 toCore = boss.Position - at.Position;
            float dSq = toCore.LengthSquared();
            if (dSq <= railRadiusSq && dSq > 1e-4f)
            {
                float dist = MathF.Sqrt(dSq);
                float falloff = 1f - dist / Area3Tuning.TractorRadius;
                at.Velocity += (toCore / dist) * (Area3Tuning.TractorAccel * falloff * Dt);
                at.Velocity *= MathF.Max(0f, 1f - Area3Tuning.TractorDrag * falloff);
            }
        }

        int empMod = campaign.ReactorAgeTicks % Area3Tuning.EmpPeriodTicks;
        campaign.NextEmpTicksRemaining = empMod == 0 ? 0 : Area3Tuning.EmpPeriodTicks - empMod;
        if (empMod == 0)
        {
            const float empRadiusSq = Area3Tuning.EmpRadius * Area3Tuning.EmpRadius;
            for (int a = 0; a < AttractorCount; a++)
            {
                ref var at = ref Attractors[a];
                if (at.Active == 0 || at.IsolationTicks > 0) continue;
                Vector2 diff = at.Position - boss.Position;
                float dSq = diff.LengthSquared();
                if (dSq <= empRadiusSq && dSq > 1e-4f)
                {
                    float dist = MathF.Sqrt(dSq);
                    float falloff = 1f - dist / Area3Tuning.EmpRadius;
                    at.Velocity += (diff / dist) * (Area3Tuning.EmpShove * falloff);
                    if (at.ParalysisImmunityTicks == 0)
                        at.ParalysisTicks = Area3Tuning.EmpParalysisTicks;
                }
            }
            Emit(PhysEventKind.BossPulse, -1, OrbitalCampaign.BossBodyIndex, boss.EntityId, boss.Class, boss.VisualType, boss.Mass, boss.Position, Area3Tuning.EmpRadius);
        }
    }

    private void EmitOrbitalPulse(in AttractableBody boss)
    {
        const float pulseRadiusSq = Area3Tuning.PulseRadius * Area3Tuning.PulseRadius;
        for (int a = 0; a < AttractorCount; a++)
        {
            ref var at = ref Attractors[a];
            if (at.Active == 0 || at.IsolationTicks > 0) continue;
            Vector2 diff = at.Position - boss.Position;
            float dSq = diff.LengthSquared();
            if (dSq <= pulseRadiusSq && dSq > 1e-4f)
            {
                float dist = MathF.Sqrt(dSq);
                float falloff = 1f - dist / Area3Tuning.PulseRadius;
                at.Velocity += (diff / dist) * (Area3Tuning.PulseShove * falloff);
            }
        }
        const float subPullSq = Area3Tuning.PulseSubPullRadius * Area3Tuning.PulseSubPullRadius;
        for (int k = 0; k < BodyCount; k++)
        {
            if (k == OrbitalCampaign.BossBodyIndex || Bodies[k].Alive == 0 || Bodies[k].Class != BodyClass.Sub) continue;
            Vector2 toBoss = boss.Position - Bodies[k].Position;
            float dSq = toBoss.LengthSquared();
            if (dSq <= subPullSq && dSq > 1e-4f)
                Bodies[k].Velocity += (toBoss / MathF.Sqrt(dSq)) * Area3Tuning.PulseSubPullImpulse;
        }
        Emit(PhysEventKind.BossPulse, -1, OrbitalCampaign.BossBodyIndex, boss.EntityId, boss.Class, boss.VisualType, boss.Mass, boss.Position, Area3Tuning.PulseRadius);
    }

    private void ReturnOrbitalDebris()
    {
        if (Tick % Area3Tuning.DebrisPeriodTicks != 0 || Topology == null || Orbital == null) return;
        int eater = 0;
        while (eater < AttractorCount && Attractors[eater].Active == 0) eater++;
        if (eater >= AttractorCount) return;
        Vector2 near = Attractors[eater].Position;
        const float range = Area3Tuning.DebrisMaxDistance;
        int food = 0;
        for (int i = 0; i < BodyCount; i++)
            if (Bodies[i].Alive != 0 && Bodies[i].Class == BodyClass.Sub && Vector2.DistanceSquared(Bodies[i].Position, near) < range * range
                && Orbital.RouteStepsFrom(Bodies[i].Position, Topology.Elevation) >= 0) food++;
        if (food >= Area3Tuning.FoodTarget) return;

        for (int attempt = 0; attempt < 8; attempt++)
        {
            var center = new Vector2(_rng.Range(-1080f, 1080f), _rng.Range(-1080f, 1080f));
            Topology.Elevation.GetBand(center, out var flags);
            if ((flags & CellWalkFlags.Walkable) == 0 || (flags & CellWalkFlags.ChasmVoid) != 0 || Orbital.RouteStepsFrom(center, Topology.Elevation) < 0) continue;
            bool seen = false, wanted = false;
            for (int a = 0; a < AttractorCount; a++)
            {
                if (Attractors[a].Active == 0) continue;
                float d = Vector2.Distance(center, Attractors[a].Position);
                seen |= d < Area3Tuning.DebrisMinDistance;
                wanted |= d < Area3Tuning.DebrisMaxDistance;
            }
            if (seen || !wanted) continue;

            float heading = _rng.Range(0f, MathF.Tau);
            var drift = new Vector2(DetMath.Cos(heading), DetMath.Sin(heading)) * 6f;
            for (int k = 0; k < Area3Tuning.DebrisBatchSize; k++)
            {
                int slot = _freeCount > 0 ? _free[--_freeCount] : (BodyCount < Bodies.Length ? BodyCount++ : -1);
                if (slot < 0) return;
                bool cap = k % 6 == 0;
                Bodies[slot] = new AttractableBody
                {
                    Position = ClampToBounds(center + new Vector2(_rng.Range(-70f, 70f), _rng.Range(-70f, 70f))),
                    Velocity = drift,
                    MassResistance = cap ? _rng.Range(0.35f, 0.85f) : _rng.Range(0.05f, 0.45f),
                    Mass = cap ? _rng.Range(1.1f, 1.9f) : _rng.Range(0.10f, 0.30f),
                    Anchor = -1,
                    EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (int)(0x900000 + (int)(Tick % 0x1000) * 64 + k)),
                    VisualType = cap ? OrbitalVisual.CapacitorCluster : OrbitalVisual.OrbitalSatellite,
                    Alive = 1,
                    Class = BodyClass.Sub,
                };
            }
            return;
        }
    }

    private void StepTier3PlanetaryAegisGrid()
    {
        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0 || b.Class != BodyClass.Apex) continue;

            if (b.VisualType == OrbitalVisual.PlanetaryAegisGrid)
            {
                b.Position = Vector2.Zero;
                b.Velocity = Vector2.Zero;

                int totalShieldSlots = 0;
                int aliveShields = 0;
                float basePhase = (Tick + 1) * (0.85f * Dt);
                for (int si = 0; si < BodyCount; si++)
                {
                    if (si == bi) continue;
                    ref var shield = ref Bodies[si];
                    if (shield.Anchor == bi && shield.VisualType == OrbitalVisual.MagneticPylon)
                    {
                        totalShieldSlots++;
                        if (shield.Alive != 0 && shield.Class == BodyClass.Tethered)
                        {
                            float ang = basePhase + (aliveShields * (MathF.Tau / 8f));
                            shield.Position = new Vector2(DetMath.Cos(ang), DetMath.Sin(ang)) * 95f;
                            shield.Velocity = Vector2.Zero;
                            aliveShields++;
                        }
                    }
                }

                for (int a = 0; a < AttractorCount; a++)
                {
                    ref readonly var at = ref Attractors[a];
                    if (at.Active == 0) continue;
                    float dSq = Vector2.DistanceSquared(b.Position, at.Position);
                    if (dSq <= at.InfluenceRadius * at.InfluenceRadius)
                    {
                        b.Strain += (at.PullThreshold / MathF.Max(1e-4f, b.MassResistance)) * 0.38f * Dt;
                    }
                }

                bool shieldsDepleted = totalShieldSlots >= 3 && aliveShields < 3;
                if (b.Strain >= 0.5f || shieldsDepleted)
                {
                    TransitionToOrbitalCoreReactor(bi, ref b);
                    continue;
                }

                if ((Tick + 1) % 180 == 0)
                {
                    for (int a = 0; a < AttractorCount; a++)
                    {
                        ref var at = ref Attractors[a];
                        if (at.Active == 0 || at.IsolationTicks > 0) continue;
                        Vector2 diff = at.Position - b.Position;
                        float dSq = diff.LengthSquared();
                        if (dSq <= 280f * 280f && dSq > 1e-4f)
                        {
                            float dist = MathF.Sqrt(dSq);
                            float falloff = 1f - dist / 280f;
                            at.Velocity += (diff / dist) * (42f * falloff);
                        }
                    }
                    for (int k = 0; k < BodyCount; k++)
                    {
                        if (k == bi || Bodies[k].Alive == 0 || Bodies[k].Class != BodyClass.Sub) continue;
                        Vector2 toBoss = b.Position - Bodies[k].Position;
                        float dSq = toBoss.LengthSquared();
                        if (dSq <= 320f * 320f && dSq > 1e-4f)
                        {
                            Bodies[k].Velocity += (toBoss / MathF.Sqrt(dSq)) * 45f;
                        }
                    }
                }
            }
            else if (b.VisualType == OrbitalVisual.OrbitalCoreReactor)
            {
                float phase = (Tick + 1) * (0.65f * Dt);
                Vector2 targetPos = new Vector2(DetMath.Cos(phase), DetMath.Sin(phase)) * 90f;
                b.Velocity = (targetPos - b.Position) / Dt;
                b.Position = targetPos;

                const float railRadius = 210f;
                const float railRadiusSq = railRadius * railRadius;
                for (int a = 0; a < AttractorCount; a++)
                {
                    ref var at = ref Attractors[a];
                    if (at.Active == 0 || at.IsolationTicks > 0 || at.DashTicks > 0) continue;
                    Vector2 toCore = b.Position - at.Position;
                    float dSq = toCore.LengthSquared();
                    if (dSq <= railRadiusSq && dSq > 1e-4f)
                    {
                        float dist = MathF.Sqrt(dSq);
                        float falloff = 1f - dist / railRadius;
                        at.Velocity += (toCore / dist) * (24f * falloff * Dt);
                        at.Velocity *= MathF.Max(0f, 1f - 0.04f * falloff);
                    }
                }

                if ((Tick + 1) % 150 == 0)
                {
                    for (int a = 0; a < AttractorCount; a++)
                    {
                        ref var at = ref Attractors[a];
                        if (at.Active == 0 || at.IsolationTicks > 0) continue;
                        Vector2 diff = at.Position - b.Position;
                        float dSq = diff.LengthSquared();
                        if (dSq <= 190f * 190f && dSq > 1e-4f)
                        {
                            float dist = MathF.Sqrt(dSq);
                            float falloff = 1f - dist / 190f;
                            at.Velocity += (diff / dist) * (35f * falloff);
                            if (at.ParalysisImmunityTicks == 0)
                            {
                                at.ParalysisTicks = 90;
                            }
                        }
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void TransitionToOrbitalCoreReactor(int bi, ref AttractableBody b)
    {
        for (int si = 0; si < BodyCount; si++)
        {
            if (si == bi) continue;
            ref var shield = ref Bodies[si];
            if (shield.Alive != 0 && shield.Anchor == bi)
            {
                shield.Class = BodyClass.Sub;
                shield.VisualType = OrbitalVisual.CapacitorCluster;
                shield.MassResistance = 0.5f;
                shield.Anchor = -1;
                Vector2 dir = shield.Position - b.Position;
                float lenSq = dir.LengthSquared();
                shield.Velocity = lenSq > 1e-4f ? (dir / MathF.Sqrt(lenSq)) * 75f : new Vector2(75f, 0f);
            }
        }

        b.VisualType = OrbitalVisual.OrbitalCoreReactor;
        b.Mass = 55f;
        b.MassResistance = 75f;
        b.Strain = 0f;
        b.ArmorPlates = 3;
    }

    internal void TriggerMitoticCleavage(int bi)
    {
        if ((uint)bi >= (uint)BodyCount) return;
        ref var b = ref Bodies[bi];
        if (b.Alive == 0 || b.VisualType != BioVisual.MitoticLeviathan) return;
        Vector2 origin = b.Position;
        CleaveMitoticLeviathan(bi, ref b);

        // In CampaignStadium, also spawn 2 FlagellateSwimmer reinforcements flanking the sanctum
        if (StadiumMap != null)
        {
            for (int k = 0; k < 2; k++)
            {
                float yOff = k == 0 ? -70f : 70f;
                SpawnDynamicBody(new AttractableBody
                {
                    Position = ClampToBounds(origin + new Vector2(-45f, yOff)),
                    Velocity = new Vector2(-28f, k == 0 ? 12f : -12f),
                    MassResistance = 5.5f,
                    Mass = 3.8f,
                    Strain = 0f,
                    Anchor = -1,
                    OrbitState = 0,
                    ArmorPlates = 2,
                    EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (int)(0x920000 + BodyCount + k)),
                    VisualType = BioVisual.FlagellateSwimmer,
                    Class = BodyClass.Hazard,
                    Alive = 1,
                });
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
        // A zero horizon is the client prediction sentinel; even exact overlap cannot consume.
        if (!(at.HorizonRadius > 0f)) return;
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
        if (TierIndex == 3 && b.Anchor >= 0 && b.Anchor < BodyCount && Bodies[b.Anchor].Alive != 0 && Bodies[b.Anchor].VisualType == OrbitalVisual.PlanetaryAegisGrid)
        {
            Bodies[b.Anchor].Strain += 0.10f;
        }
        float r = ScaleRebaser.RadiusFor(TierIndex, at.Log10Mass);
        float p = Math.Clamp(ScaleRebaser.ProgressInTier(TierIndex, at.Log10Mass), 0f, 1f);
        float pExcess = MathF.Max(0f, p - 0.15f);
        float progressTaper = 1f / (1f + 1.6f * pExcess * pExcess + 0.5f * pExcess);
        float taper = MathF.Max(0.5f, 1f - 0.05f * (r - 1f));
        float tierTaper = 1f / (1f + 0.22f * (TierIndex - 1));
        float effectiveRelMass = (b.Class == BodyClass.Sub || b.Class == BodyClass.Debris) ? b.Mass : MathF.Min(b.Mass, 18f);
        // Mass the player lost and picks up again is not slowed down.
        float campaignGrowth = b.Class != BodyClass.Debris ? (Campaign != null ? Area2Tuning.GrowthScale : Orbital != null ? Area3Tuning.GrowthScale : 1f) : 1f;
        at.Log10Mass += effectiveRelMass * MassGainPerRel * at.GainMultiplier * taper * tierTaper * progressTaper * comboMult * campaignGrowth;
        float essenceMult = b.VisualType == BioVisual.Lysosome ? 2.5f : 1.0f;
        bool hasEcoKeystone = (at.SynergyFlags & (1 << 3)) != 0;
        if (hasEcoKeystone) essenceMult *= 1.15f;
        if (Campaign != null) essenceMult *= Area2Tuning.EssenceScale;
        else if (Orbital != null) essenceMult *= Area3Tuning.EssenceScale;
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
    private static ulong[] CreateNeverStripped()
    {
        var ticks = new ulong[MaxAttractors];
        Array.Fill(ticks, ulong.MaxValue);
        return ticks;
    }

    private void StripByZone(int a, double decades, int debrisCount, HazardZoneKind kind)
    {
        _zoneStripTick[a] = Tick;
        _zoneStripKind[a] = kind;
        ShedFrom(a, decades, debrisCount);
    }

    /// <summary>True if an environmental zone took mass from this attractor during the step that just finished.</summary>
    public bool WasStrippedByZoneInLastStep(int a, out HazardZoneKind kind)
    {
        kind = default;
        if ((uint)a >= MaxAttractors || Tick == 0 || _zoneStripTick[a] != Tick - 1) return false;
        kind = _zoneStripKind[a];
        return true;
    }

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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool CanBodyTraverseElevation(in AttractableBody b, Vector2 from, Vector2 to, float radius, out Vector2 normal, out Vector2 clampedPos)
    {
        if (Topology == null)
        {
            normal = Vector2.Zero;
            clampedPos = to;
            return true;
        }
        if (b.VisualType == BioVisual.FlagellateSwimmer)
        {
            ElevationBand toBand = Topology.Elevation.GetBand(to, out CellWalkFlags toFlags);
            Topology.Elevation.GetBand(from, out CellWalkFlags fromFlags);
            if (((toFlags | fromFlags) & CellWalkFlags.ChasmVoid) != 0 && toBand <= ElevationBand.LowerBasin)
            {
                normal = Vector2.Zero;
                clampedPos = to;
                return true;
            }
        }
        return Topology.Elevation.CanTraverseStep(from, to, radius, out normal, out clampedPos);
    }

    /// <summary>
    /// Resolves a Phase-Shear Blink endpoint: allows crossing narrow ChasmVoid gaps (&lt;= 140f) onto a walkable deck
    /// within +/-1 elevation band, and clamps mid-chasm or invalid landings safely back to the launch cliff edge.
    /// </summary>
    public Vector2 ResolveBlinkEndpoint(Vector2 start, Vector2 desiredEnd, float radius)
    {
        Vector2 end = ClampToBounds(desiredEnd);
        if (Campaign != null || Orbital != null) end = StopBlinkAtWalls(start, end, radius);
        if (Topology == null) return end;

        var grid = Topology.Elevation;
        ElevationBand startBand = grid.GetBand(start, out _);
        ElevationBand endBand = grid.GetBand(end, out CellWalkFlags endFlags);

        bool endWalkable = (endFlags & CellWalkFlags.Walkable) != 0
            && ((endFlags & CellWalkFlags.ChasmVoid) == 0 || (endFlags & CellWalkFlags.Bridge) != 0);
        bool bandOk = Math.Abs((int)endBand - (int)startBand) <= 1;

        if (endWalkable && bandOk)
        {
            if (StadiumMap == null || !ExceedsMaxChasmSpan(grid, start, end, 148f))
            {
                return end;
            }
        }

        // Clamp safely back to the furthest walkable point on the launch bank before the chasm/cliff edge
        Vector2 delta = end - start;
        float dist = delta.Length();
        if (dist < 1e-4f) return start;

        int steps = Math.Max(16, (int)MathF.Ceiling(dist / (ElevationGrid.CellSize * 0.35f)));
        Vector2 lastSafe = start;
        for (int s = 1; s <= steps; s++)
        {
            float t = (float)s / steps;
            Vector2 p = start + delta * t;
            ElevationBand pBand = grid.GetBand(p, out CellWalkFlags pFlags);
            bool pSafe = (pFlags & CellWalkFlags.Walkable) != 0
                && ((pFlags & CellWalkFlags.ChasmVoid) == 0 || (pFlags & CellWalkFlags.Bridge) != 0)
                && Math.Abs((int)pBand - (int)startBand) <= 1;
            if (!pSafe)
            {
                break;
            }
            lastSafe = p;
        }
        return lastSafe;
    }

    /// <summary>
    /// A rounded cliff corner can cancel a diagonal step completely and pin the player in open water. When that happens,
    /// keep whichever axis of the step is still walkable.
    /// </summary>
    private void SlidePastCorner(ref Attractor at, Vector2 from, Vector2 to)
    {
        Vector2 step = to - from;
        if (Vector2.DistanceSquared(at.Position, from) > 0.1f * step.LengthSquared()) return;
        Vector2 alongX = new(to.X, from.Y), alongY = new(from.X, to.Y);
        bool xFirst = MathF.Abs(step.X) >= MathF.Abs(step.Y);
        for (int k = 0; k < 2; k++)
        {
            bool useX = (k == 0) == xFirst;
            Vector2 target = useX ? alongX : alongY;
            if (Vector2.DistanceSquared(target, from) < 1e-6f || !Topology!.Elevation.CanTraverseStep(from, target, at.HorizonRadius, out _, out _)) continue;
            at.Position = target;
            at.Velocity = useX ? new Vector2(step.X / Dt, 0f) : new Vector2(0f, step.Y / Dt);
            return;
        }
    }

    /// <summary>Furthest point from <paramref name="start"/> towards <paramref name="end"/> before the body would touch an unbroken wall.</summary>
    private Vector2 StopBlinkAtWalls(Vector2 start, Vector2 end, float radius)
    {
        Vector2 delta = end - start;
        float dist = delta.Length();
        if (dist < 1e-4f) return start;
        Vector2 dir = delta / dist;
        const float step = 4f;
        float safe = 0f;
        for (float along = step; ; along += step)
        {
            float at = MathF.Min(along, dist);
            Vector2 from = start + dir * safe, to = start + dir * at;
            for (int w = 0; w < WallCount; w++)
            {
                ref readonly var wall = ref Walls[w];
                if (wall.Broken != 0) continue;
                Vector2 seg = wall.End - wall.Start;
                float segLenSq = seg.LengthSquared();
                if (segLenSq < 1e-4f) continue;
                float reach = MathF.Max(8f, radius + MathF.Max(4f, wall.Thickness * 0.5f));
                float toSq = PointToSegmentDistSq(to, wall.Start, seg, segLenSq);
                // A player already leaning on a wall may still blink away from it.
                bool closing = toSq < PointToSegmentDistSq(from, wall.Start, seg, segLenSq);
                if ((toSq <= reach * reach && closing) || SegmentsIntersect(from, to, wall.Start, wall.End)) return from;
            }
            safe = at;
            if (at >= dist) return end;
        }
    }

    private static bool ExceedsMaxChasmSpan(ElevationGrid grid, Vector2 start, Vector2 end, float maxChasmWidth)
    {
        Vector2 delta = end - start;
        float dist = delta.Length();
        if (dist <= maxChasmWidth) return false;

        const int samples = 32;
        float stepLen = dist / samples;
        float curRun = 0f;
        for (int s = 1; s < samples; s++)
        {
            Vector2 p = start + delta * ((float)s / samples);
            grid.GetBand(p, out CellWalkFlags flags);
            if ((flags & CellWalkFlags.ChasmVoid) != 0 && (flags & CellWalkFlags.Bridge) == 0)
            {
                curRun += stepLen;
                if (curRun > maxChasmWidth) return true;
            }
            else
            {
                curRun = 0f;
            }
        }
        return false;
    }

    /// <summary>
    /// Gravitational Lash (Slot 1 / BtnLash): yanks nearest target inside a 35-degree aim cone toward the
    /// orbital capture band, strips 1 ArmorPlate on armored mites/anchors, and records a TidalShearSegment for tether VFX.
    /// </summary>
    public int StepGravitationalLash(int attractorIdx, Vector2 aimDir, float range = 165f)
    {
        if ((uint)attractorIdx >= (uint)AttractorCount) return -1;
        ref readonly var at = ref Attractors[attractorIdx];
        if (at.Active == 0) return -1;

        float aimLen = aimDir.Length();
        Vector2 dir = aimLen > 1e-5f ? aimDir / aimLen : Vector2.UnitX;
        const float cosHalfCone = 0.81915204f; // cos(35 degrees)
        float rangeSq = range * range;

        int bestCombatIdx = -1;
        float bestCombatDistSq = float.MaxValue;
        int bestAnyIdx = -1;
        float bestAnyDistSq = float.MaxValue;
        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref readonly var b = ref Bodies[bi];
            if (b.Alive == 0 || b.Class == BodyClass.Ballistic) continue;
            if (StadiumMap != null && !StadiumMap.BossAwakened && b.VisualType == BioVisual.MitoticLeviathan) continue;

            Vector2 toBody = b.Position - at.Position;
            float dSq = toBody.LengthSquared();
            if (dSq < 1e-4f || dSq > rangeSq) continue;

            bool isCombat = b.Class == BodyClass.Hazard || b.Class == BodyClass.Tethered || b.Class == BodyClass.Apex || b.ArmorPlates > 0;
            if (isCombat)
            {
                if (dSq >= bestCombatDistSq) continue;
            }
            else if (bestCombatIdx >= 0 || dSq >= bestAnyDistSq)
            {
                continue;
            }

            float dist = MathF.Sqrt(dSq);
            float cosAngle = Vector2.Dot(toBody / dist, dir);
            if (cosAngle < cosHalfCone) continue;

            if (IsBlockedBySolidBasalt(at.Position, b.Position)) continue;

            if (isCombat)
            {
                bestCombatDistSq = dSq;
                bestCombatIdx = bi;
            }
            else
            {
                bestAnyDistSq = dSq;
                bestAnyIdx = bi;
            }
        }
        int bestIdx = bestCombatIdx >= 0 ? bestCombatIdx : bestAnyIdx;

        Vector2 segEnd;
        if (bestIdx >= 0)
        {
            ref var target = ref Bodies[bestIdx];
            Vector2 toAt = at.Position - target.Position;
            float dist = toAt.Length();
            if (dist > 1e-4f)
            {
                Vector2 pullDir = toAt / dist;
                float desiredDist = at.HorizonRadius * 2.2f + 10f;
                float pullStep = MathF.Max(0f, MathF.Min(dist - desiredDist, range * 0.45f));
                if (target.Class == BodyClass.Tethered)
                {
                    target.Strain += 1.25f;
                    target.Position = ClampToBounds(target.Position + pullDir * MathF.Min(pullStep, 22f));
                }
                else
                {
                    target.Position = ClampToBounds(target.Position + pullDir * pullStep);
                    target.Velocity += pullDir * 180f;
                }
            }

            if (target.ArmorPlates > 0)
            {
                target.ArmorPlates--;
                target.MassResistance = MathF.Max(0.35f, target.MassResistance * 0.72f);
                Emit(PhysEventKind.ArmorStripped, attractorIdx, bestIdx, target.EntityId, target.Class, target.VisualType, target.Mass, target.Position);
            }
            else if ((Campaign is { } campaign && bestIdx == AbyssalCampaign.BossBodyIndex && target.EntityId == campaign.BossEntityId) ||
                     (Orbital is { } orbital && bestIdx == OrbitalCampaign.BossBodyIndex && target.EntityId == orbital.BossEntityId))
            {
                // Record a genuine post-plate hit; the campaign damage pass still
                // enforces the feed/charge and phase-introduction vulnerability gates.
                if (_campaignLashTick != Tick) { _campaignLashTick = Tick; _campaignLashHits = 0; }
                _campaignLashHits++;
            }

            segEnd = target.Position;
        }
        else
        {
            segEnd = ClampToBounds(at.Position + dir * range);
        }

        var lashSeg = new TidalShearSegment
        {
            Start = at.Position,
            End = segEnd,
            AttractorA = (byte)attractorIdx,
            AttractorB = (byte)attractorIdx,
            TensionG = 3.5f,
            StripRate = 0f,
        };

        if (_lashShearTick != Tick)
        {
            _lashShearLineCount = 0;
            _lashShearTick = Tick;
        }
        if (_lashShearLineCount < _lashShearLines.Length)
        {
            _lashShearLines[_lashShearLineCount++] = lashSeg;
        }
        if (ShearLineCount < MaxShearLines)
        {
            ShearLines[ShearLineCount++] = lashSeg;
        }

        return bestIdx;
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

        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0) continue;

            if (b.OrbitState == 1 && b.Anchor == attractorIdx)
            {
                b.Position = ClampToBounds(b.Position + delta);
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
        // Prediction attractors must not consume orbiting matter or report a collapse combo.
        if (!(at.HorizonRadius > 0f)) return 0;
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
            if (b.Alive == 0 || (b.Class != BodyClass.Hazard && b.Class != BodyClass.Apex && b.VisualType != BioVisual.BioticGenerator)) continue;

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

        // Quasar Lance also strains DestructibleCrust crystal gates intersected by the beam
        for (int w = 0; w < WallCount; w++)
        {
            ref var wall = ref Walls[w];
            if (wall.Broken != 0 || wall.Kind != WallKind.DestructibleCrust) continue;
            Vector2 mid = (wall.Start + wall.End) * 0.5f;
            bool hitsWall = SegmentsIntersect(at.Position, endPos, wall.Start, wall.End);
            if (!hitsWall && segLenSq > 1e-4f)
            {
                float tw = Math.Clamp(Vector2.Dot(mid - at.Position, seg) / segLenSq, 0f, 1f);
                Vector2 close = at.Position + seg * tw;
                float effW = halfWidth + MathF.Max(8f, wall.Thickness * 0.5f);
                hitsWall = Vector2.DistanceSquared(mid, close) <= effW * effW;
            }
            if (hitsWall)
            {
                wall.Strain += 42f * MathF.Max(0.1f, damageMult) * Dt;
                if (wall.Strain >= wall.BreakThreshold)
                {
                    ShatterWall(w, ref wall, attractorIdx);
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

    private void Emit(PhysEventKind k, int a, int bi, uint id, BodyClass c, byte visualType, float mass, Vector2 pos = default, float value = 0f)
    {
        if (_eventsTick != Tick)
        {
            EventCount = 0;
            _eventsTick = Tick;
        }
        AppendEvent(k, a, bi, id, c, visualType, mass, pos, value);
    }

    private void AppendEvent(PhysEventKind k, int a, int bi, uint id, BodyClass c, byte visualType, float mass, Vector2 pos, float value)
    {
        if (EventCount >= MaxEvents) return;
        Events[EventCount++] = new PhysEvent
        {
            Kind = k, AttractorIndex = a, BodyIndex = bi, EntityId = id, BodyClass = c, VisualType = visualType, Mass = mass, Position = pos, Value = value
        };
    }

    private void StepLensingAndAnnihilationTimers()
    {
        for (int i = 0; i < LensingWellCount; i++)
        {
            if (LensingWells[i].TicksRemaining > 0) LensingWells[i].TicksRemaining--;
            if (LensingWells[i].TicksRemaining == 0)
            {
                LensingWells[i] = LensingWells[--LensingWellCount];
                i--;
            }
        }
        for (int i = 0; i < AnnihilationPointCount; i++)
        {
            if (AnnihilationPoints[i].TicksRemaining > 0) AnnihilationPoints[i].TicksRemaining--;
            if (AnnihilationPoints[i].TicksRemaining == 0)
            {
                AnnihilationPoints[i] = AnnihilationPoints[--AnnihilationPointCount];
                i--;
            }
        }
    }

    private void RecordAttractorTrailsAndDetectInterference()
    {
        for (int a = 0; a < AttractorCount; a++)
        {
            ref readonly var at = ref Attractors[a];
            if (at.Active == 0) continue;
            byte cnt = OrbitalTrailCounts[a];
            bool shouldPush = cnt == 0;
            if (!shouldPush)
            {
                Vector2 last = GetOrbitalTrailPoint(a, 0);
                shouldPush = Vector2.DistanceSquared(last, at.Position) >= 16f || (Tick % 4 == 0 && Vector2.DistanceSquared(last, at.Position) >= 0.25f);
            }
            if (shouldPush)
            {
                byte head = OrbitalTrailHeads[a];
                OrbitalTrails[a * TrailHistoryLen + head] = at.Position;
                OrbitalTrailHeads[a] = (byte)((head + 1) % TrailHistoryLen);
                if (cnt < TrailHistoryLen) OrbitalTrailCounts[a] = (byte)(cnt + 1);
            }
        }

        // Detect crossing orbital trail segments between active attractor pairs
        for (int a = 0; a < AttractorCount; a++)
        {
            if (Attractors[a].Active == 0 || OrbitalTrailCounts[a] < 2) continue;
            Vector2 aCurr = GetOrbitalTrailPoint(a, 0);
            Vector2 aPrev = GetOrbitalTrailPoint(a, 1);
            if (Vector2.DistanceSquared(aCurr, aPrev) < 1e-2f) continue;

            for (int b = a + 1; b < AttractorCount; b++)
            {
                if (Attractors[b].Active == 0 || OrbitalTrailCounts[b] < 2) continue;
                bool hasResonanceTrigger = ((Attractors[a].AbilityFlags | Attractors[b].AbilityFlags) & Attractor.FlagGravitonBurst) != 0
                                        || (Attractors[a].Spin + Attractors[b].Spin) >= 20f;
                if (!hasResonanceTrigger) continue;

                int bSegs = Math.Min((int)OrbitalTrailCounts[b] - 1, 24);
                for (int k = 0; k < bSegs; k++)
                {
                    Vector2 b0 = GetOrbitalTrailPoint(b, k);
                    Vector2 b1 = GetOrbitalTrailPoint(b, k + 1);
                    if (Vector2.DistanceSquared(b0, b1) < 1e-2f) continue;
                    if (SegmentsIntersectPoint(aPrev, aCurr, b0, b1, out Vector2 crossPos))
                    {
                        bool duplicate = false;
                        for (int ap = 0; ap < AnnihilationPointCount; ap++)
                        {
                            if (Vector2.DistanceSquared(AnnihilationPoints[ap].Position, crossPos) < 48f * 48f)
                            {
                                duplicate = true;
                                break;
                            }
                        }
                        if (!duplicate)
                        {
                            AddAnnihilationPoint(new AnnihilationPoint
                            {
                                Position = crossPos,
                                GravityShiftG = 4.2f,
                                Radius = 180f,
                                AttractorA = (byte)a,
                                AttractorB = (byte)b,
                                TicksRemaining = 180,
                            });
                            Emit(PhysEventKind.GravityShift, a, -1, 0u, BodyClass.Sub, 0, 4.2f, crossPos, 4.2f);
                        }
                        break;
                    }
                }
            }
        }
    }

    private void BuildTidalShearLines()
    {
        ShearLineCount = 0;
        if (_lashShearTick == Tick)
        {
            for (int l = 0; l < _lashShearLineCount && ShearLineCount < MaxShearLines; l++)
            {
                ShearLines[ShearLineCount++] = _lashShearLines[l];
            }
        }
        else
        {
            _lashShearLineCount = 0;
        }
        const float minD = 120f;
        const float maxD = 680f;
        const float minDSq = minD * minD;
        const float maxDSq = maxD * maxD;

        for (int a = 0; a < AttractorCount && ShearLineCount < MaxShearLines; a++)
        {
            ref readonly var atA = ref Attractors[a];
            if (atA.Active == 0) continue;
            for (int b = a + 1; b < AttractorCount && ShearLineCount < MaxShearLines; b++)
            {
                ref readonly var atB = ref Attractors[b];
                if (atB.Active == 0) continue;

                bool bracketTarget = false;
                for (int bi = 0; bi < BodyCount; bi++)
                {
                    ref readonly var body = ref Bodies[bi];
                    if (body.Alive == 0) continue;
                    if (body.Class != BodyClass.Apex && body.Class != BodyClass.Hazard && body.Mass < 10f) continue;

                    float dASq = Vector2.DistanceSquared(atA.Position, body.Position);
                    if (dASq < minDSq || dASq > maxDSq) continue;
                    float dBSq = Vector2.DistanceSquared(atB.Position, body.Position);
                    if (dBSq < minDSq || dBSq > maxDSq) continue;

                    bracketTarget = true;
                    break;
                }

                if (!bracketTarget) continue;

                float spinSum = MathF.Abs(atA.Spin) + MathF.Abs(atB.Spin);
                float vRel = (atA.Velocity - atB.Velocity).Length();
                float tensionG = Math.Clamp(1.2f + spinSum * 0.05f + vRel * 0.01f, 1.5f, 9.8f);
                float stripRate = MathF.Max(1.0f, 0.55f * tensionG);

                ShearLines[ShearLineCount++] = new TidalShearSegment
                {
                    Start = atA.Position,
                    End = atB.Position,
                    AttractorA = (byte)a,
                    AttractorB = (byte)b,
                    TensionG = tensionG,
                    StripRate = stripRate,
                };
            }
        }
    }

    private void ApplyTidalShearAndAnnihilationEffects()
    {
        for (int s = 0; s < ShearLineCount; s++)
        {
            ref readonly var seg = ref ShearLines[s];
            if (seg.AttractorA == seg.AttractorB || seg.StripRate <= 0f) continue;
            Vector2 ab = seg.End - seg.Start;
            float abLenSq = ab.LengthSquared();
            if (abLenSq < 1e-4f) continue;
            float abLen = MathF.Sqrt(abLenSq);
            Vector2 shearDir = ab / abLen;
            bool hasNucleusShear = ((Attractors[seg.AttractorA].AbilityFlags | Attractors[seg.AttractorB].AbilityFlags) & Attractor.FlagNucleusShear) != 0;

            for (int bi = 0; bi < BodyCount; bi++)
            {
                ref var b = ref Bodies[bi];
                if (b.Alive == 0 || b.Class == BodyClass.Ballistic) continue;

                float t = Math.Clamp(Vector2.Dot(b.Position - seg.Start, ab) / abLenSq, 0f, 1f);
                Vector2 closest = seg.Start + ab * t;
                float effW = b.Class == BodyClass.Apex ? MathF.Max(ShearWidth, ShearWidth + HazardRadius(b.Mass) * 0.35f) : ShearWidth;
                if (Vector2.DistanceSquared(b.Position, closest) > effW * effW) continue;

                if (b.Class == BodyClass.Apex || b.Class == BodyClass.Hazard || b.Class == BodyClass.Tethered)
                {
                    float stripDelta = seg.StripRate * Dt * (hasNucleusShear ? 1.5f : 1.0f);
                    b.MassResistance = MathF.Max(0.35f, b.MassResistance - stripDelta);
                    b.Strain = Math.Clamp(b.Strain + stripDelta * 0.06f, 0f, 1.5f);
                    if (Tick % 20 == 0 && b.ArmorPlates > 0) b.ArmorPlates--;
                    Emit(PhysEventKind.TidalShearCrit, seg.AttractorA, bi, b.EntityId, b.Class, b.VisualType, b.Mass, b.Position, 14240f);
                }
                else if (b.Class == BodyClass.Sub || b.Class == BodyClass.Debris)
                {
                    b.Velocity += shearDir * (seg.TensionG * 160f * Dt);
                    float sp = b.Velocity.LengthSquared();
                    if (sp > MaxSpeed * MaxSpeed) b.Velocity *= MaxSpeed / MathF.Sqrt(sp);
                }
            }
        }

        for (int ap = 0; ap < AnnihilationPointCount; ap++)
        {
            ref readonly var pt = ref AnnihilationPoints[ap];
            if (pt.TicksRemaining == 0) continue;
            float rSq = pt.Radius * pt.Radius;
            for (int bi = 0; bi < BodyCount; bi++)
            {
                ref var b = ref Bodies[bi];
                if (b.Alive == 0) continue;
                if (b.Class != BodyClass.Apex && b.Class != BodyClass.Hazard && b.Class != BodyClass.Tethered) continue;
                if (Vector2.DistanceSquared(b.Position, pt.Position) <= rSq)
                {
                    b.MassResistance = MathF.Max(0.35f, b.MassResistance - 0.35f * Dt);
                    b.Strain = Math.Clamp(b.Strain + 0.40f * Dt, 0f, 1.5f);
                }
            }
        }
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
