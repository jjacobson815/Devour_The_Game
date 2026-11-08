using System.Text;

namespace Accretion.Core.Logging;

/// <summary>
/// Thread-safe logging sink that writes formatted entries to an optional console callback and a size-rotating file.
/// Rotates <see cref="LogPath"/> to <c>&lt;LogPath&gt;.1</c> at <see cref="MaxBytes"/> (default 1 MB) and never throws.
/// </summary>
public sealed class RotatingFileLog : ILog
{
    public const long DefaultMaxBytes = 1_000_000;

    private readonly object _gate = new();
    private readonly Action<LogLevel, string>? _consoleSink;

    public string LogPath { get; }
    public long MaxBytes { get; }
    public LogLevel MinLevel { get; set; }

    public RotatingFileLog(
        string logPath,
        long maxBytes = DefaultMaxBytes,
        Action<LogLevel, string>? consoleSink = null,
        LogLevel minLevel = LogLevel.Debug)
    {
        LogPath = logPath ?? string.Empty;
        MaxBytes = maxBytes > 0 ? maxBytes : DefaultMaxBytes;
        _consoleSink = consoleSink;
        MinLevel = minLevel;

        try
        {
            if (!string.IsNullOrWhiteSpace(LogPath))
            {
                string? dir = Path.GetDirectoryName(LogPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
        }
        catch
        {
            // Logging initialization must never throw.
        }
    }

    public static string FormatEntry(LogLevel level, string category, string message, LogContext ctx = default, Exception? ex = null)
    {
        string cat = string.IsNullOrWhiteSpace(category) ? "General" : category;
        string ctxPart = ctx.HasAny ? " " + ctx : string.Empty;
        string header = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{LevelTag(level)}] [{cat}]{ctxPart} {message}";
        return ex is null ? header : $"{header}{Environment.NewLine}{ex}";
    }

    private static string LevelTag(LogLevel level) => level switch
    {
        LogLevel.Debug => "DEBUG",
        LogLevel.Info => "INFO",
        LogLevel.Warn => "WARN",
        LogLevel.Error => "ERROR",
        _ => "INFO",
    };

    public void Write(LogLevel level, string category, string message, LogContext ctx = default, Exception? ex = null)
    {
        try
        {
            if (level < MinLevel) return;
            string formatted = FormatEntry(level, category, message, ctx, ex);

            if (_consoleSink != null)
            {
                try
                {
                    _consoleSink(level, formatted);
                }
                catch
                {
                    // Console sink failures must never bubble up or block file persistence.
                }
            }

            if (string.IsNullOrWhiteSpace(LogPath)) return;

            string fileEntry = formatted + Environment.NewLine;

            lock (_gate)
            {
                string? dir = Path.GetDirectoryName(LogPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var info = new FileInfo(LogPath);
                if (info.Exists && info.Length >= MaxBytes)
                {
                    File.Move(LogPath, LogPath + ".1", overwrite: true);
                }

                File.AppendAllText(LogPath, fileEntry, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never raise a secondary failure.
        }
    }

    public void Debug(string category, string message, uint? tick = null, int? playerId = null, int? tier = null)
        => Write(LogLevel.Debug, category, message, new LogContext(tick, playerId, tier));

    public void Info(string category, string message, uint? tick = null, int? playerId = null, int? tier = null)
        => Write(LogLevel.Info, category, message, new LogContext(tick, playerId, tier));

    public void Warn(string category, string message, uint? tick = null, int? playerId = null, int? tier = null, Exception? ex = null)
        => Write(LogLevel.Warn, category, message, new LogContext(tick, playerId, tier), ex);

    public void Error(string category, string message, Exception? ex = null, uint? tick = null, int? playerId = null, int? tier = null)
        => Write(LogLevel.Error, category, message, new LogContext(tick, playerId, tier), ex);
}
