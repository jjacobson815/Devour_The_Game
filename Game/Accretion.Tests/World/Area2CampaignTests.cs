using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

public class Area2CampaignTests
{
    private const int Boss = AbyssalCampaign.BossBodyIndex;

    private static (SimHost host, Singularity player) NewRun(ulong seed = 42UL)
    {
        var host = new SimHost(seed, ruleset: ArenaRuleset.CampaignStadium);
        return (host, host.AddSingularity(Archetype.SchwarzschildMaw, false));
    }

    /// <summary>Completes Area 1's goals and stands the player in the rift; the next Step crosses.</summary>
    private static void StandInOpenRift(SimHost host, Singularity player)
    {
        var (arena, idx) = host.SlotOf(player.Id);
        for (int i = 0; i < arena.World.BodyCount; i++)
            if (Array.IndexOf(arena.StadiumMap!.AnchorEntityIds, arena.World.Bodies[i].EntityId) >= 0) arena.World.Bodies[i].Alive = 0;
        host.Step();
        for (int i = 0; i < arena.World.BodyCount; i++)
            if (arena.World.Bodies[i].Class == BodyClass.Apex) arena.World.Bodies[i].Alive = 0;
        host.Step();
        Assert.Equal(Area1Stage.RiftOpen, arena.Stage);
        arena.World.Attractors[idx].Position = new Vector2(460f, 0f);
    }

    private static (SimHost host, Singularity player, Arena arena, int idx) InArea2(ulong seed = 42UL)
    {
        var (host, player) = NewRun(seed);
        StandInOpenRift(host, player);
        host.Step();
        var (arena, idx) = host.SlotOf(player.Id);
        Assert.Equal(2, arena.TierIndex);
        return (host, player, arena, idx);
    }

    private static void SetProgress(Singularity s, double progress) =>
        s.Log10Mass = ScaleTiers.FloorLog10Mass(2) + progress * ScaleTiers.DecadesPerTier;

    private static void ParkFarFromBoss(Arena arena, int idx)
    {
        arena.World.Attractors[idx].Position = arena.Abyss!.ArrivalPoint;
        arena.World.Attractors[idx].Velocity = Vector2.Zero;
    }

    private static int CountVisual(Arena arena, ushort visual)
    {
        int n = 0;
        for (int i = 0; i < arena.World.BodyCount; i++)
            if (arena.World.Bodies[i].Alive != 0 && arena.World.Bodies[i].VisualType == visual) n++;
        return n;
    }

    [Fact]
    public void Boss_Slot_Is_Not_Claimed_By_Whatever_Reuses_It()
    {
        var (_, _, arena, _) = InArea2();
        ref var slot = ref arena.World.Bodies[Boss];
        Assert.Equal(Boss, AbyssalCampaign.BossSlot(arena.World));

        slot.Alive = 0;
        Assert.Equal(-1, AbyssalCampaign.BossSlot(arena.World));

        // The freed slot goes back to ordinary matter, which must be drawn like any other body.
        slot.Alive = 1;
        slot.EntityId = arena.Abyss!.BossEntityId + 1;
        slot.VisualType = AbyssalVisual.SchoolingKrill;
        slot.Class = BodyClass.Debris;
        Assert.Equal(-1, AbyssalCampaign.BossSlot(arena.World));
    }

    [Fact]
    public void Crossing_Keeps_The_Whole_Build()
    {
        var (host, player) = NewRun();
        player.SocketCore(0);
        player.SocketCore(3);
        player.DarkEssence = Defs.EssenceForLevel(player.Level + 1);
        player.AddEssence(0);
        Assert.True(player.DraftOpen);
        player.PickDraft(1);
        player.DarkEssence = Defs.EssenceForLevel(player.Level + 1);
        player.AddEssence(0);
        Assert.True(player.DraftOpen); // left waiting on purpose
        StandInOpenRift(host, player);

        int level = player.Level, mutations = player.MutationCount, respawns = player.RespawnsLeft;
        uint mask = player.MutationMask;
        double essence = player.DarkEssence;
        var cores = (int[])player.CoreSockets.Clone();
        var choices = (int[])player.DraftChoices.Clone();
        host.Step();

        Assert.Equal(2, player.TierIndex);
        Assert.Equal(MatchOutcome.Ongoing, host.Outcome);
        Assert.Equal(level, player.Level);
        Assert.Equal(mutations, player.MutationCount);
        Assert.Equal(mask, player.MutationMask);
        Assert.Equal(respawns, player.RespawnsLeft);
        Assert.True(player.DarkEssence >= essence);
        Assert.Equal(cores, player.CoreSockets);
        Assert.True(player.DraftOpen);
        Assert.Equal(choices, player.DraftChoices);
        Assert.Equal(ScaleTiers.FloorLog10Mass(2), player.Log10Mass, 3);
        var (arena, idx) = host.SlotOf(player.Id);
        Assert.True(arena.World.Attractors[idx].InvulnTicks > 170);
        Assert.Equal(Vector2.Zero, arena.World.Attractors[idx].Velocity);
    }

    [Fact]
    public void Arrival_Is_Safe_And_Walkable_To_The_Boss_On_120_Seeds()
    {
        for (ulong n = 1; n <= 120; n++)
        {
            ulong seed = n * 7919UL;
            var arena = new Arena(2, seed, ruleset: ArenaRuleset.CampaignStadium);
            var abyss = arena.Abyss!;
            var topo = arena.World.Topology!;
            Vector2 p = abyss.ArrivalPoint;
            string at = $"seed {seed} at {p}";

            Assert.True(p.Length() >= 700f, at);
            Assert.True(AbyssalCampaign.WallDistance(topo, p, solidOnly: false) >= AbyssalCampaign.ArrivalWallClearance, at);
            for (int z = 0; z < topo.ZoneCount; z++)
                Assert.True(Vector2.Distance(p, topo.Zones[z].Center) > topo.Zones[z].Radius, at);
            int food = 0;
            for (int i = 0; i < arena.World.BodyCount; i++)
            {
                ref readonly var b = ref arena.World.Bodies[i];
                float d = Vector2.Distance(b.Position, p);
                if (b.Class == BodyClass.Hazard) Assert.True(d >= AbyssalCampaign.ArrivalHazardClearance - 1f, at);
                else if (b.Class == BodyClass.Sub && d < AbyssalCampaign.ArrivalFoodRadius) food++;
            }
            Assert.True(food >= 20, $"{at}: only {food} food");

            // Independent walk: every step must be legal for the real movement rules, without crossing rock.
            Vector2 cur = p;
            int guard = 0;
            while (abyss.RouteStepsFrom(cur, topo.Elevation) > 0)
            {
                Vector2 next = abyss.NextRoutePoint(cur, topo.Elevation);
                Assert.True(topo.Elevation.CanTraverseStep(cur, next, 40f, out _, out _) || topo.Elevation.IsDropToLowerGround(cur, next), $"{at}: blocked at {cur}");
                Assert.True(AbyssalCampaign.WallDistance(topo, next, solidOnly: true) > 40f, $"{at}: wall at {next}");
                cur = next;
                Assert.True(++guard < 2000, at);
            }
            Assert.True(cur.Length() < 30f, $"{at}: route ended at {cur}");
        }
    }

    [Theory]
    [InlineData(11UL)]
    [InlineData(42UL)]
    [InlineData(20261106UL)]
    public void A_Player_Following_The_Route_Really_Reaches_The_Lair(ulong seed)
    {
        var (host, player, arena, idx) = InArea2(seed);
        for (int t = 0; t < 60 * 60; t++)
        {
            Vector2 pos = arena.World.Attractors[idx].Position;
            if (pos.Length() < 280f) return;
            Vector2 aim = pos;
            for (int k = 0; k < 4; k++) aim = arena.Abyss!.NextRoutePoint(aim, arena.World.Topology!.Elevation);
            host.SubmitInput(new InputCmd { Tick = host.Tick, PlayerId = 0, Move = Vector2.Normalize(aim - pos), Aim = Vector2.UnitX });
            host.Step();
        }
        Assert.Fail($"Stuck at {arena.World.Attractors[idx].Position}");
    }

    [Fact]
    public void Respawn_Returns_To_The_Protected_Arrival_Point()
    {
        var (host, player, arena, idx) = InArea2();
        arena.World.Attractors[idx].Position = new Vector2(200f, 150f);
        for (int i = 1; i < arena.World.BodyCount; i++)
            if (arena.World.Bodies[i].Class == BodyClass.Hazard)
            {
                arena.World.Bodies[i].Position = arena.Abyss!.ArrivalPoint; // a drifter camping the spawn
                break;
            }
        int respawns = player.RespawnsLeft;
        player.Log10Mass = ScaleTiers.FloorLog10Mass(2) - 3.0;
        for (int t = 0; t < 5 && player.RespawnsLeft == respawns; t++) host.Step();

        Assert.Equal(respawns - 1, player.RespawnsLeft);
        Assert.True(player.Alive);
        Assert.Equal(2, player.TierIndex);
        Assert.True(Vector2.Distance(arena.World.Attractors[idx].Position, arena.Abyss!.ArrivalPoint) < 15f);
        Assert.True(arena.World.Attractors[idx].InvulnTicks > 150);
        for (int i = 1; i < arena.World.BodyCount; i++)
        {
            ref readonly var b = ref arena.World.Bodies[i];
            if (b.Alive != 0 && b.Class == BodyClass.Hazard)
                Assert.True(Vector2.Distance(b.Position, arena.Abyss.ArrivalPoint) > 150f);
        }
    }

    [Fact]
    public void One_Behemoth_Makes_One_Drone_And_Its_Tentacles_Become_Food()
    {
        var (host, player, arena, idx) = InArea2();
        ParkFarFromBoss(arena, idx);
        SetProgress(player, 0.6);
        host.Step();
        Assert.Equal(Area2Stage.BreakBehemoth, arena.AbyssStage);
        var tentacles = new List<uint>();
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            ref var b = ref arena.World.Bodies[i];
            if (b.Alive == 0 || b.VisualType != AbyssalVisual.AbyssalBehemoth || i == Boss) continue;
            b.Strain = 5f; // enough to turn every limb into a drone under the shared rule
            tentacles.Add(b.EntityId);
        }
        Assert.Equal(8, tentacles.Count);

        arena.Abyss!.BossIntegrity = 0f;
        host.Step();

        Assert.Equal(1, CountVisual(arena, AbyssalVisual.ContainmentDrone));
        Assert.Equal(AbyssalVisual.ContainmentDrone, arena.World.Bodies[Boss].VisualType);
        Assert.Equal(Area2Stage.DestroyDrone, arena.AbyssStage);
        int freed = 0;
        for (int i = 0; i < arena.World.BodyCount; i++)
        {
            ref readonly var b = ref arena.World.Bodies[i];
            if (b.Alive == 0 || !tentacles.Contains(b.EntityId)) continue;
            Assert.Equal(BodyClass.Sub, b.Class);
            Assert.True(b.MassResistance < 2f, "Tentacles must be edible at any size.");
            freed++;
        }
        Assert.Equal(8, freed);
        for (int t = 0; t < 300; t++) host.Step();
        Assert.Equal(1, CountVisual(arena, AbyssalVisual.ContainmentDrone));
    }

    [Fact]
    public void Growing_Alone_Cannot_Skip_The_Boss()
    {
        var (host, player, arena, idx) = InArea2();
        for (int t = 0; t < 600; t++)
        {
            ParkFarFromBoss(arena, idx);
            player.Log10Mass = ScaleTiers.FloorLog10Mass(3) + 2.0;
            player.StabilizationTicks = Singularity.RequiredStabilizationTicks;
            player.ApexConsumedInTier = true;
            host.Step();
        }
        Assert.Equal(2, player.TierIndex);
        Assert.True(player.Log10Mass < ScaleTiers.FloorLog10Mass(3));
        Assert.Equal(Area2Stage.BreakBehemoth, arena.AbyssStage);
        Assert.Equal(MatchOutcome.Ongoing, host.Outcome);
    }

    [Fact]
    public void Behemoth_Ignores_A_Player_Who_Has_Not_Fed()
    {
        var (host, player, arena, idx) = InArea2();
        for (int t = 0; t < 240; t++)
        {
            SetProgress(player, 0.1);
            arena.World.Attractors[idx].Position = new Vector2(150f, 0f);
            arena.World.Bodies[Boss].Strain = 5f;
            arena.World.Bodies[Boss].ArmorPlates = 0;
            host.Step();
        }
        Assert.Equal(Area2Stage.Feed, arena.AbyssStage);
        Assert.Equal(1f, arena.Abyss!.BossIntegrity);
        Assert.Equal(1, CountVisual(arena, AbyssalVisual.AbyssalBehemoth) - 8);
    }

    [Fact]
    public void Clearing_Area_2_Wins_And_Says_Which_Area()
    {
        var (host, player, arena, idx) = InArea2();
        SetProgress(player, 0.6);
        host.Step();
        arena.Abyss!.BossIntegrity = 0f;
        host.Step();
        for (int t = 0; t <= Area2Tuning.DroneIntroTicks + 5; t++) host.Step();
        Assert.Equal(MatchOutcome.Ongoing, host.Outcome);
        arena.Abyss.BossIntegrity = 0f;
        // The cracked drone has to be swallowed by the real consumption rules.
        for (int t = 0; t < 1200 && host.Outcome == MatchOutcome.Ongoing; t++)
        {
            Vector2 to = arena.World.Bodies[Boss].Position;
            if (t == 0) arena.World.Attractors[idx].Position = to + new Vector2(180f, 0f);
            Vector2 d = to - arena.World.Attractors[idx].Position;
            host.SubmitInput(new InputCmd { Tick = host.Tick, PlayerId = 0, Move = d.LengthSquared() > 1f ? Vector2.Normalize(d) : default, Aim = Vector2.UnitX });
            host.Step();
        }
        Assert.Equal(Area2Stage.Cleared, arena.AbyssStage);
        Assert.Equal(MatchOutcome.VictoryAreaCleared, host.Outcome);
        Assert.Equal(2, host.ClearedArea);
        Assert.Equal(player.Id, host.WinnerId);
    }

    [Fact]
    public void A_Host_Limited_To_Area_1_Still_Ends_At_The_Rift()
    {
        var (host, player) = NewRun();
        host.FinalCampaignArea = 1;
        StandInOpenRift(host, player);
        host.Step();
        Assert.Equal(MatchOutcome.VictoryAreaCleared, host.Outcome);
        Assert.Equal(1, host.ClearedArea);
        Assert.Equal(1, player.TierIndex);
    }

    [Fact]
    public void Controls_Do_Not_Change_In_Area_2()
    {
        var (host, player, arena, idx) = InArea2();
        Assert.True(arena.IsCampaign);
        Assert.Null(arena.StadiumMap);
        player.Cooldowns[(int)SkillId.WarpBlink] = 0;
        player.Cooldowns[(int)SkillId.QuasarJetBeam] = 0;
        player.PrevButtons = 0;
        host.SubmitInput(new InputCmd { Tick = host.Tick, PlayerId = 0, Aim = Vector2.UnitX, Buttons = InputCmd.BtnMobility | InputCmd.BtnUltimate });
        host.Step();
        Assert.Equal((int)(180 * player.Stats.CooldownMult), player.Cooldowns[(int)SkillId.WarpBlink] + 1);
        Assert.Equal((int)(1200 * player.Stats.CooldownMult), player.Cooldowns[(int)SkillId.QuasarJetBeam] + 1);
        Assert.InRange(player.JetTicks, 1, (int)(90 * player.Stats.JetDurationMult));
    }

    [Fact]
    public void Blink_Stops_At_Unbroken_Walls_And_Passes_Broken_Ones()
    {
        var world = new Arena(2, 42UL, ruleset: ArenaRuleset.CampaignStadium).World;
        Vector2 from = world.Campaign!.ArrivalPoint;
        Vector2 dir = Vector2.Normalize(-from), side = new(-dir.Y, dir.X);
        float open = Vector2.Distance(from, world.ResolveBlinkEndpoint(from, from + dir * 60f, 10f));
        Assert.True(open > 55f, $"Arrival should be open water, blinked {open}");

        ref var wall = ref world.Walls[0];
        wall.Kind = WallKind.SolidBasalt;
        wall.Broken = 0;
        wall.Thickness = 10f;
        wall.Start = from + dir * 40f - side * 100f;
        wall.End = from + dir * 40f + side * 100f;
        float blocked = Vector2.Distance(from, world.ResolveBlinkEndpoint(from, from + dir * 60f, 10f));
        Assert.True(blocked < 40f, $"Blinked {blocked} through a wall");
        wall.Broken = 1;
        Assert.True(Vector2.Distance(from, world.ResolveBlinkEndpoint(from, from + dir * 60f, 10f)) > 55f);
    }

    [Fact]
    public void Same_Seed_And_Inputs_Give_The_Same_Result_Across_The_Crossing()
    {
        static (ulong, ulong) Run()
        {
            var (host, player) = NewRun(77UL);
            StandInOpenRift(host, player);
            for (int t = 0; t < 1500; t++)
            {
                float a = t * 0.013f;
                host.SubmitInput(new InputCmd
                {
                    Tick = host.Tick, PlayerId = 0, Move = new Vector2(MathF.Cos(a), MathF.Sin(a)), Aim = new Vector2(MathF.Sin(a), MathF.Cos(a)),
                    Buttons = (ushort)(t % 70 == 0 ? InputCmd.BtnMobility : t % 50 == 0 ? InputCmd.BtnLash : t % 40 == 0 ? InputCmd.BtnDraft1 : 0),
                });
                host.Step();
            }
            Assert.Equal(2, player.TierIndex);
            var (arena, _) = host.SlotOf(player.Id);
            ulong h = 14695981039346656037UL;
            void Mix(ulong v) => h = (h ^ v) * 1099511628211UL;
            for (int i = 0; i < arena.World.BodyCount; i++)
            {
                ref readonly var b = ref arena.World.Bodies[i];
                Mix(BitConverter.SingleToUInt32Bits(b.Position.X));
                Mix(BitConverter.SingleToUInt32Bits(b.Position.Y));
                Mix(b.Alive);
            }
            return (h, BitConverter.DoubleToUInt64Bits(player.Log10Mass));
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Area_2_Ticks_Allocate_Nothing()
    {
        var host = new SimHost(42UL, ruleset: ArenaRuleset.CampaignStadium) { Mode = IntegratorMode.Sequential };
        var player = host.AddSingularity(Archetype.SchwarzschildMaw, false);
        StandInOpenRift(host, player);
        host.Step();
        var (arena, idx) = host.SlotOf(player.Id);
        SetProgress(player, 0.6);
        void Drive(int ticks)
        {
            for (int t = 0; t < ticks; t++)
            {
                arena.World.Attractors[idx].Position = new Vector2(220f, 40f);
                host.SubmitInput(new InputCmd { Tick = host.Tick, PlayerId = 0, Aim = -Vector2.UnitX, Buttons = (ushort)(t % 40 == 0 ? InputCmd.BtnLash : 0) });
                host.Step();
            }
        }
        Drive(400);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Drive(200);
        arena.Abyss!.BossIntegrity = 0f; // include the Behemoth breaking open
        Drive(400);
        long used = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(Area2Stage.DestroyDrone, arena.AbyssStage);
        Assert.Equal(0, used);
    }

    [Fact]
    public void Classic_Area_2_Has_No_Campaign_State_And_Keeps_Its_Walls()
    {
        var classic = new Arena(2, 42UL);
        Assert.False(classic.IsCampaign);
        Assert.Null(classic.Abyss);
        var shared = TierSpawner.GenerateTopology(42UL, 2, TierSpawner.DefaultCount);
        Assert.Equal(shared.WallCount, classic.World.WallCount);
        for (int w = 0; w < shared.WallCount; w++)
        {
            Assert.Equal(shared.Walls[w].Start, classic.World.Walls[w].Start);
            Assert.Equal(shared.Walls[w].End, classic.World.Walls[w].End);
            Assert.Equal(shared.Walls[w].Kind, classic.World.Walls[w].Kind);
        }

        var host = new SimHost(42UL);
        var p = host.AddSingularity(Archetype.SchwarzschildMaw, false);
        p.Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.01;
        p.AscendPending = true;
        host.Step();
        var (arena, idx) = host.SlotOf(p.Id);
        Assert.Equal(2, p.TierIndex);
        Assert.Equal(ArenaRuleset.ClassicArena, arena.Ruleset);
        Assert.True(arena.World.Attractors[idx].Position.Length() < 200f, "Classic still arrives at a tenth of the old position.");
        Assert.Equal(0, host.ClearedArea);
    }

    [Theory]
    [InlineData(617682UL)] // on this seed the cracked drone used to lodge at (-451, -525)
    [InlineData(42UL)]
    public void A_Cracked_Drone_Always_Comes_Back_From_Behind_Rock(ulong seed)
    {
        var (host, _, arena, idx) = InArea2(seed);
        arena.Abyss!.BossIntegrity = 0f;
        for (int t = 0; t < Area2Tuning.DroneIntroTicks + 30; t++) { ParkFarFromBoss(arena, idx); host.Step(); }
        Assert.True(arena.Abyss.DroneAgeTicks > 0);
        for (int spot = 0; spot < 4; spot++)
        {
            arena.Abyss.BossIntegrity = 0f;
            arena.World.Bodies[Boss].Position = spot switch { 0 => new Vector2(-451f, -525f), 1 => new Vector2(560f, 480f), 2 => new Vector2(-600f, 300f), _ => new Vector2(320f, -620f) };
            arena.World.Bodies[Boss].Velocity = Vector2.Zero;
            for (int t = 0; t < 900; t++)
            {
                // Stand out of its reach, on the far side of the map.
                arena.World.Attractors[idx].Position = -Vector2.Normalize(arena.World.Bodies[Boss].Position + new Vector2(0.1f, 0f)) * 1000f;
                arena.World.Attractors[idx].Velocity = Vector2.Zero;
                host.Step();
            }
            Assert.True(arena.World.Bodies[Boss].Position.Length() < 60f, $"spot {spot}: still at {arena.World.Bodies[Boss].Position}");
        }
    }

    [Fact]
    public void Schools_Return_Out_Of_Sight_When_The_Water_Is_Empty()
    {
        var (host, _, arena, idx) = InArea2();
        for (int i = 0; i < arena.World.BodyCount; i++)
            if (arena.World.Bodies[i].Class == BodyClass.Sub) arena.World.Bodies[i].Alive = 0;
        ParkFarFromBoss(arena, idx);
        var home = arena.Abyss!.ArrivalPoint;
        int returned = 0;
        for (int t = 0; t < Area2Tuning.SchoolPeriodTicks * 20 && returned == 0; t++)
        {
            host.Step();
            for (int i = 0; i < arena.World.BodyCount; i++)
            {
                ref readonly var b = ref arena.World.Bodies[i];
                if (b.Alive == 0 || b.Class != BodyClass.Sub) continue;
                returned++;
                Assert.True(Vector2.Distance(b.Position, home) > 300f, "A school appeared in view.");
            }
        }
        Assert.True(returned > 0);
    }

    [Fact]
    public void The_Player_Can_Drop_Off_A_Ledge_But_Not_Climb_One()
    {
        var (_, _, arena, _) = InArea2();
        var grid = arena.World.Topology!.Elevation;
        for (int y = 1; y < ElevationGrid.Dim - 1; y++)
            for (int x = 1; x < ElevationGrid.Dim - 1; x++)
            {
                Vector2 low = ElevationGrid.CellCenter(x, y), high = ElevationGrid.CellCenter(x + 1, y);
                if (!grid.IsDropToLowerGround(high, low) || grid.CanTraverseStep(high, low, 5f, out _, out _)) continue;
                Assert.False(grid.IsDropToLowerGround(low, high));
                Assert.False(grid.CanTraverseStep(low, high, 5f, out _, out _));
                return;
            }
        Assert.Fail("No ledge found on this seed.");
    }
}
