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
}
