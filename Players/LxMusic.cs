using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using MusicRpc.Models;
using MusicRpc.Players.Interfaces;
using MusicRpc.Utils;
namespace MusicRpc.Players;
internal sealed class LxMusic : IMusicPlayer
{
    private static readonly TimeSpan ConfigRecheckInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(1);
    private const int FailuresBeforeConfigRecheck = 5;
    private const int FailuresBeforeGivingUpSong = 3;
    private readonly HttpClient _httpClient;
    private readonly string _configPath;
    private string? _apiBaseUrl;
    private DateTime _nextConfigCheck = DateTime.MinValue;
    private DateTime _nextRequest = DateTime.MinValue;
    private int _consecutiveFailures;
    private PlayerInfo? _lastInfo;
    private string? _lastSongTitle;
    private string? _lastSongArtist;
    private string _currentSongId = Guid.NewGuid().ToString();
    public bool IsApiEnabled => _apiBaseUrl is not null;
    public LxMusic(int pid)
    {
        _httpClient = HttpClientManager.SharedClient;
        _configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "lx-music-desktop", "LxDatas", "config_v2.json");
        LoadConfig();
    }
    public void Dispose()
    {
    }
    private void LoadConfig()
    {
        _nextConfigCheck = DateTime.UtcNow + ConfigRecheckInterval;
        string? baseUrl = null;
        try
        {
            if (File.Exists(_configPath))
            {
                var config = JsonSerializer.Deserialize<LxMusicConfig>(File.ReadAllText(_configPath));
                if (config?.Setting is { Enable: true } settings)
                {
                    var port = settings.Port.ValueKind switch
                    {
                        JsonValueKind.String => settings.Port.GetString(),
                        JsonValueKind.Number => settings.Port.GetRawText(),
                        _ => null
                    };
                    if (!string.IsNullOrWhiteSpace(port)) baseUrl = $"http://127.0.0.1:{port.Trim()}";
                }
            }
        }
        catch (Exception e)
        {
            Debug.WriteLine($"[ERROR] Failed to read LX Music settings: {e.Message}");
        }
        if (baseUrl == _apiBaseUrl) return;
        Logger.Event($"洛雪音乐：开放 API {(baseUrl is null ? "未开启" : "已开启")}");
        _apiBaseUrl = baseUrl;
        _consecutiveFailures = 0;
        _nextRequest = DateTime.MinValue;
    }
    public async Task<PlayerInfo?> GetPlayerInfoAsync()
    {
        var now = DateTime.UtcNow;
        if ((_apiBaseUrl is null || _consecutiveFailures >= FailuresBeforeConfigRecheck) && now >= _nextConfigCheck)
        {
            LoadConfig();
        }
        if (_apiBaseUrl is null)
        {
            _lastInfo = null;
            return null;
        }
        if (now < _nextRequest) return StaleOrNothing();
        try
        {
            var requestUrl = $"{_apiBaseUrl}/status?filter=status,name,singer,albumName,duration,progress,picUrl";
            using var timeout = new CancellationTokenSource(RequestTimeout);
            var responseJson = await _httpClient.GetStringAsync(requestUrl, timeout.Token);
            _consecutiveFailures = 0;
            var status = JsonSerializer.Deserialize<LxMusicStatus>(responseJson);
            if (status is null || string.IsNullOrEmpty(status.Name)) return _lastInfo = null;
            var isPaused = status.Status switch
            {
                "playing" => false,
                "paused" => true,
                _ => (bool?)null
            };
            if (isPaused is null) return _lastInfo = null;
            if (status.Name != _lastSongTitle || status.Singer != _lastSongArtist)
            {
                _currentSongId = Guid.NewGuid().ToString();
                _lastSongTitle = status.Name;
                _lastSongArtist = status.Singer;
            }
            return _lastInfo = new PlayerInfo
            {
                Identity = _currentSongId,
                Title = status.Name,
                Artists = status.Singer ?? string.Empty,
                Album = status.AlbumName ?? string.Empty,
                Cover = status.PicUrl ?? string.Empty,
                Schedule = status.Progress,
                Duration = status.Duration,
                Pause = isPaused.Value,
                Url = string.Empty
            };
        }
        catch (Exception e)
        {
            _consecutiveFailures++;
            _nextRequest = DateTime.UtcNow.AddSeconds(Math.Min(_consecutiveFailures, 5));
            Debug.WriteLine($"[Lx Music] API request failed: {e.Message}");
            return StaleOrNothing();
        }
    }
    private PlayerInfo? StaleOrNothing()
    {
        if (_consecutiveFailures >= FailuresBeforeGivingUpSong) _lastInfo = null;
        return _lastInfo;
    }
}
file record LxMusicConfig
{
    [JsonPropertyName("setting")] public LxMusicSetting? Setting { get; init; }
}
file record LxMusicSetting
{
    [JsonPropertyName("openAPI.enable")] public bool Enable { get; init; }
    [JsonPropertyName("openAPI.port")] public JsonElement Port { get; init; }
}
file record LxMusicStatus(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("singer")] string Singer,
    [property: JsonPropertyName("albumName")]
    string AlbumName,
    [property: JsonPropertyName("duration")]
    double Duration,
    [property: JsonPropertyName("progress")]
    double Progress,
    [property: JsonPropertyName("picUrl")] string PicUrl
);