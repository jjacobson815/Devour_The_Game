using System;
using System.Linq;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

/// <summary>These use every core for a while, so they run alone and cannot disturb tests that count allocations.</summary>
[CollectionDefinition("Whole runs", DisableParallelization = true)]
public class WholeRunsCollection { }

[Collection("Whole runs")]
public class CampaignPacingTests
{
#if DEBUG
    private const int Runs = 6; // Debug steps about four times slower; Release plays all 20.
#else
    private const int Runs = 20;
#endif

    /// <summary>
    /// Whole runs, Area 1 included, played by a simple objective follower. Limits are wider than the design targets
    /// (6 to 10 minutes, boss at 4 to 6) so that a balance tweak does not break them, but a stuck run always does.
    /// </summary>
    [Fact]
    public void Full_Runs_Finish_Without_Getting_Stuck()
    {
        var problems = new System.Collections.Concurrent.ConcurrentBag<string>();
        var clears = new System.Collections.Concurrent.ConcurrentBag<double>();
        System.Threading.Tasks.Parallel.For(0, Runs, n =>
        {
            ulong seed = n == 0 ? 20261106UL : (ulong)(n * 7919);
            var host = new SimHost(seed, ruleset: ArenaRuleset.CampaignStadium) { Mode = IntegratorMode.Sequential };
            var player = host.AddSingularity((Archetype)(n % 3), false);
            var pilot = new CampaignPilot(seed);
            uint arrived = 0, lastLevelAt = 0, longestGap = 0;
            int level = 0;
            while (host.Outcome == MatchOutcome.Ongoing && host.Tick < 25 * 3600)
            {
                var (arena, idx) = host.SlotOf(player.Id);
                host.SubmitInput(pilot.Think(arena, idx, player, host.Tick));
                host.Step();
                if (player.TierIndex != 2) continue;
                if (arrived == 0) { arrived = lastLevelAt = host.Tick; level = player.Level; }
                if (player.Level != level) { level = player.Level; lastLevelAt = host.Tick; }
                longestGap = Math.Max(longestGap, host.Tick - lastLevelAt);
            }
            if (host.Outcome != MatchOutcome.VictoryAreaCleared || host.ClearedArea != 2) problems.Add($"seed {seed}: {host.Outcome} in area {player.TierIndex}");
            if (longestGap > 90 * 60) problems.Add($"seed {seed}: {longestGap / 60} s without an upgrade choice");
            clears.Add((host.Tick - arrived) / 3600.0);
        });
        Assert.True(problems.IsEmpty, string.Join("; ", problems));
        double median = clears.OrderBy(m => m).ElementAt(Runs / 2);
        Assert.InRange(median, 5.0, 11.0);
    }

    [Fact]
    public void A_Careless_Player_Can_Lose_In_Area_2()
    {
        var host = new SimHost(7920UL, ruleset: ArenaRuleset.CampaignStadium);
        var player = host.AddSingularity(Archetype.KerrVortex, false);
        var pilot = new CampaignPilot(7920UL) { Reckless = true };
        while (host.Outcome == MatchOutcome.Ongoing && host.Tick < 15 * 3600)
        {
            var (arena, idx) = host.SlotOf(player.Id);
            host.SubmitInput(pilot.Think(arena, idx, player, host.Tick));
            host.Step();
        }
        Assert.Equal(MatchOutcome.DefeatCollapsed, host.Outcome);
        Assert.Equal(2, player.TierIndex);
    }
}
