using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Scale;

namespace Accretion.Core.World;

public enum OrbitalZoneArchetype : byte
{
    LowEarthDebrisBelt = 0,      // Outer Kessler perimeter ring, drifting satellites, low hazard
    TectonicMegacityShelf = 1,   // Stepped continental/alloy plates, glowing megacity conduits, capacitor clusters
    MagneticContainmentRing = 2, // Mid-ring defense perimeter, active magnetic pylons, interceptor patrol lanes
    AegisCitadelCore = 3         // Central octagonal orbital bastion at (0, 0), Planetary Aegis Grid lair
}

public static class OrbitalVisual
{
    public const byte OrbitalSatellite        = CosmicVisual.OrbitalDebris;       // 30 (SubThreshold)
    public const byte CapacitorCluster        = CosmicVisual.SatComponent;        // 31 (SubThreshold)
    public const byte TectonicPlateNode       = CosmicVisual.TectonicPlate;       // 62 (Tethered barrier node)
    public const byte MagneticPylon           = CosmicVisual.DefenseTurret;       // 63 (Tethered containment pylon)
    public const byte DefenseFleetInterceptor = CosmicVisual.AegisDrone;          // 112 (Hazard patrol drone)
    public const byte EmpContainmentMine      = CosmicVisual.OrbitalMine;         // 113 (Hazard EMP tether mine)
    public const byte PlanetaryAegisGrid      = CosmicVisual.AegisGridCore;       // 205 (Apex Phase 1)
    public const byte OrbitalCoreReactor      = CosmicVisual.OrbitalCoreReactor;  // 208 (Apex Phase 2)
}

public struct TectonicPlateShelf
{
    public Vector2 Center;
    public Vector2 HalfExtents;
    public float CornerRadius;
    public float RotationRad;
    public ElevationBand Band;
    public float Height3D;
    public OrbitalZoneArchetype Archetype;
}

public struct MegacityConduitLine
{
    public Vector2 Start;
    public Vector2 End;
    public Vector2 FlowDirection;
    public float CorridorWidth;
    public float CurrentForce;
    public int PulsePeriodTicks;
    public int PhaseOffsetTicks;
}

public struct MagneticPylonNode
{
    public Vector2 Position;
    public float TetherRadius;      // Default: 140f
    public float DampingStrength;   // Default: 0.06f velocity damping + inward tether pull
    public int RingIndex;           // 0 = Inner Citadel Ring, 1 = Mid Defense Ring, 2 = Outer Shelf
    public int PulsePeriodTicks;
    public int PhaseOffsetTicks;
}

public struct OrbitalDefenseRing
{
    public float Radius;                // Ring 0: 260f, Ring 1: 540f, Ring 2: 860f
    public float AngularSpeedRadPerSec; // Alternating CW / CCW orbital patrol speed
    public int FleetSquadCount;
    public int PylonCount;
    public byte Broken;
}

public struct OrbitalBarrierSegment
{
    public Vector2 Start;
    public Vector2 End;
    public int FirstBodyIndex;
    public int BodyCount;
    public bool HasAirlockGap;
    public byte Broken; // 0 = solid obstacle, 1 = shattered
}

public sealed class OrbitalGridMap
{
    public const int MaxPlateShelves = 12;
    public const int MaxConduits = 12;
    public const int MaxPylons = 16;
    public const int MaxDefenseRings = 3;
    public const int MaxBarriers = 24;

    public readonly TectonicPlateShelf[] Shelves = new TectonicPlateShelf[MaxPlateShelves];
    public int ShelfCount;

    public readonly MegacityConduitLine[] Conduits = new MegacityConduitLine[MaxConduits];
    public int ConduitCount;

    public readonly MagneticPylonNode[] Pylons = new MagneticPylonNode[MaxPylons];
    public int PylonCount;

    public readonly OrbitalDefenseRing[] Rings = new OrbitalDefenseRing[MaxDefenseRings];
    public int RingCount;

    public readonly OrbitalBarrierSegment[] Barriers = new OrbitalBarrierSegment[MaxBarriers];
    public int BarrierCount;
}

public static class OrbitalGridGenerator
{
    public static OrbitalGridMap Generate(ulong worldSeed, float extent = ScaleTiers.WorldExtent)
    {
        var rng = new DetRng(DetRng.Mix(worldSeed, 0x71E303UL));
        var map = new OrbitalGridMap();
        float scale = extent / ScaleTiers.WorldExtent;

        // 1. Concentric Orbital Defense Rings
        map.RingCount = 3;
        map.Rings[0] = new OrbitalDefenseRing { Radius = 260f * scale, AngularSpeedRadPerSec = 0.55f, FleetSquadCount = 4, PylonCount = 4, Broken = 0 };
        map.Rings[1] = new OrbitalDefenseRing { Radius = 540f * scale, AngularSpeedRadPerSec = -0.38f, FleetSquadCount = 6, PylonCount = 6, Broken = 0 };
        map.Rings[2] = new OrbitalDefenseRing { Radius = 860f * scale, AngularSpeedRadPerSec = 0.24f, FleetSquadCount = 8, PylonCount = 6, Broken = 0 };

        // 2. Tectonic Plate Shelves (1 Central Citadel + 4 Quadrant Megacity Shelves + 4 Corner Bastions)
        int sIdx = 0;
        map.Shelves[sIdx++] = new TectonicPlateShelf
        {
            Center = Vector2.Zero,
            HalfExtents = new Vector2(260f * scale, 260f * scale),
            CornerRadius = 64f * scale,
            RotationRad = 0f,
            Band = ElevationBand.LowerBasin,
            Height3D = 0f,
            Archetype = OrbitalZoneArchetype.AegisCitadelCore
        };

        float jitterX = rng.Range(-22f, 22f) * scale;
        float jitterY = rng.Range(-22f, 22f) * scale;
        Span<Vector2> shelfAnchors = stackalloc Vector2[4]
        {
            new Vector2(-560f * scale + jitterX, -540f * scale),
            new Vector2(560f * scale + jitterX, -540f * scale),
            new Vector2(560f * scale - jitterX, 540f * scale),
            new Vector2(-560f * scale - jitterX, 540f * scale),
        };

        for (int q = 0; q < 4 && sIdx < OrbitalGridMap.MaxPlateShelves; q++)
        {
            Vector2 sc = shelfAnchors[q];
            float signY = sc.Y >= 0f ? 1f : -1f;
            map.Shelves[sIdx++] = new TectonicPlateShelf
            {
                Center = sc,
                HalfExtents = new Vector2(215f * scale, 175f * scale),
                CornerRadius = 28f * scale,
                RotationRad = 0f,
                Band = ElevationBand.MidPlateau,
                Height3D = 14f,
                Archetype = OrbitalZoneArchetype.TectonicMegacityShelf
            };

            if (sIdx < OrbitalGridMap.MaxPlateShelves)
            {
                map.Shelves[sIdx++] = new TectonicPlateShelf
                {
                    Center = new Vector2(sc.X, sc.Y + signY * 42f * scale),
                    HalfExtents = new Vector2(108f * scale, 84f * scale),
                    CornerRadius = 20f * scale,
                    RotationRad = 0f,
                    Band = ElevationBand.HighSanctum,
                    Height3D = 28f,
                    Archetype = OrbitalZoneArchetype.MagneticContainmentRing
                };
            }
        }
        map.ShelfCount = sIdx;

        // 3. Megacity Power Conduits (4 radial trunk conduits + 4 orbital perimeter links)
        int cIdx = 0;
        for (int q = 0; q < 4 && cIdx < OrbitalGridMap.MaxConduits; q++)
        {
            Vector2 shelfCenter = shelfAnchors[q];
            Vector2 start = Vector2.Normalize(shelfCenter) * (240f * scale);
            Vector2 end = shelfCenter;
            Vector2 delta = end - start;
            float len = delta.Length();
            Vector2 flow = len > 1e-4f ? delta / len : Vector2.UnitX;

            map.Conduits[cIdx++] = new MegacityConduitLine
            {
                Start = start,
                End = end,
                FlowDirection = flow,
                CorridorWidth = 140f * scale,
                CurrentForce = rng.Range(24f, 34f),
                PulsePeriodTicks = rng.RangeInt(140, 220),
                PhaseOffsetTicks = rng.RangeInt(0, 140)
            };
        }
        for (int q = 0; q < 4 && cIdx < OrbitalGridMap.MaxConduits; q++)
        {
            Vector2 a = shelfAnchors[q];
            Vector2 b = shelfAnchors[(q + 1) % 4];
            Vector2 midA = Vector2.Lerp(a, b, 0.18f);
            Vector2 midB = Vector2.Lerp(a, b, 0.82f);
            Vector2 delta = midB - midA;
            float len = delta.Length();
            Vector2 flow = len > 1e-4f ? delta / len : Vector2.UnitY;

            map.Conduits[cIdx++] = new MegacityConduitLine
            {
                Start = midA,
                End = midB,
                FlowDirection = flow,
                CorridorWidth = 130f * scale,
                CurrentForce = rng.Range(20f, 30f),
                PulsePeriodTicks = rng.RangeInt(150, 240),
                PhaseOffsetTicks = rng.RangeInt(0, 150)
            };
        }
        map.ConduitCount = cIdx;

        // 4. Magnetic Containment Pylons distributed across the 3 defense rings
        int pIdx = 0;
        for (int r = 0; r < map.RingCount; r++)
        {
            ref readonly var ring = ref map.Rings[r];
            for (int k = 0; k < ring.PylonCount && pIdx < OrbitalGridMap.MaxPylons; k++)
            {
                float ang = k * (MathF.Tau / ring.PylonCount) + r * 0.35f + rng.Range(-0.12f, 0.12f);
                float dist = ring.Radius + rng.Range(-25f, 25f) * scale;
                Vector2 pos = Vector2.Clamp(
                    new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist,
                    new Vector2(-extent * 0.92f),
                    new Vector2(extent * 0.92f));

                map.Pylons[pIdx++] = new MagneticPylonNode
                {
                    Position = pos,
                    TetherRadius = 140f * scale,
                    DampingStrength = 0.06f,
                    RingIndex = r,
                    PulsePeriodTicks = rng.RangeInt(120, 200),
                    PhaseOffsetTicks = rng.RangeInt(0, 120)
                };
            }
        }
        map.PylonCount = pIdx;

        // 5. Orbital Tectonic Barrier Segments guarding vaults & ring transitions
        int bIdx = 0;
        for (int b = 0; b < 16 && bIdx < OrbitalGridMap.MaxBarriers; b++)
        {
            int ringIdx = b < 8 ? 1 : 2;
            float baseR = map.Rings[ringIdx].Radius + (b % 2 == 0 ? 55f : -55f) * scale;
            float ang = (b % 8) * (MathF.Tau / 8f) + (ringIdx == 2 ? 0.22f : 0f);
            Vector2 dir = new(MathF.Cos(ang), MathF.Sin(ang));
            Vector2 tan = new(-dir.Y, dir.X);
            float halfLen = rng.Range(65f, 95f) * scale;
            Vector2 center = dir * baseR;

            map.Barriers[bIdx++] = new OrbitalBarrierSegment
            {
                Start = Vector2.Clamp(center - tan * halfLen, new Vector2(-extent * 0.95f), new Vector2(extent * 0.95f)),
                End = Vector2.Clamp(center + tan * halfLen, new Vector2(-extent * 0.95f), new Vector2(extent * 0.95f)),
                FirstBodyIndex = -1,
                BodyCount = 0,
                HasAirlockGap = (b % 3 == 0),
                Broken = 0
            };
        }
        map.BarrierCount = bIdx;

        return map;
    }
}
