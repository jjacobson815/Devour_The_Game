using System.Text;

namespace Accretion.Core.Logging;

/// <summary>Severity levels for structured simulation and engine logging.</summary>
public enum LogLevel : byte
{
    Debug = 0,
    Info = 1,
    Warn = 2,
    Error = 3,
}

/// <summary>Optional structured context fields attached to a log event.</summary>
public readonly record struct LogContext(uint? Tick = null, int? PlayerId = null, int? Tier = null)
{
    public bool HasAny => Tick.HasValue || PlayerId.HasValue || Tier.HasValue;

    public override string ToString()
    {
        if (!HasAny) return string.Empty;
        var sb = new StringBuilder("[");
        bool first = true;
        if (Tick.HasValue) { sb.Append("tick=").Append(Tick.Value); first = false; }
        if (PlayerId.HasValue) { if (!first) sb.Append(' '); sb.Append("player=").Append(PlayerId.Value); first = false; }
        if (Tier.HasValue) { if (!first) sb.Append(' '); sb.Append("tier=").Append(Tier.Value); }
        sb.Append(']');
        return sb.ToString();
    }
}

/// <summary>
/// Small engine-agnostic logging interface for <c>Accretion.Core</c> and front-end sinks.
/// Implementations must never throw.
/// </summary>
public interface ILog
{
    void Write(LogLevel level, string category, string message, LogContext ctx = default, Exception? ex = null);

    void Debug(string category, string message, uint? tick = null, int? playerId = null, int? tier = null)
        => Write(LogLevel.Debug, category, message, new LogContext(tick, playerId, tier));

    void Info(string category, string message, uint? tick = null, int? playerId = null, int? tier = null)
        => Write(LogLevel.Info, category, message, new LogContext(tick, playerId, tier));

    void Warn(string category, string message, uint? tick = null, int? playerId = null, int? tier = null, Exception? ex = null)
        => Write(LogLevel.Warn, category, message, new LogContext(tick, playerId, tier), ex);

    void Error(string category, string message, Exception? ex = null, uint? tick = null, int? playerId = null, int? tier = null)
        => Write(LogLevel.Error, category, message, new LogContext(tick, playerId, tier), ex);
}

/// <summary>No-op logger used by default so tests and headless runs require zero setup.</summary>
public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();

    public void Write(LogLevel level, string category, string message, LogContext ctx = default, Exception? ex = null)
    {
    }
}

/// <summary>Ambient logger entry point for <c>Accretion.Core</c>; defaults to <see cref="NullLog.Instance"/>.</summary>
public static class Log
{
    private static ILog _current = NullLog.Instance;

    public static ILog Current
    {
        get => _current;
        set => _current = value ?? NullLog.Instance;
    }

    public static void Write(LogLevel level, string category, string message, LogContext ctx = default, Exception? ex = null)
        => _current.Write(level, category, message, ctx, ex);

    public static void Debug(string category, string message, uint? tick = null, int? playerId = null, int? tier = null)
        => _current.Write(LogLevel.Debug, category, message, new LogContext(tick, playerId, tier));

    public static void Info(string category, string message, uint? tick = null, int? playerId = null, int? tier = null)
        => _current.Write(LogLevel.Info, category, message, new LogContext(tick, playerId, tier));

    public static void Warn(string category, string message, uint? tick = null, int? playerId = null, int? tier = null, Exception? ex = null)
        => _current.Write(LogLevel.Warn, category, message, new LogContext(tick, playerId, tier), ex);

    public static void Error(string category, string message, Exception? ex = null, uint? tick = null, int? playerId = null, int? tier = null)
        => _current.Write(LogLevel.Error, category, message, new LogContext(tick, playerId, tier), ex);
}
