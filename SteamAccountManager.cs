using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MusicRpc.Utils;
namespace MusicRpc;
internal sealed class SteamAccountManager : IDisposable
{
    private readonly Lock _gate = new();
    private SteamSessionManager[] _sessions = [];
    private volatile bool _loginPromptRequested;
    private volatile string? _lastLoginError;
    public SteamSessionManager[] Sessions => Volatile.Read(ref _sessions);
    public string? LastLoginError => _lastLoginError;
    public void Start()
    {
        var settings = Configurations.Instance.Settings;
        var sessions = settings.Accounts.Select(account => new SteamSessionManager(account)).ToArray();
        Volatile.Write(ref _sessions, sessions);
        foreach (var session in sessions) session.Start(settings.EnableSteamSync && session.Account.Enabled);
        if (sessions.Length == 0 && settings.EnableSteamSync) _loginPromptRequested = true;
    }
    public bool ConsumeLoginPrompt()
    {
        var asked = _loginPromptRequested;
        _loginPromptRequested = false;
        foreach (var session in Sessions)
        {
            if (session.ConsumeLoginPrompt()) asked = true;
        }
        return asked;
    }
    public void SetEnabled(bool enabled)
    {
        var sessions = Sessions;
        foreach (var session in sessions) session.SetEnabled(enabled && session.Account.Enabled);
        if (enabled && sessions.Length == 0) _loginPromptRequested = true;
    }
    public void SetAccountEnabled(SteamSessionManager session, bool enabled)
    {
        session.Account.Enabled = enabled;
        Configurations.Instance.Save();
        session.SetEnabled(enabled && Configurations.Instance.Settings.EnableSteamSync);
    }
    public void Reconnect()
    {
        foreach (var session in Sessions)
        {
            if (session.State is SteamSessionState.Reconnecting or SteamSessionState.Replaced) session.Reconnect();
        }
    }
    public async Task<bool> LoginAsync(SteamSessionManager? target, string username, string password, bool remember,
        ISteamGuardPrompt prompt, CancellationToken cancellationToken)
    {
        _lastLoginError = null;
        if (target is not null && !SameName(target.AccountName, username)) target = null;
        var session = target ?? Find(username);
        if (session is { HasLogin: true })
        {
            _lastLoginError = "这个账号已经在列表里";
            return false;
        }
        var isNew = session is null;
        if (session is null)
        {
            session = new SteamSessionManager(new SteamAccount());
            session.Start(false);
        }
        var ok = await session.LoginAsync(username, password, remember, prompt, cancellationToken)
            .ConfigureAwait(false);
        _lastLoginError = session.LastError;
        if (!isNew) return ok || session.HasLogin;
        if (!session.HasLogin || !Adopt(session))
        {
            _ = Task.Run(session.Dispose);
            return false;
        }
        return true;
    }
    public async Task<bool> LoginQrAsync(bool remember, Action<string?> show, CancellationToken cancellationToken)
    {
        _lastLoginError = null;
        var session = new SteamSessionManager(new SteamAccount());
        session.Start(false);
        await session.LoginQrAsync(remember, show, name => Find(name) is not { HasLogin: true }, cancellationToken)
            .ConfigureAwait(false);
        _lastLoginError = session.LastError;
        if (!session.HasLogin || !Adopt(session))
        {
            _ = Task.Run(session.Dispose);
            return false;
        }
        return true;
    }
    public void Remove(SteamSessionManager session)
    {
        lock (_gate)
        {
            Volatile.Write(ref _sessions, Sessions.Where(other => other != session).ToArray());
            var settings = Configurations.Instance.Settings;
            settings.Accounts = settings.Accounts.Where(account => account != session.Account).ToList();
        }
        Configurations.Instance.Save();
        Logger.Event($"Steam {session.Label}：已移除");
        _ = Task.Run(session.Dispose);
    }
    public void Dispose()
    {
        var sessions = Sessions;
        Volatile.Write(ref _sessions, []);
        Task.WaitAll(sessions.Select(session => Task.Run(session.Dispose)).ToArray());
    }
    private bool Adopt(SteamSessionManager session)
    {
        SteamSessionManager? replaced;
        lock (_gate)
        {
            replaced = Find(session.AccountName);
            if (replaced is { HasLogin: true })
            {
                _lastLoginError = "这个账号已经在列表里";
                return false;
            }
            var settings = Configurations.Instance.Settings;
            if (replaced is null)
            {
                settings.Accounts = [.. settings.Accounts, session.Account];
                Volatile.Write(ref _sessions, [.. Sessions, session]);
            }
            else
            {
                settings.Accounts = settings.Accounts
                    .Select(account => account == replaced.Account ? session.Account : account).ToList();
                Volatile.Write(ref _sessions,
                    Sessions.Select(other => other == replaced ? session : other).ToArray());
            }
        }
        Configurations.Instance.Save();
        if (replaced is not null) _ = Task.Run(replaced.Dispose);
        return true;
    }
    private SteamSessionManager? Find(string username)
    {
        foreach (var session in Sessions)
        {
            if (SameName(session.AccountName, username)) return session;
        }
        return null;
    }
    private static bool SameName(string left, string right) =>
        string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
}
