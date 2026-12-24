using System;
using System.Linq;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

[Collection("Whole runs")]
public class CampaignBalanceD57Tests
{
    [Theory]
    [InlineData(MatterClass.Hazard, BioVisual.CrawlingMite)]
    [InlineData(MatterClass.Apex, BioVisual.MitoticDaughter)]
    public void Area1_Armored_Pullable_Hazard_Requires_Armor_Removal(MatterClass kind, byte visual)
    {
        using var w = new GravityWorld(1, 91UL) { Mode = IntegratorMode.Sequential };
        w.BindStadiumMap(CellularStadiumGenerator.Generate(91UL));
        w.LoadSpawn(new[] { new SpawnEntity {
            EntityId = 1, Class = kind, VisualType = visual, Position = Vector2.Zero,
            MassResistance = 1f, RelativeMass = 1f, AnchorIndex = -1,
        }});
        w.AddAttractor(PhysicsTests.Player(Vector2.Zero));
        Assert.True(w.Bodies[0].ArmorPlates > 0);
        w.Step();
        Assert.Equal((byte)1, w.Bodies[0].Alive);
        Assert.DoesNotContain(Enumerable.Range(0,w.EventCount), e => w.Events[e].Kind == PhysEventKind.Consumed);
        w.Bodies[0].ArmorPlates = 0;
        w.Bodies[0].Position = w.Attractors[0].Position;
        w.Bodies[0].Velocity = Vector2.Zero;
        w.Step();
        Assert.Equal((byte)0, w.Bodies[0].Alive);
        Assert.Contains(Enumerable.Range(0,w.EventCount), e => w.Events[e].Kind == PhysEventKind.Consumed);
    }
    [Fact]
    public void West_Scouts_Have_One_Plate_And_One_Lash_Lowers_Resistance()
    {
        var stadium = CellularStadiumGenerator.Generate(91UL);
        using var arena = new GravityWorld(1, 91UL) { Mode = IntegratorMode.Sequential };
        arena.BindStadiumMap(stadium);
        arena.LoadTopology(stadium.Topology);
        var scouts = Enumerable.Range(0, arena.BodyCount)
            .Where(i => arena.Bodies[i].VisualType == BioVisual.CrawlingMite && arena.Bodies[i].Position.X < -340f).ToArray();
        Assert.Equal(3, scouts.Length);
        foreach (int i in scouts)
        {
            Assert.Equal(3.8f, arena.Bodies[i].MassResistance);
            Assert.Equal((byte)1, arena.Bodies[i].ArmorPlates);
        }
        var spawn = stadium.Topology.Entities.Single(s => s.EntityId == arena.Bodies[scouts[0]].EntityId);
        spawn.Position = new Vector2(100f, 0f);
        using var w = new GravityWorld(1, 91UL) { Mode = IntegratorMode.Sequential };
        w.BindStadiumMap(stadium);
        w.LoadSpawn(new[] { spawn });
        w.AddAttractor(PhysicsTests.Player(Vector2.Zero));
        Assert.Equal(0, w.StepGravitationalLash(0, Vector2.UnitX));
        Assert.Equal((byte)0, w.Bodies[0].ArmorPlates);
        Assert.Equal(3.8f * 0.72f, w.Bodies[0].MassResistance, 5);
        w.Bodies[0].Position = Vector2.Zero;
        w.Bodies[0].Velocity = Vector2.Zero;
        w.Step();
        Assert.Equal((byte)0, w.Bodies[0].Alive);
    }
    [Fact]
    public void Campaign_Leviathan_Physics_Cannot_Cleave_While_Armored()
    {
        using var w = new GravityWorld(1, 91UL) { Mode = IntegratorMode.Sequential };
        var stadium = CellularStadiumGenerator.Generate(91UL);
        stadium.BossAwakened = true;
        w.BindStadiumMap(stadium);
        w.LoadSpawn(new[] {new SpawnEntity {
            EntityId = 1, Class = MatterClass.Apex, VisualType = BioVisual.MitoticLeviathan,
            Position = new Vector2(50f,0f), MassResistance = 85f, RelativeMass = 45f, AnchorIndex = -1
        }});
        w.AddAttractor(PhysicsTests.Player(Vector2.Zero));
        w.Bodies[0].Strain = .70f;
        w.Step();
        Assert.Equal(BioVisual.MitoticLeviathan,w.Bodies[0].VisualType);
    }

    [Theory]
    [InlineData(0.40f, 6, 0.0f, false)]
    [InlineData(0.80f, 2, 0.55f, false)]
    [InlineData(0.40f, 2, 0.0f, true)]
    [InlineData(0.80f, 2, 0.70f, true)]
    public void Campaign_Leviathan_Needs_Plates_And_Integrity_Or_Strain(float resistanceRatio, byte plates, float strain, bool splits)
    {
        var host = new SimHost(42UL, ruleset: ArenaRuleset.CampaignStadium) { Mode = IntegratorMode.Sequential };
        var player = host.AddSingularity(Archetype.KerrVortex, false);
        var arena = host.SlotOf(player.Id).Arena;
        var stadium = arena.StadiumMap!;
        for (int i=0;i<arena.World.BodyCount;i++)
            if (Array.IndexOf(stadium.AnchorEntityIds,arena.World.Bodies[i].EntityId) >= 0) arena.World.Bodies[i].Alive=0;
        host.Step();
        Assert.Equal(Area1Stage.HeartUnlocked,arena.Stage);
        int boss = Enumerable.Range(0,arena.World.BodyCount).Single(i=>arena.World.Bodies[i].Alive!=0&&arena.World.Bodies[i].VisualType==BioVisual.MitoticLeviathan);
        ref var b = ref arena.World.Bodies[boss];
        b.MassResistance *= resistanceRatio;
        b.ArmorPlates = plates;
        b.Strain = strain;
        host.Step();
        for (int i=0;i<61;i++)
        {
            Assert.Equal(BioVisual.MitoticLeviathan,arena.World.Bodies[boss].VisualType);
            arena.World.Bodies[boss].Strain = strain;
            host.Step();
        }
        Assert.Equal(splits ? BioVisual.MitoticDaughter : BioVisual.MitoticLeviathan, arena.World.Bodies[boss].VisualType);
    }
    [Fact]
    public void Campaign_Leviathan_Starts_At_85_Resistance()
    {
        var map = CellularStadiumGenerator.Generate(42UL);
        Assert.Equal(85f, map.Topology.Entities.Single(s=>s.EntityId==map.BossEntityId).MassResistance);
    }
    [Fact]
    public void Campaign_Leviathan_Cannot_Split_In_The_First_Second_Of_Damage()
    {
        var host = new SimHost(42UL, ruleset: ArenaRuleset.CampaignStadium) { Mode = IntegratorMode.Sequential };
        var player = host.AddSingularity(Archetype.KerrVortex, false);
        var arena = host.SlotOf(player.Id).Arena;
        var stadium = arena.StadiumMap!;
        for (int i=0;i<arena.World.BodyCount;i++)
            if (Array.IndexOf(stadium.AnchorEntityIds,arena.World.Bodies[i].EntityId) >= 0) arena.World.Bodies[i].Alive=0;
        host.Step();
        int boss = Enumerable.Range(0,arena.World.BodyCount).Single(i=>arena.World.Bodies[i].Alive!=0&&arena.World.Bodies[i].VisualType==BioVisual.MitoticLeviathan);
        arena.World.Bodies[boss].MassResistance *= 0.4f;
        arena.World.Bodies[boss].ArmorPlates = 2;
        host.Step();
        uint firstHit = host.Tick;
        for (int t=0;t<=60;t++)
        {
            Assert.Equal(BioVisual.MitoticLeviathan,arena.World.Bodies[boss].VisualType);
            host.Step();
        }
        Assert.True(host.Tick-firstHit > 60);
        Assert.Equal(BioVisual.MitoticDaughter,arena.World.Bodies[boss].VisualType);
    }
}
