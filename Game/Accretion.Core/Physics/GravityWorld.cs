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
        Bodies = new AttractableBody[capacity];
        Grid = new SpatialHashGrid(capacity);
        _query = new int[capacity];
        _free = new int[capacity];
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
        BodyCount = Math.Min(spawn.Length, Bodies.Length);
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
        }

        switch (Mode)
        {
            case IntegratorMode.Sequential: IntegrateRange(0, BodyCount); break;
            case IntegratorMode.ParallelFor:
                Parallel.For(0, (BodyCount + _chunk - 1) / _chunk, _parallelBody);
                break;
            default: IntegratePooled(); break;
        }

        // Post-integrate pass: emit TetherBroken deterministically
        for (int i = 0; i < BodyCount; i++)
        {
            if (Bodies[i].Strain < 0f)
            {
                Bodies[i].Strain = 0f;
                Emit(PhysEventKind.TetherBroken, 0, i, Bodies[i].EntityId, Bodies[i].Class, Bodies[i].Mass);
            }
        }

        Grid.Rebuild(Bodies, BodyCount);
        ResolveHorizons();
        Tick++;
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
                b.Position += b.Velocity * Dt;
                Bounce(ref b, E);
                continue;
            }

            Vector2 acc = Vector2.Zero;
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

                if (b.Class == BodyClass.Tethered) { strainGain += radial; continue; }

                Vector2 rhat = dist > 1e-4f ? d / dist : Vector2.Zero;
                Vector2 that = new(-rhat.Y, rhat.X);
                float falloff = 1f - dist / at.InfluenceRadius;
                float swirlBell = falloff * Math.Clamp((dist - effHorizon * 1.2f) / (effHorizon * 3.0f), 0f, 1f);
                acc += rhat * radial + that * (at.Spin * swirlBell);

                if (dSq < closestDistSq)
                {
                    closestDistSq = dSq;
                    closestDist = dist;
                    closestRhat = rhat;
                    closestAttractor = a;
                }
            }

            if (b.Class == BodyClass.Tethered)
            {
                if (b.Anchor >= 0 && b.Anchor < BodyCount && bodies[b.Anchor].Alive != 0)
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

                if (strainGain > 0f) b.Strain += strainGain * Dt; else b.Strain = MathF.Max(0f, b.Strain - 0.5f * Dt);
                if (b.Strain >= b.MassResistance * TetherBreakStrain)
                {
                    b.Class = BodyClass.Sub;
                    b.Strain = -1f;
                }
                continue;
            }

            Vector2 v = b.Velocity * drag + acc * Dt;

            if ((b.Class == BodyClass.Sub || b.Class == BodyClass.Debris) && closestAttractor >= 0)
            {
                ref readonly var domAt = ref Attractors[closestAttractor];
                float dampThreshold = domAt.InfluenceRadius * 0.6f;
                if (closestDist < dampThreshold && closestDistSq > 1e-6f)
                {
                    Vector2 vRel = v - domAt.Velocity;
                    float vRadial = Vector2.Dot(vRel, closestRhat);
                    Vector2 vRadVec = closestRhat * vRadial;
                    Vector2 vTanVec = vRel - vRadVec;
                    float vTanSpeed = vTanVec.Length();

                    float dampFactor = Math.Clamp(1f - (closestDist / dampThreshold), 0f, 1f);
                    float tanDamp = MathF.Max(0f, 1f - (3.5f + 5.5f * dampFactor) * Dt);
                    float bledSpeed = vTanSpeed * (1f - tanDamp);
                    vTanVec *= tanDamp;

                    float redirect = bledSpeed * (0.35f + 0.35f * dampFactor);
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
        for (int a = 0; a < AttractorCount; a++)
        {
            ref var at = ref Attractors[a];
            if (at.Active == 0) continue;
            float queryR = at.HorizonRadius + 40f; // covers hazard radii
            int n = Grid.Query(at.Position, queryR, _query);
            float hSq = at.HorizonRadius * at.HorizonRadius;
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
                        if (dSq <= hSq) Consume(a, ref at, bi, ref b);
                    }
                    else
                    {
                        float hr = (b.Class == BodyClass.Apex ? 1.5f : 1f) * HazardRadius(b.Mass);
                        float rr = at.HorizonRadius + hr;
                        if (dSq <= rr * rr && at.InvulnTicks == 0) ShedHit(a, ref at, bi, ref b);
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

    private void Consume(int a, ref Attractor at, int bi, ref AttractableBody b)
    {
        b.Alive = 0;
        float r = ScaleRebaser.RadiusFor(TierIndex, at.Log10Mass);
        float taper = MathF.Max(0.5f, 1f - 0.05f * (r - 1f));
        at.Log10Mass += b.Mass * MassGainPerRel * at.GainMultiplier * taper;
        at.DarkEssence += b.Mass * EssencePerRel;
        if (_freeCount < _free.Length) _free[_freeCount++] = bi;
        Emit(PhysEventKind.Consumed, a, bi, b.EntityId, b.Class, b.Mass);
    }

    /// <summary>Mass Shedding: strips outer accretion mass as collectible debris; knocks the attractor away.</summary>
    private void ShedHit(int a, ref Attractor at, int bi, ref AttractableBody hz)
    {
        double loss = ShedDecades * (1.0 - at.ShedResist);
        at.Log10Mass -= loss;
        at.InvulnTicks = ShedInvulnTicks;
        Vector2 away = at.Position - hz.Position;
        float len = away.Length();
        away = len > 1e-4f ? away / len : new Vector2(1, 0);
        at.Velocity += away * 120f;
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
        Emit(PhysEventKind.ShedHit, a, bi, hz.EntityId, hz.Class, hz.Mass);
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

    private void Emit(PhysEventKind k, int a, int bi, uint id, BodyClass c, float mass)
    {
        if (EventCount >= MaxEvents) return;
        Events[EventCount++] = new PhysEvent { Kind = k, AttractorIndex = a, BodyIndex = bi, EntityId = id, BodyClass = c, Mass = mass };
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
