using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.Rpg;

[Collection("Whole runs")]
public sealed class IsopodCarapaceTests
{
    private static (Arena Arena, Singularity Player, int First, int Second) Setup(ArenaRuleset ruleset)
    {
        var arena = new Arena(2, 88, mode: IntegratorMode.Sequential, ruleset: ruleset);
        int[] isopods = Enumerable.Range(0, arena.World.BodyCount)
            .Where(i => arena.World.Bodies[i].VisualType == AbyssalVisual.ArmoredIsopod
                && arena.World.Bodies[i].Class == BodyClass.Tethered).Take(2).ToArray();
        Assert.Equal(2, isopods.Length);
        for (int i = 0; i < arena.World.BodyCount; i++) arena.World.Bodies[i].Alive = 0;
        var player = new Singularity(0, Archetype.KerrVortex, false, 88)
        {
            TierIndex = 2,
            Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.20 * ScaleTiers.DecadesPerTier,
        };
        arena.Join(player, arena.Abyss?.ArrivalPoint ?? new Vector2(300,300));
        return (arena, player, isopods[0], isopods[1]);
    }

    private static void Place(Arena arena, int index, float resistance = 3f, byte? visual = null)
    {
        ref var b = ref arena.World.Bodies[index];
        b.Position = arena.World.Attractors[0].Position;
        b.Velocity = Vector2.Zero;
        b.Anchor = -1;
        b.OrbitState = 0;
        b.MassResistance = resistance;
        b.Alive = 1;
        if (visual.HasValue) b.VisualType = visual.Value;
    }

    [Theory]
    [InlineData(ArenaRuleset.ClassicArena)]
    [InlineData(ArenaRuleset.CampaignStadium)]
    public void RealIsopodConsumption_GrantsRefreshesAndExpiresExistingCarapace(ArenaRuleset ruleset)
    {
        var (a, s, first, second) = Setup(ruleset);
        try
        {
            Place(a, first);
            uint id = a.World.Bodies[first].EntityId;
            a.Step();
            Assert.Contains(a.World.Events.Take(a.World.EventCount), e =>
                e.Kind == PhysEventKind.Consumed && e.EntityId == id &&
                e.VisualType == AbyssalVisual.ArmoredIsopod && e.BodyClass == BodyClass.Sub);
            Assert.Equal(1, s.ConsumedCount);
            Assert.Equal(300, s.CarapaceTicks);
            s.RecomputeStats();
            float radius = ScaleRebaser.RadiusFor(2,s.Log10Mass);
            float ordinaryDensity = s.Attrs[(int)CoreAttr.HorizonDensity] + s.Mods.DensityAdd;
            Assert.Equal(3.5f * radius * (1f + 0.06f * (ordinaryDensity + 2f)), s.Stats.HorizonRadius, 4);
            Assert.Equal(Math.Min(0.90f, 0.60f + 0.05f * (ordinaryDensity + 2f) + s.Mods.ShedResistAdd + 0.30f), s.Stats.ShedResist, 4);
            for (int n = 0; n < 150; n++) a.Step();
            Assert.Equal(150, s.CarapaceTicks);
            Place(a, second);
            a.Step();
            Assert.Equal(2, s.ConsumedCount);
            Assert.Equal(300, s.CarapaceTicks); // refreshes, not stacks duration
            for (int n = 0; n < 299; n++) a.Step();
            Assert.Equal(1, s.CarapaceTicks);
            a.Step();
            Assert.Equal(0, s.CarapaceTicks);
            s.RecomputeStats();
            radius = ScaleRebaser.RadiusFor(2,s.Log10Mass);
            Assert.Equal(3.5f * radius * (1f + 0.06f * ordinaryDensity), s.Stats.HorizonRadius, 4);
            Assert.Equal(Math.Min(0.90f, 0.60f + 0.05f * ordinaryDensity + s.Mods.ShedResistAdd), s.Stats.ShedResist, 4);
        }
        finally { a.World.Dispose(); }
    }

    [Theory]
    [InlineData(ArenaRuleset.ClassicArena)]
    [InlineData(ArenaRuleset.CampaignStadium)]
    public void IneligibleOrDifferentMatter_DoesNotGrantCarapace(ArenaRuleset ruleset)
    {
        var (a,s,first,second)=Setup(ruleset);
        try
        {
            Place(a, first, 10000f); // overlap alone must not grant a buff
            a.Step();
            Assert.Equal(1, a.World.Bodies[first].Alive);
            Assert.Equal(0, s.CarapaceTicks);
            a.World.Bodies[first].Alive=0;
            Place(a,second,visual:AbyssalVisual.CoralMembrane);
            a.Step();
            Assert.Equal(1,s.ConsumedCount);
            Assert.Equal(0,s.CarapaceTicks);
        }
        finally { a.World.Dispose(); }
    }

    [Fact]
    public void MatchingVisualByteOutsideTier2_DoesNotGrantCarapace()
    {
        var a = new Arena(1,88,64,IntegratorMode.Sequential);
        try
        {
            for(int i=0;i<a.World.BodyCount;i++) a.World.Bodies[i].Alive=0;
            var s=new Singularity(0,Archetype.KerrVortex,false,88);
            a.Join(s,new Vector2(300,300));
            a.World.Bodies[1]=new AttractableBody
            {
                Class=BodyClass.Tethered,VisualType=AbyssalVisual.ArmoredIsopod,EntityId=TierSpawner.MakeId(1,1),
                Position=new Vector2(300,300),Mass=0.001f,MassResistance=0.5f,Alive=1,Anchor=-1,
            };
            a.Step();
            Assert.Equal(1,s.ConsumedCount);
            Assert.Equal(0,s.CarapaceTicks);
        }
        finally { a.World.Dispose(); }
    }
}
