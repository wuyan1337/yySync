using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using MusicRpc.Models;
using MusicRpc.Players;
using MusicRpc.Players.Interfaces;
using MusicRpc.Utils;
namespace MusicRpc;
internal class RpcManager(SteamStatusManager steamManager)
{
    private class PlayerState
    {
        public IMusicPlayer? Player { get; set; }
        public PlayerInfo? LastPolledInfo { get; set; }
        public DateTime LastPollTime { get; set; } = DateTime.MinValue;
        public PlayerInfo? PendingUpdateInfo { get; set; }
        public DateTime LastChangeDetectedTime { get; set; } = DateTime.MinValue;
        public ErrorCode LastError { get; set; } = ErrorCode.None;
        public string DisplayName { get; init; } = "";
        public DateTime LastTrackChangeTime { get; set; } = DateTime.MinValue;
        public DateTime NextAttachAttempt { get; set; } = DateTime.MinValue;
        public Exception? LastAttachError { get; set; }
        public int AttachedPid { get; set; }
    }
    public enum ErrorCode
    {
        None,
        PermissionDenied,
        DllNotFound,
        VersionNotSupported,
        ApiDisabled
    }
    private readonly PlayerState _netEaseState = new() { DisplayName = "网易云音乐" };
    private readonly PlayerState _tencentState = new() { DisplayName = "QQ 音乐" };
    private readonly PlayerState _lxMusicState = new() { DisplayName = "洛雪音乐" };
    private volatile bool _stateRefreshRequested;
    private const double DebounceWindowSeconds = 1.5;
    private const double MaxPendingSeconds = 6.0;
    private bool _hasPendingChange;
    private DateTime _pendingSince = DateTime.MinValue;
    private const double AttachRetrySeconds = 5.0;
    public void RequestStateRefresh() => _stateRefreshRequested = true;
    public (PlayerInfo? PlayerInfo, string PlayerName) GetCurrentPlayerInfo()
    {
        var active = SelectActiveState();
        return active is null ? (null, "") : (active.LastPolledInfo, active.DisplayName);
    }
    private PlayerState? SelectActiveState()
    {
        PlayerState? best = null;
        foreach (var state in new[] { _netEaseState, _tencentState, _lxMusicState })
        {
            if (state is not { Player: not null, LastPolledInfo: { } info }) continue;
            if (best is null)
            {
                best = state;
                continue;
            }
            var bestPaused = best.LastPolledInfo!.Value.Pause;
            if (bestPaused != info.Pause)
            {
                if (bestPaused) best = state;
                continue;
            }
            if (state.LastTrackChangeTime > best.LastTrackChangeTime) best = state;
        }
        return best;
    }
    public (PlayerInfo? PlayerInfo, string PlayerName, bool IsActive, ErrorCode LastError)[] GetAllPlayersStatus()
    {
        return
        [
            (
                _netEaseState is { Player: not null, LastPolledInfo: not null }
                    ? _netEaseState.LastPolledInfo
                    : null,
                _netEaseState.DisplayName,
                _netEaseState.Player != null,
                _netEaseState.LastError
            ),
            (
                _tencentState is { Player: not null, LastPolledInfo: not null }
                    ? _tencentState.LastPolledInfo
                    : null,
                _tencentState.DisplayName,
                _tencentState.Player != null,
                _tencentState.LastError
            ),
            (
                _lxMusicState is { Player: not null, LastPolledInfo: not null }
                    ? _lxMusicState.LastPolledInfo
                    : null,
                _lxMusicState.DisplayName,
                _lxMusicState.Player != null,
                _lxMusicState.LastError
            )
        ];
    }
    public async Task Start()
    {
        while (true)
        {
            var currentTime = DateTime.UtcNow;
            try
            {
                var neteaseHwnd = Win32Api.User32.FindWindow("OrpheusBrowserHost", null);
                if (neteaseHwnd != IntPtr.Zero &&
                    Win32Api.User32.GetWindowThreadProcessId(neteaseHwnd, out var neteasePid) != 0)
                {
                    try
                    {
                        await PollAndUpdatePlayer(_netEaseState, "NetEase CloudMusic", neteasePid,
                            pid => new NetEase(pid), currentTime);
                        _netEaseState.LastError = ErrorCode.None;
                    }
                    catch (DllNotFoundException)
                    {
                        _netEaseState.LastError = ErrorCode.PermissionDenied;
                        Debug.WriteLine("[NetEase] Permission denied (DllNotFound).");
                    }
                    catch (EntryPointNotFoundException)
                    {
                        _netEaseState.LastError = ErrorCode.VersionNotSupported;
                         Debug.WriteLine("[NetEase] Signature not found (EntryPointNotFound).");
                    }
                    catch (Exception ex)
                    {
                         Debug.WriteLine($"[NetEase] Error: {ex.Message}");
                         _netEaseState.LastError = ErrorCode.None; 
                    }
                }
                else
                {
                    CleanupPlayerState(_netEaseState, "NetEase CloudMusic");
                     _netEaseState.LastError = ErrorCode.None;
                }
                var tencentHwnd = Win32Api.User32.FindWindow("QQMusic_Daemon_Wnd", null);
                if (tencentHwnd != IntPtr.Zero &&
                    Win32Api.User32.GetWindowThreadProcessId(tencentHwnd, out var tencentPid) != 0)
                {
                    try
                    {
                        await PollAndUpdatePlayer(_tencentState, "Tencent QQMusic", tencentPid,
                            pid => new Tencent(pid), currentTime);
                        _tencentState.LastError = ErrorCode.None;
                    }
                    catch (DllNotFoundException)
                    {
                         _tencentState.LastError = ErrorCode.PermissionDenied;
                         Debug.WriteLine("[Tencent] Permission denied (DllNotFound).");
                    }
                    catch (EntryPointNotFoundException)
                    {
                        _tencentState.LastError = ErrorCode.VersionNotSupported;
                        Debug.WriteLine("[Tencent] Signature not found (EntryPointNotFound).");
                    }
                     catch (Exception ex)
                    {
                         Debug.WriteLine($"[Tencent] Error: {ex.Message}");
                         _tencentState.LastError = ErrorCode.None;
                    }
                }
                else
                {
                    CleanupPlayerState(_tencentState, "Tencent QQMusic");
                    _tencentState.LastError = ErrorCode.None;
                }
                var lxProcesses = Process.GetProcessesByName("lx-music-desktop");
                var lxPid = lxProcesses.Length > 0 ? lxProcesses[0].Id : 0;
                foreach (var process in lxProcesses) process.Dispose();
                if (lxPid != 0)
                {
                     try
                     {
                        await PollAndUpdatePlayer(_lxMusicState, "LX Music", lxPid,
                            pid => new LxMusic(pid),
                            currentTime);
                        _lxMusicState.LastError = _lxMusicState.Player is LxMusic { IsApiEnabled: false }
                            ? ErrorCode.ApiDisabled
                            : ErrorCode.None;
                     }
                     catch (DllNotFoundException)
                     {
                         _lxMusicState.LastError = ErrorCode.PermissionDenied;
                     }
                      catch (Exception ex)
                    {
                         Debug.WriteLine($"[LX Music] Error: {ex.Message}");
                         _lxMusicState.LastError = ErrorCode.None;
                    }
                }
                else
                {
                    CleanupPlayerState(_lxMusicState, "LX Music");
                    _lxMusicState.LastError = ErrorCode.None;
                }
                if (_stateRefreshRequested)
                {
                    _stateRefreshRequested = false;
                    Debug.WriteLine("Settings changed. Forcing immediate Steam status update for the active player.");
                    if (SelectActiveState() is { } refreshed)
                    {
                        await UpdateOrClearSteamStatusAsync(refreshed.LastPolledInfo, refreshed.DisplayName);
                    }
                }
                await FlushPendingChangesAsync(currentTime);
                await UpdateProgressForActivePlayerAsync(currentTime);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FATAL ERROR] An exception occurred in the main poll loop: {ex.Message}");
                ClearAllPlayers();
            }
            finally
            {
                await Task.Delay(TimeSpan.FromMilliseconds(233));
            }
        }
    }
    private async Task PollAndUpdatePlayer(PlayerState state, string playerName,
        int pid,
        Func<int, IMusicPlayer> playerFactory, DateTime currentTime)
    {
        if (state.Player is not null && state.AttachedPid != pid && IsProcessGone(state.AttachedPid))
        {
            CleanupPlayerState(state, playerName);
        }
        if (state.Player is null)
        {
            if (currentTime < state.NextAttachAttempt && state.LastAttachError is { } lastError) throw lastError;
            Debug.WriteLine($"[{playerName}] Player process detected. Creating instance.");
            try
            {
                state.Player = playerFactory(pid);
                state.AttachedPid = pid;
                state.LastAttachError = null;
                Logger.Event($"{state.DisplayName}：已识别到播放器");
            }
            catch (Exception ex)
            {
                if (state.LastAttachError?.GetType() != ex.GetType())
                {
                    Logger.Event($"{state.DisplayName}：读取失败（{ex.GetType().Name}），{AttachRetrySeconds:F0} 秒后重试");
                }
                state.LastAttachError = ex;
                state.NextAttachAttempt = currentTime.AddSeconds(AttachRetrySeconds);
                throw;
            }
            finally
            {
                Win32Api.Memory.ClearModuleCache();
            }
        }
        var currentInfo = await state.Player.GetPlayerInfoAsync();
        var isStateChanged = DetectStateChange(currentInfo, state.LastPolledInfo);
        if (isStateChanged)
        {
            Debug.WriteLine(
                $"[{playerName}] State change detected. Resetting debounce timer for: {currentInfo?.Title ?? "None (Clear)"}");
            state.PendingUpdateInfo = currentInfo;
            state.LastChangeDetectedTime = currentTime;
            MarkPendingChange(currentTime);
        }
        if (currentInfo?.Identity != state.LastPolledInfo?.Identity ||
            (currentInfo is { Pause: false } && state.LastPolledInfo is { Pause: true }))
        {
            state.LastTrackChangeTime = currentTime;
        }
        state.LastPolledInfo = currentInfo;
        state.LastPollTime = currentTime;
    }
    private async Task FlushPendingChangesAsync(DateTime currentTime)
    {
        if (!_hasPendingChange) return;
        if ((currentTime - _pendingSince).TotalSeconds < MaxPendingSeconds)
        {
            foreach (var state in new[] { _netEaseState, _tencentState, _lxMusicState })
            {
                if (state.PendingUpdateInfo is not null &&
                    (currentTime - state.LastChangeDetectedTime).TotalSeconds <= DebounceWindowSeconds)
                {
                    return;
                }
            }
        }
        _hasPendingChange = false;
        foreach (var state in new[] { _netEaseState, _tencentState, _lxMusicState })
        {
            state.PendingUpdateInfo = null;
        }
        var active = SelectActiveState();
        Debug.WriteLine($"Debounce window passed. Sending Steam status update for: {active?.DisplayName ?? "None (Clear)"}");
        await UpdateOrClearSteamStatusAsync(active?.LastPolledInfo, active?.DisplayName ?? "");
    }
    private static bool IsProcessGone(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch
        {
            return false;
        }
    }
    private void MarkPendingChange(DateTime currentTime)
    {
        if (!_hasPendingChange) _pendingSince = currentTime;
        _hasPendingChange = true;
    }
    private void CleanupPlayerState(PlayerState state, string playerName)
    {
        if (state.Player is null) return;
        Logger.Event($"{state.DisplayName}：播放器已关闭");
        state.Player.Dispose();
        state.Player = null;
        state.LastPolledInfo = null;
        state.PendingUpdateInfo = null;
        state.LastAttachError = null;
        state.NextAttachAttempt = DateTime.MinValue;
        if (SelectActiveState() is null)
        {
            steamManager.ClearStatus();
        }
        else
        {
            MarkPendingChange(DateTime.UtcNow);
        }
    }
    private void ClearAllPlayers()
    {
        CleanupPlayerState(_netEaseState, "NetEase CloudMusic");
        CleanupPlayerState(_tencentState, "Tencent QQMusic");
        CleanupPlayerState(_lxMusicState, "LX Music");
    }
    private static bool DetectStateChange(PlayerInfo? current, PlayerInfo? last)
    {
        if (current is not { } c) return last is not null;
        if (last is not { } l) return true;
        return c.Identity != l.Identity || c.Pause != l.Pause;
    }
    private async Task UpdateOrClearSteamStatusAsync(PlayerInfo? info, string playerName)
    {
        if (info is not { } playerInfo)
        {
            steamManager.ClearStatus();
            return;
        }
        Debug.WriteLine(
            $"pause: {playerInfo.Pause}, progress: {playerInfo.Schedule}, duration: {playerInfo.Duration}");
        Debug.WriteLine(
            $"id: {playerInfo.Identity}, name: {playerInfo.Title}, singer: {playerInfo.Artists}, album: {playerInfo.Album}");
        await steamManager.UpdateStatusAsync(info, playerName);
    }
    private async Task UpdateProgressForActivePlayerAsync(DateTime currentTime)
    {
        if (_hasPendingChange) return;
        var activeState = SelectActiveState();
        if (activeState?.LastPolledInfo is not { } info) return;
        if (!info.Pause)
        {
            var elapsedSincePoll = (currentTime - activeState.LastPollTime).TotalSeconds;
            info = info with { Schedule = Math.Min(info.Schedule + elapsedSincePoll, info.Duration) };
        }
        await steamManager.UpdateStatusAsync(info, activeState.DisplayName);
    }
}