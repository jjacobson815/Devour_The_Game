using System.Numerics;
using System.Text;
using Accretion.Core.Logging;
using Accretion.Core.Net;
using Accretion.Core.Physics;
using Accretion.Core.Rpg;
using Accretion.Core.Save;
using Accretion.Core.Sim;
using Accretion.Core.Scale;
using Accretion.Core.World;
using Xunit;

namespace Accretion.Tests;

public class NetAndSaveTests
{
    [Fact]
    public void Packets_Round_Trip_Bit_Exact()
    {
        Span<byte> b = stackalloc byte[PacketCodec.MaxPacket];
        var cmd = new InputCmd { Tick = 77, PlayerId = 2, Move = new Vector2(0.5f, -1), Aim = new Vector2(-0.25f, 0.75f), Buttons = 0x4B };
        int n = PacketCodec.WriteInput(b, cmd);
        Assert.Equal(PacketCodec.InputCmdSize, n);
        var r = PacketCodec.ReadInput(b[..n]);
        Assert.Equal(cmd, r);

        var snaps = new[] { new SingularitySnapshot { Id = 1, TierIndex = 3, Pos = new Vector2(1.5f, -2.5f), Vel = new Vector2(3, 4), Log10Mass = 12.3456789012345, ActiveSkillFlags = 5 } };
        n = PacketCodec.WriteSnapshot(b, 99, snaps);
        Span<SingularitySnapshot> outS = stackalloc SingularitySnapshot[4];
        Assert.Equal(99u, PacketCodec.ReadSnapshot(b[..n], outS, out int cnt));
        Assert.Equal(1, cnt); Assert.Equal(snaps[0], outS[0]);

        var ds = new[] { new ConsumeDelta { ConsumedEntityId = 0x01000ABC, ConsumerPlayerId = 3 } };
        n = PacketCodec.WriteConsume(b, 5, ds);
        Span<ConsumeDelta> outD = stackalloc ConsumeDelta[2];
        PacketCodec.ReadConsume(b[..n], outD, out cnt);
        Assert.Equal(ds[0], outD[0]);

        var se = new[] { new SkillCastEvent { Tick = 9, PlayerId = 1, Slot = 2, Aim = new Vector2(1, 0) } };
        n = PacketCodec.WriteSkills(b, se);
        Span<SkillCastEvent> outE = stackalloc SkillCastEvent[2];
        Assert.Equal(1, PacketCodec.ReadSkills(b[..n], outE));
        Assert.Equal(se[0], outE[0]);
    }

    [Fact]
    public void Snapshot_Bandwidth_Under_10KBps_For_4_Players()
    {
        int perSnapshot = 6 + 4 * PacketCodec.SnapshotEntrySize;
        Assert.True(perSnapshot * 30 < 10 * 1024, $"{perSnapshot * 30} B/s");
    }

    [Fact]
    public void Host_Client_State_Sync_Is_Deterministic()
    {
        var net = new LoopbackTransport();
        var host = new SimHost(2024, 1200) { Transport = net, Mode = Accretion.Core.Physics.IntegratorMode.Sequential };
        var player = host.AddSingularity(Archetype.SchwarzschildMaw, false);
        host.AddSingularity(Archetype.KerrVortex, true);
        var client = new SimClient(2024, 0, 1200);
        for (int t = 0; t < 600; t++)
        {
            host.SubmitInput(new InputCmd { Tick = (uint)t, PlayerId = 0, Move = new Vector2(MathF.Cos(t * 0.01f), MathF.Sin(t * 0.01f)), Aim = Vector2.UnitX, Buttons = (ushort)(t % 200 == 0 ? InputCmd.BtnPrimary : 0) });
            host.Step();
            while (net.TryReceive(out var pkt)) client.Receive(pkt);
        }
        // Consumed sets identical on both peers.
        for (int tier = 1; tier <= 5; tier++) Assert.Equal(host.Consumed[tier].ToBytes(), client.Consumed[tier].ToBytes());
        Assert.True(host.Consumed[1].Count() > 0);
        // Client's bodies agree with host's alive state for consumed ids.
        var cw = client.WorldFor(1);
        for (int i = 0; i < 1200; i++) if (host.Consumed[1].Get(i)) Assert.Equal(0, cw.Bodies[i].Alive);
        // Snapshots carry authoritative player state.
        Assert.Equal(2, client.LatestCount);
        var (arena, idx) = host.SlotOf(0);
        Assert.True(Vector2.Distance(client.Latest[0].Pos, arena.World.Attractors[idx].Position) < 20f);
        Assert.True(client.SkillCasts > 0);
        // Two identical hosts stay in lock-step.
        var h2 = new SimHost(2024, 1200) { Mode = Accretion.Core.Physics.IntegratorMode.Sequential };
        h2.AddSingularity(Archetype.SchwarzschildMaw, false); h2.AddSingularity(Archetype.KerrVortex, true);
        var h3 = new SimHost(2024, 1200) { Mode = Accretion.Core.Physics.IntegratorMode.Pooled };
        h3.AddSingularity(Archetype.SchwarzschildMaw, false); h3.AddSingularity(Archetype.KerrVortex, true);
        for (int t = 0; t < 300; t++) { h2.Step(); h3.Step(); }
        Assert.Equal(h2.Consumed[1].ToBytes(), h3.Consumed[1].ToBytes());
        Assert.Equal(h2.Singularities[1].Log10Mass, h3.Singularities[1].Log10Mass);
    }

    [Fact]
    public void Client_Prediction_Reconciles_To_Host()
    {
        var client = new SimClient(1, 0, 100);
        var stats = new Singularity(0, Archetype.KerrVortex, false, 1);
        stats.RecomputeStats();
        for (int i = 0; i < 30; i++) client.Predict(new InputCmd { Move = Vector2.UnitX }, stats.Stats);
        Assert.True(client.PredictedPos.X > 0);
        client.Reconcile(new SingularitySnapshot { Pos = new Vector2(500, 0) });
        Assert.Equal(500f, client.PredictedPos.X);
    }

    [Fact]
    public void Tier_Ascension_Migrates_Singularity_With_Position_Scaling()
    {
        var host = new SimHost(3, 300) { Mode = Accretion.Core.Physics.IntegratorMode.Sequential };
        var s = host.AddSingularity(Archetype.KerrVortex, false);
        s.Log10Mass = ScaleTiers.FloorLog10Mass(2) + 0.01;
        var (a1, i1) = host.SlotOf(0);
        var before = a1.World.Attractors[i1].Position;
        host.Step();
        var (a2, i2) = host.SlotOf(0);
        Assert.Equal(2, a2.TierIndex);
        Assert.Equal(2, s.TierIndex);
        Assert.True(Vector2.Distance(a2.World.Attractors[i2].Position, before * 0.1f) < 5f);
    }

    static SessionData SampleSession()
    {
        var host = new SimHost(77, 800) { Mode = Accretion.Core.Physics.IntegratorMode.Sequential };
        host.AddSingularity(Archetype.QuasarEngine, false);
        host.AddSingularity(Archetype.KerrVortex, true);
        for (int i = 0; i < 400; i++) host.Step();
        return SessionSerializer.Capture(host);
    }

    [Theory]
    [InlineData(SaveMode.DebugJson)]
    [InlineData(SaveMode.ReleaseEnvelope)]
    public void Session_Round_Trip_Both_Modes(SaveMode mode)
    {
        var d = SampleSession();
        var bytes = SaveCodec.Encode(d, mode);
        if (mode == SaveMode.DebugJson) { var txt = Encoding.UTF8.GetString(bytes); Assert.Contains("\"schema_version\"", txt); Assert.Contains("\n", txt); }
        else Assert.True(bytes.AsSpan(0, 4).SequenceEqual(SaveCodec.Magic));
        var back = SaveCodec.DecodeSession(bytes);
        Assert.Equal(d.WorldSeed, back.WorldSeed);
        Assert.Equal(d.ConsumedBitsets, back.ConsumedBitsets);
        Assert.Equal(d.Singularities.Count, back.Singularities.Count);
        Assert.Equal(d.Singularities[0].Log10Mass, back.Singularities[0].Log10Mass);
        // Restore into a fresh host reproduces consumed state and singularity stats.
        var restored = SessionSerializer.Restore(back, 800);
        Assert.Equal(d.ConsumedBitsets[1], Convert.ToBase64String(restored.Consumed[1].ToBytes()));
        Assert.Equal(d.Singularities[0].Log10Mass, restored.Singularities[0].Log10Mass);
        Assert.Equal(d.Singularities[0].Level, restored.Singularities[0].Level);
        Assert.Equal(0, restored.GetArena(1).World.Bodies.Take(800).Count(b => b.Alive == 1 && restored.Consumed[1].Get((int)(b.EntityId & 0xFFFFFF))));
    }

    [Fact]
    public void Release_Envelope_Detects_Tampering()
    {
        var bytes = SaveCodec.Encode(SampleSession(), SaveMode.ReleaseEnvelope);
        var bad = (byte[])bytes.Clone();
        bad[^5] ^= 0xFF;
        Assert.Throws<SaveCorruptException>(() => SaveCodec.DecodeSession(bad));
        var badHash = (byte[])bytes.Clone();
        badHash[10] ^= 0x01;
        Assert.Throws<SaveCorruptException>(() => SaveCodec.DecodeSession(badHash));
    }

    [Fact]
    public void Schema_Migration_V1_To_V2()
    {
        const string v1 = "{\"schema_version\":1,\"seed\":12345,\"tick\":9,\"singularities\":[{\"id\":0,\"archetype\":1,\"tier\":1,\"log10_mass\":-14.0}]}";
        var d = SaveCodec.DecodeSession(Encoding.UTF8.GetBytes(v1));
        Assert.Equal(SchemaVersions.Session, d.SchemaVersion);
        Assert.Equal(12345UL, d.WorldSeed);
        Assert.Equal(1, d.Singularities[0].RespawnsLeft);
        Assert.Throws<SaveCorruptException>(() => SaveCodec.DecodeSession(Encoding.UTF8.GetBytes("{\"schema_version\":99}")));
    }

    [Fact]
    public void Profile_Round_Trip_And_Atomic_Write_With_Backup_Fallback()
    {
        var p = new ProfileData { RunsCompleted = 3, CodexEntries = { "Containment I" }, UnlockedMutations = { 1, 4 } };
        string dir = Path.Combine(Path.GetTempPath(), "accr_test_" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "profile.sav");
        try
        {
            SaveStore.WriteAtomic(path, SaveCodec.Encode(p, SaveMode.ReleaseEnvelope));
            p.RunsCompleted = 4;
            SaveStore.WriteAtomic(path, SaveCodec.Encode(p, SaveMode.ReleaseEnvelope));
            Assert.True(File.Exists(path + ".bak")); Assert.False(File.Exists(path + ".tmp"));
            Assert.Equal(4, SaveStore.Read(path, SaveCodec.DecodeProfile).RunsCompleted);
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            Assert.Equal(3, SaveStore.Read(path, SaveCodec.DecodeProfile).RunsCompleted); // falls back to .bak
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void Consume_Chunked_Deltas_Over_400_Without_Buffer_Overflow()
    {
        var net = new LoopbackTransport();
        var host = new SimHost(1001, 1000) { Transport = net, Mode = IntegratorMode.Sequential };
        var player = host.AddSingularity(Archetype.SchwarzschildMaw, false, 1, Vector2.Zero);
        var client = new SimClient(1001, 0, 1000);

        var a = host.GetArena(1);
        // Position 450 bodies within player's starting horizon (at 0,0 with radius >= 1.5)
        for (int i = 0; i < 450; i++)
        {
            a.World.Bodies[i].Position = new Vector2(0.5f, 0.5f);
            a.World.Bodies[i].MassResistance = 0.1f;
        }

        host.Step();
        int consumedCount = host.Consumed[1].Count();
        Assert.True(consumedCount >= 400, $"Expected >= 400 consumed, got {consumedCount}");

        // Broadcast tick happens (SnapshotIntervalTicks == 2)
        host.Step();

        int clientDeltasReceived = 0;
        while (net.TryReceive(out var pkt))
        {
            if (pkt.Length > 0 && (PacketType)pkt[0] == PacketType.ConsumeDelta)
            {
                Assert.True(pkt.Length <= PacketCodec.MaxPacket, $"Packet length {pkt.Length} exceeds MaxPacket {PacketCodec.MaxPacket}");
                clientDeltasReceived++;
            }
            client.Receive(pkt);
        }

        Assert.True(clientDeltasReceived >= 2, $"Expected at least 2 chunked packets for 400+ deltas, got {clientDeltasReceived}");
        Assert.Equal(host.Consumed[1].Count(), client.Consumed[1].Count());
    }

    [Fact]
    public void SimClient_Ambient_Matter_Accelerates_And_Authoritative_Deltas_Control_Consumption()
    {
        var net = new LoopbackTransport();
        var host = new SimHost(42, 500) { Transport = net, Mode = IntegratorMode.Sequential };
        var player = host.AddSingularity(Archetype.SchwarzschildMaw, false);
        var client = new SimClient(42, 0, 500);

        var cw = client.WorldFor(1);
        cw.Mode = IntegratorMode.Sequential;
        var p0 = cw.Bodies[50].Position;

        for (int t = 0; t < 120; t++)
        {
            host.Step();
            while (net.TryReceive(out var pkt)) client.Receive(pkt);
            client.Step();
        }

        var p1 = cw.Bodies[50].Position;
        Assert.NotEqual(p0, p1);

        Assert.Equal(host.Consumed[1].Count(), client.Consumed[1].Count());
        for (int i = 0; i < 500; i++)
        {
            if (host.Consumed[1].Get(i))
                Assert.Equal(0, cw.Bodies[i].Alive);
            else
                Assert.Equal(1, cw.Bodies[i].Alive);
        }
    }

    [Fact]
    public void Session_Save_And_Restore_Open_Mutation_Draft_And_Zero_Arena1_Leak()
    {
        var host = new SimHost(77, 300) { Mode = IntegratorMode.Sequential };
        var s = host.AddSingularity(Archetype.KerrVortex, false, 3, new Vector2(100, 150));
        s.Log10Mass = ScaleTiers.FloorLog10Mass(3) + 2.0;
        s.AddEssence(Defs.EssenceForLevel(1) + 10);
        Assert.True(s.DraftOpen);
        int[] originalChoices = (int[])s.DraftChoices.Clone();

        var sessionData = SessionSerializer.Capture(host);
        var restored = SessionSerializer.Restore(sessionData, 300);

        var a1 = restored.Arenas[1];
        if (a1 != null) Assert.Empty(a1.Members);

        var (a3, idx) = restored.SlotOf(s.Id);
        Assert.Equal(3, a3.TierIndex);
        var restoredSingularity = restored.Singularities[s.Id];
        Assert.True(restoredSingularity.DraftOpen, "Draft should remain open after restore");
        Assert.Equal(originalChoices, restoredSingularity.DraftChoices);
        Assert.Equal(s.PendingDrafts, restoredSingularity.PendingDrafts);
    }

    [Fact]
    public void Release_Envelope_Authenticates_Schema_Version_And_Enforces_Decompression_Cap()
    {
        var d = SampleSession();
        var bytes = SaveCodec.Encode(d, SaveMode.ReleaseEnvelope);

        var badSchema = (byte[])bytes.Clone();
        badSchema[4] ^= 0x01;
        Assert.Throws<SaveCorruptException>(() => SaveCodec.DecodeSession(badSchema));

        var zeroSchema = (byte[])bytes.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(zeroSchema.AsSpan(4, 4), 0);
        var hashInput = new byte[4 + zeroSchema.Length - SaveCodec.HeaderSize];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(hashInput.AsSpan(0, 4), 0);
        zeroSchema.AsSpan(SaveCodec.HeaderSize).CopyTo(hashInput.AsSpan(4));
        System.Security.Cryptography.SHA256.HashData(hashInput).CopyTo(zeroSchema, 8);
        var ex = Assert.Throws<SaveCorruptException>(() => SaveCodec.DecodeSession(zeroSchema));
        Assert.Contains("invalid schema_version", ex.Message);
    }

    private sealed class CapturingLog : ILog
    {
        public readonly record struct Entry(LogLevel Level, string Category, string Message, LogContext Context, Exception? Exception);
        public readonly List<Entry> Entries = new();

        public void Write(LogLevel level, string category, string message, LogContext ctx = default, Exception? ex = null)
            => Entries.Add(new Entry(level, category, message, ctx, ex));
    }

    [Fact]
    public void Packet_Rejection_And_TryDecode_Log_Warnings_Without_Throwing()
    {
        var log = new CapturingLog();
        Span<byte> buf = stackalloc byte[PacketCodec.MaxPacket];
        Span<SingularitySnapshot> snaps = stackalloc SingularitySnapshot[4];
        Span<ConsumeDelta> deltas = stackalloc ConsumeDelta[4];
        Span<SkillCastEvent> skills = stackalloc SkillCastEvent[4];

        // 1. Short / truncated buffers return false and log warnings instead of throwing
        Assert.False(PacketCodec.TryDecodeInput(buf[..5], out _, log));
        Assert.False(PacketCodec.TryDecodeSnapshot(buf[..4], snaps, out _, out _, log));
        Assert.False(PacketCodec.TryDecodeConsume(buf[..4], deltas, out _, out _, log));
        Assert.False(PacketCodec.TryDecodeSkills(buf[..1], skills, out _, log));

        // 2. Truncated payload relative to declared entry count
        int snapLen = PacketCodec.WriteSnapshot(buf, 10, new[]
        {
            new SingularitySnapshot { Id = 0, TierIndex = 1, Pos = Vector2.Zero, Vel = Vector2.Zero, Log10Mass = -14.0 }
        });
        Assert.False(PacketCodec.TryDecodeSnapshot(buf[..(snapLen - 3)], snaps, out _, out _, log));

        // 3. Non-finite float/double payloads are rejected
        int nanInputLen = PacketCodec.WriteInput(buf, new InputCmd { Tick = 42, PlayerId = 0, Move = new Vector2(float.NaN, 0f), Aim = Vector2.UnitX });
        Assert.False(PacketCodec.TryDecodeInput(buf[..nanInputLen], out _, log));

        int badTierSnapLen = PacketCodec.WriteSnapshot(buf, 12, new[]
        {
            new SingularitySnapshot { Id = 0, TierIndex = 99, Pos = Vector2.Zero, Vel = Vector2.Zero, Log10Mass = -14.0 }
        });
        Assert.False(PacketCodec.TryDecodeSnapshot(buf[..badTierSnapLen], snaps, out _, out _, log));

        // 4. Receive path on SimClient and SimHost handles untrusted/malformed packets without throwing
        var client = new SimClient(2024, 0, 200) { Logger = log };
        client.Receive(ReadOnlySpan<byte>.Empty);
        client.Receive(new byte[] { 0xFF, 1, 2, 3 });
        client.Receive(buf[..(snapLen - 3)]);

        // ConsumeDelta with out-of-range tier/entity ID is rejected safely
        int badConsumeLen = PacketCodec.WriteConsume(buf, 15, new[]
        {
            new ConsumeDelta { ConsumedEntityId = TierSpawner.MakeId(9, 5), ConsumerPlayerId = 0 }
        });
        client.Receive(buf[..badConsumeLen]);
        Assert.True(client.RejectedPackets >= 4);

        var host = new SimHost(2024, 200) { Logger = log };
        host.AddSingularity(Archetype.KerrVortex, false);
        host.AddSingularity(Archetype.SchwarzschildMaw, true);
        Assert.False(host.ReceiveInput(buf[..5]));
        // InputCmd targeting AI rival slot is rejected
        int rivalInputLen = PacketCodec.WriteInput(buf, new InputCmd { Tick = 1, PlayerId = 1, Move = Vector2.UnitX, Aim = Vector2.UnitX });
        Assert.False(host.ReceiveInput(buf[..rivalInputLen]));
        Assert.True(host.RejectedPackets >= 2);

        Assert.All(log.Entries, e =>
        {
            Assert.Equal(LogLevel.Warn, e.Level);
            Assert.Equal("Net", e.Category);
        });
    }

    [Fact]
    public void LogSink_Rotates_At_1MB_Formats_Context_And_Never_Throws()
    {
        string dir = Path.Combine(Path.GetTempPath(), "accr_logs_" + Guid.NewGuid().ToString("N"));
        string logPath = Path.Combine(dir, "errors.log");
        var consoleLines = new List<string>();
        try
        {
            var sink = new RotatingFileLog(logPath, RotatingFileLog.DefaultMaxBytes, (_, line) => consoleLines.Add(line));
            sink.Info("Sim", "Step completed", tick: 120, playerId: 0, tier: 2);
            Assert.Single(consoleLines);
            Assert.Contains("[INFO] [Sim] [tick=120 player=0 tier=2] Step completed", consoleLines[0]);
            Assert.True(File.Exists(logPath));

            // Write enough data to exceed 1 MB (1,000,000 bytes) and trigger rotation to errors.log.1
            string chunk = new string('X', 250_000);
            for (int i = 0; i < 4; i++)
                sink.Warn("Test", chunk, tick: (uint)i);

            // Next write pushes past 1,000,000 bytes -> rotates current file to .1 and writes to fresh file
            sink.Error("Crash", "Post-rotation error", new InvalidOperationException("boom"), tick: 999, playerId: 1, tier: 4);

            string rotatedPath = logPath + ".1";
            Assert.True(File.Exists(rotatedPath), "Expected rotated errors.log.1 to exist");
            Assert.True(new FileInfo(rotatedPath).Length >= 1_000_000, "Rotated log should hold the ~1MB batch");
            Assert.True(new FileInfo(logPath).Length < 10_000, "Active log should contain only post-rotation entry");
            string activeText = File.ReadAllText(logPath);
            Assert.Contains("[ERROR] [Crash] [tick=999 player=1 tier=4] Post-rotation error", activeText);
            Assert.Contains("InvalidOperationException: boom", activeText);

            // No-throw guarantees: invalid path, directory-as-file path, and throwing console callback
            var badPathSink = new RotatingFileLog(
                dir, // directory path instead of a file path -> File.AppendAllText fails internally
                1024,
                (_, _) => throw new InvalidOperationException("console broken"));
            var ex = Record.Exception(() => badPathSink.Error("Sim", "Must not throw", new Exception("inner")));
            Assert.Null(ex);

            var emptySink = new RotatingFileLog("");
            Assert.Null(Record.Exception(() => emptySink.Info("Sim", "No file path")));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Save_Backup_Fallback_Schema_Migration_And_Bounded_Retry_Log_Correctly()
    {
        var log = new CapturingLog();
        var p = new ProfileData { RunsCompleted = 5 };
        string dir = Path.Combine(Path.GetTempPath(), "accr_save_log_" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "profile.sav");
        try
        {
            // 1. Backup fallback logging
            SaveStore.WriteAtomic(path, SaveCodec.Encode(p, SaveMode.ReleaseEnvelope));
            p.RunsCompleted = 6;
            SaveStore.WriteAtomic(path, SaveCodec.Encode(p, SaveMode.ReleaseEnvelope));
            File.WriteAllBytes(path, new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }); // corrupt primary save

            var loaded = SaveCodec.Load(path, SaveCodec.DecodeProfile, log);
            Assert.Equal(5, loaded.RunsCompleted);
            Assert.Contains(log.Entries, e => e.Level == LogLevel.Warn && e.Category == "Save" && e.Message.Contains(".bak"));

            // 2. Schema migration logging
            log.Entries.Clear();
            const string v1Json = "{\"schema_version\":1,\"seed\":777,\"tick\":12,\"singularities\":[]}";
            var migrated = SaveCodec.DecodeSession(Encoding.UTF8.GetBytes(v1Json), log);
            Assert.Equal(SchemaVersions.Session, migrated.SchemaVersion);
            Assert.Equal(777UL, migrated.WorldSeed);
            Assert.Contains(log.Entries, e => e.Level == LogLevel.Info && e.Category == "Save" && e.Message.Contains("v1 to v2"));

            // 3. Bounded retry: succeeds on 3rd attempt after 2 transient IOExceptions
            log.Entries.Clear();
            int attempts = 0;
            SaveStore.WriteWithRetry(path, new byte[] { 1, 2, 3 }, (_, _) =>
            {
                if (++attempts < 3) throw new IOException("transient sharing violation");
            }, maxRetries: 3, retryDelayMs: 0, log: log);
            Assert.Equal(3, attempts);
            Assert.Equal(2, log.Entries.Count(e => e.Level == LogLevel.Warn && e.Category == "Save"));

            // 4. Bounded retry exhaustion: stops at maxRetries and logs Error
            log.Entries.Clear();
            int failAttempts = 0;
            Assert.Throws<IOException>(() => SaveStore.WriteWithRetry(path, new byte[] { 1 }, (_, _) =>
            {
                failAttempts++;
                throw new IOException("disk full");
            }, maxRetries: 3, retryDelayMs: 0, log: log));
            Assert.Equal(3, failAttempts);
            Assert.Equal(2, log.Entries.Count(e => e.Level == LogLevel.Warn && e.Category == "Save"));
            Assert.Equal(1, log.Entries.Count(e => e.Level == LogLevel.Error && e.Category == "Save"));

            // 5. TryWriteAtomic returns false and populates errorMessage when path is a directory
            bool ok = SaveStore.TryWriteAtomic(dir, new byte[] { 1, 2 }, out string? errMsg, maxRetries: 2, retryDelayMs: 0, log: log);
            Assert.False(ok);
            Assert.False(string.IsNullOrWhiteSpace(errMsg));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Simulation_Boundary_Guards_Reject_Invalid_Arguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GravityWorld(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GravityWorld(6, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GravityWorld(1, 1, capacity: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Arena(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Arena(1, 1, bodyCount: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimHost(1, bodiesPerTier: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimClient(1, 0, bodies: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TierSpawner.Generate(1, 1, count: 0));
    }

    [Fact]
    public void MultiPeer_4Player_FFA_And_LobbyMetadata_Sync_Deterministically()
    {
        var log = new CapturingLog();
        var mesh = new MockSteamRelayMesh();
        var hostTransport = mesh.CreateTransport(0, log);
        var client1Transport = mesh.CreateTransport(1, log);
        var client2Transport = mesh.CreateTransport(2, log);

        const ulong seed = 20261108UL;
        ulong lobbyId = hostTransport.CreateLobby(maxMembers: 4, worldSeed: seed, hostArchetype: (byte)Archetype.SchwarzschildMaw);
        Assert.NotEqual(0UL, lobbyId);

        // Verify LobbyMetadata binary and key-value round-trip
        Assert.True(mesh.TryGetLobbyMetadata(lobbyId, out var meta));
        Span<byte> metaBuf = stackalloc byte[LobbyMetadata.BinarySize];
        Assert.Equal(LobbyMetadata.BinarySize, LobbyMetadata.Write(metaBuf, meta));
        Assert.True(LobbyMetadata.TryRead(metaBuf, out var decodedMeta, log));
        Assert.Equal(meta, decodedMeta);
        Assert.True(LobbyMetadata.TryFromLobbyData(lobbyId, meta.ToLobbyDataDictionary(), out var kvMeta, log));
        Assert.Equal(meta, kvMeta);

        Assert.True(client1Transport.JoinLobby(lobbyId, out ulong seed1, out int pid1));
        Assert.True(client2Transport.JoinLobby(lobbyId, out ulong seed2, out int pid2));
        Assert.Equal(seed, seed1);
        Assert.Equal(seed, seed2);
        Assert.Equal(1, pid1);
        Assert.Equal(2, pid2);

        var host = new SimHost(seed, 800)
        {
            Transport = hostTransport,
            Mode = IntegratorMode.Sequential,
            Logger = log,
        };
        // Player 0: Host, Player 1 & 2: Remote Clients, Player 3: AI Rival
        host.AddSingularity(Archetype.SchwarzschildMaw, rival: false);
        host.AddSingularity(Archetype.KerrVortex, rival: false);
        host.AddSingularity(Archetype.QuasarEngine, rival: false);
        host.AddSingularity(Archetype.SchwarzschildMaw, rival: true);

        Assert.True(host.AddPeer(1));
        Assert.True(host.AddPeer(2));
        Assert.Equal(2, host.ConnectedPeerCount);

        var client1 = new SimClient(seed1, (byte)pid1, 800) { Logger = log };
        var client2 = new SimClient(seed2, (byte)pid2, 800) { Logger = log };

        for (int t = 0; t < 300; t++)
        {
            host.SubmitInput(new InputCmd
            {
                Tick = (uint)t,
                PlayerId = 0,
                Move = new Vector2(MathF.Cos(t * 0.02f), MathF.Sin(t * 0.02f)),
                Aim = Vector2.UnitX,
                Buttons = (ushort)(t % 120 == 0 ? InputCmd.BtnPrimary : 0),
            });

            client1Transport.SendInput(new InputCmd
            {
                Tick = (uint)t,
                PlayerId = 1,
                Move = new Vector2(MathF.Sin(t * 0.03f), MathF.Cos(t * 0.03f)),
                Aim = Vector2.UnitY,
                Buttons = (ushort)(t % 150 == 0 ? InputCmd.BtnPrimary : 0),
            });

            client2Transport.SendInput(new InputCmd
            {
                Tick = (uint)t,
                PlayerId = 2,
                Move = new Vector2(-MathF.Cos(t * 0.025f), MathF.Sin(t * 0.025f)),
                Aim = -Vector2.UnitX,
                Buttons = 0,
            });

            hostTransport.PumpToHost(host);
            host.Step();

            client1Transport.PumpToClient(client1);
            client2Transport.PumpToClient(client2);
            client1.Step();
            client2.Step();
        }

        // Verify 30 Hz snapshots & consume deltas arrived at both remote peers
        Assert.Equal(4, client1.LatestCount);
        Assert.Equal(4, client2.LatestCount);
        Assert.Equal(300u, client1.LastSnapshotTick);
        Assert.Equal(300u, client2.LastSnapshotTick);
        Assert.True(hostTransport.SentPackets >= 300); // 150 snapshot ticks * 2 peers + consume/skill packets
        Assert.Equal(0, hostTransport.DroppedPackets);
        Assert.Equal(0, client1Transport.DroppedPackets);
        Assert.Equal(0, client2Transport.DroppedPackets);

        // Both remote clients moved from their spawn positions due to routed InputCmds
        var (a1, idx1) = host.SlotOf(1);
        var (a2, idx2) = host.SlotOf(2);
        Assert.True(Vector2.Distance(client1.Latest[1].Pos, a1.World.Attractors[idx1].Position) < 1f);
        Assert.True(Vector2.Distance(client2.Latest[2].Pos, a2.World.Attractors[idx2].Position) < 1f);

        // Consumed bitsets are identical across Host, Client 1, and Client 2 across all 5 tiers
        for (int tier = 1; tier <= ScaleTiers.MaxTier; tier++)
        {
            byte[] hostBits = host.Consumed[tier].ToBytes();
            Assert.Equal(hostBits, client1.Consumed[tier].ToBytes());
            Assert.Equal(hostBits, client2.Consumed[tier].ToBytes());
        }
        Assert.True(host.Consumed[1].Count() > 0);
    }

    [Fact]
    public void Untrusted_Peer_Spoofing_And_Oversized_MTU_Are_Rejected()
    {
        var log = new CapturingLog();
        var mesh = new MockSteamRelayMesh();
        var hostTransport = mesh.CreateTransport(0, log);
        var peer1Transport = mesh.CreateTransport(1, log);

        var host = new SimHost(999, 200)
        {
            Transport = hostTransport,
            Mode = IntegratorMode.Sequential,
            Logger = log,
        };
        host.AddSingularity(Archetype.SchwarzschildMaw, rival: false); // 0: Host
        host.AddSingularity(Archetype.KerrVortex, rival: false);       // 1: Peer 1
        host.AddSingularity(Archetype.QuasarEngine, rival: false);     // 2: Peer 2
        host.AddSingularity(Archetype.SchwarzschildMaw, rival: true);       // 3: AI Rival

        host.AddPeer(1);
        host.AddPeer(2);

        // 1. Remote peer 1 attempts to spoof Host (PlayerId = 0)
        peer1Transport.SendInput(new InputCmd { Tick = 1, PlayerId = 0, Move = Vector2.UnitX, Aim = Vector2.UnitX });
        // 2. Remote peer 1 attempts to spoof Peer 2 (PlayerId = 2)
        peer1Transport.SendInput(new InputCmd { Tick = 1, PlayerId = 2, Move = Vector2.UnitX, Aim = Vector2.UnitX });
        // 3. Remote peer 1 attempts to control AI Rival (PlayerId = 3)
        peer1Transport.SendInput(new InputCmd { Tick = 1, PlayerId = 3, Move = Vector2.UnitX, Aim = Vector2.UnitX });

        int processed = hostTransport.PumpToHost(host);
        Assert.Equal(3, processed);
        Assert.Equal(3, host.RejectedPackets);
        Assert.Equal(3, hostTransport.DroppedPackets);

        // Also verify direct ReceiveInput(pkt) rejects PlayerId = 0 (host) and unregistered peers
        Span<byte> buf = stackalloc byte[PacketCodec.InputCmdSize];
        PacketCodec.WriteInput(buf, new InputCmd { Tick = 2, PlayerId = 0, Move = Vector2.UnitX, Aim = Vector2.UnitX });
        Assert.False(host.ReceiveInput(buf));

        host.RemovePeer(2);
        PacketCodec.WriteInput(buf, new InputCmd { Tick = 2, PlayerId = 2, Move = Vector2.UnitX, Aim = Vector2.UnitX });
        Assert.False(host.ReceiveInput(buf));

        // 4. Oversized (> 1200 B MTU) and empty outbound/inbound packets are dropped and logged without throwing
        byte[] oversized = new byte[PacketCodec.MaxPacket + 64];
        hostTransport.Send(1, oversized, reliable: true);
        hostTransport.Send(1, ReadOnlySpan<byte>.Empty, reliable: false);
        mesh.GetEndpoint(0).InjectRawIncomingFrame(1, new byte[] { 1, 2, 3 }, PacketCodec.MaxPacket + 10);
        hostTransport.PumpToHost(host);
        Assert.Equal(6, hostTransport.DroppedPackets);
    }

    [Fact]
    public void Steam_Cloud_Sync_Restores_Deleted_Or_Corrupted_Local_Save_And_Rejects_Tampered_Cloud_Bytes()
    {
        var log = new CapturingLog();
        var cloud = new MockSteamCloudStorage();
        var profile = new ProfileData
        {
            RunsCompleted = 9,
            CodexEntries = { "Horizon I", "Relativistic Jets" },
            UnlockedMutations = { 2, 5, 8 },
        };

        string dir = Path.Combine(Path.GetTempPath(), "accr_cloud_" + Guid.NewGuid().ToString("N"));
        string localPath = Path.Combine(dir, "profile.sav");
        const string remoteName = "profile.sav";

        try
        {
            // 1. WriteAtomic + SyncToCloud stores the verified ReleaseEnvelope in cloud storage
            byte[] encoded = SaveCodec.Encode(profile, SaveMode.ReleaseEnvelope);
            SaveStore.WriteAtomic(localPath, encoded, cloud, remoteName, log);
            Assert.True(cloud.FileExists(remoteName));
            Assert.Equal(encoded, cloud.FileRead(remoteName));

            // 2. Delete local file (no .bak exists) -> TryRestoreFromCloud recovers it atomically
            File.Delete(localPath);
            Assert.False(File.Exists(localPath));
            Assert.True(SaveStore.TryRestoreFromCloud(localPath, remoteName, cloud, log));
            Assert.True(File.Exists(localPath));
            var restored = SaveStore.Read(localPath, SaveCodec.DecodeProfile, log);
            Assert.Equal(9, restored.RunsCompleted);
            Assert.Equal(profile.CodexEntries, restored.CodexEntries);

            // 3. Corrupt local file (and ensure .bak is absent) -> TryRestoreFromCloud recovers it
            if (File.Exists(localPath + ".bak")) File.Delete(localPath + ".bak");
            File.WriteAllBytes(localPath, new byte[] { 0xBAD0 & 0xFF, 0x00, 0xFF });
            Assert.True(SaveStore.TryRestoreFromCloud(localPath, remoteName, cloud, log));
            Assert.Equal(9, SaveStore.Read(localPath, SaveCodec.DecodeProfile, log).RunsCompleted);

            // 4. Tamper with cloud bytes -> TryRestoreFromCloud rejects tampered envelope and logs a warning
            File.Delete(localPath);
            if (File.Exists(localPath + ".bak")) File.Delete(localPath + ".bak");
            byte[] tampered = (byte[])encoded.Clone();
            tampered[^4] ^= 0xFF;
            cloud.FileWrite(remoteName, tampered);

            log.Entries.Clear();
            Assert.False(SaveStore.TryRestoreFromCloud(localPath, remoteName, cloud, log));
            Assert.False(File.Exists(localPath));
            Assert.Contains(log.Entries, e => e.Level == LogLevel.Warn && e.Category == "Save");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void MockSteamCloudStorage_Guards_Against_Null_And_Whitespace_Keys()
    {
        var cloud = new MockSteamCloudStorage();
        Assert.False(cloud.FileExists(null!));
        Assert.False(cloud.FileExists(""));
        Assert.False(cloud.FileExists("   "));
        Assert.Null(cloud.FileRead(null!));
        Assert.Null(cloud.FileRead(""));
        Assert.Null(cloud.FileRead("   "));
        Assert.False(cloud.FileWrite(null!, new byte[] { 1, 2 }));
        Assert.False(cloud.FileWrite("", new byte[] { 1, 2 }));
        Assert.False(cloud.FileWrite("   ", new byte[] { 1, 2 }));

        cloud.IsCloudEnabled = false;
        Assert.False(cloud.FileExists("valid.sav"));
        Assert.Null(cloud.FileRead("valid.sav"));
        Assert.False(cloud.FileWrite("valid.sav", new byte[] { 1, 2 }));
    }

    [Fact]
    public void AmbientSync_RoundTrips_AndSoftCorrectsClientDrift()
    {
        Span<byte> buf = stackalloc byte[PacketCodec.MaxPacket];
        var src = new[]
        {
            new AmbientBodySync { EntityId = TierSpawner.MakeId(1, 3), Pos = new Vector2(12.5f, -44.25f), Vel = new Vector2(1.5f, -2.5f), OrbitState = 1 },
            new AmbientBodySync { EntityId = TierSpawner.MakeId(1, 7), Pos = new Vector2(-100f, 80f), Vel = new Vector2(0f, 4f), OrbitState = 0 },
        };
        int len = PacketCodec.WriteAmbientSync(buf, 42u, src);
        var dst = new AmbientBodySync[4];
        Assert.True(PacketCodec.TryDecodeAmbientSync(buf[..len], dst, out uint tick, out int count));
        Assert.Equal(42u, tick);
        Assert.Equal(2, count);
        Assert.Equal(src[0].EntityId, dst[0].EntityId);
        Assert.Equal(src[0].Pos, dst[0].Pos);
        Assert.Equal(src[1].Vel, dst[1].Vel);
        Assert.Equal((byte)1, dst[0].OrbitState);

        var transport = new LoopbackTransport();
        var host = new SimHost(77UL) { BodiesPerTier = 16, Transport = transport };
        host.AddSingularity(Archetype.SchwarzschildMaw, false, 1, Vector2.Zero);
        var client = new SimClient(77UL, 0, 16);
        var cw = client.WorldFor(1);

        // Introduce bounded ambient drift (< 60u) on client body index 5
        var hostBodyPosBefore = host.GetArena(1).World.Bodies[5].Position;
        cw.Bodies[5].Position = hostBodyPosBefore + new Vector2(18f, 0f);
        float driftBefore = Vector2.Distance(cw.Bodies[5].Position, host.GetArena(1).World.Bodies[5].Position);

        for (int t = 0; t < 4; t++) host.Step();
        while (transport.TryReceive(out byte[] pkt)) client.Receive(pkt);

        Assert.True(client.AmbientSyncs > 0);
        float driftAfter = Vector2.Distance(cw.Bodies[5].Position, host.GetArena(1).World.Bodies[5].Position);
        Assert.True(driftAfter < driftBefore, $"Expected client ambient drift to shrink ({driftBefore} -> {driftAfter}).");
    }

    [Fact]
    public void DetMath_SinCos_MatchesStandardMathFWithinTolerance()
    {
        for (int i = -100; i <= 100; i++)
        {
            float a = i * (DetMath.Pi / 25f);
            Assert.True(MathF.Abs(DetMath.Sin(a) - MathF.Sin(a)) < 1e-4f, $"Sin mismatch at {a}");
            Assert.True(MathF.Abs(DetMath.Cos(a) - MathF.Cos(a)) < 1e-4f, $"Cos mismatch at {a}");
        }
    }
}
