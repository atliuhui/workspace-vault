using System;
using System.IO;
using System.Text;

namespace WorkspaceVault.Core.Logging;

public enum LogLevel { Debug, Info, Warn, Error }

/// <summary>
/// Lightweight file logger. Thread-safe, rolls by day, best-effort (never throws).
/// Default location: %LOCALAPPDATA%\WorkspaceVault\logs\app-YYYYMMDD.log
/// </summary>
public static class AppLog
{
    private static readonly object _sync = new();
    private static string _dir = DefaultDirectory();
    private static LogLevel _minLevel = LogLevel.Debug;
    private static bool _initialized;

    public static string Directory => _dir;
    public static string CurrentFile => Path.Combine(_dir, $"app-{DateTime.Now:yyyyMMdd}.log");
    public static LogLevel MinimumLevel { get => _minLevel; set => _minLevel = value; }

    public static void Init(string? directory = null, LogLevel minLevel = LogLevel.Debug)
    {
        lock (_sync)
        {
            if (!string.IsNullOrWhiteSpace(directory)) _dir = directory!;
            _minLevel = minLevel;
            try { System.IO.Directory.CreateDirectory(_dir); } catch { }
            _initialized = true;
            WriteInternal(LogLevel.Info, "AppLog", $"Logging initialized. dir={_dir}", null);
        }
    }

    public static void Debug(string category, string message, Exception? ex = null) => Write(LogLevel.Debug, category, message, ex);
    public static void Info(string category, string message, Exception? ex = null) => Write(LogLevel.Info, category, message, ex);
    public static void Warn(string category, string message, Exception? ex = null) => Write(LogLevel.Warn, category, message, ex);
    public static void Error(string category, string message, Exception? ex = null) => Write(LogLevel.Error, category, message, ex);

    public static void Write(LogLevel level, string category, string message, Exception? ex = null)
    {
        if (level < _minLevel) return;
        lock (_sync) { WriteInternal(level, category, message, ex); }
    }

    private static void WriteInternal(LogLevel level, string category, string message, Exception? ex)
    {
        try
        {
            if (!_initialized)
            {
                try { System.IO.Directory.CreateDirectory(_dir); } catch { }
                _initialized = true;
            }
            var sb = new StringBuilder(256);
            sb.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append("] ");
            sb.Append(LevelTag(level)).Append(' ');
            sb.Append(category).Append(": ").Append(message);
            if (ex is not null)
            {
                sb.Append(Environment.NewLine).Append("  ").Append(ex.GetType().FullName).Append(": ").Append(ex.Message);
                if (!string.IsNullOrEmpty(ex.StackTrace)) sb.Append(Environment.NewLine).Append(ex.StackTrace);
            }
            sb.Append(Environment.NewLine);
            File.AppendAllText(CurrentFile, sb.ToString());
        }
        catch { }
    }

    private static string LevelTag(LogLevel l) => l switch
    {
        LogLevel.Debug => "DBG",
        LogLevel.Info => "INF",
        LogLevel.Warn => "WRN",
        LogLevel.Error => "ERR",
        _ => "???",
    };

    private static string DefaultDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
        return Path.Combine(root, "workspace-vault", "logs");
    }
}
