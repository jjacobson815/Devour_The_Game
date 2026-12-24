using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Save;
using Accretion.Core.Sim;
using Xunit;

namespace Accretion.Tests.Rpg;

public sealed class DefenseSynergyTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void ASingleDefenseCardDoesNotActivateSynergy(int id)
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, 88);
        s.MutationMask = 1u << id;
        s.RecomputeMods();
        Assert.False(s.HasSynergy(MutationTag.Defense));
    }

    [Fact]
    public void BothDefenseCardsActivateTheExistingSetBonusAndPhaseParry()
    {
        var a = new Arena(1, 88, 64, IntegratorMode.Sequential);
        try
        {
            for (int i = 0; i < a.World.BodyCount; i++) a.World.Bodies[i].Alive = 0;
            var s = new Singularity(0, Archetype.KerrVortex, false, 88);
            s.MutationMask = (1u << 0) | (1u << 8);
            s.RecomputeMods();
            Assert.True(s.HasSynergy(MutationTag.Defense));
            Assert.Equal(0.30f, s.Mods.ShedResistAdd, 5);
            a.Join(s, new Vector2(300, 300));
            a.Step();
            Assert.Equal(120, s.PhaseParryTicks);
            Assert.Equal(1 << (int)MutationTag.Defense, a.World.Attractors[0].SynergyFlags);
        }
        finally { a.World.Dispose(); }
    }

    [Theory]
    [InlineData(MutationTag.Gravity, 1, 2, 10)]
    [InlineData(MutationTag.Spin, 3, 11, 13)]
    [InlineData(MutationTag.Mobility, 4, 7, 12)]
    [InlineData(MutationTag.Economy, 5, 6, 9)]
    public void OtherTagsStillRequireThreeCards(MutationTag tag, int first, int second, int third)
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, 88);
        Assert.All(new[] { first, second, third }, id => Assert.Equal(tag, Defs.Mutations[id].Tag));
        s.MutationMask = (1u << first) | (1u << second);
        s.RecomputeMods();
        Assert.False(s.HasSynergy(tag));
        s.MutationMask |= 1u << third;
        s.RecomputeMods();
        Assert.True(s.HasSynergy(tag));
    }

    [Theory]
    [InlineData(SaveMode.DebugJson)]
    [InlineData(SaveMode.ReleaseEnvelope)]
    public void ExistingMutationMaskRoundTripsWithoutNewId(SaveMode mode)
    {
        var host = new SimHost(88);
        host.AddSingularity(Archetype.KerrVortex, false);
        var s = host.Singularities[0];
        s.MutationMask = (1u << 0) | (1u << 8);
        s.RecomputeMods();
        try
        {
            var restored = SessionSerializer.Restore(SaveCodec.DecodeSession(SaveCodec.Encode(SessionSerializer.Capture(host), mode)));
            try
            {
                Assert.Equal(16, Defs.Mutations.Length);
                Assert.Equal(s.MutationMask, restored.Singularities[0].MutationMask);
                Assert.True(restored.Singularities[0].HasSynergy(MutationTag.Defense));
            }
            finally { foreach (var arena in restored.Arenas) arena?.World.Dispose(); }
        }
        finally { foreach (var arena in host.Arenas) arena?.World.Dispose(); }
    }
}
