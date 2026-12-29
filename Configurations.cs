using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
namespace MusicRpc;
internal class SteamAccount
{
    public string Username { get; set; } = "";
    public string Nickname { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    public string GuardData { get; set; } = "";
    public bool Enabled { get; set; } = true;
}
internal class ConfigData
{
    public bool AutoStart { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool StartInTray { get; set; }
    public bool ShowArtistName { get; set; } = true;
    public bool ShowProgressBar { get; set; } = true;
    public bool ShowPlayTime { get; set; } = true;
    public bool EnableSteamSync { get; set; } = true;
    public List<SteamAccount> Accounts { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SteamUsername { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SteamRefreshToken { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SteamGuardData { get; set; }
    public SteamStatusPriority StatusPriority { get; set; } = SteamStatusPriority.Artist;
    public bool EnableCustomPrefix { get; set; }
    public string CustomPrefix { get; set; } = "";
    public bool UiAnimations { get; set; } = true;
}
public enum SteamStatusPriority
{
    Artist,
    ProgressBar
}
internal class Configurations
{
    public static readonly Configurations Instance = new();
    private static readonly JsonSerializerOptions SJsonOptions = new() { WriteIndented = true };
    private readonly Lock _saveLock = new();
    public ConfigData Settings { get; private set; }
    [JsonIgnore] public bool IsFirstLoad { get; }
    [JsonIgnore] private readonly string _path;
    private Configurations()
    {
        Settings = new ConfigData();
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "yySync");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "config.json");
        if (File.Exists(_path))
        {
            IsFirstLoad = false;
            Load();
        }
        else
        {
            IsFirstLoad = true;
            Save();
        }
    }
    public void Save()
    {
        try
        {
            lock (_saveLock)
            {
                var jsonString = JsonSerializer.Serialize(Settings, SJsonOptions);
                File.WriteAllText(_path, jsonString, Encoding.UTF8);
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] Failed to save configurations: {e.Message}");
        }
    }
    private void Load()
    {
        try
        {
            var jsonString = File.ReadAllText(_path, Encoding.UTF8);
            var loadedConfig = JsonSerializer.Deserialize<ConfigData>(jsonString);
            if (loadedConfig == null) return;
            if (!jsonString.Contains("\"ShowPlayTime\"")) loadedConfig.ShowPlayTime = loadedConfig.ShowProgressBar;
            loadedConfig.Accounts ??= [];
            if (loadedConfig.Accounts.Count == 0 && !string.IsNullOrEmpty(loadedConfig.SteamUsername))
            {
                loadedConfig.Accounts =
                [
                    new SteamAccount
                    {
                        Username = loadedConfig.SteamUsername,
                        RefreshToken = loadedConfig.SteamRefreshToken ?? "",
                        GuardData = loadedConfig.SteamGuardData ?? ""
                    }
                ];
            }
            loadedConfig.SteamUsername = null;
            loadedConfig.SteamRefreshToken = null;
            loadedConfig.SteamGuardData = null;
            Settings = loadedConfig;
        }
        catch (Exception e)
        {
            Debug.WriteLine($"[ERROR] Failed to load configuration, resetting to defaults: {e.Message}");
            Save();
        }
    }
}