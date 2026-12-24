using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

public class RunCauseOfDeathTests
{
    /// <summary>A player on the last life, just above the collapse floor, in an Area 2 with nothing in it.</summary>
    private static (SimHost host, Singularity player, GravityWorld world, RunCauseOfDeathTracker tracker) AboutToCollapse(double margin = 0.005)
    {
        var host = new SimHost(42UL, bodiesPerTier: 40, ArenaRuleset.ClassicArena);
        var player = host.AddSingularity(Archetype.KerrVortex, false, 2, Vector2.Zero);
        var world = host.GetArena(2).World;
        Empty(world);
        player.RespawnsLeft = 0;
        SetMass(player, world, margin);
        var tracker = new RunCauseOfDeathTracker();
        tracker.Reset(host, player.Id);
        return (host, player, world, tracker);
    }

    private static void SetMass(Singularity player, GravityWorld world, double margin) =>
        player.Log10Mass = world.Attractors[0].Log10Mass = Arena.CriticalMassFloor(2) + margin;

    private static void Empty(GravityWorld world)
    {
        for (int i = 0; i < world.BodyCount; i++) world.Bodies[i].Alive = 0;
        world.WallCount = 0;
        world.ZoneCount = 0;
    }

    private static void ThrowAtRock(GravityWorld world)
    {
        world.Walls[0] = new TerrainWallSegment { Start = new Vector2(60f, -300f), End = new Vector2(60f, 300f), Thickness = 20f, Kind = WallKind.SolidBasalt };
        world.WallCount = 1;
        // Close enough that drag can't slow the player down below a crash before the rock is reached.
        world.Attractors[0].Position = new Vector2(45f - world.Attractors[0].HorizonRadius, 0f);
        world.Attractors[0].Velocity = new Vector2(900f, 0f);
        world.Attractors[0].InvulnTicks = 0;
    }

    private static void StepUntilDead(SimHost host, Singularity player, RunCauseOfDeathTracker tracker, int ticks)
    {
        for (int t = 0; t < ticks && player.Alive; t++)
        {
            host.Step();
            tracker.Tick(host, player.Id);
        }
    }

    [Fact]
    public void A_Fatal_Crash_Names_The_Rock_And_Nobody_Else()
    {
        var (host, player, world, tracker) = AboutToCollapse();
        ThrowAtRock(world);
        StepUntilDead(host, player, tracker, 60);
        Assert.False(player.Alive);
        Assert.Equal("Slammed into solid rock at high speed", tracker.LastCauseOfDeath);
    }

    [Fact]
    public void A_Fatal_Pressure_Pulse_Is_Named_Although_The_Player_Is_Already_Gone()
    {
        var (host, player, world, tracker) = AboutToCollapse();
        world.Zones[0] = new EnvironmentalZone { Active = 1, Radius = 260f, Kind = HazardZoneKind.CrushingPressure, PulsePeriodTicks = 30 };
        world.ZoneCount = 1;
        StepUntilDead(host, player, tracker, 60);
        Assert.False(player.Alive);
        Assert.Equal(0, world.Attractors[0].Active);
        Assert.StartsWith("Crushed by Deep-Trench Pressure", tracker.LastCauseOfDeath);
    }

    [Fact]
    public void An_Earlier_Crash_Is_Not_Blamed_For_A_Later_Collapse()
    {
        var (host, player, world, tracker) = AboutToCollapse(margin: 2.0);
        double before = player.Log10Mass;
        ThrowAtRock(world);
        StepUntilDead(host, player, tracker, 60);
        Assert.True(player.Alive);
        Assert.True(player.Log10Mass < before - 0.01, "The crash must have cost mass.");

        Empty(world);
        SetMass(player, world, -0.01);
        StepUntilDead(host, player, tracker, 5);
        Assert.False(player.Alive);
        Assert.Null(tracker.LastCauseOfDeath);
    }

    [Fact]
    public void A_Pulse_That_Is_Only_Due_On_The_Next_Tick_Is_Not_Blamed()
    {
        var (host, player, world, tracker) = AboutToCollapse();
        world.Zones[0] = new EnvironmentalZone { Active = 1, Radius = 260f, Kind = HazardZoneKind.CrushingPressure, PulsePeriodTicks = 30, PhaseOffsetTicks = 1000 * 30 - (int)(world.Tick + 1) };
        world.ZoneCount = 1;
        SetMass(player, world, -0.01);
        host.Step();
        tracker.Tick(host, player.Id);
        Assert.False(player.Alive);
        Assert.Null(tracker.LastCauseOfDeath);
    }

    [Fact]
    public void A_Flare_Blocked_By_Rock_Is_Not_Blamed_For_The_Pressure()
    {
        var (host, player, world, tracker) = AboutToCollapse();
        Vector2 at = world.Attractors[0].Position;
        // Both pulse together and the flare comes first in the list, but the rock keeps it off the player.
        world.Zones[0] = new EnvironmentalZone { Active = 1, Center = at + new Vector2(400f, 0f), Radius = 900f, ForceMagnitude = 50f, Kind = HazardZoneKind.SolarFlareSweep, PulsePeriodTicks = 30 };
        world.Zones[1] = new EnvironmentalZone { Active = 1, Center = at, Radius = 260f, Kind = HazardZoneKind.CrushingPressure, PulsePeriodTicks = 30 };
        world.ZoneCount = 2;
        world.Walls[0] = new TerrainWallSegment { Start = at + new Vector2(200f, -300f), End = at + new Vector2(200f, 300f), Thickness = 20f, Kind = WallKind.SolidBasalt };
        world.WallCount = 1;
        StepUntilDead(host, player, tracker, 60);
        Assert.False(player.Alive);
        Assert.StartsWith("Crushed by Deep-Trench Pressure", tracker.LastCauseOfDeath);
    }

    [Fact]
    public void A_Flare_That_Reaches_The_Player_Is_Named()
    {
        var (host, player, world, tracker) = AboutToCollapse();
        world.Zones[0] = new EnvironmentalZone { Active = 1, Radius = 900f, ForceMagnitude = 50f, Kind = HazardZoneKind.SolarFlareSweep, PulsePeriodTicks = 30 };
        world.ZoneCount = 1;
        StepUntilDead(host, player, tracker, 60);
        Assert.False(player.Alive);
        Assert.Equal("Scorched by a Solar Flare Sweep", tracker.LastCauseOfDeath);
    }
}
