using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

[Collection(AllocationTestCollection.Name)]
public class TerrainBarrierMeshTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void GeneratedTopology_HasExpectedBarrierVertexCounts(int tier)
    {
        var topo = TierSpawner.GenerateTopology(0xBEEF_1234UL, tier);
        int renderable = TerrainBarrierGeometry.CountRenderableBarriers(topo);

        Assert.True(renderable > 0, $"Expected renderable barriers for tier {tier}.");
        Assert.Equal(
            renderable * TerrainBarrierGeometry.UnindexedVerticesPerBarrier,
            TerrainBarrierGeometry.ExpectedBarrierVertexCount(topo));
        Assert.Equal(
            renderable * TerrainBarrierGeometry.IndexedVerticesPerBarrier,
            TerrainBarrierGeometry.ExpectedIndexedBarrierVertexCount(topo));
    }

    [Fact]
    public void ComputeBarrierBox_SkipsBrokenAndDegenerateSegments()
    {
        var topo = new BiomeTopology(2, Array.Empty<SpawnEntity>());
        topo.WallCount = 3;
        topo.Walls[0] = new TerrainWallSegment
        {
            Start = new Vector2(-100f, 0f),
            End = new Vector2(100f, 0f),
            Thickness = 16f,
            Height3D = 22f,
            Kind = WallKind.DestructibleCrust,
            Broken = 0
        };
        topo.Walls[1] = new TerrainWallSegment
        {
            Start = new Vector2(0f, -100f),
            End = new Vector2(0f, 100f),
            Thickness = 16f,
            Height3D = 22f,
            Kind = WallKind.DestructibleCrust,
            Broken = 1
        };
        topo.Walls[2] = new TerrainWallSegment
        {
            Start = new Vector2(50f, 50f),
            End = new Vector2(50f, 50f),
            Thickness = 16f,
            Height3D = 22f,
            Kind = WallKind.SolidBasalt,
            Broken = 0
        };

        Assert.Equal(1, TerrainBarrierGeometry.CountRenderableBarriers(topo));
        Assert.Equal(30, TerrainBarrierGeometry.ExpectedBarrierVertexCount(topo));

        TerrainBarrierGeometry.ComputeBarrierBox(in topo.Walls[0], topo.Elevation, out var validBox);
        Assert.True(validBox.Valid);
        Assert.True(validBox.Top0L.Y > validBox.Bot0L.Y);
        Assert.InRange(validBox.NormalTop.Length(), 0.99f, 1.01f);

        TerrainBarrierGeometry.ComputeBarrierBox(in topo.Walls[1], topo.Elevation, out var brokenBox);
        Assert.False(brokenBox.Valid);

        TerrainBarrierGeometry.ComputeBarrierBox(in topo.Walls[2], topo.Elevation, out var degenerateBox);
        Assert.False(degenerateBox.Valid);
    }

    [Fact]
    public void BreakWall_IncrementsRevisionOnlyOnTransition_AndUpdatesCounts()
    {
        var topo = new BiomeTopology(1, Array.Empty<SpawnEntity>());
        topo.WallCount = 2;
        topo.Walls[0] = new TerrainWallSegment
        {
            Start = new Vector2(-120f, 0f),
            End = new Vector2(120f, 0f),
            Thickness = 16f,
            Height3D = 22f,
            Kind = WallKind.DestructibleCrust,
            Broken = 0
        };
        topo.Walls[1] = new TerrainWallSegment
        {
            Start = new Vector2(0f, -120f),
            End = new Vector2(0f, 120f),
            Thickness = 16f,
            Height3D = 22f,
            Kind = WallKind.SolidBasalt,
            Broken = 0
        };

        Assert.Equal(0, topo.BarrierRevision);
        Assert.Equal(2, TerrainBarrierGeometry.CountRenderableBarriers(topo));
        Assert.Equal(60, TerrainBarrierGeometry.ExpectedBarrierVertexCount(topo));

        Assert.True(topo.BreakWall(0));
        Assert.Equal(1, topo.BarrierRevision);
        Assert.Equal(1, TerrainBarrierGeometry.CountRenderableBarriers(topo));
        Assert.Equal(30, TerrainBarrierGeometry.ExpectedBarrierVertexCount(topo));

        // Redundant break or out-of-range index must not increment BarrierRevision.
        Assert.False(topo.BreakWall(0));
        Assert.False(topo.BreakWall(-1));
        Assert.False(topo.BreakWall(2));
        Assert.Equal(1, topo.BarrierRevision);

        Assert.True(topo.BreakWall(1));
        Assert.Equal(2, topo.BarrierRevision);
        Assert.Equal(0, TerrainBarrierGeometry.CountRenderableBarriers(topo));
        Assert.Equal(0, TerrainBarrierGeometry.ExpectedBarrierVertexCount(topo));
    }

    [Fact]
    public void GravityWorld_WallShatter_SyncsBarrierRevision_WithZeroStepAllocations()
    {
        var topo = new BiomeTopology(1, Array.Empty<SpawnEntity>());
        topo.WallCount = 2;
        topo.Walls[0] = new TerrainWallSegment
        {
            Start = new Vector2(80f, -60f),
            End = new Vector2(80f, 60f),
            Thickness = 16f,
            Height3D = 22f,
            Kind = WallKind.DestructibleCrust,
            BreakThreshold = 10f,
            Broken = 0
        };
        topo.Walls[1] = new TerrainWallSegment
        {
            Start = new Vector2(-150f, -60f),
            End = new Vector2(-150f, 60f),
            Thickness = 16f,
            Height3D = 22f,
            Kind = WallKind.SolidBasalt,
            Broken = 0
        };

        using var world = new GravityWorld(1, 101UL, capacity: 64) { Mode = IntegratorMode.Sequential };
        world.LoadTopology(topo);
        world.AddAttractor(new Attractor
        {
            Position = Vector2.Zero,
            HorizonRadius = 12f,
            InfluenceRadius = 80f,
            PullThreshold = 1.0f,
        });

        // Warmup step before measuring per-tick heap allocations.
        world.Step();
        long beforeBytes, afterBytes;
        using (AllocationMeasurementRegion.Enter())
        {
            beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            world.Step();
            afterBytes = GC.GetAllocatedBytesForCurrentThread();
        }
        Assert.Equal(0L, afterBytes - beforeBytes);

        // Cavitation dash across Walls[0] shatters it in GravityWorld.
        world.TriggerCavitationDash(Vector2.Zero, Vector2.UnitX, 120f, radius: 40f, attractorIdx: 0);
        Assert.Equal(1, world.Walls[0].Broken);
        Assert.Equal(0, world.Walls[1].Broken);

        // Zero-allocation sync updates BiomeTopology and BarrierRevision once.
        long syncBefore, syncAfter;
        int transitioned;
        using (AllocationMeasurementRegion.Enter())
        {
            syncBefore = GC.GetAllocatedBytesForCurrentThread();
            transitioned = topo.SyncBrokenWalls(world.Walls.AsSpan(0, world.WallCount));
            syncAfter = GC.GetAllocatedBytesForCurrentThread();
        }
        Assert.Equal(0L, syncAfter - syncBefore);
        Assert.Equal(1, transitioned);
        Assert.Equal(1, topo.BarrierRevision);
        Assert.Equal(1, TerrainBarrierGeometry.CountRenderableBarriers(topo));
        Assert.Equal(30, TerrainBarrierGeometry.ExpectedBarrierVertexCount(topo));

        // Subsequent sync with no new fractures is a no-op.
        Assert.Equal(0, topo.SyncBrokenWalls(world.Walls.AsSpan(0, world.WallCount)));
        Assert.Equal(1, topo.BarrierRevision);
    }
}
