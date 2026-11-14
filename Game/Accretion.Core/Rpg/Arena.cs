using System.Diagnostics;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Scale;
using Accretion.Core.World;

namespace Accretion.Core.Rpg;

public struct SkillCastEvent
{
    public uint Tick;
    public byte PlayerId;
    public byte Slot;
    public Vector2 Aim;
}

public struct CoreDropEvent { public uint Tick; public int SingularityId; public int CoreId; }

public readonly record struct DamagePayload(int SourceId, int TargetId, double MassLossDecades, Vector2 KnockbackImpulse, bool IsLeaderBounty);

/// <summary>
/// One tier's simulation: GravityWorld + every singularity (player and AI rivals) sharing the same Attractor ruleset.
/// Allocation-free in steady state apart from rare draft/level-up events.
/// </summary>
public sealed class Arena
{
    public const int MaxMembers = GravityWorld.MaxAttractors;
    public const double CriticalMassMargin = 0.20; // fraction of a tier band below the floor => collapse
    public const double EssenceGainScale = 0.22; // paces Dark Essence level-ups across a 12-15 min run

    /// <summary>Minimum Log10Mass before a singularity in <paramref name="tier"/> collapses.</summary>
    public static double CriticalMassFloor(int tier) =>
        ScaleTiers.FloorLog10Mass(tier) - CriticalMassMargin * ScaleTiers.DecadesPerTier;

    public readonly int TierIndex;
    public readonly ulong WorldSeed;
    public readonly GravityWorld World;
    public readonly List<Singularity> Members = new(MaxMembers);
    public readonly InputCmd[] Inputs = new InputCmd[MaxMembers];
    public readonly RivalBrain?[] Brains = new RivalBrain?[MaxMembers];
    public readonly SkillCastEvent[] SkillEvents = new SkillCastEvent[64];
    public int SkillEventCount;
    public readonly CoreDropEvent[] CoreDrops = new CoreDropEvent[16];
    public int CoreDropCount;
    public uint Tick;
    public int LeaderId = -1;
    public bool AllowRivalMovement { get; set; } = true;
    private DetRng _rng;

    public Arena(int tier, ulong worldSeed, int bodyCount = TierSpawner.DefaultCount, IntegratorMode mode = IntegratorMode.Pooled)
    {
        if (!ScaleTiers.IsValid(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        if (bodyCount <= 0) throw new ArgumentOutOfRangeException(nameof(bodyCount));
        TierIndex = tier; WorldSeed = worldSeed;
        World = new GravityWorld(tier, worldSeed) { Mode = mode };
        if (tier == 2) World.BindAbyssalMap(AbyssalTrenchGenerator.Generate(worldSeed, ScaleTiers.WorldExtent));
        World.LoadTopology(TierSpawner.GenerateTopology(worldSeed, tier, bodyCount));
        _rng = new DetRng(DetRng.Mix(worldSeed ^ 0x51ED270BUL, (ulong)tier));
    }

    public int Join(Singularity s, Vector2 pos, bool ai = false)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y)) throw new ArgumentException("Spawn position must be finite.", nameof(pos));
        s.TierIndex = TierIndex;
        for (int i = 0; i < Members.Count; i++)
        {
            if (Members[i].Id == -1 && World.Attractors[i].Active == 0)
            {
                Members[i] = s;
                World.Attractors[i] = new Attractor { Id = i, Position = pos, Active = 1 };
                s.ToAttractor(ref World.Attractors[i]);
                Brains[i] = (ai || s.IsRival) ? new RivalBrain(s, DetRng.Mix(WorldSeed, (ulong)s.Id + 77)) : null;
                return i;
            }
        }
        if (Members.Count >= MaxMembers) throw new InvalidOperationException("Arena has reached MaxMembers.");
        var a = new Attractor { Position = pos };
        int idx = World.AddAttractor(a);
        s.ToAttractor(ref World.Attractors[idx]);
        Members.Add(s);
        if (ai || s.IsRival) Brains[idx] = new RivalBrain(s, DetRng.Mix(WorldSeed, (ulong)s.Id + 77));
        return idx;
    }

    /// <summary>Removes a singularity from this tier (tier ascension), leaving an inert placeholder to keep attractor indices stable.</summary>
    public void Detach(int idx)
    {
        if ((uint)idx >= (uint)Members.Count) throw new ArgumentOutOfRangeException(nameof(idx));
        Members[idx] = new Singularity(-1, Archetype.KerrVortex, false, 0) { Alive = false };
        Brains[idx] = null;
        World.Attractors[idx].Active = 0;
    }

    public int IndexOf(Singularity s) => Members.IndexOf(s);

    public ref Attractor AttractorOf(int idx) => ref World.Attractors[idx];

    public float Dist(int a, int b) => Vector2.Distance(World.Attractors[a].Position, World.Attractors[b].Position);

    public void Step()
    {
        SkillEventCount = 0; CoreDropCount = 0;
        UpdateLeader();
        int preStepAscendMask = 0;
        for (int i = 0; i < Members.Count; i++)
            if (Members[i].Alive && ScaleRebaser.TierForMass(Members[i].Log10Mass) > TierIndex)
                preStepAscendMask |= 1 << i;

        for (int i = 0; i < Members.Count; i++)
        {
            var s = Members[i];
            if (!s.Alive) { World.Attractors[i].Active = 0; continue; }
            InputCmd cmd = Brains[i] is { } brain ? brain.Decide(this, i) : Inputs[i];
            s.RecomputeStats();
            s.ToAttractor(ref World.Attractors[i]);
            if (s.DraftOpen)
            {
                if ((cmd.Buttons & InputCmd.BtnDraft1) != 0) s.PickDraft(0);
                else if ((cmd.Buttons & InputCmd.BtnDraft2) != 0) s.PickDraft(1);
                else if ((cmd.Buttons & InputCmd.BtnDraft3) != 0) s.PickDraft(2);
            }
            ushort justPressed = (ushort)(cmd.Buttons & ~s.PrevButtons);
            s.PrevButtons = cmd.Buttons;
            for (int slot = 0; slot < Defs.SkillSlots; slot++)
                if ((justPressed & (1 << slot)) != 0 && s.Cooldowns[slot] == 0) Cast(i, s, slot, cmd);
            if (s.JetTicks > 0)
            {
                Vector2 targetDir = ResolveLanceTargetDir(i, cmd);
                s.LanceDir = RotateTowards(s.LanceDir, targetDir, 2.4f * GravityWorld.Dt);
                World.StepQuasarLance(i, s.LanceDir, s.Stats.RailDamageMult);
            }
            ApplyMovement(i, s, cmd);
            s.TickTimers();
            if (s.HasSynergy(MutationTag.Defense) && Tick % 300 == 0 && s.PhaseParryTicks == 0)
                s.PhaseParryTicks = 120;
            s.ToAttractor(ref World.Attractors[i]);
        }

        World.Step();

        for (int e = 0; e < World.EventCount; e++)
        {
            ref var ev = ref World.Events[e];
            if (ev.Kind == PhysEventKind.ShedHit)
            {
                if (ev.AttractorIndex >= 0 && ev.AttractorIndex < Members.Count)
                    Members[ev.AttractorIndex].StabilizationTicks = 0;
                continue;
            }
            if (ev.Kind != PhysEventKind.Consumed) continue;
            if (ev.AttractorIndex >= 0 && ev.AttractorIndex < Members.Count)
            {
                var ms = Members[ev.AttractorIndex];
                ms.ConsumedCount++;
                if (ev.VisualType == BioVisual.Mitochondrion)
                {
                    ms.AtpSurgeTicks = 240;
                }
                if (ev.BodyClass == BodyClass.Apex)
                {
                    ms.ApexConsumedInTier = true;
                }
            }
            if (ev.BodyClass == BodyClass.Apex || ev.BodyClass == BodyClass.Hazard) TryDropCore(ev.AttractorIndex, ev.BodyClass);
        }

        for (int i = 0; i < Members.Count; i++)
        {
            var s = Members[i];
            if (!s.Alive) continue;
            ref var at = ref World.Attractors[i];
            s.PhaseParryTicks = at.PhaseParryTicks;
            s.Log10Mass = Math.Min(at.Log10Mass, ScaleTiers.FloorLog10Mass(ScaleTiers.MaxTier) + ScaleTiers.DecadesPerTier);
            s.AddEssence(at.DarkEssence * EssenceGainScale);
            at.DarkEssence = 0;
            if (Brains[i] is { } rb && s.DraftOpen) rb.DraftPick(s);
            if (s.Log10Mass < ScaleTiers.FloorLog10Mass(TierIndex) - CriticalMassMargin * ScaleTiers.DecadesPerTier) Collapse(i, s);
        }

        ResolveDuels();
        for (int i = 0; i < Members.Count; i++)
        {
            var s = Members[i];
            if (!s.Alive || TierIndex >= ScaleTiers.MaxTier) continue;
            if ((preStepAscendMask & (1 << i)) != 0)
            {
                s.AscendPending = true;
                continue;
            }
            float p = ScaleRebaser.ProgressInTier(TierIndex, s.Log10Mass);
            if (p >= 0.98f) s.StabilizationTicks++;
            else s.StabilizationTicks = 0;

            bool apexPath = s.ApexConsumedInTier && p >= 0.85f;
            bool stabPath = p >= 0.98f && s.StabilizationTicks >= Singularity.RequiredStabilizationTicks;
            if (apexPath || stabPath)
            {
                s.AscendPending = true;
            }
            else
            {
                double nextFloor = ScaleTiers.FloorLog10Mass(TierIndex + 1) - 1e-5;
                if (s.Log10Mass > nextFloor)
                {
                    s.Log10Mass = nextFloor;
                    World.Attractors[i].Log10Mass = nextFloor;
                }
            }
        }
        Tick++;
    }

    private void ApplyMovement(int i, Singularity s, in InputCmd cmd)
    {
        ref var at = ref World.Attractors[i];
        if (s.IsRival && !AllowRivalMovement)
        {
            at.Velocity = Vector2.Zero;
            return;
        }
        Vector2 m = cmd.Move;
        float len = m.Length();
        if (len > 1f) m /= len;
        Vector2 desired = m * s.Stats.MaxSpeed;
        at.Velocity += (desired - at.Velocity) * MathF.Min(1f, s.Stats.Accel * GravityWorld.Dt);
    }

    private void UpdateLeader()
    {
        double best = double.NegativeInfinity; LeaderId = -1;
        for (int i = 0; i < Members.Count; i++)
            if (Members[i].Alive && Members[i].Log10Mass > best) { best = Members[i].Log10Mass; LeaderId = i; }
    }

    private static Vector2 DirOf(in InputCmd c, in Attractor a)
    {
        Vector2 d = c.Aim.LengthSquared() > 1e-6f ? c.Aim : (c.Move.LengthSquared() > 1e-6f ? c.Move : a.Velocity);
        float l = d.Length();
        return l > 1e-5f ? d / l : new Vector2(1, 0);
    }

    private Vector2 ResolveLanceTargetDir(int attractorIdx, in InputCmd cmd)
    {
        if (cmd.Aim.LengthSquared() >= 1e-4f)
            return Vector2.Normalize(cmd.Aim);
        ref readonly var at = ref World.Attractors[attractorIdx];
        int bestIdx = -1;
        float bestDistSq = 600f * 600f;
        for (int b = 0; b < World.BodyCount; b++)
        {
            ref readonly var body = ref World.Bodies[b];
            if (body.Alive == 0 || (body.Class != BodyClass.Apex && body.Class != BodyClass.Hazard)) continue;
            float dSq = Vector2.DistanceSquared(at.Position, body.Position);
            if (dSq < bestDistSq && dSq > 1e-6f)
            {
                bestDistSq = dSq;
                bestIdx = b;
            }
        }
        if (bestIdx >= 0)
            return Vector2.Normalize(World.Bodies[bestIdx].Position - at.Position);
        if (cmd.Move.LengthSquared() >= 1e-4f)
            return Vector2.Normalize(cmd.Move);
        return Members[attractorIdx].LanceDir;
    }

    private static Vector2 RotateTowards(Vector2 current, Vector2 target, float maxRadiansDelta)
    {
        float curLen = current.Length();
        current = curLen > 1e-5f ? current / curLen : new Vector2(1, 0);
        float tgtLen = target.Length();
        if (tgtLen <= 1e-5f) return current;
        target /= tgtLen;
        float dot = Math.Clamp(Vector2.Dot(current, target), -1f, 1f);
        float angle = MathF.Acos(dot);
        if (angle <= maxRadiansDelta || angle < 1e-5f) return target;
        float cross = current.X * target.Y - current.Y * target.X;
        float step = cross >= 0f ? maxRadiansDelta : -maxRadiansDelta;
        float c = MathF.Cos(step), s = MathF.Sin(step);
        return new Vector2(current.X * c - current.Y * s, current.X * s + current.Y * c);
    }

    private void Cast(int i, Singularity s, int slot, in InputCmd cmd)
    {
        ref var at = ref World.Attractors[i];
        Vector2 dir = DirOf(cmd, at);
        switch ((SkillId)slot)
        {
            case SkillId.WarpBlink:
                if (s.IsRival && !AllowRivalMovement) break;
                Vector2 oldPos = at.Position;
                Vector2 newPos = Vector2.Clamp(oldPos + dir * (240f * s.Stats.Agility + 100f), new Vector2(-ScaleTiers.WorldExtent), new Vector2(ScaleTiers.WorldExtent));
                World.TranslateOrbitRingAndShearWake(i, oldPos, newPos);
                at.Position = newPos;
                s.PhaseParryTicks = 12;
                at.PhaseParryTicks = 12;
                break;
            case SkillId.GravitationalSurge:
                s.SurgeTicks = 90;
                int collapsed = World.CollapseOrbitRing(i, out _);
                if (collapsed == 0)
                {
                    s.DestabilizedTicks = 45;
                }
                else
                {
                    s.Log10Mass = at.Log10Mass;
                    s.AddEssence(at.DarkEssence * EssenceGainScale);
                    at.DarkEssence = 0;
                }
                break;
            case SkillId.AccretionRailSlingshot:
                CastRail(i, s, dir);
                World.LaunchOrbitRing(i, dir, 920f * s.Stats.RailDamageMult);
                break;
            case SkillId.QuasarJetBeam:
                s.JetTicks = (int)(180 * s.Stats.JetDurationMult);
                s.LanceDir = cmd.Aim.LengthSquared() < 1e-4f ? ResolveLanceTargetDir(i, cmd) : dir;
                break;
        }
        s.Cooldowns[slot] = s.CooldownFor(slot);
        if (SkillEventCount < SkillEvents.Length)
            SkillEvents[SkillEventCount++] = new SkillCastEvent { Tick = Tick, PlayerId = (byte)i, Slot = (byte)slot, Aim = dir };
    }

    /// <summary>Slingshot dash. Gains tangential boost off a larger well's outer edge; strips Hyper-Mass from a struck target (bounty bonus vs the Mass Leader).</summary>
    private void CastRail(int i, Singularity s, Vector2 dir)
    {
        ref var at = ref World.Attractors[i];
        float impulse = 650f;
        for (int j = 0; j < Members.Count; j++)
        {
            if (j == i || !Members[j].Alive) continue;
            ref var o = ref World.Attractors[j];
            Vector2 rel = o.Position - at.Position;
            float d = rel.Length();
            // Slingshot: inside a larger rival's influence => tangent boost from its spin.
            if (Members[j].Log10Mass > s.Log10Mass && d < o.InfluenceRadius && d > 1e-3f)
            {
                Vector2 rhat = rel / d;
                Vector2 that = new(-rhat.Y, rhat.X);
                if (Vector2.Dot(that, dir) < 0) that = -that;
                impulse += o.Spin * 6f;
                dir = Vector2.Normalize(dir + that * 0.5f);
            }
            if (d < 320f && d > 1e-3f && Vector2.Dot(rel / d, dir) > 0.7f)
            {
                bool leader = j == LeaderId && i != LeaderId;
                double rawLoss = 0.12 * s.Stats.RailDamageMult * (leader ? 1.5 : 1.0);
                ApplyDamage(new DamagePayload(i, j, rawLoss, Vector2.Zero, leader));
            }
        }
        at.Velocity += dir * impulse;
        if (s.TierIndex == 2 || s.CoreSockets[0] == 5 || s.CoreSockets[1] == 5 || s.CoreSockets[2] == 5)
        {
            World.TriggerCavitationDash(at.Position, dir, 320f, 60f, i);
        }
    }

    public double ApplyDamage(in DamagePayload payload)
    {
        if ((uint)payload.TargetId >= (uint)Members.Count) return 0;
        var target = Members[payload.TargetId];
        if (!target.Alive || target.IsolationTicks > 0) return 0;
        if (payload.SourceId >= 0 && payload.SourceId < Members.Count && Members[payload.SourceId].IsolationTicks > 0) return 0;
        target.RecomputeStats();
        ref var o = ref World.Attractors[payload.TargetId];
        o.Velocity += payload.KnockbackImpulse;
        double loss = Math.Max(0.0, payload.MassLossDecades * (1.0 - target.Stats.ShedResist));
        if (loss > 0)
        {
            World.ShedFrom(payload.TargetId, loss, 6);
            target.Log10Mass = o.Log10Mass;
        }
        if (payload.IsLeaderBounty && payload.SourceId >= 0 && payload.SourceId < Members.Count)
        {
            ref var srcAt = ref World.Attractors[payload.SourceId];
            srcAt.Log10Mass += loss * 0.5;
            Members[payload.SourceId].Log10Mass = srcAt.Log10Mass;
        }
        return loss;
    }

    private void TryDropCore(int attractorIdx, BodyClass cls)
    {
        if (attractorIdx >= Members.Count) return;
        var s = Members[attractorIdx];
        if (cls == BodyClass.Hazard && _rng.NextFloat() > 0.35f) return;
        int start = _rng.RangeInt(0, Defs.Cores.Length);
        int core = -1;
        for (int k = 0; k < Defs.Cores.Length; k++)
        {
            int c = (start + k) % Defs.Cores.Length;
            bool owned = false;
            for (int q = 0; q < Defs.CoreSockets; q++) if (s.CoreSockets[q] == c) owned = true;
            if (!owned) { core = c; break; }
        }
        if (core < 0) core = start;
        s.SocketCore(core);
        if (CoreDropCount < CoreDrops.Length) CoreDrops[CoreDropCount++] = new CoreDropEvent { Tick = Tick, SingularityId = s.Id, CoreId = core };
    }

    private void Collapse(int i, Singularity s)
    {
        bool respawned = s.Collapse(ref _rng);
        if (respawned)
        {
            World.Attractors[i].Position = new Vector2(_rng.Range(-600f, 600f), _rng.Range(-600f, 600f));
            World.Attractors[i].Velocity = Vector2.Zero;
            World.Attractors[i].Log10Mass = s.Log10Mass;
            World.Attractors[i].PhaseParryTicks = 0;
            World.Attractors[i].OrbitCount = 0;
            for (int b = 0; b < World.BodyCount; b++)
            {
                if (World.Bodies[b].Alive != 0 && World.Bodies[b].OrbitState == 1 && World.Bodies[b].Anchor == i)
                {
                    World.Bodies[b].OrbitState = 0;
                    World.Bodies[b].Anchor = -1;
                }
            }
        }
        else
        {
            World.Attractors[i].Log10Mass = s.Log10Mass;
            World.Attractors[i].Active = 0;
        }
    }

    /// <summary>Singularity vs singularity: a sufficiently larger horizon devours the smaller (Tier 1-2 grace respawn, Tier 3+ sudden death).</summary>
    private void ResolveDuels()
    {
        for (int a = 0; a < Members.Count; a++)
            for (int b = a + 1; b < Members.Count; b++)
            {
                var sa = Members[a]; var sb = Members[b];
                if (!sa.Alive || !sb.Alive) continue;
                if (sa.IsolationTicks > 0 || sb.IsolationTicks > 0) continue;
                int big = sa.Log10Mass >= sb.Log10Mass ? a : b, small = big == a ? b : a;
                var sBig = Members[big]; var sSmall = Members[small];
                if (sBig.Log10Mass - sSmall.Log10Mass < Singularity.MinMassMarginDecades) continue;
                ref var ab = ref World.Attractors[big];
                if (Dist(a, b) > ab.HorizonRadius) continue;
                double smallMassBefore = sSmall.Log10Mass;
                if (ApplyDamage(new DamagePayload(big, small, ScaleTiers.DecadesPerTier, Vector2.Zero, false)) <= 0) continue;
                double devouredMass = smallMassBefore - (0.25 * ScaleTiers.DecadesPerTier);
                sBig.Log10Mass = ScaleRebaser.AddLog10(sBig.Log10Mass, devouredMass);
                ab.Log10Mass = sBig.Log10Mass;
                sBig.Kills++;
                sBig.AddEssence(80);
                Collapse(small, sSmall);
            }
    }
}
