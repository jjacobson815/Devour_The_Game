using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests.World;

public class TierSpawnerTier2Tests
{
    [Fact]
    public void GenerateTier2_SpawnsAccurateTaxonomy()
    {
        var entities = TierSpawner.Generate(9999UL, 2, 2500);
        Assert.Equal(2500, entities.Length);

        // Apex Behemoth at index 0
        Assert.Equal(MatterClass.Apex, entities[0].Class);
        Assert.Equal(AbyssalVisual.AbyssalBehemoth, entities[0].VisualType);

        int krill = 0, isopods = 0, siphonophores = 0, pyrite = 0, coral = 0;
        for (int i = 0; i < entities.Length; i++)
        {
            switch (entities[i].VisualType)
            {
                case AbyssalVisual.SchoolingKrill: krill++; break;
                case AbyssalVisual.ArmoredIsopod: isopods++; break;
                case AbyssalVisual.StingingSiphonophore: siphonophores++; break;
                case AbyssalVisual.VentPyrite: pyrite++; break;
                case AbyssalVisual.CoralMembrane: coral++; break;
            }
        }

        Assert.True(krill > 1000, "Should have dense schooling krill swarms");
        Assert.True(isopods > 30, "Should have armored isopods");
        Assert.True(siphonophores > 15, "Should have stinging siphonophores");
        Assert.True(pyrite > 40, "Should have vent pyrite nuggets");
        Assert.True(coral > 100, "Should have coral barrier nodes");
    }
}
