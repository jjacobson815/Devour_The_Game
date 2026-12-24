using Accretion.Core.Rpg;
using Accretion.Core.Sim;

namespace Accretion.Core.Save;

/// <summary>Local campaign storage, independent of the legacy session slot and cloud adapter.</summary>
public static class CampaignCheckpointStore
{
    public const string FileName = "campaign_checkpoint.sav";

    public static bool TryWrite(string path, SimHost host, out string? error, SaveMode? mode = null)
    {
        try
        {
            if (!host.IsCampaign) throw new SaveCorruptException("not a campaign");
            return SaveStore.TryWriteAtomic(path, SaveCodec.Encode(SessionSerializer.Capture(host), mode), out error);
        }
        catch (SaveCorruptException e) { error = e.Message; return false; }
    }

    /// <summary>Recover a missing primary after interrupted rotation; never hide an invalid primary behind its backup.</summary>
    public static bool TryLoad(string path, out SimHost? host, out string? error)
    {
        host = null;
        error = null;
        try
        {
            string source = File.Exists(path) ? path : path + ".bak";
            if (!File.Exists(source)) return false;
            if (new FileInfo(source).Length > SaveCodec.MaxDecompressedBytes + SaveCodec.HeaderSize)
                throw new SaveCorruptException("campaign checkpoint exceeds size cap");
            var data = SaveCodec.DecodeSession(File.ReadAllBytes(source));
            if (data.Ruleset != (int)ArenaRuleset.CampaignStadium || data.Checkpoint == null)
                throw new SaveCorruptException("not a campaign checkpoint");
            host = SessionSerializer.Restore(data);
            return true;
        }
        catch (Exception e) when (e is SaveCorruptException or IOException or UnauthorizedAccessException)
        {
            error = e.Message;
            return false;
        }
    }

    /// <summary>Read the actual resumable area without changing either save copy.</summary>
    public static int ReadSavedArea(string path)
    {
        if (!TryLoad(path, out var host, out _) || host == null) return 0;
        try { return host.Singularities[0].TierIndex; }
        finally { foreach (var arena in host.Arenas) arena?.World.Dispose(); }
    }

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
