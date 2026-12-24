using System;
using System.Collections.Generic;
using System.Numerics;
using Accretion.Core.Physics;

namespace Accretion.Core.World;

/// <summary>Quadratic spline metadata for a trabecular bridge spanning an Abyssal Chasm.</summary>
public readonly struct StadiumBridgeSpline
{
    public readonly Vector2 Start;
    public readonly Vector2 Control;
    public readonly Vector2 End;
    public readonly float HalfWidth;

    public StadiumBridgeSpline(Vector2 start, Vector2 control, Vector2 end, float halfWidth)
    {
        Start = start;
        Control = control;
        End = end;
        HalfWidth = halfWidth;
    }
}

/// <summary>
/// Deterministic Area 1 ("Microscopic Cellular Matrix") 1200 x 640 sim-unit (120m x 64m) stadium metadata.
/// </summary>
public sealed class CellularStadiumMap
{
    public readonly Vector2 HalfExtents;
    public readonly Vector2 PlayerSpawn;
    public readonly Vector2 RiftCenter;
    public readonly int EastSealWallIndex;
    public readonly uint[] AnchorEntityIds;
    public readonly Vector2[] AnchorPositions;
    public readonly uint BossEntityId;
    public readonly BiomeTopology Topology;
    public readonly StadiumBridgeSpline[] BridgeSplines;
    public bool BossAwakened;

    public CellularStadiumMap(
        Vector2 halfExtents,
        Vector2 playerSpawn,
        Vector2 riftCenter,
        int eastSealWallIndex,
        uint[] anchorEntityIds,
        Vector2[] anchorPositions,
        uint bossEntityId,
        BiomeTopology topology,
        StadiumBridgeSpline[] bridgeSplines)
    {
        HalfExtents = halfExtents;
        PlayerSpawn = playerSpawn;
        RiftCenter = riftCenter;
        EastSealWallIndex = eastSealWallIndex;
        AnchorEntityIds = anchorEntityIds;
        AnchorPositions = anchorPositions;
        BossEntityId = bossEntityId;
        Topology = topology;
        BridgeSplines = bridgeSplines;
    }
}

/// <summary>
/// Seed-deterministic generator for Area 1 Campaign Stadium (1200 x 640 sim units = 120m x 64m at 10 sim units/m).
/// </summary>
public static class CellularStadiumGenerator
{
    public static readonly Vector2 DefaultHalfExtents = new(600f, 320f);
    public static readonly Vector2 DefaultPlayerSpawn = new(-480f, 0f);
    public static readonly Vector2 DefaultBossPosition = new(440f, 0f);
    public static readonly Vector2 DefaultRiftCenter = new(480f, 0f);
    public const float EastSealX = 280f;
    public const float BossInitialResistance = 85f;
    public const float BossCleaveIntegrity = 0.45f;
    public const float BossCleaveStrain = 0.65f;
    public const byte BossCleaveMaxPlates = 2;
    public const ulong BossMinimumCombatTicks = 61;

    public static CellularStadiumMap Generate(ulong worldSeed)
    {
        var rng = new DetRng(DetRng.Mix(worldSeed, 0xA1E157ADUL));
        Vector2 half = DefaultHalfExtents;

        // 1. Build elevation topology first so entity spawns can validate walkable deck cells.
        var topo = new BiomeTopology(1, Array.Empty<SpawnEntity>());

        // 3 Abyssal Chasms (-28f) carving braided Midfield lanes (widths ~100-104f <= 140f Blink range)
        AddPlateau(topo, new Vector2(-110f, -110f), new Vector2(130f, 52f), 16f, 0f, ElevationBand.Chasm, -28f);
        AddPlateau(topo, new Vector2(-90f, 110f), new Vector2(130f, 52f), 16f, 0f, ElevationBand.Chasm, -28f);
        AddPlateau(topo, new Vector2(115f, 0f), new Vector2(50f, 210f), 16f, 0f, ElevationBand.Chasm, -28f);

        // 2 Flanking raised MidPlateau terraces (+14f) on far NW / SW perimeter with wide entry ramps
        AddPlateau(topo, new Vector2(-245f, -265f), new Vector2(65f, 36f), 12f, 0f, ElevationBand.MidPlateau, 14f);
        AddRamp(topo, new Vector2(-330f, -265f), new Vector2(-290f, -265f), 28f, ElevationBand.LowerBasin, ElevationBand.MidPlateau, 0f, 14f);
        AddPlateau(topo, new Vector2(-245f, 265f), new Vector2(65f, 36f), 12f, 0f, ElevationBand.MidPlateau, 14f);
        AddRamp(topo, new Vector2(-330f, 265f), new Vector2(-290f, 265f), 28f, ElevationBand.LowerBasin, ElevationBand.MidPlateau, 0f, 14f);

        // 5 Trabecular Bridge spans crossing the Midfield Abyssal Chasms
        var bridgeSplines = new StadiumBridgeSpline[5];
        bridgeSplines[0] = AddBridgeWithSpline(topo, new Vector2(-120f, -195f), new Vector2(-120f, -25f), 34f, ElevationBand.LowerBasin, 0f, 6f, new Vector2(-128f, -110f));
        bridgeSplines[1] = AddBridgeWithSpline(topo, new Vector2(-100f, 25f), new Vector2(-100f, 195f), 34f, ElevationBand.LowerBasin, 0f, 6f, new Vector2(-92f, 110f));
        bridgeSplines[2] = AddBridgeWithSpline(topo, new Vector2(30f, 0f), new Vector2(200f, 0f), 38f, ElevationBand.LowerBasin, 0f, 6f, new Vector2(115f, 8f));
        bridgeSplines[3] = AddBridgeWithSpline(topo, new Vector2(30f, -155f), new Vector2(200f, -155f), 32f, ElevationBand.LowerBasin, 0f, 5f, new Vector2(115f, -162f));
        bridgeSplines[4] = AddBridgeWithSpline(topo, new Vector2(30f, 155f), new Vector2(200f, 155f), 32f, ElevationBand.LowerBasin, 0f, 5f, new Vector2(115f, 162f));

        topo.Elevation.Build(
            topo.Plateaus.AsSpan(0, topo.PlateauCount),
            topo.Ramps.AsSpan(0, topo.RampCount),
            topo.Bridges.AsSpan(0, topo.BridgeCount));

        // 2. Populate entities list deterministically
        var entities = new List<SpawnEntity>(280);

        // Entity 0: Dormant MitoticLeviathan at (440, 0) in East Heart Sanctum
        uint bossEntityId = TierSpawner.MakeId(1, entities.Count);
        entities.Add(new SpawnEntity
        {
            EntityId = bossEntityId,
            Class = MatterClass.Apex,
            VisualType = BioVisual.MitoticLeviathan,
            Position = DefaultBossPosition,
            Velocity = Vector2.Zero,
            MassResistance = BossInitialResistance,
            RelativeMass = 45f,
            AnchorIndex = -1,
        });

        // Entities 1..3: 3 Bioluminescent Bio-Anchors in X in [-320, 260] (North Pocket, Center Crossroads, South Grotto)
        var anchorEntityIds = new uint[3];
        var anchorPositions = new Vector2[3];
        ReadOnlySpan<Vector2> anchorBases = stackalloc Vector2[3]
        {
            new Vector2(-35f, -230f),
            new Vector2(218f, 0f),
            new Vector2(-25f, 230f),
        };

        for (int a = 0; a < 3; a++)
        {
            Vector2 pos = new(
                Math.Clamp(anchorBases[a].X + rng.Range(-10f, 10f), -310f, 250f),
                Math.Clamp(anchorBases[a].Y + rng.Range(-10f, 10f), -280f, 280f));
            pos = EnsureWalkableDeck(topo.Elevation, pos, anchorBases[a], half);

            uint anchorId = TierSpawner.MakeId(1, entities.Count);
            anchorEntityIds[a] = anchorId;
            anchorPositions[a] = pos;
            entities.Add(new SpawnEntity
            {
                EntityId = anchorId,
                Class = MatterClass.Tethered,
                VisualType = BioVisual.BioticGenerator,
                Position = pos,
                Velocity = Vector2.Zero,
                MassResistance = 6.5f,
                RelativeMass = 6.0f,
                AnchorIndex = -1,
            });
            AddPoI(topo, PoIKind.GuardedCoreVault, pos, 95f);
        }

        // 3. Trabecular rib walls (SolidBasalt), Destructible Crystal-Membrane Gates, and East Containment Seal
        AddWall(topo, new Vector2(-320f, -305f), new Vector2(-320f, -175f), WallKind.SolidBasalt, 18f, 24f, 9999f);
        AddWall(topo, new Vector2(-320f, 175f), new Vector2(-320f, 305f), WallKind.SolidBasalt, 18f, 24f, 9999f);
        AddWall(topo, new Vector2(-150f, -305f), new Vector2(-150f, -235f), WallKind.SolidBasalt, 16f, 22f, 9999f);
        AddWall(topo, new Vector2(-150f, 235f), new Vector2(-150f, 305f), WallKind.SolidBasalt, 16f, 22f, 9999f);

        // 3 Destructible Crystal-Membrane Gates backed by chained CrystalShard tethered bodies
        AddCrystalGate(topo, entities, new Vector2(-260f, -48f), new Vector2(-260f, 48f), 26f);
        AddCrystalGate(topo, entities, new Vector2(20f, -210f), new Vector2(20f, -110f), 26f);
        AddCrystalGate(topo, entities, new Vector2(20f, 110f), new Vector2(20f, 210f), 26f);

        // East Containment Seal at X = 280f (shattered programmatically when all 3 Bio-Anchors are destroyed)
        int eastSealWallIndex = topo.WallCount;
        AddWall(topo, new Vector2(EastSealX, -half.Y), new Vector2(EastSealX, half.Y), WallKind.SolidBasalt, 18f, 26f, 9999f);

        // PoIs for West Spawn Basin and East Heart Sanctum
        AddPoI(topo, PoIKind.HighDensityNursery, DefaultPlayerSpawn, 150f);
        AddPoI(topo, PoIKind.CentralSingularityRift, DefaultRiftCenter, 130f);

        // 4. West End Zone (X in [-570, -340]) — Safe Spawn Basin: 3 scout mites + 48 crystal-nutrient clusters
        ReadOnlySpan<Vector2> scoutPositions = stackalloc Vector2[3]
        {
            new Vector2(-385f, -95f),
            new Vector2(-380f, 95f),
            new Vector2(-420f, 175f),
        };
        for (int s = 0; s < scoutPositions.Length; s++)
        {
            entities.Add(new SpawnEntity
            {
                EntityId = TierSpawner.MakeId(1, entities.Count),
                Class = MatterClass.Hazard,
                VisualType = BioVisual.CrawlingMite,
                Position = scoutPositions[s],
                Velocity = new Vector2(rng.Range(-4f, 4f), rng.Range(-4f, 4f)),
                MassResistance = 3.8f,
                InitialArmorPlates = 1,
                RelativeMass = 1.6f,
                AnchorIndex = -1,
            });
        }

        for (int k = 0; k < 48; k++)
        {
            Vector2 pos = new(rng.Range(-565f, -345f), rng.Range(-275f, 275f));
            if (Vector2.DistanceSquared(pos, DefaultPlayerSpawn) < 38f * 38f)
            {
                pos = DefaultPlayerSpawn + new Vector2(rng.Range(42f, 80f), rng.Range(-65f, 65f));
            }
            entities.Add(new SpawnEntity
            {
                EntityId = TierSpawner.MakeId(1, entities.Count),
                Class = MatterClass.SubThreshold,
                VisualType = (k % 3 == 0) ? BioVisual.NutrientVesicle : BioVisual.CrystalShard,
                Position = ClampInterior(pos, half),
                Velocity = new Vector2(rng.Range(-1.5f, 1.5f), rng.Range(-1.5f, 1.5f)),
                MassResistance = rng.Range(0.12f, 0.55f),
                RelativeMass = rng.Range(0.25f, 0.50f),
                AnchorIndex = -1,
            });
        }

        // 5. Midfield Guard Packs around the 3 Bio-Anchors (CrawlingMites on deck + FlagellateSwimmers crossing chasms)
        for (int a = 0; a < 3; a++)
        {
            Vector2 ac = anchorPositions[a];
            for (int m = 0; m < 5; m++)
            {
                float ang = m * (MathF.Tau / 5f) + rng.Range(-0.25f, 0.25f);
                Vector2 raw = ac + new Vector2(DetMath.Cos(ang), DetMath.Sin(ang)) * rng.Range(42f, 78f);
                raw = new Vector2(Math.Clamp(raw.X, -305f, 255f), Math.Clamp(raw.Y, -285f, 285f));
                Vector2 pos = EnsureWalkableDeck(topo.Elevation, raw, ac, half);
                entities.Add(new SpawnEntity
                {
                    EntityId = TierSpawner.MakeId(1, entities.Count),
                    Class = MatterClass.Hazard,
                    VisualType = BioVisual.CrawlingMite,
                    Position = pos,
                    Velocity = new Vector2(rng.Range(-6f, 6f), rng.Range(-6f, 6f)),
                    MassResistance = rng.Range(4.8f, 8.2f),
                    RelativeMass = rng.Range(3.2f, 5.8f),
                    AnchorIndex = -1,
                });
            }

            for (int sw = 0; sw < 4; sw++)
            {
                float ang = sw * (MathF.Tau / 4f) + 0.35f + rng.Range(-0.2f, 0.2f);
                Vector2 pos = ac + new Vector2(DetMath.Cos(ang), DetMath.Sin(ang)) * rng.Range(55f, 115f);
                pos = new Vector2(Math.Clamp(pos.X, -305f, 255f), Math.Clamp(pos.Y, -285f, 285f));
                entities.Add(new SpawnEntity
                {
                    EntityId = TierSpawner.MakeId(1, entities.Count),
                    Class = MatterClass.Hazard,
                    VisualType = BioVisual.FlagellateSwimmer,
                    Position = pos,
                    Velocity = new Vector2(rng.Range(-10f, 10f), rng.Range(-10f, 10f)),
                    MassResistance = rng.Range(4.0f, 7.0f),
                    RelativeMass = rng.Range(2.8f, 4.8f),
                    AnchorIndex = -1,
                });
            }
        }

        // Extra FlagellateSwimmers patrolling directly over the Midfield Abyssal Chasms
        entities.Add(new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(1, entities.Count),
            Class = MatterClass.Hazard,
            VisualType = BioVisual.FlagellateSwimmer,
            Position = new Vector2(115f, -65f),
            Velocity = new Vector2(0f, 18f),
            MassResistance = 5.2f,
            RelativeMass = 3.5f,
            AnchorIndex = -1,
        });
        entities.Add(new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(1, entities.Count),
            Class = MatterClass.Hazard,
            VisualType = BioVisual.FlagellateSwimmer,
            Position = new Vector2(115f, 65f),
            Velocity = new Vector2(0f, -18f),
            MassResistance = 5.2f,
            RelativeMass = 3.5f,
            AnchorIndex = -1,
        });

        // 12 Midfield Mitochondrion organelles for ATP speed bursts
        for (int mt = 0; mt < 12; mt++)
        {
            Vector2 raw = new(rng.Range(-290f, 250f), rng.Range(-280f, 280f));
            Vector2 pos = EnsureWalkableDeck(topo.Elevation, raw, anchorPositions[mt % 3], half);
            entities.Add(new SpawnEntity
            {
                EntityId = TierSpawner.MakeId(1, entities.Count),
                Class = MatterClass.Tethered,
                VisualType = BioVisual.Mitochondrion,
                Position = pos,
                Velocity = Vector2.Zero,
                MassResistance = rng.Range(0.85f, 1.35f),
                RelativeMass = rng.Range(1.5f, 2.4f),
                AnchorIndex = -1,
            });
        }

        // 110 Midfield CrystalShards and NutrientVesicles on walkable deck / bridges
        for (int k = 0; k < 110; k++)
        {
            Vector2 raw = new(rng.Range(-305f, 260f), rng.Range(-290f, 290f));
            Vector2 fallback = (k % 3) switch
            {
                0 => new Vector2(-120f, 0f),
                1 => new Vector2(115f, 0f),
                _ => anchorPositions[k % 3],
            };
            Vector2 pos = EnsureWalkableDeck(topo.Elevation, raw, fallback, half);
            entities.Add(new SpawnEntity
            {
                EntityId = TierSpawner.MakeId(1, entities.Count),
                Class = MatterClass.SubThreshold,
                VisualType = (k % 4 == 0) ? BioVisual.NutrientVesicle : BioVisual.CrystalShard,
                Position = pos,
                Velocity = new Vector2(rng.Range(-1.5f, 1.5f), rng.Range(-1.5f, 1.5f)),
                MassResistance = rng.Range(0.15f, 0.75f),
                RelativeMass = rng.Range(0.22f, 0.48f),
                AnchorIndex = -1,
            });
        }

        // 6. East Heart Sanctum (X in [+315, +565]) guards + ambient shards
        for (int g = 0; g < 4; g++)
        {
            float ang = g * (MathF.Tau / 4f) + 0.4f;
            Vector2 pos = DefaultBossPosition + new Vector2(DetMath.Cos(ang), DetMath.Sin(ang)) * 105f;
            pos = new Vector2(Math.Clamp(pos.X, 315f, 565f), Math.Clamp(pos.Y, -270f, 270f));
            entities.Add(new SpawnEntity
            {
                EntityId = TierSpawner.MakeId(1, entities.Count),
                Class = MatterClass.Hazard,
                VisualType = (g % 2 == 0) ? BioVisual.CrawlingMite : BioVisual.FlagellateSwimmer,
                Position = pos,
                Velocity = new Vector2(rng.Range(-6f, 6f), rng.Range(-6f, 6f)),
                MassResistance = rng.Range(6.5f, 9.5f),
                RelativeMass = rng.Range(4.0f, 6.2f),
                AnchorIndex = -1,
            });
        }

        for (int k = 0; k < 36; k++)
        {
            Vector2 pos = new(rng.Range(310f, 570f), rng.Range(-280f, 280f));
            entities.Add(new SpawnEntity
            {
                EntityId = TierSpawner.MakeId(1, entities.Count),
                Class = MatterClass.SubThreshold,
                VisualType = (k % 3 == 0) ? BioVisual.NutrientVesicle : BioVisual.CrystalShard,
                Position = pos,
                Velocity = new Vector2(rng.Range(-1.5f, 1.5f), rng.Range(-1.5f, 1.5f)),
                MassResistance = rng.Range(0.20f, 0.75f),
                RelativeMass = rng.Range(0.28f, 0.55f),
                AnchorIndex = -1,
            });
        }

        // Finalize BiomeTopology with populated entity array (copying built geometry & elevation grid)
        var finalTopo = new BiomeTopology(1, entities.ToArray())
        {
            WallCount = topo.WallCount,
            ZoneCount = topo.ZoneCount,
            PoICount = topo.PoICount,
            PlateauCount = topo.PlateauCount,
            RampCount = topo.RampCount,
            BridgeCount = topo.BridgeCount,
        };
        Array.Copy(topo.Walls, finalTopo.Walls, topo.WallCount);
        Array.Copy(topo.Zones, finalTopo.Zones, topo.ZoneCount);
        Array.Copy(topo.PoIs, finalTopo.PoIs, topo.PoICount);
        Array.Copy(topo.Plateaus, finalTopo.Plateaus, topo.PlateauCount);
        Array.Copy(topo.Ramps, finalTopo.Ramps, topo.RampCount);
        Array.Copy(topo.Bridges, finalTopo.Bridges, topo.BridgeCount);
        finalTopo.Elevation.Build(
            finalTopo.Plateaus.AsSpan(0, finalTopo.PlateauCount),
            finalTopo.Ramps.AsSpan(0, finalTopo.RampCount),
            finalTopo.Bridges.AsSpan(0, finalTopo.BridgeCount));

        return new CellularStadiumMap(
            half,
            DefaultPlayerSpawn,
            DefaultRiftCenter,
            eastSealWallIndex,
            anchorEntityIds,
            anchorPositions,
            bossEntityId,
            finalTopo,
            bridgeSplines);
    }

    private static Vector2 ClampInterior(Vector2 pos, Vector2 half) =>
        new(Math.Clamp(pos.X, -half.X + 18f, half.X - 18f), Math.Clamp(pos.Y, -half.Y + 18f, half.Y - 18f));

    private static Vector2 EnsureWalkableDeck(ElevationGrid grid, Vector2 candidate, Vector2 fallback, Vector2 half)
    {
        Vector2 p = ClampInterior(candidate, half);
        ElevationBand band = grid.GetBand(p, out CellWalkFlags flags);
        if (band != ElevationBand.Chasm && (flags & CellWalkFlags.Walkable) != 0)
            return p;
        return ClampInterior(fallback, half);
    }

    private static void AddPlateau(
        BiomeTopology topo,
        Vector2 center,
        Vector2 halfExtents,
        float cornerRadius,
        float rotationRad,
        ElevationBand band,
        float height3D)
    {
        if (topo.PlateauCount >= topo.Plateaus.Length) return;
        topo.Plateaus[topo.PlateauCount++] = new TerrainPlateau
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
        BiomeTopology topo,
        Vector2 start,
        Vector2 end,
        float halfWidth,
        ElevationBand lowBand,
        ElevationBand highBand,
        float lowHeight3D,
        float highHeight3D)
    {
        if (topo.RampCount >= topo.Ramps.Length) return;
        topo.Ramps[topo.RampCount++] = new TerrainRamp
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

    private static StadiumBridgeSpline AddBridgeWithSpline(
        BiomeTopology topo,
        Vector2 start,
        Vector2 end,
        float halfWidth,
        ElevationBand deckBand,
        float deckHeight3D,
        float archHeight3D,
        Vector2 control)
    {
        if (topo.BridgeCount < topo.Bridges.Length)
        {
            topo.Bridges[topo.BridgeCount++] = new TerrainBridge
            {
                Start = start,
                End = end,
                HalfWidth = halfWidth,
                DeckBand = deckBand,
                DeckHeight3D = deckHeight3D,
                ArchHeight3D = archHeight3D,
                Destructible = 0,
                Broken = 0,
            };
        }
        return new StadiumBridgeSpline(start, control, end, halfWidth);
    }

    private static void AddWall(
        BiomeTopology topo,
        Vector2 start,
        Vector2 end,
        WallKind kind,
        float thickness,
        float height3D,
        float breakThreshold,
        int firstBodyIdx = -1,
        ushort bodySpanCount = 0)
    {
        if (topo.WallCount >= topo.Walls.Length) return;
        topo.Walls[topo.WallCount++] = new TerrainWallSegment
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

    private static void AddCrystalGate(BiomeTopology topo, List<SpawnEntity> entities, Vector2 start, Vector2 end, float breakThreshold)
    {
        const int shardCount = 4;
        int firstIdx = entities.Count;
        int prevNode = -1;
        Vector2 delta = end - start;
        for (int s = 0; s < shardCount; s++)
        {
            float frac = (s + 0.5f) / shardCount;
            Vector2 pos = start + delta * frac;
            int idx = entities.Count;
            entities.Add(new SpawnEntity
            {
                EntityId = TierSpawner.MakeId(1, idx),
                Class = MatterClass.Tethered,
                VisualType = BioVisual.CrystalShard,
                Position = pos,
                Velocity = Vector2.Zero,
                MassResistance = 2.0f,
                RelativeMass = 0.65f,
                AnchorIndex = prevNode,
            });
            prevNode = idx;
        }
        AddWall(topo, start, end, WallKind.DestructibleCrust, 14f, 18f, breakThreshold, firstIdx, shardCount);
    }

    private static void AddPoI(BiomeTopology topo, PoIKind kind, Vector2 center, float radius)
    {
        if (topo.PoICount >= topo.PoIs.Length) return;
        topo.PoIs[topo.PoICount++] = new PointOfInterest
        {
            Kind = kind,
            Center = center,
            Radius = radius,
        };
    }
}
