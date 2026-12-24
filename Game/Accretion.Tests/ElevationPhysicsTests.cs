using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

[Collection(AllocationTestCollection.Name)]
public class ElevationPhysicsTests
{
    private static BiomeTopology CreateCustomElevationTopology()
    {
        var entities = new SpawnEntity[16];
        for (int i = 0; i < entities.Length; i++)
        {
            entities[i] = new SpawnEntity
            {
                EntityId = TierSpawner.MakeId(1, i),
                Class = MatterClass.SubThreshold,
                VisualType = BioVisual.NutrientVesicle,
                Position = new Vector2(0f, -300f),
                Velocity = Vector2.Zero,
                MassResistance = 0.2f,
                RelativeMass = 0.2f,
                AnchorIndex = -1,
            };
        }

        var topo = new BiomeTopology(1, entities);

        // 0: MidPlateau centered at (300, 0), HalfExtents = (120, 160), Height = +14f
        topo.Plateaus[topo.PlateauCount++] = new TerrainPlateau
        {
            Center = new Vector2(300f, 0f),
            HalfExtents = new Vector2(120f, 160f),
            CornerRadius = 16f,
            RotationRad = 0f,
            Band = ElevationBand.MidPlateau,
            Height3D = 14f,
        };

        // 1: HighSanctum nested at (340, 0), HalfExtents = (50, 70), Height = +28f (higher Band wins over MidPlateau)
        topo.Plateaus[topo.PlateauCount++] = new TerrainPlateau
        {
            Center = new Vector2(340f, 0f),
            HalfExtents = new Vector2(50f, 70f),
            CornerRadius = 10f,
            RotationRad = 0f,
            Band = ElevationBand.HighSanctum,
            Height3D = 28f,
        };

        // 2: Chasm centered at (-300, 0), HalfExtents = (80, 160), Height = -28f
        topo.Plateaus[topo.PlateauCount++] = new TerrainPlateau
        {
            Center = new Vector2(-300f, 0f),
            HalfExtents = new Vector2(80f, 160f),
            CornerRadius = 12f,
            RotationRad = 0f,
            Band = ElevationBand.Chasm,
            Height3D = -28f,
        };

        // Ramp connecting LowerBasin (0f) to MidPlateau (14f) along Y = 100f across X = 180f
        topo.Ramps[topo.RampCount++] = new TerrainRamp
        {
            Start = new Vector2(140f, 100f),
            End = new Vector2(220f, 100f),
            HalfWidth = 32f,
            LowBand = ElevationBand.LowerBasin,
            HighBand = ElevationBand.MidPlateau,
            LowHeight3D = 0f,
            HighHeight3D = 14f,
        };

        // Bridge spanning the Chasm along Y = 100f across X in [-410, -190]
        topo.Bridges[topo.BridgeCount++] = new TerrainBridge
        {
            Start = new Vector2(-410f, 100f),
            End = new Vector2(-190f, 100f),
            HalfWidth = 32f,
            DeckBand = ElevationBand.LowerBasin,
            DeckHeight3D = 0f,
            ArchHeight3D = 6f,
            Destructible = 0,
            Broken = 0,
        };

        topo.Elevation.Build(
            topo.Plateaus.AsSpan(0, topo.PlateauCount),
            topo.Ramps.AsSpan(0, topo.RampCount),
            topo.Bridges.AsSpan(0, topo.BridgeCount));

        return topo;
    }

    [Fact]
    public void ElevationGrid_HeightAndFlagSampling_EvaluatesBandsRampsBridgesAndCliffs()
    {
        var topo = CreateCustomElevationTopology();
        var grid = topo.Elevation;

        // Baseline LowerBasin at (0, 0)
        var basinBand = grid.GetBand(Vector2.Zero, out var basinFlags);
        Assert.Equal(ElevationBand.LowerBasin, basinBand);
        Assert.True((basinFlags & CellWalkFlags.Walkable) != 0);
        Assert.Equal(0f, grid.SampleHeight(Vector2.Zero), 2);

        // MidPlateau at (240, 0)
        var midBand = grid.GetBand(new Vector2(240f, 0f), out var midFlags);
        Assert.Equal(ElevationBand.MidPlateau, midBand);
        Assert.True((midFlags & CellWalkFlags.Walkable) != 0);
        Assert.Equal(14f, grid.SampleHeight(new Vector2(240f, 0f)), 2);

        // HighSanctum wins over MidPlateau at (340, 0)
        var highBand = grid.GetBand(new Vector2(340f, 0f), out var highFlags);
        Assert.Equal(ElevationBand.HighSanctum, highBand);
        Assert.True((highFlags & CellWalkFlags.Walkable) != 0);
        Assert.Equal(28f, grid.SampleHeight(new Vector2(340f, 0f)), 2);

        // Unbridged Chasm at (-300, -80) carves -28f ChasmVoid
        var chasmBand = grid.GetBand(new Vector2(-300f, -80f), out var chasmFlags);
        Assert.Equal(ElevationBand.Chasm, chasmBand);
        Assert.True((chasmFlags & CellWalkFlags.ChasmVoid) != 0);
        Assert.True((chasmFlags & CellWalkFlags.Walkable) == 0);
        Assert.Equal(-28f, grid.SampleHeight(new Vector2(-300f, -80f)), 2);

        // Ramp midpoint at (180, 100) interpolates height and sets Ramp | Walkable
        var _ = grid.GetBand(new Vector2(180f, 100f), out var rampFlags);
        Assert.True((rampFlags & CellWalkFlags.Ramp) != 0);
        Assert.True((rampFlags & CellWalkFlags.Walkable) != 0);
        float rampMidH = grid.SampleHeight(new Vector2(180f, 100f));
        Assert.InRange(rampMidH, 4.5f, 9.5f);

        // Bridge midpoint at (-300, 100) has Bridge | Walkable and parabolic camber ~ +6f
        var bridgeBand = grid.GetBand(new Vector2(-300f, 100f), out var bridgeFlags);
        Assert.Equal(ElevationBand.LowerBasin, bridgeBand);
        Assert.True((bridgeFlags & CellWalkFlags.Bridge) != 0);
        Assert.True((bridgeFlags & CellWalkFlags.Walkable) != 0);
        Assert.True((bridgeFlags & CellWalkFlags.ChasmVoid) == 0);
        float bridgeH = grid.SampleHeight(new Vector2(-300f, 100f));
        Assert.InRange(bridgeH, 4.5f, 6.2f);
    }

    [Fact]
    public void ElevationGrid_Traversal_AllowsRampAndBridge_BlocksCliffAndChasm_AndWallSplats()
    {
        var topo = CreateCustomElevationTopology();
        var grid = topo.Elevation;

        // 1. Direct cliff crossing at Y = -60 (from X = 170 LowerBasin to X = 195 MidPlateau) is blocked
        bool cliffOk = grid.CanTraverseStep(new Vector2(170f, -60f), new Vector2(195f, -60f), 12f, out var cliffNormal, out var clampedPos);
        Assert.False(cliffOk);
        Assert.True(cliffNormal.X < -0.5f);
        Assert.Equal(ElevationBand.LowerBasin, grid.GetBand(clampedPos, out _));

        // 2. Unbridged chasm crossing at Y = -80 (from X = -210 LowerBasin to X = -240 Chasm) is blocked
        bool chasmOk = grid.CanTraverseStep(new Vector2(-210f, -80f), new Vector2(-240f, -80f), 12f, out var chasmNormal, out _);
        Assert.False(chasmOk);
        Assert.True(chasmNormal.X > 0.5f);

        // 3. Ramp traversal at Y = 100 from X = 140 (LowerBasin) to X = 220 (MidPlateau) succeeds
        Vector2 cur = new(140f, 100f);
        for (int s = 1; s <= 8; s++)
        {
            Vector2 next = new(140f + s * 10f, 100f);
            Assert.True(grid.CanTraverseStep(cur, next, 12f, out _, out _));
            cur = next;
        }
        Assert.Equal(ElevationBand.MidPlateau, grid.GetBand(cur, out _));

        // 4. Bridge traversal at Y = 100 across the Chasm from X = -410 to X = -190 succeeds
        cur = new Vector2(-410f, 100f);
        for (int s = 1; s <= 11; s++)
        {
            Vector2 next = new(-410f + s * 20f, 100f);
            Assert.True(grid.CanTraverseStep(cur, next, 12f, out _, out _));
            cur = next;
        }

        // 5. Ordinary steering still rebounds; a genuine high-speed shove against
        // an upward cliff triggers Wall-Splat shed/stun at the new threshold.
        var world = new GravityWorld(1, 42UL, 128, 1) { Mode = IntegratorMode.Sequential };
        world.LoadTopology(topo);
        int aIdx = world.AddAttractor(new Attractor
        {
            Position = new Vector2(172f, -60f),
            Velocity = new Vector2(240f, 0f),
            PullStrength = 5000f,
            Softening = 10f,
            InfluenceRadius = 200f,
            HorizonRadius = 14f,
            PullThreshold = 2f,
            GainMultiplier = 1f,
            Log10Mass = -11.0,
        });
        double initialMass = world.Attractors[aIdx].Log10Mass;
        for (int t = 0; t < 5; t++) world.Step();
        Assert.Equal(0, world.Attractors[aIdx].WallSplatTicks);
        Assert.Equal(initialMass, world.Attractors[aIdx].Log10Mass);
        Assert.True(world.Attractors[aIdx].Velocity.X < 0f);

        world.Attractors[aIdx].Position = new Vector2(172f, -60f);
        world.Attractors[aIdx].Velocity = new Vector2(500f, 0f);
        for (int t = 0; t < 5 && world.Attractors[aIdx].WallSplatTicks == 0; t++)
        {
            world.Step();
        }
        Assert.Equal(30, world.Attractors[aIdx].WallSplatTicks);
        Assert.True(world.Attractors[aIdx].Log10Mass < initialMass);
        Assert.True(world.Attractors[aIdx].Velocity.X < 0f);

        // 6. Phase-Shear Blink across ChasmVoid onto Walkable cell with |newBand - oldBand| <= 1 succeeds
        Vector2 blinkFrom = new(-410f, -80f);
        Vector2 blinkTo = new(-190f, -80f);
        world.Attractors[aIdx].Position = blinkFrom;
        world.TranslateOrbitRingAndShearWake(aIdx, blinkFrom, blinkTo);
        Assert.Equal(blinkTo, world.Attractors[aIdx].Position);

        // Blinking into ChasmVoid or across 2 bands (LowerBasin -> HighSanctum) is rejected
        world.TranslateOrbitRingAndShearWake(aIdx, blinkTo, new Vector2(-300f, -80f));
        Assert.Equal(blinkTo, world.Attractors[aIdx].Position);
        world.TranslateOrbitRingAndShearWake(aIdx, blinkTo, new Vector2(340f, 0f));
        Assert.Equal(blinkTo, world.Attractors[aIdx].Position);
    }

    [Fact]
    public void GravityWorld_ElevationAttenuatesPull_AndGatesConsumptionByHeightDelta()
    {
        var topo = CreateCustomElevationTopology();

        // World A: Attractor and body both on LowerBasin (dh = 0)
        var worldSame = new GravityWorld(1, 99UL, 64, 1) { Mode = IntegratorMode.Sequential };
        worldSame.LoadTopology(topo);
        worldSame.BodyCount = 1;
        worldSame.Bodies[0] = new AttractableBody
        {
            Position = new Vector2(60f, 0f),
            Velocity = Vector2.Zero,
            MassResistance = 0.2f,
            Mass = 0.5f,
            Anchor = -1,
            EntityId = 1u,
            VisualType = BioVisual.NutrientVesicle,
            Class = BodyClass.Sub,
            Alive = 1,
        };
        worldSame.AddAttractor(new Attractor
        {
            Position = new Vector2(0f, 0f),
            Velocity = Vector2.Zero,
            PullStrength = 18000f,
            Softening = 12f,
            InfluenceRadius = 250f,
            HorizonRadius = 12f,
            PullThreshold = 2f,
            GainMultiplier = 1f,
            Log10Mass = -11.5,
        });

        // World B: Attractor on LowerBasin (145, 0) (0f) and body on MidPlateau (205, 0) (+14f) -> same 60f 2D distance, dh = 14f > 8f
        var worldCliff = new GravityWorld(1, 99UL, 64, 1) { Mode = IntegratorMode.Sequential };
        worldCliff.LoadTopology(topo);
        worldCliff.BodyCount = 1;
        worldCliff.Bodies[0] = new AttractableBody
        {
            Position = new Vector2(205f, 0f),
            Velocity = Vector2.Zero,
            MassResistance = 0.2f,
            Mass = 0.5f,
            Anchor = -1,
            EntityId = 1u,
            VisualType = BioVisual.NutrientVesicle,
            Class = BodyClass.Sub,
            Alive = 1,
        };
        worldCliff.AddAttractor(new Attractor
        {
            Position = new Vector2(145f, 0f),
            Velocity = Vector2.Zero,
            PullStrength = 18000f,
            Softening = 12f,
            InfluenceRadius = 250f,
            HorizonRadius = 12f,
            PullThreshold = 2f,
            GainMultiplier = 1f,
            Log10Mass = -11.5,
        });

        worldSame.Step();
        worldCliff.Step();

        // Isolate gravitational pull along -X (subtracting ambient Sub wave acceleration at each position)
        float wavePhaseSame = (1u & 0x7F) * 0.25f + (60f * 0.008f);
        float ambientVxSame = MathF.Cos(wavePhaseSame) * 55f * GravityWorld.Dt;
        float wavePhaseCliff = (1u & 0x7F) * 0.25f + (205f * 0.008f);
        float ambientVxCliff = MathF.Cos(wavePhaseCliff) * 55f * GravityWorld.Dt;

        float pullSame = -(worldSame.Bodies[0].Velocity.X - ambientVxSame);
        float pullCliff = -(worldCliff.Bodies[0].Velocity.X - ambientVxCliff);
        float expectedRatio = 1f / (1f + 0.18f * (14f - 8f) * (14f - 8f));
        Assert.InRange(pullCliff / pullSame, expectedRatio - 0.02f, expectedRatio + 0.02f);

        // Consumption gate: body within 2D HorizonRadius but dh = 14f > Max(10f, HorizonRadius * 0.65f) must NOT be consumed
        worldCliff.Attractors[0].Position = new Vector2(179f, -40f); // LowerBasin cell 75 center (0f)
        worldCliff.Attractors[0].HorizonRadius = 19f;
        worldCliff.Bodies[0].Position = new Vector2(196f, -40f);     // MidPlateau cell 76 center (+14f), 2D dist = 17f <= 19f, dh = 14f > 12.35f
        worldCliff.Bodies[0].Velocity = Vector2.Zero;
        worldCliff.Step();
        Assert.Equal((byte)1, worldCliff.Bodies[0].Alive);

        // Line-of-sight is blocked when marching across an elevated plateau higher than both endpoints + 6f
        Assert.False(worldCliff.HasLineOfSight(new Vector2(120f, 0f), new Vector2(460f, 0f)));
        Assert.True(worldCliff.HasLineOfSight(new Vector2(-50f, -200f), new Vector2(50f, -200f)));
    }

    [Fact]
    public void BallisticProjectiles_FlyOverChasmVoid_AndRicochetOffUpwardCliffs()
    {
        var topo = CreateCustomElevationTopology();
        var world = new GravityWorld(1, 123UL, 64, 1) { Mode = IntegratorMode.Sequential };
        world.LoadTopology(topo);
        world.BodyCount = 2;

        // Body 0: Ballistic launched from LowerBasin (-190, -80) flying West (-X) across unbridged Chasm (-300, -80)
        world.Bodies[0] = new AttractableBody
        {
            Position = new Vector2(-190f, -80f),
            Velocity = new Vector2(-360f, 0f),
            MassResistance = 0.2f,
            Mass = 0.5f,
            Strain = 2.0f,
            Anchor = 0,
            EntityId = 10u,
            VisualType = 9,
            Class = BodyClass.Ballistic,
            Alive = 1,
            OrbitState = 2,
        };

        // Body 1: Ballistic launched from LowerBasin (130, -60) flying East (+X) into MidPlateau (+14f > 0f + 6f)
        world.Bodies[1] = new AttractableBody
        {
            Position = new Vector2(130f, -60f),
            Velocity = new Vector2(360f, 0f),
            MassResistance = 0.2f,
            Mass = 0.5f,
            Strain = 2.0f,
            Anchor = 0,
            EntityId = 11u,
            VisualType = 9,
            Class = BodyClass.Ballistic,
            Alive = 1,
            OrbitState = 2,
        };

        bool body1Ricocheted = false;
        for (int t = 0; t < 40; t++)
        {
            world.Step();
            if (world.Bodies[1].Velocity.X < 0f)
            {
                body1Ricocheted = true;
            }
        }

        // Body 0 flew cleanly across the Chasm (-380.. -220) to the far side (X < -390) with negative X velocity intact
        Assert.Equal((byte)1, world.Bodies[0].Alive);
        Assert.True(world.Bodies[0].Position.X < -390f, $"Expected ballistic projectile to cross chasm, got X={world.Bodies[0].Position.X}");
        Assert.True(world.Bodies[0].Velocity.X < 0f);

        // Body 1 ricocheted off the upward MidPlateau cliff
        Assert.True(body1Ricocheted, "Expected ballistic projectile to ricochet off upward MidPlateau cliff");
    }

    [Fact]
    public void TierSpawner_GeneratesMultiElevationTopology_AndStepHasZeroHeapAllocations()
    {
        var topo1 = TierSpawner.GenerateTopology(777UL, 1, 240);
        var topo2 = TierSpawner.GenerateTopology(777UL, 2, 240);

        Assert.True(topo1.PlateauCount >= 6);
        Assert.InRange(topo1.RampCount, 4, 6);
        Assert.InRange(topo1.BridgeCount, 2, 3);
        Assert.True(topo2.PlateauCount >= 6);
        Assert.InRange(topo2.RampCount, 4, 6);
        Assert.InRange(topo2.BridgeCount, 2, 3);

        var world = new GravityWorld(1, 777UL, 512, 1) { Mode = IntegratorMode.Sequential };
        world.LoadTopology(topo1);
        world.AddAttractor(new Attractor
        {
            Position = Vector2.Zero,
            Velocity = new Vector2(45f, 30f),
            PullStrength = 9000f,
            Softening = 12f,
            InfluenceRadius = 220f,
            HorizonRadius = 12f,
            PullThreshold = 1.5f,
            GainMultiplier = 1f,
            Log10Mass = -11.2,
        });

        // Warmup JIT across periodic tick branches (15, 30, 90)
        for (int w = 0; w < 95; w++)
        {
            world.Step();
        }

        long before, after;
        using (AllocationMeasurementRegion.Enter())
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int t = 0; t < 30; t++)
            {
                world.Step();
            }
            after = GC.GetAllocatedBytesForCurrentThread();
        }
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void TierSpawner_Tiers3To5_GenerateBespokeMultiElevationTopologies()
    {
        var topo3 = TierSpawner.GenerateTopology(20261119UL, 3, 240);
        var topo4a = TierSpawner.GenerateTopology(20261119UL, 4, 240);
        var topo4b = TierSpawner.GenerateTopology(20261119UL, 4, 240);
        var topo5a = TierSpawner.GenerateTopology(20261119UL, 5, 240);
        var topo5b = TierSpawner.GenerateTopology(20261119UL, 5, 240);

        // Tier 3: Citadel + shelves + 4 hull breach chasms + 4 alloy bridges + 6 boarding ramps
        Assert.True(topo3.PlateauCount >= 13);
        Assert.True(topo3.RampCount >= 6);
        Assert.True(topo3.BridgeCount >= 4);

        // Tier 4: Deterministic 6 Iron Crust plateaus (with HighSanctum crowns) + 3 coronal rift chasms + 3 bridges + 9 ramps
        Assert.Equal(TierSpawner.Hash(topo4a.Entities), TierSpawner.Hash(topo4b.Entities));
        int t4Mid = 0, t4High = 0, t4Chasm = 0;
        for (int i = 0; i < topo4a.PlateauCount; i++)
        {
            if (topo4a.Plateaus[i].Band == ElevationBand.MidPlateau) t4Mid++;
            else if (topo4a.Plateaus[i].Band == ElevationBand.HighSanctum) t4High++;
            else if (topo4a.Plateaus[i].Band == ElevationBand.Chasm) t4Chasm++;
        }
        Assert.Equal(6, t4Mid);
        Assert.Equal(3, t4High);
        Assert.Equal(3, t4Chasm);
        Assert.Equal(9, topo4a.RampCount);
        Assert.Equal(3, topo4a.BridgeCount);
        topo4a.Elevation.GetBand(Vector2.Zero, out var t4OriginFlags);
        Assert.True((t4OriginFlags & CellWalkFlags.Walkable) != 0);

        // Tier 5: Deterministic Relic Fortress layout (NW HighSanctum -> Grand Staircase 55f -> Central Courtyard -> Geodesic Viaduct 38f -> NE Terrace)
        Assert.Equal(TierSpawner.Hash(topo5a.Entities), TierSpawner.Hash(topo5b.Entities));
        bool hasGrandStaircase = false;
        for (int r = 0; r < topo5a.RampCount; r++)
        {
            if (topo5a.Ramps[r].HalfWidth >= 50f &&
                topo5a.Ramps[r].LowBand == ElevationBand.MidPlateau &&
                topo5a.Ramps[r].HighBand == ElevationBand.HighSanctum)
                hasGrandStaircase = true;
        }
        Assert.True(hasGrandStaircase, "Tier 5 must include the grand carved staircase (HalfWidth >= 50f) connecting MidPlateau and HighSanctum");

        bool hasGeodesicViaduct = false;
        for (int b = 0; b < topo5a.BridgeCount; b++)
        {
            if (topo5a.Bridges[b].HalfWidth >= 35f && topo5a.Bridges[b].DeckBand == ElevationBand.MidPlateau)
                hasGeodesicViaduct = true;
        }
        Assert.True(hasGeodesicViaduct, "Tier 5 must include the central MidPlateau Geodesic Viaduct bridge (HalfWidth >= 35f)");

        // Origin (0,0) and standard spawn points (200,0)/(220,0) must remain walkable in Tier 5
        Assert.Equal(ElevationBand.MidPlateau, topo5a.Elevation.GetBand(Vector2.Zero, out var t5OriginFlags));
        Assert.True((t5OriginFlags & CellWalkFlags.Walkable) != 0);
        topo5a.Elevation.GetBand(new Vector2(200f, 0f), out var t5Spawn200Flags);
        topo5a.Elevation.GetBand(new Vector2(220f, 0f), out var t5Spawn220Flags);
        Assert.True((t5Spawn200Flags & CellWalkFlags.Walkable) != 0);
        Assert.True((t5Spawn220Flags & CellWalkFlags.Walkable) != 0);
    }

    [Fact]
    public void Tier4_SolarFlareSweep_OccludedByElevatedPlateauShadow()
    {
        var topo = CreateCustomElevationTopology();
        // Custom topology has MidPlateau (+14f) at X in [180..420], Y in [-160..160].
        // SolarFlareSweep at (0, 0) sweeps radially outward:
        // - Shadowed point (480, 0) is on LowerBasin (0f) directly behind the +14f/+28f plateau from (0,0)
        // - Exposed point (0, -480) is on LowerBasin (0f) with open LoS to (0,0)
        using var world = new GravityWorld(4, 404UL, 64, 2) { Mode = IntegratorMode.Sequential };
        world.LoadTopology(topo);
        world.WallCount = 0; // Ensure protection comes strictly from plateau elevation shadow, not walls
        world.ZoneCount = 1;
        world.Zones[0] = new EnvironmentalZone
        {
            Center = Vector2.Zero,
            Direction = Vector2.UnitX,
            Radius = 900f,
            ForceMagnitude = 55f,
            PulsePeriodTicks = 180,
            PhaseOffsetTicks = 0,
            Kind = HazardZoneKind.SolarFlareSweep,
            Band = ElevationBand.LowerBasin,
            Active = 1,
        };

        int shadowedAt = world.AddAttractor(new Attractor
        {
            Position = new Vector2(480f, 0f),
            Velocity = Vector2.Zero,
            HorizonRadius = 10f,
            InfluenceRadius = 100f,
            PullThreshold = 1f,
            Log10Mass = ScaleTiers.FloorLog10Mass(4) + 1.0,
        });
        int exposedAt = world.AddAttractor(new Attractor
        {
            Position = new Vector2(0f, -480f),
            Velocity = Vector2.Zero,
            HorizonRadius = 10f,
            InfluenceRadius = 100f,
            PullThreshold = 1f,
            Log10Mass = ScaleTiers.FloorLog10Mass(4) + 1.0,
        });

        world.BodyCount = 2;
        world.Bodies[0] = new AttractableBody
        {
            Position = new Vector2(470f, 20f),
            Velocity = Vector2.Zero,
            MassResistance = 0.2f,
            Mass = 0.5f,
            Anchor = -1,
            EntityId = 101u,
            VisualType = CosmicVisual.SolarPlasma,
            Class = BodyClass.Sub,
            Alive = 1,
        };
        world.Bodies[1] = new AttractableBody
        {
            Position = new Vector2(20f, -470f),
            Velocity = Vector2.Zero,
            MassResistance = 0.2f,
            Mass = 0.5f,
            Anchor = -1,
            EntityId = 102u,
            VisualType = CosmicVisual.SolarPlasma,
            Class = BodyClass.Sub,
            Alive = 1,
        };

        Assert.True(world.IsOccludedByElevation(Vector2.Zero, new Vector2(480f, 0f)));
        Assert.False(world.IsOccludedByElevation(Vector2.Zero, new Vector2(0f, -480f)));

        double shadowedMassBefore = world.Attractors[shadowedAt].Log10Mass;
        double exposedMassBefore = world.Attractors[exposedAt].Log10Mass;

        world.Step(); // Tick 0 fires SolarFlareSweep

        // Shadowed attractor and body are shielded by the elevated plateau
        Assert.Equal(0f, world.Attractors[shadowedAt].Velocity.X, 3);
        Assert.Equal(shadowedMassBefore, world.Attractors[shadowedAt].Log10Mass, 6);
        Assert.True(world.Bodies[0].Velocity.X < 10f);

        // Exposed attractor and body are pushed outward and attractor sheds mass
        Assert.True(world.Attractors[exposedAt].Velocity.Y < -100f, $"Expected exposed attractor pushed along -Y, got {world.Attractors[exposedAt].Velocity.Y}");
        Assert.True(world.Attractors[exposedAt].Log10Mass < exposedMassBefore);
        Assert.True(world.Bodies[1].Velocity.Y < -100f, $"Expected exposed body pushed along -Y, got {world.Bodies[1].Velocity.Y}");
    }

    [Fact]
    public void RivalBrain_CrossElevationTarget_RoutesViaRampAndAvoidsCliffs_ZeroAlloc()
    {
        var topo = CreateCustomElevationTopology();
        var arena = new Arena(2, 505UL, 64, IntegratorMode.Sequential);
        arena.World.LoadTopology(topo);

        // Rival (larger) on LowerBasin at (155, -20), prey (smaller) on MidPlateau at (240, -20).
        // Direct line East (+X) hits the sheer MidPlateau cliff; ramp entry is South-East at (140, 100).
        var rival = new Singularity(0, Archetype.SchwarzschildMaw, true, 505UL)
        {
            TierIndex = 2,
            Log10Mass = ScaleTiers.FloorLog10Mass(2) + 1.5,
        };
        var prey = new Singularity(1, Archetype.SchwarzschildMaw, false, 506UL)
        {
            TierIndex = 2,
            Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.2,
        };
        int rIdx = arena.Join(rival, new Vector2(155f, -20f));
        arena.Join(prey, new Vector2(240f, -20f));
        var brain = new RivalBrain(rival, 505UL);

        var cmd = brain.Decide(arena, rIdx);
        Assert.Equal(RivalBrain.Mode.Hunt, brain.Current);
        // Must steer South (+Y) toward the ramp entry (140, 100) rather than pushing straight East (+X) into the sheer cliff
        Assert.True(cmd.Move.Y > 0.65f, $"Expected RivalBrain to steer toward ramp entry (+Y), got Move={cmd.Move}");

        // Zero-allocation check across 60 Decide() calls
        for (int w = 0; w < 10; w++) brain.Decide(arena, rIdx);
        long before, after;
        using (AllocationMeasurementRegion.Enter())
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int t = 0; t < 60; t++)
            {
                brain.Decide(arena, rIdx);
            }
            after = GC.GetAllocatedBytesForCurrentThread();
        }
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void RivalBrain_ChasmTarget_AvoidsVoidAndRoutesViaBridge()
    {
        var topo = CreateCustomElevationTopology();
        var arena = new Arena(2, 606UL, 64, IntegratorMode.Sequential);
        arena.World.LoadTopology(topo);

        // Rival on LowerBasin East of the chasm at (-195, -40), prey on LowerBasin West of the chasm at (-420, -40).
        // Direct line West (-X) crosses ChasmVoid; unbroken bridge entry is South at (-190, 100).
        var rival = new Singularity(0, Archetype.SchwarzschildMaw, true, 606UL)
        {
            TierIndex = 2,
            Log10Mass = ScaleTiers.FloorLog10Mass(2) + 1.5,
        };
        var prey = new Singularity(1, Archetype.SchwarzschildMaw, false, 607UL)
        {
            TierIndex = 2,
            Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.2,
        };
        int rIdx = arena.Join(rival, new Vector2(-195f, -40f));
        arena.Join(prey, new Vector2(-420f, -40f));
        var brain = new RivalBrain(rival, 606UL);

        var cmd = brain.Decide(arena, rIdx);
        Assert.Equal(RivalBrain.Mode.Hunt, brain.Current);
        // Must steer South (+Y) toward the bridge entry (-190, 100) instead of walking West (-X) into ChasmVoid
        Assert.True(cmd.Move.Y > 0.65f, $"Expected RivalBrain to steer toward bridge entry (+Y), got Move={cmd.Move}");
        Assert.True(cmd.Move.X > -0.4f, $"Expected RivalBrain to avoid walking straight into chasm (-X), got Move={cmd.Move}");
    }
}
