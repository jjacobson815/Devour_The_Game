using System.Security.Cryptography;
using Accretion.Core.Rpg;
using Accretion.Core.Sim;

namespace Accretion.Core.Save;

/// <summary>Local campaign storage, independent of the legacy session slot and cloud adapter.</summary>
public static class CampaignCheckpointStore
{
    public const string FileName = "campaign_checkpoint.sav";

    public static bool TryWrite(string path, SimHost host, out string? error, SaveMode? mode = null) => TryWrite(path, host, out error, out _, mode);

    /// <param name="id">Identifies exactly this save, so that it can be told from another one for the same area. Null when nothing was written.</param>
    public static bool TryWrite(string path, SimHost host, out string? error, out string? id, SaveMode? mode = null)
    {
        id = null;
        try
        {
            if (!host.IsCampaign) throw new SaveCorruptException("not a campaign");
            byte[] bytes = SaveCodec.Encode(SessionSerializer.Capture(host), mode);
            if (!SaveStore.TryWriteAtomic(path, bytes, out error)) return false;
            id = IdOf(bytes);
            return true;
        }
        catch (SaveCorruptException e) { error = e.Message; return false; }
    }

    /// <summary>Recover a missing primary after interrupted rotation; never hide an invalid primary behind its backup.</summary>
    public static bool TryLoad(string path, out SimHost? host, out string? error) => TryLoad(path, out host, out error, out _);

    /// <param name="id">The same as when this save was written, also if it comes from the backup. Null when nothing was loaded.</param>
    public static bool TryLoad(string path, out SimHost? host, out string? error, out string? id)
    {
        id = null;
        host = null;
        error = null;
        try
        {
            string source = File.Exists(path) ? path : path + ".bak";
            if (!File.Exists(source)) return false;
            if (new FileInfo(source).Length > SaveCodec.MaxDecompressedBytes + SaveCodec.HeaderSize)
                throw new SaveCorruptException("campaign checkpoint exceeds size cap");
            byte[] bytes = File.ReadAllBytes(source);
            var data = SaveCodec.DecodeSession(bytes);
            if (data.Ruleset != (int)ArenaRuleset.CampaignStadium || data.Checkpoint == null)
                throw new SaveCorruptException("not a campaign checkpoint");
            host = SessionSerializer.Restore(data);
            id = IdOf(bytes);
            return true;
        }
        catch (Exception e) when (e is SaveCorruptException or IOException or UnauthorizedAccessException)
        {
            error = e.Message;
            return false;
        }
    }

    /// <summary>Read the actual resumable area without changing either save copy.</summary>
    public static int ReadSavedArea(string path) => ReadSavedArea(path, out _);

    public static int ReadSavedArea(string path, out string? id)
    {
        if (!TryLoad(path, out var host, out _, out id) || host == null) return 0;
        try { return host.Singularities[0].TierIndex; }
        finally { foreach (var arena in host.Arenas) arena?.World.Dispose(); }
    }

    private static string IdOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>Victory retires both copies so a successful clear cannot resurrect a previous area.</summary>
    public static bool TryRetire(string path, out string? error)
    {
        error = null;
        try
        {
            File.Delete(path + ".bak");
            File.Delete(path + ".tmp");
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error = e.Message;
            return false;
        }
    }
}
