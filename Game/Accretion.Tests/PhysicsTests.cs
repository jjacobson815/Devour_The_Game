using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

public class PhysicsTests
{
    public static Attractor Player(Vector2 pos) => new()
    {
        Position = pos, PullStrength = 40000f, Softening = 8f, InfluenceRadius = 300f, HorizonRadius = 6f,
        Spin = 25f, PullThreshold = 3f, ShedResist = 0f, GainMultiplier = 1f, Log10Mass = -14.0,
    };

    public static GravityWorld Make(ulong seed, IntegratorMode mode, int tier = 1)
    {
        var w = new GravityWorld(tier, seed) { Mode = mode };
        w.LoadSpawn(TierSpawner.Generate(seed, tier));
        w.AddAttractor(Player(Vector2.Zero));
        return w;
    }

    [Fact]
    public void Matter_Is_Pulled_In_And_Consumed_Gaining_Mass_And_Essence()
    {
        var w = Make(7, IntegratorMode.Sequential);
        int before = w.AliveCount();
        for (int i = 0; i < 600; i++) w.Step();
        Assert.True(w.AliveCount() < before);
        Assert.True(w.Attractors[0].Log10Mass > -14.0);
        Assert.True(w.Attractors[0].DarkEssence > 0);
    }

    [Fact]
    public void Simulation_Is_Deterministic_And_Mode_Independent()
    {
        ulong h0 = 0;
        foreach (var mode in new[] { IntegratorMode.Sequential, IntegratorMode.ParallelFor, IntegratorMode.Pooled })
        {
            var w = Make(99, mode);
            for (int i = 0; i < 300; i++) w.Step();
            ulong h = w.StateHash();
            if (h0 == 0) h0 = h; else Assert.Equal(h0, h);
        }
        var again = Make(99, IntegratorMode.Sequential);
        for (int i = 0; i < 300; i++) again.Step();
        Assert.Equal(h0, again.StateHash());
    }

    [Fact]
    public void Consumption_Order_Is_Ascending_Body_Index_Per_Tick()
    {
        var w = Make(5, IntegratorMode.Sequential);
        for (int t = 0; t < 400; t++)
        {
            w.Step();
            int last = -1;
            for (int e = 0; e < w.EventCount; e++)
            {
                if (w.Events[e].Kind != PhysEventKind.Consumed) continue;
                Assert.True(w.Events[e].BodyIndex > last || w.Events[e].AttractorIndex > 0);
                last = w.Events[e].BodyIndex;
            }
        }
    }

    [Fact]
    public void Hazard_Contact_Sheds_Mass_And_Spawns_Debris()
    {
        var w = new GravityWorld(1, 1);
        var hz = new SpawnEntity { EntityId = 1, Class = MatterClass.Hazard, Position = new Vector2(10, 0), MassResistance = 20, RelativeMass = 10, AnchorIndex = -1 };
        w.LoadSpawn(new[] { hz });
        w.Mode = IntegratorMode.Sequential;
        w.AddAttractor(Player(Vector2.Zero));
        double m0 = w.Attractors[0].Log10Mass;
        w.Step();
        Assert.True(w.Attractors[0].Log10Mass < m0);
        Assert.True(w.BodyCount > 1);
        Assert.Contains(Enumerable.Range(0, w.EventCount), i => w.Events[i].Kind == PhysEventKind.ShedHit);
        // invulnerability prevents instant double hit
        double m1 = w.Attractors[0].Log10Mass;
        w.Attractors[0].Position = new Vector2(10, 0);
        w.Step();
        Assert.DoesNotContain(Enumerable.Range(0, w.EventCount), i => w.Events[i].Kind == PhysEventKind.ShedHit);
    }

    [Fact]
    public void Step_Time_Under_1_5ms_For_2500_Bodies()
    {
        var w = Make(1234, IntegratorMode.Pooled);
        for (int i = 0; i < 120; i++) w.Step(); // warm up JIT
        var times = new double[300];
        for (int i = 0; i < times.Length; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            w.Step();
            times[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }
        Array.Sort(times);
        double median = times[times.Length / 2];
        Assert.True(median < 1.5, $"median step {median:F3} ms");
    }

    [Fact]
    public void Step_Allocates_Zero_Bytes_Per_Frame()
    {
        foreach (var mode in new[] { IntegratorMode.Sequential, IntegratorMode.Pooled })
        {
            var w = Make(77, mode);
            for (int i = 0; i < 120; i++) w.Step();
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) w.Step();
            long a1 = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(0, a1 - a0);
        }
    }

    [Fact]
    public void SimHost_MultiTier_Step_Allocates_Zero_Bytes_And_Meets_Frame_Budget()
    {
        var host = new Accretion.Core.Sim.SimHost(2026, 2500) { Mode = IntegratorMode.Pooled };
        host.AddSingularity(Accretion.Core.Rpg.Archetype.SchwarzschildMaw, false, 1, Vector2.Zero);
        host.AddSingularity(Accretion.Core.Rpg.Archetype.KerrVortex, true, 1, new Vector2(600, 0));
        host.AddSingularity(Accretion.Core.Rpg.Archetype.QuasarEngine, true, 2, new Vector2(0, 600));
        host.AddSingularity(Accretion.Core.Rpg.Archetype.SchwarzschildMaw, true, 3, new Vector2(-600, 0));

        for (int i = 0; i < 60; i++) host.Step();

        var times = new double[180];
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < times.Length; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            host.Step();
            times[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        }
        long a1 = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, a1 - a0);
        Array.Sort(times);
        double median = times[times.Length / 2];
        Assert.True(median < 4.5, $"median multi-tier step {median:F3} ms");
    }

    [Fact]
    public void Tethered_Matter_Tracks_Moving_Anchor_Until_Broken_Emitting_TetherBroken()
    {
        using var w = new GravityWorld(1, 42);
        w.Mode = IntegratorMode.Sequential;
        var anchor = new SpawnEntity
        {
            EntityId = 1, Class = MatterClass.Hazard, Position = new Vector2(0, 0), Velocity = new Vector2(100, 0),
            MassResistance = 20f, RelativeMass = 10f, AnchorIndex = -1
        };
        var tethered = new SpawnEntity
        {
            EntityId = 2, Class = MatterClass.Tethered, Position = new Vector2(20, 0), Velocity = Vector2.Zero,
            MassResistance = 1.0f, RelativeMass = 1f, AnchorIndex = 0
        };
        w.LoadSpawn(new[] { anchor, tethered });
        Vector2 initialTetherPos = w.Bodies[1].Position;

        // Step 1: No attractor - tethered body tracks moving hazard anchor
        w.Step();
        Assert.True(w.Bodies[1].Position.X > initialTetherPos.X, "Tethered body moved with anchor");
        Assert.Equal(BodyClass.Tethered, w.Bodies[1].Class);

        // Step 2: Add strong attractor to exert high pull strain and break tether
        var att = Player(new Vector2(30, 0));
        att.PullStrength = 500000f;
        att.PullThreshold = 10f;
        w.AddAttractor(att);

        bool broke = false;
        for (int i = 0; i < 60; i++)
        {
            w.Step();
            for (int e = 0; e < w.EventCount; e++)
            {
                if (w.Events[e].Kind == PhysEventKind.TetherBroken)
                {
                    broke = true;
                    break;
                }
            }
            if (broke) break;
        }

        Assert.True(broke, "TetherBroken event emitted");
        Assert.Equal(BodyClass.Sub, w.Bodies[1].Class);
    }

    [Fact]
    public void KerrVortex_Passively_Consumes_Orbiting_SubThreshold_Matter_Without_Skills()
    {
        var s = new Singularity(0, Archetype.KerrVortex, false, 42);
        s.RecomputeStats();
        Assert.True(s.Stats.Spin >= 32f, $"Expected Spin >= 32f, got {s.Stats.Spin}");

        using var w = new GravityWorld(1, 42);
        w.Mode = IntegratorMode.Sequential;
        var att = new Attractor();
        s.ToAttractor(ref att);
        att.Position = Vector2.Zero;
        w.AddAttractor(att);

        // Spawn SubThreshold pellets placed at distances 10..80 with initial tangential velocity
        var spawnList = new List<SpawnEntity>();
        float[] distances = { 10f, 15f, 25f, 35f, 50f, 65f, 80f };
        for (int i = 0; i < distances.Length; i++)
        {
            float dist = distances[i];
            float ang = i * (MathF.Tau / distances.Length);
            var pos = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * dist;
            // Tangential velocity around the singularity (positive spin direction)
            var tanDir = new Vector2(-MathF.Sin(ang), MathF.Cos(ang));
            var vel = tanDir * 60f;

            spawnList.Add(new SpawnEntity
            {
                EntityId = (uint)(i + 1),
                Class = MatterClass.SubThreshold,
                Position = pos,
                Velocity = vel,
                MassResistance = 0.5f,
                RelativeMass = 1.0f,
                AnchorIndex = -1
            });
        }

        w.LoadSpawn(spawnList.ToArray());
        int initialCount = w.AliveCount();
        Assert.Equal(distances.Length, initialCount);

        // Step for 90 ticks (1.5 seconds at 60 Hz) without any skills
        for (int tick = 0; tick < 90; tick++)
        {
            w.Step();
        }

        // Assert that pellets spiraled inward and were consumed rather than trapped in orbit
        int consumed = initialCount - w.AliveCount();
        Assert.True(consumed > 0, "Pellets must be consumed rather than trapped in orbit.");
        Assert.True(consumed >= 4, $"Expected at least 4 pellets consumed within 90 ticks, but got {consumed}.");
    }
}
