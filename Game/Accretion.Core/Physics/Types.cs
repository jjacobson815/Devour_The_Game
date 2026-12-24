using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Accretion.Core.Scale;

namespace Accretion.Core.Physics;

public enum ElevationBand : sbyte { Chasm = -1, LowerBasin = 0, MidPlateau = 1, HighSanctum = 2 }

[Flags]
public enum CellWalkFlags : byte
{
    None = 0,
    Walkable = 1 << 0,
    Ramp = 1 << 1,
    Bridge = 1 << 2,
    ChasmVoid = 1 << 3,
    CliffEdge = 1 << 4,
}

public struct TerrainPlateau
{
    public Vector2 Center;
    public Vector2 HalfExtents;
    public float CornerRadius;
    public float RotationRad;
    public ElevationBand Band;
    public float Height3D;
}

public struct TerrainRamp
{
    public Vector2 Start;
    public Vector2 End;
    public float HalfWidth;
    public ElevationBand LowBand;
    public ElevationBand HighBand;
    public float LowHeight3D;
    public float HighHeight3D;
}

public struct TerrainBridge
{
    public Vector2 Start;
    public Vector2 End;
    public float HalfWidth;
    public ElevationBand DeckBand;
    public float DeckHeight3D;
    public float ArchHeight3D;
    public byte Destructible;
    public byte Broken;
}

public sealed class ElevationGrid
{
    public const int Dim = 128;
    public const float Extent = ScaleTiers.WorldExtent;
    public const float CellSize = (2f * Extent) / Dim;

    public readonly float[] HeightField = new float[Dim * Dim];
    public readonly ElevationBand[] BandField = new ElevationBand[Dim * Dim];
    public readonly CellWalkFlags[] FlagsField = new CellWalkFlags[Dim * Dim];
    public readonly Vector2[] CliffNormalField = new Vector2[Dim * Dim];

    public ElevationGrid()
    {
        Array.Fill(FlagsField, CellWalkFlags.Walkable);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CellCoord(float v) => Math.Clamp((int)((v + Extent) / CellSize), 0, Dim - 1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CellIndex(Vector2 pos) => CellCoord(pos.Y) * Dim + CellCoord(pos.X);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector2 CellCenter(int x, int y) =>
        new(-Extent + (x + 0.5f) * CellSize, -Extent + (y + 0.5f) * CellSize);

    public void Build(ReadOnlySpan<TerrainPlateau> plateaus, ReadOnlySpan<TerrainRamp> ramps, ReadOnlySpan<TerrainBridge> bridges)
    {
        for (int i = 0; i < Dim * Dim; i++)
        {
            HeightField[i] = 0f;
            BandField[i] = ElevationBand.LowerBasin;
            FlagsField[i] = CellWalkFlags.Walkable;
            CliffNormalField[i] = Vector2.Zero;
        }

        // 1. Evaluate plateaus (Chasm carves -28f voids; higher Band wins)
        for (int pIdx = 0; pIdx < plateaus.Length; pIdx++)
        {
            ref readonly var pl = ref plateaus[pIdx];
            if (pl.Band != ElevationBand.Chasm) continue;
            StampPlateau(in pl);
        }
        for (int pIdx = 0; pIdx < plateaus.Length; pIdx++)
        {
            ref readonly var pl = ref plateaus[pIdx];
            if (pl.Band == ElevationBand.Chasm) continue;
            StampPlateau(in pl);
        }

        // 2. Stamp ramps (linearly interpolating height between Start and End with CellWalkFlags.Ramp | Walkable)
        for (int rIdx = 0; rIdx < ramps.Length; rIdx++)
        {
            ref readonly var ramp = ref ramps[rIdx];
            Vector2 ab = ramp.End - ramp.Start;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-4f) continue;
            float len = MathF.Sqrt(lenSq);
            Vector2 dir = ab / len;
            Vector2 perp = new(-dir.Y, dir.X);
            float halfW = MathF.Max(ramp.HalfWidth, CellSize * 0.75f);

            for (int y = 0; y < Dim; y++)
            {
                for (int x = 0; x < Dim; x++)
                {
                    Vector2 c = CellCenter(x, y);
                    Vector2 rel = c - ramp.Start;
                    float along = Vector2.Dot(rel, dir);
                    if (along < -CellSize * 0.35f || along > len + CellSize * 0.35f) continue;
                    float lateral = MathF.Abs(Vector2.Dot(rel, perp));
                    if (lateral > halfW) continue;

                    float t = Math.Clamp(along / len, 0f, 1f);
                    int idx = y * Dim + x;
                    HeightField[idx] = ramp.LowHeight3D + (ramp.HighHeight3D - ramp.LowHeight3D) * t;
                    BandField[idx] = t < 0.5f ? ramp.LowBand : ramp.HighBand;
                    FlagsField[idx] = (FlagsField[idx] & ~CellWalkFlags.ChasmVoid) | CellWalkFlags.Ramp | CellWalkFlags.Walkable;
                }
            }
        }

        // 3. Stamp unbroken bridges (CellWalkFlags.Bridge | Walkable with parabolic camber ArchHeight3D * 4f * t * (1f - t))
        for (int bIdx = 0; bIdx < bridges.Length; bIdx++)
        {
            ref readonly var br = ref bridges[bIdx];
            if (br.Broken != 0) continue;
            Vector2 ab = br.End - br.Start;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-4f) continue;
            float len = MathF.Sqrt(lenSq);
            Vector2 dir = ab / len;
            Vector2 perp = new(-dir.Y, dir.X);
            float halfW = MathF.Max(br.HalfWidth, CellSize * 0.75f);

            for (int y = 0; y < Dim; y++)
            {
                for (int x = 0; x < Dim; x++)
                {
                    Vector2 c = CellCenter(x, y);
                    Vector2 rel = c - br.Start;
                    float along = Vector2.Dot(rel, dir);
                    if (along < -CellSize * 0.35f || along > len + CellSize * 0.35f) continue;
                    float lateral = MathF.Abs(Vector2.Dot(rel, perp));
                    if (lateral > halfW) continue;

                    float t = Math.Clamp(along / len, 0f, 1f);
                    int idx = y * Dim + x;
                    HeightField[idx] = br.DeckHeight3D + br.ArchHeight3D * 4f * t * (1f - t);
                    BandField[idx] = br.DeckBand;
                    FlagsField[idx] = (FlagsField[idx] & ~CellWalkFlags.ChasmVoid) | CellWalkFlags.Bridge | CellWalkFlags.Walkable;
                }
            }
        }

        // 4. Compute CliffNormalField + CliffEdge flags where adjacent cells differ in Band without a Ramp or Bridge
        for (int y = 0; y < Dim; y++)
        {
            for (int x = 0; x < Dim; x++)
            {
                int idx = y * Dim + x;
                var myBand = BandField[idx];
                var myFlags = FlagsField[idx];
                if ((myFlags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) != 0) continue;

                Vector2 accum = Vector2.Zero;
                bool isCliff = false;

                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = x + dx;
                        int ny = y + dy;
                        if ((uint)nx >= Dim || (uint)ny >= Dim) continue;
                        int nIdx = ny * Dim + nx;
                        var nBand = BandField[nIdx];
                        var nFlags = FlagsField[nIdx];
                        if (nBand == myBand) continue;
                        if ((nFlags & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) != 0) continue;

                        isCliff = true;
                        float w = (dx == 0 || dy == 0) ? 1.0f : 0.70710678f;
                        if (myBand == ElevationBand.Chasm)
                        {
                            accum += new Vector2(dx, dy) * w;
                        }
                        else if (nBand == ElevationBand.Chasm)
                        {
                            accum += new Vector2(-dx, -dy) * w;
                        }
                        else if (myBand > nBand)
                        {
                            accum += new Vector2(dx, dy) * w;
                        }
                        else
                        {
                            accum += new Vector2(-dx, -dy) * w;
                        }
                    }
                }

                if (isCliff)
                {
                    FlagsField[idx] |= CellWalkFlags.CliffEdge;
                    float lenSq = accum.LengthSquared();
                    CliffNormalField[idx] = lenSq > 1e-6f ? accum / MathF.Sqrt(lenSq) : Vector2.UnitY;
                }
            }
        }
    }

    private void StampPlateau(in TerrainPlateau pl)
    {
        float cos = MathF.Cos(-pl.RotationRad);
        float sin = MathF.Sin(-pl.RotationRad);
        float r = Math.Clamp(pl.CornerRadius, 0f, MathF.Min(pl.HalfExtents.X, pl.HalfExtents.Y));
        Vector2 inner = pl.HalfExtents - new Vector2(r);

        for (int y = 0; y < Dim; y++)
        {
            for (int x = 0; x < Dim; x++)
            {
                Vector2 rel = CellCenter(x, y) - pl.Center;
                Vector2 local = new(rel.X * cos - rel.Y * sin, rel.X * sin + rel.Y * cos);
                Vector2 q = new Vector2(MathF.Abs(local.X), MathF.Abs(local.Y)) - inner;
                float sdf = Vector2.Max(q, Vector2.Zero).Length() + MathF.Min(MathF.Max(q.X, q.Y), 0f) - r;
                if (sdf > 0f) continue;

                int idx = y * Dim + x;
                if (pl.Band == ElevationBand.Chasm)
                {
                    BandField[idx] = ElevationBand.Chasm;
                    HeightField[idx] = pl.Height3D < 0f ? pl.Height3D : -28f;
                    FlagsField[idx] = CellWalkFlags.ChasmVoid;
                }
                else if (pl.Band >= BandField[idx])
                {
                    BandField[idx] = pl.Band;
                    HeightField[idx] = pl.Height3D;
                    FlagsField[idx] = CellWalkFlags.Walkable;
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float SampleHeight(Vector2 pos)
    {
        float gx = (pos.X + Extent) / CellSize - 0.5f;
        float gy = (pos.Y + Extent) / CellSize - 0.5f;
        gx = Math.Clamp(gx, 0f, Dim - 1.0001f);
        gy = Math.Clamp(gy, 0f, Dim - 1.0001f);
        int x0 = (int)gx;
        int y0 = (int)gy;
        int x1 = x0 + 1 < Dim ? x0 + 1 : Dim - 1;
        int y1 = y0 + 1 < Dim ? y0 + 1 : Dim - 1;
        float tx = gx - x0;
        float ty = gy - y0;
        int row0 = y0 * Dim;
        int row1 = y1 * Dim;
        float hx0 = HeightField[row0 + x0] + (HeightField[row0 + x1] - HeightField[row0 + x0]) * tx;
        float hx1 = HeightField[row1 + x0] + (HeightField[row1 + x1] - HeightField[row1 + x0]) * tx;
        return hx0 + (hx1 - hx0) * ty;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ElevationBand GetBand(Vector2 pos, out CellWalkFlags flags)
    {
        int idx = CellIndex(pos);
        flags = FlagsField[idx];
        return BandField[idx];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool CanTraverseStep(Vector2 from, Vector2 to, float radius, out Vector2 normal, out Vector2 clampedPos)
    {
        int fromIdx = CellIndex(from);
        int toIdx = CellIndex(to);
        var fromBand = BandField[fromIdx];
        var toBand = BandField[toIdx];
        var fromFlags = FlagsField[fromIdx];
        var toFlags = FlagsField[toIdx];

        // Crossing into ChasmVoid without Bridge is always blocked
        if ((toFlags & CellWalkFlags.ChasmVoid) != 0 && (toFlags & CellWalkFlags.Bridge) == 0)
        {
            ComputeBlockOutput(from, to, fromIdx, toIdx, out normal, out clampedPos);
            return false;
        }

        // Either cell has Ramp or Bridge (and target is walkable)
        if (((fromFlags | toFlags) & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) != 0 && (toFlags & CellWalkFlags.Walkable) != 0)
        {
            normal = Vector2.Zero;
            clampedPos = to;
            return true;
        }

        // Same walkable band
        if (fromBand == toBand && (fromFlags & CellWalkFlags.Walkable) != 0 && (toFlags & CellWalkFlags.Walkable) != 0)
        {
            // Also guard against multi-cell steps jumping across an intermediate chasm/cliff
            if (fromIdx != toIdx && Vector2.DistanceSquared(from, to) > CellSize * CellSize)
            {
                Vector2 mid = (from + to) * 0.5f;
                int midIdx = CellIndex(mid);
                var midFlags = FlagsField[midIdx];
                var midBand = BandField[midIdx];
                if (((midFlags & CellWalkFlags.ChasmVoid) != 0 && (midFlags & CellWalkFlags.Bridge) == 0) ||
                    (midBand != fromBand && ((midFlags | fromFlags) & (CellWalkFlags.Ramp | CellWalkFlags.Bridge)) == 0))
                {
                    ComputeBlockOutput(from, to, fromIdx, midIdx, out normal, out clampedPos);
                    return false;
                }
            }
            normal = Vector2.Zero;
            clampedPos = to;
            return true;
        }

        ComputeBlockOutput(from, to, fromIdx, toIdx, out normal, out clampedPos);
        return false;
    }

    /// <summary>
    /// True when a step goes over a ledge onto lower walkable ground. Ordinary movement stops at ledges; the campaign's
    /// Area 2 lets the player drop, because a blink can put them on a terrace that has no reachable ramp.
    /// </summary>
    public bool IsDropToLowerGround(Vector2 from, Vector2 to)
    {
        int toIdx = CellIndex(to);
        var toFlags = FlagsField[toIdx];
        return BandField[toIdx] >= ElevationBand.LowerBasin && BandField[toIdx] < BandField[CellIndex(from)]
            && (toFlags & CellWalkFlags.Walkable) != 0 && (toFlags & CellWalkFlags.ChasmVoid) == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ComputeBlockOutput(Vector2 from, Vector2 to, int fromIdx, int badIdx, out Vector2 normal, out Vector2 clampedPos)
    {
        Vector2 n = CliffNormalField[badIdx];
        if (n.LengthSquared() < 1e-4f) n = CliffNormalField[fromIdx];
        if (n.LengthSquared() < 1e-4f)
        {
            int fx = fromIdx % Dim, fy = fromIdx / Dim;
            int bx = badIdx % Dim, by = badIdx / Dim;
            Vector2 cellDiff = new(fx - bx, fy - by);
            if (cellDiff.LengthSquared() > 1e-4f)
            {
                n = Vector2.Normalize(cellDiff);
            }
            else
            {
                Vector2 step = from - to;
                n = step.LengthSquared() > 1e-6f ? Vector2.Normalize(step) : Vector2.UnitY;
            }
        }
        if (Vector2.Dot(to - from, n) > 0f)
        {
            n = -n;
        }
        normal = n;

        Vector2 delta = to - from;
        float vn = Vector2.Dot(delta, n);
        Vector2 slid = vn < 0f ? to - n * vn : from;
        int slidIdx = CellIndex(slid);
        if (BandField[slidIdx] == BandField[fromIdx] && (FlagsField[slidIdx] & CellWalkFlags.Walkable) != 0)
        {
            clampedPos = slid;
        }
        else
        {
            clampedPos = from;
        }
    }
}

public enum BodyClass : byte { Sub = 0, Tethered = 1, Hazard = 2, Apex = 3, Debris = 4, Ballistic = 5 }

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
    public byte OrbitState;   // 0 = Free, 1 = Orbiting (Anchor = attractorIdx), 2 = BallisticProjectile (Anchor = ownerAttractorIdx)
    public byte ArmorPlates;  // 0 for Sub/Debris/Tethered, default 2 for Hazard, 6 for Apex on spawn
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
    public int DashTicks;         // Remaining Ram Dash frames (escapes magnetic tether damping)
    public int IsolationTicks;    // Remaining ascension/respawn sanctuary immunity frames
    public int ParalysisTicks;    // Remaining non-stacking EMP/siphonophore slow frames (-0.40f DriftInc)
    public int ParalysisImmunityTicks; // Post-paralysis immunity frames (60 ticks)
    public int OrbitCount;        // Count of live bodies currently in this attractor's Orbital Accretion Ring
    public int PhaseParryTicks;   // Remaining phase-parry frames from Phase-Shear Blink
    public int WallSplatTicks;    // Remaining drag/stun frames from high-speed Wall-Splat
    public byte SynergyFlags;     // Bitmask of active 3-tag Keystones (1 << (int)MutationTag)
    public byte AbilityFlags;     // Bitmask of active core mutations (FlagNucleusShear, FlagGravitonBurst)
    public byte Active;

    public const byte FlagNucleusShear = 1 << 0;
    public const byte FlagGravitonBurst = 1 << 1;
}

public struct TidalShearSegment
{
    public Vector2 Start;
    public Vector2 End;
    public byte AttractorA;
    public byte AttractorB;
    public float TensionG;
    public float StripRate;
}

public struct LensingWell
{
    public Vector2 Position;
    public float Radius;
    public float CurvatureStrength;
    public byte OwnerId;
    public ushort TicksRemaining;
}

public struct AnnihilationPoint
{
    public Vector2 Position;
    public float GravityShiftG;
    public float Radius;
    public byte AttractorA;
    public byte AttractorB;
    public ushort TicksRemaining;
}

public enum PhysEventKind : byte
{
    Consumed = 0,
    ShedHit = 1,
    TetherBroken = 2,
    ArmorStripped = 3,
    BallisticHit = 4,
    WallShattered = 5,
    TidalShearCrit = 6,
    GravityShift = 7,
    LensingDeflect = 8,
    PhaseShiftRebase = 9,
    BossPulse = 10,
    BossShellBroken = 11,
}

public enum WallKind : byte { SolidBasalt = 0, DestructibleCrust = 1, SemiPermeableGate = 2, ReflectiveCrystal = 3 }

public enum HazardZoneKind : byte { LinearCurrent = 0, VortexEddy = 1, CrushingPressure = 2, SolarFlareSweep = 3, StealthPocket = 4 }

public struct TerrainWallSegment
{
    public Vector2 Start;
    public Vector2 End;
    public float Thickness;
    public float Height3D;
    public float Strain;
    public float BreakThreshold;
    public int FirstBodyIndex;
    public ushort BodySpanCount;
    public WallKind Kind;
    public byte Broken;
}

public struct EnvironmentalZone
{
    public Vector2 Center;
    public Vector2 Direction;
    public float Radius;
    public float ForceMagnitude;
    public int PulsePeriodTicks;
    public int PhaseOffsetTicks;
    public HazardZoneKind Kind;
    public ElevationBand Band;
    public byte Active;
}

public struct PhysEvent
{
    public PhysEventKind Kind;
    public int AttractorIndex;
    public int BodyIndex;
    public uint EntityId;
    public BodyClass BodyClass;
    public byte VisualType;
    public float Mass;
    public Vector2 Position;
    public float Value;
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
