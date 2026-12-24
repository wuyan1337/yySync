using System;
namespace MusicRpc.Utils;
internal static class PerformanceConfig
{
    public static int ImageCacheMaxSize { get; } = 20;
    public static TimeSpan HttpClientTimeout { get; } = TimeSpan.FromSeconds(5);
}