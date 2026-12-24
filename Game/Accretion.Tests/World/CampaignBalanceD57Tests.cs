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
}
