using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
namespace MusicRpc.Utils;
internal static class Logger
{
    private const long MaxLogBytes = 512 * 1024;
    private static readonly Lock FileLock = new();
    private static readonly string? LogPath = ResolveLogPath();
    private const int MaxRecent = 300;
    private static readonly ConcurrentQueue<string> Recent = new();
    private static int _eventVersion;
    public static int EventVersion => Volatile.Read(ref _eventVersion);
    public static string? LogDirectory => LogPath is null ? null : Path.GetDirectoryName(LogPath);
    public static string[] RecentEvents() => Recent.ToArray();
    private static string? ResolveLogPath()
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "yySync");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "yySync.log");
        }
        catch
        {
            return null;
        }
    }
    public static void Event(string message)
    {
        System.Diagnostics.Debug.WriteLine($"[EVENT] {message}");
        Recent.Enqueue($"{DateTime.Now:HH:mm:ss}  {message}");
        while (Recent.Count > MaxRecent && Recent.TryDequeue(out _))
        {
        }
        Interlocked.Increment(ref _eventVersion);
        if (LogPath is null) return;
        try
        {
            lock (FileLock)
            {
                var file = new FileInfo(LogPath);
                if (file.Exists && file.Length > MaxLogBytes)
                {
                    File.Move(LogPath, LogPath + ".1", true);
                }
                File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch
        {
        }
    }
    [Conditional("DEBUG")]
    public static void Debug(string message)
    {
        System.Diagnostics.Debug.WriteLine($"[DEBUG] {message}");
    }
    [Conditional("DEBUG")]
    public static void Diagnose(string message)
    {
        System.Diagnostics.Debug.WriteLine($"[DIAGNOSE] {message}");
    }
    [Conditional("DEBUG")]
    public static void Error(string message)
    {
        System.Diagnostics.Debug.WriteLine($"[ERROR] {message}");
    }
    [Conditional("DEBUG")]
    public static void Info(string message)
    {
        System.Diagnostics.Debug.WriteLine($"[INFO] {message}");
    }
    [Conditional("DEBUG")]
    public static void Memory(string message)
    {
        System.Diagnostics.Debug.WriteLine($"[MEMORY] {message}");
    }
}