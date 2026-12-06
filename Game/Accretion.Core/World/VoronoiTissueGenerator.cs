using System.Numerics;
using Accretion.Core.Scale;

namespace Accretion.Core.World;

public enum ChamberArchetype : byte
{
    ApexCore = 0,
    Nursery = 1,
    MitochondrialHub = 2,
    LysosomePocket = 3,
    ViralSwarm = 4,
}

public static class BioVisual
{
    public const byte NutrientVesicle = 1;
    public const byte LipidMembrane = 50;
    public const byte Mitochondrion = 60;
    public const byte Lysosome = 110;
    public const byte ViralCapsid = 120;
    public const byte MitoticLeviathan = 201;
    public const byte MitoticDaughter = 202;
    public const byte BioticGenerator = 68;
    public const byte CrawlingMite = 70;
    public const byte FlagellateSwimmer = 71;
    public const byte CrystalShard = 72;
}

public struct VoronoiCell
{
    public int Index;
    public Vector2 Site;
    public ChamberArchetype Archetype;
}

public struct LipidWallSegment
{
    public Vector2 Start;
    public Vector2 End;
    public int CellA;
    public int CellB;
    public int FirstBodyIndex;
    public int BodyCount;
    public bool HasIonPore;
}

public sealed class TissueMap
{
    public readonly VoronoiCell[] Cells;
    public readonly LipidWallSegment[] Walls;

    public TissueMap(VoronoiCell[] cells, LipidWallSegment[] walls)
    {
        Cells = cells;
        Walls = walls;
    }

    public int ClosestCell(Vector2 pos)
    {
        int best = 0;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < Cells.Length; i++)
        {
            float dSq = Vector2.DistanceSquared(pos, Cells[i].Site);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = i;
            }
        }
        return best;
    }
}

public static class VoronoiTissueGenerator
{
    public const int SiteCount = 14;
    public const int RelaxGridDim = 48;
    public const int RelaxIterations = 2;

    public static TissueMap Generate(ulong worldSeed, float extent = ScaleTiers.WorldExtent)
    {
        var rng = new DetRng(DetRng.Mix(worldSeed, 0x71550E01UL));
        Span<Vector2> sites = stackalloc Vector2[SiteCount];
        sites[0] = Vector2.Zero;
        for (int s = 1; s < SiteCount; s++)
        {
            sites[s] = new Vector2(rng.Range(-extent * 0.85f, extent * 0.85f), rng.Range(-extent * 0.85f, extent * 0.85f));
        }

        Span<Vector2> sumPos = stackalloc Vector2[SiteCount];
        Span<int> counts = stackalloc int[SiteCount];
        float step = (2f * extent) / RelaxGridDim;

        for (int iter = 0; iter < RelaxIterations; iter++)
        {
            sumPos.Clear();
            counts.Clear();
            for (int gy = 0; gy < RelaxGridDim; gy++)
            {
                float py = -extent + (gy + 0.5f) * step;
                for (int gx = 0; gx < RelaxGridDim; gx++)
                {
                    float px = -extent + (gx + 0.5f) * step;
                    Vector2 p = new(px, py);
                    int best = 0;
                    float bestDistSq = float.MaxValue;
                    for (int s = 0; s < SiteCount; s++)
                    {
                        float dSq = Vector2.DistanceSquared(p, sites[s]);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            best = s;
                        }
                    }
                    sumPos[best] += p;
                    counts[best]++;
                }
            }
            sites[0] = Vector2.Zero;
            for (int s = 1; s < SiteCount; s++)
            {
                if (counts[s] > 0)
                    sites[s] = sumPos[s] / counts[s];
            }
        }

        Span<bool> assigned = stackalloc bool[SiteCount];
        var cells = new VoronoiCell[SiteCount];
        cells[0] = new VoronoiCell { Index = 0, Site = Vector2.Zero, Archetype = ChamberArchetype.ApexCore };
        assigned[0] = true;

        for (int q = 0; q < 4; q++)
        {
            int bestIdx = -1;
            float bestDistSq = -1f;
            for (int s = 1; s < SiteCount; s++)
            {
                if (assigned[s]) continue;
                Vector2 p = sites[s];
                int quad = p.X >= 0f ? (p.Y >= 0f ? 0 : 3) : (p.Y >= 0f ? 1 : 2);
                if (quad != q) continue;
                float dSq = p.LengthSquared();
                if (dSq > bestDistSq) { bestDistSq = dSq; bestIdx = s; }
            }
            if (bestIdx < 0)
            {
                for (int s = 1; s < SiteCount; s++)
                {
                    if (assigned[s]) continue;
                    float dSq = sites[s].LengthSquared();
                    if (dSq > bestDistSq) { bestDistSq = dSq; bestIdx = s; }
                }
            }
            if (bestIdx >= 0)
            {
                assigned[bestIdx] = true;
                cells[bestIdx] = new VoronoiCell { Index = bestIdx, Site = sites[bestIdx], Archetype = ChamberArchetype.Nursery };
            }
        }

        int cycle = 0;
        for (int s = 1; s < SiteCount; s++)
        {
            if (assigned[s]) continue;
            ChamberArchetype arch = (cycle % 3) switch
            {
                0 => ChamberArchetype.MitochondrialHub,
                1 => ChamberArchetype.LysosomePocket,
                _ => ChamberArchetype.ViralSwarm,
            };
            cycle++;
            cells[s] = new VoronoiCell { Index = s, Site = sites[s], Archetype = arch };
        }

        var walls = new List<LipidWallSegment>(36);
        for (int i = 0; i < SiteCount; i++)
        {
            for (int j = i + 1; j < SiteCount; j++)
            {
                if (TryClipBisector(sites, i, j, extent, out Vector2 segStart, out Vector2 segEnd))
                {
                    bool isNurseryBorder = cells[i].Archetype == ChamberArchetype.Nursery || cells[j].Archetype == ChamberArchetype.Nursery;
                    bool hasIonPore = isNurseryBorder || rng.NextFloat() < 0.60f;
                    walls.Add(new LipidWallSegment
                    {
                        Start = segStart,
                        End = segEnd,
                        CellA = i,
                        CellB = j,
                        FirstBodyIndex = -1,
                        BodyCount = 0,
                        HasIonPore = hasIonPore,
                    });
                }
            }
        }

        return new TissueMap(cells, walls.ToArray());
    }

    private static bool TryClipBisector(ReadOnlySpan<Vector2> sites, int i, int j, float extent, out Vector2 start, out Vector2 end)
    {
        start = Vector2.Zero;
        end = Vector2.Zero;
        Vector2 si = sites[i];
        Vector2 sj = sites[j];
        Vector2 d = sj - si;
        float len = d.Length();
        if (len < 1e-3f) return false;

        Vector2 mid = 0.5f * (si + sj);
        Vector2 normal = d / len;
        Vector2 tangent = new(-normal.Y, normal.X);

        float tMin = -3f * extent;
        float tMax = 3f * extent;

        // Clip against [-extent, extent]^2 box
        if (!Clip1D(tangent.X, mid.X - extent, ref tMin, ref tMax)) return false;
        if (!Clip1D(-tangent.X, -extent - mid.X, ref tMin, ref tMax)) return false;
        if (!Clip1D(tangent.Y, mid.Y - extent, ref tMin, ref tMax)) return false;
        if (!Clip1D(-tangent.Y, -extent - mid.Y, ref tMin, ref tMax)) return false;

        // Clip against half-planes ||P(t) - si||^2 <= ||P(t) - sk||^2 for all k != i, j
        for (int k = 0; k < sites.Length; k++)
        {
            if (k == i || k == j) continue;
            Vector2 sk = sites[k];
            Vector2 dik = sk - si;
            Vector2 mik = 0.5f * (si + sk);
            float a = Vector2.Dot(tangent, dik);
            float b = Vector2.Dot(mid - mik, dik);
            if (!Clip1D(a, b, ref tMin, ref tMax)) return false;
        }

        if (tMax - tMin < 24f) return false;
        start = mid + tangent * tMin;
        end = mid + tangent * tMax;
        return true;
    }

    /// <summary>Clips parameter t in [tMin, tMax] against inequality a * t + b &lt;= 0.</summary>
    private static bool Clip1D(float a, float b, ref float tMin, ref float tMax)
    {
        if (MathF.Abs(a) < 1e-5f)
            return b <= 0f;
        float root = -b / a;
        if (a > 0f)
        {
            if (root < tMax) tMax = root;
        }
        else
        {
            if (root > tMin) tMin = root;
        }
        return tMin <= tMax;
    }
}
