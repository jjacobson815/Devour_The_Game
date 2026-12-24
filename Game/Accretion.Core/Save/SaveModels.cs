using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Accretion.Core.Logging;

namespace Accretion.Core.Save;

public static class SchemaVersions
{
    public const int Profile = 1;
    public const int Session = 3;
}

public sealed class ProfileData
{
    [JsonPropertyName("schema_version")] public int SchemaVersion { get; set; } = SchemaVersions.Profile;
    [JsonPropertyName("unlocked_mutations")] public List<int> UnlockedMutations { get; set; } = new();
    [JsonPropertyName("unlocked_archetypes")] public List<int> UnlockedArchetypes { get; set; } = new() { 0, 1, 2 };
    [JsonPropertyName("codex_entries")] public List<string> CodexEntries { get; set; } = new();
    [JsonPropertyName("lifetime_mass_log10")] public double LifetimeMassLog10 { get; set; }
    [JsonPropertyName("runs_completed")] public int RunsCompleted { get; set; }
    [JsonPropertyName("rivals_devoured")] public int RivalsDevoured { get; set; }
    [JsonPropertyName("achievements")] public List<string> Achievements { get; set; } = new();
    [JsonPropertyName("master_volume")] public float MasterVolume { get; set; } = 0.8f;
}

public sealed class SingularitySave
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("archetype")] public int Archetype { get; set; }
    [JsonPropertyName("is_rival")] public bool IsRival { get; set; }
    [JsonPropertyName("alive")] public bool Alive { get; set; } = true;
    [JsonPropertyName("tier")] public int Tier { get; set; }
    [JsonPropertyName("pos_x")] public float PosX { get; set; }
    [JsonPropertyName("pos_y")] public float PosY { get; set; }
    [JsonPropertyName("log10_mass")] public double Log10Mass { get; set; }
    [JsonPropertyName("dark_essence")] public double DarkEssence { get; set; }
    [JsonPropertyName("level")] public int Level { get; set; }
    [JsonPropertyName("attrs")] public int[] Attrs { get; set; } = new int[5];
    [JsonPropertyName("mutation_mask")] public uint MutationMask { get; set; }
    [JsonPropertyName("cores")] public int[] Cores { get; set; } = { -1, -1, -1 };
    [JsonPropertyName("respawns_left")] public int RespawnsLeft { get; set; } = 1;
    [JsonPropertyName("pending_drafts")] public int PendingDrafts { get; set; }
    [JsonPropertyName("kills")] public int Kills { get; set; }
    // Required for campaign checkpoints; absent in older and Classic sessions.
    [JsonPropertyName("draft_choices")] public int[]? DraftChoices { get; set; }
    [JsonPropertyName("consumed_count")] public int? ConsumedCount { get; set; }
    [JsonPropertyName("cooldowns")] public int[]? Cooldowns { get; set; }
    [JsonPropertyName("core_write")] public int? CoreWrite { get; set; }
    [JsonPropertyName("prev_buttons")] public ushort? PrevButtons { get; set; }
}

public sealed class SessionData
{
    [JsonPropertyName("schema_version")] public int SchemaVersion { get; set; } = SchemaVersions.Session;
    [JsonPropertyName("ruleset")] public int Ruleset { get; set; }
    [JsonPropertyName("checkpoint")] public string? Checkpoint { get; set; }
    [JsonPropertyName("world_seed")] public ulong WorldSeed { get; set; }
    [JsonPropertyName("tick")] public uint Tick { get; set; }
    [JsonPropertyName("singularities")] public List<SingularitySave> Singularities { get; set; } = new();
    /// <summary>Per-tier consumed-entity bitset, base64 (index 0 unused).</summary>
    [JsonPropertyName("consumed_bitsets")] public List<string> ConsumedBitsets { get; set; } = new();
}

[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(ProfileData))]
[JsonSerializable(typeof(SessionData))]
internal partial class SaveJsonContext : JsonSerializerContext { }

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ProfileData))]
[JsonSerializable(typeof(SessionData))]
internal partial class SaveJsonContextIndented : JsonSerializerContext { }

public enum SaveMode { DebugJson, ReleaseEnvelope }

public sealed class SaveCorruptException : Exception
{
    public SaveCorruptException(string msg) : base(msg) { }
}

/// <summary>JsonNode-based schema migration runner. Each step upgrades version N -> N+1 in place.</summary>
public static class SaveMigrator
{
    public static readonly Dictionary<int, Action<JsonObject>> SessionSteps = new()
    {
        // v1 -> v2: "seed" renamed to "world_seed"; per-singularity "respawns_left" added.
        [1] = o =>
        {
            if (o.TryGetPropertyValue("seed", out var seed)) { o.Remove("seed"); o["world_seed"] = seed?.DeepClone(); }
            if (o["singularities"] is JsonArray arr)
                foreach (var n in arr) if (n is JsonObject so && !so.ContainsKey("respawns_left")) so["respawns_left"] = 1;
            if (!o.ContainsKey("consumed_bitsets")) o["consumed_bitsets"] = new JsonArray();
        },
        // Historical session files were never campaign checkpoints.
        [2] = o =>
        {
            o["ruleset"] = 0;
            o["checkpoint"] = null;
        },
    };

    public static readonly Dictionary<int, Action<JsonObject>> ProfileSteps = new();

    public static int Migrate(JsonNode root, int target, Dictionary<int, Action<JsonObject>> steps, ILog? log = null)
    {
        var logger = log ?? Log.Current;
        var obj = root as JsonObject ?? throw new SaveCorruptException("root is not an object");
        int v = obj["schema_version"]?.GetValue<int>() ?? 1;
        if (v > target)
        {
            logger.Warn("Save", $"Save schema v{v} is newer than supported v{target}.");
            throw new SaveCorruptException($"save schema {v} is newer than supported {target}");
        }
        while (v < target)
        {
            if (!steps.TryGetValue(v, out var step))
            {
                logger.Error("Save", $"No migration step from schema v{v} to v{target}.");
                throw new SaveCorruptException($"no migration from schema {v}");
            }
            int fromVer = v;
            step(obj);
            v++;
            obj["schema_version"] = v;
            logger.Info("Save", $"Migrated save schema from v{fromVer} to v{v} (target v{target}).");
        }
        return v;
    }
}
