using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MusicRpc.Utils;
namespace MusicRpc.Ui;
internal sealed class LoginFlow(Control ui, Action changed) : ISteamGuardPrompt
{
    internal enum Step
    {
        Idle,
        Busy,
        Code,
        DeviceChoice,
        WaitingPhone,
        Qr
    }
    public Step Current { get; private set; }
    public string Message { get; private set; } = "";
    public bool MessageIsError { get; private set; }
    public bool CodeIsEmail { get; private set; }
    public string Email { get; private set; } = "";
    public bool CodeWasWrong { get; private set; }
    public string QrUrl { get; private set; } = "";
    private TaskCompletionSource<string?>? _code;
    private TaskCompletionSource<bool?>? _choice;
    private CancellationTokenSource? _cancel;
    public void Start(SteamAccountManager accounts, SteamSessionManager? target, string user, string password,
        bool remember, Action<bool> finished)
    {
        Run(accounts, finished, token => accounts.LoginAsync(target, user, password, remember, this, token));
    }
    public void StartQr(SteamAccountManager accounts, bool remember, Action<bool> finished)
    {
        Run(accounts, finished, token => accounts.LoginQrAsync(remember, ShowQr, token));
    }
    private void Run(SteamAccountManager accounts, Action<bool> finished, Func<CancellationToken, Task<bool>> login)
    {
        if (Current != Step.Idle) return;
        var cancel = new CancellationTokenSource();
        _cancel = cancel;
        Current = Step.Busy;
        Message = "";
        changed();
        Task.Run(async () =>
        {
            var ok = false;
            try
            {
                ok = await login(cancel.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Logger.Event($"Steam：登录出错：{ex.GetType().Name}: {ex.Message}");
            }
            var cancelled = cancel.IsCancellationRequested;
            Post(() =>
            {
                _code = null;
                _choice = null;
                Current = Step.Idle;
                Message = ok ? "" : accounts.LastLoginError ?? "登录失败";
                MessageIsError = !ok && !cancelled;
                cancel.Dispose();
                if (ReferenceEquals(_cancel, cancel)) _cancel = null;
                finished(ok);
            });
        });
    }
    private void ShowQr(string? url)
    {
        Post(() =>
        {
            if (Current is not (Step.Busy or Step.Qr) || _cancel is not { IsCancellationRequested: false }) return;
            QrUrl = url ?? "";
            Current = url is null ? Step.Busy : Step.Qr;
        });
    }
    public void ClearMessage()
    {
        if (Current != Step.Idle) return;
        Message = "";
        MessageIsError = false;
    }
    public void SubmitCode(string code)
    {
        if (Current != Step.Code || string.IsNullOrWhiteSpace(code)) return;
        var pending = _code;
        _code = null;
        Current = Step.Busy;
        changed();
        pending?.TrySetResult(code.Trim());
    }
    public void Choose(bool approveOnPhone)
    {
        if (Current != Step.DeviceChoice) return;
        var pending = _choice;
        _choice = null;
        Current = approveOnPhone ? Step.WaitingPhone : Step.Busy;
        changed();
        pending?.TrySetResult(approveOnPhone);
    }
    public void Cancel()
    {
        if (Current == Step.Idle) return;
        try
        {
            _cancel?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
        var code = _code;
        var choice = _choice;
        _code = null;
        _choice = null;
        Current = Step.Busy;
        changed();
        code?.TrySetResult(null);
        choice?.TrySetResult(null);
    }
    public Task<string?> AskCodeAsync(bool isEmail, string? email, bool previousCodeWasIncorrect)
    {
        var pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var shown = Post(() =>
        {
            _code = pending;
            CodeIsEmail = isEmail;
            Email = email ?? "";
            CodeWasWrong = previousCodeWasIncorrect;
            Current = Step.Code;
        });
        if (!shown) pending.TrySetResult(null);
        return pending.Task;
    }
    public Task<bool?> AskDeviceConfirmationAsync()
    {
        var pending = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var shown = Post(() =>
        {
            _choice = pending;
            Current = Step.DeviceChoice;
        });
        if (!shown) pending.TrySetResult(null);
        return pending.Task;
    }
    private bool Post(Action action)
    {
        try
        {
            if (ui.IsDisposed || !ui.IsHandleCreated) return false;
            ui.BeginInvoke(() =>
            {
                action();
                changed();
            });
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
