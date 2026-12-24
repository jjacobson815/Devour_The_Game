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
    [Fact]
    public void Area2_Combat_Damage_Uses_Approved_Pacing_Constants()
    {
        Assert.Equal(.04f, Area2Tuning.PlateDamage);
        Assert.Equal(.008f, Area2Tuning.RailHitDamage);
        Assert.Equal(.016f, Area2Tuning.LanceDamagePerStrain);
        Assert.Equal(.008f, Area2Tuning.PullDamagePerSecond);
        Assert.Equal(.0025f, Area2Tuning.LashHitDamage);
    }

    [Fact]
    public void Area2_PostPlate_Lash_Damages_Boss_Once_Not_Every_Tick()
    {
        const ulong seed = 91UL;
        var topo = TierSpawner.GenerateTopology(seed, 2);
        var campaign = AbyssalCampaign.Prepare(topo);
        using var w = new GravityWorld(2, seed) {Mode=IntegratorMode.Sequential};
        w.BindAbyssalCampaign(campaign);
        var spawn = topo.Entities[AbyssalCampaign.BossBodyIndex];
        spawn.InitialArmorPlates = 0;
        w.LoadSpawn(new[] {spawn});
        var at = PhysicsTests.Player(new Vector2(-100f,0f));
        at.InfluenceRadius=0f; at.PullStrength=0f; at.PullThreshold=0f;
        w.AddAttractor(at);
        campaign.BossExposed=true;
        w.Step(); // settle initial plate bookkeeping
        float before=campaign.BossIntegrity;
        Vector2 aim=w.Bodies[0].Position-w.Attractors[0].Position;
        Assert.Equal(0,w.StepGravitationalLash(0,aim));
        w.Step();
        Assert.Equal(before-.0025f,campaign.BossIntegrity,5);
        float after=campaign.BossIntegrity;
        w.Step();
        Assert.Equal(after,campaign.BossIntegrity,5);
    }
    [Theory]
    [InlineData(true, 1, .04f)]
    [InlineData(false, 0, 0f)]
    public void Area2_Lash_Does_Not_Double_Count_Plate_Or_Damage_Locked_Boss(bool exposed, byte armor, float expected)
    {
        const ulong seed = 92UL;
        var topo = TierSpawner.GenerateTopology(seed,2);
        var campaign = AbyssalCampaign.Prepare(topo);
        using var w = new GravityWorld(2,seed) {Mode=IntegratorMode.Sequential};
        w.BindAbyssalCampaign(campaign);
        var spawn = topo.Entities[AbyssalCampaign.BossBodyIndex];
        spawn.InitialArmorPlates=armor;
        w.LoadSpawn(new[]{spawn});
        var at=PhysicsTests.Player(new Vector2(-100f,0f));
        at.InfluenceRadius=0f; at.PullStrength=0f; at.PullThreshold=0f;
        w.AddAttractor(at);
        campaign.BossExposed=exposed;
        w.Step();
        if (!exposed) w.Bodies[0].ArmorPlates=0;
        float before=campaign.BossIntegrity;
        Assert.Equal(0,w.StepGravitationalLash(0,w.Bodies[0].Position-w.Attractors[0].Position));
        w.Step();
        Assert.Equal(before-expected,campaign.BossIntegrity,5);
    }
    [Theory]
    [InlineData(false,300,false)]
    [InlineData(false,420,false)]
    [InlineData(false,421,true)]
    [InlineData(true,550,false)]
    [InlineData(true,551,true)]
    public void Wall_Splat_Requires_Approved_Impact_Speed(bool abyss,float speed,bool splat)
    {
        using var w = new GravityWorld(abyss ? 2 : 1,93UL) { Mode=IntegratorMode.Sequential };
        if (abyss)
        {
            var topo=TierSpawner.GenerateTopology(93UL,2);
            w.BindAbyssalCampaign(AbyssalCampaign.Prepare(topo));
        }
        w.LoadSpawn(Array.Empty<SpawnEntity>());
        w.WallCount=1;
        w.Walls[0]=new TerrainWallSegment {Start=new Vector2(0,-100),End=new Vector2(0,100),Kind=WallKind.SolidBasalt,Thickness=8};
        var at=PhysicsTests.Player(new Vector2(-12,0));
        at.Velocity=new Vector2(speed,0);
        w.AddAttractor(at);
        double before=w.Attractors[0].Log10Mass;
        w.Step();
        Assert.Equal(splat,w.Attractors[0].WallSplatTicks>0);
        Assert.Equal(splat,w.Attractors[0].Log10Mass<before);
        Assert.True(w.Attractors[0].Velocity.X<0,"Walls must still block and rebound normally.");
    }
    [Fact]
    public void Final_Anchor_Consumption_Preserves_Consume_Event_And_Emits_Seal_Shatter_Once()
    {
        var host = new SimHost(42UL, ruleset: ArenaRuleset.CampaignStadium) { Mode = IntegratorMode.Sequential };
        var player = host.AddSingularity(Archetype.KerrVortex, false);
        var (arena,pIdx)=host.SlotOf(player.Id);
        var stadium=arena.StadiumMap!;
        host.Step(); // warm normally before measuring the real unlock tick
        int last=-1;
        for (int i=0;i<arena.World.BodyCount;i++)
        {
            int anchor=Array.IndexOf(stadium.AnchorEntityIds,arena.World.Bodies[i].EntityId);
            if (anchor==2) last=i;
            else if(anchor>=0) arena.World.Bodies[i].Alive=0;
        }
        Assert.True(last>=0);
        ref var b=ref arena.World.Bodies[last];
        uint id=b.EntityId;
        b.Position=arena.World.Attractors[pIdx].Position;
        b.Velocity=Vector2.Zero; b.MassResistance=.1f; b.ArmorPlates=0; b.Anchor=-1;
        int before=player.ConsumedCount;
        long allocated;
        using (AllocationMeasurementRegion.Enter())
        {
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            host.Step();
            allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
        }
        Assert.Equal(0,allocated);
        Assert.Equal(Area1Stage.HeartUnlocked,arena.Stage);
        Assert.Contains(Enumerable.Range(0,arena.World.EventCount),i=>arena.World.Events[i].Kind==PhysEventKind.Consumed&&arena.World.Events[i].EntityId==id);
        Assert.True(player.ConsumedCount>before);
        var shatter=Assert.Single(Enumerable.Range(0,arena.World.EventCount).Select(i=>arena.World.Events[i]),e=>e.Kind==PhysEventKind.WallShattered&&e.BodyIndex==stadium.EastSealWallIndex);
        Assert.Equal(pIdx,shatter.AttractorIndex);
        Assert.Equal(new Vector2(CellularStadiumGenerator.EastSealX,0),shatter.Position);
        Assert.Equal((byte)1,arena.World.Walls[stadium.EastSealWallIndex].Broken);
        Assert.Equal((byte)1,arena.World.Topology!.Walls[stadium.EastSealWallIndex].Broken);
        host.Step();
        Assert.DoesNotContain(Enumerable.Range(0,arena.World.EventCount),i=>arena.World.Events[i].Kind==PhysEventKind.WallShattered&&arena.World.Events[i].BodyIndex==stadium.EastSealWallIndex);
    }
}
