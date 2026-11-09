using System;
using System.Numerics;

namespace Accretion.Core.World;

public enum AbyssalZoneArchetype : byte
{
    UpperPelagic = 0,     // Open perimeter water, krill schools, low hazard
    TrenchShelf = 1,      // Steep rocky drop-off, armored isopod colonies, coral barriers
    HydrothermalBasin = 2,// Active chimney cluster, high convective turbulence, pyrite
    HadalAbyss = 3        // Deep central trench floor, Behemoth encounter lair
}

public static class AbyssalVisual
{
    public const byte SchoolingKrill       = 10;
    public const byte VentPyrite           = 20;
    public const byte CoralMembrane        = 55;
    public const byte ArmoredIsopod        = 70;
    public const byte StingingSiphonophore = 130;
    public const byte AbyssalBehemoth      = 203;
    public const byte ContainmentDrone     = 204;
}

public struct HydrothermalVent
{
    public Vector2 Position;
    public Vector2 PlumeDirection;
    public float PlumeRadius;
    public float PlumeForce;
    public int PulsePeriodTicks;
    public int PhaseOffsetTicks;
}

public struct CoralBarrierSegment
{
    public Vector2 Start;
    public Vector2 End;
    public int FirstBodyIndex;
    public int BodyCount;
    public bool HasNavigableGap;
    public byte Broken; // 0 = solid obstacle, 1 = shattered
}

public sealed class AbyssalTrenchMap
{
    public const int MaxSplinePoints = 16;
    public const int MaxVents = 8;
    public const int MaxCoralSegments = 32;

    public readonly Vector2[] TrenchSpline = new Vector2[MaxSplinePoints];
    public int SplinePointCount;

    public readonly HydrothermalVent[] Vents = new HydrothermalVent[MaxVents];
    public int VentCount;

    public readonly CoralBarrierSegment[] Barriers = new CoralBarrierSegment[MaxCoralSegments];
    public int BarrierCount;
}

public static class AbyssalTrenchGenerator
{
    public static AbyssalTrenchMap Generate(ulong worldSeed, float extent = 1200f)
    {
        var rng = new DetRng(DetRng.Mix(worldSeed, 0xAB55A1UL));
        var map = new AbyssalTrenchMap();

        // 1. Generate 7 control points for serpentine trench spline cutting across arena
        map.SplinePointCount = 7;
        float startSign = rng.NextFloat() < 0.5f ? -1f : 1f;
        map.TrenchSpline[0] = new Vector2(-0.85f * extent * startSign, -0.85f * extent);
        map.TrenchSpline[1] = new Vector2(-0.45f * extent * startSign + rng.Range(-100f, 100f), -0.50f * extent);
        map.TrenchSpline[2] = new Vector2(-0.15f * extent * startSign + rng.Range(-60f, 60f), -0.22f * extent);
        map.TrenchSpline[3] = Vector2.Zero; // Hadal Abyss at center (Behemoth lair)
        map.TrenchSpline[4] = new Vector2(0.18f * extent * startSign + rng.Range(-60f, 60f), 0.25f * extent);
        map.TrenchSpline[5] = new Vector2(0.50f * extent * startSign + rng.Range(-100f, 100f), 0.55f * extent);
        map.TrenchSpline[6] = new Vector2(0.88f * extent * startSign, 0.88f * extent);

        // 2. Generate 7 Hydrothermal Vents along the trench flanks
        map.VentCount = 7;
        for (int v = 0; v < map.VentCount; v++)
        {
            // Sample along spline segments
            int seg = v < 3 ? v : v + 1; // skip central lair (seg 3)
            if (seg >= map.SplinePointCount - 1) seg = map.SplinePointCount - 2;

            Vector2 p0 = map.TrenchSpline[seg];
            Vector2 p1 = map.TrenchSpline[seg + 1];
            Vector2 tangent = p1 - p0;
            float len = tangent.Length();
            Vector2 dir = len > 1e-4f ? tangent / len : Vector2.UnitX;
            Vector2 normal = new Vector2(-dir.Y, dir.X);

            float side = (v % 2 == 0) ? 1f : -1f;
            float distFromCenter = rng.Range(90f, 160f);
            Vector2 basePos = Vector2.Lerp(p0, p1, 0.3f + 0.4f * rng.NextFloat());
            Vector2 ventPos = basePos + normal * (side * distFromCenter);

            // Plume directs outward/upward away from trench centerline
            Vector2 plumeDir = Vector2.Normalize(normal * side + dir * rng.Range(-0.3f, 0.3f));

            map.Vents[v] = new HydrothermalVent
            {
                Position = ventPos,
                PlumeDirection = plumeDir,
                PlumeRadius = rng.Range(100f, 140f),
                PlumeForce = rng.Range(14f, 22f),
                PulsePeriodTicks = rng.RangeInt(120, 240),
                PhaseOffsetTicks = rng.RangeInt(0, 120)
            };
        }

        // 3. Generate 16 Coral Barrier Segments flanking trench shelf walls
        map.BarrierCount = 16;
        int gapCount = 0;
        for (int b = 0; b < map.BarrierCount; b++)
        {
            int seg = b / 3;
            if (seg >= map.SplinePointCount - 1) seg = map.SplinePointCount - 2;

            Vector2 p0 = map.TrenchSpline[seg];
            Vector2 p1 = map.TrenchSpline[seg + 1];
            Vector2 dir = Vector2.Normalize(p1 - p0);
            Vector2 normal = new Vector2(-dir.Y, dir.X);

            float side = (b % 2 == 0) ? 1f : -1f;
            float t = (b % 3 + 1) * 0.25f;
            Vector2 shelfRoot = Vector2.Lerp(p0, p1, t) + normal * (side * rng.Range(180f, 240f));
            Vector2 barrierEnd = shelfRoot + normal * (side * rng.Range(120f, 180f));

            bool isGap = (b == 2 || b == 5 || b == 10) && gapCount < 4;
            if (isGap) gapCount++;

            map.Barriers[b] = new CoralBarrierSegment
            {
                Start = shelfRoot,
                End = barrierEnd,
                FirstBodyIndex = -1,
                BodyCount = 0,
                HasNavigableGap = isGap,
                Broken = 0
            };
        }

        return map;
    }
}
