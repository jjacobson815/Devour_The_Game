using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.Physics;

public class AbyssalPhysicsTests
{
    [Fact]
    public void ThermalVent_AppliesDirectionalImpulse()
    {
        var world = new GravityWorld(2, 111UL);
        var map = AbyssalTrenchGenerator.Generate(111UL);
        world.BindAbyssalMap(map);

        // Place a body inside vent 0 plume
        var vent = map.Vents[0];
        world.Bodies[1] = new AttractableBody
        {
            Alive = 1,
            Position = vent.Position + vent.PlumeDirection * 20f,
            Velocity = Vector2.Zero,
            Mass = 1.0f
        };
        world.BodyCount = 2;

        world.Step();
        Assert.True(world.Bodies[1].Velocity.LengthSquared() > 0.01f);
        // Verify velocity aligns positively with plume direction
        Assert.True(Vector2.Dot(world.Bodies[1].Velocity, vent.PlumeDirection) > 0f);
    }

    [Fact]
    public void CoralBarrier_BouncesAttractorWhenBelowThreshold()
    {
        var world = new GravityWorld(2, 222UL);
        var map = AbyssalTrenchGenerator.Generate(222UL);
        world.BindAbyssalMap(map);

        // Place attractor heading straight toward unbroken barrier 0
        var b = map.Barriers[0];
        Vector2 mid = (b.Start + b.End) * 0.5f;
        Vector2 tangent = b.End - b.Start;
        Vector2 normal = Vector2.Normalize(new Vector2(-tangent.Y, tangent.X));

        world.Attractors[0] = new Attractor
        {
            Active = 1,
            Position = mid + normal * 10f,
            Velocity = -normal * 20f,
            HorizonRadius = 6.0f,
            PullThreshold = 1.0f // below barrier mass resistance (2.5f+)
        };
        world.AttractorCount = 1;

        world.Step();
        // Velocity along normal should now be reflected / reversed (bounced)
        Assert.True(Vector2.Dot(world.Attractors[0].Velocity, normal) > 0f);
    }
}
