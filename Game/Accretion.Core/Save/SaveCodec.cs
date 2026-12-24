using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Accretion.Core.Logging;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;
using Accretion.Core.Scale;
using System.Numerics;

namespace Accretion.Core.Save;

/// <summary>
/// Dual-mode save codec. Debug: indented UTF-8 JSON. Release: "ACCR" | schema_version (i32 LE) | SHA-256 (32) | GZip(JSON).
/// Decode auto-detects the format so Debug and Release saves are mutually loadable.
/// </summary>
public static class SaveCodec
{
    public static readonly byte[] Magic = { (byte)'A', (byte)'C', (byte)'C', (byte)'R' };
    public const int HeaderSize = 4 + 4 + 32;

#if DEBUG
    public static SaveMode DefaultMode = SaveMode.DebugJson;
#else
    public static SaveMode DefaultMode = SaveMode.ReleaseEnvelope;
#endif

    public static byte[] Encode(ProfileData d, SaveMode? mode = null)
        => Wrap(JsonSerializer.SerializeToUtf8Bytes(d, mode == SaveMode.DebugJson || (mode == null && DefaultMode == SaveMode.DebugJson)
            ? SaveJsonContextIndented.Default.ProfileData : SaveJsonContext.Default.ProfileData), d.SchemaVersion, mode ?? DefaultMode);

    public static byte[] Encode(SessionData d, SaveMode? mode = null)
        => Wrap(JsonSerializer.SerializeToUtf8Bytes(d, mode == SaveMode.DebugJson || (mode == null && DefaultMode == SaveMode.DebugJson)
            ? SaveJsonContextIndented.Default.SessionData : SaveJsonContext.Default.SessionData), d.SchemaVersion, mode ?? DefaultMode);

    public const int MaxDecompressedBytes = 16 * 1024 * 1024;

    private static byte[] Wrap(byte[] json, int schema, SaveMode mode)
    {
        if (mode == SaveMode.DebugJson) return json;
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true)) gz.Write(json);
        byte[] payload = ms.ToArray();
        var hashInput = new byte[4 + payload.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(hashInput.AsSpan(0, 4), schema);
        payload.CopyTo(hashInput, 4);
        byte[] hash = SHA256.HashData(hashInput);
        var outp = new byte[HeaderSize + payload.Length];
        Magic.CopyTo(outp, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(outp.AsSpan(4), schema);
        hash.CopyTo(outp, 8);
        payload.CopyTo(outp, HeaderSize);
        return outp;
    }

    /// <summary>Returns the raw UTF-8 JSON, verifying the envelope checksum when present.</summary>
    public static byte[] Unwrap(byte[] data)
    {
        if (data.Length >= HeaderSize && data.AsSpan(0, 4).SequenceEqual(Magic))
        {
            int schema = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4, 4));
            if (schema < 1) throw new SaveCorruptException("invalid schema_version in envelope: " + schema);
            var payload = data.AsSpan(HeaderSize);
            var hashInput = new byte[4 + payload.Length];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(hashInput.AsSpan(0, 4), schema);
            payload.CopyTo(hashInput.AsSpan(4));
            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(hashInput, hash);
            if (!hash.SequenceEqual(data.AsSpan(8, 32))) throw new SaveCorruptException("checksum mismatch (save corrupted or tampered)");
            try
            {
                using var gz = new GZipStream(new MemoryStream(payload.ToArray()), CompressionMode.Decompress);
                using var o = new MemoryStream();
                byte[] chunk = new byte[8192];
                int totalRead = 0;
                int read;
                while ((read = gz.Read(chunk, 0, chunk.Length)) > 0)
                {
                    totalRead += read;
                    if (totalRead > MaxDecompressedBytes) throw new SaveCorruptException("decompressed save size exceeds cap of 16MB");
                    o.Write(chunk, 0, read);
                }
                return o.ToArray();
            }
            catch (InvalidDataException e) { throw new SaveCorruptException("gzip payload invalid: " + e.Message); }
        }
        return data;
    }

    public static ProfileData DecodeProfile(byte[] data) => DecodeProfile(data, null);

    public static ProfileData DecodeProfile(byte[] data, ILog? log)
    {
        var node = Parse(data);
        SaveMigrator.Migrate(node, SchemaVersions.Profile, SaveMigrator.ProfileSteps, log);
        return node.Deserialize(SaveJsonContext.Default.ProfileData) ?? throw new SaveCorruptException("empty profile");
    }

    public static SessionData DecodeSession(byte[] data) => DecodeSession(data, null);

    public static SessionData DecodeSession(byte[] data, ILog? log)
    {
        try
        {
            var node = Parse(data);
            SaveMigrator.Migrate(node, SchemaVersions.Session, SaveMigrator.SessionSteps, log);
            return node.Deserialize(SaveJsonContext.Default.SessionData) ?? throw new SaveCorruptException("empty session");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or OverflowException)
        {
            throw new SaveCorruptException("invalid session: " + e.Message);
        }
    }

    /// <summary>Reads the save; if corrupted or missing, logs a warning and falls back to the .bak rotation.</summary>
    public static T Load<T>(string path, Func<byte[], T> decode, ILog? log = null) => SaveStore.Read(path, decode, log);

    private static JsonNode Parse(byte[] data)
    {
        try { return JsonNode.Parse(Unwrap(data)) ?? throw new SaveCorruptException("null json"); }
        catch (JsonException e) { throw new SaveCorruptException("invalid json: " + e.Message); }
    }
}

/// <summary>Engine-agnostic Steam Remote Storage (ISteamRemoteStorage) cloud save contract.</summary>
public interface ISteamCloudStorage
{
    bool IsCloudEnabled { get; }
    bool FileExists(string remoteName);
    byte[]? FileRead(string remoteName);
    bool FileWrite(string remoteName, ReadOnlySpan<byte> data);
}

/// <summary>
/// In-memory or mock implementation of <see cref="ISteamCloudStorage"/> used for tests and offline/mock presentation mode.
/// </summary>
public sealed class MockSteamCloudStorage : ISteamCloudStorage
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    public bool IsCloudEnabled { get; set; } = true;

    public bool FileExists(string remoteName)
        => IsCloudEnabled && !string.IsNullOrWhiteSpace(remoteName) && _files.ContainsKey(remoteName);

    public byte[]? FileRead(string remoteName)
        => IsCloudEnabled && !string.IsNullOrWhiteSpace(remoteName) && _files.TryGetValue(remoteName, out var d)
            ? (byte[])d.Clone()
            : null;

    public bool FileWrite(string remoteName, ReadOnlySpan<byte> data)
    {
        if (!IsCloudEnabled || string.IsNullOrWhiteSpace(remoteName)) return false;
        _files[remoteName] = data.ToArray();
        return true;
    }
}

/// <summary>Atomic *.tmp -> *.bak rotation writes and platform save paths.</summary>
public static class SaveStore
{
    public const int DefaultMaxRetries = 3;

    public static string RootFor(ulong steamId64)
    {
        string baseDir = OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        return Path.Combine(baseDir, "Accretion", "saves", steamId64.ToString());
    }

    public static void WriteAtomic(string path, byte[] data)
        => WriteAtomic(path, data, DefaultMaxRetries, retryDelayMs: 20, log: null);

    public static void WriteAtomic(string path, byte[] data, int maxRetries, int retryDelayMs = 20, ILog? log = null)
        => WriteWithRetry(path, data, WriteAtomicCore, maxRetries, retryDelayMs, log);

    public static void WriteAtomic(string path, byte[] data, ISteamCloudStorage? cloud, string? remoteName = null, ILog? log = null)
    {
        WriteAtomic(path, data, DefaultMaxRetries, retryDelayMs: 20, log: log);
        if (cloud != null)
        {
            SyncToCloud(path, remoteName ?? Path.GetFileName(path), cloud, log);
        }
    }

    private static void WriteAtomicCore(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp", bak = path + ".bak";
        File.WriteAllBytes(tmp, data);
        if (!File.ReadAllBytes(tmp).AsSpan().SequenceEqual(data)) throw new IOException("tmp verification failed");
        if (File.Exists(path)) File.Move(path, bak, overwrite: true);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Executes a save write with bounded retries on transient I/O or access errors, logging each retry and final failure.</summary>
    public static void WriteWithRetry(
        string path,
        byte[] data,
        Action<string, byte[]> writeAction,
        int maxRetries = DefaultMaxRetries,
        int retryDelayMs = 20,
        ILog? log = null)
    {
        ArgumentNullException.ThrowIfNull(writeAction);
        var logger = log ?? Log.Current;
        int maxAttempts = Math.Max(1, maxRetries);
        Exception? lastEx = null;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                writeAction(path, data);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastEx = ex;
                if (attempt < maxAttempts)
                {
                    logger.Warn("Save", $"Save write attempt {attempt}/{maxAttempts} for '{path}' failed ({ex.Message}); retrying...", ex: ex);
                    if (retryDelayMs > 0) Thread.Sleep(retryDelayMs * attempt);
                }
                else
                {
                    logger.Error("Save", $"Save write for '{path}' failed after {maxAttempts} attempts.", ex);
                }
            }
        }
        throw lastEx!;
    }

    /// <summary>Attempts an atomic save with bounded retries; returns false and logs an error on failure instead of throwing.</summary>
    public static bool TryWriteAtomic(
        string path,
        byte[] data,
        out string? errorMessage,
        int maxRetries = DefaultMaxRetries,
        int retryDelayMs = 20,
        ILog? log = null)
    {
        try
        {
            WriteAtomic(path, data, maxRetries, retryDelayMs, log);
            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            (log ?? Log.Current).Error("Save", $"Save failed for '{path}': {ex.Message}", ex);
            errorMessage = $"Save failed after {Math.Max(1, maxRetries)} attempts: {ex.Message}";
            return false;
        }
    }

    /// <summary>Reads the save; if corrupted falls back to the .bak rotation.</summary>
    public static T Read<T>(string path, Func<byte[], T> decode) => Read(path, decode, null);

    /// <summary>Reads the save; if corrupted falls back to the .bak rotation and logs a warning.</summary>
    public static T Read<T>(string path, Func<byte[], T> decode, ILog? log)
    {
        var logger = log ?? Log.Current;
        try { return decode(File.ReadAllBytes(path)); }
        catch (Exception e) when (e is SaveCorruptException or FileNotFoundException)
        {
            string bak = path + ".bak";
            if (File.Exists(bak))
            {
                logger.Warn("Save", $"Primary save '{path}' unreadable ({e.GetType().Name}: {e.Message}); falling back to '{bak}'.", ex: e);
                return decode(File.ReadAllBytes(bak));
            }
            logger.Error("Save", $"Primary save '{path}' unreadable and no backup '{bak}' exists.", ex: e);
            throw;
        }
    }

    public static string ProfilePath(ulong steamId) => Path.Combine(RootFor(steamId), "profile.sav");
    public static string SessionPath(ulong steamId, int slot) => Path.Combine(RootFor(steamId), $"session_slot_{slot}.sav");

    /// <summary>Mirrors a verified local save file to Steam Remote Storage (<see cref="ISteamCloudStorage"/>).</summary>
    public static bool SyncToCloud(string localPath, string remoteName, ISteamCloudStorage? cloud, ILog? log = null)
    {
        var logger = log ?? Log.Current;
        if (cloud == null || !cloud.IsCloudEnabled || string.IsNullOrWhiteSpace(remoteName)) return false;
        if (!File.Exists(localPath))
        {
            logger.Warn("Save", $"Cannot sync missing local save '{localPath}' to Steam Cloud '{remoteName}'.");
            return false;
        }
        try
        {
            byte[] data = File.ReadAllBytes(localPath);
            ValidateSavePayload(data);
            if (!cloud.FileWrite(remoteName, data))
            {
                logger.Warn("Save", $"Steam Cloud FileWrite failed for '{remoteName}'.");
                return false;
            }
            logger.Info("Save", $"Synced '{localPath}' ({data.Length} B) to Steam Cloud '{remoteName}'.");
            return true;
        }
        catch (Exception ex) when (ex is SaveCorruptException or IOException or UnauthorizedAccessException)
        {
            logger.Warn("Save", $"Skipped Steam Cloud sync for '{localPath}': {ex.Message}", ex: ex);
            return false;
        }
    }

    /// <summary>
    /// Restores a save from <see cref="ISteamCloudStorage"/> if the local file is missing or corrupt (and .bak is also missing/corrupt).
    /// Validates the cloud payload with <see cref="SaveCodec.Unwrap"/> before writing atomically to <paramref name="localPath"/>.
    /// </summary>
    public static bool TryRestoreFromCloud(string localPath, string remoteName, ISteamCloudStorage? cloud, ILog? log = null)
    {
        var logger = log ?? Log.Current;
        if (cloud == null || !cloud.IsCloudEnabled || string.IsNullOrWhiteSpace(remoteName)) return false;
        if (IsValidSaveFile(localPath) || IsValidSaveFile(localPath + ".bak"))
        {
            return false;
        }
        if (!cloud.FileExists(remoteName)) return false;

        byte[]? cloudBytes = cloud.FileRead(remoteName);
        if (cloudBytes == null || cloudBytes.Length == 0)
        {
            logger.Warn("Save", $"Steam Cloud file '{remoteName}' returned empty payload.");
            return false;
        }

        try
        {
            ValidateSavePayload(cloudBytes);
            WriteAtomic(localPath, cloudBytes, DefaultMaxRetries, retryDelayMs: 20, log: logger);
            logger.Info("Save", $"Restored '{localPath}' from Steam Cloud '{remoteName}' ({cloudBytes.Length} B).");
            return true;
        }
        catch (Exception ex) when (ex is SaveCorruptException or IOException or UnauthorizedAccessException)
        {
            logger.Warn("Save", $"Rejected corrupt or unreadable Steam Cloud save '{remoteName}': {ex.Message}", ex: ex);
            return false;
        }
    }

    private static bool IsValidSaveFile(string path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            ValidateSavePayload(File.ReadAllBytes(path));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void ValidateSavePayload(byte[] data)
    {
        if (data == null || data.Length == 0) throw new SaveCorruptException("empty save payload");
        byte[] unwrapped = SaveCodec.Unwrap(data);
        try
        {
            if (JsonNode.Parse(unwrapped) == null) throw new SaveCorruptException("null json in save payload");
        }
        catch (JsonException e)
        {
            throw new SaveCorruptException("invalid json in save payload: " + e.Message);
        }
    }
}

/// <summary>Bridges SimHost live state to/from the seed + consumed-bitset session save.</summary>
public static class SessionSerializer
{
    public const string Area1Start = "area1_start";
    public const string Area2Arrival = "area2_arrival";

    public static SessionData Capture(SimHost host)
    {
        var d = new SessionData { WorldSeed = host.WorldSeed, Tick = host.Tick, Ruleset = (int)host.Ruleset };
        if (host.IsCampaign)
        {
            if (host.Transport != null || host.Outcome != MatchOutcome.Ongoing || host.Singularities.Count != 1)
                throw new SaveCorruptException("campaign checkpoint requires a live single-player campaign");
            var p = host.Singularities[0];
            var (arena, idx) = host.SlotOf(p.Id);
            if (arena.Tick != 0 || arena.World.Tick != 0)
                throw new SaveCorruptException("campaign checkpoints cannot capture mid-area state");
            d.Checkpoint = p.TierIndex switch
            {
                1 when host.Tick == 0 => Area1Start,
                2 when host.Tick > 0 => Area2Arrival,
                _ => throw new SaveCorruptException("not a campaign checkpoint"),
            };
            Vector2 entry = p.TierIndex == 1 ? arena.StadiumMap!.PlayerSpawn : arena.Abyss!.ArrivalPoint;
            if (arena.World.Attractors[idx].Position != entry)
                throw new SaveCorruptException("campaign checkpoint position is not the entry point");
        }
        foreach (var s in host.Singularities)
        {
            var (arena, idx) = host.SlotOf(s.Id);
            var p = arena.World.Attractors[idx].Position;
            d.Singularities.Add(new SingularitySave
            {
                Id = s.Id, Archetype = (int)s.Archetype, IsRival = s.IsRival, Alive = s.Alive, Tier = arena.TierIndex,
                PosX = p.X, PosY = p.Y, Log10Mass = s.Log10Mass, DarkEssence = s.DarkEssence, Level = s.Level,
                Attrs = (int[])s.Attrs.Clone(), MutationMask = s.MutationMask, Cores = (int[])s.CoreSockets.Clone(), RespawnsLeft = s.RespawnsLeft,
                PendingDrafts = s.PendingDrafts, Kills = s.Kills,
                DraftChoices = host.IsCampaign && s.DraftOpen ? (int[])s.DraftChoices.Clone() : null,
                ConsumedCount = host.IsCampaign ? s.ConsumedCount : null,
                Cooldowns = host.IsCampaign ? (int[])s.Cooldowns.Clone() : null,
                CoreWrite = host.IsCampaign ? s.CoreWrite : null,
                PrevButtons = host.IsCampaign ? s.PrevButtons : null,
            });
        }
        for (int t = 0; t <= ScaleTiers.MaxTier; t++) d.ConsumedBitsets.Add(Convert.ToBase64String(host.Consumed[t].ToBytes()));
        if (host.IsCampaign) ValidateCampaign(d);
        return d;
    }

    private static void ValidateCampaign(SessionData d)
    {
        int tier = d.Checkpoint switch { Area1Start => 1, Area2Arrival => 2, _ => 0 };
        if (d.SchemaVersion != SchemaVersions.Session || d.Ruleset != (int)ArenaRuleset.CampaignStadium ||
            tier == 0 || (tier == 1 ? d.Tick != 0 : d.Tick == 0) || d.Singularities is not { Count: 1 } ||
            d.Singularities[0] is not { } s || s.Id != 0 || s.IsRival || !s.Alive || s.Tier != tier ||
            s.Archetype < 0 || s.Archetype >= Defs.Archetypes.Length ||
            !float.IsFinite(s.PosX) || !float.IsFinite(s.PosY) || !double.IsFinite(s.Log10Mass) ||
            !double.IsFinite(s.DarkEssence) || s.DarkEssence < 0 || s.Level < 0 || s.Level > 1000 ||
            s.Attrs is not { Length: 5 } || s.Attrs.Any(a => a < 0 || a > s.Level + 3) ||
            (s.MutationMask >> Defs.Mutations.Length) != 0 ||
            s.Cores is not { Length: Defs.CoreSockets } || s.Cores.Any(c => c < -1 || c >= Defs.Cores.Length) ||
            s.Cores.Where(c => c >= 0).Distinct().Count() != s.Cores.Count(c => c >= 0) ||
            s.RespawnsLeft is < 0 or > 1 || s.PendingDrafts < 0 || s.PendingDrafts > s.Level || s.Kills < 0 ||
            s.ConsumedCount is null or < 0 || s.CoreWrite is null or < 0 or >= Defs.CoreSockets ||
            s.PrevButtons is null || (s.PrevButtons.Value & ~0xFF) != 0 ||
            s.Cooldowns is not { Length: Defs.SkillSlots } ||
            s.Cooldowns.Where((c, slot) => c < 0 || c > 2 * Defs.BaseCooldownTicks[slot]).Any() ||
            (s.PendingDrafts == 0 ? s.DraftChoices != null : s.DraftChoices is not { Length: 3 } ||
                s.DraftChoices.Any(c => c < 0 || c >= Defs.Mutations.Length) || s.DraftChoices.Distinct().Count() != 3) ||
            d.ConsumedBitsets is not { Count: ScaleTiers.MaxTier + 1 })
            throw new SaveCorruptException("impossible campaign checkpoint state");

        // Essence is cumulative; levels grant one attribute on a fixed rotation.
        if (s.DarkEssence < Defs.EssenceForLevel(s.Level) ||
            s.DarkEssence >= Defs.EssenceForLevel(s.Level + 1) ||
            System.Numerics.BitOperations.PopCount(s.MutationMask) > s.Level - s.PendingDrafts ||
            (s.CoreWrite != 0 && s.Cores.Any(c => c < 0)))
            throw new SaveCorruptException("inconsistent campaign progression");
        int[] initial = Defs.Archetypes[s.Archetype].StartAttrs;
        for (int i = 0; i < initial.Length; i++)
            if (s.Attrs[i] != initial[i] + (s.Level + (5 - i) % 5) / 5)
                throw new SaveCorruptException("inconsistent campaign attributes");

        double expectedMass = ScaleTiers.FloorLog10Mass(tier) + (tier == 1 ? 0.1 * ScaleTiers.DecadesPerTier : 0);
        if (s.Log10Mass != expectedMass) throw new SaveCorruptException("campaign checkpoint mass is not the entry mass");
        if (tier == 1 && (s.Level != 0 || s.DarkEssence != 0 || s.MutationMask != 0 ||
            s.PendingDrafts != 0 || s.Kills != 0 || s.ConsumedCount != 0 || s.CoreWrite != 0 ||
            s.PrevButtons != 0 || s.Cooldowns.Any(c => c != 0) || s.Cores.Any(c => c != -1) ||
            s.RespawnsLeft != 1 || !s.Attrs.SequenceEqual(Defs.Archetypes[s.Archetype].StartAttrs)))
            throw new SaveCorruptException("Area 1 checkpoint is not a new run");
        for (int t = 0; t < d.ConsumedBitsets.Count; t++)
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(d.ConsumedBitsets[t]); }
            catch (Exception e) when (e is FormatException or ArgumentNullException)
            { throw new SaveCorruptException("invalid campaign consumed bitset"); }
            if (bytes.Length != 512 || ((t == 0 || t >= tier) && bytes.Any(b => b != 0)))
                throw new SaveCorruptException("invalid campaign consumed bitset");
        }
    }

    public static SimHost Restore(SessionData d, int bodiesPerTier = Accretion.Core.World.TierSpawner.DefaultCount)
    {
        bool campaign = d.Ruleset == (int)ArenaRuleset.CampaignStadium;
        if (campaign) ValidateCampaign(d);
        else if (d.Ruleset != (int)ArenaRuleset.ClassicArena || d.Checkpoint != null)
            throw new SaveCorruptException("invalid session ruleset/checkpoint");
        var host = new SimHost(d.WorldSeed, bodiesPerTier, (ArenaRuleset)d.Ruleset) { Tick = d.Tick };
        for (int t = 0; t < d.ConsumedBitsets.Count && t < host.Consumed.Length; t++)
            host.Consumed[t] = ConsumedBitset.FromBytes(Convert.FromBase64String(d.ConsumedBitsets[t]));

        foreach (var ss in d.Singularities)
        {
            void RestorePlayer(Singularity s)
            {
                s.Alive = ss.Alive; s.TierIndex = ss.Tier; s.Log10Mass = ss.Log10Mass; s.DarkEssence = ss.DarkEssence; s.Level = ss.Level;
                s.PendingDrafts = ss.PendingDrafts; s.Kills = ss.Kills;
                Array.Copy(ss.Attrs, s.Attrs, 5); s.MutationMask = ss.MutationMask; Array.Copy(ss.Cores, s.CoreSockets, 3);
                s.RespawnsLeft = ss.RespawnsLeft;
                if (campaign)
                {
                    s.ConsumedCount = ss.ConsumedCount!.Value;
                    Array.Copy(ss.Cooldowns!, s.Cooldowns, Defs.SkillSlots);
                    s.CoreWrite = ss.CoreWrite!.Value;
                    s.PrevButtons = ss.PrevButtons!.Value;
                    if (ss.DraftChoices != null)
                    {
                        Array.Copy(ss.DraftChoices, s.DraftChoices, 3);
                        s.DraftOpen = true;
                    }
                }
                s.RecomputeMods();
                if (!campaign) s.EnsureDraftOpen();
            }

            var pos = new Vector2(ss.PosX, ss.PosY);
            if (campaign)
            {
                var arena = host.GetArena(ss.Tier);
                Vector2 canonical = ss.Tier == 1 ? arena.StadiumMap!.PlayerSpawn : arena.Abyss!.ArrivalPoint;
                if (pos != canonical) throw new SaveCorruptException("campaign checkpoint position is not the entry point");
                if (ss.Tier == 2)
                {
                    host.RestoreCampaignArrival((Archetype)ss.Archetype, RestorePlayer);
                    continue;
                }
            }

            var s = host.AddSingularity((Archetype)ss.Archetype, ss.IsRival, ss.Tier, pos);
            RestorePlayer(s);
            var (a, idx) = host.SlotOf(s.Id);
            s.ToAttractor(ref a.World.Attractors[idx]);
            a.World.Attractors[idx].Position = pos;
        }
        return host;
    }
}
