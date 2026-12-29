using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading.Tasks;
using System.Windows.Forms;
using MusicRpc.Models;
using MusicRpc.Utils;
namespace MusicRpc.Ui;
internal sealed partial class MainForm : Form
{
    internal enum PageId
    {
        Home,
        Style,
        Account,
        Settings,
        Log
    }
    private enum AccountView
    {
        Disabled,
        List,
        Login,
        Busy,
        Code,
        DeviceChoice,
        WaitingPhone,
        Qr
    }
    private readonly record struct Zone(string Id, RectangleF Rect, Action Click);
    private static readonly (string Nav, string Title)[] PageList =
    [
        ("主页", "正在播放"),
        ("样式", "状态样式"),
        ("账号", "Steam 账号"),
        ("设置", "设置"),
        ("日志", "运行日志")
    ];
    private static readonly PlayerInfo SampleSong = new()
    {
        Identity = "", Title = "稻香", Artists = "周杰伦", Album = "", Cover = "", Url = "",
        Schedule = 150, Duration = 255, Pause = false
    };
    private const float PadL = 20;
    private const float PadT = 18;
    private const float PadR = 18;
    private const float PadB = 18;
    private const float RowH = 42;
    private const float ListRowH = 40;
    private const float ListHead = 44;
    private const int ListRows = 5;
    private const float CoverSide = 124;
    private const float ToastLife = 3.4f;
    private const float PageSeconds = 0.3f;
    private const float StaggerSeconds = 0.05f;
    private const float ViewSeconds = 0.28f;
    private static RectangleF Content => new(138, 62, Theme.Width - 138 - PadR, Theme.Height - 62 - PadB);
    private static RectangleF PageRegion => new(Content.X - 4, 52, Content.Width + 8, Theme.Height - 54);
    private static RectangleF StatusChip => new(10, Theme.Height - PadB - 40, 116, 40);
    private static RectangleF PlayingCard => new(Content.X, Content.Y, Content.Width, 152);
    private static RectangleF SteamCard => new(Content.X, PlayingCard.Bottom + 12, Content.Width, 72);
    private static RectangleF PlayersCard => new(Content.X, SteamCard.Bottom + 12, Content.Width, 68);
    private static RectangleF PreviewCard => new(Content.X, Content.Y, Content.Width, 66);
    private static RectangleF StyleCard => new(Content.X, PreviewCard.Bottom + 12, Content.Width, RowH * 5 + 12);
    private static RectangleF PrefixFrame =>
        new(StyleCard.Right - 14 - 36 - 12 - 176, StyleCard.Y + 6 + RowH * 4 + (RowH - 30) / 2, 176, 30);
    private static RectangleF SyncCard => new(Content.X, Content.Y, Content.Width, 54);
    private static RectangleF AccountCard => new(Content.X, SyncCard.Bottom + 12, Content.Width, 130);
    private static RectangleF UserFrame => new(AccountCard.X + 14, AccountCard.Y + 14, 212, 32);
    private static RectangleF PassFrame => new(UserFrame.Right + 12, UserFrame.Y, 212, 32);
    private static RectangleF CodeFrame => new(AccountCard.X + 14, AccountCard.Y + 70, 180, 32);
    private readonly ConfigData _settings;
    private readonly Timer _timer = new() { Interval = 250 };
    private readonly Timer _saveTimer = new() { Interval = 500 };
    private readonly List<Zone> _zones = [];
    private readonly Motion _motion = new();
    private readonly List<(RectangleF Rect, bool Fast)> _ambient = [];
    private readonly List<(RectangleF Rect, bool Fast)> _ambientNow = [];
    private readonly Dictionary<(string, string), string> _keys = new();
    private readonly LoginFlow _login;
    private readonly InputBox _prefixBox;
    private readonly InputBox _userBox;
    private readonly InputBox _passBox;
    private readonly InputBox _codeBox;
    private FramePacer? _pacer;
    private Font? _inputFont;
    private float _scale;
    private PageId _page = PageId.Home;
    private UiSnapshot _snap = new();
    private string? _hot;
    private string? _pressed;
    private int _pinned = -1;
    private bool _remember = true;
    private bool _autoStart;
    private string _memoryText = "";
    private double _memoryAt = -100;
    private string _toast = "";
    private double _toastAt = -100;
    private bool _adding;
    private SteamSessionManager? _loginTarget;
    private string? _removeArmed;
    private double _removeArmedUntil = -100;
    private int _accountScroll;
    private string _qrUrl = "";
    private bool[][] _qrCells = [];
    private int _logScroll;
    private int _logVersion = -1;
    private string[] _logLines = [];
    private string _coverKey = "";
    private Bitmap? _coverBitmap;
    private Bitmap? _coverOld;
    private bool _coverOldIsTile;
    private double _coverAt = -100;
    private string? _lastError;
    private bool _rounded = true;
    private double _pageAt = -100;
    private int _pageDir = 1;
    private double _viewAt = -100;
    private AccountView _lastView;
    private bool _inputsHeld;
    private double _holdUntil;
    private Control? _focusAfterHold;
    private double _lastSlow;
    private double _lastFast;
    private int _paints;
    private Bitmap? _shell;
    private bool _shellRounded;
    private int _missedPaints;
    private string _songToken = "";
    private string _barSong = "";
    private double _barValue;
    private double _barAt;
    private float _barShown;
    private float _barFrom;
    private double _barJumpAt = -100;
    public MainForm(ConfigData settings)
    {
        _settings = settings;
        _scale = DeviceDpi / 96f;
        _motion.Enabled = settings.UiAnimations;
        _login = new LoginFlow(this, OnLoginChanged);
        Text = "yySync";
        Icon = AppResource.Icon;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        MaximizeBox = false;
        KeyPreview = true;
        BackColor = Theme.ShellBottom;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _prefixBox = MakeInput("prefix", "如：正在听：");
        _prefixBox.MaxLength = 40;
        _prefixBox.TabStop = false;
        _prefixBox.Text = settings.CustomPrefix;
        _userBox = MakeInput("user", "Steam 账号");
        _passBox = MakeInput("pass", "密码（不保存）");
        _passBox.UseSystemPasswordChar = true;
        _codeBox = MakeInput("code", "验证码");
        _codeBox.MaxLength = 12;
        Controls.AddRange([_prefixBox, _userBox, _passBox, _codeBox]);
        _prefixBox.TextChanged += (_, _) =>
        {
            _settings.CustomPrefix = _prefixBox.Text;
            _saveTimer.Stop();
            _saveTimer.Start();
            Invalidate();
        };
        _userBox.KeyDown += (_, e) => OnEnter(e, () => _passBox.Focus());
        _passBox.KeyDown += (_, e) => OnEnter(e, StartLogin);
        _codeBox.KeyDown += (_, e) => OnEnter(e, () => _login.SubmitCode(_codeBox.Text));
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveSettings();
        };
        _timer.Tick += (_, _) => RefreshState();
        _lastView = CurrentAccountView();
        ApplyScale();
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= Native.WsMinimizeBox | Native.WsSysMenu;
            cp.ClassStyle |= Native.CsDropShadow;
            return cp;
        }
    }
    public void ShowPage(PageId? page = null)
    {
        if (page is { } target) Navigate(target);
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }
    private InputBox MakeInput(string name, string placeholder)
    {
        var box = new InputBox
        {
            Name = name,
            AutoSize = false,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Well,
            ForeColor = Theme.Text,
            Hint = placeholder,
            Visible = false
        };
        box.Enter += (_, _) => Invalidate();
        box.Leave += (_, _) => Invalidate();
        return box;
    }
    private static void OnEnter(KeyEventArgs e, Action action)
    {
        if (e.KeyCode != Keys.Enter) return;
        e.Handled = true;
        e.SuppressKeyPress = true;
        action();
    }
    private void ApplyScale()
    {
        ClientSize = new Size((int)Math.Round(Theme.Width * _scale), (int)Math.Round(Theme.Height * _scale));
        var buffer = BufferedGraphicsManager.Current.MaximumBuffer;
        if (buffer.Width <= ClientSize.Width || buffer.Height <= ClientSize.Height)
        {
            BufferedGraphicsManager.Current.MaximumBuffer = new Size(
                Math.Max(buffer.Width, ClientSize.Width + 1), Math.Max(buffer.Height, ClientSize.Height + 1));
        }
        var font = new Font("Microsoft YaHei UI", 13 * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        foreach (var box in new[] { _prefixBox, _userBox, _passBox, _codeBox }) box.Font = font;
        _inputFont?.Dispose();
        _inputFont = font;
        _coverKey = "";
        SyncInputs();
        Invalidate();
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _rounded = Native.RoundCorners(Handle, Theme.ShellBorder);
        var scale = DeviceDpi / 96f;
        if (Math.Abs(scale - _scale) < 0.001f) return;
        _scale = scale;
        ApplyScale();
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        _scale = e.DeviceDpiNew / 96f;
        ApplyScale();
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
        {
            _pageDir = 1;
            _pageAt = _motion.Now;
            HoldInputs();
            RefreshState();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
            _pacer?.Pause();
            ReleaseInputs(true);
        }
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (_saveTimer.Enabled)
        {
            _saveTimer.Stop();
            SaveSettings();
        }
        if (e.CloseReason != CloseReason.UserClosing) return;
        if (_settings.CloseToTray)
        {
            e.Cancel = true;
            Hide();
            Program.ShowMinimizeToTrayNotification();
        }
        else
        {
            Application.Exit();
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pacer?.Stop();
            _timer.Dispose();
            _saveTimer.Dispose();
            _coverBitmap?.Dispose();
            _coverOld?.Dispose();
            _shell?.Dispose();
            _inputFont?.Dispose();
        }
        base.Dispose(disposing);
    }
    private void OnFrame()
    {
        if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized || !_motion.Enabled)
        {
            _pacer?.Pause();
            ReleaseInputs(true);
            return;
        }
        var painted = _paints;
        var asked = false;
        if (_motion.Busy)
        {
            asked = true;
            Repaint(null);
        }
        else if (_ambient.Count > 0)
        {
            var now = _motion.Now;
            var slow = now - _lastSlow >= 0.026;
            var fast = now - _lastFast >= 0.012;
            if (slow) _lastSlow = now;
            if (fast) _lastFast = now;
            _ambientNow.Clear();
            _ambientNow.AddRange(_ambient);
            foreach (var (rect, quick) in _ambientNow)
            {
                if (!(quick ? fast : slow)) continue;
                asked = true;
                Repaint(ToPixels(rect));
            }
        }
        if (asked)
        {
            _missedPaints = _paints == painted ? _missedPaints + 1 : 0;
            if (_missedPaints > 30)
            {
                _missedPaints = 0;
                _motion.Busy = false;
                _ambient.Clear();
            }
        }
        ReleaseInputs(false);
        if (!_motion.Busy && _ambient.Count == 0 && !_inputsHeld) _pacer?.Pause();
    }
    private void Repaint(Rectangle? part)
    {
        if (part is { } rect) Invalidate(rect);
        else Invalidate();
        Update();
    }
    private Rectangle ToPixels(RectangleF r) => Rectangle.FromLTRB(
        (int)Math.Floor(r.Left * _scale) - 1, (int)Math.Floor(r.Top * _scale) - 1,
        (int)Math.Ceiling(r.Right * _scale) + 1, (int)Math.Ceiling(r.Bottom * _scale) + 1);
    private void HoldInputs(float seconds = PageSeconds + StaggerSeconds * 2)
    {
        if (!_motion.Enabled || !Visible) return;
        _inputsHeld = true;
        _holdUntil = Math.Max(_holdUntil, _motion.Now + seconds);
    }
    private void ReleaseInputs(bool now)
    {
        if (!_inputsHeld || (!now && _motion.Now < _holdUntil)) return;
        _inputsHeld = false;
        _holdUntil = 0;
        SyncInputs();
        if (_focusAfterHold is { Visible: true } box) box.Focus();
        _focusAfterHold = null;
        Invalidate();
    }
    private void RefreshState()
    {
        if (WindowState == FormWindowState.Minimized) return;
        try
        {
            Adopt(UiSnapshot.Capture(_settings));
            var shown = ShownIndex();
            UpdateCover(shown >= 0 ? _snap.Players[shown].Info : null);
            if (_page == PageId.Settings && _motion.Now - _memoryAt > 2) ReadMemory();
        }
        catch (Exception ex)
        {
            ReportOnce($"界面刷新出错：{ex.GetType().Name}: {ex.Message}");
        }
        if (_toast.Length > 0 && _motion.Now - _toastAt > ToastLife) _toast = "";
        ReleaseInputs(false);
        SyncInputs();
        Invalidate();
    }
    private void Adopt(UiSnapshot snapshot)
    {
        _snap = snapshot;
        if (_pinned >= 0 && _snap.Players[_pinned].Info is null) _pinned = -1;
        var shown = ShownIndex();
        PlayerInfo? info = shown >= 0 ? _snap.Players[shown].Info : null;
        _songToken = info is { } song ? $"{shown}|{song.Identity}|{song.Title}" : "";
        TrackProgress(info);
    }
    private void TrackProgress(PlayerInfo? info)
    {
        if (info is not { } song)
        {
            _barSong = "";
            return;
        }
        var sameSong = _songToken == _barSong;
        if (sameSong && song.Schedule.Equals(_barValue)) return;
        var shownSeconds = _barShown * song.Duration;
        if (!sameSong || Math.Abs(song.Schedule - shownSeconds) > 1.5)
        {
            _barFrom = _barShown;
            _barJumpAt = _motion.Now;
        }
        _barSong = _songToken;
        _barValue = song.Schedule;
        _barAt = _motion.Now;
    }
    private float BarFraction(PlayerInfo info)
    {
        if (info.Duration <= 0) return _barShown = 0;
        var seconds = info.Schedule;
        if (_motion.Enabled && !info.Pause && _songToken == _barSong)
        {
            seconds = _barValue + Math.Clamp(_motion.Now - _barAt, 0, 1.2);
        }
        var target = (float)Math.Clamp(seconds / info.Duration, 0, 1);
        var glide = _motion.Progress(_barJumpAt, 0.45f);
        if (glide < 1) target = _barFrom + (target - _barFrom) * Motion.Apply(Ease.OutCubic, glide);
        return _barShown = target;
    }
    private void ReportOnce(string message)
    {
        if (_lastError == message) return;
        _lastError = message;
        Logger.Event(message);
    }
    private void Navigate(PageId page)
    {
        if (page != _page)
        {
            _pageDir = page > _page ? 1 : -1;
            _page = page;
            _pageAt = _motion.Now;
            HoldInputs();
        }
        if (page == PageId.Settings)
        {
            _autoStart = Win32Api.AutoStart.Check();
            ReadMemory();
        }
        if (page == PageId.Log) _logScroll = 0;
        SyncInputs();
        Invalidate();
    }
    private void SaveSettings()
    {
        Configurations.Instance.Save();
        Program.GetRpcManager()?.RequestStateRefresh();
    }
    private void Change(Action mutate)
    {
        mutate();
        SaveSettings();
        SyncInputs();
    }
    private void Toast(string text)
    {
        _toast = text;
        _toastAt = _motion.Now;
        Invalidate();
    }
    private int ShownIndex()
    {
        if (_pinned >= 0 && _snap.Players[_pinned].Info is not null) return _pinned;
        return _snap.ActiveIndex;
    }
    private AccountView CurrentAccountView()
    {
        if (!_settings.EnableSteamSync) return AccountView.Disabled;
        return _login.Current switch
        {
            LoginFlow.Step.Busy => AccountView.Busy,
            LoginFlow.Step.Code => AccountView.Code,
            LoginFlow.Step.DeviceChoice => AccountView.DeviceChoice,
            LoginFlow.Step.WaitingPhone => AccountView.WaitingPhone,
            LoginFlow.Step.Qr => AccountView.Qr,
            _ => _adding || _snap.Accounts.Length == 0 ? AccountView.Login : AccountView.List
        };
    }
    private void OnLoginChanged()
    {
        if (Program.GetAccounts() is not null) Adopt(UiSnapshot.Capture(_settings));
        SyncInputs();
        if (_page == PageId.Account && _login.Current == LoginFlow.Step.Code)
        {
            if (_inputsHeld) _focusAfterHold = _codeBox;
            else _codeBox.Focus();
        }
        Invalidate();
    }
    private void StartLogin()
    {
        if (Program.GetAccounts() is not { } accounts) return;
        var user = _userBox.Text.Trim();
        var password = _passBox.Text;
        if (user.Length == 0 || password.Length == 0)
        {
            Toast("请输入账号和密码");
            return;
        }
        _login.Start(accounts, _loginTarget, user, password, _remember, ok =>
        {
            if (ok) EndLogin();
        });
    }
    private void StartQrLogin()
    {
        if (Program.GetAccounts() is not { } accounts) return;
        _login.StartQr(accounts, _remember, ok =>
        {
            if (ok) EndLogin();
        });
    }
    private void BeginLogin(SteamSessionManager? target)
    {
        _adding = true;
        _loginTarget = target;
        _login.ClearMessage();
        _userBox.Text = target?.AccountName ?? "";
        _passBox.Clear();
        SyncInputs();
        var box = target is null ? _userBox : _passBox;
        if (_inputsHeld) _focusAfterHold = box;
        else box.Focus();
        Invalidate();
    }
    private void EndLogin()
    {
        _adding = false;
        _loginTarget = null;
        _userBox.Clear();
        SyncInputs();
        Invalidate();
    }
    private void ToggleSync()
    {
        _settings.EnableSteamSync = !_settings.EnableSteamSync;
        _adding = false;
        _loginTarget = null;
        SaveSettings();
        Program.GetAccounts()?.SetEnabled(_settings.EnableSteamSync);
        RefreshState();
    }
    private void ToggleAccount(SteamSessionManager session)
    {
        Program.GetAccounts()?.SetAccountEnabled(session, !session.Account.Enabled);
        Program.GetRpcManager()?.RequestStateRefresh();
        RefreshState();
    }
    private void RemoveAccount(AccountRow row)
    {
        if (_removeArmed != row.Key || _motion.Now > _removeArmedUntil)
        {
            _removeArmed = row.Key;
            _removeArmedUntil = _motion.Now + 4;
            Invalidate();
            return;
        }
        _removeArmed = null;
        Program.GetAccounts()?.Remove(row.Session);
        RefreshState();
    }
    private void ToggleAutoStart()
    {
        var want = !_autoStart;
        var ok = Win32Api.AutoStart.Set(want);
        _autoStart = Win32Api.AutoStart.Check();
        _settings.AutoStart = _autoStart;
        SaveSettings();
        if (!ok) Toast("设置失败，请以管理员身份运行");
    }
    private void ToggleAnimations()
    {
        _settings.UiAnimations = !_settings.UiAnimations;
        _motion.Enabled = _settings.UiAnimations;
        SaveSettings();
        ReleaseInputs(true);
        Invalidate();
    }
    private void Reconnect()
    {
        Program.GetAccounts()?.Reconnect();
        RefreshState();
    }
    private void ReadMemory()
    {
        _memoryAt = _motion.Now;
        try
        {
            _memoryText = PerformanceMonitor.GetMemoryInfo().GetFormattedWorkingSet();
        }
        catch (Exception)
        {
            _memoryText = "";
        }
    }
    private void CleanCache()
    {
        var before = MemoryPressureMonitor.GetCurrentMemoryUsage();
        ImageCacheManager.ForceCleanupCache();
        var freed = Math.Max(0, before - MemoryPressureMonitor.GetCurrentMemoryUsage());
        ReadMemory();
        Toast($"已清理，释放 {freed / 1048576.0:F1} MB");
    }
    private void OpenLogFolder()
    {
        try
        {
            if (Logger.LogDirectory is { } directory)
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            Toast($"打不开文件夹：{ex.Message}");
        }
    }
    private void UpdateCover(PlayerInfo? info)
    {
        var url = info?.Cover ?? "";
        var id = info?.Identity ?? "";
        var key = url.Length == 0 ? "" : id.Length == 0 ? url : $"{url}_{id}";
        ImageCacheManager.SetActiveKeys(key.Length == 0 ? [] : [key]);
        if (key == _coverKey) return;
        _coverKey = key;
        if (key.Length == 0) ShowCover(null);
        else _ = LoadCoverAsync(key, url);
    }
    private async Task LoadCoverAsync(string key, string url)
    {
        Image? image = null;
        try
        {
            image = await ImageCacheManager.LoadImageAsync(key, url);
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load cover image: {ex.Message}");
        }
        if (key != _coverKey || IsDisposed) return;
        ShowCover(image is null ? null : MakeCover(image));
    }
    private Bitmap? MakeCover(Image image)
    {
        var pixels = Math.Max(1, (int)Math.Round(CoverSide * _scale));
        var rounded = new Bitmap(pixels, pixels, PixelFormat.Format32bppPArgb);
        try
        {
            using var square = new Bitmap(pixels, pixels, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(square))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                var crop = Math.Min(image.Width, image.Height);
                var source = new Rectangle((image.Width - crop) / 2, (image.Height - crop) / 2, crop, crop);
                g.DrawImage(image, new Rectangle(0, 0, pixels, pixels), source, GraphicsUnit.Pixel);
            }
            using (var g = Graphics.FromImage(rounded))
            using (var brush = new TextureBrush(square))
            using (var path = Theme.Round(new RectangleF(0, 0, pixels, pixels), 6 * _scale))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.FillPath(brush, path);
            }
            return rounded;
        }
        catch (Exception)
        {
            rounded.Dispose();
            return null;
        }
    }
    private void ShowCover(Bitmap? cover)
    {
        if (cover is null && _coverBitmap is null) return;
        _coverOld?.Dispose();
        _coverOld = _coverBitmap;
        _coverOldIsTile = _coverBitmap is null;
        _coverBitmap = cover;
        _coverAt = _motion.Now;
        Invalidate();
    }
    private void SyncInputs()
    {
        var view = CurrentAccountView();
        if (view != _lastView)
        {
            _lastView = view;
            if (_page == PageId.Account)
            {
                _viewAt = _motion.Now;
                HoldInputs(ViewSeconds);
            }
        }
        var onLogin = _page == PageId.Account && view == AccountView.Login;
        Place(_prefixBox, PrefixFrame, _page == PageId.Style);
        Place(_userBox, UserFrame, onLogin);
        Place(_passBox, PassFrame, onLogin);
        Place(_codeBox, CodeFrame, _page == PageId.Account && view == AccountView.Code);
        _prefixBox.ReadOnly = !_settings.EnableCustomPrefix;
        _prefixBox.ForeColor = _settings.EnableCustomPrefix ? Theme.Text : Theme.Gray;
        if (view == AccountView.List && _passBox.TextLength > 0) _passBox.Clear();
        if (view != AccountView.Code && _codeBox.TextLength > 0) _codeBox.Clear();
    }
    private Rectangle InputBounds(InputBox box, RectangleF frame)
    {
        var line = box.PreferredHeight;
        return new Rectangle(
            (int)Math.Round((frame.X + 10) * _scale),
            (int)Math.Round(frame.Y * _scale + (frame.Height * _scale - line) / 2),
            (int)Math.Round((frame.Width - 20) * _scale),
            line + (int)Math.Ceiling(4 * _scale));
    }
    private void Place(InputBox box, RectangleF frame, bool wanted)
    {
        if (wanted)
        {
            var bounds = InputBounds(box, frame);
            if (box.Bounds != bounds) box.Bounds = bounds;
        }
        box.Visible = wanted && !_inputsHeld;
    }
    private PointF ToLogical(Point point) => new(point.X / _scale, point.Y / _scale);
    private Zone? ZoneAt(PointF point)
    {
        for (var i = _zones.Count - 1; i >= 0; i--)
        {
            if (_zones[i].Rect.Contains(point)) return _zones[i];
        }
        return null;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var id = ZoneAt(ToLogical(e.Location))?.Id;
        if (id == _hot) return;
        _hot = id;
        Cursor = id is null ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hot is null) return;
        _hot = null;
        Cursor = Cursors.Default;
        Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Native.SetFocus(Handle);
        if (ZoneAt(ToLogical(e.Location)) is { } zone)
        {
            _pressed = zone.Id;
            Invalidate();
            return;
        }
        Native.ReleaseCapture();
        Native.SendMessage(Handle, Native.WmNcLButtonDown, Native.HtCaption, 0);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        var pressed = _pressed;
        _pressed = null;
        if (pressed is not null && ZoneAt(ToLogical(e.Location)) is { } zone && zone.Id == pressed)
        {
            zone.Click();
        }
        Invalidate();
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_page == PageId.Log) _logScroll = Math.Max(0, _logScroll + Math.Sign(e.Delta) * 3);
        else if (_page == PageId.Account) _accountScroll = Math.Max(0, _accountScroll - Math.Sign(e.Delta));
        else return;
        Invalidate();
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e is not { Control: true, KeyCode: Keys.R }) return;
        e.Handled = true;
        e.SuppressKeyPress = true;
        CleanCache();
    }
}
