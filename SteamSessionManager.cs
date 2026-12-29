using System;
using System.Threading;
using System.Threading.Tasks;
using MusicRpc.Ui;
using MusicRpc.Utils;
using SteamKit2;
using SteamKit2.Authentication;
using SteamKit2.Internal;
namespace MusicRpc;
internal enum SteamSessionState
{
    Disabled,
    NotLoggedIn,
    Connecting,
    LoggedOn,
    Reconnecting,
    Replaced
}
internal interface ISteamGuardPrompt
{
    Task<string?> AskCodeAsync(bool isEmail, string? email, bool previousCodeWasIncorrect);
    Task<bool?> AskDeviceConfirmationAsync();
}
internal sealed class SteamSessionManager : IDisposable
{
    private const uint LoginId = 1243;
    private static readonly TimeSpan RateLimitCooldown = TimeSpan.FromMinutes(25);
    private static readonly TimeSpan ElsewhereCooldown = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LogOnAnswerTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ConnectAnswerTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan IdleConnectionGrace = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ConnectSpacing = TimeSpan.FromSeconds(2);
    private static long _connectSlotTicks;
    private readonly SteamAccount _account;
    private readonly SteamClient _steamClient = new();
    private readonly CallbackManager _callbackManager;
    private readonly SteamUser _steamUser;
    private readonly SteamFriends _steamFriends;
    private readonly CancellationTokenSource _cts = new();
    private readonly Lock _gate = new();
    private Task? _callbackTask;
    private volatile bool _isRunning;
    private volatile bool _wantConnection;
    private volatile bool _connecting;
    private volatile bool _loggedOn;
    private volatile bool _loginPromptRequested;
    private volatile bool _playingBlocked;
    private volatile SteamSessionState _state = SteamSessionState.Disabled;
    private volatile string? _lastError;
    private bool _logOnInFlight;
    private DateTime _logOnSentAt;
    private string? _username;
    private string? _refreshToken;
    private long _connectStartedTicks;
    private long _nextConnectAttemptTicks;
    private long _dropIdleConnectionTicks;
    private int _reconnectFailures;
    private int _generation;
    public SteamSessionManager(SteamAccount account)
    {
        _account = account;
        _callbackManager = new CallbackManager(_steamClient);
        _steamUser = _steamClient.GetHandler<SteamUser>()!;
        _steamFriends = _steamClient.GetHandler<SteamFriends>()!;
        _callbackManager.Subscribe<SteamClient.ConnectedCallback>(OnConnected);
        _callbackManager.Subscribe<SteamClient.DisconnectedCallback>(OnDisconnected);
        _callbackManager.Subscribe<SteamUser.LoggedOnCallback>(OnLoggedOn);
        _callbackManager.Subscribe<SteamUser.LoggedOffCallback>(OnLoggedOff);
        _callbackManager.Subscribe<SteamUser.PlayingSessionStateCallback>(OnPlayingSessionState);
        _callbackManager.Subscribe<SteamUser.AccountInfoCallback>(OnAccountInfo);
    }
    public SteamAccount Account => _account;
    public SteamSessionState State => _state;
    public bool IsLoggedOn => _loggedOn;
    public bool PlayingBlocked => _playingBlocked;
    public string? LastError => _lastError;
    public int SessionGeneration => Volatile.Read(ref _generation);
    public bool HasLogin
    {
        get
        {
            lock (_gate)
            {
                return _refreshToken is not null;
            }
        }
    }
    public string AccountName
    {
        get
        {
            lock (_gate)
            {
                return _username ?? _account.Username;
            }
        }
    }
    public string Label => _account.Nickname.Length > 0 ? _account.Nickname : UiSnapshot.Mask(AccountName);
    private string Tag => AccountName.Length > 0 ? $"Steam {Label}" : "Steam";
    public const string NotLoggedInText = "未登录";
    public string DescribeState() => _state switch
    {
        SteamSessionState.Disabled => "已关闭",
        SteamSessionState.NotLoggedIn => _lastError ?? NotLoggedInText,
        SteamSessionState.Connecting => "连接中…",
        SteamSessionState.LoggedOn => _playingBlocked ? "游戏中，暂不显示" : "已连接",
        SteamSessionState.Reconnecting => _lastError ?? "连接断开，重试中…",
        SteamSessionState.Replaced => "被另一个 yySync 顶替",
        _ => string.Empty
    };
    public bool ConsumeLoginPrompt()
    {
        if (!_loginPromptRequested) return false;
        _loginPromptRequested = false;
        return true;
    }
    public void Start(bool enabled)
    {
        if (_isRunning) return;
        _isRunning = true;
        _callbackTask = Task.Factory.StartNew(CallbackLoop, TaskCreationOptions.LongRunning);
        SetEnabled(enabled);
    }
    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            if (_state == SteamSessionState.Disabled) return;
            Logger.Event($"{Tag}：同步已关闭");
            StopSession(SteamSessionState.Disabled);
            return;
        }
        if (_state != SteamSessionState.Disabled) return;
        bool hasLogin;
        lock (_gate)
        {
            if (_refreshToken is null && _account.Username.Length > 0 && _account.RefreshToken.Length > 0)
            {
                _username = _account.Username;
                _refreshToken = _account.RefreshToken;
            }
            hasLogin = _refreshToken is not null;
        }
        _lastError = null;
        if (!hasLogin)
        {
            Logger.Event($"{Tag}：没有保存的登录");
            _state = SteamSessionState.NotLoggedIn;
            _loginPromptRequested = true;
            return;
        }
        Logger.Event($"{Tag}：使用保存的登录");
        _state = SteamSessionState.Connecting;
        Volatile.Write(ref _nextConnectAttemptTicks, 0);
        _wantConnection = true;
        if (TakeConnectSlot()) EnsureConnection();
        TryLogOn();
    }
    public void Reconnect()
    {
        if (!HasLogin)
        {
            _loginPromptRequested = true;
            return;
        }
        Logger.Event($"{Tag}：手动重连");
        _lastError = null;
        _state = SteamSessionState.Connecting;
        Volatile.Write(ref _nextConnectAttemptTicks, 0);
        EnsureConnection();
        TryLogOn();
    }
    public Task<bool> LoginAsync(string username, string password, bool remember, ISteamGuardPrompt prompt,
        CancellationToken cancellationToken)
    {
        var authenticator = new PromptAuthenticator(prompt);
        return AuthenticateAsync(
            async () => await _steamClient.Authentication.BeginAuthSessionViaCredentialsAsync(
                new AuthSessionDetails
                {
                    Username = username,
                    Password = password,
                    IsPersistentSession = remember,
                    Authenticator = authenticator,
                    GuardData = _account.GuardData,
                    DeviceFriendlyName = "yySync"
                }).ConfigureAwait(false),
            username, remember, null, () => authenticator.Cancelled, cancellationToken);
    }
    public Task<bool> LoginQrAsync(bool remember, Action<string?> show, Func<string, bool> accept,
        CancellationToken cancellationToken)
    {
        return AuthenticateAsync(
            async () =>
            {
                var session = await _steamClient.Authentication.BeginAuthSessionViaQRAsync(
                    new AuthSessionDetails
                    {
                        IsPersistentSession = remember,
                        DeviceFriendlyName = "yySync"
                    }).ConfigureAwait(false);
                session.ChallengeURLChanged = () => show(session.ChallengeURL);
                show(session.ChallengeURL);
                return session;
            },
            "", remember, name =>
            {
                show(null);
                return accept(name);
            }, () => false, cancellationToken);
    }
    private async Task<bool> AuthenticateAsync(Func<Task<AuthSession>> begin, string username, bool remember,
        Func<string, bool>? accept, Func<bool> cancelled, CancellationToken cancellationToken)
    {
        _lastError = null;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, cancellationToken);
        try
        {
            Volatile.Write(ref _nextConnectAttemptTicks, 0);
            EnsureConnection();
            if (!await WaitUntilAsync(() => _steamClient.IsConnected, TimeSpan.FromSeconds(15)).ConfigureAwait(false))
            {
                _lastError = "连不上 Steam，请检查网络";
                return false;
            }
            var authSession = await begin().ConfigureAwait(false);
            var pollResult = await authSession.PollingWaitForResultAsync(linked.Token).ConfigureAwait(false);
            var account = string.IsNullOrEmpty(pollResult.AccountName) ? username : pollResult.AccountName;
            if (accept is not null && !accept(account))
            {
                _lastError = "这个账号已经在列表里";
                return false;
            }
            lock (_gate)
            {
                _username = account;
                _refreshToken = pollResult.RefreshToken;
            }
            _account.Username = account;
            _account.RefreshToken = remember ? pollResult.RefreshToken : "";
            if (remember && !string.IsNullOrEmpty(pollResult.NewGuardData))
            {
                _account.GuardData = pollResult.NewGuardData;
            }
            Configurations.Instance.Save();
            Logger.Event($"{Tag}：账号验证通过，正在登录");
            _state = SteamSessionState.Connecting;
            EnsureConnection();
            TryLogOn();
            await WaitUntilAsync(() => _loggedOn || !HasLogin, TimeSpan.FromSeconds(30)).ConfigureAwait(false);
            if (_loggedOn) return true;
            _lastError ??= "登录未完成，重试中…";
            return false;
        }
        catch (OperationCanceledException)
        {
            var byUser = cancelled() || cancellationToken.IsCancellationRequested;
            _lastError = byUser ? "已取消" : "连接断开，请重试";
            return false;
        }
        catch (AuthenticationException ex)
        {
            Logger.Event($"{Tag}：账号验证被拒绝（{ex.Result}）");
            _lastError = ex.Result switch
            {
                EResult.InvalidPassword => "账号或密码不对",
                EResult.RateLimitExceeded or EResult.AccountLoginDeniedThrottle
                    => "尝试太多次，请稍后再试",
                EResult.Expired or EResult.FileNotFound => "验证超时，请重新登录",
                EResult.InvalidLoginAuthCode or EResult.TwoFactorCodeMismatch => "验证码不对",
                _ => $"登录被拒绝（{ex.Result}）"
            };
            return false;
        }
        catch (Exception ex)
        {
            Logger.Event($"{Tag}：账号验证出错：{ex.GetType().Name}: {ex.Message}");
            _lastError = $"登录出错：{ex.Message}";
            return false;
        }
        finally
        {
            if (!HasLogin)
            {
                _wantConnection = false;
                Volatile.Write(ref _dropIdleConnectionTicks, (DateTime.UtcNow + IdleConnectionGrace).Ticks);
            }
        }
    }
    public bool SetGameName(string gameName)
    {
        if (!_loggedOn) return false;
        var request = new ClientMsgProtobuf<CMsgClientGamesPlayed>(EMsg.ClientGamesPlayedWithDataBlob)
        {
            Body =
            {
                client_os_type = unchecked((uint)EOSType.Windows10)
            }
        };
        if (!string.IsNullOrEmpty(gameName))
        {
            request.Body.games_played.Add(new CMsgClientGamesPlayed.GamePlayed
            {
                game_extra_info = gameName,
                game_id = new GameID
                {
                    AppType = GameID.GameType.Shortcut,
                    ModID = uint.MaxValue
                }
            });
        }
        _steamClient.Send(request);
        return true;
    }
    public void Dispose()
    {
        _wantConnection = false;
        if (_loggedOn)
        {
            SetGameName(string.Empty);
            _steamUser.LogOff();
            SpinWait.SpinUntil(() => !_steamClient.IsConnected, TimeSpan.FromMilliseconds(1500));
        }
        _loggedOn = false;
        _isRunning = false;
        _cts.Cancel();
        _steamClient.Disconnect();
        try
        {
            _callbackTask?.Wait(2000);
        }
        catch
        {
        }
        _cts.Dispose();
    }
    private void StopSession(SteamSessionState newState)
    {
        _wantConnection = false;
        _state = newState;
        if (_loggedOn)
        {
            SetGameName(string.Empty);
            _loggedOn = false;
            _steamUser.LogOff();
            Volatile.Write(ref _dropIdleConnectionTicks, (DateTime.UtcNow + TimeSpan.FromSeconds(3)).Ticks);
        }
        else
        {
            Volatile.Write(ref _dropIdleConnectionTicks, 0);
            _steamClient.Disconnect();
        }
    }
    private void EnsureConnection()
    {
        _wantConnection = true;
        lock (_gate)
        {
            if (_steamClient.IsConnected || _connecting) return;
            _connecting = true;
            Volatile.Write(ref _connectStartedTicks, DateTime.UtcNow.Ticks);
        }
        Logger.Event($"{Tag}：正在连接");
        _steamClient.Connect();
    }
    private static bool TakeConnectSlot()
    {
        var now = DateTime.UtcNow.Ticks;
        var slot = Volatile.Read(ref _connectSlotTicks);
        if (now < slot) return false;
        return Interlocked.CompareExchange(ref _connectSlotTicks, now + ConnectSpacing.Ticks, slot) == slot;
    }
    private void TryLogOn()
    {
        string username, token;
        lock (_gate)
        {
            if (_logOnInFlight || _loggedOn || !_steamClient.IsConnected) return;
            if (_username is null || _refreshToken is null) return;
            _logOnInFlight = true;
            _logOnSentAt = DateTime.UtcNow;
            username = _username;
            token = _refreshToken;
        }
        Logger.Event($"{Tag}：正在登录");
        _steamUser.LogOn(new SteamUser.LogOnDetails
        {
            Username = username,
            AccessToken = token,
            LoginID = LoginId,
            ShouldRememberPassword = true,
            MachineName = "yySync"
        });
    }
    private void BackOff(TimeSpan minimumDelay)
    {
        var failures = Math.Min(Interlocked.Increment(ref _reconnectFailures), 6);
        var delay = TimeSpan.FromSeconds(5 * failures);
        if (minimumDelay > delay) delay = minimumDelay;
        var candidate = (DateTime.UtcNow + delay).Ticks;
        if (candidate <= Volatile.Read(ref _nextConnectAttemptTicks)) return;
        Volatile.Write(ref _nextConnectAttemptTicks, candidate);
        Logger.Event($"{Tag}：{delay.TotalSeconds:F0} 秒后重试");
    }
    private void Recycle(TimeSpan minimumDelay)
    {
        lock (_gate)
        {
            _logOnInFlight = false;
        }
        _loggedOn = false;
        BackOff(minimumDelay);
        _steamClient.Disconnect();
    }
    private void LoginRejected(EResult result)
    {
        lock (_gate)
        {
            _refreshToken = null;
        }
        _account.RefreshToken = "";
        Configurations.Instance.Save();
        Logger.Event($"{Tag}：登录已失效（{result}）");
        _lastError = "登录已失效";
        _state = SteamSessionState.NotLoggedIn;
        _loginPromptRequested = true;
        _wantConnection = false;
        Volatile.Write(ref _dropIdleConnectionTicks, (DateTime.UtcNow + IdleConnectionGrace).Ticks);
    }
    private static bool InvalidatesLogin(EResult result) =>
        result is EResult.InvalidPassword or EResult.Expired or EResult.Revoked or EResult.AccessDenied;
    private void OnConnected(SteamClient.ConnectedCallback callback)
    {
        _connecting = false;
        Logger.Event($"{Tag}：已连上服务器");
        TryLogOn();
    }
    private void OnDisconnected(SteamClient.DisconnectedCallback callback)
    {
        _connecting = false;
        _loggedOn = false;
        _playingBlocked = false;
        lock (_gate)
        {
            _logOnInFlight = false;
        }
        Logger.Event(callback.UserInitiated ? $"{Tag}：连接已关闭" : $"{Tag}：连接断开");
        if (!_isRunning || !_wantConnection) return;
        if (_state is SteamSessionState.LoggedOn or SteamSessionState.Connecting)
        {
            _state = SteamSessionState.Reconnecting;
        }
        if (!callback.UserInitiated) BackOff(TimeSpan.Zero);
    }
    private void OnLoggedOn(SteamUser.LoggedOnCallback callback)
    {
        lock (_gate)
        {
            _logOnInFlight = false;
        }
        if (callback.Result == EResult.OK)
        {
            _loggedOn = true;
            _lastError = null;
            _state = SteamSessionState.LoggedOn;
            Interlocked.Exchange(ref _reconnectFailures, 0);
            Volatile.Write(ref _nextConnectAttemptTicks, 0);
            Interlocked.Increment(ref _generation);
            _steamFriends.SetPersonaState(EPersonaState.Online);
            Logger.Event($"{Tag}：已登录");
            return;
        }
        _loggedOn = false;
        Logger.Event($"{Tag}：登录被拒绝（{callback.Result} / {callback.ExtendedResult}）");
        if (InvalidatesLogin(callback.Result))
        {
            LoginRejected(callback.Result);
            return;
        }
        var throttled = callback.Result is EResult.RateLimitExceeded or EResult.AccountLoginDeniedThrottle;
        _lastError = throttled
            ? "登录被限制，稍后重试"
            : $"登录失败（{callback.Result}），重试中…";
        _state = SteamSessionState.Reconnecting;
        Recycle(throttled ? RateLimitCooldown : TimeSpan.Zero);
    }
    private void OnLoggedOff(SteamUser.LoggedOffCallback callback)
    {
        _loggedOn = false;
        Logger.Event($"{Tag}：已被登出（{callback.Result}）");
        if (!_wantConnection) return;
        switch (callback.Result)
        {
            case EResult.LogonSessionReplaced:
                _state = SteamSessionState.Replaced;
                _wantConnection = false;
                Volatile.Write(ref _dropIdleConnectionTicks, 0);
                break;
            case EResult.LoggedInElsewhere:
                _lastError = "账号在别处登录，稍后重试";
                _state = SteamSessionState.Reconnecting;
                Recycle(ElsewhereCooldown);
                break;
            default:
                if (InvalidatesLogin(callback.Result))
                {
                    LoginRejected(callback.Result);
                    break;
                }
                _state = SteamSessionState.Reconnecting;
                Recycle(TimeSpan.Zero);
                break;
        }
    }
    private void OnPlayingSessionState(SteamUser.PlayingSessionStateCallback callback)
    {
        var wasBlocked = _playingBlocked;
        _playingBlocked = callback.PlayingBlocked;
        if (wasBlocked == callback.PlayingBlocked) return;
        Logger.Event($"{Tag}：账号在别处{(callback.PlayingBlocked ? "开始" : "结束")}游戏");
        if (!callback.PlayingBlocked) Interlocked.Increment(ref _generation);
    }
    private void OnAccountInfo(SteamUser.AccountInfoCallback callback)
    {
        var name = callback.PersonaName;
        if (string.IsNullOrEmpty(name) || name == _account.Nickname) return;
        _account.Nickname = name;
        if (_account.RefreshToken.Length > 0) Configurations.Instance.Save();
    }
    private void CallbackLoop()
    {
        while (_isRunning)
        {
            try
            {
                _callbackManager.RunWaitCallbacks(TimeSpan.FromSeconds(1));
                Supervise();
            }
            catch (Exception ex)
            {
                Logger.Event($"{Tag}：处理消息出错：{ex.GetType().Name}: {ex.Message}");
            }
        }
    }
    private void Supervise()
    {
        var now = DateTime.UtcNow;
        if (!_wantConnection)
        {
            if (_steamClient.IsConnected && now.Ticks >= Volatile.Read(ref _dropIdleConnectionTicks))
            {
                _steamClient.Disconnect();
            }
            return;
        }
        if (_steamClient.IsConnected)
        {
            bool noAnswer;
            lock (_gate)
            {
                noAnswer = _logOnInFlight && now - _logOnSentAt > LogOnAnswerTimeout;
            }
            if (noAnswer)
            {
                Logger.Event($"{Tag}：登录超时");
                Recycle(TimeSpan.Zero);
                return;
            }
            TryLogOn();
            return;
        }
        if (_connecting)
        {
            if (now.Ticks - Volatile.Read(ref _connectStartedTicks) < ConnectAnswerTimeout.Ticks) return;
            Logger.Event($"{Tag}：连接超时");
            _connecting = false;
            BackOff(TimeSpan.Zero);
            _steamClient.Disconnect();
            return;
        }
        if (now.Ticks >= Volatile.Read(ref _nextConnectAttemptTicks) && TakeConnectSlot()) EnsureConnection();
    }
    private async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline) return false;
            await Task.Delay(100, _cts.Token).ConfigureAwait(false);
        }
        return true;
    }
    private sealed class PromptAuthenticator(ISteamGuardPrompt prompt) : IAuthenticator
    {
        public bool Cancelled { get; private set; }
        public async Task<string> GetDeviceCodeAsync(bool previousCodeWasIncorrect)
            => await prompt.AskCodeAsync(false, null, previousCodeWasIncorrect).ConfigureAwait(false)
               ?? throw UserCancelled();
        public async Task<string> GetEmailCodeAsync(string email, bool previousCodeWasIncorrect)
            => await prompt.AskCodeAsync(true, email, previousCodeWasIncorrect).ConfigureAwait(false)
               ?? throw UserCancelled();
        public async Task<bool> AcceptDeviceConfirmationAsync()
            => await prompt.AskDeviceConfirmationAsync().ConfigureAwait(false)
               ?? throw UserCancelled();
        private OperationCanceledException UserCancelled()
        {
            Cancelled = true;
            return new OperationCanceledException();
        }
    }
}
