using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Scale;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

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

        // 5. High-speed attractor impact against upward cliff triggers Wall-Splat shed/stun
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

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 30; t++)
        {
            world.Step();
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }
}
