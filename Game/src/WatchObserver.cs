using System;
using System.Globalization;
using System.IO;
using System.Text;
using Godot;
using Accretion.Core.Rpg;
using Accretion.Core.Scale;
using Accretion.Core.Sim;

namespace Accretion.Game;

/// <summary>
/// Presentation-layer telemetry and screenshot observer for live agent play-watching (<c>--watch</c> / <c>F9</c> toggle / <c>F10</c> ping).
/// Emits structured JSONL telemetry to <c>logs/watch/watch.jsonl</c> and periodic/event PNG frames to <c>logs/watch/watch_latest.png</c>.
/// Zero heap allocations on non-emitting physics ticks.
/// </summary>
public sealed class WatchObserver
{
    public const uint PeriodicIntervalTicks = 120;   // Every 2.0s at 60 Hz
    public const uint ScreenshotIntervalTicks = 240; // Every 4.0s at 60 Hz (or immediately on major events)

    private readonly string _outDir;
    private readonly string _jsonlPath;
    private readonly string _latestPngPath;
    private readonly Action<string>? _captureScreenshot;
    private readonly StringBuilder _sb = new(1024);

    private bool _enabled;
    private uint _lastEmitTick;
    private uint _lastScreenshotTick;
    private int _lastTier = -1;
    private int _lastLevel = -1;
    private bool _lastDraftOpen;
    private MatchOutcome _lastOutcome = MatchOutcome.Ongoing;
    private int _lastRespawns = -1;
    private int _lastKills = -1;
    private uint _lastMutationMask;

    public bool Enabled => _enabled;
    public string OutDir => _outDir;
    public string JsonlPath => _jsonlPath;
    public string LatestPngPath => _latestPngPath;

    public WatchObserver(string outDir, bool enabledByDefault, Action<string>? captureScreenshot = null)
    {
        _outDir = outDir;
        _jsonlPath = Path.Combine(_outDir, "watch.jsonl");
        _latestPngPath = Path.Combine(_outDir, "watch_latest.png");
        _captureScreenshot = captureScreenshot;
        if (enabledByDefault)
        {
            Enable();
        }
    }

    public void Enable()
    {
        if (_enabled) return;
        Directory.CreateDirectory(_outDir);
        _enabled = true;
        GD.Print($"[Watch] Live agent watch ENABLED. Telemetry: {_jsonlPath} | Frame: {_latestPngPath}");
    }

    public void Disable()
    {
        if (!_enabled) return;
        _enabled = false;
        GD.Print("[Watch] Live agent watch PAUSED.");
    }

    public bool Toggle(SimHost? host, int playerId)
    {
        if (_enabled)
        {
            Disable();
            return false;
        }

        Enable();
        if (host != null && playerId >= 0 && playerId < host.Singularities.Count)
        {
            EmitSnapshot(host, playerId, "watch_enabled", forceScreenshot: true);
        }
        return true;
    }

    public void ResetRun(SimHost host, int playerId)
    {
        _lastEmitTick = 0;
        _lastScreenshotTick = 0;
        if (playerId >= 0 && playerId < host.Singularities.Count)
        {
            var s = host.Singularities[playerId];
            _lastTier = s.TierIndex;
            _lastLevel = s.Level;
            _lastDraftOpen = s.DraftOpen;
            _lastOutcome = host.Outcome;
            _lastRespawns = s.RespawnsLeft;
            _lastKills = s.Kills;
            _lastMutationMask = s.MutationMask;
        }

        if (!_enabled) return;

        try
        {
            Directory.CreateDirectory(_outDir);
            File.WriteAllText(_jsonlPath, string.Empty);
            EmitSnapshot(host, playerId, "run_start", forceScreenshot: true);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Watch] Failed to initialize run log: {ex.Message}");
        }
    }

    /// <summary>
    /// Inspects the simulation state after a 60 Hz step. Zero allocations unless a watch event or periodic interval is reached.
    /// </summary>
    public void OnPhysicsTick(SimHost host, int playerId)
    {
        if (!_enabled || playerId < 0 || playerId >= host.Singularities.Count) return;

        var s = host.Singularities[playerId];
        bool tierChanged = s.TierIndex != _lastTier;
        bool levelChanged = s.Level != _lastLevel;
        bool draftOpened = s.DraftOpen && !_lastDraftOpen;
        bool mutationPicked = s.MutationMask != _lastMutationMask;
        bool outcomeChanged = host.Outcome != _lastOutcome;
        bool respawnsChanged = s.RespawnsLeft != _lastRespawns;
        bool killsChanged = s.Kills != _lastKills;
        bool periodicDue = (host.Tick - _lastEmitTick) >= PeriodicIntervalTicks;

        if (!tierChanged && !levelChanged && !draftOpened && !mutationPicked && !outcomeChanged && !respawnsChanged && !killsChanged && !periodicDue)
        {
            return;
        }

        string ev = outcomeChanged ? "match_end"
            : tierChanged ? "tier_ascend"
            : respawnsChanged ? "respawn"
            : killsChanged ? "rival_kill"
            : draftOpened ? "draft_open"
            : mutationPicked ? "draft_pick"
            : levelChanged ? "level_up"
            : "periodic";

        bool majorVisualEvent = outcomeChanged || tierChanged || respawnsChanged || killsChanged || draftOpened;
        EmitSnapshot(host, playerId, ev, forceScreenshot: majorVisualEvent);
    }

    public void EmitSnapshot(SimHost host, int playerId, string eventKind, bool forceScreenshot)
    {
        if (!_enabled || playerId < 0 || playerId >= host.Singularities.Count) return;

        var s = host.Singularities[playerId];
        _lastEmitTick = host.Tick;
        _lastTier = s.TierIndex;
        _lastLevel = s.Level;
        _lastDraftOpen = s.DraftOpen;
        _lastOutcome = host.Outcome;
        _lastRespawns = s.RespawnsLeft;
        _lastKills = s.Kills;
        _lastMutationMask = s.MutationMask;

        var (arena, idx) = host.SlotOf(playerId);
        var att = arena.World.Attractors[idx];
        var ic = CultureInfo.InvariantCulture;

        _sb.Clear();
        _sb.Append('{');
        _sb.Append("\"tick\":").Append(host.Tick.ToString(ic));
        _sb.Append(",\"event\":\"").Append(eventKind).Append('"');
        _sb.Append(",\"outcome\":\"").Append(host.Outcome.ToString()).Append('"');
        _sb.Append(",\"archetype\":\"").Append(s.Archetype.ToString()).Append('"');
        _sb.Append(",\"tier\":").Append(s.TierIndex.ToString(ic));
        _sb.Append(",\"tierName\":\"").Append(ScaleTiers.Names[s.TierIndex]).Append('"');
        _sb.Append(",\"log10Mass\":").Append(s.Log10Mass.ToString("0.000", ic));
        _sb.Append(",\"progressPct\":").Append((s.Progress * 100f).ToString("0.0", ic));
        _sb.Append(",\"radius\":").Append(s.Stats.Radius.ToString("0.00", ic));
        _sb.Append(",\"level\":").Append(s.Level.ToString(ic));
        _sb.Append(",\"essence\":").Append(s.DarkEssence.ToString("0.0", ic));
        _sb.Append(",\"nextEssence\":").Append(Defs.EssenceForLevel(s.Level + 1).ToString("0.0", ic));
        _sb.Append(",\"alive\":").Append(s.Alive ? "true" : "false");
        _sb.Append(",\"respawnsLeft\":").Append(s.RespawnsLeft.ToString(ic));
        _sb.Append(",\"kills\":").Append(s.Kills.ToString(ic));
        _sb.Append(",\"consumed\":").Append(s.ConsumedCount.ToString(ic));
        _sb.Append(",\"pos\":[").Append(att.Position.X.ToString("0.0", ic)).Append(',').Append(att.Position.Y.ToString("0.0", ic)).Append(']');
        _sb.Append(",\"vel\":[").Append(att.Velocity.X.ToString("0.0", ic)).Append(',').Append(att.Velocity.Y.ToString("0.0", ic)).Append(']');
        _sb.Append(",\"cooldowns\":[").Append(s.Cooldowns[0].ToString(ic)).Append(',')
            .Append(s.Cooldowns[1].ToString(ic)).Append(',')
            .Append(s.Cooldowns[2].ToString(ic)).Append(',')
            .Append(s.Cooldowns[3].ToString(ic)).Append(']');

        // Open draft choices
        _sb.Append(",\"draftOpen\":").Append(s.DraftOpen ? "true" : "false");
        if (s.DraftOpen)
        {
            _sb.Append(",\"draftChoices\":[");
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) _sb.Append(',');
                int cid = s.DraftChoices[i];
                string cname = (uint)cid < (uint)Defs.Mutations.Length ? Defs.Mutations[cid].Name : cid.ToString(ic);
                _sb.Append('"').Append(cname).Append('"');
            }
            _sb.Append(']');
        }

        // Owned mutations
        _sb.Append(",\"mutations\":[");
        bool firstMut = true;
        for (int i = 0; i < Defs.Mutations.Length; i++)
        {
            if ((s.MutationMask & (1u << i)) == 0) continue;
            if (!firstMut) _sb.Append(',');
            firstMut = false;
            _sb.Append('"').Append(Defs.Mutations[i].Name).Append('"');
        }
        _sb.Append(']');

        // Rivals status & relative mass/distance
        _sb.Append(",\"rivals\":[");
        bool firstRival = true;
        for (int i = 0; i < host.Singularities.Count; i++)
        {
            if (i == playerId) continue;
            if (!firstRival) _sb.Append(',');
            firstRival = false;
            var r = host.Singularities[i];
            var (rArena, rIdx) = host.SlotOf(i);
            float dist = r.TierIndex == s.TierIndex
                ? System.Numerics.Vector2.Distance(att.Position, rArena.World.Attractors[rIdx].Position)
                : -1f;
            double massDelta = s.Log10Mass - r.Log10Mass;
            _sb.Append("{\"id\":").Append(r.Id.ToString(ic))
                .Append(",\"alive\":").Append(r.Alive ? "true" : "false")
                .Append(",\"tier\":").Append(r.TierIndex.ToString(ic))
                .Append(",\"log10Mass\":").Append(r.Log10Mass.ToString("0.000", ic))
                .Append(",\"massDelta\":").Append(massDelta.ToString("0.000", ic))
                .Append(",\"dist\":").Append(dist.ToString("0.0", ic))
                .Append('}');
        }
        _sb.Append("]}");

        string line = _sb.ToString();
        try
        {
            File.AppendAllText(_jsonlPath, line + System.Environment.NewLine);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Watch] Error writing telemetry: {ex.Message}");
        }

        GD.Print($"[Watch] {line}");

        bool screenshotDue = forceScreenshot || (host.Tick - _lastScreenshotTick) >= ScreenshotIntervalTicks;
        if (screenshotDue && _captureScreenshot != null)
        {
            _lastScreenshotTick = host.Tick;
            _captureScreenshot(_latestPngPath);
        }
    }
}
