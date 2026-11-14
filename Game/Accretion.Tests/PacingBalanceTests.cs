using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Accretion.Tests;

public class PacingBalanceTests
{
    private readonly ITestOutputHelper _out;

    public PacingBalanceTests(ITestOutputHelper output)
    {
        _out = output;
    }

    [Fact]
    public void BaseGainScaleForTier_TapersMonotonically_AndPreservesCompoundFormula()
    {
        for (int t = 1; t < ScaleTiers.MaxTier; t++)
        {
            Assert.True(
                Singularity.BaseGainScaleForTier(t) >= Singularity.BaseGainScaleForTier(t + 1),
                $"Expected BaseGainScaleForTier({t}) >= BaseGainScaleForTier({t + 1})");
        }

        // Verify FinalStat = (Base + Sum(Flat)) * (1 + Sum(Increased)) * Product(1 + More)
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, 42UL);
        s.RecomputeStats();
        float baseGain = s.Stats.GainMult;
        Assert.Equal(Singularity.BaseGainScaleForTier(1), baseGain, 1e-5f);

        // Add Increased (+10% Hawking Siphon)
        s.MutationMask = 1u << 5;
        s.RecomputeMods();
        s.RecomputeStats();
        Assert.Equal(baseGain * 1.10f, s.Stats.GainMult, 1e-5f);

        // Add More (1.15x Plasma Accretion Core)
        s.SocketCore(1);
        s.RecomputeStats();
        Assert.Equal(baseGain * 1.10f * 1.15f, s.Stats.GainMult, 1e-5f);
    }

    [Fact]
    public void GreatAttractorClimax_TriggersAt54000Ticks()
    {
        var host = new SimHost(77UL, bodiesPerTier: 32) { Mode = IntegratorMode.Sequential };
        var p0 = host.AddSingularity(Archetype.SchwarzschildMaw, rival: false, startTier: 1, Vector2.Zero);

        host.Tick = 53_999;
        host.Step();
        Assert.False(host.ClimaxActive);

        host.Step(); // Tick 54_000 -> triggers ClimaxActive
        Assert.True(host.ClimaxActive);
        Assert.True(p0.Alive);
    }

    [Fact]
    public void CompetitiveRun_ReachesTier5OrClimax_Within12To15MinuteWindow()
    {
        // Fast-forward analytical progression using Singularity + GravityWorld tapering math
        // at 60 Hz (1-second intervals, max 54_000 ticks) so the test completes in < 50 ms.
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, 1337UL);
        s.TierIndex = 1;
        s.Log10Mass = ScaleTiers.FloorLog10Mass(1);
        s.RecomputeStats();

        const double relMassPerSecond = 3.2; // Representative competitive consumption rate (~1 mid-mass body every 2-3s)
        const int ticksPerSecond = 60;
        const int maxTicks = 54_000;
        int tier5Tick = -1;

        for (int tick = ticksPerSecond; tick <= maxTicks; tick += ticksPerSecond)
        {
            s.RecomputeStats();
            float r = s.Stats.Radius;
            float taper = MathF.Max(0.5f, 1f - 0.05f * (r - 1f));
            float tierTaper = 1f / (1f + 0.22f * (s.TierIndex - 1));

            s.Log10Mass += relMassPerSecond * GravityWorld.MassGainPerRel * s.Stats.GainMult * taper * tierTaper;
            s.AddEssence(relMassPerSecond * GravityWorld.EssencePerRel * Arena.EssenceGainScale);
            if (s.DraftOpen)
            {
                s.PickDraft(0);
            }

            int massTier = ScaleRebaser.TierForMass(s.Log10Mass);
            if (massTier > s.TierIndex && s.TierIndex < ScaleTiers.MaxTier)
            {
                s.TierIndex = massTier;
                if (s.TierIndex == ScaleTiers.MaxTier && tier5Tick == -1)
                {
                    tier5Tick = tick;
                    break;
                }
            }
        }

        _out.WriteLine($"Tier 5 first reached at tick: {tier5Tick} ({tier5Tick / 3600.0:F2} min)");
        Assert.InRange(tier5Tick, 43_200, 54_000);
    }

    [Fact]
    public void Tier1Collapse_ClampsLog10MassToCollapseFloor_AndTriggersDefeatCollapsed()
    {
        var host = new SimHost(101UL, bodiesPerTier: 16) { Mode = IntegratorMode.Sequential };
        var p0 = host.AddSingularity(Archetype.SchwarzschildMaw, rival: false, startTier: 1, Vector2.Zero);

        // Exhaust Tier 1 grace respawn so the next collapse is lethal.
        p0.RespawnsLeft = 0;

        // Simulate severe mass-shedding well below the Tier 1 collapse floor (-16.6).
        var (arena, idx) = host.SlotOf(p0.Id);
        p0.Log10Mass = -19.59;

        host.Step();

        double expectedFloor = Arena.CriticalMassFloor(1);
        Assert.False(p0.Alive);
        Assert.Equal(MatchOutcome.DefeatCollapsed, host.Outcome);
        Assert.Equal(expectedFloor, p0.Log10Mass, 1e-6);
        Assert.Equal(expectedFloor, arena.World.Attractors[idx].Log10Mass, 1e-6);
    }
}
