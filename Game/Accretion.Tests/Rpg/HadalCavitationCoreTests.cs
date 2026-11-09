using Accretion.Core.Rpg;
using Xunit;

namespace Accretion.Tests.Rpg;

public class HadalCavitationCoreTests
{
    [Fact]
    public void Defs_ContainsHadalCavitationCore()
    {
        var core = Defs.Cores[5];
        Assert.Equal(5, core.Id);
        Assert.Equal("Hadal Cavitation Core", core.Name);
        Assert.True(core.Mods.RailDamageInc > 0f);
    }

    [Fact]
    public void Singularity_AppliesChitinCarapaceBuff()
    {
        var s = new Singularity(0, Archetype.SchwarzschildMaw, false, 123UL);
        s.ApplyCarapaceBuff(300);
        Assert.True(s.CarapaceTicks > 0);
        s.RecomputeStats();
        Assert.True(s.Stats.ShedResist > 0f);
    }
}
