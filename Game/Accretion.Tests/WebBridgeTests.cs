using System.Text.Json;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Xunit;

namespace Accretion.Tests;

[Collection(AllocationTestCollection.Name)]
public class WebBridgeTests
{
    private static float ReadFloat(int[] words, int index) => BitConverter.Int32BitsToSingle(words[index]);

    [Fact]
    public void ClassicArena_Init_And_Autopilot_180Ticks_Succeeds_WithValidSnapshotAndMetadata()
    {
        var session = new WebSimSession();
        session.InitMatch(worldSeed: 1337, ruleset: (int)ArenaRuleset.ClassicArena, archetype: (int)Archetype.KerrVortex, rivalCount: 3, autopilot: true);

        Assert.NotNull(session.Host);
        Assert.Equal(IntegratorMode.Sequential, session.Host!.Mode);
        Assert.Equal(4, session.Host.Singularities.Count);
        Assert.False(session.Host.Singularities[0].IsRival);
        Assert.True(session.Host.Singularities[1].IsRival);
        Assert.True(session.Host.Singularities[2].IsRival);
        Assert.True(session.Host.Singularities[3].IsRival);

        var (arena, _) = session.Host.SlotOf(0);
        Assert.Equal(IntegratorMode.Sequential, arena.World.Mode);

        double totalMs = 0;
        for (int i = 0; i < 90; i++)
        {
            totalMs += session.Step(2);
        }
        Assert.True(totalMs >= 0.0);

        int written = session.WriteFrameSnapshot();
        Assert.Equal(FrameSnapshotLayout.TotalWords, written);

        var w = session.SnapshotWords;
        Assert.Equal(180, w[FrameSnapshotLayout.H_Tick]);
        Assert.Equal(1, w[FrameSnapshotLayout.H_TierIndex]);
        Assert.Equal((int)ArenaRuleset.ClassicArena, w[FrameSnapshotLayout.H_Ruleset]);
        Assert.Equal(1200f, ReadFloat(w, FrameSnapshotLayout.H_WorldExtentX));
        Assert.Equal(1200f, ReadFloat(w, FrameSnapshotLayout.H_WorldExtentY));
        Assert.Equal(1, w[FrameSnapshotLayout.H_AutopilotActive]);
        Assert.Equal(4, w[FrameSnapshotLayout.H_AttractorCount]);
        Assert.True(w[FrameSnapshotLayout.H_BodyCount] > 0);
        Assert.True(w[FrameSnapshotLayout.H_PlayerMaxCooldown0] > 0);

        using var doc = JsonDocument.Parse(session.GetStaticMetadataJson());
        var root = doc.RootElement;
        Assert.Equal(FrameSnapshotLayout.AbiVersion, root.GetProperty("abiVersion").GetInt32());
        Assert.Equal(5, root.GetProperty("tiers").GetArrayLength());
        Assert.Equal(3, root.GetProperty("archetypes").GetArrayLength());
        Assert.Equal(4, root.GetProperty("skills").GetArrayLength());
        Assert.Equal(16, root.GetProperty("mutations").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("stadium").ValueKind);
    }

    [Fact]
    public void CampaignStadium_Init_And_Autopilot_180Ticks_ExposesStadiumAndElevationGrid()
    {
        var session = new WebSimSession();
        session.InitMatch(worldSeed: 9001, ruleset: (int)ArenaRuleset.CampaignStadium, archetype: (int)Archetype.SchwarzschildMaw, rivalCount: 0, autopilot: true);

        Assert.NotNull(session.Host);
        Assert.Equal(IntegratorMode.Sequential, session.Host!.Mode);
        Assert.Single(session.Host.Singularities);

        session.WriteFrameSnapshot();
        var w = session.SnapshotWords;
        Assert.Equal((int)ArenaRuleset.CampaignStadium, w[FrameSnapshotLayout.H_Ruleset]);
        Assert.Equal((int)Area1Stage.BreachAnchors, w[FrameSnapshotLayout.H_Stage]);
        Assert.Equal(3, w[FrameSnapshotLayout.H_BioAnchorsRemaining]);
        Assert.Equal(600f, ReadFloat(w, FrameSnapshotLayout.H_WorldExtentX));
        Assert.Equal(320f, ReadFloat(w, FrameSnapshotLayout.H_WorldExtentY));
        Assert.True(w[FrameSnapshotLayout.H_WallCount] > 0);

        for (int i = 0; i < 180; i++)
        {
            session.Step(1);
        }

        session.WriteFrameSnapshot();
        Assert.Equal(180, w[FrameSnapshotLayout.H_Tick]);
        Assert.Equal(1, w[FrameSnapshotLayout.H_AttractorCount]);
        Assert.True(w[FrameSnapshotLayout.H_BodyCount] > 0);

        using var doc = JsonDocument.Parse(session.GetStaticMetadataJson());
        var root = doc.RootElement;
        var stadium = root.GetProperty("stadium");
        Assert.Equal(JsonValueKind.Object, stadium.ValueKind);
        Assert.Equal(600f, stadium.GetProperty("halfExtents").GetProperty("x").GetSingle());
        Assert.Equal(320f, stadium.GetProperty("halfExtents").GetProperty("y").GetSingle());
        Assert.Equal(3, stadium.GetProperty("anchors").GetArrayLength());
        Assert.True(stadium.GetProperty("bridges").GetArrayLength() > 0);

        var elev = root.GetProperty("elevationGrid");
        Assert.Equal(JsonValueKind.Object, elev.ValueKind);
        int cols = elev.GetProperty("cols").GetInt32();
        int rows = elev.GetProperty("rows").GetInt32();
        Assert.Equal(64, cols);
        Assert.Equal(64, rows);
        var chasmMask = elev.GetProperty("chasmMask");
        Assert.Equal(cols * rows, chasmMask.GetArrayLength());

        bool hasChasm = false;
        bool hasWalkable = false;
        foreach (var cell in chasmMask.EnumerateArray())
        {
            int v = cell.GetInt32();
            if (v == 1) hasChasm = true;
            if (v == 0) hasWalkable = true;
        }
        Assert.True(hasChasm, "CampaignStadium elevation grid should contain chasm cells.");
        Assert.True(hasWalkable, "CampaignStadium elevation grid should contain walkable cells.");
    }

    [Fact]
    public void PlayerTakeover_DisablesAutopilot_AppliesMovement_AndLatchesFastOneShotButtons()
    {
        var session = new WebSimSession();
        session.InitMatch(worldSeed: 777, ruleset: (int)ArenaRuleset.ClassicArena, archetype: (int)Archetype.QuasarEngine, rivalCount: 1, autopilot: true);

        for (int i = 0; i < 30; i++) session.Step(1);

        session.SetAutopilot(false);
        session.WriteFrameSnapshot();
        var w = session.SnapshotWords;
        Assert.Equal(0, w[FrameSnapshotLayout.H_AutopilotActive]);

        // Ensure cooldown 0 is ready before testing latched fast click
        var player = session.Host!.Singularities[0];
        player.Cooldowns[0] = 0;
        player.LashCooldownTicks = 0;
        var (arena, playerIdx) = session.Host.SlotOf(0);
        float startX = arena.World.Attractors[playerIdx].Position.X;

        // Fast one-shot click: press BtnMobility + BtnLash and release BEFORE Step(1)
        session.SetInput(1f, 0f, 1f, 0f, InputCmd.BtnMobility | InputCmd.BtnLash);
        session.SetInput(1f, 0f, 1f, 0f, 0);

        session.Step(1);
        session.WriteFrameSnapshot();

        Assert.True(w[FrameSnapshotLayout.H_PlayerCooldown0] > 0, "Fast-clicked WarpBlink should be latched and fired on the next tick.");
        Assert.True(player.LashCooldownTicks > 0, "Fast-clicked Gravitational Lash should be latched and fired on the next tick.");
        Assert.True(arena.World.Attractors[playerIdx].Position.X > startX + 50f, "WarpBlink aimed +X should displace player significantly in +X.");

        // Continuous movement input accelerates player velocity along +X
        for (int i = 0; i < 15; i++)
        {
            session.SetInput(1f, 0f, 1f, 0f, 0);
            session.Step(1);
        }
        Assert.True(arena.World.Attractors[playerIdx].Velocity.X > 100f);
    }

    [Fact]
    public void DeterministicReplay_IdenticalSeedProducesBitIdenticalSnapshots()
    {
        var a = new WebSimSession();
        var b = new WebSimSession();

        a.InitMatch(worldSeed: 424242, ruleset: (int)ArenaRuleset.ClassicArena, archetype: (int)Archetype.SchwarzschildMaw, rivalCount: 3, autopilot: true);
        b.InitMatch(worldSeed: 424242, ruleset: (int)ArenaRuleset.ClassicArena, archetype: (int)Archetype.SchwarzschildMaw, rivalCount: 3, autopilot: true);

        for (int i = 0; i < 180; i++) a.Step(1);
        for (int i = 0; i < 90; i++) b.Step(2);

        // Step one final single tick on both so the 1-tick frame event window matches identically
        a.Step(1);
        b.Step(1);

        a.WriteFrameSnapshot();
        b.WriteFrameSnapshot();

        Assert.Equal(a.SnapshotWords, b.SnapshotWords);
    }

    [Fact]
    public void DeterministicReplay_CampaignStadium_BitIdenticalSnapshots()
    {
        var a = new WebSimSession();
        var b = new WebSimSession();

        a.InitMatch(worldSeed: 55123, ruleset: (int)ArenaRuleset.CampaignStadium, archetype: (int)Archetype.KerrVortex, rivalCount: 0, autopilot: true);
        b.InitMatch(worldSeed: 55123, ruleset: (int)ArenaRuleset.CampaignStadium, archetype: (int)Archetype.KerrVortex, rivalCount: 0, autopilot: true);

        for (int i = 0; i < 120; i++)
        {
            a.Step(1);
            b.Step(1);
        }

        a.WriteFrameSnapshot();
        b.WriteFrameSnapshot();

        Assert.Equal(a.SnapshotWords, b.SnapshotWords);
    }

    [Fact]
    public void WriteFrameSnapshot_AllocatesZeroBytes_InSteadyState()
    {
        var session = new WebSimSession();
        session.InitMatch(worldSeed: 2026, ruleset: (int)ArenaRuleset.ClassicArena, archetype: (int)Archetype.KerrVortex, rivalCount: 3, autopilot: true);

        // Warm up JIT and caches
        for (int i = 0; i < 120; i++)
        {
            session.Step(1);
            session.WriteFrameSnapshot();
        }

        long beforePack, packAlloc;
        using (AllocationMeasurementRegion.Enter())
        {
            beforePack = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                session.WriteFrameSnapshot();
            }
            packAlloc = GC.GetAllocatedBytesForCurrentThread() - beforePack;
        }
        Assert.Equal(0L, packAlloc);

        // Also check steady-state Step(1) + WriteFrameSnapshot() under human control
        session.SetAutopilot(false);
        session.SetInput(0.5f, 0.25f, 1f, 0f, 0);
        session.Step(1);
        session.WriteFrameSnapshot();

        long beforeLoop, loopAlloc;
        using (AllocationMeasurementRegion.Enter())
        {
            beforeLoop = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 30; i++)
            {
                session.SetInput(0.5f, 0.25f, 1f, 0f, 0);
                session.Step(1);
                session.WriteFrameSnapshot();
            }
            loopAlloc = GC.GetAllocatedBytesForCurrentThread() - beforeLoop;
        }
        Assert.True(loopAlloc <= 512L, $"Expected zero/near-zero steady-state allocations across 30 ticks, got {loopAlloc} bytes.");
    }

    [Fact]
    public void ContractJson_Matches_FrameSnapshotLayout_Constants()
    {
        string contractPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Accretion.WebWasm", "contract.json"));
        Assert.True(File.Exists(contractPath), $"Expected contract.json at {contractPath}");

        using var doc = JsonDocument.Parse(File.ReadAllText(contractPath));
        var root = doc.RootElement;
        Assert.Equal(FrameSnapshotLayout.AbiVersion, root.GetProperty("abiVersion").GetInt32());

        var buffer = root.GetProperty("buffer");
        Assert.Equal(FrameSnapshotLayout.TotalWords, buffer.GetProperty("totalWords").GetInt32());
        Assert.Equal(FrameSnapshotLayout.TotalBytes, buffer.GetProperty("totalBytes").GetInt32());

        var sections = buffer.GetProperty("sections");
        Assert.Equal(FrameSnapshotLayout.HeaderOffset, sections.GetProperty("header").GetProperty("wordOffset").GetInt32());
        Assert.Equal(FrameSnapshotLayout.HeaderWords, sections.GetProperty("header").GetProperty("wordCount").GetInt32());
        Assert.Equal(FrameSnapshotLayout.AttractorsOffset, sections.GetProperty("attractors").GetProperty("wordOffset").GetInt32());
        Assert.Equal(FrameSnapshotLayout.AttractorStride, sections.GetProperty("attractors").GetProperty("strideWords").GetInt32());
        Assert.Equal(FrameSnapshotLayout.BodiesOffset, sections.GetProperty("bodies").GetProperty("wordOffset").GetInt32());
        Assert.Equal(FrameSnapshotLayout.BodyStride, sections.GetProperty("bodies").GetProperty("strideWords").GetInt32());
        Assert.Equal(FrameSnapshotLayout.WallsOffset, sections.GetProperty("walls").GetProperty("wordOffset").GetInt32());
        Assert.Equal(FrameSnapshotLayout.WallStride, sections.GetProperty("walls").GetProperty("strideWords").GetInt32());
        Assert.Equal(FrameSnapshotLayout.ZonesOffset, sections.GetProperty("zones").GetProperty("wordOffset").GetInt32());
        Assert.Equal(FrameSnapshotLayout.ZoneStride, sections.GetProperty("zones").GetProperty("strideWords").GetInt32());
        Assert.Equal(FrameSnapshotLayout.EventsOffset, sections.GetProperty("events").GetProperty("wordOffset").GetInt32());
        Assert.Equal(FrameSnapshotLayout.EventStride, sections.GetProperty("events").GetProperty("strideWords").GetInt32());
    }
}
