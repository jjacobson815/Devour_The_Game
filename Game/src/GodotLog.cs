using System;
using System.IO;
using Godot;
using Accretion.Core.Logging;

namespace Accretion.Game;

/// <summary>
/// Godot <see cref="ILog"/> sink that writes formatted entries to the Godot console (<see cref="GD.Print(object[])"/>)
/// and to a rotating log file under <c>user://logs/</c> (rotating at 1 MB). Never throws.
/// </summary>
public sealed class GodotLog : ILog
{
    public const long DefaultMaxBytes = RotatingFileLog.DefaultMaxBytes;

    private readonly RotatingFileLog _inner;

    public string LogPath => _inner.LogPath;
    public long MaxBytes => _inner.MaxBytes;

    public GodotLog(string? logPath = null, long maxBytes = DefaultMaxBytes, LogLevel minLevel = LogLevel.Debug)
    {
        string resolvedPath = ResolvePath(logPath);
        _inner = new RotatingFileLog(resolvedPath, maxBytes, WriteConsole, minLevel);
    }

    private static string ResolvePath(string? logPath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(logPath))
            {
                if (logPath.StartsWith("user://", StringComparison.OrdinalIgnoreCase) ||
                    logPath.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
                {
                    string globalized = ProjectSettings.GlobalizePath(logPath);
                    string? parent = Path.GetDirectoryName(globalized);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    return globalized;
                }
                return logPath;
            }

            string dir = ProjectSettings.GlobalizePath("user://logs");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "errors.log");
        }
        catch
        {
            return logPath ?? string.Empty;
        }
    }

    private static void WriteConsole(LogLevel level, string formatted)
    {
        try
        {
            GD.Print(formatted);
        }
        catch
        {
            // Console output must never throw.
        }
    }

    public void Write(LogLevel level, string category, string message, LogContext ctx = default, Exception? ex = null)
        => _inner.Write(level, category, message, ctx, ex);

    public void Debug(string category, string message, uint? tick = null, int? playerId = null, int? tier = null)
        => _inner.Debug(category, message, tick, playerId, tier);

    public void Info(string category, string message, uint? tick = null, int? playerId = null, int? tier = null)
        => _inner.Info(category, message, tick, playerId, tier);

    public void Warn(string category, string message, uint? tick = null, int? playerId = null, int? tier = null, Exception? ex = null)
        => _inner.Warn(category, message, tick, playerId, tier, ex);

    public void Error(string category, string message, Exception? ex = null, uint? tick = null, int? playerId = null, int? tier = null)
        => _inner.Error(category, message, ex, tick, playerId, tier);
}
