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
    public AbyssalTrenchMap? AbyssalMap { get; private set; }

    public void BindAbyssalMap(AbyssalTrenchMap map) => AbyssalMap = map;

    public void TriggerCavitationDash(Vector2 origin, Vector2 dir, float distance, float radius = 60f)
    {
        if (AbyssalMap == null) return;
        Vector2 end = origin + dir * distance;
        for (int br = 0; br < AbyssalMap.BarrierCount; br++)
        {
            ref var barrier = ref AbyssalMap.Barriers[br];
            if (barrier.Broken != 0) continue;

            Vector2 mid = (barrier.Start + barrier.End) * 0.5f;
            Vector2 ab = end - origin;
            float abLenSq = ab.LengthSquared();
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

    private readonly int[] _query;
    private readonly int[] _free;
    private int _freeCount;
    private readonly Worker[] _workers;
    private readonly CountdownEvent _latch = new(1);
    private readonly int _workerCount;
    private readonly Action<int> _parallelBody;
    private readonly int _chunk;
    private DetRng _rng;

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
        for (int i = 0; i < BodyCount; i++)
        {
            var s = spawn[i];
            Bodies[i] = new AttractableBody
            {
                Position = s.Position, Velocity = s.Velocity, MassResistance = s.MassResistance, Mass = s.RelativeMass,
                Anchor = s.AnchorIndex, EntityId = s.EntityId, VisualType = s.VisualType, Alive = 1,
                Class = (BodyClass)(byte)s.Class,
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

    public void Step()
    {
        Debug.Assert((uint)BodyCount <= (uint)Bodies.Length, "BodyCount out of bounds.");
        Debug.Assert((uint)AttractorCount <= MaxAttractors, "AttractorCount out of bounds.");
        EventCount = 0;
        for (int a = 0; a < AttractorCount; a++)
        {
            ref var at = ref Attractors[a];
            if (at.Active == 0) continue;
            Debug.Assert(float.IsFinite(at.Position.X) && float.IsFinite(at.Position.Y) && double.IsFinite(at.Log10Mass), "Attractor state must remain finite.");
            at.Position += at.Velocity * Dt;
            at.Position = Vector2.Clamp(at.Position, new Vector2(-ScaleTiers.WorldExtent), new Vector2(ScaleTiers.WorldExtent));
            if (at.InvulnTicks > 0) at.InvulnTicks--;

            if (TierIndex == 2 && AbyssalMap != null)
            {
                // Vent plumes on attractors
                for (int v = 0; v < AbyssalMap.VentCount; v++)
                {
                    ref readonly var vent = ref AbyssalMap.Vents[v];
                    float d = Vector2.Distance(at.Position, vent.Position);
                    if (d <= vent.PlumeRadius && d > 1e-4f)
                    {
                        float falloff = 1f - d / vent.PlumeRadius;
                        float cycle = 0.6f + 0.4f * MathF.Sin((2f * MathF.PI * (Tick + (ulong)vent.PhaseOffsetTicks)) / Math.Max(1, vent.PulsePeriodTicks));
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

            if (b.Class == BodyClass.Apex || b.Class == BodyClass.Hazard)
            {
                if (b.VisualType == BioVisual.MitoticDaughter)
                {
                    float phase = b.Strain + (b.Anchor < 0 ? MathF.PI : 0f);
                    Vector2 offset = new Vector2(MathF.Cos(phase), MathF.Sin(phase)) * 28f;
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
                    midpoint = Vector2.Clamp(midpoint + b.Velocity * Dt, new Vector2(-E + 28f), new Vector2(E - 28f));
                    b.Strain += 1.8f * Dt;
                    float nextPhase = b.Strain + (b.Anchor < 0 ? MathF.PI : 0f);
                    b.Position = midpoint + new Vector2(MathF.Cos(nextPhase), MathF.Sin(nextPhase)) * 28f;
                    continue;
                }

                if (b.VisualType == BioVisual.ViralCapsid)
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

                b.Position += b.Velocity * Dt;
                Bounce(ref b, E);
                continue;
            }

            Vector2 acc = Vector2.Zero;
            if (b.Class == BodyClass.Sub || b.Class == BodyClass.Debris)
            {
                float wavePhase = (b.EntityId & 0x7F) * 0.25f + Tick * 0.035f + (b.Position.X * 0.008f - b.Position.Y * 0.006f);
                acc += new Vector2(MathF.Cos(wavePhase), MathF.Sin(wavePhase * 1.13f)) * 55f;
            }

            if (TierIndex == 2 && AbyssalMap != null)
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
                        float cycle = 0.6f + 0.4f * MathF.Sin((2f * MathF.PI * (Tick + (ulong)vent.PhaseOffsetTicks)) / Math.Max(1, vent.PulsePeriodTicks));
                        acc += vent.PlumeDirection * (vent.PlumeForce * falloff * cycle * 45f);
                    }
                }
            }

            float strainGain = 0f;
            int closestAttractor = -1;
            float closestDistSq = float.MaxValue;
            float closestDist = 0f;
            Vector2 closestRhat = Vector2.Zero;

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
                    strainGain += radial + 7.5f * falloff;
                    continue;
                }

                Vector2 that = new(-rhat.Y, rhat.X);
                float swirlBell = falloff * Math.Clamp((dist - effHorizon * 0.85f) / (effHorizon * 4.5f), 0f, 1f);
                float wellPull = radial + (95f + 45f * falloff) * falloff;
                float swirlAccel = (at.Spin * 8.0f + 85f) * swirlBell;
                acc += rhat * wellPull + that * swirlAccel;
            }

            if (b.Class == BodyClass.Tethered)
            {
                if (b.VisualType == BioVisual.Mitochondrion)
                {
                    float mPhase = (b.EntityId & 0x7F) * 0.2f + Tick * 0.03f;
                    b.Position += new Vector2(MathF.Cos(mPhase), MathF.Sin(mPhase * 1.15f)) * (28f * Dt);
                }

                if (b.Anchor >= 0 && b.Anchor < BodyCount && bodies[b.Anchor].Alive != 0 && (b.VisualType != BioVisual.LipidMembrane || b.Anchor == 0))
                {
                    ref readonly var anchor = ref bodies[b.Anchor];
                    b.Position += anchor.Velocity * Dt;
                    Vector2 toAnchor = anchor.Position - b.Position;
                    float anchorDist = toAnchor.Length();
                    if (anchorDist > 120f)
                    {
                        b.Position += (toAnchor / anchorDist) * ((anchorDist - 120f) * 0.1f);
                    }
                    Bounce(ref b, E);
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
            b.Velocity = v;
            b.Position += v * Dt;
            Bounce(ref b, E);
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
    private void ResolveHorizons()
    {
        // Mitotic Leviathan tidal strain and binary cleavage check across influence radii
        for (int bi = 0; bi < BodyCount; bi++)
        {
            ref var b = ref Bodies[bi];
            if (b.Alive == 0 || b.VisualType != BioVisual.MitoticLeviathan) continue;
            for (int a = 0; a < AttractorCount; a++)
            {
                ref readonly var at = ref Attractors[a];
                if (at.Active == 0) continue;
                float dSq = Vector2.DistanceSquared(b.Position, at.Position);
                if (dSq <= at.InfluenceRadius * at.InfluenceRadius)
                {
                    b.Strain += (at.PullThreshold / MathF.Max(1e-4f, b.MassResistance)) * 0.45f * Dt;
                    if (b.Strain >= 0.5f)
                    {
                        CleaveMitoticLeviathan(bi, ref b);
                        break;
                    }
                }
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

        for (int a = 0; a < AttractorCount; a++)
        {
            ref var at = ref Attractors[a];
            if (at.Active == 0) continue;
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
                        if (dSq <= hSq && b.VisualType != BioVisual.MitoticLeviathan && b.VisualType != AbyssalVisual.AbyssalBehemoth) Consume(a, ref at, bi, ref b);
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

    private void CleaveMitoticLeviathan(int bi, ref AttractableBody b)
    {
        Vector2 center = b.Position;
        Vector2 baseVel = b.Velocity;
        b.VisualType = BioVisual.MitoticDaughter;
        b.Mass = 25f;
        b.MassResistance = 42f;
        b.Strain = 0f;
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
                EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (int)(0x900000 + slot)),
                VisualType = BioVisual.MitoticDaughter,
                Class = BodyClass.Apex,
                Alive = 1,
            };
        }
    }

    private void Consume(int a, ref Attractor at, int bi, ref AttractableBody b)
    {
        b.Alive = 0;
        if (b.VisualType == BioVisual.LipidMembrane)
        {
            WeakenLipidNeighbors(bi);
        }
        float r = ScaleRebaser.RadiusFor(TierIndex, at.Log10Mass);
        float taper = MathF.Max(0.5f, 1f - 0.05f * (r - 1f));
        float tierTaper = 1f / (1f + 0.22f * (TierIndex - 1));
        at.Log10Mass += b.Mass * MassGainPerRel * at.GainMultiplier * taper * tierTaper;
        float essenceMult = b.VisualType == BioVisual.Lysosome ? 2.5f : 1.0f;
        at.DarkEssence += b.Mass * EssencePerRel * essenceMult;
        if (_freeCount < _free.Length) _free[_freeCount++] = bi;
        Emit(PhysEventKind.Consumed, a, bi, b.EntityId, b.Class, b.VisualType, b.Mass);
    }

    /// <summary>Mass Shedding: strips outer accretion mass as collectible debris; knocks the attractor away.</summary>
    private void ShedHit(int a, ref Attractor at, int bi, ref AttractableBody hz)
    {
        double baseShed = hz.VisualType == BioVisual.Lysosome ? ShedDecades * 1.25 : ShedDecades;
        double loss = baseShed * (1.0 - at.ShedResist);
        at.Log10Mass -= loss;
        at.InvulnTicks = ShedInvulnTicks;
        Vector2 away = at.Position - hz.Position;
        float len = away.Length();
        away = len > 1e-4f ? away / len : new Vector2(1, 0);
        at.Velocity += away * 120f;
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

    private void Emit(PhysEventKind k, int a, int bi, uint id, BodyClass c, byte visualType, float mass)
    {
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
