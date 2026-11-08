using System;
using System.Threading.Tasks;
using Accretion.Core.Logging;

namespace Accretion.Game;

/// <summary>
/// Persists unhandled .NET exceptions and structured logs to <c>user://logs/errors.log</c> via <see cref="GodotLog"/>.
/// Install once at startup; safe to call repeatedly (e.g. after a scene reload). The file is rotated to <c>errors.log.1</c> once it passes 1 MB.
/// </summary>
public static class CrashLogger
{
    public const long MaxBytes = RotatingFileLog.DefaultMaxBytes;
    private static readonly object Gate = new();
    private static bool _installed;
    private static GodotLog? _sink;

    public static string LogPath => _sink?.LogPath ?? string.Empty;
    public static ILog Sink => (ILog?)_sink ?? NullLog.Instance;

    public static void Install()
    {
        GodotLog sink;
        lock (Gate)
        {
            if (_installed && _sink != null)
            {
                Log.Current = _sink;
                return;
            }
            _installed = true;
            _sink = new GodotLog("user://logs/errors.log", MaxBytes);
            sink = _sink;
            Log.Current = sink;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Write(e.IsTerminating ? "UnhandledException (fatal)" : "UnhandledException", e.ExceptionObject as Exception, e.ExceptionObject?.ToString());
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write("UnobservedTaskException", e.Exception, null);
            e.SetObserved();
        };
        sink.Info("CrashLogger", $"Logging unhandled exceptions to {sink.LogPath}");
    }

    /// <summary>Appends a timestamped entry via the active <see cref="GodotLog"/> sink. Never throws.</summary>
    public static void Write(string kind, Exception? ex, string? fallback)
    {
        try
        {
            var sink = _sink;
            if (sink == null) return;
            string msg = ex != null
                ? kind
                : $"{kind}: {fallback ?? "(no details)"}";
            sink.Error("Crash", msg, ex);
        }
        catch
        {
            // Logging must never raise a secondary failure.
        }
    }
}
