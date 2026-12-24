using System;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

[Collection(AllocationTestCollection.Name)]
public sealed class Tier3OrbitalGridTests
{
    [Fact]
    public void OrbitalGridGenerator_Generate_IsSeedDeterministic_AndWithinWorldExtent()
    {
        var a = OrbitalGridGenerator.Generate(4242UL, ScaleTiers.WorldExtent);
        var b = OrbitalGridGenerator.Generate(4242UL, ScaleTiers.WorldExtent);
        var c = OrbitalGridGenerator.Generate(9999UL, ScaleTiers.WorldExtent);

        Assert.Equal(3, a.RingCount);
        Assert.Equal(9, a.ShelfCount);
        Assert.Equal(8, a.ConduitCount);
        Assert.Equal(16, a.PylonCount);
        Assert.Equal(16, a.BarrierCount);

        for (int i = 0; i < a.PylonCount; i++)
        {
            Assert.Equal(a.Pylons[i].Position, b.Pylons[i].Position);
            Assert.InRange(a.Pylons[i].Position.X, -ScaleTiers.WorldExtent, ScaleTiers.WorldExtent);
            Assert.InRange(a.Pylons[i].Position.Y, -ScaleTiers.WorldExtent, ScaleTiers.WorldExtent);
        }

        Assert.NotEqual(a.Shelves[1].Center, c.Shelves[1].Center);
    }

    [Fact]
    public void TierSpawner_GenerateTier3_SpawnsPlanetaryAegisGrid_ShieldPylons_AndTaxonomy()
    {
        var topoA = TierSpawner.GenerateTopology(1337UL, 3, TierSpawner.DefaultCount);
        var topoB = TierSpawner.GenerateTopology(1337UL, 3, TierSpawner.DefaultCount);

        Assert.Equal(TierSpawner.Hash(topoA.Entities), TierSpawner.Hash(topoB.Entities));
        Assert.Equal(MatterClass.Apex, topoA.Entities[0].Class);
        Assert.Equal(OrbitalVisual.PlanetaryAegisGrid, topoA.Entities[0].VisualType);
        Assert.Equal(Vector2.Zero, topoA.Entities[0].Position);

        int shieldPylons = 0, satellites = 0, capacitors = 0, plates = 0, pylons = 0, interceptors = 0, empMines = 0;
        for (int i = 1; i < topoA.Entities.Length; i++)
        {
            ref readonly var e = ref topoA.Entities[i];
            if (e.AnchorIndex == 0 && e.VisualType == OrbitalVisual.MagneticPylon) shieldPylons++;
            switch (e.VisualType)
            {
                case OrbitalVisual.OrbitalSatellite: satellites++; break;
                case OrbitalVisual.CapacitorCluster: capacitors++; break;
                case OrbitalVisual.TectonicPlateNode: plates++; break;
                case OrbitalVisual.MagneticPylon: pylons++; break;
                case OrbitalVisual.DefenseFleetInterceptor: interceptors++; break;
                case OrbitalVisual.EmpContainmentMine: empMines++; break;
            }
        }

        Assert.Equal(8, shieldPylons);
        Assert.True(satellites > 500);
        Assert.True(capacitors >= 40);
        Assert.True(plates > 20);
        Assert.True(pylons >= 16);
        Assert.True(interceptors >= 12);
        Assert.True(empMines >= 12);
        Assert.True(topoA.PlateauCount >= 9);
        Assert.True(topoA.RampCount >= 6);
        Assert.True(topoA.BridgeCount >= 4);
    }

    [Fact]
    public void GravityWorld_MagneticPylonTether_DampsPassiveDrift_ButRamDashEscapes()
    {
        var passive = new GravityWorld(3, 101UL) { Mode = IntegratorMode.Sequential };
        passive.Bodies[0] = new AttractableBody
        {
            Alive = 1,
            Class = BodyClass.Tethered,
            VisualType = OrbitalVisual.MagneticPylon,
            Position = new Vector2(100f, 0f),
            MassResistance = 4.5f,
            Mass = 3.0f,
            Anchor = -1
        };
        passive.BodyCount = 1;
        passive.AddAttractor(new Attractor
        {
            Position = new Vector2(40f, 0f),
            Velocity = new Vector2(0f, 100f),
            HorizonRadius = 5f,
            InfluenceRadius = 80f,
            PullThreshold = 1.2f,
            Log10Mass = 1.5,
            DashTicks = 0
        });
        passive.Step();

        Assert.True(passive.Attractors[0].Velocity.Y < 96f, "Passive drift inside magnetic pylon tether should damp velocity.");
        Assert.True(passive.Attractors[0].Velocity.X > 0f, "Passive drift inside magnetic pylon tether should pull inward.");

        var dashing = new GravityWorld(3, 101UL) { Mode = IntegratorMode.Sequential };
        dashing.Bodies[0] = passive.Bodies[0];
        dashing.BodyCount = 1;
        dashing.AddAttractor(new Attractor
        {
            Position = new Vector2(40f, 0f),
            Velocity = new Vector2(0f, 100f),
            HorizonRadius = 5f,
            InfluenceRadius = 80f,
            PullThreshold = 1.2f,
            Log10Mass = 1.5,
            DashTicks = 12
        });
        dashing.Step();

        Assert.Equal(100f, dashing.Attractors[0].Velocity.Y, 3);
        Assert.Equal(0f, dashing.Attractors[0].Velocity.X, 3);
    }

    [Fact]
    public void GravityWorld_PlanetaryAegisGrid_EmitsPulseAndTransitionsToOrbitalCoreReactorAtHalfStrain()
    {
        var pulseWorld = new GravityWorld(3, 202UL) { Mode = IntegratorMode.Sequential };
        pulseWorld.Bodies[0] = new AttractableBody
        {
            Alive = 1,
            Class = BodyClass.Apex,
            VisualType = OrbitalVisual.PlanetaryAegisGrid,
            Position = Vector2.Zero,
            Mass = 95f,
            MassResistance = 135f
        };
        pulseWorld.BodyCount = 1;
        pulseWorld.AddAttractor(new Attractor
        {
            Position = new Vector2(120f, 0f),
            Velocity = Vector2.Zero,
            HorizonRadius = 5f,
            InfluenceRadius = 60f,
            PullThreshold = 1.5f,
            Log10Mass = 2.0
        });
        pulseWorld.Tick = 179;
        pulseWorld.Step();
        Assert.True(pulseWorld.Attractors[0].Velocity.X > 5f, "180-tick Aegis pulse should push attractors outward.");

        var phaseWorld = new GravityWorld(3, 303UL) { Mode = IntegratorMode.Sequential };
        phaseWorld.Bodies[0] = new AttractableBody
        {
            Alive = 1,
            Class = BodyClass.Apex,
            VisualType = OrbitalVisual.PlanetaryAegisGrid,
            Position = Vector2.Zero,
            Mass = 95f,
            MassResistance = 135f,
            Strain = 0.52f
        };
        phaseWorld.Bodies[1] = new AttractableBody
        {
            Alive = 1,
            Class = BodyClass.Tethered,
            VisualType = OrbitalVisual.MagneticPylon,
            Position = new Vector2(95f, 0f),
            Mass = 2.5f,
            MassResistance = 18f,
            Anchor = 0
        };
        phaseWorld.BodyCount = 2;
        phaseWorld.Step();

        Assert.Equal(OrbitalVisual.OrbitalCoreReactor, phaseWorld.Bodies[0].VisualType);
        Assert.Equal(55f, phaseWorld.Bodies[0].Mass);
        Assert.Equal(75f, phaseWorld.Bodies[0].MassResistance);
        Assert.Equal(BodyClass.Sub, phaseWorld.Bodies[1].Class);
        Assert.Equal(OrbitalVisual.CapacitorCluster, phaseWorld.Bodies[1].VisualType);
        Assert.Equal(-1, phaseWorld.Bodies[1].Anchor);
    }

    [Fact]
    public void Singularity_AegisRailConduitCore_AndTier3Buffs_FollowCompoundStatFormula()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, 777UL) { TierIndex = 3 };
        s.RecomputeStats();
        float basePull = s.Stats.PullStrength;
        float baseSpeed = s.Stats.MaxSpeed;
        float baseSpin = s.Stats.Spin;

        var core = Defs.Cores[6];
        Assert.Equal(6, core.Id);
        Assert.Equal("Aegis Rail Conduit Core", core.Name);

        s.SocketCore(6);
        s.RecomputeStats();
        Assert.True(s.Stats.PullStrength > basePull * 1.14f);
        Assert.True(s.Stats.MaxSpeed > baseSpeed * 1.30f);

        s.ApplyFluxShieldBuff(300);
        s.ApplyOverchargeSurgeBuff(180);
        s.RecomputeStats();
        Assert.Equal(baseSpin * 1.25f, s.Stats.Spin, 2);
        Assert.True(s.Stats.ShedResist >= 0.89f);
        Assert.True(s.Stats.PullStrength > basePull * 1.40f);
    }

    [Fact]
    public void Tier3_SuddenDeath_HasNoGraceRespawn()
    {
        Assert.False(ScaleTiers.HasGraceRespawn(3));
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, 555UL) { TierIndex = 3 };
        var rng = new DetRng(555UL);
        bool respawned = s.Collapse(ref rng);
        Assert.False(respawned);
        Assert.False(s.Alive);
    }

    [Fact]
    public void Step_Tier3OrbitalGrid_Allocates_Zero_Bytes_Per_Frame()
    {
        foreach (var mode in new[] { IntegratorMode.Sequential, IntegratorMode.Pooled })
        {
            var w = new GravityWorld(3, 777UL) { Mode = mode };
            var map = OrbitalGridGenerator.Generate(777UL, ScaleTiers.WorldExtent);
            w.BindOrbitalMap(map);
            w.LoadTopology(TierSpawner.GenerateTopology(777UL, 3, TierSpawner.DefaultCount));
            w.AddAttractor(new Attractor
            {
                Position = new Vector2(240f, 0f),
                Velocity = new Vector2(0f, 80f),
                PullStrength = 45000f,
                Softening = 8f,
                InfluenceRadius = 260f,
                HorizonRadius = 6f,
                Spin = 25f,
                PullThreshold = 3.5f,
                ShedResist = 0.2f,
                GainMultiplier = 1f,
                Log10Mass = 2.0,
            });

            for (int i = 0; i < 15; i++) w.Step();
            long a0, a1;
            using (AllocationMeasurementRegion.Enter())
            {
                a0 = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 120; i++) w.Step();
                a1 = GC.GetAllocatedBytesForCurrentThread();
            }
            Assert.Equal(0, a1 - a0);
        }
    }
}
