using System.Diagnostics;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Scale;
using Accretion.Core.World;

namespace Accretion.Core.Rpg;

public enum ArenaRuleset : byte { ClassicArena = 0, CampaignStadium = 1 }

public enum Area1Stage : byte { BreachAnchors = 0, HeartUnlocked = 1, RiftOpen = 2, Cleared = 3 }

/// <summary>Area 2 campaign goals, in order.</summary>
public enum Area2Stage : byte { Feed = 0, BreakBehemoth = 1, DestroyDrone = 2, Cleared = 3 }

/// <summary>Area 3 campaign goals, in order.</summary>
public enum Area3Stage : byte { Charge = 0, BreakGrid = 1, DestroyReactor = 2, Cleared = 3 }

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
    /// <summary>Immunity after arriving or respawning in a new area (3 seconds).</summary>
    public const int ArrivalProtectionTicks = 180;
    private static readonly int[] CampaignBaseCooldownTicks = { 180, 300, 360, 1200 };

    /// <summary>Minimum Log10Mass before a singularity in <paramref name="tier"/> collapses.</summary>
    public static double CriticalMassFloor(int tier) =>
        ScaleTiers.FloorLog10Mass(tier) - CriticalMassMargin * ScaleTiers.DecadesPerTier;

    public readonly int TierIndex;
    public readonly ulong WorldSeed;
    public readonly ArenaRuleset Ruleset;
    public readonly GravityWorld World;
    public CellularStadiumMap? StadiumMap => World.StadiumMap;
    public Area1Stage Stage { get; private set; }
    public int BioAnchorsRemaining { get; private set; }
    /// <summary>True in every area of a campaign run: shared cooldowns, jet length and blink rules.</summary>
    public bool IsCampaign => Ruleset == ArenaRuleset.CampaignStadium;
    /// <summary>Area 2 layout and boss state; null outside the campaign's Area 2.</summary>
    public AbyssalCampaign? Abyss => World.Campaign;
    /// <summary>Area 2 goal. Only meaningful when <see cref="Abyss"/> is set; <see cref="Stage"/> is Area 1's.</summary>
    public Area2Stage AbyssStage { get; private set; }
    /// <summary>0..1 towards being big enough to hurt the Behemoth.</summary>
    public float FeedProgress { get; private set; }
    /// <summary>Area 3 layout and boss state; null outside the campaign's Area 3.</summary>
    public OrbitalCampaign? Orbital => World.Orbital;
    /// <summary>Area 3 goal. Only meaningful when <see cref="Orbital"/> is set.</summary>
    public Area3Stage OrbitalStage { get; private set; }
    /// <summary>0..1 towards being big enough to hurt the Planetary Aegis Grid.</summary>
    public float ChargeProgress { get; private set; }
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
    public byte SovereignSubScaleMode; // 0 = Normal, 1 = Micro-Implosion, 2 = Macro-Burst
    public ushort PhaseShiftTicks;
    public float ActiveGShift;
    private int _sovereignBodyIdx = -1;
    private float _sovereignInitialRes;
    private byte _sovereignPhaseFlags;
    private ulong _stadiumBossDamageTick = ulong.MaxValue;
    private DetRng _rng;

    public Arena(int tier, ulong worldSeed, int bodyCount = TierSpawner.DefaultCount, IntegratorMode mode = IntegratorMode.Pooled, ArenaRuleset ruleset = ArenaRuleset.ClassicArena)
    {
        if (!ScaleTiers.IsValid(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        if (bodyCount <= 0) throw new ArgumentOutOfRangeException(nameof(bodyCount));
        TierIndex = tier; WorldSeed = worldSeed; Ruleset = ruleset;
        World = new GravityWorld(tier, worldSeed) { Mode = mode };
        if (tier == 1 && ruleset == ArenaRuleset.CampaignStadium)
        {
            var stadium = CellularStadiumGenerator.Generate(worldSeed);
            World.BindStadiumMap(stadium);
            World.LoadTopology(stadium.Topology);
            Stage = Area1Stage.BreachAnchors;
            BioAnchorsRemaining = stadium.AnchorEntityIds.Length;
        }
        else
        {
            if (tier == 2) World.BindAbyssalMap(AbyssalTrenchGenerator.Generate(worldSeed, ScaleTiers.WorldExtent));
            if (tier == 3) World.BindOrbitalMap(OrbitalGridGenerator.Generate(worldSeed, ScaleTiers.WorldExtent));
            var topology = TierSpawner.GenerateTopology(worldSeed, tier, bodyCount);
            if (tier == 2 && IsCampaign) World.BindAbyssalCampaign(AbyssalCampaign.Prepare(topology));
            if (tier == 3 && IsCampaign) World.BindOrbitalCampaign(OrbitalCampaign.Prepare(topology));
            World.LoadTopology(topology);
        }
        InitSovereignTracker();
        _rng = new DetRng(DetRng.Mix(worldSeed ^ 0x51ED270BUL, (ulong)tier));
    }

    private void InitSovereignTracker()
    {
        _sovereignBodyIdx = -1;
        _sovereignInitialRes = 0f;
        _sovereignPhaseFlags = 0;
        for (int i = 0; i < World.BodyCount; i++)
        {
            if (World.Bodies[i].Alive != 0 && World.Bodies[i].Class == BodyClass.Apex)
            {
                _sovereignBodyIdx = i;
                _sovereignInitialRes = MathF.Max(1f, World.Bodies[i].MassResistance);
                break;
            }
        }
    }

    public float GetSovereignIntegrity()
    {
        if (Abyss is { } abyss) return AbyssStage == Area2Stage.Cleared ? 0f : abyss.BossIntegrity;
        if (Orbital is { } orbital) return OrbitalStage == Area3Stage.Cleared ? 0f : orbital.BossIntegrity;
        if (_sovereignBodyIdx < 0 || _sovereignBodyIdx >= World.BodyCount || World.Bodies[_sovereignBodyIdx].Alive == 0 || World.Bodies[_sovereignBodyIdx].Class != BodyClass.Apex)
        {
            InitSovereignTracker();
            if (_sovereignBodyIdx < 0) return 0f;
        }
        ref readonly var boss = ref World.Bodies[_sovereignBodyIdx];
        if (boss.Alive == 0 || boss.Class != BodyClass.Apex) return 0f;
        float resRatio = boss.MassResistance / MathF.Max(1f, _sovereignInitialRes);
        float strainRatio = 1f - Math.Clamp(boss.Strain * 0.22f, 0f, 0.70f);
        float plateRatio = boss.ArmorPlates > 0 ? Math.Clamp(boss.ArmorPlates / 6f, 0.15f, 1f) : 0.15f;
        return Math.Clamp(MathF.Min(resRatio, MathF.Min(strainRatio, plateRatio * 0.35f + resRatio * 0.65f)), 0f, 1f);
    }

    /// <summary>Sets Sovereign boss state cleanly for deterministic showcase staging.</summary>
    public void SetSovereignShowcaseState(float targetRatio)
    {
        InitSovereignTracker();
        if (_sovereignBodyIdx < 0) return;
        ref var boss = ref World.Bodies[_sovereignBodyIdx];
        boss.ArmorPlates = 6;
        boss.Strain = 0.12f;
        boss.MassResistance = MathF.Max(1f, _sovereignInitialRes) * Math.Clamp(targetRatio, 0.05f, 1.0f);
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
            if ((justPressed & InputCmd.BtnLash) != 0 && s.LashCooldownTicks == 0)
            {
                Vector2 lashDir = DirOf(cmd, World.Attractors[i]);
                World.StepGravitationalLash(i, lashDir);
                s.LashCooldownTicks = Math.Max(1, (int)(Singularity.BaseLashCooldownTicks * s.Stats.CooldownMult));
            }
            if (s.HasSynergy(MutationTag.Defense) && Tick % 300 == 0 && s.PhaseParryTicks == 0)
                s.PhaseParryTicks = 120;
            s.ToAttractor(ref World.Attractors[i]);
        }

        World.Step();
        if (IsCampaign)
        {
            if (Abyss != null) StepAbyssalCampaignStage(Abyss);
            else if (Orbital != null) StepOrbitalCampaignStage(Orbital);
            else StepCampaignStadiumStage();
        }
        else
        {
            StepSovereignPhaseShifts();
        }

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
                // Pulling an isopod can detach it (Tethered -> Sub) before consumption.
                // The consumed event carries its visual identity; no slot/class lookup is needed.
                else if (TierIndex == 2 && ev.VisualType == AbyssalVisual.ArmoredIsopod)
                {
                    ms.ApplyCarapaceBuff(300);
                }
                else if (TierIndex == 3 && ev.VisualType == OrbitalVisual.MagneticPylon)
                {
                    ms.ApplyFluxShieldBuff(300);
                }
                else if (TierIndex == 3 && ev.VisualType == OrbitalVisual.CapacitorCluster)
                {
                    ms.CapacitorCount++;
                    if (ms.CapacitorCount >= 5)
                    {
                        ms.CapacitorCount = 0;
                        ms.ApplyOverchargeSurgeBuff(180);
                    }
                }
                if (ev.BodyClass == BodyClass.Apex)
                {
                    ms.ApexConsumedInTier = true;
                    if (TierIndex == 3 && (ev.VisualType == OrbitalVisual.PlanetaryAegisGrid || ev.VisualType == OrbitalVisual.OrbitalCoreReactor))
                    {
                        ms.SocketCore(6);
                        if (CoreDropCount < CoreDrops.Length)
                            CoreDrops[CoreDropCount++] = new CoreDropEvent { Tick = Tick, SingularityId = ms.Id, CoreId = 6 };
                    }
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
            s.ParalysisTicks = at.ParalysisTicks;
            s.ParalysisImmunityTicks = at.ParalysisImmunityTicks;
            s.Log10Mass = Math.Min(at.Log10Mass, ScaleTiers.FloorLog10Mass(ScaleTiers.MaxTier) + ScaleTiers.DecadesPerTier);
            s.AddEssence(at.DarkEssence * EssenceGainScale);
            // The deep feeds a black hole slowly by itself, so upgrades keep coming in a boss fight where there is little to eat.
            if (Abyss != null) s.AddEssence((Defs.EssenceForLevel(s.Level + 1) - Defs.EssenceForLevel(s.Level)) / (Area2Tuning.MaxDraftSeconds * 60.0));
            else if (Orbital != null && OrbitalStage is Area3Stage.BreakGrid or Area3Stage.DestroyReactor)
                s.AddEssence((Defs.EssenceForLevel(s.Level + 1) - Defs.EssenceForLevel(s.Level)) / (Area3Tuning.MaxDraftSeconds * 60.0));
            at.DarkEssence = 0;
            if (Brains[i] is { } rb && s.DraftOpen) rb.DraftPick(s);
            if (Abyss != null || (Orbital != null && OrbitalStage != Area3Stage.Cleared)) HoldAtAreaCap(s, ref at);
            if (s.Log10Mass < ScaleTiers.FloorLog10Mass(TierIndex) - CriticalMassMargin * ScaleTiers.DecadesPerTier) Collapse(i, s);
        }

        ResolveDuels();
        if (!IsCampaign)
        {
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
        }
        Tick++;
    }

    private void StepCampaignStadiumStage()
    {
        var stadium = World.StadiumMap;
        if (stadium == null) return;

        // Idempotent live count of the 3 Bio-Anchors (handles simultaneous multi-anchor kills in one tick)
        int liveAnchors = 0;
        var anchorIds = stadium.AnchorEntityIds;
        for (int i = 0; i < World.BodyCount; i++)
        {
            ref readonly var b = ref World.Bodies[i];
            if (b.Alive == 0) continue;
            uint eid = b.EntityId;
            for (int k = 0; k < anchorIds.Length; k++)
            {
                if (eid == anchorIds[k])
                {
                    liveAnchors++;
                    break;
                }
            }
        }
        BioAnchorsRemaining = liveAnchors;

        if (Stage == Area1Stage.BreachAnchors && liveAnchors == 0)
        {
            Stage = Area1Stage.HeartUnlocked;
            int actor = -1;
            // Credit whoever consumed the final anchor in this completed step;
            // an environmental unlock still belongs to the live campaign player.
            for (int e = World.EventCount - 1; e >= 0; e--)
            {
                ref readonly var ev = ref World.Events[e];
                if (ev.Kind == PhysEventKind.Consumed && Array.IndexOf(anchorIds, ev.EntityId) >= 0)
                { actor = ev.AttractorIndex; break; }
            }
            if (actor < 0)
                for (int i = 0; i < Members.Count; i++)
                    if (Members[i].Alive && !Members[i].IsRival) { actor = i; break; }
            World.OpenStadiumSealAfterStep(stadium.EastSealWallIndex, actor);
            stadium.BossAwakened = true;
        }

        if (Stage == Area1Stage.HeartUnlocked)
        {
            int liveApexCount = 0;
            int leviathanIdx = -1;
            for (int i = 0; i < World.BodyCount; i++)
            {
                ref readonly var b = ref World.Bodies[i];
                if (b.Alive == 0 || b.Class != BodyClass.Apex) continue;
                liveApexCount++;
                if (b.VisualType == BioVisual.MitoticLeviathan) leviathanIdx = i;
            }

            if (leviathanIdx >= 0)
            {
                float integrity = GetSovereignIntegrity();
                ref readonly var leviathan = ref World.Bodies[leviathanIdx];
                // This is the first observed change to the awakened boss, not time
                // spent traversing the stadium. Keep the phase readable for > 1 second.
                if (_stadiumBossDamageTick == ulong.MaxValue && integrity < 1f)
                    _stadiumBossDamageTick = World.Tick;
                if (_stadiumBossDamageTick != ulong.MaxValue &&
                    World.Tick - _stadiumBossDamageTick >= CellularStadiumGenerator.BossMinimumCombatTicks &&
                    leviathan.ArmorPlates <= CellularStadiumGenerator.BossCleaveMaxPlates &&
                    (integrity <= CellularStadiumGenerator.BossCleaveIntegrity ||
                     leviathan.Strain >= CellularStadiumGenerator.BossCleaveStrain))
                {
                    World.TriggerMitoticCleavage(leviathanIdx);
                }
            }
            else if (liveApexCount == 0)
            {
                Stage = Area1Stage.RiftOpen;
            }
        }

        if (Stage == Area1Stage.RiftOpen)
        {
            Vector2 rift = stadium.RiftCenter;
            const float riftRadiusSq = 45f * 45f;
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                if (!m.Alive || m.IsRival) continue;
                if (Vector2.DistanceSquared(World.Attractors[i].Position, rift) <= riftRadiusSq)
                {
                    Stage = Area1Stage.Cleared;
                    break;
                }
            }
        }
    }

    private void StepAbyssalCampaignStage(AbyssalCampaign abyss)
    {
        if (AbyssStage == Area2Stage.Feed)
        {
            float best = 0f;
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                if (!m.Alive || m.IsRival) continue;
                best = MathF.Max(best, ScaleRebaser.ProgressInTier(TierIndex, World.Attractors[i].Log10Mass) / Area2Tuning.ThreatProgress);
            }
            FeedProgress = Math.Clamp(best, 0f, 1f);
            if (best >= 1f)
            {
                // Latched: losing mass in the fight never sends the player back to feeding.
                AbyssStage = Area2Stage.BreakBehemoth;
                abyss.BossExposed = true;
            }
        }
        if (AbyssStage == Area2Stage.BreakBehemoth && abyss.DroneAgeTicks >= 0) AbyssStage = Area2Stage.DestroyDrone;
        if (AbyssStage == Area2Stage.DestroyDrone)
        {
            // Checked by identity: a consumed body's slot can be reused within the same tick.
            ref readonly var drone = ref World.Bodies[AbyssalCampaign.BossBodyIndex];
            if (drone.Alive == 0 || drone.EntityId != abyss.BossEntityId) AbyssStage = Area2Stage.Cleared;
        }
    }

    private void StepOrbitalCampaignStage(OrbitalCampaign orbital)
    {
        if (OrbitalStage == Area3Stage.Charge)
        {
            float best = 0f;
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                if (!m.Alive || m.IsRival) continue;
                best = MathF.Max(best, ScaleRebaser.ProgressInTier(TierIndex, World.Attractors[i].Log10Mass) / Area3Tuning.ChargeProgress);
            }
            ChargeProgress = Math.Clamp(best, 0f, 1f);
            if (best >= 1f)
            {
                OrbitalStage = Area3Stage.BreakGrid;
                orbital.BossExposed = true;
            }
        }
        if (OrbitalStage == Area3Stage.BreakGrid && orbital.ReactorAgeTicks >= 0) OrbitalStage = Area3Stage.DestroyReactor;
        if (OrbitalStage == Area3Stage.DestroyReactor)
        {
            ref readonly var reactor = ref World.Bodies[OrbitalCampaign.BossBodyIndex];
            if (reactor.Alive == 0 || reactor.EntityId != orbital.BossEntityId) OrbitalStage = Area3Stage.Cleared;
        }
    }

    /// <summary>Growing past the top of a campaign area never skips the boss: mass stops just below the next area's floor.</summary>
    private void HoldAtAreaCap(Singularity s, ref Attractor at)
    {
        double cap = ScaleTiers.FloorLog10Mass(TierIndex + 1) - 1e-5;
        if (s.Log10Mass <= cap) return;
        s.Log10Mass = cap;
        at.Log10Mass = cap;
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
                Vector2 newPos = IsCampaign
                    ? World.ResolveBlinkEndpoint(oldPos, oldPos + dir * 180f, at.HorizonRadius)
                    : Vector2.Clamp(oldPos + dir * (240f * s.Stats.Agility + 100f), new Vector2(-ScaleTiers.WorldExtent), new Vector2(ScaleTiers.WorldExtent));
                World.TranslateOrbitRingAndShearWake(i, oldPos, newPos);
                at.Position = newPos;
                s.PhaseParryTicks = 12;
                at.PhaseParryTicks = 12;
                break;
            case SkillId.GravitationalSurge:
                s.SurgeTicks = 90;
                World.AddLensingWell(new LensingWell
                {
                    Position = at.Position,
                    Radius = MathF.Max(140f, at.InfluenceRadius * 0.95f),
                    CurvatureStrength = 7.2f,
                    OwnerId = (byte)i,
                    TicksRemaining = 120,
                });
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
                if ((s.MutationMask & (1u << 15)) != 0)
                {
                    World.AddLensingWell(new LensingWell
                    {
                        Position = at.Position + dir * 160f,
                        Radius = MathF.Max(130f, at.InfluenceRadius * 0.85f),
                        CurvatureStrength = 6.5f,
                        OwnerId = (byte)i,
                        TicksRemaining = 90,
                    });
                }
                break;
            case SkillId.QuasarJetBeam:
                int baseJetTicks = IsCampaign ? 90 : 180;
                s.JetTicks = (int)(baseJetTicks * s.Stats.JetDurationMult);
                s.LanceDir = cmd.Aim.LengthSquared() < 1e-4f ? ResolveLanceTargetDir(i, cmd) : dir;
                break;
        }
        s.Cooldowns[slot] = IsCampaign
            ? (int)(CampaignBaseCooldownTicks[slot] * s.Stats.CooldownMult)
            : s.CooldownFor(slot);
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
        s.DashTicks = 18;
        at.DashTicks = 18;
        if (s.TierIndex == 2 || s.CoreSockets[0] == 5 || s.CoreSockets[1] == 5 || s.CoreSockets[2] == 5)
        {
            World.TriggerCavitationDash(at.Position, dir, 320f, 60f, i);
        }
        if (s.CoreSockets[0] == 6 || s.CoreSockets[1] == 6 || s.CoreSockets[2] == 6)
        {
            World.TriggerAegisRailLance(at.Position, dir, 180f, 55f, i);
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
            World.Attractors[i].Position = World.StadiumMap != null ? World.StadiumMap.PlayerSpawn
                : Abyss != null ? Abyss.ArrivalPoint
                : new Vector2(_rng.Range(-600f, 600f), _rng.Range(-600f, 600f));
            if (Abyss != null) ProtectArrival(i, s, Abyss);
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

    /// <summary>Clears drifting hazards off the Area 3 arrival point and shields whoever just landed there.</summary>
    internal void ProtectOrbitalArrival(int i, Singularity s, OrbitalCampaign orbital)
    {
        s.IsolationTicks = ArrivalProtectionTicks;
        World.Attractors[i].IsolationTicks = ArrivalProtectionTicks;
        World.Attractors[i].InvulnTicks = ArrivalProtectionTicks;
        const float clear = OrbitalCampaign.ArrivalHazardClearance;
        for (int b = 0; b < World.BodyCount; b++)
        {
            ref var hz = ref World.Bodies[b];
            if (hz.Alive == 0 || hz.Class != BodyClass.Hazard) continue;
            Vector2 away = hz.Position - orbital.ArrivalPoint;
            float d = away.Length();
            if (d >= clear) continue;
            Vector2 dir = d > 1e-3f ? away / d : Vector2.UnitX;
            Vector2 target = orbital.ArrivalPoint + dir * clear;
            if (World.ClampToBounds(target) != target) target = orbital.ArrivalPoint - dir * clear;
            hz.Position = target;
            hz.Velocity = Vector2.Zero;
        }
    }

    /// <summary>Clears drifting hazards off the Area 2 arrival point and shields whoever just landed there.</summary>
    internal void ProtectArrival(int i, Singularity s, AbyssalCampaign abyss)
    {
        s.IsolationTicks = ArrivalProtectionTicks;
        World.Attractors[i].IsolationTicks = ArrivalProtectionTicks;
        World.Attractors[i].InvulnTicks = ArrivalProtectionTicks;
        const float clear = AbyssalCampaign.ArrivalHazardClearance;
        for (int b = 0; b < World.BodyCount; b++)
        {
            ref var hz = ref World.Bodies[b];
            if (hz.Alive == 0 || hz.Class != BodyClass.Hazard) continue;
            Vector2 away = hz.Position - abyss.ArrivalPoint;
            float d = away.Length();
            if (d >= clear) continue;
            Vector2 dir = d > 1e-3f ? away / d : Vector2.UnitX;
            // Near the edge of the sea, pushing outwards would only clamp back onto the player.
            Vector2 target = abyss.ArrivalPoint + dir * clear;
            if (World.ClampToBounds(target) != target) target = abyss.ArrivalPoint - dir * clear;
            hz.Position = target;
            hz.Velocity = Vector2.Zero;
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

    private void StepSovereignPhaseShifts()
    {
        if (PhaseShiftTicks > 0)
        {
            PhaseShiftTicks--;
            if (PhaseShiftTicks == 0)
            {
                SovereignSubScaleMode = 0;
            }
        }

        // Update ActiveGShift from either active PhaseShift or Gravity Chasm (AnnihilationPoint)
        float maxChasmG = 0f;
        for (int ap = 0; ap < World.AnnihilationPointCount; ap++)
        {
            if (World.AnnihilationPoints[ap].TicksRemaining > 0 && World.AnnihilationPoints[ap].GravityShiftG > maxChasmG)
                maxChasmG = World.AnnihilationPoints[ap].GravityShiftG;
        }
        ActiveGShift = PhaseShiftTicks > 0 ? MathF.Max(4.2f, maxChasmG) : maxChasmG;

        if (_sovereignBodyIdx < 0 || _sovereignBodyIdx >= World.BodyCount || World.Bodies[_sovereignBodyIdx].Alive == 0 || World.Bodies[_sovereignBodyIdx].Class != BodyClass.Apex)
        {
            InitSovereignTracker();
        }
        if (_sovereignBodyIdx < 0) return;

        ref var boss = ref World.Bodies[_sovereignBodyIdx];
        if (boss.Alive == 0 || boss.Class != BodyClass.Apex) return;

        // Refresh initial resistance if a test manually edited boss MassResistance higher
        if (boss.MassResistance > _sovereignInitialRes)
            _sovereignInitialRes = boss.MassResistance;

        float integrity = GetSovereignIntegrity();

        // Phase Shift 1 (<= 70% integrity): Micro-Implosion
        if ((_sovereignPhaseFlags & 1) == 0 && integrity <= 0.70f)
        {
            _sovereignPhaseFlags |= 1;
            SovereignSubScaleMode = 1;
            PhaseShiftTicks = 600;
            ActiveGShift = 4.2f;

            // Expose 3 orbiting internal BioticGenerator weak-point bodies
            for (int k = 0; k < 3; k++)
            {
                float ang = k * (MathF.Tau / 3f);
                Vector2 offset = new Vector2(DetMath.Cos(ang), DetMath.Sin(ang)) * 85f;
                World.SpawnDynamicBody(new AttractableBody
                {
                    Position = boss.Position + offset,
                    Velocity = new Vector2(-offset.Y, offset.X) * 0.65f,
                    MassResistance = 2.5f,
                    Mass = 4.5f,
                    Strain = 0f,
                    Anchor = _sovereignBodyIdx,
                    EntityId = TierSpawner.MakeId(TierIndex, 0x00FFFFFF & (0x950000 + k)),
                    VisualType = BioVisual.BioticGenerator,
                    Class = BodyClass.Tethered,
                    Alive = 1,
                    OrbitState = 0,
                    ArmorPlates = 1,
                });
            }

            // Scale ambient micro-cellular debris into large navigable obstacles
            for (int bi = 0; bi < World.BodyCount; bi++)
            {
                if (World.Bodies[bi].Alive != 0 && World.Bodies[bi].Class == BodyClass.Debris)
                {
                    World.Bodies[bi].Mass = MathF.Min(25f, World.Bodies[bi].Mass * 1.8f);
                }
            }

            if (World.EventCount < GravityWorld.MaxEvents)
            {
                World.Events[World.EventCount++] = new PhysEvent
                {
                    Kind = PhysEventKind.PhaseShiftRebase,
                    AttractorIndex = 0,
                    BodyIndex = _sovereignBodyIdx,
                    EntityId = boss.EntityId,
                    BodyClass = boss.Class,
                    VisualType = boss.VisualType,
                    Mass = boss.Mass,
                    Position = boss.Position,
                    Value = 4.2f,
                };
            }
        }
        // Phase Shift 2 (<= 35% integrity): Macro-Burst
        else if ((_sovereignPhaseFlags & 2) == 0 && integrity <= 0.35f)
        {
            _sovereignPhaseFlags |= 2;
            SovereignSubScaleMode = 2;
            PhaseShiftTicks = 600;
            ActiveGShift = 4.2f;
            boss.MassResistance = MathF.Max(0.35f, boss.MassResistance * 0.80f);

            for (int bi = 0; bi < World.BodyCount; bi++)
            {
                ref var db = ref World.Bodies[bi];
                if (db.Alive == 0 || (db.Class != BodyClass.Debris && db.Class != BodyClass.Sub)) continue;
                Vector2 outVec = db.Position - boss.Position;
                float dSq = outVec.LengthSquared();
                if (dSq > 1e-4f && dSq < 450f * 450f)
                {
                    db.Velocity += (outVec / MathF.Sqrt(dSq)) * 125f;
                    db.MassResistance = MathF.Max(0.2f, db.MassResistance * 0.75f);
                }
            }

            if (World.EventCount < GravityWorld.MaxEvents)
            {
                World.Events[World.EventCount++] = new PhysEvent
                {
                    Kind = PhysEventKind.PhaseShiftRebase,
                    AttractorIndex = 0,
                    BodyIndex = _sovereignBodyIdx,
                    EntityId = boss.EntityId,
                    BodyClass = boss.Class,
                    VisualType = boss.VisualType,
                    Mass = boss.Mass,
                    Position = boss.Position,
                    Value = 4.2f,
                };
            }
        }

        // Orbit BioticGenerator weak points smoothly around the Sovereign while Micro-Implosion is active
        if (SovereignSubScaleMode == 1)
        {
            int genIdx = 0;
            float baseAng = Tick * (1.25f * GravityWorld.Dt);
            for (int bi = 0; bi < World.BodyCount; bi++)
            {
                ref var gb = ref World.Bodies[bi];
                if (gb.Alive != 0 && gb.VisualType == BioVisual.BioticGenerator && gb.Anchor == _sovereignBodyIdx)
                {
                    float ang = baseAng + genIdx * (MathF.Tau / 3f);
                    gb.Position = boss.Position + new Vector2(DetMath.Cos(ang), DetMath.Sin(ang)) * 85f;
                    gb.Velocity = new Vector2(-DetMath.Sin(ang), DetMath.Cos(ang)) * 95f;
                    genIdx++;
                }
            }
        }
    }
}
