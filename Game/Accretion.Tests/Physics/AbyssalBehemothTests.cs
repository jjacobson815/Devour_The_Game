using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.Physics;

public class AbyssalBehemothTests
{
    [Fact]
    public void Behemoth_EmitsAcousticShockwaveEvery180Ticks()
    {
        var world = new GravityWorld(2, 444UL);
        world.Bodies[0] = new AttractableBody
        {
            Alive = 1,
            Class = BodyClass.Apex,
            VisualType = AbyssalVisual.AbyssalBehemoth,
            Position = Vector2.Zero,
            Mass = 80f
        };
        world.Bodies[1] = new AttractableBody
        {
            Alive = 1,
            Position = new Vector2(100f, 0f),
            Velocity = Vector2.Zero,
            Mass = 1f
        };
        world.BodyCount = 2;
        world.Tick = 179; // next step will be tick 180

        world.Step();
        Assert.True(world.Bodies[1].Velocity.X > 0.5f, "Shockwave should push body outward");
    }

    [Fact]
    public void Behemoth_TransitionsToDroneAtHalfIntegrity()
    {
        var world = new GravityWorld(2, 555UL);
        world.Bodies[0] = new AttractableBody
        {
            Alive = 1,
            Class = BodyClass.Apex,
            VisualType = AbyssalVisual.AbyssalBehemoth,
            Position = Vector2.Zero,
            Mass = 80f,
            Strain = 0.55f // crossed 50% threshold
        };
        world.BodyCount = 1;

        world.Step();
        Assert.Equal(AbyssalVisual.ContainmentDrone, world.Bodies[0].VisualType);
        Assert.Equal(45f, world.Bodies[0].Mass);
    }
}
