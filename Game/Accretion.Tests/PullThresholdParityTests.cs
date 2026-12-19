using System;
using Accretion.Core.Net;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Xunit;

namespace Accretion.Tests;

public class PullThresholdParityTests
{
    [Theory]
    [InlineData(0f,   0f,   false,  2f,    2f)]
    [InlineData(0.5f, 0f,   false, 13f,   13f)]
    [InlineData(1f,   0f,   false, 32f,   32f)]
    [InlineData(0f,   0f,   true,  12f,   12f)]
    [InlineData(0.5f, 0f,   true,  78f,   78f)]
    [InlineData(1f,   0f,   true, 192f,  192f)]
    // The wire snapshot does not carry ThresholdAdd; keep the host modifier
    // authoritative and explicitly test the unmodified client approximation.
    [InlineData(0.5f, 1.5f, false, 14.5f, 13f)]
    [InlineData(0.5f, 1.5f, true,  87f,   78f)]
    public void SnapshotReconstruction_MatchesBaseAndJetThreshold(
        float progress, float thresholdAdd, bool jetActive,
        float expectedHostThreshold, float expectedClientThreshold)
    {
        const ulong seed = 42;
        var host = new Singularity(0, Archetype.SchwarzschildMaw, false, seed)
        {
            Log10Mass = ScaleTiers.FloorLog10Mass(1) + progress * ScaleTiers.DecadesPerTier,
            JetTicks = jetActive ? 1 : 0,
        };
        host.Mods.ThresholdAdd = thresholdAdd;
        var hostAttractor = new Attractor();
        host.ToAttractor(ref hostAttractor);
        Assert.Equal(expectedHostThreshold, hostAttractor.PullThreshold);

        var client = new SimClient(seed, 0, 32);
        var world = client.WorldFor(1);
        var snapshot = new[]
        {
            new SingularitySnapshot
            {
                Id = 0,
                TierIndex = 1,
                Log10Mass = host.Log10Mass,
                ActiveSkillFlags = (ushort)(SingularitySnapshot.FlagAlive |
                    (jetActive ? SingularitySnapshot.FlagJet : 0)),
            },
        };
        Span<byte> packet = stackalloc byte[PacketCodec.MaxPacket];
        int length = PacketCodec.WriteSnapshot(packet, 1u, snapshot);
        client.Receive(packet[..length]);

        Assert.Equal(0, client.RejectedPackets);
        Assert.Equal(1, world.AttractorCount);
        Assert.Equal(expectedClientThreshold, world.Attractors[0].PullThreshold);
        Assert.Equal(0f, world.Attractors[0].HorizonRadius);
    }
}