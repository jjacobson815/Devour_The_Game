using System;
using System.Numerics;
using Accretion.Core.Physics;

namespace Accretion.Core.World;

/// <summary>
/// Pure 3D box geometry for a single <see cref="TerrainWallSegment"/>, computed without heap allocations.
/// </summary>
public readonly struct BarrierBox3D
{
    public readonly Vector3 Top0L;
    public readonly Vector3 Top0R;
    public readonly Vector3 Top1L;
    public readonly Vector3 Top1R;
    public readonly Vector3 Bot0L;
    public readonly Vector3 Bot0R;
    public readonly Vector3 Bot1L;
    public readonly Vector3 Bot1R;

    public readonly Vector3 NormalTop;
    public readonly Vector3 NormalLeft;
    public readonly Vector3 NormalRight;
    public readonly Vector3 NormalFront;
    public readonly Vector3 NormalBack;
    public readonly bool Valid;

    public BarrierBox3D(
        Vector3 top0L, Vector3 top0R, Vector3 top1L, Vector3 top1R,
        Vector3 bot0L, Vector3 bot0R, Vector3 bot1L, Vector3 bot1R,
        Vector3 normalTop, Vector3 normalLeft, Vector3 normalRight, Vector3 normalFront, Vector3 normalBack,
        bool valid)
    {
        Top0L = top0L;
        Top0R = top0R;
        Top1L = top1L;
        Top1R = top1R;
        Bot0L = bot0L;
        Bot0R = bot0R;
        Bot1L = bot1L;
        Bot1R = bot1R;
        NormalTop = normalTop;
        NormalLeft = normalLeft;
        NormalRight = normalRight;
        NormalFront = normalFront;
        NormalBack = normalBack;
        Valid = valid;
    }
}

/// <summary>
/// Deterministic, allocation-free barrier segment geometry calculations shared between
/// Godot terrain mesh generation and <c>Accretion.Tests</c>.
/// </summary>
public static class TerrainBarrierGeometry
{
    public const int QuadsPerBarrier = 5;
    public const int TrianglesPerBarrier = QuadsPerBarrier * 2;
    public const int UnindexedVerticesPerBarrier = TrianglesPerBarrier * 3;
    public const int IndexedVerticesPerBarrier = QuadsPerBarrier * 4;

    /// <summary>
    /// Counts unbroken <see cref="TerrainWallSegment"/> entries with non-degenerate length.
    /// </summary>
    public static int CountRenderableBarriers(BiomeTopology topo) =>
        CountRenderableBarriers(topo.Walls.AsSpan(0, topo.WallCount));

    /// <summary>
    /// Counts unbroken <see cref="TerrainWallSegment"/> entries with non-degenerate length in a span.
    /// </summary>
    public static int CountRenderableBarriers(ReadOnlySpan<TerrainWallSegment> walls)
    {
        int count = 0;
        for (int i = 0; i < walls.Length; i++)
        {
            ref readonly var wall = ref walls[i];
            if (wall.Broken != 0) continue;
            if ((wall.End - wall.Start).LengthSquared() < 1e-6f) continue;
            count++;
        }
        return count;
    }

    /// <summary>
    /// Returns the total unindexed triangle vertex count for all renderable barriers in <paramref name="topo"/>.
    /// </summary>
    public static int ExpectedBarrierVertexCount(BiomeTopology topo) =>
        CountRenderableBarriers(topo) * UnindexedVerticesPerBarrier;

    /// <summary>
    /// Returns the expected deduplicated vertex count after indexing for all renderable barriers in <paramref name="topo"/>.
    /// </summary>
    public static int ExpectedIndexedBarrierVertexCount(BiomeTopology topo) =>
        CountRenderableBarriers(topo) * IndexedVerticesPerBarrier;

    /// <summary>
    /// Computes the 8 world-space corners and 5 outward face normals for a barrier wall segment.
    /// </summary>
    public static void ComputeBarrierBox(in TerrainWallSegment wall, ElevationGrid? elevation, out BarrierBox3D box)
    {
        Vector2 delta = wall.End - wall.Start;
        float lenSq = delta.LengthSquared();
        if (wall.Broken != 0 || lenSq < 1e-6f)
        {
            box = default;
            return;
        }

        float len = MathF.Sqrt(lenSq);
        Vector2 dir = delta / len;
        Vector2 perp = new(-dir.Y, dir.X);
        float halfW = MathF.Max(wall.Thickness * 0.5f, 4.0f);

        float baseY0 = (elevation != null ? elevation.SampleHeight(wall.Start) : 0f) - 2.0f;
        float baseY1 = (elevation != null ? elevation.SampleHeight(wall.End) : 0f) - 2.0f;
        float wallH = MathF.Max(wall.Height3D, 14.0f) + 2.0f;

        Vector3 top0L = new(wall.Start.X - perp.X * halfW, baseY0 + wallH, wall.Start.Y - perp.Y * halfW);
        Vector3 top0R = new(wall.Start.X + perp.X * halfW, baseY0 + wallH, wall.Start.Y + perp.Y * halfW);
        Vector3 top1L = new(wall.End.X - perp.X * halfW, baseY1 + wallH, wall.End.Y - perp.Y * halfW);
        Vector3 top1R = new(wall.End.X + perp.X * halfW, baseY1 + wallH, wall.End.Y + perp.Y * halfW);

        Vector3 bot0L = new(wall.Start.X - perp.X * halfW, baseY0, wall.Start.Y - perp.Y * halfW);
        Vector3 bot0R = new(wall.Start.X + perp.X * halfW, baseY0, wall.Start.Y + perp.Y * halfW);
        Vector3 bot1L = new(wall.End.X - perp.X * halfW, baseY1, wall.End.Y - perp.Y * halfW);
        Vector3 bot1R = new(wall.End.X + perp.X * halfW, baseY1, wall.End.Y + perp.Y * halfW);

        Vector3 nTop = Vector3.Normalize(Vector3.Cross(top1L - top0L, top0R - top0L));
        if (nTop.Y < 0f) nTop = -nTop;
        Vector3 nLeft = new(-perp.X, 0f, -perp.Y);
        Vector3 nRight = new(perp.X, 0f, perp.Y);
        Vector3 nFront = new(-dir.X, 0f, -dir.Y);
        Vector3 nBack = new(dir.X, 0f, dir.Y);

        box = new BarrierBox3D(
            top0L, top0R, top1L, top1R,
            bot0L, bot0R, bot1L, bot1R,
            nTop, nLeft, nRight, nFront, nBack,
            true);
    }
}
