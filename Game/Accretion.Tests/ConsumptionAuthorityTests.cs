using System;
using System.Numerics;
using Accretion.Core.Net;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

[Collection(AllocationTestCollection.Name)]
public class ConsumptionAuthorityTests
{
    private const ulong Seed = 42;
    private static readonly double Mass = ScaleTiers.FloorLog10Mass(1) + 0.5 * ScaleTiers.DecadesPerTier;
    private static readonly uint EntityId = TierSpawner.MakeId(1, 0);

    private static SpawnEntity Matter(MatterClass kind, byte visual, Vector2 pos) => new()
    {
        EntityId = EntityId, Class = kind, VisualType = visual, Position = pos,
        Velocity = Vector2.Zero, MassResistance = 10f, RelativeMass = 1f, AnchorIndex = -1,
    };

    private static void Prepare(GravityWorld world, SpawnEntity body)
    {
        world.Mode = IntegratorMode.Sequential;
        world.WallCount = 0;
        world.ZoneCount = 0;
        world.LoadSpawn(new[] { body });
    }

    private static SimClient Client(SpawnEntity body, out GravityWorld world)
    {
        var client = new SimClient(Seed, 0, 32);
        world = client.WorldFor(1);
        Prepare(world, body);
        var snapshot = new[]
        {
            new SingularitySnapshot
            {
                Id = 0, TierIndex = 1, Pos = Vector2.Zero, Vel = Vector2.Zero,
                Log10Mass = Mass, ActiveSkillFlags = SingularitySnapshot.FlagAlive,
            },
        };
        Span<byte> packet = stackalloc byte[PacketCodec.MaxPacket];
        int length = PacketCodec.WriteSnapshot(packet, 1u, snapshot);
        client.Receive(packet[..length]);
        return client;
    }

    [Theory]
    [InlineData(MatterClass.SubThreshold, BioVisual.NutrientVesicle)]
    [InlineData(MatterClass.Hazard, BioVisual.Lysosome)]
    public void Client_OverlappingEligibleBody_SurvivesUntilAuthoritativeConsumeDelta(
        MatterClass kind, byte visual)
    {
        var client = Client(Matter(kind, visual, Vector2.Zero), out var world);
        Assert.Equal(Vector2.Zero, world.Bodies[0].Position);
        Assert.Equal(Vector2.Zero, world.Attractors[0].Position);
        Assert.Equal(0f, world.Attractors[0].HorizonRadius);
        Assert.Equal(13f, world.Attractors[0].PullThreshold);
        Assert.True(world.Bodies[0].MassResistance <= world.Attractors[0].PullThreshold);

        client.Step();

        Assert.Equal((byte)1, world.Bodies[0].Alive);
        Assert.False(client.Consumed[1].Get(0));
        Assert.Equal(Mass, world.Attractors[0].Log10Mass);
        Assert.Equal(0.0, world.Attractors[0].DarkEssence);
        for (int i = 0; i < world.EventCount; i++)
            Assert.NotEqual(PhysEventKind.Consumed, world.Events[i].Kind);

        Span<byte> packet = stackalloc byte[PacketCodec.MaxPacket];
        var delta = new[] { new ConsumeDelta { ConsumedEntityId = EntityId, ConsumerPlayerId = 0 } };
        int length = PacketCodec.WriteConsume(packet, 2u, delta);
        client.Receive(packet[..length]);

        Assert.Equal((byte)0, world.Bodies[0].Alive);
        Assert.True(client.Consumed[1].Get(0));
        Assert.Equal(0, client.RejectedPackets);
    }

    [Theory]
    [InlineData(MatterClass.SubThreshold, BioVisual.NutrientVesicle)]
    [InlineData(MatterClass.Hazard, BioVisual.Lysosome)]
    public void Host_OverlappingEligibleBody_StillConsumesAndRecordsDelta(MatterClass kind, byte visual)
    {
        var host = new SimHost(Seed, 32) { Mode = IntegratorMode.Sequential };
        var s = host.AddSingularity(Archetype.SchwarzschildMaw, false, 1, Vector2.Zero);
        s.Log10Mass = Mass;
        var world = host.GetArena(1).World;
        Prepare(world, Matter(kind, visual, Vector2.Zero));

        host.Step();

        Assert.True(world.Attractors[0].HorizonRadius > 0f);
        Assert.Equal((byte)0, world.Bodies[0].Alive);
        Assert.True(host.Consumed[1].Get(0));
        Assert.True(world.Attractors[0].Log10Mass > Mass);
    }

    [Fact]
    public void ZeroHorizon_CollapseOrbitRing_DoesNotConsumeOrReportACombo()
    {
        var client = Client(Matter(MatterClass.SubThreshold, BioVisual.NutrientVesicle, new Vector2(20, 0)), out var world);
        client.Step();
        Assert.Equal((byte)1, world.Bodies[0].Alive);
        Assert.Equal((byte)1, world.Bodies[0].OrbitState);
        int orbitCount = world.Attractors[0].OrbitCount;

        int count = world.CollapseOrbitRing(0, out float shockImpulse);

        Assert.Equal(0, count);
        Assert.Equal(0f, shockImpulse);
        Assert.Equal((byte)1, world.Bodies[0].Alive);
        Assert.Equal((byte)1, world.Bodies[0].OrbitState);
        Assert.Equal(orbitCount, world.Attractors[0].OrbitCount);
    }

    [Fact]
    public void Client_AmbientAttractionAndOrbit_PreserveDeterminismAndZeroAllocations()
    {
        var body = Matter(MatterClass.SubThreshold, BioVisual.NutrientVesicle, new Vector2(20, 0));
        var first = Client(body, out var w1);
        var second = Client(body, out var w2);

        first.Step();
        second.Step();
        Assert.NotEqual(body.Position, w1.Bodies[0].Position);
        Assert.True(w1.Bodies[0].Velocity.X < 0f);
        Assert.Equal((byte)1, w1.Bodies[0].OrbitState);
        Assert.Equal(w1.StateHash(), w2.StateHash());

        for (int i = 0; i < 120; i++) { first.Step(); second.Step(); }
        long before, after;
        using (AllocationMeasurementRegion.Enter())
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) first.Step();
            after = GC.GetAllocatedBytesForCurrentThread();
        }
        for (int i = 0; i < 300; i++) second.Step();

        Assert.Equal(0L, after - before);
        Assert.Equal(w1.StateHash(), w2.StateHash());
        Assert.Equal((byte)1, w1.Bodies[0].Alive);
        Assert.False(first.Consumed[1].Get(0));
    }
}
