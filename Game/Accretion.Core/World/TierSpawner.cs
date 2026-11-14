using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Scale;

namespace Accretion.Core.World;

/// <summary>Deterministic SplitMix64 generator: identical output on every platform/runtime.</summary>
public struct DetRng
{
    private ulong _s;
    public DetRng(ulong seed) { _s = seed; }

    public static ulong Mix(ulong a, ulong b)
    {
        ulong z = a + 0x9E3779B97F4A7C15UL * (b + 1);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public ulong NextU64()
    {
        _s += 0x9E3779B97F4A7C15UL;
        ulong z = _s;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform float in [0,1) from the top 24 bits (exact in float).</summary>
    public float NextFloat() => (NextU64() >> 40) * (1f / 16777216f);
    public float Range(float lo, float hi) => lo + (hi - lo) * NextFloat();
    public int RangeInt(int lo, int hiExclusive) => lo + (int)(NextU64() % (ulong)(hiExclusive - lo));
}

public enum MatterClass : byte { SubThreshold = 0, Tethered = 1, Hazard = 2, Apex = 3 }

public struct SpawnEntity
{
    public uint EntityId;
    public MatterClass Class;
    public byte VisualType;
    public Vector2 Position;
    public Vector2 Velocity;
    public float MassResistance;
    /// <summary>Mass of the entity relative to the player's starting mass for this tier (linear, 1.0 = player at tier floor).</summary>
    public float RelativeMass;
    /// <summary>For Tethered: index of orbit anchor entity (or -1).</summary>
    public int AnchorIndex;
}

public static class CosmicVisual
{
    public const byte OrbitalDebris = 30;
    public const byte SatComponent = 31;
    public const byte SolarPlasma = 32;
    public const byte PlanetoidChunk = 33;
    public const byte DarkMatterNode = 34;
    public const byte VoidFilament = 35;

    public const byte TectonicPlate = 62;
    public const byte DefenseTurret = 63;
    public const byte Moonlet = 64;
    public const byte GasFilament = 65;
    public const byte SpiralArm = 66;
    public const byte HaloCluster = 67;

    public const byte AegisDrone = 112;
    public const byte OrbitalMine = 113;
    public const byte FlareSpike = 114;
    public const byte PulsarFragment = 115;
    public const byte QuasarRemnant = 116;
    public const byte GravityAnvil = 117;

    public const byte AegisGridCore = 205;
    public const byte BinaryPulsarDreadnought = 206;
    public const byte GreatAttractor = 207;
}

public enum PoIKind : byte
{
    CentralSingularityRift = 0,
    HighDensityNursery = 1,
    GuardedCoreVault = 2,
    PinballCanyon = 3,
    TransitLane = 4,
}

public struct PointOfInterest
{
    public PoIKind Kind;
    public Vector2 Center;
    public float Radius;
}

public sealed class BiomeTopology
{
    public readonly int TierIndex;
    public readonly SpawnEntity[] Entities;
    public readonly TerrainWallSegment[] Walls = new TerrainWallSegment[64];
    public int WallCount;
    public readonly EnvironmentalZone[] Zones = new EnvironmentalZone[32];
    public int ZoneCount;
    public readonly PointOfInterest[] PoIs = new PointOfInterest[24];
    public int PoICount;
    public readonly TerrainPlateau[] Plateaus = new TerrainPlateau[32];
    public int PlateauCount;
    public readonly TerrainRamp[] Ramps = new TerrainRamp[32];
    public int RampCount;
    public readonly TerrainBridge[] Bridges = new TerrainBridge[16];
    public int BridgeCount;
    public readonly ElevationGrid Elevation = new();
    public int BarrierRevision { get; private set; }

    public BiomeTopology(int tierIndex, SpawnEntity[] entities)
    {
        TierIndex = tierIndex;
        Entities = entities;
    }

    /// <summary>
    /// Marks the wall segment at <paramref name="index"/> as broken and increments
    /// <see cref="BarrierRevision"/> only when the segment transitions from unbroken to broken.
    /// </summary>
    public bool BreakWall(int index)
    {
        if ((uint)index >= (uint)WallCount) return false;
        ref var wall = ref Walls[index];
        if (wall.Broken != 0) return false;
        wall.Broken = 1;
        BarrierRevision++;
        return true;
    }

    /// <summary>
    /// Synchronizes broken wall flags from a simulation wall buffer without heap allocations,
    /// incrementing <see cref="BarrierRevision"/> only for segments that newly transition to broken.
    /// </summary>
    public int SyncBrokenWalls(ReadOnlySpan<TerrainWallSegment> sourceWalls)
    {
        int count = Math.Min(WallCount, sourceWalls.Length);
        int transitioned = 0;
        for (int i = 0; i < count; i++)
        {
            if (sourceWalls[i].Broken != 0 && Walls[i].Broken == 0)
            {
                Walls[i].Broken = 1;
                BarrierRevision++;
                transitioned++;
            }
        }
        return transitioned;
    }
}

public static class TierSpawner
{
    public const int DefaultCount = 2500;
    public const int StructuredTopologyCount = 1400;

    public static uint MakeId(int tier, int index) => ((uint)tier << 24) | (uint)index;
    public static int TierOfId(uint id) => (int)(id >> 24);

    public static BiomeTopology GenerateTopology(ulong worldSeed, int tier, int count = StructuredTopologyCount)
    {
        var entities = GenerateWithElevation(
            worldSeed,
            tier,
            count,
            out var walls,
            out int wallCount,
            out var zones,
            out int zoneCount,
            out var pois,
            out int poiCount,
            out var plateaus,
            out int plateauCount,
            out var ramps,
            out int rampCount,
            out var bridges,
            out int bridgeCount);

        var topo = new BiomeTopology(tier, entities)
        {
            WallCount = wallCount,
            ZoneCount = zoneCount,
            PoICount = poiCount,
            PlateauCount = plateauCount,
            RampCount = rampCount,
            BridgeCount = bridgeCount,
        };
        Array.Copy(walls, topo.Walls, wallCount);
        Array.Copy(zones, topo.Zones, zoneCount);
        Array.Copy(pois, topo.PoIs, poiCount);
        Array.Copy(plateaus, topo.Plateaus, plateauCount);
        Array.Copy(ramps, topo.Ramps, rampCount);
        Array.Copy(bridges, topo.Bridges, bridgeCount);
        topo.Elevation.Build(
            topo.Plateaus.AsSpan(0, topo.PlateauCount),
            topo.Ramps.AsSpan(0, topo.RampCount),
            topo.Bridges.AsSpan(0, topo.BridgeCount));
        return topo;
    }

    public static SpawnEntity[] Generate(ulong worldSeed, int tier, int count = DefaultCount)
        => Generate(worldSeed, tier, count, out _, out _, out _, out _, out _, out _);

    public static SpawnEntity[] Generate(
        ulong worldSeed,
        int tier,
        int count,
        out TerrainWallSegment[] walls,
        out int wallCount,
        out EnvironmentalZone[] zones,
        out int zoneCount)
        => Generate(worldSeed, tier, count, out walls, out wallCount, out zones, out zoneCount, out _, out _);

    public static SpawnEntity[] Generate(
        ulong worldSeed,
        int tier,
        int count,
        out TerrainWallSegment[] walls,
        out int wallCount,
        out EnvironmentalZone[] zones,
        out int zoneCount,
        out PointOfInterest[] pois,
        out int poiCount)
        => GenerateWithElevation(
            worldSeed,
            tier,
            count,
            out walls,
            out wallCount,
            out zones,
            out zoneCount,
            out pois,
            out poiCount,
            out _,
            out _,
            out _,
            out _,
            out _,
            out _);

    private static SpawnEntity[] GenerateWithElevation(
        ulong worldSeed,
        int tier,
        int count,
        out TerrainWallSegment[] walls,
        out int wallCount,
        out EnvironmentalZone[] zones,
        out int zoneCount,
        out PointOfInterest[] pois,
        out int poiCount,
        out TerrainPlateau[] plateaus,
        out int plateauCount,
        out TerrainRamp[] ramps,
        out int rampCount,
        out TerrainBridge[] bridges,
        out int bridgeCount)
    {
        if (!ScaleTiers.IsValid(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        walls = new TerrainWallSegment[64];
        zones = new EnvironmentalZone[32];
        pois = new PointOfInterest[24];
        plateaus = new TerrainPlateau[32];
        ramps = new TerrainRamp[32];
        bridges = new TerrainBridge[16];
        wallCount = 0;
        zoneCount = 0;
        poiCount = 0;
        plateauCount = 0;
        rampCount = 0;
        bridgeCount = 0;

        if (tier == 1) return GenerateTier1(worldSeed, count, walls, ref wallCount, zones, ref zoneCount, pois, ref poiCount, plateaus, ref plateauCount, ramps, ref rampCount, bridges, ref bridgeCount);
        if (tier == 2) return GenerateTier2(worldSeed, count, walls, ref wallCount, zones, ref zoneCount, pois, ref poiCount, plateaus, ref plateauCount, ramps, ref rampCount, bridges, ref bridgeCount);
        return GenerateCosmicTier(worldSeed, tier, count, walls, ref wallCount, zones, ref zoneCount, pois, ref poiCount, plateaus, ref plateauCount, ramps, ref rampCount, bridges, ref bridgeCount);
    }

    private static void AddPlateau(
        TerrainPlateau[] plateaus,
        ref int plateauCount,
        Vector2 center,
        Vector2 halfExtents,
        float cornerRadius,
        float rotationRad,
        ElevationBand band,
        float height3D)
    {
        if (plateauCount >= plateaus.Length) return;
        plateaus[plateauCount++] = new TerrainPlateau
        {
            Center = center,
            HalfExtents = halfExtents,
            CornerRadius = cornerRadius,
            RotationRad = rotationRad,
            Band = band,
            Height3D = height3D,
        };
    }

    private static void AddRamp(
        TerrainRamp[] ramps,
        ref int rampCount,
        Vector2 start,
        Vector2 end,
        float halfWidth,
        ElevationBand lowBand,
        ElevationBand highBand,
        float lowHeight3D,
        float highHeight3D)
    {
        if (rampCount >= ramps.Length) return;
        ramps[rampCount++] = new TerrainRamp
        {
            Start = start,
            End = end,
            HalfWidth = halfWidth,
            LowBand = lowBand,
            HighBand = highBand,
            LowHeight3D = lowHeight3D,
            HighHeight3D = highHeight3D,
        };
    }

    private static void AddBridge(
        TerrainBridge[] bridges,
        ref int bridgeCount,
        Vector2 start,
        Vector2 end,
        float halfWidth,
        ElevationBand deckBand,
        float deckHeight3D,
        float archHeight3D,
        byte destructible = 0)
    {
        if (bridgeCount >= bridges.Length) return;
        bridges[bridgeCount++] = new TerrainBridge
        {
            Start = start,
            End = end,
            HalfWidth = halfWidth,
            DeckBand = deckBand,
            DeckHeight3D = deckHeight3D,
            ArchHeight3D = archHeight3D,
            Destructible = destructible,
            Broken = 0,
        };
    }

    private static void PopulateElevationLayout(
        ulong worldSeed,
        int tier,
        PointOfInterest[] pois,
        int poiCount,
        TerrainPlateau[] plateaus,
        ref int plateauCount,
        TerrainRamp[] ramps,
        ref int rampCount,
        TerrainBridge[] bridges,
        ref int bridgeCount)
    {
        var elevRng = new DetRng(DetRng.Mix(worldSeed, (ulong)(0xE1E700 + tier)));
        float jitterX = elevRng.Range(-20f, 20f);
        float jitterY = elevRng.Range(-20f, 20f);

        // Central LowerBasin (0f)
        AddPlateau(plateaus, ref plateauCount, Vector2.Zero, new Vector2(320f, 300f), 48f, 0f, ElevationBand.LowerBasin, 0f);

        // 2 deep Chasm rifts (-28f) flanking West and East of the Central Basin
        Vector2 westChasm = new(-520f, jitterY * 0.5f);
        Vector2 eastChasm = new(520f, -jitterY * 0.5f);
        AddPlateau(plateaus, ref plateauCount, westChasm, new Vector2(150f, 62f), 18f, 0f, ElevationBand.Chasm, -28f);
        AddPlateau(plateaus, ref plateauCount, eastChasm, new Vector2(150f, 62f), 18f, 0f, ElevationBand.Chasm, -28f);

        // 3 TerrainBridge spans crossing the chasms
        AddBridge(bridges, ref bridgeCount, new Vector2(westChasm.X, westChasm.Y - 92f), new Vector2(westChasm.X, westChasm.Y + 92f), 32f, ElevationBand.LowerBasin, 0f, 5f, 0);
        AddBridge(bridges, ref bridgeCount, new Vector2(eastChasm.X - 55f, eastChasm.Y - 92f), new Vector2(eastChasm.X - 55f, eastChasm.Y + 92f), 32f, ElevationBand.LowerBasin, 0f, 5f, 0);
        AddBridge(bridges, ref bridgeCount, new Vector2(eastChasm.X + 60f, eastChasm.Y - 92f), new Vector2(eastChasm.X + 60f, eastChasm.Y + 92f), 28f, ElevationBand.LowerBasin, 0f, 5f, 1);

        // 4 surrounding MidPlateau (+14f) and 2 HighSanctum (+28f) terraces, plus 6 TerrainRamp staircases
        Span<Vector2> midCenters = stackalloc Vector2[4]
        {
            new Vector2(-560f + jitterX, -560f),
            new Vector2(560f + jitterX, -560f),
            new Vector2(560f - jitterX, 560f),
            new Vector2(-560f - jitterX, 560f),
        };
        Vector2 midHalf = new(220f, 180f);
        Vector2 highHalf = new(115f, 90f);

        for (int m = 0; m < 4; m++)
        {
            Vector2 mc = midCenters[m];
            float signY = mc.Y >= 0f ? 1f : -1f;
            AddPlateau(plateaus, ref plateauCount, mc, midHalf, 32f, 0f, ElevationBand.MidPlateau, 14f);

            // Staircase connecting LowerBasin (0f) <-> MidPlateau (+14f) across the inner Y edge
            Vector2 rampLow = new(mc.X, mc.Y - signY * (midHalf.Y + 40f));
            Vector2 rampMid = new(mc.X, mc.Y - signY * (midHalf.Y - 40f));
            AddRamp(ramps, ref rampCount, rampLow, rampMid, 36f, ElevationBand.LowerBasin, ElevationBand.MidPlateau, 0f, 14f);

            if (m == 0 || m == 2)
            {
                Vector2 hc = new(mc.X, mc.Y + signY * 40f);
                AddPlateau(plateaus, ref plateauCount, hc, highHalf, 24f, 0f, ElevationBand.HighSanctum, 28f);

                // Staircase connecting MidPlateau (+14f) <-> HighSanctum (+28f)
                Vector2 rampMidToHighStart = new(hc.X, hc.Y - signY * (highHalf.Y + 38f));
                Vector2 rampMidToHighEnd = new(hc.X, hc.Y - signY * (highHalf.Y - 38f));
                AddRamp(ramps, ref rampCount, rampMidToHighStart, rampMidToHighEnd, 34f, ElevationBand.MidPlateau, ElevationBand.HighSanctum, 14f, 28f);
            }
        }

        // Ensure GuardedCoreVault and HighDensityNursery PoIs are hosted on HighSanctum / MidPlateau terraces
        int vaultAssigned = 0;
        int nurseryAssigned = 0;
        for (int p = 0; p < poiCount; p++)
        {
            if (pois[p].Kind == PoIKind.GuardedCoreVault)
            {
                Vector2 mc = midCenters[vaultAssigned % 2 == 0 ? 0 : 2];
                float signY = mc.Y >= 0f ? 1f : -1f;
                pois[p].Center = new Vector2(mc.X, mc.Y + signY * 45f);
                vaultAssigned++;
            }
            else if (pois[p].Kind == PoIKind.HighDensityNursery)
            {
                Vector2 mc = midCenters[(nurseryAssigned & 1) == 0 ? 1 : 3];
                pois[p].Center = mc;
                nurseryAssigned++;
            }
        }
    }

    private static void AddWall(
        TerrainWallSegment[] walls,
        ref int wallCount,
        Vector2 start,
        Vector2 end,
        WallKind kind,
        float thickness = 14f,
        float height3D = 18f,
        float breakThreshold = 35f,
        int firstBodyIdx = -1,
        ushort bodySpanCount = 0)
    {
        if (wallCount >= walls.Length) return;
        walls[wallCount++] = new TerrainWallSegment
        {
            Start = start,
            End = end,
            Thickness = thickness,
            Height3D = height3D,
            Strain = 0f,
            BreakThreshold = breakThreshold,
            FirstBodyIndex = firstBodyIdx,
            BodySpanCount = bodySpanCount,
            Kind = kind,
            Broken = 0,
        };
    }

    private static void AddZone(
        EnvironmentalZone[] zones,
        ref int zoneCount,
        Vector2 center,
        Vector2 direction,
        float radius,
        float forceMagnitude,
        HazardZoneKind kind,
        int pulsePeriodTicks = 180,
        int phaseOffsetTicks = 0)
    {
        if (zoneCount >= zones.Length) return;
        zones[zoneCount++] = new EnvironmentalZone
        {
            Center = center,
            Direction = direction,
            Radius = radius,
            ForceMagnitude = forceMagnitude,
            PulsePeriodTicks = pulsePeriodTicks,
            PhaseOffsetTicks = phaseOffsetTicks,
            Kind = kind,
            Active = 1,
        };
    }

    private static void AddPoI(
        PointOfInterest[] pois,
        ref int poiCount,
        PoIKind kind,
        Vector2 center,
        float radius)
    {
        if (poiCount >= pois.Length) return;
        pois[poiCount++] = new PointOfInterest
        {
            Kind = kind,
            Center = center,
            Radius = radius,
        };
    }

    private static SpawnEntity[] GenerateCosmicTier(
        ulong worldSeed,
        int tier,
        int count,
        TerrainWallSegment[] walls,
        ref int wallCount,
        EnvironmentalZone[] zones,
        ref int zoneCount,
        PointOfInterest[] pois,
        ref int poiCount,
        TerrainPlateau[] plateaus,
        ref int plateauCount,
        TerrainRamp[] ramps,
        ref int rampCount,
        TerrainBridge[] bridges,
        ref int bridgeCount)
    {
        var rng = new DetRng(DetRng.Mix(worldSeed, (ulong)tier));
        var list = new SpawnEntity[count];
        const float E = ScaleTiers.WorldExtent;
        int i = 0;

        byte apexVis = tier switch
        {
            3 => CosmicVisual.AegisGridCore,
            4 => CosmicVisual.BinaryPulsarDreadnought,
            _ => CosmicVisual.GreatAttractor,
        };
        byte subVisA = tier switch
        {
            3 => CosmicVisual.OrbitalDebris,
            4 => CosmicVisual.SolarPlasma,
            _ => CosmicVisual.DarkMatterNode,
        };
        byte subVisB = tier switch
        {
            3 => CosmicVisual.SatComponent,
            4 => CosmicVisual.PlanetoidChunk,
            _ => CosmicVisual.VoidFilament,
        };
        byte tethVisA = tier switch
        {
            3 => CosmicVisual.TectonicPlate,
            4 => CosmicVisual.Moonlet,
            _ => CosmicVisual.SpiralArm,
        };
        byte tethVisB = tier switch
        {
            3 => CosmicVisual.DefenseTurret,
            4 => CosmicVisual.GasFilament,
            _ => CosmicVisual.HaloCluster,
        };
        byte hazVisA = tier switch
        {
            3 => CosmicVisual.AegisDrone,
            4 => CosmicVisual.FlareSpike,
            _ => CosmicVisual.QuasarRemnant,
        };
        byte hazVisB = tier switch
        {
            3 => CosmicVisual.OrbitalMine,
            4 => CosmicVisual.PulsarFragment,
            _ => CosmicVisual.GravityAnvil,
        };

        // Central Singularity Rift at (0, 0)
        AddPoI(pois, ref poiCount, PoIKind.CentralSingularityRift, Vector2.Zero, 180f);

        // Apex boss: Great Attractor at center for tier 5; orbiting/patrolling near arena perimeter for tiers < 5.
        Vector2 apexPos;
        Vector2 apexVel;
        if (tier == 5)
        {
            apexPos = Vector2.Zero;
            apexVel = Vector2.Zero;
        }
        else
        {
            apexPos = new Vector2(rng.Range(0.5f, 0.85f) * E * (rng.NextFloat() < 0.5f ? -1 : 1),
                                  rng.Range(0.5f, 0.85f) * E * (rng.NextFloat() < 0.5f ? -1 : 1));
            Vector2 tan = new Vector2(-apexPos.Y, apexPos.X);
            apexVel = tan.LengthSquared() > 1e-4f ? Vector2.Normalize(tan) * 12f : Vector2.Zero;
        }

        list[i] = new SpawnEntity
        {
            EntityId = MakeId(tier, i),
            Class = MatterClass.Apex,
            VisualType = apexVis,
            Position = apexPos,
            Velocity = apexVel,
            MassResistance = 100f,
            RelativeMass = 40f + tier * 10f,
            AnchorIndex = -1,
        };
        i++;

        // 1. Tier-specific topography walls & hazard zones
        if (tier == 3)
        {
            // T3 (Orbital Defense Grid): DestructibleCrust derelict hulls + ReflectiveCrystal mirrors + VortexEddy Kessler belts
            for (int m = 0; m < 4; m++)
            {
                float ang = m * (MathF.PI * 0.5f) + 0.25f;
                Vector2 center = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 620f;
                Vector2 tan = new Vector2(-MathF.Sin(ang), MathF.Cos(ang));
                Vector2 n = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
                float halfWidth = 95f; // width = 190 in [160..240]
                AddWall(walls, ref wallCount, center - n * halfWidth - tan * 110f, center - n * halfWidth + tan * 110f, WallKind.ReflectiveCrystal, 16f, 22f, 999f);
                AddWall(walls, ref wallCount, center + n * halfWidth - tan * 110f, center + n * halfWidth + tan * 110f, WallKind.ReflectiveCrystal, 16f, 22f, 999f);
                AddPoI(pois, ref poiCount, PoIKind.PinballCanyon, center, 190f);
            }
            for (int v = 0; v < 4; v++)
            {
                float ang = v * (MathF.PI * 0.5f) + 0.4f;
                Vector2 c = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 480f;
                AddZone(zones, ref zoneCount, c, new Vector2(-MathF.Sin(ang), MathF.Cos(ang)), 260f, 38f, HazardZoneKind.VortexEddy, 180, v * 45);
            }
            AddZone(zones, ref zoneCount, new Vector2(-750f, 750f), Vector2.Zero, 180f, 1f, HazardZoneKind.StealthPocket);
        }
        else if (tier == 4)
        {
            // T4 (Solar Heliosphere): SolidBasalt planetary iron cores casting shadows against periodic SolarFlareSweep CME waves from (0, 0)
            AddZone(zones, ref zoneCount, Vector2.Zero, Vector2.UnitX, E, 55f, HazardZoneKind.SolarFlareSweep, 180, 0);
            for (int p = 0; p < 6; p++)
            {
                float ang = p * (MathF.Tau / 6f) + 0.15f;
                float dist = 380f + (p % 2) * 260f;
                Vector2 center = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist;
                Vector2 tan = new Vector2(-MathF.Sin(ang), MathF.Cos(ang));
                AddWall(walls, ref wallCount, center - tan * 95f, center + tan * 95f, WallKind.SolidBasalt, 24f, 30f, 999f);
                if (p < 3) AddPoI(pois, ref poiCount, PoIKind.PinballCanyon, center, 200f);
            }
            for (int e = 0; e < 3; e++)
            {
                float ang = e * (MathF.Tau / 3f) + 0.8f;
                Vector2 c = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 720f;
                AddZone(zones, ref zoneCount, c, new Vector2(-MathF.Sin(ang), MathF.Cos(ang)), 220f, 32f, HazardZoneKind.VortexEddy, 150, e * 50);
            }
        }
        else
        {
            // T5 (Supercluster Basin): ReflectiveCrystal geodesic arches + LinearCurrent dark-matter filaments + CrushingPressure entropy zones
            for (int g = 0; g < 4; g++)
            {
                float ang = g * (MathF.PI * 0.5f);
                Vector2 c = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 540f;
                Vector2 tan = new Vector2(-MathF.Sin(ang), MathF.Cos(ang));
                Vector2 rad = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
                AddWall(walls, ref wallCount, c - rad * 95f - tan * 120f, c - rad * 95f + tan * 120f, WallKind.ReflectiveCrystal, 18f, 26f, 999f);
                AddWall(walls, ref wallCount, c + rad * 95f - tan * 120f, c + rad * 95f + tan * 120f, WallKind.ReflectiveCrystal, 18f, 26f, 999f);
                AddZone(zones, ref zoneCount, c, tan, 240f, 36f, HazardZoneKind.LinearCurrent, 180, g * 30);
                AddPoI(pois, ref poiCount, PoIKind.PinballCanyon, c, 190f);
            }
            for (int cp = 0; cp < 4; cp++)
            {
                float ang = cp * (MathF.PI * 0.5f) + 0.78f;
                Vector2 c = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 880f;
                AddZone(zones, ref zoneCount, c, Vector2.Zero, 260f, 28f, HazardZoneKind.CrushingPressure, 120, cp * 30);
            }
        }

        // 2. 5 High-Density Nurseries enclosed by DestructibleCrust walls + SemiPermeableGate
        int nurseryCount = 5;
        Span<Vector2> nurserySites = stackalloc Vector2[5];
        for (int n = 0; n < nurseryCount; n++)
        {
            float ang = n * (MathF.Tau / nurseryCount) + 0.55f;
            float dist = 420f + (n % 2) * 320f;
            nurserySites[n] = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist;
            Vector2 site = nurserySites[n];
            AddPoI(pois, ref poiCount, PoIKind.HighDensityNursery, site, 160f);

            float boxR = 110f;
            Vector2 c0 = site + new Vector2(-boxR, -boxR);
            Vector2 c1 = site + new Vector2(boxR, -boxR);
            Vector2 c2 = site + new Vector2(boxR, boxR);
            Vector2 c3 = site + new Vector2(-boxR, boxR);

            SpawnDestructibleWallWithBodies(list, ref i, count, tier, tethVisA, ref rng, walls, ref wallCount, c0, c1, 30f);
            SpawnDestructibleWallWithBodies(list, ref i, count, tier, tethVisA, ref rng, walls, ref wallCount, c1, c2, 30f);
            SpawnDestructibleWallWithBodies(list, ref i, count, tier, tethVisA, ref rng, walls, ref wallCount, c2, c3, 30f);
            AddWall(walls, ref wallCount, c3, c0, WallKind.SemiPermeableGate, 12f, 16f, 999f);
        }

        // 3. 3 Guarded Core Vaults (high-value Tethered clusters + Hazard sentries)
        int vaultCount = 3;
        for (int v = 0; v < vaultCount && i < count; v++)
        {
            float ang = v * (MathF.Tau / vaultCount) + 1.1f;
            Vector2 vPos = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 680f;
            AddPoI(pois, ref poiCount, PoIKind.GuardedCoreVault, vPos, 140f);

            int guardIdx = i;
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(tier, i),
                Class = MatterClass.Hazard,
                VisualType = (v % 2 == 0) ? hazVisA : hazVisB,
                Position = vPos,
                Velocity = new Vector2(rng.Range(-3f, 3f), rng.Range(-3f, 3f)),
                MassResistance = 20f,
                RelativeMass = rng.Range(10f, 20f),
                AnchorIndex = -1,
            };
            i++;

            int vaultTethers = Math.Min(12, Math.Max(2, count / 90));
            for (int vt = 0; vt < vaultTethers && i < count; vt++, i++)
            {
                float tAng = vt * (MathF.Tau / vaultTethers);
                float tDist = rng.Range(30f, 85f);
                list[i] = new SpawnEntity
                {
                    EntityId = MakeId(tier, i),
                    Class = MatterClass.Tethered,
                    VisualType = tethVisB,
                    Position = Vector2.Clamp(vPos + new Vector2(MathF.Cos(tAng), MathF.Sin(tAng)) * tDist, new Vector2(-E), new Vector2(E)),
                    Velocity = Vector2.Zero,
                    MassResistance = rng.Range(1.8f, 3.8f),
                    RelativeMass = rng.Range(1.2f, 2.8f),
                    AnchorIndex = guardIdx,
                };
            }
        }

        // Transit Lanes PoI
        AddPoI(pois, ref poiCount, PoIKind.TransitLane, new Vector2(0f, -820f), 260f);
        AddPoI(pois, ref poiCount, PoIKind.TransitLane, new Vector2(0f, 820f), 260f);

        // Additional roaming Hazards
        int hazardBudget = Math.Max(4, count / 220);
        for (int h = 0; h < hazardBudget && i < count; h++, i++)
        {
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(tier, i),
                Class = MatterClass.Hazard,
                VisualType = (h % 2 == 0) ? hazVisA : hazVisB,
                Position = new Vector2(rng.Range(-0.9f * E, 0.9f * E), rng.Range(-0.9f * E, 0.9f * E)),
                Velocity = new Vector2(rng.Range(-4f, 4f), rng.Range(-4f, 4f)),
                MassResistance = 20f,
                RelativeMass = rng.Range(8f, 20f),
                AnchorIndex = -1,
            };
        }

        // Additional Tethered clusters
        int firstTethered = i;
        int extraTethered = Math.Max(4, count / 22);
        for (int t = 0; t < extraTethered && i < count; t++, i++)
        {
            int anchor = rng.RangeInt(0, Math.Max(1, firstTethered));
            float ang = rng.Range(0f, MathF.Tau), dist = rng.Range(25f, 110f);
            var ap = list[anchor].Position;
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(tier, i),
                Class = MatterClass.Tethered,
                VisualType = (t % 2 == 0) ? tethVisA : tethVisB,
                Position = Vector2.Clamp(ap + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist, new Vector2(-E), new Vector2(E)),
                Velocity = Vector2.Zero,
                MassResistance = rng.Range(1.5f, 4f),
                RelativeMass = rng.Range(0.5f, 2.5f),
                AnchorIndex = anchor,
            };
        }

        // Populate High-Density Nurseries with rich SubThreshold clusters (~60% of remaining sub budget)
        int remaining = count - i;
        int nurserySubBudget = (int)(remaining * 0.60f);
        int perNursery = nurseryCount > 0 ? nurserySubBudget / nurseryCount : 0;
        for (int n = 0; n < nurseryCount && i < count; n++)
        {
            Vector2 site = nurserySites[n];
            for (int k = 0; k < perNursery && i < count; k++, i++)
            {
                Vector2 offset = new(rng.Range(-85f, 85f), rng.Range(-85f, 85f));
                list[i] = new SpawnEntity
                {
                    EntityId = MakeId(tier, i),
                    Class = MatterClass.SubThreshold,
                    VisualType = (k % 2 == 0) ? subVisA : subVisB,
                    Position = Vector2.Clamp(site + offset, new Vector2(-E), new Vector2(E)),
                    Velocity = new Vector2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)),
                    MassResistance = rng.Range(0.05f, 0.75f),
                    RelativeMass = rng.Range(0.12f, 0.35f),
                    AnchorIndex = -1,
                };
            }
        }

        // Fill remaining across quadrants & sparse Transit Lanes
        int subCount = count - i;
        int cols = (int)MathF.Ceiling(MathF.Sqrt(subCount));
        int rows = cols > 0 ? (subCount + cols - 1) / cols : 1;
        float cellW = cols > 0 ? (2f * E) / cols : 2f * E;
        float cellH = rows > 0 ? (2f * E) / rows : 2f * E;
        int subIdx = 0;

        for (; i < count; i++, subIdx++)
        {
            int col = subIdx % cols;
            int row = subIdx / cols;
            float xMin = -E + col * cellW;
            float yMin = -E + row * cellH;
            float px = Math.Clamp(xMin + rng.Range(0.05f, 0.95f) * cellW, -E, E);
            float py = Math.Clamp(yMin + rng.Range(0.05f, 0.95f) * cellH, -E, E);
            Vector2 pos = AvoidTransitLanes(new Vector2(px, py), pois, poiCount, ref rng, E);

            list[i] = new SpawnEntity
            {
                EntityId = MakeId(tier, i),
                Class = MatterClass.SubThreshold,
                VisualType = (subIdx % 2 == 0) ? subVisA : subVisB,
                Position = pos,
                Velocity = new Vector2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)),
                MassResistance = rng.Range(0.05f, 0.9f),
                RelativeMass = rng.Range(0.08f, 0.35f),
                AnchorIndex = -1,
            };
        }
        PopulateElevationLayout(worldSeed, tier, pois, poiCount, plateaus, ref plateauCount, ramps, ref rampCount, bridges, ref bridgeCount);
        return list;
    }

    private static void SpawnDestructibleWallWithBodies(
        SpawnEntity[] list,
        ref int i,
        int count,
        int tier,
        byte visualType,
        ref DetRng rng,
        TerrainWallSegment[] walls,
        ref int wallCount,
        Vector2 start,
        Vector2 end,
        float breakThreshold)
    {
        const float E = ScaleTiers.WorldExtent;
        int maxForWall = count >= 800 ? 5 : Math.Max(1, count / 150);
        int firstIdx = i;
        ushort spawned = 0;
        Vector2 delta = end - start;
        int prevNode = -1;
        for (int s = 0; s < maxForWall && i < count - 20; s++)
        {
            float frac = maxForWall > 1 ? (s + 0.5f) / maxForWall : 0.5f;
            Vector2 pos = Vector2.Clamp(start + delta * frac, new Vector2(-E), new Vector2(E));
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(tier, i),
                Class = MatterClass.Tethered,
                VisualType = visualType,
                Position = pos,
                Velocity = Vector2.Zero,
                MassResistance = rng.Range(1.8f, 3.2f),
                RelativeMass = 0.55f,
                AnchorIndex = prevNode,
            };
            prevNode = i;
            spawned++;
            i++;
        }
        AddWall(walls, ref wallCount, start, end, WallKind.DestructibleCrust, 14f, 18f, breakThreshold, spawned > 0 ? firstIdx : -1, spawned);
    }

    private static Vector2 AvoidTransitLanes(Vector2 pos, PointOfInterest[] pois, int poiCount, ref DetRng rng, float extent)
    {
        for (int p = 0; p < poiCount; p++)
        {
            if (pois[p].Kind != PoIKind.TransitLane) continue;
            float r = pois[p].Radius;
            if (Vector2.DistanceSquared(pos, pois[p].Center) < r * r)
            {
                if (rng.Range(0f, 1f) < 0.85f)
                {
                    float ang = rng.Range(0f, MathF.Tau);
                    float dist = r + rng.Range(20f, 180f);
                    pos = Vector2.Clamp(pois[p].Center + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist, new Vector2(-extent), new Vector2(extent));
                }
                break;
            }
        }
        return pos;
    }

    private static SpawnEntity[] GenerateTier1(
        ulong worldSeed,
        int count,
        TerrainWallSegment[] walls,
        ref int wallCount,
        EnvironmentalZone[] zones,
        ref int zoneCount,
        PointOfInterest[] pois,
        ref int poiCount,
        TerrainPlateau[] plateaus,
        ref int plateauCount,
        TerrainRamp[] ramps,
        ref int rampCount,
        TerrainBridge[] bridges,
        ref int bridgeCount)
    {
        var rng = new DetRng(DetRng.Mix(worldSeed, 1UL));
        var list = new SpawnEntity[count];
        var tissue = VoronoiTissueGenerator.Generate(worldSeed, ScaleTiers.WorldExtent);
        const float E = ScaleTiers.WorldExtent;
        int i = 0;

        // Central Singularity Rift at (0, 0)
        AddPoI(pois, ref poiCount, PoIKind.CentralSingularityRift, Vector2.Zero, 160f);

        // 0: Mitotic Leviathan at center
        list[i] = new SpawnEntity
        {
            EntityId = MakeId(1, i),
            Class = MatterClass.Apex,
            VisualType = BioVisual.MitoticLeviathan,
            Position = Vector2.Zero,
            Velocity = Vector2.Zero,
            MassResistance = 85f,
            RelativeMass = 50f,
            AnchorIndex = -1,
        };
        i++;

        // 12 cytoskeletal tethers around the Leviathan
        int tetherCount = Math.Min(12, Math.Max(0, count / 10));
        for (int t = 0; t < tetherCount && i < count; t++, i++)
        {
            float ang = t * (MathF.Tau / 12f);
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(1, i),
                Class = MatterClass.Tethered,
                VisualType = BioVisual.LipidMembrane,
                Position = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 65f,
                Velocity = Vector2.Zero,
                MassResistance = 4.0f,
                RelativeMass = 1.2f,
                AnchorIndex = 0,
            };
        }

        // Discretize Voronoi ridge segments into chained lipid wall nodes + TerrainWallSegments
        int wallBudget = count >= 1000 ? Math.Min(850, (int)(count * 0.34f)) : Math.Min(24, Math.Max(6, count / 25));
        int wallLimit = i + wallBudget;
        int tWallCount = tissue.Walls.Length;
        int perWallMax = tWallCount > 0 ? Math.Max(6, (wallLimit - i) / tWallCount) : 0;

        for (int w = 0; w < tWallCount && i < wallLimit && i < count; w++)
        {
            ref var seg = ref tissue.Walls[w];
            Vector2 delta = seg.End - seg.Start;
            float segLen = delta.Length();
            float wallAngle = MathF.Atan2(delta.Y, delta.X);
            int steps = Math.Clamp((int)(segLen / 22f), 2, Math.Max(2, perWallMax));
            int mid = steps / 2;
            int prevNode = -1;
            seg.FirstBodyIndex = i;
            int spawnedInWall = 0;

            for (int s = 0; s < steps && i < wallLimit && i < count; s++)
            {
                if (seg.HasIonPore && steps >= 3 && (s == mid || (steps >= 6 && s == mid - 1)))
                {
                    prevNode = -1;
                    continue;
                }
                float frac = steps > 1 ? (s + 0.5f) / steps : 0.5f;
                Vector2 pos = Vector2.Clamp(seg.Start + delta * frac, new Vector2(-E), new Vector2(E));
                list[i] = new SpawnEntity
                {
                    EntityId = MakeId(1, i),
                    Class = MatterClass.Tethered,
                    VisualType = BioVisual.LipidMembrane,
                    Position = pos,
                    Velocity = new Vector2(wallAngle, 0f),
                    MassResistance = rng.Range(1.05f, 2.1f),
                    RelativeMass = 0.45f,
                    AnchorIndex = prevNode,
                };
                prevNode = i;
                spawnedInWall++;
                i++;
            }
            seg.BodyCount = spawnedInWall;
            WallKind wKind = seg.HasIonPore ? WallKind.SemiPermeableGate : WallKind.DestructibleCrust;
            AddWall(walls, ref wallCount, seg.Start, seg.End, wKind, 14f, 16f, 28f, spawnedInWall > 0 ? seg.FirstBodyIndex : -1, (ushort)spawnedInWall);
        }

        // Populate chambers by archetype (Amoebas, Lysosomes/Rotifers, Viral Capsids/Ciliates, Mitochondria) + register PoIs and Zones
        int organelleBudget = count >= 1000 ? Math.Min(420, (int)(count * 0.28f)) : Math.Min(12, Math.Max(3, count / 45));
        int organelleLimit = i + organelleBudget;
        int vaultsAdded = 0;
        for (int c = 1; c < tissue.Cells.Length && i < organelleLimit && i < count; c++)
        {
            var cell = tissue.Cells[c];
            if (cell.Archetype == ChamberArchetype.Nursery)
            {
                AddPoI(pois, ref poiCount, PoIKind.HighDensityNursery, cell.Site, 180f);
                AddZone(zones, ref zoneCount, cell.Site, Vector2.Zero, 150f, 1f, HazardZoneKind.StealthPocket);
            }
            else if (cell.Archetype == ChamberArchetype.MitochondrialHub && vaultsAdded < 3)
            {
                AddPoI(pois, ref poiCount, PoIKind.GuardedCoreVault, cell.Site, 160f);
                vaultsAdded++;
            }
            else if (cell.Archetype == ChamberArchetype.LysosomePocket)
            {
                Vector2 toOrigin = cell.Site.LengthSquared() > 1e-4f ? Vector2.Normalize(-cell.Site) : Vector2.UnitX;
                AddZone(zones, ref zoneCount, cell.Site, new Vector2(-toOrigin.Y, toOrigin.X), 200f, 28f, HazardZoneKind.LinearCurrent, 180, c * 25);
                AddPoI(pois, ref poiCount, PoIKind.PinballCanyon, cell.Site, 190f);
            }

            int localCount = cell.Archetype switch
            {
                ChamberArchetype.MitochondrialHub => 24,
                ChamberArchetype.LysosomePocket => 24,
                ChamberArchetype.ViralSwarm => 24,
                ChamberArchetype.Nursery => 16,
                _ => 8,
            };

            int amoebaQuota = count >= 1000
                ? (cell.Archetype == ChamberArchetype.Nursery ? 1 : 2)
                : 0;
            int rotiferEnd = cell.Archetype switch
            {
                ChamberArchetype.LysosomePocket => localCount,
                ChamberArchetype.MitochondrialHub => amoebaQuota + 4,
                ChamberArchetype.ViralSwarm => amoebaQuota + 3,
                ChamberArchetype.Nursery => amoebaQuota + 2,
                _ => amoebaQuota,
            };
            int ciliateEnd = cell.Archetype switch
            {
                ChamberArchetype.ViralSwarm => localCount,
                ChamberArchetype.MitochondrialHub => rotiferEnd + 4,
                ChamberArchetype.Nursery => rotiferEnd + 4,
                _ => rotiferEnd,
            };

            for (int k = 0; k < localCount && i < organelleLimit && i < count; k++)
            {
                float ang = rng.Range(0f, MathF.Tau);
                float dist = rng.Range(30f, 220f);
                Vector2 pos = Vector2.Clamp(cell.Site + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist, new Vector2(-E), new Vector2(E));
                if (pos.LengthSquared() < 150f * 150f)
                {
                    Vector2 outDir = pos.LengthSquared() > 1e-4f ? Vector2.Normalize(pos) : new Vector2(MathF.Cos(ang), MathF.Sin(ang));
                    pos = outDir * 155f;
                }

                if (k < amoebaQuota)
                {
                    list[i] = new SpawnEntity
                    {
                        EntityId = MakeId(1, i),
                        Class = MatterClass.Hazard,
                        VisualType = BioVisual.MitoticDaughter,
                        Position = pos,
                        Velocity = new Vector2(rng.Range(-2.5f, 2.5f), rng.Range(-2.5f, 2.5f)),
                        MassResistance = rng.Range(16f, 28f),
                        RelativeMass = rng.Range(14f, 22f),
                        AnchorIndex = -1,
                    };
                }
                else if (k < rotiferEnd)
                {
                    list[i] = new SpawnEntity
                    {
                        EntityId = MakeId(1, i),
                        Class = MatterClass.Hazard,
                        VisualType = BioVisual.Lysosome,
                        Position = pos,
                        Velocity = new Vector2(rng.Range(-3f, 3f), rng.Range(-3f, 3f)),
                        MassResistance = rng.Range(12f, 22f),
                        RelativeMass = rng.Range(8f, 16f),
                        AnchorIndex = -1,
                    };
                }
                else if (k < ciliateEnd)
                {
                    list[i] = new SpawnEntity
                    {
                        EntityId = MakeId(1, i),
                        Class = MatterClass.Hazard,
                        VisualType = BioVisual.ViralCapsid,
                        Position = pos,
                        Velocity = new Vector2(rng.Range(-5f, 5f), rng.Range(-5f, 5f)),
                        MassResistance = rng.Range(6f, 14f),
                        RelativeMass = rng.Range(4f, 9f),
                        AnchorIndex = -1,
                    };
                }
                else
                {
                    list[i] = new SpawnEntity
                    {
                        EntityId = MakeId(1, i),
                        Class = MatterClass.Tethered,
                        VisualType = BioVisual.Mitochondrion,
                        Position = pos,
                        Velocity = Vector2.Zero,
                        MassResistance = rng.Range(0.75f, 1.35f),
                        RelativeMass = rng.Range(1.5f, 2.8f),
                        AnchorIndex = -1,
                    };
                }
                i++;
            }
        }

        // Ensure at least 4 nurseries, 2 guarded vaults, and both LinearCurrent + StealthPocket exist even for tiny counts
        if (zoneCount == 0)
        {
            AddZone(zones, ref zoneCount, new Vector2(450f, 0f), Vector2.UnitY, 200f, 28f, HazardZoneKind.LinearCurrent, 180, 0);
            AddZone(zones, ref zoneCount, new Vector2(-450f, 0f), Vector2.Zero, 160f, 1f, HazardZoneKind.StealthPocket);
        }
        AddPoI(pois, ref poiCount, PoIKind.TransitLane, new Vector2(0f, -750f), 220f);

        // Scatter 60 Mitochondrion organelles across [-500, 500]^2 around the player spawn ring (radius 150..500)
        int spawnRingMito = count >= 1000 ? 60 : Math.Min(6, Math.Max(0, (count - i) / 25));
        for (int rm = 0; rm < spawnRingMito && i < count; rm++, i++)
        {
            float ang = rng.Range(0f, MathF.Tau);
            float dist = rng.Range(150f, 500f);
            Vector2 pos = Vector2.Clamp(new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist, new Vector2(-500f), new Vector2(500f));
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(1, i),
                Class = MatterClass.Tethered,
                VisualType = BioVisual.Mitochondrion,
                Position = pos,
                Velocity = Vector2.Zero,
                MassResistance = rng.Range(0.75f, 1.35f),
                RelativeMass = rng.Range(1.5f, 2.8f),
                AnchorIndex = -1,
            };
        }

        // Seed origin-cluster NutrientVesicles in [-90, 90]^2 across all 4 quadrants
        int originCluster = Math.Min(16, Math.Max(0, (count - i) / 20));
        for (int oc = 0; oc < originCluster && i < count; oc++, i++)
        {
            float sx = (oc & 1) == 0 ? 1f : -1f;
            float sy = (oc & 2) == 0 ? 1f : -1f;
            Vector2 pos = new(sx * rng.Range(12f, 90f), sy * rng.Range(12f, 90f));
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(1, i),
                Class = MatterClass.SubThreshold,
                VisualType = BioVisual.NutrientVesicle,
                Position = pos,
                Velocity = new Vector2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)),
                MassResistance = rng.Range(0.05f, 0.8f),
                RelativeMass = rng.Range(0.08f, 0.35f),
                AnchorIndex = -1,
            };
        }

        // Fill remaining slots with stratified NutrientVesicles across [-E, E]^2
        int subCount = count - i;
        int cols = (int)MathF.Ceiling(MathF.Sqrt(subCount));
        int rows = cols > 0 ? (subCount + cols - 1) / cols : 1;
        float cellW = cols > 0 ? (2f * E) / cols : 2f * E;
        float cellH = rows > 0 ? (2f * E) / rows : 2f * E;
        int subIdx = 0;

        for (; i < count; i++, subIdx++)
        {
            int col = subIdx % cols;
            int row = subIdx / cols;
            float xMin = -E + col * cellW;
            float yMin = -E + row * cellH;
            float px = Math.Clamp(xMin + rng.Range(0.05f, 0.95f) * cellW, -E, E);
            float py = Math.Clamp(yMin + rng.Range(0.05f, 0.95f) * cellH, -E, E);
            Vector2 pos = AvoidTransitLanes(new Vector2(px, py), pois, poiCount, ref rng, E);

            list[i] = new SpawnEntity
            {
                EntityId = MakeId(1, i),
                Class = MatterClass.SubThreshold,
                VisualType = BioVisual.NutrientVesicle,
                Position = pos,
                Velocity = new Vector2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)),
                MassResistance = rng.Range(0.05f, 0.8f),
                RelativeMass = rng.Range(0.08f, 0.35f),
                AnchorIndex = -1,
            };
        }

        PopulateElevationLayout(worldSeed, 1, pois, poiCount, plateaus, ref plateauCount, ramps, ref rampCount, bridges, ref bridgeCount);
        return list;
    }

    public static SpawnEntity[] GenerateTier2(ulong worldSeed, int count = DefaultCount)
    {
        var walls = new TerrainWallSegment[64];
        var zones = new EnvironmentalZone[32];
        var pois = new PointOfInterest[24];
        var plateaus = new TerrainPlateau[32];
        var ramps = new TerrainRamp[32];
        var bridges = new TerrainBridge[16];
        int wc = 0, zc = 0, pc = 0, plc = 0, rc = 0, bc = 0;
        return GenerateTier2(worldSeed, count, walls, ref wc, zones, ref zc, pois, ref pc, plateaus, ref plc, ramps, ref rc, bridges, ref bc);
    }

    private static SpawnEntity[] GenerateTier2(
        ulong worldSeed,
        int count,
        TerrainWallSegment[] walls,
        ref int wallCount,
        EnvironmentalZone[] zones,
        ref int zoneCount,
        PointOfInterest[] pois,
        ref int poiCount,
        TerrainPlateau[] plateaus,
        ref int plateauCount,
        TerrainRamp[] ramps,
        ref int rampCount,
        TerrainBridge[] bridges,
        ref int bridgeCount)
    {
        var rng = new DetRng(DetRng.Mix(worldSeed, 0xA8B15UL));
        var list = new SpawnEntity[count];
        const float E = ScaleTiers.WorldExtent;
        var map = AbyssalTrenchGenerator.Generate(worldSeed, E);

        int i = 0;

        AddPoI(pois, ref poiCount, PoIKind.CentralSingularityRift, Vector2.Zero, 180f);

        // 1. Apex Boss: Abyssal Behemoth at center
        list[i] = new SpawnEntity
        {
            EntityId = MakeId(2, i),
            Class = MatterClass.Apex,
            VisualType = AbyssalVisual.AbyssalBehemoth,
            Position = Vector2.Zero,
            Velocity = Vector2.Zero,
            MassResistance = 120f,
            RelativeMass = 80f,
            AnchorIndex = -1,
        };
        i++;

        // 2. 8 bioluminescent tentacle tethers orbiting Behemoth
        int tentacleCount = Math.Min(8, Math.Max(0, count / 15));
        for (int t = 0; t < tentacleCount && i < count; t++, i++)
        {
            float ang = t * (MathF.Tau / 8f);
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(2, i),
                Class = MatterClass.Tethered,
                VisualType = AbyssalVisual.AbyssalBehemoth,
                Position = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 85f,
                Velocity = Vector2.Zero,
                MassResistance = 16.0f,
                RelativeMass = 2.0f,
                AnchorIndex = 0,
            };
        }

        // SolidBasalt trench canyon walls (Height3D = 28f) flanking the trench spline (width = 200f in [160..240])
        for (int s = 0; s < map.SplinePointCount - 1; s++)
        {
            Vector2 p0 = map.TrenchSpline[s];
            Vector2 p1 = map.TrenchSpline[s + 1];
            Vector2 delta = p1 - p0;
            float len = delta.Length();
            if (len < 1e-4f) continue;
            Vector2 normal = new Vector2(-delta.Y, delta.X) / len;
            float halfCanyon = 100f; // width = 200
            AddWall(walls, ref wallCount, p0 + normal * halfCanyon, p1 + normal * halfCanyon, WallKind.SolidBasalt, 20f, 28f, 999f);
            AddWall(walls, ref wallCount, p0 - normal * halfCanyon, p1 - normal * halfCanyon, WallKind.SolidBasalt, 20f, 28f, 999f);
            if (s < 3)
            {
                AddPoI(pois, ref poiCount, PoIKind.PinballCanyon, (p0 + p1) * 0.5f, 200f);
            }
        }

        // 3. Coral barrier nodes along map.Barriers (DestructibleCrust coral vaults)
        int barrierBudget = count >= 1000 ? Math.Min(450, (int)(count * 0.20f)) : Math.Min(24, Math.Max(8, count / 20));
        int barrierLimit = i + barrierBudget;
        for (int b = 0; b < map.BarrierCount && i < barrierLimit && i < count; b++)
        {
            ref var barrier = ref map.Barriers[b];
            Vector2 delta = barrier.End - barrier.Start;
            float segLen = delta.Length();
            int steps = Math.Clamp((int)(segLen / 16f), 6, 18);
            int prevNode = -1;
            barrier.FirstBodyIndex = i;
            int spawned = 0;

            for (int s = 0; s < steps && i < barrierLimit && i < count; s++)
            {
                if (barrier.HasNavigableGap && s == steps / 2)
                {
                    prevNode = -1;
                    continue;
                }
                float frac = (s + 0.5f) / steps;
                Vector2 pos = Vector2.Clamp(barrier.Start + delta * frac, new Vector2(-E), new Vector2(E));
                list[i] = new SpawnEntity
                {
                    EntityId = MakeId(2, i),
                    Class = MatterClass.Tethered,
                    VisualType = AbyssalVisual.CoralMembrane,
                    Position = pos,
                    Velocity = Vector2.Zero,
                    MassResistance = rng.Range(2.5f, 4.0f),
                    RelativeMass = 0.6f,
                    AnchorIndex = prevNode,
                };
                prevNode = i;
                spawned++;
                i++;
            }
            barrier.BodyCount = spawned;
            WallKind bKind = barrier.HasNavigableGap ? WallKind.SemiPermeableGate : WallKind.DestructibleCrust;
            AddWall(walls, ref wallCount, barrier.Start, barrier.End, bKind, 14f, 22f, 30f, spawned > 0 ? barrier.FirstBodyIndex : -1, (ushort)spawned);
            if (b < 5)
            {
                AddPoI(pois, ref poiCount, PoIKind.HighDensityNursery, (barrier.Start + barrier.End) * 0.5f, 150f);
            }
            else if (b < 8)
            {
                AddPoI(pois, ref poiCount, PoIKind.GuardedCoreVault, (barrier.Start + barrier.End) * 0.5f, 150f);
            }
        }
        AddPoI(pois, ref poiCount, PoIKind.TransitLane, map.TrenchSpline[0], 220f);

        // Hydrothermal LinearCurrent plumes + outer CrushingPressure zones
        for (int v = 0; v < map.VentCount; v++)
        {
            ref readonly var vent = ref map.Vents[v];
            AddZone(zones, ref zoneCount, vent.Position, vent.PlumeDirection, vent.PlumeRadius, vent.PlumeForce, HazardZoneKind.LinearCurrent, vent.PulsePeriodTicks, vent.PhaseOffsetTicks);
        }
        AddZone(zones, ref zoneCount, new Vector2(-850f, 850f), Vector2.Zero, 260f, 25f, HazardZoneKind.CrushingPressure, 120, 0);
        AddZone(zones, ref zoneCount, new Vector2(850f, -850f), Vector2.Zero, 260f, 25f, HazardZoneKind.CrushingPressure, 120, 60);

        // 4. Vent Pyrite nuggets clustered near active chimneys
        int pyritePerVent = count >= 1000 ? 10 : 3;
        for (int v = 0; v < map.VentCount && i < count; v++)
        {
            var vent = map.Vents[v];
            for (int p = 0; p < pyritePerVent && i < count; p++, i++)
            {
                float angle = rng.Range(0f, MathF.Tau);
                float dist = rng.Range(15f, 65f);
                Vector2 pos = Vector2.Clamp(vent.Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * dist, new Vector2(-E), new Vector2(E));
                list[i] = new SpawnEntity
                {
                    EntityId = MakeId(2, i),
                    Class = MatterClass.SubThreshold,
                    VisualType = AbyssalVisual.VentPyrite,
                    Position = pos,
                    Velocity = vent.PlumeDirection * rng.Range(1f, 4f),
                    MassResistance = rng.Range(0.4f, 0.8f),
                    RelativeMass = rng.Range(1.2f, 2.0f),
                    AnchorIndex = -1,
                };
            }
        }

        // 5. Armored Isopods crawling along coral shelf zones
        int isopodCount = count >= 1000 ? 50 : Math.Min(6, count / 50);
        for (int k = 0; k < isopodCount && i < count; k++, i++)
        {
            int bIdx = rng.RangeInt(0, map.BarrierCount);
            var barrier = map.Barriers[bIdx];
            Vector2 basePos = Vector2.Lerp(barrier.Start, barrier.End, rng.NextFloat());
            Vector2 offset = new Vector2(rng.Range(-25f, 25f), rng.Range(-25f, 25f));
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(2, i),
                Class = MatterClass.Tethered,
                VisualType = AbyssalVisual.ArmoredIsopod,
                Position = Vector2.Clamp(basePos + offset, new Vector2(-E), new Vector2(E)),
                Velocity = new Vector2(rng.Range(-2f, 2f), rng.Range(-2f, 2f)),
                MassResistance = rng.Range(2.5f, 4.5f),
                RelativeMass = rng.Range(2.0f, 3.8f),
                AnchorIndex = -1,
            };
        }

        // 6. Stinging Siphonophores in open pelagic pockets
        int siphCount = count >= 1000 ? 25 : Math.Min(4, count / 70);
        for (int s = 0; s < siphCount && i < count; s++, i++)
        {
            Vector2 pos = new Vector2(rng.Range(-0.85f * E, 0.85f * E), rng.Range(-0.85f * E, 0.85f * E));
            if (pos.LengthSquared() < 250f * 250f)
            {
                pos = Vector2.Normalize(pos.LengthSquared() > 1e-4f ? pos : Vector2.UnitX) * 320f;
            }
            list[i] = new SpawnEntity
            {
                EntityId = MakeId(2, i),
                Class = MatterClass.Hazard,
                VisualType = AbyssalVisual.StingingSiphonophore,
                Position = pos,
                Velocity = new Vector2(rng.Range(-1.5f, 1.5f), rng.Range(-1.5f, 1.5f)),
                MassResistance = rng.Range(8.0f, 14.0f),
                RelativeMass = rng.Range(4.0f, 8.0f),
                AnchorIndex = -1,
            };
        }

        // 7. Remaining slots: Schooling Krill swarms along the trench spline
        int splineSegs = map.SplinePointCount - 1;
        while (i < count)
        {
            int seg = rng.RangeInt(0, splineSegs);
            Vector2 p0 = map.TrenchSpline[seg];
            Vector2 p1 = map.TrenchSpline[seg + 1];
            Vector2 tangent = p1 - p0;
            float tLen = tangent.Length();
            Vector2 tDir = tLen > 1e-4f ? tangent / tLen : Vector2.UnitX;
            Vector2 tNorm = new Vector2(-tDir.Y, tDir.X);

            float t = rng.NextFloat();
            Vector2 splinePoint = Vector2.Lerp(p0, p1, t);
            float lateral = rng.Range(-180f, 180f);
            Vector2 pos = Vector2.Clamp(splinePoint + tNorm * lateral, new Vector2(-E), new Vector2(E));

            list[i] = new SpawnEntity
            {
                EntityId = MakeId(2, i),
                Class = MatterClass.SubThreshold,
                VisualType = AbyssalVisual.SchoolingKrill,
                Position = pos,
                Velocity = tDir * rng.Range(4f, 10f) + tNorm * rng.Range(-1.5f, 1.5f),
                MassResistance = rng.Range(0.05f, 0.40f),
                RelativeMass = rng.Range(0.08f, 0.25f),
                AnchorIndex = -1,
            };
            i++;
        }

        PopulateElevationLayout(worldSeed, 2, pois, poiCount, plateaus, ref plateauCount, ramps, ref rampCount, bridges, ref bridgeCount);
        return list;
    }

    /// <summary>Order-sensitive FNV-1a style hash for determinism checks.</summary>
    public static ulong Hash(SpawnEntity[] e)
    {
        ulong h = 1469598103934665603UL;
        foreach (var s in e)
        {
            h = (h ^ s.EntityId) * 1099511628211UL;
            h = (h ^ (ulong)BitConverter.SingleToUInt32Bits(s.Position.X)) * 1099511628211UL;
            h = (h ^ (ulong)BitConverter.SingleToUInt32Bits(s.Position.Y)) * 1099511628211UL;
            h = (h ^ (ulong)BitConverter.SingleToUInt32Bits(s.RelativeMass)) * 1099511628211UL;
            h = (h ^ (ulong)s.Class) * 1099511628211UL;
        }
        return h;
    }
}
