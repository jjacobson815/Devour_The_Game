using System.Numerics;
using Accretion.Core.Net;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

/// <summary>
/// Fixed-seed tests for Accretion.Core rules that had no test of their own:
/// growth, upgrades, boss phases, area changes, respawns and two players.
/// </summary>
public sealed class CoreRulesTests
{
    private const ulong SeedA = 0xB3_0001_2026UL;
    private const ulong SeedB = 0xB3_0002_2026UL;

    // =========================================================================
    // 1. GROWTH & MASS LOSS
    // =========================================================================

    /// <summary>Calls a rule that Accretion.Core keeps internal.</summary>
    private static void Internal(object target, string method, params object[] args) => target.GetType()
        .GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(target, args);

    [Fact]
    public void AddLog10_EqualValues_IncreasesByLog10OfTwo()
    {
        double result = ScaleRebaser.AddLog10(-10.0, -10.0);
        Assert.InRange(result, -10.0 + Math.Log10(2.0) - 1e-9, -10.0 + Math.Log10(2.0) + 1e-9);
    }

    [Fact]
    public void CriticalMassFloor_IsAlwaysPointTwoTiersBelowFloorAcrossAllFiveTiers()
    {
        for (int tier = ScaleTiers.MinTier; tier <= ScaleTiers.MaxTier; tier++)
        {
            double expected = ScaleTiers.FloorLog10Mass(tier) - Arena.CriticalMassMargin * ScaleTiers.DecadesPerTier;
            Assert.Equal(expected, Arena.CriticalMassFloor(tier), 9);
        }
    }

    [Fact]
    public void ShedFrom_ReducesAttractorLog10MassAndSpawnsRequestedDebrisCount()
    {
        var world = new GravityWorld(2, SeedA);
        world.AttractorCount = 1;
        world.Attractors[0] = new Attractor
        {
            Active = 1,
            Position = Vector2.Zero,
            Log10Mass = ScaleTiers.FloorLog10Mass(2) + 2.0,
            HorizonRadius = 10f,
            InfluenceRadius = 100f,
            PullThreshold = 5f,
            GainMultiplier = 1f,
        };
        int beforeBodies = world.BodyCount;
        double beforeMass = world.Attractors[0].Log10Mass;

        world.ShedFrom(0, 0.30, 5);

        Assert.Equal(beforeMass - 0.30, world.Attractors[0].Log10Mass, 6);
        Assert.Equal(beforeBodies + 5, world.BodyCount);
    }

    [Fact]
    public void ShedResist_CapsAtNinetyPercentEvenWhenStackedWithCoreAndBuffs()
    {
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, SeedA);
        s.MutationMask |= (1u << 0) | (1u << 8); // Dense Core + Horizon Plating
        s.SocketCore(2); // Neutron Heart (+3 density)
        s.SocketCore(6); // Aegis Rail Conduit (+0.20 ShedResist)
        s.ApplyFluxShieldBuff(300);
        s.ApplyCarapaceBuff(300);
        s.RecomputeMods();
        s.RecomputeStats();

        Assert.Equal(0.90f, s.Stats.ShedResist, 5);
    }

    [Fact]
    public void DestabilizedTicks_HalvesEffectiveShedResistAndRestoresOnExpiry()
    {
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, SeedA);
        s.RecomputeStats();
        float normalResist = s.Stats.ShedResist;

        s.DestabilizedTicks = 2;
        s.RecomputeStats();
        Assert.Equal(normalResist * 0.5f, s.Stats.ShedResist, 5);

        s.TickTimers();
        s.TickTimers();
        s.RecomputeStats();
        Assert.Equal(normalResist, s.Stats.ShedResist, 5);
    }

    [Fact]
    public void ApplyDamage_WithLeaderBounty_TransfersHalfOfPostResistLossToSource()
    {
        var arena = new Arena(2, SeedA, bodyCount: 64, IntegratorMode.Sequential);
        var p0 = new Singularity(0, Archetype.KerrVortex, false, SeedA) { TierIndex = 2, Log10Mass = ScaleTiers.FloorLog10Mass(2) + 2.0 };
        var p1 = new Singularity(1, Archetype.QuasarEngine, false, SeedA) { TierIndex = 2, Log10Mass = ScaleTiers.FloorLog10Mass(2) + 3.0 };
        arena.Join(p0, new Vector2(-100, 0));
        arena.Join(p1, new Vector2(100, 0));
        p0.RecomputeStats();
        p1.RecomputeStats();

        double srcBefore = p0.Log10Mass;
        double loss = arena.ApplyDamage(new DamagePayload(0, 1, 0.40, Vector2.Zero, IsLeaderBounty: true));

        Assert.True(loss > 0.0);
        Assert.Equal(srcBefore + loss * 0.5, p0.Log10Mass, 6);
    }

    [Fact]
    public void ApplyDamage_WhenSourceOrTargetIsIsolated_DealsZeroDamage()
    {
        var arena = new Arena(2, SeedA, bodyCount: 64, IntegratorMode.Sequential);
        var p0 = new Singularity(0, Archetype.KerrVortex, false, SeedA) { TierIndex = 2, Log10Mass = ScaleTiers.FloorLog10Mass(2) + 2.0 };
        var p1 = new Singularity(1, Archetype.QuasarEngine, false, SeedA) { TierIndex = 2, Log10Mass = ScaleTiers.FloorLog10Mass(2) + 2.0 };
        arena.Join(p0, new Vector2(-50, 0));
        arena.Join(p1, new Vector2(50, 0));

        p1.IsolationTicks = 30;
        Assert.Equal(0.0, arena.ApplyDamage(new DamagePayload(0, 1, 0.50, Vector2.UnitX * 100f, false)));

        p1.IsolationTicks = 0;
        p0.IsolationTicks = 30;
        Assert.Equal(0.0, arena.ApplyDamage(new DamagePayload(0, 1, 0.50, Vector2.UnitX * 100f, false)));
    }

    [Fact]
    public void QuasarJetActive_MultipliesPullThresholdBySixAndGainMultByOnePointFive()
    {
        var s = new Singularity(0, Archetype.QuasarEngine, false, SeedA) { TierIndex = 3, Log10Mass = ScaleTiers.FloorLog10Mass(3) + 4.0 };
        s.RecomputeStats();
        float baseThresh = s.Stats.PullThreshold;
        float baseGain = s.Stats.GainMult;

        s.JetTicks = 60;
        s.RecomputeStats();

        Assert.Equal(baseThresh * 6f, s.Stats.PullThreshold, 3);
        Assert.Equal(baseGain * 1.5f, s.Stats.GainMult, 4);
    }

    // =========================================================================
    // 2. UPGRADES & COMBINATIONS
    // =========================================================================

    [Fact]
    public void ModsIdentity_HasUnitMultipliersAndZeroAdditives()
    {
        var m = Mods.Identity;
        Assert.Equal(1f, m.PullMult);
        Assert.Equal(1f, m.InfluenceMult);
        Assert.Equal(1f, m.DriftMult);
        Assert.Equal(1f, m.GainMult);
        Assert.Equal(1f, m.EssenceMult);
        Assert.Equal(1f, m.CooldownMult);
        Assert.Equal(1f, m.RailDamageMult);
        Assert.Equal(1f, m.JetDurationMult);
        Assert.Equal(0f, m.PullInc);
        Assert.Equal(0f, m.DensityAdd);
    }

    [Fact]
    public void SocketCore_DuplicateCoreId_IsIgnoredAndDoesNotOverwriteOtherSockets()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA);
        s.SocketCore(0);
        s.SocketCore(1);
        s.SocketCore(0); // duplicate

        Assert.Equal(0, s.CoreSockets[0]);
        Assert.Equal(1, s.CoreSockets[1]);
        Assert.Equal(-1, s.CoreSockets[2]);
    }

    [Fact]
    public void SocketCore_FourthDistinctCore_OverwritesInRingBufferOrder()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA);
        s.SocketCore(0);
        s.SocketCore(1);
        s.SocketCore(2);
        s.SocketCore(3); // overwrites socket 0
        s.SocketCore(4); // overwrites socket 1

        Assert.Equal(3, s.CoreSockets[0]);
        Assert.Equal(4, s.CoreSockets[1]);
        Assert.Equal(2, s.CoreSockets[2]);
    }

    [Fact]
    public void SocketCore_OutOfRangeId_ThrowsArgumentOutOfRangeException()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA);
        Assert.Throws<ArgumentOutOfRangeException>(() => s.SocketCore(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.SocketCore(Defs.Cores.Length));
    }

    [Fact]
    public void TwoSameTagMutations_DoNotActivateSynergy_ThirdDoes()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA);
        // Gravity tag mutations: 1 (Wide Well), 2 (Tidal Lock), 10 (Binary Seed)
        s.MutationMask = (1u << 1) | (1u << 2);
        s.RecomputeMods();
        Assert.False(s.HasSynergy(MutationTag.Gravity));

        s.MutationMask |= (1u << 10);
        s.RecomputeMods();
        Assert.True(s.HasSynergy(MutationTag.Gravity));
    }

    [Fact]
    public void MultipleDistinctTagSynergies_CanBeActiveSimultaneously()
    {
        var s = new Singularity(0, Archetype.QuasarEngine, false, SeedA);
        // Gravity: 1, 2, 10; Spin: 3, 11, 13; Economy: 5, 6, 9
        s.MutationMask = (1u << 1) | (1u << 2) | (1u << 10)
                       | (1u << 3) | (1u << 11) | (1u << 13)
                       | (1u << 5) | (1u << 6) | (1u << 9);
        s.RecomputeMods();

        Assert.True(s.HasSynergy(MutationTag.Gravity));
        Assert.True(s.HasSynergy(MutationTag.Spin));
        Assert.True(s.HasSynergy(MutationTag.Economy));
        Assert.False(s.HasSynergy(MutationTag.Mobility));
        Assert.False(s.HasSynergy(MutationTag.Defense));
    }

    [Fact]
    public void GravitonBurstMutation_SpawnsLensingWellWhenCastingRailHurl()
    {
        var arena = new Arena(2, SeedA, bodyCount: 64, IntegratorMode.Sequential);
        var s = new Singularity(0, Archetype.QuasarEngine, false, SeedA) { TierIndex = 2, Log10Mass = ScaleTiers.FloorLog10Mass(2) + 2.0 };
        s.MutationMask |= (1u << 15); // Graviton Burst
        s.RecomputeMods();
        arena.Join(s, Vector2.Zero);
        arena.Inputs[0] = new InputCmd { PlayerId = 0, Aim = Vector2.UnitX, Buttons = InputCmd.BtnOffensive };

        arena.Step();

        Assert.True(arena.World.LensingWellCount >= 1);
    }

    [Fact]
    public void CooldownMult_ClampsReducedPortionAtZeroPointOneFloor()
    {
        var s = new Singularity(0, Archetype.QuasarEngine, false, SeedA);
        s.Mods = Mods.Identity;
        s.Mods.CooldownRed = 5.0f; // extreme reduction
        s.RecomputeStats();

        Assert.Equal(0.1f, s.Stats.CooldownMult, 5);
    }

    [Fact]
    public void ParalysisTicks_ReducesDriftSpeedAndGrants60TickImmunityOnExpiry()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA);
        s.RecomputeStats();
        float normalSpeed = s.Stats.MaxSpeed;

        s.ParalysisTicks = 2;
        s.RecomputeStats();
        Assert.True(s.Stats.MaxSpeed < normalSpeed);

        s.TickTimers();
        Assert.Equal(1, s.ParalysisTicks);
        Assert.Equal(0, s.ParalysisImmunityTicks);

        s.TickTimers();
        Assert.Equal(0, s.ParalysisTicks);
        Assert.Equal(60, s.ParalysisImmunityTicks);
    }

    [Fact]
    public void DraftPoolNearlyExhausted_StillProducesThreeDistinctDraftChoices()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA);
        s.RecomputeStats();
        // Own 15 of 16 mutations
        s.MutationMask = (1u << 15) - 1u;
        s.RecomputeMods();
        s.RecomputeStats();
        s.AddEssence(Defs.EssenceForLevel(1) + 10.0);

        Assert.True(s.DraftOpen);
        Assert.NotEqual(s.DraftChoices[0], s.DraftChoices[1]);
        Assert.NotEqual(s.DraftChoices[1], s.DraftChoices[2]);
        Assert.NotEqual(s.DraftChoices[0], s.DraftChoices[2]);
    }

    [Fact]
    public void AddEssence_LargeGrant_TriggersMultipleLevelsAndRotatesFreeAttributes()
    {
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, SeedA);
        s.RecomputeStats();
        int[] before = (int[])s.Attrs.Clone();
        double needLvl3 = Defs.EssenceForLevel(3) + 5.0;

        s.AddEssence(needLvl3);

        Assert.Equal(3, s.Level);
        Assert.Equal(3, s.PendingDrafts);
        Assert.True(s.DraftOpen);
        Assert.Equal(before[1] + 1, s.Attrs[1]);
        Assert.Equal(before[2] + 1, s.Attrs[2]);
        Assert.Equal(before[3] + 1, s.Attrs[3]);
    }

    // =========================================================================
    // 3. BOSS PHASES
    // =========================================================================

    [Fact]
    public void MitoticLeviathan_StaysStationaryWhileStadiumBossNotAwakened()
    {
        var arena = new Arena(1, SeedA, bodyCount: 120, IntegratorMode.Sequential, ArenaRuleset.CampaignStadium);
        Assert.NotNull(arena.StadiumMap);
        Assert.False(arena.StadiumMap!.BossAwakened);
        int bossIdx = FindBodyByVisual(arena.World, BioVisual.MitoticLeviathan);
        Assert.True(bossIdx >= 0);
        Vector2 startPos = arena.World.Bodies[bossIdx].Position;

        for (int t = 0; t < 20; t++) arena.Step();

        Assert.Equal(startPos, arena.World.Bodies[bossIdx].Position);
        Assert.Equal(Vector2.Zero, arena.World.Bodies[bossIdx].Velocity);
    }

    [Fact]
    public void TriggerMitoticCleavage_SpawnsTwinDaughtersWith3PlatesAnd2FlagellateReinforcements()
    {
        var arena = new Arena(1, SeedA, bodyCount: 120, IntegratorMode.Sequential, ArenaRuleset.CampaignStadium);
        int bossIdx = FindBodyByVisual(arena.World, BioVisual.MitoticLeviathan);
        Assert.True(bossIdx >= 0);
        int flagBefore = CountBodiesByVisual(arena.World, BioVisual.FlagellateSwimmer);

        Internal(arena.World, "TriggerMitoticCleavage", bossIdx);

        int daughters = 0;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            ref readonly var b = ref arena.World.Bodies[i];
            if (b.Alive != 0 && b.Class == BodyClass.Apex && b.VisualType == BioVisual.MitoticDaughter)
            {
                daughters++;
                Assert.Equal((byte)3, b.ArmorPlates);
            }
        }
        Assert.Equal(2, daughters);
        Assert.Equal(flagBefore + 2, CountBodiesByVisual(arena.World, BioVisual.FlagellateSwimmer));
    }

    [Fact]
    public void PlanetaryAegisGrid_TransitionsToOrbitalCoreReactorWhenFewerThanThreeShieldsSurvive()
    {
        var arena = new Arena(3, SeedA, bodyCount: 200, IntegratorMode.Sequential);
        int bossIdx = FindBodyByVisual(arena.World, OrbitalVisual.PlanetaryAegisGrid);
        Assert.True(bossIdx >= 0);

        // Kill 6 of the 8 anchored shield pylons while leaving Strain == 0
        int killed = 0;
        for (int i = 0; i < arena.World.BodyCount && killed < 6; i++)
        {
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].Anchor == bossIdx && arena.World.Bodies[i].VisualType == OrbitalVisual.MagneticPylon)
            {
                arena.World.Bodies[i].Alive = 0;
                killed++;
            }
        }
        Assert.Equal(6, killed);
        arena.World.Bodies[bossIdx].Strain = 0f;

        arena.Step();

        Assert.Equal(OrbitalVisual.OrbitalCoreReactor, arena.World.Bodies[bossIdx].VisualType);
        Assert.Equal(75f, arena.World.Bodies[bossIdx].MassResistance);
        Assert.Equal(55f, arena.World.Bodies[bossIdx].Mass);
        Assert.Equal((byte)3, arena.World.Bodies[bossIdx].ArmorPlates);
    }

    [Fact]
    public void PlanetaryAegisGrid_TransitionConvertsSurvivingShieldsIntoCapacitorClusters()
    {
        var arena = new Arena(3, SeedA, bodyCount: 200, IntegratorMode.Sequential);
        int bossIdx = FindBodyByVisual(arena.World, OrbitalVisual.PlanetaryAegisGrid);
        Assert.True(bossIdx >= 0);
        arena.World.Bodies[bossIdx].Strain = 0.55f;

        int capsBefore = CountBodiesByVisual(arena.World, OrbitalVisual.CapacitorCluster);
        arena.Step();
        int capsAfter = CountBodiesByVisual(arena.World, OrbitalVisual.CapacitorCluster);

        Assert.Equal(OrbitalVisual.OrbitalCoreReactor, arena.World.Bodies[bossIdx].VisualType);
        Assert.True(capsAfter >= capsBefore + 8);
    }

    [Fact]
    public void OrbitalCoreReactor_EmpPulseParalyzesNearbyPlayerAndRespectsImmunity()
    {
        var arena = new Arena(3, SeedA, bodyCount: 160, IntegratorMode.Sequential);
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA) { TierIndex = 3, Log10Mass = ScaleTiers.FloorLog10Mass(3) + 4.0 };
        arena.Join(s, new Vector2(90f, 0f));

        int bossIdx = FindBodyByVisual(arena.World, OrbitalVisual.PlanetaryAegisGrid);
        arena.World.Bodies[bossIdx].Strain = 0.6f;
        arena.Step(); // transitions to OrbitalCoreReactor
        Assert.Equal(OrbitalVisual.OrbitalCoreReactor, arena.World.Bodies[bossIdx].VisualType);

        // Advance to just before a 150-tick boundary and place player close to reactor
        arena.World.Tick = 149;
        arena.World.Attractors[0].Position = arena.World.Bodies[bossIdx].Position + new Vector2(40f, 0f);
        s.IsolationTicks = 0;
        s.ParalysisTicks = 0;
        s.ParalysisImmunityTicks = 0;

        arena.Step();
        Assert.Equal(90, s.ParalysisTicks);

        // With immunity active, EMP must not re-apply paralysis
        s.ParalysisTicks = 0;
        s.ParalysisImmunityTicks = 30;
        arena.World.Tick = 299;
        arena.World.Attractors[0].Position = arena.World.Bodies[bossIdx].Position + new Vector2(40f, 0f);
        arena.Step();
        Assert.Equal(0, s.ParalysisTicks);
    }

    [Fact]
    public void SovereignPhaseShift1_At70PercentIntegrity_SpawnsThreeBioticGeneratorsAndSetsSubScaleMode1()
    {
        var arena = new Arena(4, SeedA, bodyCount: 160, IntegratorMode.Sequential);
        int bossIdx = FindBodyByClass(arena.World, BodyClass.Apex);
        Assert.True(bossIdx >= 0);

        arena.Step(); // initialize tracker
        arena.World.Bodies[bossIdx].MassResistance *= 0.65f;
        int genBefore = CountBodiesByVisual(arena.World, BioVisual.BioticGenerator);

        arena.Step();

        Assert.Equal((byte)1, arena.SovereignSubScaleMode);
        Assert.Equal((ushort)600, arena.PhaseShiftTicks);
        Assert.Equal(genBefore + 3, CountBodiesByVisual(arena.World, BioVisual.BioticGenerator));
    }

    [Fact]
    public void SovereignPhaseShift2_At35PercentIntegrity_ReducesBossResistanceAndSetsSubScaleMode2()
    {
        var arena = new Arena(5, SeedA, bodyCount: 160, IntegratorMode.Sequential);
        int bossIdx = FindBodyByClass(arena.World, BodyClass.Apex);
        Assert.True(bossIdx >= 0);

        arena.Step(); // initialize tracker
        arena.World.Bodies[bossIdx].MassResistance *= 0.65f;
        arena.Step(); // Phase 1

        float resBeforeP2 = arena.World.Bodies[bossIdx].MassResistance * 0.50f;
        arena.World.Bodies[bossIdx].MassResistance = resBeforeP2;
        arena.Step(); // Phase 2 (<= 35%)

        Assert.Equal((byte)2, arena.SovereignSubScaleMode);
        Assert.Equal((ushort)600, arena.PhaseShiftTicks);
        Assert.True(arena.World.Bodies[bossIdx].MassResistance < resBeforeP2);
    }

    [Fact]
    public void AbyssalBehemoth_RemainsSealedAt400ResistanceWhilePlayerBelowThreatProgress()
    {
        var host = new SimHost(SeedA, bodiesPerTier: 200, ArenaRuleset.CampaignStadium);
        var p = host.AddSingularity(Archetype.KerrVortex, false, startTier: 2);
        var arena = host.GetArena(2);
        Assert.NotNull(arena.Abyss);

        p.Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.10 * ScaleTiers.DecadesPerTier;
        arena.World.Attractors[0].Log10Mass = p.Log10Mass;
        host.Step();

        int bossIdx = AbyssalCampaign.BossSlot(arena.World);
        Assert.Equal(Area2Tuning.SealedResistance, arena.World.Bodies[bossIdx].MassResistance);
    }

    [Fact]
    public void AbyssalBehemoth_PulseShoveRespectsIsolationTicks()
    {
        var host = new SimHost(SeedA, bodiesPerTier: 200, ArenaRuleset.CampaignStadium);
        var p = host.AddSingularity(Archetype.SchwarzschildMaw, false, startTier: 2);
        var arena = host.GetArena(2);
        Assert.NotNull(arena.Abyss);

        p.Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.50 * ScaleTiers.DecadesPerTier;
        arena.World.Attractors[0].Log10Mass = p.Log10Mass;
        arena.World.Attractors[0].Position = arena.World.Bodies[AbyssalCampaign.BossSlot(arena.World)].Position + new Vector2(100f, 0f);
        arena.World.Attractors[0].Velocity = Vector2.Zero;
        p.IsolationTicks = 200;

        for (int t = 0; t < Area2Tuning.PulsePeriodTicks + 2; t++) host.Step();

        // While isolated, pulse must not impart the 650 u/s shove
        Assert.True(arena.World.Attractors[0].Velocity.Length() < 100f);
    }

    [Fact]
    public void ContainmentDrone_PullsOnlyAfterItsIntroAndWarning()
    {
        var host = new SimHost(SeedA, ruleset: ArenaRuleset.CampaignStadium);
        var p = host.AddSingularity(Archetype.KerrVortex, false, startTier: 2);
        var arena = host.GetArena(2);
        var abyss = arena.Abyss!;
        p.Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.60 * ScaleTiers.DecadesPerTier;
        arena.World.Attractors[0].Log10Mass = p.Log10Mass;
        host.Step();
        Assert.Equal(Area2Stage.BreakBehemoth, arena.AbyssStage);

        abyss.BossIntegrity = 0f; // the Behemoth breaks and the drone comes out
        host.Step();
        Assert.Equal(Area2Stage.DestroyDrone, arena.AbyssStage);

        int firstPull = Area2Tuning.DroneIntroTicks + Area2Tuning.DronePullPeriodTicks - Area2Tuning.DronePullTicks;
        while (abyss.DroneAgeTicks < Area2Tuning.DroneIntroTicks + Area2Tuning.DronePullPeriodTicks - 1)
        {
            // Hold the player still inside the beam's reach, so one tick shows what the drone does to it.
            var drone = arena.World.Bodies[AbyssalCampaign.BossBodyIndex].Position;
            ref var at = ref arena.World.Attractors[0];
            at.Position = drone + new Vector2(150f, 0f);
            at.Velocity = Vector2.Zero;
            at.InvulnTicks = 30;
            host.Step();

            float towardDrone = -arena.World.Attractors[0].Velocity.X;
            bool shouldPull = abyss.DroneAgeTicks >= firstPull;
            Assert.Equal(shouldPull, GravityWorld.DronePullActive(abyss));
            Assert.True(shouldPull ? towardDrone > 3f : towardDrone < 1f, $"Drone age {abyss.DroneAgeTicks}: moved {towardDrone} toward the drone.");
        }
    }

    // =========================================================================
    // 4. AREA CHANGES & SCALE REBASING
    // =========================================================================

    [Fact]
    public void ScaleRebaser_Normalize_DoesNotExceedMaxTier5()
    {
        var coord = new CompositeCoord(5, new Vector2(100f, 100f), ScaleTiers.FloorLog10Mass(5) + 20.0);
        int delta = ScaleRebaser.Normalize(ref coord);

        Assert.Equal(0, delta);
        Assert.Equal(ScaleTiers.MaxTier, coord.TierIndex);
    }

    [Fact]
    public void ScaleRebaser_TierForMass_MapsAllFiveTierFloorsAccurately()
    {
        for (int tier = ScaleTiers.MinTier; tier <= ScaleTiers.MaxTier; tier++)
        {
            Assert.Equal(tier, ScaleRebaser.TierForMass(ScaleTiers.FloorLog10Mass(tier) + 0.01));
        }
    }

    [Fact]
    public void ResetTierLocalTimers_ZeroesAllThirteenActiveTimersAndCounters()
    {
        var s = new Singularity(0, Archetype.QuasarEngine, false, SeedA)
        {
            SurgeTicks = 10, JetTicks = 20, AtpSurgeTicks = 30, CarapaceTicks = 40,
            FluxShieldTicks = 50, OverchargeSurgeTicks = 60, CapacitorCount = 4,
            DashTicks = 15, ParalysisTicks = 25, ParalysisImmunityTicks = 35,
            PhaseParryTicks = 12, DestabilizedTicks = 45, LashCooldownTicks = 18,
        };

        s.ResetTierLocalTimers();

        Assert.Equal(0, s.SurgeTicks);
        Assert.Equal(0, s.JetTicks);
        Assert.Equal(0, s.AtpSurgeTicks);
        Assert.Equal(0, s.CarapaceTicks);
        Assert.Equal(0, s.FluxShieldTicks);
        Assert.Equal(0, s.OverchargeSurgeTicks);
        Assert.Equal(0, s.CapacitorCount);
        Assert.Equal(0, s.DashTicks);
        Assert.Equal(0, s.ParalysisTicks);
        Assert.Equal(0, s.ParalysisImmunityTicks);
        Assert.Equal(0, s.PhaseParryTicks);
        Assert.Equal(0, s.DestabilizedTicks);
        Assert.Equal(0, s.LashCooldownTicks);
    }

    [Fact]
    public void Tier3_CapacitorClusterFifthConsumption_Grants180TickOverchargeSurgeAndResetsCounter()
    {
        var arena = new Arena(3, SeedA, bodyCount: 160, IntegratorMode.Sequential);
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA)
        {
            TierIndex = 3,
            Log10Mass = ScaleTiers.FloorLog10Mass(3) + 3.0,
            CapacitorCount = 4,
        };
        arena.Join(s, new Vector2(400, 400));

        // Place one CapacitorCluster right at the player horizon
        int capIdx = FindBodyByVisual(arena.World, OrbitalVisual.CapacitorCluster);
        Assert.True(capIdx >= 0);
        arena.World.Bodies[capIdx].Position = new Vector2(400, 400);
        arena.World.Bodies[capIdx].MassResistance = 0.1f;

        arena.Step();

        Assert.Equal(0, s.CapacitorCount);
        Assert.Equal(180, s.OverchargeSurgeTicks);
    }

    [Fact]
    public void Tier3_MagneticPylonConsumption_Grants300TickFluxShieldBuff()
    {
        var arena = new Arena(3, SeedA, bodyCount: 160, IntegratorMode.Sequential);
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA)
        {
            TierIndex = 3,
            Log10Mass = ScaleTiers.FloorLog10Mass(3) + 4.0,
        };
        arena.Join(s, new Vector2(-400, -400));

        int pylonIdx = FindBodyByVisual(arena.World, OrbitalVisual.MagneticPylon);
        Assert.True(pylonIdx >= 0);
        arena.World.Bodies[pylonIdx].Position = new Vector2(-400, -400);
        arena.World.Bodies[pylonIdx].MassResistance = 0.1f;

        arena.Step();

        Assert.Equal(300, s.FluxShieldTicks);
    }

    // =========================================================================
    // 5. RESPAWNS & COLLAPSE
    // =========================================================================

    [Fact]
    public void Collapse_Tier1FirstTime_ConsumesGraceRespawnAndResetsMassAndTimers()
    {
        var rng = new DetRng(SeedA);
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA)
        {
            TierIndex = 1,
            RespawnsLeft = 1,
            Log10Mass = Arena.CriticalMassFloor(1) - 0.5,
            SurgeTicks = 40,
            StabilizationTicks = 90,
            PrevButtons = InputCmd.BtnPrimary,
        };
        s.Cooldowns[0] = 100;

        bool respawned = s.Collapse(ref rng);

        Assert.True(respawned);
        Assert.True(s.Alive);
        Assert.Equal(0, s.RespawnsLeft);
        Assert.Equal(ScaleTiers.FloorLog10Mass(1) + 0.05 * ScaleTiers.DecadesPerTier, s.Log10Mass, 6);
        Assert.Equal(0, s.Cooldowns[0]);
        Assert.Equal(0, s.SurgeTicks);
        Assert.Equal(0, s.StabilizationTicks);
        Assert.Equal((ushort)0, s.PrevButtons);
    }

    [Fact]
    public void Collapse_Tier1SecondTime_KillsSingularityAndClampsToCollapseFloor()
    {
        var rng = new DetRng(SeedA);
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA)
        {
            TierIndex = 1,
            RespawnsLeft = 0,
            Log10Mass = Arena.CriticalMassFloor(1) - 3.0,
        };

        bool respawned = s.Collapse(ref rng);

        Assert.False(respawned);
        Assert.False(s.Alive);
        Assert.Equal(Arena.CriticalMassFloor(1), s.Log10Mass, 6);
    }

    [Fact]
    public void Collapse_Tier2WithGraceRespawn_RespawnsAtTier2FloorPlusFivePercent()
    {
        var rng = new DetRng(SeedA);
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, SeedA)
        {
            TierIndex = 2,
            RespawnsLeft = 1,
            Log10Mass = Arena.CriticalMassFloor(2) - 0.1,
        };

        bool respawned = s.Collapse(ref rng);

        Assert.True(respawned);
        Assert.True(s.Alive);
        Assert.Equal(0, s.RespawnsLeft);
        Assert.Equal(ScaleTiers.FloorLog10Mass(2) + 0.05 * ScaleTiers.DecadesPerTier, s.Log10Mass, 6);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Collapse_Tiers3To5_AreSuddenDeathEvenWithRespawnsLeft(int tier)
    {
        var rng = new DetRng(SeedA);
        var s = new Singularity(0, Archetype.QuasarEngine, false, SeedA)
        {
            TierIndex = tier,
            RespawnsLeft = 1,
            Log10Mass = Arena.CriticalMassFloor(tier) - 0.5,
        };

        bool respawned = s.Collapse(ref rng);

        Assert.False(respawned);
        Assert.False(s.Alive);
        Assert.Equal(1, s.RespawnsLeft); // untouched because sudden death
    }

    [Fact]
    public void Arena_CollapseInCampaignStadium_RespawnsAtStadiumPlayerSpawn()
    {
        var arena = new Arena(1, SeedA, bodyCount: 100, IntegratorMode.Sequential, ArenaRuleset.CampaignStadium);
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA)
        {
            TierIndex = 1,
            RespawnsLeft = 1,
            Log10Mass = Arena.CriticalMassFloor(1) - 0.2,
        };
        arena.Join(s, new Vector2(200f, 150f));
        arena.World.Attractors[0].Log10Mass = s.Log10Mass;

        arena.Step();

        Assert.True(s.Alive);
        Assert.Equal(0, s.RespawnsLeft);
        Assert.Equal(arena.StadiumMap!.PlayerSpawn, arena.World.Attractors[0].Position);
    }

    [Fact]
    public void Arena_CollapseRespawn_ReleasesAllOrbitingBodiesAndZeroesOrbitCount()
    {
        var arena = new Arena(1, SeedA, bodyCount: 100, IntegratorMode.Sequential);
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA)
        {
            TierIndex = 1,
            RespawnsLeft = 1,
            Log10Mass = Arena.CriticalMassFloor(1) - 0.2,
        };
        arena.Join(s, Vector2.Zero);
        arena.World.Attractors[0].Log10Mass = s.Log10Mass;
        arena.World.Attractors[0].OrbitCount = 2;

        // Mark two Sub bodies as orbiting attractor 0
        int marked = 0;
        for (int b = 0; b < arena.World.BodyCount && marked < 2; b++)
        {
            if (arena.World.Bodies[b].Alive != 0 && arena.World.Bodies[b].Class == BodyClass.Sub)
            {
                arena.World.Bodies[b].OrbitState = 1;
                arena.World.Bodies[b].Anchor = 0;
                marked++;
            }
        }
        Assert.Equal(2, marked);

        arena.Step();

        Assert.Equal(0, arena.World.Attractors[0].OrbitCount);
        for (int b = 0; b < arena.World.BodyCount; b++)
        {
            Assert.False(arena.World.Bodies[b].OrbitState == 1 && arena.World.Bodies[b].Anchor == 0);
        }
    }

    [Fact]
    public void ProtectArrival_Grants180TickIsolationAndClearsNearbyHazards()
    {
        var host = new SimHost(SeedA, bodiesPerTier: 200, ArenaRuleset.CampaignStadium);
        var p = host.AddSingularity(Archetype.SchwarzschildMaw, false, startTier: 2);
        var arena = host.GetArena(2);
        var abyss = arena.Abyss!;

        // Place a hazard right on top of arrival point
        int hz = FindBodyByClass(arena.World, BodyClass.Hazard);
        Assert.True(hz >= 0);
        arena.World.Bodies[hz].Position = abyss.ArrivalPoint + new Vector2(10f, 0f);

        Internal(arena, "ProtectArrival", 0, p, abyss);

        Assert.Equal(Arena.ArrivalProtectionTicks, p.IsolationTicks);
        Assert.Equal(Arena.ArrivalProtectionTicks, arena.World.Attractors[0].InvulnTicks);
        float dist = Vector2.Distance(arena.World.Bodies[hz].Position, abyss.ArrivalPoint);
        Assert.True(dist >= AbyssalCampaign.ArrivalHazardClearance - 1f);
    }

    [Fact]
    public void Collapse_DeadSingularity_DeactivatesAttractorSlot()
    {
        var arena = new Arena(3, SeedA, bodyCount: 64, IntegratorMode.Sequential);
        var s = new Singularity(0, Archetype.KerrVortex, false, SeedA)
        {
            TierIndex = 3,
            Log10Mass = Arena.CriticalMassFloor(3) - 0.5,
        };
        arena.Join(s, Vector2.Zero);
        arena.World.Attractors[0].Log10Mass = s.Log10Mass;

        arena.Step();

        Assert.False(s.Alive);
        Assert.Equal((byte)0, arena.World.Attractors[0].Active);
    }

    // =========================================================================
    // 6. TWO PLAYERS
    // =========================================================================

    [Fact]
    public void TwoPlayers_IndependentInputsRouteOnlyToMatchingPlayerId()
    {
        var host = new SimHost(SeedA, bodiesPerTier: 64, ArenaRuleset.ClassicArena);
        var p0 = host.AddSingularity(Archetype.KerrVortex, false, 1, new Vector2(-300, 0));
        var p1 = host.AddSingularity(Archetype.QuasarEngine, false, 1, new Vector2(300, 0));
        host.AddPeer(1);

        host.SubmitInput(new InputCmd { PlayerId = (byte)p0.Id, Move = Vector2.UnitX });
        host.SubmitInput(new InputCmd { PlayerId = (byte)p1.Id, Move = -Vector2.UnitY });
        for (int t = 0; t < 15; t++) host.Step();

        var arena = host.GetArena(1);
        Assert.True(arena.World.Attractors[0].Position.X > -300f);
        Assert.True(arena.World.Attractors[1].Position.Y < 0f);
    }

    [Fact]
    public void TwoPlayers_ReceiveInputRejectsSpoofedPlayerIdFromWrongPeer()
    {
        var host = new SimHost(SeedA, bodiesPerTier: 64, ArenaRuleset.ClassicArena);
        host.AddSingularity(Archetype.KerrVortex, false, 1, new Vector2(-200, 0));
        host.AddSingularity(Archetype.QuasarEngine, false, 1, new Vector2(200, 0));
        host.AddPeer(1);

        byte[] buf = new byte[64];
        int len = PacketCodec.WriteInput(buf, new InputCmd { Tick = 1, PlayerId = 0, Move = Vector2.UnitX });
        bool accepted = host.ReceiveInput(fromPeerId: 1, buf.AsSpan(0, len));

        Assert.False(accepted);
        Assert.True(host.RejectedPackets >= 1);
    }

    [Fact]
    public void TwoPlayers_LargerDevoursSmallerInDuelAndIncrementsKills()
    {
        var arena = new Arena(3, SeedA, bodyCount: 64, IntegratorMode.Sequential);
        var big = new Singularity(0, Archetype.SchwarzschildMaw, false, SeedA) { TierIndex = 3, Log10Mass = ScaleTiers.FloorLog10Mass(3) + 6.0 };
        var small = new Singularity(1, Archetype.KerrVortex, false, SeedA) { TierIndex = 3, Log10Mass = ScaleTiers.FloorLog10Mass(3) + 0.5 };
        arena.Join(big, Vector2.Zero);
        arena.Join(small, new Vector2(5f, 0f));

        arena.Step();

        Assert.False(small.Alive);
        Assert.True(big.Alive);
        Assert.Equal(1, big.Kills);
    }

    [Fact]
    public void TwoPlayers_IsolatedPlayerCannotBeDevouredInOverlapDuel()
    {
        var arena = new Arena(3, SeedA, bodyCount: 64, IntegratorMode.Sequential);
        var big = new Singularity(0, Archetype.SchwarzschildMaw, false, SeedA) { TierIndex = 3, Log10Mass = ScaleTiers.FloorLog10Mass(3) + 6.0 };
        var small = new Singularity(1, Archetype.KerrVortex, false, SeedA) { TierIndex = 3, Log10Mass = ScaleTiers.FloorLog10Mass(3) + 0.5, IsolationTicks = 60 };
        arena.Join(big, Vector2.Zero);
        arena.Join(small, new Vector2(2f, 0f));

        arena.Step();

        Assert.True(small.Alive);
        Assert.Equal(0, big.Kills);
    }

    [Fact]
    public void TwoPlayers_LastSingularityStandingEndsMatchWithVictoryByConsumption()
    {
        var host = new SimHost(SeedA, bodiesPerTier: 64, ArenaRuleset.ClassicArena);
        var p0 = host.AddSingularity(Archetype.SchwarzschildMaw, false, 3, Vector2.Zero);
        var p1 = host.AddSingularity(Archetype.KerrVortex, false, 3, new Vector2(4f, 0f));
        p0.Log10Mass = ScaleTiers.FloorLog10Mass(3) + 6.0;
        p1.Log10Mass = ScaleTiers.FloorLog10Mass(3) + 0.2;
        var a3 = host.GetArena(3);
        a3.World.Attractors[0].Log10Mass = p0.Log10Mass;
        a3.World.Attractors[1].Log10Mass = p1.Log10Mass;

        host.Step();

        Assert.Equal(MatchOutcome.VictoryByConsumption, host.Outcome);
        Assert.Equal(p0.Id, host.WinnerId);
        Assert.True(host.HasWon(p0.Id));
        Assert.False(host.HasWon(p1.Id));
    }

    [Fact]
    public void TwoPlayers_SameSeedAndInputs_GiveTheSamePositionsAndMasses()
    {
        static (Vector2 p0, Vector2 p1, double m0, double m1) Run()
        {
            var host = new SimHost(SeedB, bodiesPerTier: 120, ArenaRuleset.ClassicArena) { Mode = IntegratorMode.Sequential };
            host.AddSingularity(Archetype.KerrVortex, false, 2, new Vector2(-250, -100));
            host.AddSingularity(Archetype.QuasarEngine, false, 2, new Vector2(250, 100));
            for (int t = 0; t < 60; t++)
            {
                host.SubmitInput(new InputCmd { Tick = (uint)t, PlayerId = 0, Move = new Vector2(1, 0.25f), Aim = Vector2.UnitX, Buttons = (ushort)(t == 10 ? InputCmd.BtnPrimary : 0) });
                host.SubmitInput(new InputCmd { Tick = (uint)t, PlayerId = 1, Move = new Vector2(-1, -0.25f), Aim = -Vector2.UnitX, Buttons = (ushort)(t == 20 ? InputCmd.BtnMobility : 0) });
                host.Step();
            }
            var a = host.GetArena(2);
            return (a.World.Attractors[0].Position, a.World.Attractors[1].Position, a.Members[0].Log10Mass, a.Members[1].Log10Mass);
        }

        var r1 = Run();
        var r2 = Run();
        Assert.Equal(r1.p0, r2.p0);
        Assert.Equal(r1.p1, r2.p1);
        Assert.Equal(r1.m0, r2.m0);
        Assert.Equal(r1.m1, r2.m1);
    }

    // =========================================================================
    // Helpers
    // =========================================================================

    private static int FindBodyByVisual(GravityWorld w, byte visualType)
    {
        for (int i = 0; i < w.BodyCount; i++)
            if (w.Bodies[i].Alive != 0 && w.Bodies[i].VisualType == visualType) return i;
        return -1;
    }

    private static int FindBodyByClass(GravityWorld w, BodyClass cls)
    {
        for (int i = 0; i < w.BodyCount; i++)
            if (w.Bodies[i].Alive != 0 && w.Bodies[i].Class == cls) return i;
        return -1;
    }

    private static int CountBodiesByVisual(GravityWorld w, byte visualType)
    {
        int n = 0;
        for (int i = 0; i < w.BodyCount; i++)
            if (w.Bodies[i].Alive != 0 && w.Bodies[i].VisualType == visualType) n++;
        return n;
    }
}
