using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MusicRpc.Models;
namespace MusicRpc;
internal class SteamStatusManager
{
    private static readonly TimeSpan KeepAliveInterval = TimeSpan.FromSeconds(60);
    private readonly SteamAccountManager _accounts;
    private readonly ConditionalWeakTable<SteamSessionManager, Sent> _sent = new();
    private const int ProgressBarLength = 10;
    private sealed class Sent
    {
        public string Name = string.Empty;
        public int Generation = -1;
        public DateTime At = DateTime.MinValue;
    }
    public SteamStatusManager(SteamAccountManager accounts)
    {
        _accounts = accounts;
    }
    public Task UpdateStatusAsync(PlayerInfo? info, string playerName)
    {
        string? newName = null;
        var now = DateTime.UtcNow;
        foreach (var session in _accounts.Sessions)
        {
            if (!session.IsLoggedOn) continue;
            newName ??= FormatStatusName(info, playerName, Configurations.Instance.Settings);
            var sent = _sent.GetOrCreateValue(session);
            var generation = session.SessionGeneration;
            var unchanged = newName == sent.Name && sent.Generation == generation;
            if (unchanged && now - sent.At < KeepAliveInterval) continue;
            if (!session.SetGameName(newName)) continue;
            sent.Name = newName;
            sent.Generation = generation;
            sent.At = now;
        }
        return Task.CompletedTask;
    }
    public void ClearStatus()
    {
        foreach (var session in _accounts.Sessions)
        {
            if (!session.SetGameName(string.Empty)) continue;
            var sent = _sent.GetOrCreateValue(session);
            sent.Name = string.Empty;
            sent.At = DateTime.MinValue;
        }
        Debug.WriteLine("[SteamStatus] 状态已清除");
    }
    public string GetStatusPreview(PlayerInfo? info, string playerName)
    {
        return FormatStatusName(info, playerName, Configurations.Instance.Settings);
    }
    public static string GetStatusPreview(PlayerInfo? info, string playerName, ConfigData config)
    {
        return FormatStatusName(info, playerName, config);
    }
    private static int GetUtf8ByteCount(string str)
    {
        return System.Text.Encoding.UTF8.GetByteCount(str);
    }
    private static string TruncateToUtf8ByteLength(string str, int maxBytes)
    {
        if (string.IsNullOrEmpty(str)) return str;
        var bytes = System.Text.Encoding.UTF8.GetBytes(str);
        if (bytes.Length <= maxBytes) return str;
        int byteCount = 0;
        int charCount = 0;
        foreach (var rune in str.EnumerateRunes())
        {
            int cBytes = rune.Utf8SequenceLength;
            if (byteCount + cBytes > maxBytes) break;
            byteCount += cBytes;
            charCount += rune.Utf16SequenceLength;
        }
        return str.Substring(0, charCount);
    }
    private static string FormatStatusName(PlayerInfo? info, string playerName, ConfigData config)
    {
        if (info is not { } playerInfo)
        {
            return "yySync";
        }
        var prefix = config.EnableCustomPrefix && !string.IsNullOrEmpty(config.CustomPrefix)
            ? config.CustomPrefix
            : string.Empty;
        var prefixBytes = GetUtf8ByteCount(prefix);
        var title = playerInfo.Title;
        var artistPart = string.Empty;
        var progressPart = string.Empty;
        if (config.ShowArtistName && !string.IsNullOrEmpty(playerInfo.Artists))
        {
            artistPart = $" - {playerInfo.Artists}";
        }
        if ((config.ShowProgressBar || config.ShowPlayTime) && !playerInfo.Pause && playerInfo.Duration > 0)
        {
            var sbStats = new System.Text.StringBuilder();
            if (config.ShowProgressBar)
            {
                sbStats.Append(" [");
                var progress = Math.Clamp(playerInfo.Schedule / playerInfo.Duration, 0, 1);
                var filledCount = (int)(progress * ProgressBarLength);
                sbStats.Append(new string('#', filledCount));
                sbStats.Append(new string('-', ProgressBarLength - filledCount));
                sbStats.Append(']');
            }
            if (config.ShowPlayTime)
            {
                sbStats.Append($" {FormatTime(playerInfo.Schedule)}/{FormatTime(playerInfo.Duration)}");
            }
            progressPart = sbStats.ToString();
        }
        else if (playerInfo.Pause)
        {
            progressPart = " (Paused)"; 
        }
        var contentMaxBytes = 63 - prefixBytes;
        if (contentMaxBytes <= 0) return TruncateToUtf8ByteLength(prefix, 63);
        var fullString = $"{title}{artistPart}{progressPart}";
        if (GetUtf8ByteCount(fullString) <= contentMaxBytes) return $"{prefix}{fullString}";
        if (config.StatusPriority == SteamStatusPriority.Artist)
        {
            var artistString = $"{title}{artistPart}";
            if (GetUtf8ByteCount(artistString) <= contentMaxBytes) return $"{prefix}{artistString}";
            return $"{prefix}{TruncateToUtf8ByteLength(title, contentMaxBytes)}";
        }
        else  
        {
            var progressString = $"{title}{progressPart}";
            if (GetUtf8ByteCount(progressString) <= contentMaxBytes) return $"{prefix}{progressString}";
            return $"{prefix}{TruncateToUtf8ByteLength(title, contentMaxBytes)}";
        }
    }
    private static string FormatTime(double totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        return ts.Hours > 0
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes}:{ts.Seconds:D2}";
    }
}