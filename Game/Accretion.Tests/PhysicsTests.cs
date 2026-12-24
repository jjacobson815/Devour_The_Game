using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

[Collection(AllocationTestCollection.Name)]
public class PhysicsTests
{
    public static Attractor Player(Vector2 pos) => new()
    {
        Position = pos, PullStrength = 40000f, Softening = 8f, InfluenceRadius = 300f, HorizonRadius = 6f,
        Spin = 25f, PullThreshold = 3f, ShedResist = 0f, GainMultiplier = 1f, Log10Mass = -14.0,
    };

    public static GravityWorld Make(ulong seed, IntegratorMode mode, int tier = 1)
    {
        var w = new GravityWorld(tier, seed) { Mode = mode };
        w.LoadSpawn(TierSpawner.Generate(seed, tier));
        w.AddAttractor(Player(Vector2.Zero));
        return w;
    }

    [Fact]
    public void Matter_Is_Pulled_In_And_Consumed_Gaining_Mass_And_Essence()
    {
        var w = Make(7, IntegratorMode.Sequential);
        int before = w.AliveCount();
        for (int i = 0; i < 600; i++) w.Step();
        Assert.True(w.AliveCount() < before);
        Assert.True(w.Attractors[0].Log10Mass > -14.0);
        Assert.True(w.Attractors[0].DarkEssence > 0);
    }

    [Fact]
    public void Simulation_Is_Deterministic_And_Mode_Independent()
    {
        ulong h0 = 0;
        foreach (var mode in new[] { IntegratorMode.Sequential, IntegratorMode.ParallelFor, IntegratorMode.Pooled })
        {
            var w = Make(99, mode);
            for (int i = 0; i < 300; i++) w.Step();
            ulong h = w.StateHash();
            if (h0 == 0) h0 = h; else Assert.Equal(h0, h);
        }
        var again = Make(99, IntegratorMode.Sequential);
        for (int i = 0; i < 300; i++) again.Step();
        Assert.Equal(h0, again.StateHash());
    }

    [Fact]
    public void Consumption_Order_Is_Ascending_Body_Index_Per_Tick()
    {
        var w = Make(5, IntegratorMode.Sequential);
        for (int t = 0; t < 400; t++)
        {
            w.Step();
            int last = -1;
            for (int e = 0; e < w.EventCount; e++)
            {
                if (w.Events[e].Kind != PhysEventKind.Consumed) continue;
                Assert.True(w.Events[e].BodyIndex > last || w.Events[e].AttractorIndex > 0);
                last = w.Events[e].BodyIndex;
            }
        }
    }

    [Fact]
    public void Hazard_Contact_Sheds_Mass_And_Spawns_Debris()
    {
        var w = new GravityWorld(1, 1);
        var hz = new SpawnEntity { EntityId = 1, Class = MatterClass.Hazard, Position = new Vector2(10, 0), MassResistance = 20, RelativeMass = 10, AnchorIndex = -1 };
        w.LoadSpawn(new[] { hz });
        w.Mode = IntegratorMode.Sequential;
        w.AddAttractor(Player(Vector2.Zero));
        double m0 = w.Attractors[0].Log10Mass;
        w.Step();
        Assert.True(w.Attractors[0].Log10Mass < m0);
        Assert.True(w.BodyCount > 1);
        Assert.Contains(Enumerable.Range(0, w.EventCount), i => w.Events[i].Kind == PhysEventKind.ShedHit);
        // invulnerability prevents instant double hit
        double m1 = w.Attractors[0].Log10Mass;
        w.Attractors[0].Position = new Vector2(10, 0);
        w.Step();
        Assert.DoesNotContain(Enumerable.Range(0, w.EventCount), i => w.Events[i].Kind == PhysEventKind.ShedHit);
    }

    [Fact]
    public void Step_Time_Under_1_5ms_For_2500_Bodies()
    {
        var w = Make(1234, IntegratorMode.Pooled);
        for (int i = 0; i < 120; i++) w.Step(); // warm up JIT
        var times = new double[300];
        for (int i = 0; i < times.Length; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            w.Step();
            times[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }
        Array.Sort(times);
        double median = times[times.Length / 2];
        Assert.True(median < 1.5, $"median step {median:F3} ms");
    }

    [Fact]
    public void Step_Allocates_Zero_Bytes_Per_Frame()
    {
        foreach (var mode in new[] { IntegratorMode.Sequential, IntegratorMode.Pooled })
        {
            var w = Make(77, mode);
            for (int i = 0; i < 120; i++) w.Step();
            long a0, a1;
            using (AllocationMeasurementRegion.Enter())
            {
                a0 = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 300; i++) w.Step();
                a1 = GC.GetAllocatedBytesForCurrentThread();
            }
            Assert.Equal(0, a1 - a0);
        }
    }

    [Fact]
    public void SimHost_MultiTier_Step_Allocates_Zero_Bytes_And_Meets_Frame_Budget()
    {
        var host = new Accretion.Core.Sim.SimHost(2026, 2500) { Mode = IntegratorMode.Pooled };
        host.AddSingularity(Accretion.Core.Rpg.Archetype.SchwarzschildMaw, false, 1, Vector2.Zero);
        host.AddSingularity(Accretion.Core.Rpg.Archetype.KerrVortex, true, 1, new Vector2(600, 0));
        host.AddSingularity(Accretion.Core.Rpg.Archetype.QuasarEngine, true, 2, new Vector2(0, 600));
        host.AddSingularity(Accretion.Core.Rpg.Archetype.SchwarzschildMaw, true, 3, new Vector2(-600, 0));

        for (int i = 0; i < 60; i++) host.Step();

        var times = new double[180];
        long a0, a1;
        using (AllocationMeasurementRegion.Enter())
        {
            a0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times.Length; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                host.Step();
                times[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
            }
            a1 = GC.GetAllocatedBytesForCurrentThread();
        }

        Assert.Equal(0, a1 - a0);
        Array.Sort(times);
        double median = times[times.Length / 2];
        Assert.True(median < 4.5, $"median multi-tier step {median:F3} ms");
    }

    [Fact]
    public void Tethered_Matter_Tracks_Moving_Anchor_Until_Broken_Emitting_TetherBroken()
    {
        using var w = new GravityWorld(1, 42);
        w.Mode = IntegratorMode.Sequential;
        var anchor = new SpawnEntity
        {
            EntityId = 1, Class = MatterClass.Hazard, Position = new Vector2(0, 0), Velocity = new Vector2(100, 0),
            MassResistance = 20f, RelativeMass = 10f, AnchorIndex = -1
        };
        var tethered = new SpawnEntity
        {
            EntityId = 2, Class = MatterClass.Tethered, Position = new Vector2(20, 0), Velocity = Vector2.Zero,
            MassResistance = 1.0f, RelativeMass = 1f, AnchorIndex = 0
        };
        w.LoadSpawn(new[] { anchor, tethered });
        Vector2 initialTetherPos = w.Bodies[1].Position;

        // Step 1: No attractor - tethered body tracks moving hazard anchor
        w.Step();
        Assert.True(w.Bodies[1].Position.X > initialTetherPos.X, "Tethered body moved with anchor");
        Assert.Equal(BodyClass.Tethered, w.Bodies[1].Class);

        // Step 2: Add strong attractor to exert high pull strain and break tether
        var att = Player(new Vector2(30, 0));
        att.PullStrength = 500000f;
        att.PullThreshold = 10f;
        w.AddAttractor(att);

        bool broke = false;
        for (int i = 0; i < 60; i++)
        {
            w.Step();
            for (int e = 0; e < w.EventCount; e++)
            {
                if (w.Events[e].Kind == PhysEventKind.TetherBroken)
                {
                    broke = true;
                    break;
                }
            }
            if (broke) break;
        }

        Assert.True(broke, "TetherBroken event emitted");
        Assert.Equal(BodyClass.Sub, w.Bodies[1].Class);
    }

    [Fact]
    public void KerrVortex_Passively_Consumes_Orbiting_SubThreshold_Matter_Without_Skills()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, 42);
        s.RecomputeStats();
        Assert.True(s.Stats.Spin >= 32f, $"Expected Spin >= 32f, got {s.Stats.Spin}");

        using var w = new GravityWorld(1, 42);
        w.Mode = IntegratorMode.Sequential;
        var att = new Attractor();
        s.ToAttractor(ref att);
        att.Position = Vector2.Zero;
        w.AddAttractor(att);

        // Spawn SubThreshold pellets placed at distances 10..80 with initial tangential velocity
        var spawnList = new List<SpawnEntity>();
        float[] distances = { 10f, 15f, 25f, 35f, 50f, 65f, 80f };
        for (int i = 0; i < distances.Length; i++)
        {
            float dist = distances[i];
            float ang = i * (MathF.Tau / distances.Length);
            var pos = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist;
            // Tangential velocity around the singularity (positive spin direction)
            var tanDir = new Vector2(-MathF.Sin(ang), MathF.Cos(ang));
            var vel = tanDir * 60f;

            spawnList.Add(new SpawnEntity
            {
                EntityId = (uint)(i + 1),
                Class = MatterClass.SubThreshold,
                Position = pos,
                Velocity = vel,
                MassResistance = 0.5f,
                RelativeMass = 1.0f,
                AnchorIndex = -1
            });
        }

        w.LoadSpawn(spawnList.ToArray());
        int initialCount = w.AliveCount();
        Assert.Equal(distances.Length, initialCount);

        // Step for 90 ticks (1.5 seconds at 60 Hz) without any skills
        for (int tick = 0; tick < 90; tick++)
        {
            w.Step();
        }

        // Assert that pellets spiraled inward and were consumed rather than trapped in orbit
        int consumed = initialCount - w.AliveCount();
        Assert.True(consumed > 0, "Pellets must be consumed rather than trapped in orbit.");
        Assert.True(consumed >= 4, $"Expected at least 4 pellets consumed within 90 ticks, but got {consumed}.");
    }

    [Fact]
    public void Consume_AppliesTierTapering_HigherTiersGainLessPerParticle()
    {
        double GainForTier(int tier)
        {
            using var w = new GravityWorld(tier, 77) { Mode = IntegratorMode.Sequential };
            var entity = new SpawnEntity
            {
                EntityId = 1,
                Class = MatterClass.SubThreshold,
                Position = Vector2.Zero,
                Velocity = Vector2.Zero,
                MassResistance = 0.5f,
                RelativeMass = 1.0f,
                AnchorIndex = -1
            };
            w.LoadSpawn(new[] { entity });
            var at = Player(Vector2.Zero);
            at.Log10Mass = Accretion.Core.Scale.ScaleTiers.FloorLog10Mass(tier);
            w.AddAttractor(at);
            double m0 = w.Attractors[0].Log10Mass;
            w.Step();
            return w.Attractors[0].Log10Mass - m0;
        }

        double g1 = GainForTier(1);
        double g3 = GainForTier(3);
        double g5 = GainForTier(5);

        Assert.True(g1 > g3 && g3 > g5, $"Expected tier tapering g1 ({g1}) > g3 ({g3}) > g5 ({g5})");
        Assert.Equal(g1 / (1.0 + 0.22 * 2), g3, 1e-6);
        Assert.Equal(g1 / (1.0 + 0.22 * 4), g5, 1e-6);
    }

    [Fact]
    public void LipidMembrane_Rupture_Cascades_Weakening_And_Strain_To_Neighbors()
    {
        using var w = new GravityWorld(1, 101, capacity: 32) { Mode = IntegratorMode.Sequential };
        var nodes = new[]
        {
            new SpawnEntity { EntityId = 1, Class = MatterClass.Tethered, VisualType = BioVisual.LipidMembrane, Position = new Vector2(-80f, 0f), MassResistance = 4.0f, RelativeMass = 0.45f, AnchorIndex = -1 },
            new SpawnEntity { EntityId = 2, Class = MatterClass.Tethered, VisualType = BioVisual.LipidMembrane, Position = new Vector2(0f, 0f), MassResistance = 4.0f, RelativeMass = 0.45f, AnchorIndex = 0 },
            new SpawnEntity { EntityId = 3, Class = MatterClass.Tethered, VisualType = BioVisual.LipidMembrane, Position = new Vector2(80f, 0f), MassResistance = 4.0f, RelativeMass = 0.45f, AnchorIndex = 1 },
        };
        w.LoadSpawn(nodes);

        var att = Player(new Vector2(0f, 15f));
        att.InfluenceRadius = 40f; // Only pulls center node at (0,0)
        att.PullStrength = 600000f;
        att.PullThreshold = 5.0f;
        w.AddAttractor(att);

        bool centerBroke = false;
        for (int t = 0; t < 30; t++)
        {
            w.Step();
            for (int e = 0; e < w.EventCount; e++)
            {
                if (w.Events[e].Kind == PhysEventKind.TetherBroken && w.Events[e].BodyIndex == 1)
                {
                    centerBroke = true;
                    break;
                }
            }
            if (centerBroke) break;
        }

        Assert.True(centerBroke);
        Assert.Equal(4.0f * 0.55f, w.Bodies[0].MassResistance, 1e-4f);
        Assert.Equal(4.0f * 0.55f, w.Bodies[2].MassResistance, 1e-4f);
        Assert.True(w.Bodies[0].Strain > 0f);
        Assert.True(w.Bodies[2].Strain > 0f);
    }

    [Fact]
    public void MitoticLeviathan_Cleaves_Into_Twin_Daughters_With_Zero_Allocations()
    {
        using var w = new GravityWorld(1, 202, capacity: 16) { Mode = IntegratorMode.Sequential };
        var leviathan = new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(1, 0),
            Class = MatterClass.Apex,
            VisualType = BioVisual.MitoticLeviathan,
            Position = Vector2.Zero,
            Velocity = Vector2.Zero,
            MassResistance = 85f,
            RelativeMass = 50f,
            AnchorIndex = -1,
        };
        w.LoadSpawn(new[] { leviathan });

        var att = Player(new Vector2(60f, 0f));
        att.InfluenceRadius = 200f;
        att.PullThreshold = 85f;
        w.AddAttractor(att);

        using (var warm = new GravityWorld(1, 202, capacity: 16) { Mode = IntegratorMode.Sequential })
        {
            warm.LoadSpawn(new[] { leviathan });
            warm.AddAttractor(att);
            for (int t = 0; t < 120 && warm.Bodies[0].VisualType != BioVisual.MitoticDaughter; t++)
                warm.Step();
        }

        w.Step(); // warm up

        long allocBefore, allocAfter;
        bool cleaved;
        using (AllocationMeasurementRegion.Enter())
        {
            allocBefore = GC.GetAllocatedBytesForCurrentThread();
            cleaved = false;
            for (int t = 0; t < 120; t++)
            {
                w.Step();
                if (w.Bodies[0].VisualType == BioVisual.MitoticDaughter)
                {
                    cleaved = true;
                    break;
                }
            }
            allocAfter = GC.GetAllocatedBytesForCurrentThread();
        }

        Assert.True(cleaved, "Leviathan should cleave into twin daughters at >= 50% strain");
        Assert.Equal(0, allocAfter - allocBefore);
        Assert.Equal(2, w.BodyCount);
        Assert.Equal(BioVisual.MitoticDaughter, w.Bodies[0].VisualType);
        Assert.Equal(BioVisual.MitoticDaughter, w.Bodies[1].VisualType);
        Assert.Equal(25f, w.Bodies[0].Mass);
        Assert.Equal(25f, w.Bodies[1].Mass);
        Assert.Equal(42f, w.Bodies[0].MassResistance);
        Assert.Equal(42f, w.Bodies[1].MassResistance);
        Assert.Equal(0, w.Bodies[1].Anchor);

        Vector2 posA0 = w.Bodies[0].Position;
        Vector2 posB0 = w.Bodies[1].Position;
        Assert.Equal(-28f, posA0.X, 1e-3f);
        Assert.Equal(28f, posB0.X, 1e-3f);

        // Step further to verify orbital rotation around shared midpoint
        for (int t = 0; t < 30; t++) w.Step();
        Assert.NotEqual(posA0, w.Bodies[0].Position);
        Assert.NotEqual(posB0, w.Bodies[1].Position);
    }

    [Fact]
    public void AllFiveTiers_SpawnDeterministicWallsZonesAndPoIs_ZeroAllocStep()
    {
        const ulong seed = 20261114UL;
        for (int tier = 1; tier <= 5; tier++)
        {
            var topoA = TierSpawner.GenerateTopology(seed, tier);
            var topoB = TierSpawner.GenerateTopology(seed, tier);

            Assert.Equal(TierSpawner.StructuredTopologyCount, topoA.Entities.Length);
            Assert.Equal(TierSpawner.Hash(topoA.Entities), TierSpawner.Hash(topoB.Entities));
            Assert.True(topoA.WallCount > 0, $"Tier {tier} should spawn walls");
            Assert.True(topoA.ZoneCount > 0, $"Tier {tier} should spawn zones");
            Assert.True(topoA.PoICount >= 6, $"Tier {tier} should spawn PoIs");

            int nurseries = 0, vaults = 0, rifts = 0;
            for (int p = 0; p < topoA.PoICount; p++)
            {
                if (topoA.PoIs[p].Kind == PoIKind.HighDensityNursery) nurseries++;
                else if (topoA.PoIs[p].Kind == PoIKind.GuardedCoreVault) vaults++;
                else if (topoA.PoIs[p].Kind == PoIKind.CentralSingularityRift) rifts++;
            }
            Assert.True(nurseries >= 4, $"Tier {tier} expected >= 4 nurseries, got {nurseries}");
            Assert.True(vaults >= 2, $"Tier {tier} expected >= 2 vaults, got {vaults}");
            Assert.Equal(1, rifts);

            if (tier == 2)
            {
                bool hasTrenchBasalt = false;
                for (int wIdx = 0; wIdx < topoA.WallCount; wIdx++)
                {
                    if (topoA.Walls[wIdx].Kind == WallKind.SolidBasalt && MathF.Abs(topoA.Walls[wIdx].Height3D - 28f) < 1e-3f)
                        hasTrenchBasalt = true;
                }
                Assert.True(hasTrenchBasalt, "Tier 2 should spawn SolidBasalt trench walls with Height3D = 28f");
            }

            var arena = new Arena(tier, seed, TierSpawner.StructuredTopologyCount, IntegratorMode.Sequential);
            var player = new Singularity(0, Archetype.SchwarzschildMaw, false, seed)
            {
                TierIndex = tier,
                Log10Mass = Accretion.Core.Scale.ScaleTiers.FloorLog10Mass(tier) + 0.5,
            };
            arena.Join(player, new Vector2(220f, 0f));

            // Warm up JIT
            for (int i = 0; i < 30; i++) arena.Step();

            long alloc0, alloc1;
            using (AllocationMeasurementRegion.Enter())
            {
                alloc0 = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 120; i++) arena.Step();
                alloc1 = GC.GetAllocatedBytesForCurrentThread();
            }
            Assert.Equal(0, alloc1 - alloc0);
        }
    }

    [Fact]
    public void BallisticProjectile_RicochetsOffSolidWall_AndShattersDestructibleCrust()
    {
        using var w = new GravityWorld(3, 777UL, capacity: 32) { Mode = IntegratorMode.Sequential };
        var tetheredCrust = new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(3, 0),
            Class = MatterClass.Tethered,
            VisualType = CosmicVisual.TectonicPlate,
            Position = new Vector2(0f, 100f),
            Velocity = Vector2.Zero,
            MassResistance = 3.0f,
            RelativeMass = 0.6f,
            AnchorIndex = -1,
        };
        var proj1 = new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(3, 1),
            Class = MatterClass.SubThreshold,
            Position = new Vector2(-50f, 0f),
            Velocity = new Vector2(600f, 0f),
            MassResistance = 0.2f,
            RelativeMass = 1.5f,
            AnchorIndex = 0,
        };
        var proj2 = new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(3, 2),
            Class = MatterClass.SubThreshold,
            Position = new Vector2(0f, 50f),
            Velocity = new Vector2(0f, 600f),
            MassResistance = 0.2f,
            RelativeMass = 3.0f,
            AnchorIndex = 0,
        };
        w.LoadSpawn(new[] { tetheredCrust, proj1, proj2 });
        w.AddAttractor(Player(new Vector2(-400f, -400f)));

        // Configure proj1 and proj2 as Ballistic projectiles
        w.Bodies[1].Class = BodyClass.Ballistic;
        w.Bodies[1].OrbitState = 2;
        w.Bodies[1].Strain = 2.0f;

        w.Bodies[2].Class = BodyClass.Ballistic;
        w.Bodies[2].OrbitState = 2;
        w.Bodies[2].Strain = 2.0f;

        // Wall 0: Vertical ReflectiveCrystal at X = 0 (blocks proj1 moving +X)
        w.Walls[0] = new TerrainWallSegment
        {
            Start = new Vector2(0f, -60f),
            End = new Vector2(0f, 30f),
            Thickness = 16f,
            Height3D = 20f,
            Strain = 0f,
            BreakThreshold = 999f,
            FirstBodyIndex = -1,
            BodySpanCount = 0,
            Kind = WallKind.ReflectiveCrystal,
            Broken = 0,
        };
        // Wall 1: Horizontal DestructibleCrust at Y = 100 (hit by proj2 with mass 3.0 -> +36 strain >= 30 threshold)
        w.Walls[1] = new TerrainWallSegment
        {
            Start = new Vector2(-60f, 100f),
            End = new Vector2(60f, 100f),
            Thickness = 16f,
            Height3D = 20f,
            Strain = 0f,
            BreakThreshold = 30f,
            FirstBodyIndex = 0,
            BodySpanCount = 1,
            Kind = WallKind.DestructibleCrust,
            Broken = 0,
        };
        w.WallCount = 2;

        bool ricocheted = false;
        bool shatteredEvent = false;
        for (int t = 0; t < 15; t++)
        {
            w.Step();
            if (w.Bodies[1].Alive != 0 && w.Bodies[1].Velocity.X < -100f)
                ricocheted = true;
            for (int e = 0; e < w.EventCount; e++)
            {
                if (w.Events[e].Kind == PhysEventKind.WallShattered)
                    shatteredEvent = true;
            }
        }

        Assert.True(ricocheted, "Ballistic projectile should reflect elastically off ReflectiveCrystal/SolidBasalt wall");
        Assert.True(shatteredEvent, "Ballistic projectile should shatter DestructibleCrust wall and emit WallShattered");
        Assert.Equal(1, w.Walls[1].Broken);
        Assert.Equal(BodyClass.Sub, w.Bodies[0].Class);
    }

    [Fact]
    public void SolarFlareSweep_BlockedByPlanetaryCoreShadow()
    {
        using var w = new GravityWorld(4, 888UL, capacity: 32) { Mode = IntegratorMode.Sequential };
        var bodyShadowed = new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(4, 0),
            Class = MatterClass.SubThreshold,
            Position = new Vector2(300f, 0f),
            Velocity = Vector2.Zero,
            MassResistance = 0.5f,
            RelativeMass = 1.0f,
            AnchorIndex = -1,
        };
        var bodyExposed = new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(4, 1),
            Class = MatterClass.SubThreshold,
            Position = new Vector2(-300f, 0f),
            Velocity = Vector2.Zero,
            MassResistance = 0.5f,
            RelativeMass = 1.0f,
            AnchorIndex = -1,
        };
        w.LoadSpawn(new[] { bodyShadowed, bodyExposed });

        // Attractor 0: Behind SolidBasalt planetary core wall at X = +150
        var atShadowed = Player(new Vector2(350f, 0f));
        atShadowed.PullStrength = 0f;
        atShadowed.InfluenceRadius = 10f;
        atShadowed.Log10Mass = Accretion.Core.Scale.ScaleTiers.FloorLog10Mass(4) + 2.0;
        w.AddAttractor(atShadowed);

        // Attractor 1: Exposed on -X side with no wall blocking line of sight from (0, 0)
        var atExposed = Player(new Vector2(-350f, 0f));
        atExposed.PullStrength = 0f;
        atExposed.InfluenceRadius = 10f;
        atExposed.Log10Mass = Accretion.Core.Scale.ScaleTiers.FloorLog10Mass(4) + 2.0;
        w.AddAttractor(atExposed);

        // SolidBasalt planetary iron core wall at X = 150, Y in [-100, 100]
        w.Walls[0] = new TerrainWallSegment
        {
            Start = new Vector2(150f, -100f),
            End = new Vector2(150f, 100f),
            Thickness = 24f,
            Height3D = 30f,
            Strain = 0f,
            BreakThreshold = 999f,
            FirstBodyIndex = -1,
            BodySpanCount = 0,
            Kind = WallKind.SolidBasalt,
            Broken = 0,
        };
        w.WallCount = 1;

        // SolarFlareSweep zone centered at (0, 0) firing on tick 0
        w.Zones[0] = new EnvironmentalZone
        {
            Center = Vector2.Zero,
            Direction = Vector2.UnitX,
            Radius = 1000f,
            ForceMagnitude = 60f,
            PulsePeriodTicks = 10,
            PhaseOffsetTicks = 0,
            Kind = HazardZoneKind.SolarFlareSweep,
            Active = 1,
        };
        w.ZoneCount = 1;

        Assert.False(w.HasLineOfSight(Vector2.Zero, new Vector2(350f, 0f)));
        Assert.True(w.HasLineOfSight(Vector2.Zero, new Vector2(-350f, 0f)));

        double shadowMassBefore = w.Attractors[0].Log10Mass;
        double exposedMassBefore = w.Attractors[1].Log10Mass;

        w.Step();

        // Shadowed attractor & body are protected from the SolarFlareSweep wave
        Assert.Equal(shadowMassBefore, w.Attractors[0].Log10Mass, 1e-6);
        Assert.True(w.Attractors[0].Velocity.Length() < 1f);

        // Exposed attractor & body are pushed outward and stripped of mass
        Assert.True(w.Attractors[1].Log10Mass < exposedMassBefore);
        Assert.True(w.Attractors[1].Velocity.X < -50f);
        Assert.True(w.Bodies[1].Velocity.X < -50f);

        // Segment passing through StealthPocket interior is occluded even when both endpoints are outside
        w.Zones[1] = new EnvironmentalZone
        {
            Center = new Vector2(0f, -250f),
            Direction = Vector2.Zero,
            Radius = 40f,
            ForceMagnitude = 0f,
            PulsePeriodTicks = 1,
            PhaseOffsetTicks = 0,
            Kind = HazardZoneKind.StealthPocket,
            Active = 1,
        };
        w.ZoneCount = 2;
        Assert.False(w.HasLineOfSight(new Vector2(-100f, -250f), new Vector2(100f, -250f)));
        Assert.True(w.HasLineOfSight(new Vector2(-100f, -350f), new Vector2(100f, -350f)));
    }

    [Fact]
    public void Tier2_Arena_NoDoubleVentForce_And_ShatteredCoralBarrierAllowsPassage()
    {
        const ulong seed = 12345UL;
        var arena = new Arena(2, seed, TierSpawner.StructuredTopologyCount, IntegratorMode.Sequential);
        Assert.NotNull(arena.World.Topology);
        Assert.NotNull(arena.World.AbyssalMap);
        Assert.True(arena.World.AbyssalMap!.VentCount > 0);

        // Compare vent force against a Topology-only GravityWorld to ensure vents are not applied twice
        var vent = arena.World.AbyssalMap.Vents[0];
        Vector2 testPos = vent.Position + new Vector2(10f, 0f);

        using var topoOnly = new GravityWorld(2, seed, capacity: 1600) { Mode = IntegratorMode.Sequential };
        topoOnly.LoadTopology(arena.World.Topology!);

        var atA = Player(testPos);
        atA.PullStrength = 0f;
        atA.InfluenceRadius = 5f;
        atA.Log10Mass = Accretion.Core.Scale.ScaleTiers.FloorLog10Mass(2) + 0.5;
        var atB = atA;

        int idxA = arena.World.AddAttractor(atA);
        int idxB = topoOnly.AddAttractor(atB);

        arena.World.Step();
        topoOnly.Step();

        Assert.True(arena.World.Attractors[idxA].Velocity.Length() > 0f);
        Assert.Equal(topoOnly.Attractors[idxB].Velocity.X, arena.World.Attractors[idxA].Velocity.X, 1e-4f);
        Assert.Equal(topoOnly.Attractors[idxB].Velocity.Y, arena.World.Attractors[idxA].Velocity.Y, 1e-4f);

        // Shatter a Tier 2 DestructibleCrust barrier and verify an attractor with PullThreshold < 2.5f passes through
        int wallIdx = -1;
        for (int w = 0; w < arena.World.WallCount; w++)
        {
            if (arena.World.Walls[w].Kind == WallKind.DestructibleCrust && arena.World.Walls[w].Broken == 0)
            {
                wallIdx = w;
                break;
            }
        }
        Assert.True(wallIdx >= 0, "Expected at least one DestructibleCrust barrier in Tier 2");

        var wall = arena.World.Walls[wallIdx];
        Vector2 mid = (wall.Start + wall.End) * 0.5f;
        Vector2 segDir = Vector2.Normalize(wall.End - wall.Start);
        Vector2 normal = new(-segDir.Y, segDir.X);

        arena.World.TriggerCavitationDash(mid - normal * 20f, normal, 40f, 60f, idxA);
        Assert.Equal(1, arena.World.Walls[wallIdx].Broken);

        var passer = Player(mid - normal * 25f);
        passer.PullThreshold = 1.0f; // < 2.5f
        passer.Velocity = normal * 300f;
        passer.PullStrength = 0f;
        passer.InfluenceRadius = 5f;
        passer.Log10Mass = Accretion.Core.Scale.ScaleTiers.FloorLog10Mass(2) + 0.5;
        int passerIdx = arena.World.AddAttractor(passer);

        for (int t = 0; t < 12; t++) arena.World.Step();

        // Should have crossed past the barrier plane along +normal without bouncing back
        Assert.True(Vector2.Dot(arena.World.Attractors[passerIdx].Position - mid, normal) > 0f,
            "Attractor with PullThreshold < 2.5f should pass through shattered Tier 2 barrier without bouncing off ghost AbyssalMap barrier");
        Assert.True(Vector2.Dot(arena.World.Attractors[passerIdx].Velocity, normal) > 0f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Simulation_WithLoadTopology_Is_Deterministic_And_Mode_Independent(int tier)
    {
        const ulong seed = 99UL;
        var topo = TierSpawner.GenerateTopology(seed, tier, TierSpawner.StructuredTopologyCount);
        ulong h0 = 0;

        foreach (var mode in new[] { IntegratorMode.Sequential, IntegratorMode.ParallelFor, IntegratorMode.Pooled })
        {
            using var w = new GravityWorld(tier, seed, capacity: 2048) { Mode = mode };
            if (tier == 2) w.BindAbyssalMap(AbyssalTrenchGenerator.Generate(seed, Accretion.Core.Scale.ScaleTiers.WorldExtent));
            w.LoadTopology(topo);
            var p = Player(new Vector2(200f, 0f));
            p.Log10Mass = Accretion.Core.Scale.ScaleTiers.FloorLog10Mass(tier) + 0.5;
            w.AddAttractor(p);
            for (int i = 0; i < 120; i++) w.Step();
            ulong h = w.StateHash();
            if (h0 == 0) h0 = h; else Assert.Equal(h0, h);
        }

        using var again = new GravityWorld(tier, seed, capacity: 2048) { Mode = IntegratorMode.Sequential };
        if (tier == 2) again.BindAbyssalMap(AbyssalTrenchGenerator.Generate(seed, Accretion.Core.Scale.ScaleTiers.WorldExtent));
        again.LoadTopology(topo);
        var pAgain = Player(new Vector2(200f, 0f));
        pAgain.Log10Mass = Accretion.Core.Scale.ScaleTiers.FloorLog10Mass(tier) + 0.5;
        again.AddAttractor(pAgain);
        for (int i = 0; i < 120; i++) again.Step();
        Assert.Equal(h0, again.StateHash());
    }

    [Fact]
    public void Tier1_LargerOrganismDensity_And_SiphonPullStrain_AccumulatesAndDecays()
    {
        var topo = TierSpawner.GenerateTopology(20261114UL, 1, TierSpawner.StructuredTopologyCount);
        Assert.Equal(BioVisual.MitoticLeviathan, topo.Entities[0].VisualType);
        Assert.Equal(Vector2.Zero, topo.Entities[0].Position);

        int amoebaCount = 0, rotiferCount = 0, viralCapsidCount = 0, mitoCount = 0;
        for (int i = 0; i < topo.Entities.Length; i++)
        {
            byte vt = topo.Entities[i].VisualType;
            if (vt == BioVisual.MitoticLeviathan || vt == BioVisual.MitoticDaughter) amoebaCount++;
            else if (vt == BioVisual.Lysosome) rotiferCount++;
            else if (vt == BioVisual.ViralCapsid) viralCapsidCount++;
            else if (vt == BioVisual.Mitochondrion) mitoCount++;
        }

        Assert.Equal(23, amoebaCount);       // 1 Leviathan + 22 roaming MitoticDaughter (24 max after cleavage)
        Assert.Equal(95, rotiferCount);      // 95 Lysosome / Rotifers
        Assert.Equal(85, viralCapsidCount);  // 85 ViralCapsid / Ciliates
        Assert.Equal(138, mitoCount);        // 78 chamber + 60 spawn-ring Mitochondria (223 total Ciliate visuals)

        using var w = new GravityWorld(1, 303UL, capacity: 16) { Mode = IntegratorMode.Sequential };
        var organisms = new[]
        {
            new SpawnEntity { EntityId = TierSpawner.MakeId(1, 1), Class = MatterClass.Hazard, VisualType = BioVisual.MitoticDaughter, Position = new Vector2(80f, 0f), MassResistance = 18f, RelativeMass = 16f, AnchorIndex = -1 },
            new SpawnEntity { EntityId = TierSpawner.MakeId(1, 2), Class = MatterClass.Hazard, VisualType = BioVisual.Lysosome, Position = new Vector2(0f, 70f), MassResistance = 15f, RelativeMass = 12f, AnchorIndex = -1 },
            new SpawnEntity { EntityId = TierSpawner.MakeId(1, 3), Class = MatterClass.Hazard, VisualType = BioVisual.ViralCapsid, Position = new Vector2(-60f, 0f), MassResistance = 10f, RelativeMass = 6f, AnchorIndex = -1 },
        };
        w.LoadSpawn(organisms);

        var att = Player(Vector2.Zero);
        att.InfluenceRadius = 220f;
        att.HorizonRadius = 8f;
        att.PullThreshold = 25f;
        w.AddAttractor(att);

        for (int t = 0; t < 20; t++) w.Step();

        float s0 = w.Bodies[0].Strain;
        float s1 = w.Bodies[1].Strain;
        float s2 = w.Bodies[2].Strain;
        Assert.True(s0 > 0.1f && s0 <= 1.5f, $"Expected Amoeba strain in (0.1, 1.5], got {s0}");
        Assert.True(s1 > 0.1f && s1 <= 1.5f, $"Expected Rotifer strain in (0.1, 1.5], got {s1}");
        Assert.True(s2 > 0.1f && s2 <= 1.5f, $"Expected Ciliate strain in (0.1, 1.5], got {s2}");

        // Move attractor far outside InfluenceRadius and verify smooth decay
        w.Attractors[0].Position = new Vector2(900f, 900f);
        for (int t = 0; t < 30; t++) w.Step();

        Assert.True(w.Bodies[0].Strain < s0, "Amoeba strain should decay when outside InfluenceRadius");
        Assert.True(w.Bodies[1].Strain < s1, "Rotifer strain should decay when outside InfluenceRadius");
        Assert.True(w.Bodies[2].Strain < s2, "Ciliate strain should decay when outside InfluenceRadius");
    }

    [Fact]
    public void TidalShearing_BetweenTwoOrbitingSingularities_StripsBossMassResistanceAndWhipsDebris()
    {
        using var w = new GravityWorld(3, 501UL, capacity: 32) { Mode = IntegratorMode.Sequential };
        var boss = new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(3, 0),
            Class = MatterClass.Apex,
            VisualType = CosmicVisual.BinaryPulsarDreadnought,
            Position = Vector2.Zero,
            Velocity = Vector2.Zero,
            MassResistance = 40f,
            RelativeMass = 50f,
            AnchorIndex = -1,
        };
        var debris = new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(3, 1),
            Class = MatterClass.SubThreshold,
            VisualType = CosmicVisual.OrbitalDebris,
            Position = new Vector2(80f, 5f),
            Velocity = Vector2.Zero,
            MassResistance = 0.2f,
            RelativeMass = 0.5f,
            AnchorIndex = -1,
        };
        w.LoadSpawn(new[] { boss, debris });
        w.Bodies[1].Class = BodyClass.Debris;

        var coreAlpha = Player(new Vector2(-240f, 0f));
        coreAlpha.AbilityFlags = Attractor.FlagNucleusShear;
        coreAlpha.InfluenceRadius = 60f; // avoid directly pulling debris
        var orbitNexus = Player(new Vector2(240f, 0f));
        orbitNexus.InfluenceRadius = 60f;
        w.AddAttractor(coreAlpha);
        w.AddAttractor(orbitNexus);

        float initialRes = w.Bodies[0].MassResistance;
        bool sawCrit = false;
        for (int t = 0; t < 30; t++)
        {
            w.Step();
            for (int e = 0; e < w.EventCount; e++)
            {
                if (w.Events[e].Kind == PhysEventKind.TidalShearCrit && w.Events[e].Value >= 14240f)
                    sawCrit = true;
            }
        }

        Assert.True(w.ShearLineCount > 0, "Expected active TidalShearSegment between bracketing attractors");
        Assert.True(w.Bodies[0].MassResistance < initialRes, $"Expected boss MassResistance stripped below {initialRes}, got {w.Bodies[0].MassResistance}");
        Assert.True(sawCrit, "Expected TidalShearCrit event with 14,240 MAS flag");
        Assert.True(w.Bodies[1].Velocity.X > 20f, $"Expected debris whipped along shear vector (+X), got {w.Bodies[1].Velocity}");
    }

    [Fact]
    public void SovereignBoss_CrossingIntegrityThreshold_TriggersScaleRebasePhaseShift()
    {
        var host = new Accretion.Core.Sim.SimHost(602UL, 128) { Mode = IntegratorMode.Sequential };
        var p0 = host.AddSingularity(Archetype.SchwarzschildMaw, false, 3, new Vector2(-250f, 0f));
        var arena = host.GetArena(3);

        // Locate Sovereign/Apex boss at index 0
        int bossIdx = -1;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].Class == BodyClass.Apex)
            {
                bossIdx = i;
                break;
            }
        }
        Assert.True(bossIdx >= 0, "Expected an Apex Sovereign body in Tier 3 arena");

        // Warm up initial state
        host.Step();
        Assert.Equal(0, arena.SovereignSubScaleMode);

        // Whittle boss resistance past 70% integrity threshold -> Micro-Implosion (Mode 1)
        arena.World.Bodies[bossIdx].MassResistance *= 0.65f;
        host.Step();
        Assert.Equal(1, arena.SovereignSubScaleMode);
        Assert.True(arena.PhaseShiftTicks > 0);
        Assert.True(arena.ActiveGShift >= 4.2f - 1e-3f);
        Assert.Equal(1, host.SovereignSubScaleMode);

        // Verify 3 BioticGenerator weak-point bodies spawned
        int genCount = 0;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].VisualType == BioVisual.BioticGenerator)
                genCount++;
        }
        Assert.Equal(3, genCount);

        // Whittle boss resistance past 35% integrity threshold -> Macro-Burst (Mode 2)
        arena.World.Bodies[bossIdx].MassResistance *= 0.45f;
        host.Step();
        Assert.Equal(2, arena.SovereignSubScaleMode);
        Assert.Equal(600, arena.PhaseShiftTicks);
    }

    [Fact]
    public void LensingWell_CurvedDeflection_BendsIncomingProjectileTrajectory()
    {
        using var w = new GravityWorld(3, 703UL, capacity: 16) { Mode = IntegratorMode.Sequential };
        var proj = new SpawnEntity
        {
            EntityId = TierSpawner.MakeId(3, 1),
            Class = MatterClass.SubThreshold,
            Position = new Vector2(-120f, 40f),
            Velocity = new Vector2(360f, 0f),
            MassResistance = 0.2f,
            RelativeMass = 1.0f,
            AnchorIndex = 0, // Owned by attractor 0
        };
        w.LoadSpawn(new[] { proj });
        w.Bodies[0].Class = BodyClass.Ballistic;
        w.Bodies[0].OrbitState = 2;
        w.Bodies[0].Strain = 2.0f;

        w.AddLensingWell(new LensingWell
        {
            Position = new Vector2(0f, 0f),
            Radius = 220f,
            CurvatureStrength = 6.0f,
            OwnerId = 0,
            TicksRemaining = 60,
        });

        for (int t = 0; t < 15; t++) w.Step();

        // Friendly bolt curves toward the well center (-Y direction from Y=+40)
        Assert.True(w.Bodies[0].Velocity.Y < -30f, $"Expected projectile trajectory bent toward well (-Y), got {w.Bodies[0].Velocity}");
        Assert.True((w.Bodies[0].ArmorPlates & 1) != 0, "Expected lensed flag set on ballistic projectile");
    }

    [Fact]
    public void MutationInterference_CrossingOrbitalTrails_SpawnsResonanceGravityChasm()
    {
        using var w = new GravityWorld(3, 804UL, capacity: 32) { Mode = IntegratorMode.Sequential };
        w.LoadSpawn(Array.Empty<SpawnEntity>());

        var a0 = Player(new Vector2(-40f, 0f));
        a0.AbilityFlags = Attractor.FlagGravitonBurst;
        a0.Velocity = new Vector2(180f, 0f);
        var a1 = Player(new Vector2(0f, -40f));
        a1.Velocity = new Vector2(0f, 180f);
        w.AddAttractor(a0);
        w.AddAttractor(a1);

        // Move a0 horizontally across (0,0) and a1 vertically across (0,0) so their trails intersect
        bool sawGravityShift = false;
        for (int t = 0; t < 40; t++)
        {
            w.Step();
            for (int e = 0; e < w.EventCount; e++)
            {
                if (w.Events[e].Kind == PhysEventKind.GravityShift && MathF.Abs(w.Events[e].Value - 4.2f) < 0.01f)
                    sawGravityShift = true;
            }
            if (w.AnnihilationPointCount > 0 && sawGravityShift) break;
        }

        Assert.True(w.AnnihilationPointCount > 0, "Expected crossing orbital trails to spawn an AnnihilationPoint");
        Assert.True(w.AnnihilationPoints[0].GravityShiftG >= 4.2f - 1e-3f);
        Assert.True(sawGravityShift, "Expected GravityShift (4.2G Shift) telemetry event");
    }

    [Fact]
    public void NucleusShear_And_GravitonBurst_Register_WithCompoundStats()
    {
        var shear = Defs.Mutations.FirstOrDefault(m => m.Name == "Nucleus Shear");
        var burst = Defs.Mutations.FirstOrDefault(m => m.Name == "Graviton Burst");
        Assert.NotNull(shear);
        Assert.NotNull(burst);

        var s = new Singularity(0, Archetype.KerrVortex, false, 42UL);
        s.RecomputeStats();
        float basePull = s.Stats.PullStrength;
        float baseInf = s.Stats.InfluenceRadius;

        s.MutationMask = (1u << shear.Id) | (1u << burst.Id);
        s.RecomputeMods();
        s.RecomputeStats();

        Assert.Equal(basePull * (1f + shear.Mods.PullInc), s.Stats.PullStrength, 5f);
        Assert.Equal(baseInf * (1f + burst.Mods.InfluenceInc), s.Stats.InfluenceRadius, 0.5f);

        Attractor at = default;
        s.ToAttractor(ref at);
        Assert.True((at.AbilityFlags & Attractor.FlagNucleusShear) != 0);
        Assert.True((at.AbilityFlags & Attractor.FlagGravitonBurst) != 0);
    }
}
