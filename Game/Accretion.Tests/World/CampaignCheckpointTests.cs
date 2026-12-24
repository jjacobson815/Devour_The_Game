using System.Numerics;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Save;
using Accretion.Core.Sim;
using Xunit;

namespace Accretion.Tests.World;

[Collection("Whole runs")]
public class CampaignCheckpointTests
{
    private static SimHost NewCampaign(ulong seed = 20261106, Archetype archetype = Archetype.KerrVortex)
    {
        var host = new SimHost(seed, ruleset: ArenaRuleset.CampaignStadium);
        host.AddSingularity(archetype, false);
        return host;
    }

    private static (SimHost Host, CampaignPilot Pilot) Arrive(ulong seed, Archetype archetype)
    {
        var host = NewCampaign(seed, archetype);
        var player = host.Singularities[0];
        var pilot = new CampaignPilot(seed);
        while (player.TierIndex == 1 && host.Outcome == MatchOutcome.Ongoing && host.Tick < 30_000)
        {
            var (arena, idx) = host.SlotOf(0);
            host.SubmitInput(pilot.Think(arena, idx, player, host.Tick));
            host.Step();
        }
        Assert.Equal(2, player.TierIndex);
        Assert.Equal(MatchOutcome.Ongoing, host.Outcome);
        Assert.Equal(0u, host.SlotOf(0).Arena.Tick);
        return (host, pilot);
    }

    private static SimHost RoundTrip(SimHost host, SaveMode mode)
        => SessionSerializer.Restore(SaveCodec.DecodeSession(SaveCodec.Encode(SessionSerializer.Capture(host), mode)));

    private static void Equivalent(SimHost expected, SimHost actual)
    {
        Assert.Equal(expected.Tick, actual.Tick);
        Assert.Equal(expected.Ruleset, actual.Ruleset);
        Assert.Equal(expected.Outcome, actual.Outcome);
        var x = expected.Singularities[0]; var y = actual.Singularities[0];
        Assert.Equal(x.TierIndex, y.TierIndex);
        Assert.Equal(x.Alive, y.Alive);
        Assert.Equal(x.Log10Mass, y.Log10Mass);
        Assert.Equal(x.DarkEssence, y.DarkEssence);
        Assert.Equal(x.Level, y.Level);
        Assert.Equal(x.Attrs, y.Attrs);
        Assert.Equal(x.MutationMask, y.MutationMask);
        Assert.Equal(x.CoreSockets, y.CoreSockets);
        Assert.Equal(x.CoreWrite, y.CoreWrite);
        Assert.Equal(x.Cooldowns, y.Cooldowns);
        Assert.Equal(x.PrevButtons, y.PrevButtons);
        Assert.Equal(x.ConsumedCount, y.ConsumedCount);
        Assert.Equal(x.Kills, y.Kills);
        Assert.Equal(x.RespawnsLeft, y.RespawnsLeft);
        Assert.Equal(x.PendingDrafts, y.PendingDrafts);
        Assert.Equal(x.DraftOpen, y.DraftOpen);
        if (x.DraftOpen) Assert.Equal(x.DraftChoices, y.DraftChoices);
        Assert.Equal(x.IsolationTicks, y.IsolationTicks);
        var (a, ai) = expected.SlotOf(0);
        var (b, bi) = actual.SlotOf(0);
        Assert.Equal(a.Tick, b.Tick);
        Assert.Equal(a.Stage, b.Stage);
        Assert.Equal(a.AbyssStage, b.AbyssStage);
        Assert.Equal(a.BioAnchorsRemaining, b.BioAnchorsRemaining);
        Assert.Equal(a.FeedProgress, b.FeedProgress);
        Assert.Equal(a.World.Attractors[ai], b.World.Attractors[bi]);
        Assert.Equal(a.World.StateHash(), b.World.StateHash());
        Assert.Equal(a.World.BodyCount, b.World.BodyCount);
        for (int i = 0; i < a.World.BodyCount; i++)
        {
            Assert.Equal(a.World.Bodies[i].Velocity, b.World.Bodies[i].Velocity);
            Assert.Equal(a.World.Bodies[i].EntityId, b.World.Bodies[i].EntityId);
            Assert.Equal(a.World.Bodies[i].MassResistance, b.World.Bodies[i].MassResistance);
        }
        for (int t = 0; t < expected.Consumed.Length; t++)
            Assert.Equal(expected.Consumed[t].Words, actual.Consumed[t].Words);
    }

    [Theory]
    [InlineData(SaveMode.DebugJson)]
    [InlineData(SaveMode.ReleaseEnvelope)]
    public void Area1Start_And_LegacySlots(SaveMode mode)
    {
        var host = NewCampaign();
        Assert.Equal(SessionSerializer.Area1Start, SessionSerializer.Capture(host).Checkpoint);
        var restored = RoundTrip(host, mode);
        Equivalent(host, restored);
        for (int i = 0; i < 600; i++)
        {
            var cmd = new InputCmd { Tick = host.Tick, PlayerId = 0, Move = Vector2.UnitX, Aim = Vector2.UnitX, Buttons = (ushort)(i % 60 == 0 ? InputCmd.BtnLash : 0) };
            host.SubmitInput(cmd); restored.SubmitInput(cmd); host.Step(); restored.Step();
        }
        Equivalent(host, restored);
        Assert.Throws<SaveCorruptException>(() => SessionSerializer.Capture(host));
    }

    [Theory]
    // Keep the original natural arrivals and pin their actual ring cursor after D57.
    // New natural seeds retain non-zero replacement-cursor coverage for every archetype.
    [InlineData(20261106UL, Archetype.SchwarzschildMaw, 0)]
    [InlineData(7919UL, Archetype.KerrVortex, 2)]
    [InlineData(15838UL, Archetype.QuasarEngine, 0)]
    [InlineData(23757UL, Archetype.SchwarzschildMaw, 1)]
    [InlineData(39595UL, Archetype.QuasarEngine, 1)]
    [InlineData(63352UL, Archetype.QuasarEngine, 2)]
    public void NaturalArrival_PreservesState_And_600Ticks(ulong seed, Archetype archetype, int expectedCoreWrite)
    {
        var (host, pilot) = Arrive(seed, archetype);
        var player = host.Singularities[0];
        Assert.Equal(SessionSerializer.Area2Arrival, SessionSerializer.Capture(host).Checkpoint);
        Assert.Contains(player.Cooldowns, c => c > 0);
        Assert.True(player.ConsumedCount > 0);
        Assert.Equal(expectedCoreWrite, player.CoreWrite);
        var debug = RoundTrip(host, SaveMode.DebugJson);
        var release = RoundTrip(host, SaveMode.ReleaseEnvelope);
        Assert.Equal(Arena.ArrivalProtectionTicks, release.Singularities[0].IsolationTicks);
        Assert.Equal(Arena.ArrivalProtectionTicks, release.SlotOf(0).Arena.World.Attractors[0].InvulnTicks);
        Equivalent(host, debug); Equivalent(host, release);
        for (int i = 0; i < 600; i++)
        {
            var (a, idx) = host.SlotOf(0);
            var input = pilot.Think(a, idx, player, host.Tick);
            host.SubmitInput(input); debug.SubmitInput(input); release.SubmitInput(input);
            host.Step(); debug.Step(); release.Step();
            Assert.Equal(host.SlotOf(0).Arena.World.StateHash(), debug.SlotOf(0).Arena.World.StateHash());
            Assert.Equal(host.SlotOf(0).Arena.World.StateHash(), release.SlotOf(0).Arena.World.StateHash());
        }
        Equivalent(host, debug); Equivalent(host, release);
    }

    [Fact]
    public void OpenDraft_FromEarlierLevel_AndHeldButtons_Preserved()
    {
        var (host, _) = Arrive(20261106, Archetype.KerrVortex);
        var p = host.Singularities[0];
        while (p.DraftOpen) p.PickDraft(0);
        p.AddEssence(Defs.EssenceForLevel(p.Level + 1) - p.DarkEssence + 1);
        Assert.True(p.DraftOpen);
        var choices = (int[])p.DraftChoices.Clone();
        int level = p.Level;
        p.AddEssence(Defs.EssenceForLevel(level + 2) - p.DarkEssence + 1);
        Assert.True(p.Level > level);
        p.PrevButtons = InputCmd.BtnPrimary | InputCmd.BtnLash;
        p.Cooldowns[1] = 0;
        var resumed = RoundTrip(host, SaveMode.ReleaseEnvelope);
        Assert.Equal(choices, resumed.Singularities[0].DraftChoices);
        Assert.Equal(p.PrevButtons, resumed.Singularities[0].PrevButtons);
        var input = new InputCmd { Tick = resumed.Tick, PlayerId = 0, Buttons = p.PrevButtons, Aim = Vector2.UnitX };
        resumed.SubmitInput(input); resumed.Step();
        Assert.Equal(0, resumed.SlotOf(0).Arena.SkillEventCount);
        input.Tick = resumed.Tick; input.Buttons = 0; resumed.SubmitInput(input); resumed.Step();
        input.Tick = resumed.Tick; input.Buttons = InputCmd.BtnPrimary; resumed.SubmitInput(input); resumed.Step();
        Assert.Contains(resumed.SlotOf(0).Arena.SkillEvents.Take(resumed.SlotOf(0).Arena.SkillEventCount), e => e.Slot == 1);
    }

    [Theory]
    [InlineData("session-v1-debug.json")]
    [InlineData("session-v2-debug.json")]
    [InlineData("session-v2-release.sav")]
    public void LegacyFiles_LoadAsClassic(string file)
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../Fixtures", file));
        var data = SaveCodec.DecodeSession(File.ReadAllBytes(path));
        Assert.Equal(SchemaVersions.Session, data.SchemaVersion);
        Assert.Equal((int)ArenaRuleset.ClassicArena, data.Ruleset);
        Assert.Null(data.Checkpoint);
        var host = SessionSerializer.Restore(data);
        Assert.False(host.IsCampaign);
        Assert.Equal(12345UL, host.WorldSeed);
        Assert.Equal(9u, host.Tick);
        Assert.Equal(1, host.Singularities[0].RespawnsLeft);
    }

    [Fact]
    public void SaveId_StaysWithItsSave_AndDiffersForAnotherRunInTheSameArea()
    {
        string dir = Path.Combine(Path.GetTempPath(), "accretion-checkpoint-" + Guid.NewGuid());
        try
        {
            string path = Path.Combine(dir, CampaignCheckpointStore.FileName);
            Assert.True(CampaignCheckpointStore.TryWrite(path, NewCampaign(), out _, out string? mine));
            Assert.NotNull(mine);
            Assert.Equal(1, CampaignCheckpointStore.ReadSavedArea(path, out string? read));
            Assert.Equal(mine, read);

            var other = new SimHost(4242, ruleset: ArenaRuleset.CampaignStadium);
            other.AddSingularity(Archetype.KerrVortex, false);
            Assert.True(CampaignCheckpointStore.TryWrite(path, other, out _, out string? others));
            Assert.NotEqual(mine, others);
            Assert.Equal(1, CampaignCheckpointStore.ReadSavedArea(path, out read));
            Assert.Equal(others, read);

            File.Delete(path); // interrupted rotation: the backup is the first save
            Assert.True(CampaignCheckpointStore.TryLoad(path, out _, out _, out string? fromBackup));
            Assert.Equal(mine, fromBackup);

            File.WriteAllText(path, "broken");
            Assert.Equal(0, CampaignCheckpointStore.ReadSavedArea(path, out read));
            Assert.Null(read);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void SeparateSlot_InvalidPrimaryStays_AndVictoryRetiresBothCopies()
    {
        string dir = Path.Combine(Path.GetTempPath(), "accretion-checkpoint-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, CampaignCheckpointStore.FileName);
            string classic = Path.Combine(dir, "session_slot_0.sav");
            var old = new SimHost(7); old.AddSingularity(Archetype.KerrVortex, false);
            byte[] classicBytes = SaveCodec.Encode(SessionSerializer.Capture(old));
            File.WriteAllBytes(classic, classicBytes);
            var host = NewCampaign();
            Assert.True(CampaignCheckpointStore.TryWrite(path, host, out _, SaveMode.DebugJson));
            Assert.True(CampaignCheckpointStore.TryWrite(path, host, out _, SaveMode.ReleaseEnvelope));
            Assert.True(File.Exists(path + ".bak"));
            Assert.True(CampaignCheckpointStore.TryLoad(path, out var loaded, out _));
            Assert.True(loaded!.IsCampaign);
            Assert.Equal(classicBytes, File.ReadAllBytes(classic));
            var bytes = File.ReadAllBytes(path);
            File.Delete(path);
            Assert.True(CampaignCheckpointStore.TryLoad(path, out _, out _)); // interrupted rotation
            var bad = new byte[] { 0, 1, 2 };
            File.WriteAllBytes(path, bad);
            Assert.False(CampaignCheckpointStore.TryLoad(path, out _, out _));
            Assert.Equal(bad, File.ReadAllBytes(path));
            File.WriteAllText(path, "{\"schema_version\":99}");
            Assert.False(CampaignCheckpointStore.TryLoad(path, out _, out _));
            var impossible = SessionSerializer.Capture(host);
            impossible.Singularities[0].Tier = 2;
            File.WriteAllBytes(path, SaveCodec.Encode(impossible));
            Assert.False(CampaignCheckpointStore.TryLoad(path, out _, out _));
            File.WriteAllBytes(path, bytes);
            Assert.True(CampaignCheckpointStore.TryRetire(path, out _));
            Assert.False(File.Exists(path)); Assert.False(File.Exists(path + ".bak"));
            Assert.False(CampaignCheckpointStore.TryLoad(path, out _, out _));
            Assert.Equal(classicBytes, File.ReadAllBytes(classic));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void MalformedCheckpoint_RejectsMissingAndOutOfRangeFields()
    {
        var host = NewCampaign();
        void Reject(Action<SessionData> change)
        {
            var save = SessionSerializer.Capture(host);
            change(save);
            Assert.Throws<SaveCorruptException>(() => SessionSerializer.Restore(SaveCodec.DecodeSession(SaveCodec.Encode(save))));
        }
        Reject(d => d.Singularities[0].Cooldowns = null);
        Reject(d => d.Singularities[0].Cooldowns = new[] { -1, 0, 0, 0 });
        Reject(d => d.Singularities[0].Cooldowns = new[] { 0, 0, 0, int.MaxValue });
        Reject(d => d.Singularities[0].CoreWrite = 3);
        Reject(d => d.Singularities[0].PrevButtons = 256);
        Reject(d => d.Singularities[0].ConsumedCount = null);
        Reject(d => d.Singularities[0].Attrs = null!);
        Reject(d => d.Singularities[0].Level = 3);
        Reject(d => d.Singularities[0].DarkEssence = double.MaxValue);
        Reject(d => d.Singularities[0].MutationMask = 1);
        Reject(d => d.Singularities[0].Attrs[0]++);
        Assert.Throws<SaveCorruptException>(() =>
        {
            var bad = NewCampaign();
            bad.Place(0, 1, Vector2.Zero);
            SessionSerializer.Capture(bad);
        });
        Reject(d => d.Singularities[0].PosX += 5);
        Reject(d => d.Singularities[0].Log10Mass += 1);
        Reject(d => d.ConsumedBitsets[1] = Convert.ToBase64String(new byte[1]));
        Reject(d => d.Tick = 1);
        Reject(d => d.Checkpoint = "mid_area");
        Reject(d => d.Ruleset = 99);
    }
}
