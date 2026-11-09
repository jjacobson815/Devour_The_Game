using System.Numerics;
using System.Runtime.CompilerServices;
using Accretion.Core.Scale;

namespace Accretion.Core.Physics;

public enum BodyClass : byte { Sub = 0, Tethered = 1, Hazard = 2, Apex = 3, Debris = 4 }

/// <summary>Flat, contiguous matter record (40 bytes). No references: blittable and cache-friendly.</summary>
public struct AttractableBody
{
    public Vector2 Position;
    public Vector2 Velocity;
    public float MassResistance;
    /// <summary>Relative mass (1.0 = player mass at its tier floor).</summary>
    public float Mass;
    /// <summary>Accumulated pull strain for tethered matter.</summary>
    public float Strain;
    public int Anchor;
    public uint EntityId;
    public byte VisualType;
    public BodyClass Class;
    public byte Alive;
}

/// <summary>Gravity source (player, rival, hazard singularity). Mutated in place by the world on consumption.</summary>
public struct Attractor
{
    public int Id;
    public Vector2 Position;
    public Vector2 Velocity;
    /// <summary>Precomputed G*M gravitational strength.</summary>
    public float PullStrength;
    public float Softening;
    public float InfluenceRadius;
    public float HorizonRadius;
    /// <summary>Tangential accretion-disk swirl (omega_spin).</summary>
    public float Spin;
    /// <summary>Matter with MassResistance above this is not pulled/consumed.</summary>
    public float PullThreshold;
    /// <summary>0..0.9 fraction of shed damage ignored (Horizon Density).</summary>
    public float ShedResist;
    public float GainMultiplier;
    public double Log10Mass;
    public double DarkEssence;
    public int InvulnTicks;
    public byte Active;
}

public enum PhysEventKind : byte { Consumed = 0, ShedHit = 1, TetherBroken = 2 }

public struct PhysEvent
{
    public PhysEventKind Kind;
    public int AttractorIndex;
    public int BodyIndex;
    public uint EntityId;
    public BodyClass BodyClass;
    public byte VisualType;
    public float Mass;
}

public enum IntegratorMode { Sequential, ParallelFor, Pooled }

/// <summary>2D spatial hash grid built by counting sort (allocation-free per tick).</summary>
public sealed class SpatialHashGrid
{
    public readonly float CellSize;
    public readonly int Dim;
    private readonly float _extent;
    private readonly int[] _cellStart;
    private readonly int[] _cellItems;
    private readonly int[] _cursor;

    public SpatialHashGrid(int capacity, float extent = ScaleTiers.WorldExtent, float cellSize = 50f)
    {
        CellSize = cellSize; _extent = extent;
        Dim = (int)MathF.Ceiling(2f * extent / cellSize);
        _cellStart = new int[Dim * Dim + 1];
        _cursor = new int[Dim * Dim];
        _cellItems = new int[capacity];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Cell(float v) => Math.Clamp((int)((v + _extent) / CellSize), 0, Dim - 1);

    public void Rebuild(AttractableBody[] bodies, int count)
    {
        Array.Clear(_cellStart);
        for (int i = 0; i < count; i++)
            if (bodies[i].Alive != 0) _cellStart[Cell(bodies[i].Position.Y) * Dim + Cell(bodies[i].Position.X) + 1]++;
        for (int c = 0; c < Dim * Dim; c++) _cellStart[c + 1] += _cellStart[c];
        Array.Copy(_cellStart, _cursor, Dim * Dim);
        for (int i = 0; i < count; i++)
            if (bodies[i].Alive != 0)
                _cellItems[_cursor[Cell(bodies[i].Position.Y) * Dim + Cell(bodies[i].Position.X)]++] = i;
    }

    /// <summary>Writes indices of live bodies in cells overlapping the circle into <paramref name="results"/>, ascending by index. Returns count.</summary>
    public int Query(Vector2 center, float radius, int[] results)
    {
        int n = 0;
        int x0 = Cell(center.X - radius), x1 = Cell(center.X + radius);
        int y0 = Cell(center.Y - radius), y1 = Cell(center.Y + radius);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int c = y * Dim + x;
                for (int k = _cellStart[c]; k < _cellStart[c + 1] && n < results.Length; k++) results[n++] = _cellItems[k];
            }
        Array.Sort(results, 0, n); // deterministic order independent of cell traversal
        return n;
    }
}
