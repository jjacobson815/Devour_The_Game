using System;
using System.Linq;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Tests.World;
using Xunit;
using Xunit.Abstractions;

namespace Accretion.Tests;

[Collection("Whole runs")]
public class MouseControlTests
{
    private readonly ITestOutputHelper _out;
    public MouseControlTests(ITestOutputHelper output) => _out = output;

    private static (SimHost host, Singularity player) Campaign()
    {
        var host = new SimHost(20261106UL, ruleset: ArenaRuleset.CampaignStadium) { Mode = IntegratorMode.Sequential };
        return (host, host.AddSingularity(Archetype.KerrVortex, false));
    }

    private static ClickOrder Tick(SimHost host, Singularity player, ClickCommander clicks, bool held, Vector2 cursor, int hovered = -1, bool steering = false)
    {
        var (arena, idx) = host.SlotOf(player.Id);
        var order = clicks.Step(arena, idx, player, held, cursor, hovered, steering);
        host.SubmitInput(new InputCmd
        {
            Tick = host.Tick, PlayerId = (byte)player.Id, Move = order.Move, Aim = order.Lash ? order.Aim : Vector2.UnitX,
            Buttons = order.Lash ? InputCmd.BtnLash : (ushort)0,
        });
        host.Step();
        return order;
    }

    private static Vector2 Position(SimHost host, Singularity player)
    {
        var (arena, idx) = host.SlotOf(player.Id);
        return arena.World.Attractors[idx].Position;
    }

    private static int NearestEnemy(SimHost host, Singularity player, float minDistance)
    {
        var world = host.SlotOf(player.Id).Item1.World;
        Vector2 me = Position(host, player);
        return Enumerable.Range(0, world.BodyCount)
            .Where(i => ClickCommander.IsEnemy(world, i, world.Attractors[0].PullThreshold) && Vector2.Distance(world.Bodies[i].Position, me) > minDistance)
            .OrderBy(i => Vector2.DistanceSquared(world.Bodies[i].Position, me)).First();
    }

    /// <summary>For each anchor, a spot beside it with room to stand: on solid ground and clear of walls.</summary>
    private static Vector2[] BesideAnchors(SimHost host)
    {
        var world = host.GetArena(1).World;
        return host.GetArena(1).StadiumMap!.AnchorEntityIds
            .Select(id => Enumerable.Range(0, world.BodyCount).Where(i => world.Bodies[i].EntityId == id).Select(i => world.Bodies[i].Position).First())
            .Select(anchor => Enumerable.Range(0, 16).Select(k => anchor + 60f * new Vector2(MathF.Cos(k * MathF.Tau / 16f), MathF.Sin(k * MathF.Tau / 16f)))
                .First(p => HasRoom(world, p))).ToArray();
    }

    private static bool CrossesChasm(GravityWorld world, Vector2 from, Vector2 to) => Enumerable.Range(0, 200).Any(i =>
    {
        world.Topology!.Elevation.GetBand(Vector2.Lerp(from, to, i / 200f), out var flags);
        return (flags & CellWalkFlags.ChasmVoid) != 0 && (flags & CellWalkFlags.Bridge) == 0;
    });

    private static bool HasRoom(GravityWorld world, Vector2 p)
    {
        world.Topology!.Elevation.GetBand(p, out var flags);
        if ((flags & CellWalkFlags.Walkable) == 0 || (flags & CellWalkFlags.ChasmVoid) != 0) return false;
        for (int w = 0; w < world.WallCount; w++)
        {
            Vector2 a = world.Walls[w].Start, ab = world.Walls[w].End - a;
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-4f), 0f, 1f);
            if (Vector2.Distance(p, a + ab * t) < 45f) return false;
        }
        return true;
    }

    [Fact]
    public void One_Click_Walks_Between_All_Anchors_Around_The_Chasms()
    {
        int count = BesideAnchors(Campaign().host).Length, acrossChasms = 0;
        for (int from = -1; from < count; from++)
            for (int to = 0; to < count; to++)
            {
                if (from == to) continue;
                var (host, player) = Campaign();
                var world = host.GetArena(1).World;
                Vector2[] spots = BesideAnchors(host);
                if (from >= 0) host.Place(player.Id, 1, spots[from]);
                var clicks = new ClickCommander();
                if (CrossesChasm(world, Position(host, player), spots[to])) acrossChasms++;
                clicks.Press(world, spots[to], -1);
                float closest = float.MaxValue;
                for (int t = 0; t < 60 * 60 && clicks.IsWalking; t++)
                {
                    Tick(host, player, clicks, held: false, Vector2.Zero);
                    closest = MathF.Min(closest, Vector2.Distance(Position(host, player), spots[to]));
                }
                _out.WriteLine($"{from} to {to}: closest {closest:0.0} after {host.Tick / 60.0:0.0} s");
                Assert.True(closest < 40f, $"{from} to {to}: stopped {closest:0} away after {host.Tick / 60.0:0} s");
                Assert.False(clicks.IsWalking);
            }
        Assert.True(acrossChasms > 0, "No straight line in this test crosses a chasm, so it proves nothing.");
    }

    [Fact]
    public void Clicking_An_Enemy_Walks_Into_Reach_And_Lashes_Once()
    {
        var (host, player) = Campaign();
        var world = host.GetArena(1).World;
        int enemy = NearestEnemy(host, player, ClickCommander.AttackRange + 60f);
        var clicks = new ClickCommander();
        clicks.Press(world, world.Bodies[enemy].Position, enemy);
        int lashes = 0;
        bool walkedFirst = false;
        for (int t = 0; t < 1200; t++)
        {
            var order = Tick(host, player, clicks, held: false, Vector2.Zero);
            if (lashes == 0 && order.Move != Vector2.Zero) walkedFirst = true;
            if (order.Lash) lashes++;
        }
        Assert.True(walkedFirst);
        Assert.Equal(1, lashes);
        Assert.Equal(-1, clicks.TargetIndex);
    }

    [Fact]
    public void Holding_The_Button_Keeps_Lashing_As_Fast_As_The_Cooldown_Allows()
    {
        var (host, player) = Campaign();
        var clicks = new ClickCommander();
        clicks.PressStandStill(host.GetArena(1).World);
        int lashes = 0;
        for (int t = 0; t < 300; t++)
            if (Tick(host, player, clicks, held: true, new Vector2(1000f, 0f)).Lash) lashes++;
        // 300 ticks at a 27 tick cooldown is about eleven; a held button used to give one.
        Assert.InRange(lashes, 9, 14);
        Tick(host, player, clicks, held: false, Vector2.Zero);
        for (int t = 0; t < 60; t++) Assert.False(Tick(host, player, clicks, held: false, Vector2.Zero).Lash);
    }

    [Fact]
    public void Steering_With_Keys_Ends_A_Walk_And_Never_Fights_The_Mouse()
    {
        var (host, player) = Campaign();
        var clicks = new ClickCommander();
        clicks.Press(host.GetArena(1).World, Position(host, player) + new Vector2(300f, 0f), -1);
        Assert.NotEqual(Vector2.Zero, Tick(host, player, clicks, held: false, Vector2.Zero).Move);
        Assert.Equal(Vector2.Zero, Tick(host, player, clicks, held: false, Vector2.Zero, steering: true).Move);
        Assert.False(clicks.IsWalking);
    }

    [Fact]
    public void The_First_Click_In_A_New_World_Counts_And_Old_Ones_Do_Not()
    {
        var (host, player) = Campaign();
        var clicks = new ClickCommander();
        clicks.Press(host.GetArena(1).World, Position(host, player) + new Vector2(300f, 0f), -1);
        Tick(host, player, clicks, held: false, Vector2.Zero);

        var (next, nextPlayer) = Campaign();
        Assert.Equal(Vector2.Zero, Tick(next, nextPlayer, clicks, held: false, Vector2.Zero).Move);
        Assert.False(clicks.IsWalking);

        var (third, thirdPlayer) = Campaign();
        clicks.Cancel();
        clicks.Press(third.GetArena(1).World, Position(third, thirdPlayer) + new Vector2(300f, 0f), -1);
        Assert.NotEqual(Vector2.Zero, Tick(third, thirdPlayer, clicks, held: false, Vector2.Zero).Move);

        var (fourth, fourthPlayer) = Campaign();
        clicks.PressStandStill(fourth.GetArena(1).World);
        Assert.True(Tick(fourth, fourthPlayer, clicks, held: false, new Vector2(1000f, 0f)).Lash);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_Blink_Ends_An_Old_Click_But_Not_A_Held_Button(bool onEnemy, bool held)
    {
        var (host, player) = Campaign();
        var world = host.GetArena(1).World;
        int enemy = NearestEnemy(host, player, ClickCommander.AttackRange + 60f);
        Vector2 goal = world.Bodies[enemy].Position;
        var clicks = new ClickCommander();
        clicks.Press(world, goal, onEnemy ? enemy : -1);
        Assert.NotEqual(Vector2.Zero, Tick(host, player, clicks, held, goal, onEnemy ? enemy : -1).Move);
        clicks.StopWalking(held);
        Assert.Equal(held, Tick(host, player, clicks, held, goal, onEnemy ? enemy : -1).Move != Vector2.Zero);
    }

    [Fact]
    public void A_Click_On_A_Place_Nobody_Can_Reach_Is_Given_Up()
    {
        var (host, player) = Campaign();
        var clicks = new ClickCommander();
        clicks.Press(host.GetArena(1).World, new Vector2(0f, 5000f), -1);
        for (int t = 0; t < 60 * 60 && clicks.IsWalking; t++) Tick(host, player, clicks, held: false, Vector2.Zero);
        Assert.False(clicks.IsWalking);
    }

    [Fact]
    public void Walking_Allocates_Nothing_And_Finds_Routes_Quickly()
    {
        var (host, player) = Campaign();
        var (arena, idx) = host.SlotOf(player.Id);
        var clicks = new ClickCommander();
        Vector2[] spots = BesideAnchors(host);
        host.Place(player.Id, 1, spots[0]);
        clicks.Press(arena.World, spots[1], -1);
        for (int t = 0; t < 200; t++) clicks.Step(arena, idx, player, true, spots[1 + t % 2], -1, false);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        // A new far goal every tick is the worst case: every step works out a new route.
        for (int t = 0; t < 200; t++) clicks.Step(arena, idx, player, true, spots[1 + t % 2], -1, false);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double ms = clock.Elapsed.TotalMilliseconds / 200;
        _out.WriteLine($"{ms:0.000} ms per new route, {bytes} bytes");
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void Keys_Trade_Places_Instead_Of_Doing_Two_Things()
    {
        var b = new ControlBindings();
        int blink = b.SlotOf(SlotAction.Blink), quasar = b.SlotOf(SlotAction.Quasar);
        int blinkKey = b.KeyOf(blink), quasarKey = b.KeyOf(quasar);
        b.SetKey(blink, quasarKey);
        Assert.Equal(quasarKey, b.KeyOf(blink));
        Assert.Equal(blinkKey, b.KeyOf(quasar));
        Assert.Equal(ControlBindings.KeyCount, Enumerable.Range(0, ControlBindings.KeyCount).Select(b.KeyOf).Distinct().Count());
    }

    [Fact]
    public void Bindings_Survive_Saving_And_Damaged_Lists_Are_Refused()
    {
        var b = new ControlBindings();
        b.Assign(2, SlotAction.Quasar);
        b.SetKey(5, 'F');
        var loaded = new ControlBindings();
        Assert.True(loaded.TryLoad(b.ToNumbers()));
        Assert.Equal(b.ToNumbers(), loaded.ToNumbers());

        int[] twice = b.ToNumbers();
        twice[1] = twice[0];
        int[] unknownSkill = b.ToNumbers();
        unknownSkill[^1] = 99;
        foreach (var bad in new[] { null, Array.Empty<int>(), twice, unknownSkill })
            Assert.False(loaded.TryLoad(bad));
        Assert.False(loaded.TryLoad(b.ToNumbers(), key => key != 'F'));
        Assert.Equal(b.ToNumbers(), loaded.ToNumbers());
    }

    [Fact]
    public void Presets_Put_The_Click_Where_They_Say()
    {
        var b = new ControlBindings();
        Assert.Equal(SlotAction.MoveAttack, b.ActionOf(0));
        b.SetKey(3, 'F');
        b.UseKeyboardPreset();
        Assert.Equal(SlotAction.Lash, b.ActionOf(0));
        Assert.Equal(' ', b.KeyOf(3));
        Assert.Equal(-1, b.SlotOf(SlotAction.MoveAttack));
    }
}
