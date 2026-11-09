using System.Numerics;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

public class AbyssalTrenchGeneratorTests
{
    [Fact]
    public void Generate_ProducesValidSplineAndVents()
    {
        var map = AbyssalTrenchGenerator.Generate(1337UL, 1200f);
        Assert.InRange(map.SplinePointCount, 5, AbyssalTrenchMap.MaxSplinePoints);
        Assert.InRange(map.VentCount, 6, AbyssalTrenchMap.MaxVents);
        Assert.InRange(map.BarrierCount, 12, AbyssalTrenchMap.MaxCoralSegments);

        // Determinism check
        var map2 = AbyssalTrenchGenerator.Generate(1337UL, 1200f);
        Assert.Equal(map.SplinePointCount, map2.SplinePointCount);
        Assert.Equal(map.TrenchSpline[0], map2.TrenchSpline[0]);
        Assert.Equal(map.Vents[0].Position, map2.Vents[0].Position);
    }

    [Fact]
    public void Generate_HasNavigableFissureGaps()
    {
        var map = AbyssalTrenchGenerator.Generate(4242UL, 1200f);
        int gapCount = 0;
        for (int i = 0; i < map.BarrierCount; i++)
        {
            if (map.Barriers[i].HasNavigableGap) gapCount++;
        }
        Assert.InRange(gapCount, 2, 6);
    }
}
