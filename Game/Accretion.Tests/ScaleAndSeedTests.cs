using System.Numerics;
using Accretion.Core.Scale;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

public class ScaleAndSeedTests
{
    [Fact]
    public void Radius_Stays_In_1_To_10_Across_40_Orders_Of_Magnitude()
    {
        for (double lm = -15.0; lm < 24.99; lm += 0.37)
        {
            var c = new CompositeCoord(1, new Vector2(900, -900), lm);
            Assert.InRange(c.Radius, 1.0f - 1e-4f, 10.0f + 1e-3f);
            Assert.Equal(ScaleRebaser.TierForMass(lm), c.TierIndex);
        }
    }

    [Fact]
    public void Ascension_Scales_Position_By_Tenth_And_Radius_Resets()
    {
        double justBelow = ScaleTiers.FloorLog10Mass(2) - 1e-9;
        var c = new CompositeCoord(1, new Vector2(500, 200), justBelow);
        Assert.Equal(1, c.TierIndex);
        Assert.True(c.Radius > 9.99f);
        c.Log10Mass = ScaleTiers.FloorLog10Mass(2);
        Assert.Equal(1, ScaleRebaser.Normalize(ref c));
        Assert.Equal(2, c.TierIndex);
        Assert.Equal(50f, c.LocalPos.X, 3);
        Assert.Equal(20f, c.LocalPos.Y, 3);
        Assert.Equal(1.0f, c.Radius, 4);
    }

    [Fact]
    public void Mass_Path_Independence_No_Drift_Over_30_Orders()
    {
        // Accumulating in increments vs. direct computation must agree on tier and radius.
        double m = -15.0;
        for (int i = 0; i < 70000; i++) m = ScaleRebaser.AddLog10(m, m - 3.0); // +0.1% mass per step, ~30 decades total
        Assert.InRange(m, 10.0, 20.0);
        int t = ScaleRebaser.TierForMass(m);
        var direct = new CompositeCoord(1, Vector2.Zero, m);
        Assert.Equal(t, direct.TierIndex);
        Assert.Equal(direct.Radius, ScaleRebaser.RadiusFor(t, m));
        // log-domain add/sub round trip across 30 orders of magnitude
        double big = 15.0, small = -15.0;
        double sum = ScaleRebaser.AddLog10(big, small);
        Assert.Equal(big, sum, 12);
        double a = 3.0, b = 2.0;
        Assert.Equal(a, ScaleRebaser.AddLog10(ScaleRebaser.SubLog10(a, b), b), 10);
    }

    [Fact]
    public void Cross_Tier_Projection_Round_Trips_Exactly()
    {
        var p = new Vector2(750f, -123.5f);
        for (int from = 1; from <= 5; from++)
            for (int to = 1; to <= 5; to++)
            {
                var q = ScaleRebaser.ProjectPosition(ScaleRebaser.ProjectPosition(p, from, to), to, from);
                Assert.Equal(p.X, q.X, 3);
                Assert.Equal(p.Y, q.Y, 3);
            }
        Assert.Equal(0.001f, ScaleRebaser.BackgroundScale(4, 1), 6);
        Assert.True(ScaleRebaser.BackgroundDepth(3, 1) < ScaleRebaser.BackgroundDepth(3, 2));
    }

    [Theory]
    [InlineData(1UL)] [InlineData(0xDEADBEEFUL)] [InlineData(ulong.MaxValue)]
    public void Spawning_Is_100_Percent_Deterministic(ulong seed)
    {
        for (int tier = 1; tier <= 5; tier++)
        {
            var a = TierSpawner.Generate(seed, tier);
            var b = TierSpawner.Generate(seed, tier);
            Assert.Equal(TierSpawner.Hash(a), TierSpawner.Hash(b));
            Assert.Equal(2500, a.Length);
            Assert.Equal(1, a.Count(e => e.Class == MatterClass.Apex));
            Assert.Contains(a, e => e.Class == MatterClass.Hazard);
            Assert.Contains(a, e => e.Class == MatterClass.Tethered);
            Assert.Contains(a, e => e.Class == MatterClass.SubThreshold);
            Assert.All(a, e => Assert.InRange(e.Position.X, -1200f, 1200f));
            Assert.Equal(a.Length, a.Select(e => e.EntityId).Distinct().Count());
        }
        Assert.NotEqual(TierSpawner.Hash(TierSpawner.Generate(seed, 1)), TierSpawner.Hash(TierSpawner.Generate(seed ^ 1, 1)));
        Assert.NotEqual(TierSpawner.Hash(TierSpawner.Generate(seed, 1)), TierSpawner.Hash(TierSpawner.Generate(seed, 2)));
    }

    [Fact]
    public void SubThreshold_Spawning_Is_Stratified_Across_All_Quadrants_And_Center()
    {
        var spawn = TierSpawner.Generate(42UL, 1);
        var sub = spawn.Where(e => e.Class == MatterClass.SubThreshold).ToArray();
        Assert.True(sub.Length > 1200);

        int q1 = 0, q2 = 0, q3 = 0, q4 = 0, nearCenter = 0;
        foreach (var s in sub)
        {
            Assert.InRange(s.RelativeMass, 0.08f, 0.35f);
            Assert.InRange(s.Position.X, -1200f, 1200f);
            Assert.InRange(s.Position.Y, -1200f, 1200f);

            if (s.Position.X >= 0 && s.Position.Y >= 0) q1++;
            else if (s.Position.X < 0 && s.Position.Y >= 0) q2++;
            else if (s.Position.X < 0 && s.Position.Y < 0) q3++;
            else q4++;

            if (MathF.Abs(s.Position.X) <= 100f && MathF.Abs(s.Position.Y) <= 100f) nearCenter++;
        }

        // Evenly stratified distribution across quadrants
        Assert.True(q1 > 250, $"q1 was {q1}");
        Assert.True(q2 > 250, $"q2 was {q2}");
        Assert.True(q3 > 250, $"q3 was {q3}");
        Assert.True(q4 > 250, $"q4 was {q4}");
        // Player spawn cluster around origin has plenty of food
        Assert.True(nearCenter >= 10, $"nearCenter was {nearCenter}");
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(42UL)]
    [InlineData(0xCAFEBABEUL)]
    public void VoronoiTissueGenerator_Is_Deterministic_And_Spawns_Nurseries_And_IonPores(ulong seed)
    {
        var mapA = VoronoiTissueGenerator.Generate(seed);
        var mapB = VoronoiTissueGenerator.Generate(seed);
        var mapOther = VoronoiTissueGenerator.Generate(seed ^ 0x12345UL);

        Assert.Equal(VoronoiTissueGenerator.SiteCount, mapA.Cells.Length);
        Assert.Equal(mapA.Cells.Length, mapB.Cells.Length);
        for (int i = 0; i < mapA.Cells.Length; i++)
        {
            Assert.Equal(mapA.Cells[i].Site, mapB.Cells[i].Site);
            Assert.Equal(mapA.Cells[i].Archetype, mapB.Cells[i].Archetype);
        }

        Assert.Equal(System.Numerics.Vector2.Zero, mapA.Cells[0].Site);
        Assert.Equal(ChamberArchetype.ApexCore, mapA.Cells[0].Archetype);
        Assert.Equal(4, mapA.Cells.Count(c => c.Archetype == ChamberArchetype.Nursery));
        Assert.Contains(mapA.Cells, c => c.Archetype == ChamberArchetype.MitochondrialHub);
        Assert.Contains(mapA.Cells, c => c.Archetype == ChamberArchetype.LysosomePocket);
        Assert.Contains(mapA.Cells, c => c.Archetype == ChamberArchetype.ViralSwarm);

        Assert.True(mapA.Walls.Length >= 15);
        Assert.Equal(mapA.Walls.Length, mapB.Walls.Length);
        Assert.Contains(mapA.Walls, w => w.HasIonPore);
        Assert.All(mapA.Walls.Where(w =>
            mapA.Cells[w.CellA].Archetype == ChamberArchetype.Nursery ||
            mapA.Cells[w.CellB].Archetype == ChamberArchetype.Nursery),
            w => Assert.True(w.HasIonPore));

        bool anyDiff = false;
        for (int i = 1; i < mapA.Cells.Length; i++)
            if (mapA.Cells[i].Site != mapOther.Cells[i].Site) anyDiff = true;
        Assert.True(anyDiff);
    }
}
