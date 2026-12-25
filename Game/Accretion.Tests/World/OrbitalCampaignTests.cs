using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

[Collection("Whole runs")]
public class OrbitalCampaignTests
{
    private static readonly ulong[] FixedSeeds = { 101UL, 202UL, 303UL, 404UL, 505UL, 606UL, 707UL, 808UL, 909UL, 1010UL };

    private static SimHost CreateArea3Host(ulong seed, Archetype arch = Archetype.SchwarzschildMaw)
    {
        var host = new SimHost(seed, TierSpawner.DefaultCount, ArenaRuleset.CampaignStadium, finalCampaignArea: 3)
        {
            Mode = IntegratorMode.Sequential,
        };
        var s = host.AddSingularity(arch, rival: false, startTier: 1);
        // Place directly into Area 3 via AttachArrival-equivalent path by advancing Area 2 clear,
        // or by starting in Area 2 and clearing it so the crossing path is exercised.
        var a3 = host.GetArena(3);
        Assert.NotNull(a3.Orbital);
        host.Place(s.Id, 3, a3.Orbital!.ArrivalPoint);
        s.TierIndex = 3;
        s.Log10Mass = ScaleTiers.FloorLog10Mass(3);
        a3.World.Attractors[0].Log10Mass = s.Log10Mass;
        s.IsolationTicks = Arena.ArrivalProtectionTicks;
        a3.World.Attractors[0].IsolationTicks = Arena.ArrivalProtectionTicks;
        a3.World.Attractors[0].InvulnTicks = Arena.ArrivalProtectionTicks;
        return host;
    }

    private static void StepWith(SimHost host, in InputCmd cmd)
    {
        host.SubmitInput(cmd);
        host.Step();
    }

    [Fact]
    public void LastCampaignArea_Remains_Two_And_Default_Host_Is_Tick_Identical()
    {
        Assert.Equal(2, SimHost.LastCampaignArea);

        var a = new SimHost(42UL, TierSpawner.DefaultCount, ArenaRuleset.CampaignStadium) { Mode = IntegratorMode.Sequential };
        var b = new SimHost(42UL, TierSpawner.DefaultCount, ArenaRuleset.CampaignStadium, SimHost.LastCampaignArea) { Mode = IntegratorMode.Sequential };
        Assert.Equal(2, a.FinalCampaignArea);
        Assert.Equal(2, b.FinalCampaignArea);

        a.AddSingularity(Archetype.SchwarzschildMaw, false, 1);
        b.AddSingularity(Archetype.SchwarzschildMaw, false, 1);

        // Tier 3 on a default host stays ClassicArena (Orbital == null)
        Assert.Null(a.GetArena(3).Orbital);
        Assert.Equal(ArenaRuleset.ClassicArena, a.GetArena(3).Ruleset);

        for (uint t = 0; t < 240; t++)
        {
            var cmd = new InputCmd { Tick = t, PlayerId = 0, Move = new Vector2(1f, 0.2f), Aim = Vector2.UnitX };
            StepWith(a, cmd);
            StepWith(b, cmd);
            Assert.Equal(a.Singularities[0].Log10Mass, b.Singularities[0].Log10Mass);
            Assert.Equal(a.Arenas[1]!.World.Attractors[0].Position, b.Arenas[1]!.World.Attractors[0].Position);
        }

        // Clearing Area 2 on default host (FinalCampaignArea == 2) still wins immediately with ClearedArea == 2
        var host2 = new SimHost(42UL, TierSpawner.DefaultCount, ArenaRuleset.CampaignStadium) { Mode = IntegratorMode.Sequential };
        var p = host2.AddSingularity(Archetype.SchwarzschildMaw, false, 2);
        var a2 = host2.GetArena(2);
        a2.Abyss!.BossExposed = true;
        a2.Abyss.DroneAgeTicks = Area2Tuning.DroneIntroTicks + 1;
        a2.Abyss.BossIntegrity = 0f;
        // Step once to move AbyssStage -> BreakBehemoth -> DestroyDrone, then consume boss
        p.Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.50 * ScaleTiers.DecadesPerTier;
        a2.World.Attractors[0].Log10Mass = p.Log10Mass;
        StepWith(host2, new InputCmd { Tick = 0, PlayerId = 0 });
        a2.World.Bodies[AbyssalCampaign.BossBodyIndex].Alive = 0;
        StepWith(host2, new InputCmd { Tick = 1, PlayerId = 0 });
        Assert.Equal(MatchOutcome.VictoryAreaCleared, host2.Outcome);
        Assert.Equal(2, host2.ClearedArea);
    }

    [Fact]
    public void FinalCampaignArea_Three_Crosses_Area2_To_Area3_And_Wins_On_Area3_Clear()
    {
        var host = new SimHost(77UL, TierSpawner.DefaultCount, ArenaRuleset.CampaignStadium, finalCampaignArea: 3)
        {
            Mode = IntegratorMode.Sequential,
        };
        Assert.Equal(3, host.FinalCampaignArea);

        var p = host.AddSingularity(Archetype.SchwarzschildMaw, false, 2);
        var a2 = host.GetArena(2);
        Assert.NotNull(a2.Abyss);

        // Drive Area 2 through Feed -> BreakBehemoth -> DestroyDrone -> Cleared
        p.Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.50 * ScaleTiers.DecadesPerTier;
        a2.World.Attractors[0].Log10Mass = p.Log10Mass;
        a2.Abyss!.DroneAgeTicks = Area2Tuning.DroneIntroTicks + 1;
        a2.Abyss.BossIntegrity = 0f;
        StepWith(host, new InputCmd { Tick = 0, PlayerId = 0 });
        Assert.Equal(Area2Stage.DestroyDrone, a2.AbyssStage);

        a2.World.Bodies[AbyssalCampaign.BossBodyIndex].Alive = 0;
        StepWith(host, new InputCmd { Tick = 1, PlayerId = 0 });

        // Must cross into Area 3 instead of ending at Area 2
        Assert.Equal(MatchOutcome.Ongoing, host.Outcome);
        Assert.Equal(3, p.TierIndex);
        var a3 = host.GetArena(3);
        Assert.NotNull(a3.Orbital);
        Assert.Equal(Area3Stage.Charge, a3.OrbitalStage);
        Assert.Equal(a3.Orbital!.ArrivalPoint, a3.World.Attractors[0].Position);
        Assert.Equal(ScaleTiers.FloorLog10Mass(3), p.Log10Mass, 6);

        // Now drive Area 3 through Charge -> BreakGrid -> DestroyReactor -> Cleared
        p.Log10Mass = ScaleTiers.FloorLog10Mass(3) + 0.40 * ScaleTiers.DecadesPerTier;
        a3.World.Attractors[0].Log10Mass = p.Log10Mass;
        StepWith(host, new InputCmd { Tick = 2, PlayerId = 0 });
        Assert.Equal(Area3Stage.BreakGrid, a3.OrbitalStage);
        Assert.True(a3.Orbital.BossExposed);

        a3.Orbital.BossIntegrity = 0f;
        StepWith(host, new InputCmd { Tick = 3, PlayerId = 0 });
        Assert.Equal(Area3Stage.DestroyReactor, a3.OrbitalStage);
        Assert.True(a3.Orbital.ReactorAgeTicks >= 0);

        a3.World.Bodies[OrbitalCampaign.BossBodyIndex].Alive = 0;
        StepWith(host, new InputCmd { Tick = 4, PlayerId = 0 });
        Assert.Equal(Area3Stage.Cleared, a3.OrbitalStage);
        Assert.Equal(MatchOutcome.VictoryAreaCleared, host.Outcome);
        Assert.Equal(3, host.ClearedArea);
        Assert.True(host.HasWon(0));
    }

    [Fact]
    public void OrbitalCampaign_ArrivalPoint_Is_Safe_And_Walkable_Across_Fixed_Seeds()
    {
        foreach (ulong seed in FixedSeeds)
        {
            var host = new SimHost(seed, TierSpawner.DefaultCount, ArenaRuleset.CampaignStadium, finalCampaignArea: 3)
            {
                Mode = IntegratorMode.Sequential,
            };
            var a3 = host.GetArena(3);
            var orbital = a3.Orbital;
            Assert.NotNull(orbital);
            Assert.True(orbital!.RouteStepsFrom(orbital.ArrivalPoint, a3.World.Topology!.Elevation) > 0,
                $"Seed {seed}: arrival point must have a walkable route to citadel.");
            Assert.True(Vector2.Distance(orbital.ArrivalPoint, orbital.CitadelCenter) >= OrbitalCampaign.MinArrivalDistance * 0.75f,
                $"Seed {seed}: arrival point too close to citadel.");
        }
    }

    [Fact]
    public void MassCap_Holds_Before_Boss_Beaten_And_Passive_Growth_Ticks_In_Boss_Fight()
    {
        var host = CreateArea3Host(101UL);
        var a3 = host.GetArena(3);
        var p = host.Singularities[0];

        // Exceed Tier 4 floor before boss is beaten -> must be capped just below Tier 4 floor
        double nextFloor = ScaleTiers.FloorLog10Mass(4);
        p.Log10Mass = nextFloor + 1.0;
        a3.World.Attractors[0].Log10Mass = nextFloor + 1.0;
        StepWith(host, new InputCmd { Tick = 0, PlayerId = 0 });
        Assert.True(p.Log10Mass < nextFloor, "Area 3 mass cap must hold while boss is unbeaten.");
        Assert.Equal(Area3Stage.BreakGrid, a3.OrbitalStage);

        // Passive essence growth ticks in BreakGrid without eating anything
        double essenceBefore = p.DarkEssence;
        int levelBefore = p.Level;
        a3.World.Attractors[0].Position = new Vector2(-900f, 900f);
        for (uint t = 1; t <= 120; t++)
            StepWith(host, new InputCmd { Tick = t, PlayerId = 0 });
        Assert.True(p.DarkEssence > essenceBefore || p.Level > levelBefore,
            "Passive growth must grant essence during the Area 3 boss fight.");
    }

    [Fact]
    public void Phase1_Pulse_Warns_45_Ticks_Ahead_And_Phase2_Emp_Warns_60_Ticks_Every_240_With_60_Tick_Slowness()
    {
        var host = CreateArea3Host(202UL);
        var a3 = host.GetArena(3);
        var orbital = a3.Orbital!;
        var p = host.Singularities[0];

        // Expose Phase 1 boss
        p.Log10Mass = ScaleTiers.FloorLog10Mass(3) + 0.45 * ScaleTiers.DecadesPerTier;
        a3.World.Attractors[0].Log10Mass = p.Log10Mass;
        p.IsolationTicks = 0;
        a3.World.Attractors[0].IsolationTicks = 0;
        a3.World.Attractors[0].Position = new Vector2(140f, 0f);

        int pulseWarningTicksSeen = 0;
        bool pulseFired = false;
        for (uint t = 0; t < Area3Tuning.PulsePeriodTicks + 5; t++)
        {
            a3.World.Attractors[0].Position = new Vector2(140f, 0f);
            a3.World.Attractors[0].Velocity = Vector2.Zero;
            a3.World.Attractors[0].InvulnTicks = 10;
            StepWith(host, new InputCmd { Tick = t, PlayerId = 0 });
            if (orbital.PulseWarningActive) pulseWarningTicksSeen++;
            for (int e = 0; e < a3.World.EventCount; e++)
            {
                if (a3.World.Events[e].Kind == PhysEventKind.BossPulse)
                {
                    pulseFired = true;
                    Assert.Equal(Area3Tuning.PulseRadius, a3.World.Events[e].Value, 3);
                }
            }
            if (pulseFired) break;
        }
        Assert.True(pulseFired, "Phase 1 repulsor pulse must fire.");
        Assert.Equal(Area3Tuning.PulseWarningTicks, pulseWarningTicksSeen);

        // Transition to Phase 2 (OrbitalCoreReactor)
        orbital.BossIntegrity = 0f;
        StepWith(host, new InputCmd { Tick = host.Tick, PlayerId = 0 });
        Assert.Equal(Area3Stage.DestroyReactor, a3.OrbitalStage);
        Assert.Equal(0, orbital.ReactorAgeTicks);

        // Step 240 ticks and verify 60 ticks of EMP warning, firing at ReactorAgeTicks == 240, and 60-tick slowness
        int empWarningTicksSeen = 0;
        int empFireAge = -1;
        ushort paralysisAfterEmp = 0;
        for (int step = 0; step < Area3Tuning.EmpPeriodTicks + 5; step++)
        {
            // Keep player within EMP radius (190f) of orbiting reactor, without isolation/immunity
            ref readonly var reactor = ref a3.World.Bodies[OrbitalCampaign.BossBodyIndex];
            a3.World.Attractors[0].Position = reactor.Position + new Vector2(80f, 0f);
            a3.World.Attractors[0].Velocity = Vector2.Zero;
            a3.World.Attractors[0].InvulnTicks = 10;
            p.IsolationTicks = 0;
            a3.World.Attractors[0].IsolationTicks = 0;
            p.ParalysisImmunityTicks = 0;
            a3.World.Attractors[0].ParalysisImmunityTicks = 0;

            StepWith(host, new InputCmd { Tick = host.Tick, PlayerId = 0 });
            if (orbital.EmpWarningActive) empWarningTicksSeen++;
            for (int e = 0; e < a3.World.EventCount; e++)
            {
                if (a3.World.Events[e].Kind == PhysEventKind.BossPulse)
                {
                    empFireAge = orbital.ReactorAgeTicks;
                    paralysisAfterEmp = (ushort)p.ParalysisTicks;
                    Assert.Equal(Area3Tuning.EmpRadius, a3.World.Events[e].Value, 3);
                }
            }
            if (empFireAge >= 0) break;
        }

        Assert.Equal(Area3Tuning.EmpPeriodTicks, empFireAge);
        Assert.Equal(Area3Tuning.EmpWarningTicks, empWarningTicksSeen);
        Assert.Equal((ushort)Area3Tuning.EmpParalysisTicks, paralysisAfterEmp);
    }

    private static (SimHost Host, CampaignPilot Pilot) ReachArea3(ulong seed, Archetype archetype)
    {
        var host = new SimHost(seed, TierSpawner.DefaultCount, ArenaRuleset.CampaignStadium, finalCampaignArea: 3)
        {
            Mode = IntegratorMode.Sequential,
        };
        var player = host.AddSingularity(archetype, rival: false);
        var pilot = new CampaignPilot(seed);
        while (host.Outcome == MatchOutcome.Ongoing && player.TierIndex < 3 && host.Tick < 25 * 3600)
        {
            var (arena, index) = host.SlotOf(player.Id);
            StepWith(host, pilot.Think(arena, index, player, host.Tick));
        }
        Assert.Equal(MatchOutcome.Ongoing, host.Outcome);
        Assert.Equal(3, player.TierIndex);
        Assert.True(player.Level > 0 && player.MutationCount > 0);
        Assert.Contains(player.CoreSockets, core => core >= 0);
        Assert.Equal(ScaleTiers.FloorLog10Mass(3), player.Log10Mass, 6);
        return (host, pilot);
    }

    [Fact]
    public void Scripted_Player_Wins_Area3_On_At_Least_8_Of_10_Fixed_Seeds()
    {
        // No injected profile or mass: all ten players legally clear Areas 1 and 2.
        // Measure only the time spent in Area 3, from the genuine crossing.
        var results = new (bool Won, uint Ticks, string Trace)[FixedSeeds.Length];
        System.Threading.Tasks.Parallel.For(0, FixedSeeds.Length,
            new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, n =>
        {
            ulong seed = FixedSeeds[n];
            var (host, pilot) = ReachArea3(seed, Archetype.SchwarzschildMaw);
            var p = host.Singularities[0];
            uint arrival = host.Tick;
            int level = p.Level;
            uint mutations = p.MutationMask;
            var a3 = host.GetArena(3);
            while (host.Outcome == MatchOutcome.Ongoing && host.Tick - arrival < 10 * 3600)
            {
                var (arena, index) = host.SlotOf(p.Id);
                StepWith(host, pilot.Think(arena, index, p, host.Tick));
            }
            bool won = host.Outcome == MatchOutcome.VictoryAreaCleared && host.ClearedArea == 3;
            uint elapsed = host.Tick - arrival;
            results[n] = (won, elapsed, $"seed {seed}: arrival level {level}, mutations {mutations:X}, {host.Outcome} after {elapsed / 3600.0:F3} min, stage {a3.OrbitalStage}, progress {p.Progress:F3}");
        });
        string trace = string.Join(Environment.NewLine, Array.ConvertAll(results, result => result.Trace));
        Console.WriteLine(trace);
        int onTarget = Array.FindAll(results, result => result.Won && result.Ticks >= 6 * 3600 && result.Ticks <= 10 * 3600).Length;
        Assert.True(onTarget >= 8, $"Expected at least 8/10 wins in 6–10 minutes, got {onTarget}/10.\n{trace}");
    }

    [Fact]
    public void Reckless_Player_Loses_In_Area3_Sudden_Death()
    {
        var (host, _) = ReachArea3(303UL, Archetype.KerrVortex);
        var pilot = new CampaignPilot(303UL) { Reckless = true };
        var p = host.Singularities[0];
        uint arrival = host.Tick;
        for (int step = 0; step < 10 * 3600 && host.Outcome == MatchOutcome.Ongoing; step++)
        {
            var (arena, index) = host.SlotOf(p.Id);
            StepWith(host, pilot.Think(arena, index, p, host.Tick));
        }
        Assert.True(host.Outcome == MatchOutcome.DefeatCollapsed,
            $"Reckless carried-over player should collapse; got {host.Outcome} after {host.Tick - arrival} ticks, progress {p.Progress:F3}.");
        Assert.False(p.Alive);
    }

    [Fact]
    public void Broken_Reactor_Stops_Emp_And_Can_Be_Devoured()
    {
        var host = CreateArea3Host(202UL);
        var a3 = host.GetArena(3);
        var orbital = a3.Orbital!;
        var player = host.Singularities[0];
        player.Log10Mass = ScaleTiers.FloorLog10Mass(3) + 0.45 * ScaleTiers.DecadesPerTier;
        a3.World.Attractors[0].Log10Mass = player.Log10Mass;
        StepWith(host, new InputCmd { Tick = host.Tick, PlayerId = 0 });
        orbital.BossIntegrity = 0f;
        StepWith(host, new InputCmd { Tick = host.Tick, PlayerId = 0 });
        Assert.Equal(Area3Stage.DestroyReactor, a3.OrbitalStage);
        orbital.BossIntegrity = 0f;
        orbital.ReactorAgeTicks = Area3Tuning.EmpPeriodTicks - 1;
        a3.World.Attractors[0].Position = new Vector2(140f, 0f);
        a3.World.Attractors[0].Velocity = Vector2.Zero;
        StepWith(host, new InputCmd { Tick = host.Tick, PlayerId = 0 });
        Assert.Equal(-1, orbital.NextEmpTicksRemaining);
        Assert.False(orbital.EmpWarningActive);
        for (int e = 0; e < a3.World.EventCount; e++)
            Assert.NotEqual(PhysEventKind.BossPulse, a3.World.Events[e].Kind);
        // Real consumption, not a test-side deletion or integrity-only victory.
        for (int step = 0; step < 180 && host.Outcome == MatchOutcome.Ongoing; step++)
            StepWith(host, new InputCmd { Tick = host.Tick, PlayerId = 0 });
        Assert.Equal(MatchOutcome.VictoryAreaCleared, host.Outcome);
        Assert.Equal(3, host.ClearedArea);
    }

    [Fact]
    public void OrbitalCampaign_Step_Allocates_Zero_Bytes_Per_Tick()
    {
        var host = CreateArea3Host(404UL);
        var cmd = new[] { new InputCmd { Tick = 0, PlayerId = 0, Move = Vector2.UnitX, Aim = Vector2.UnitX } };

        // Warmup
        for (uint t = 0; t < 30; t++)
        {
            cmd[0].Tick = t;
            StepWith(host, cmd[0]);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (uint t = 30; t < 150; t++)
        {
            cmd[0].Tick = t;
            StepWith(host, cmd[0]);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }
}
