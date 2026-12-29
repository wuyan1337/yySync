using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using MusicRpc.Models;
namespace MusicRpc.Ui;
internal sealed partial class MainForm
{
    private static readonly string[] PlayerIds = ["player0", "player1", "player2"];
    private static readonly string[] PriorityOptions = ["歌手名", "进度"];
    private const float QrTile = 144;
    private void DrawHome(Graphics g)
    {
        if (Shows(PlayingCard)) Staggered(g, 0, DrawNowPlaying);
        if (Shows(SteamCard)) Staggered(g, 1, DrawSteam);
        if (Shows(PlayersCard)) Staggered(g, 2, DrawPlayers);
    }
    private void DrawNowPlaying(Graphics g)
    {
        var card = PlayingCard;
        Theme.Card(g, card);
        var shown = ShownIndex();
        var has = shown >= 0 && _snap.Players[shown].Info is not null;
        var swap = _motion.Since("playing-kind", has ? 1 : 0, null, 0.3f) / 0.3f;
        Reveal(g, RectangleF.Inflate(card, -1.5f, -1.5f), 6.5f, swap, 8, true, has ? DrawSong : DrawNoSong);
    }
    private void DrawNoSong(Graphics g)
    {
        var card = PlayingCard;
        var cover = new RectangleF(card.X + 14, card.Y + 14, CoverSide, CoverSide);
        Theme.NoteTile(g, cover, 6);
        Theme.Label(g, "暂无播放", Theme.Big, Theme.White, new RectangleF(cover.Right + 16, card.Y, 200, card.Height));
    }
    private void DrawSong(Graphics g)
    {
        var card = PlayingCard;
        var shown = ShownIndex();
        if (shown < 0 || _snap.Players[shown].Info is not { } info) return;
        var player = _snap.Players[shown];
        var cover = new RectangleF(card.X + 14, card.Y + 14, CoverSide, CoverSide);
        var x = cover.Right + 16;
        var right = card.Right - 14;
        var width = right - x;
        if (Shows(cover)) DrawCover(g, cover);
        if (Shows(new RectangleF(x, card.Y + 14, width, 74)))
        {
            var age = _motion.Since("song", 0, _songToken, 0.46f);
            var tagWidth = Theme.Measure(g, player.Name, Theme.Tiny);
            var tag = new RectangleF(right - tagWidth, card.Y + 21, tagWidth, 18);
            Theme.Label(g, player.Name, Theme.Tiny, Theme.Dim, tag);
            Rise(g, string.IsNullOrEmpty(info.Title) ? "未知歌曲" : info.Title, Theme.Big, Theme.White,
                new RectangleF(x, card.Y + 18, width - tagWidth - 10, 24), age, 0);
            Rise(g, info.Artists, Theme.Small, Theme.NavHover, new RectangleF(x, card.Y + 48, width, 18), age, 0.05f);
            Rise(g, info.Album, Theme.Tiny, Theme.Dim, new RectangleF(x, card.Y + 69, width, 16), age, 0.1f);
        }
        var playing = _motion.To("playing", info.Pause ? 0 : 1, 0.35f);
        var bar = new RectangleF(x, card.Y + 110, width, 4);
        Theme.FillRound(g, Theme.Track, bar, 2);
        var fraction = BarFraction(info);
        if (fraction > 0)
        {
            Theme.FillRound(g, Theme.Mix(Theme.Gray, Theme.Accent, playing),
                bar with { Width = Math.Max(4, bar.Width * fraction) }, 2);
        }
        Theme.Label(g, info.Pause ? "已暂停" : "播放中", Theme.Tiny, Theme.Dim, new RectangleF(x, card.Y + 122, 120, 16));
        Theme.Label(g, $"{Clock(info.Schedule)} / {Clock(info.Duration)}", Theme.Tiny, Theme.Dim,
            new RectangleF(x, card.Y + 122, width, 16), StringAlignment.Far);
        if (!info.Pause) Ambient(new RectangleF(x - 9, card.Y + 100, width + 18, 42));
    }
    private void DrawCover(Graphics g, RectangleF r)
    {
        var fade = _motion.Progress(_coverAt, 0.4f);
        if (_coverBitmap is { } cover) g.DrawImage(cover, r);
        else Theme.NoteTile(g, r, 6);
        if (fade < 1)
        {
            var left = 1 - Motion.Apply(Ease.InOutCubic, fade);
            if (_coverOld is { } old) Theme.Image(g, old, r, left);
            else if (_coverOldIsTile) Theme.NoteTile(g, r, 6, left);
        }
        else if (_coverOld is not null)
        {
            _coverOld.Dispose();
            _coverOld = null;
        }
        if (_coverBitmap is not null || _coverOld is not null) Theme.StrokeRound(g, Theme.CardBorder, r, 6);
    }
    private void DrawSteam(Graphics g)
    {
        var card = SteamCard;
        Theme.Card(g, card);
        var kind = (int)_snap.Steam * 2 + (_snap.FriendText.Length > 0 ? 1 : 0);
        var swap = _motion.Since("steam-kind", kind, null, 0.26f) / 0.26f;
        Reveal(g, RectangleF.Inflate(card, -1.5f, -1.5f), 6.5f, swap, 6, true, DrawSteamBody);
    }
    private void DrawSteamBody(Graphics g)
    {
        var card = SteamCard;
        var x = card.X + 14;
        var right = card.Right - 14;
        string text;
        Color color;
        string? action = null;
        Action run = () => Navigate(PageId.Account);
        switch (_snap.Steam)
        {
            case SteamSessionState.LoggedOn:
                text = _snap.FriendText.Length > 0 ? _snap.FriendText : "未在播放";
                color = _snap.FriendText.Length > 0 ? Theme.White : Theme.Dim;
                break;
            case SteamSessionState.NotLoggedIn:
                text = _snap.SteamText;
                color = Theme.RedText;
                action = "去登录";
                break;
            case SteamSessionState.Connecting:
                text = _snap.SteamText;
                color = Theme.AmberText;
                break;
            case SteamSessionState.Reconnecting:
                text = _snap.SteamText;
                color = Theme.AmberText;
                action = "立即重连";
                run = Reconnect;
                break;
            case SteamSessionState.Replaced:
                text = _snap.SteamText;
                color = Theme.RedText;
                action = "立即重连";
                run = Reconnect;
                break;
            default:
                text = "同步已关闭";
                color = Theme.Dim;
                action = "去开启";
                break;
        }
        if (action is not null)
        {
            var width = PillWidth(g, action);
            var button = new RectangleF(right - width, card.Y + (card.Height - 28) / 2, width, 28);
            Pill(g, "steam-action", button, action, run);
            right = button.X - 12;
        }
        var title = _snap.Accounts.Length > 1 ? $"Steam 状态 · {_snap.Online}/{_snap.Active} 在线" : "Steam 状态";
        Theme.Label(g, title, Theme.Tiny, Theme.Dim, new RectangleF(x, card.Y + 13, right - x, 16));
        Theme.Label(g, text, Theme.Body, color, new RectangleF(x, card.Y + 34, right - x, 22));
    }
    private void DrawPlayers(Graphics g)
    {
        var card = PlayersCard;
        Theme.Card(g, card);
        var width = card.Width / 3;
        var shown = ShownIndex();
        for (var i = 0; i < 3; i++)
        {
            var player = _snap.Players[i];
            var column = new RectangleF(card.X + i * width, card.Y, width, card.Height);
            string state;
            Color color;
            if (player.Info is { } info)
            {
                state = info.Pause ? "已暂停" : "播放中";
                color = Theme.White;
                var index = i;
                var hot = Hit(PlayerIds[i], column, () =>
                {
                    _pinned = _pinned == index ? -1 : index;
                    RefreshState();
                });
                var hover = _motion.To(K("hv:", PlayerIds[i]), hot ? 1 : 0, 0.14f);
                Theme.FillRound(g, Theme.Alpha(Theme.White, (int)(14 * hover)), RectangleF.Inflate(column, -5, -5), 9);
            }
            else if (player.Error != RpcManager.ErrorCode.None)
            {
                state = player.Error switch
                {
                    RpcManager.ErrorCode.PermissionDenied => "需要管理员运行",
                    RpcManager.ErrorCode.DllNotFound => "缺少组件",
                    RpcManager.ErrorCode.VersionNotSupported => "版本不支持",
                    _ => "未开启开放 API"
                };
                color = Theme.AmberText;
            }
            else
            {
                state = player.Attached ? "未播放" : "未运行";
                color = player.Attached ? Theme.NavHover : Theme.Gray;
            }
            var fresh = Motion.Apply(Ease.OutCubic, _motion.Since(K("state:", PlayerIds[i]), 0, state, 0.26f) / 0.26f);
            Theme.Label(g, state, Theme.Num, Theme.Fade(color, fresh),
                new RectangleF(column.X + 14, column.Y + 12 + (1 - fresh) * 4, width - 20, 22));
            var synced = i == _snap.ActiveIndex && _snap.Steam == SteamSessionState.LoggedOn;
            Theme.Label(g, synced ? player.Name + " · 同步中" : player.Name, Theme.Tiny,
                i == shown ? Theme.NavHover : Theme.Dim, new RectangleF(column.X + 14, column.Y + 41, width - 20, 16));
        }
    }
    private void DrawStyle(Graphics g)
    {
        Staggered(g, 0, DrawStylePreview);
        Staggered(g, 1, DrawStyleOptions);
    }
    private void DrawStylePreview(Graphics g)
    {
        var card = PreviewCard;
        Theme.Card(g, card);
        var live = _snap.ActiveIndex >= 0 && _snap.Players[_snap.ActiveIndex].Info is not null;
        Theme.Label(g, live ? "预览" : "预览（示例）", Theme.Tiny, Theme.Dim,
            new RectangleF(card.X + 14, card.Y + 11, card.Width - 28, 16));
        var song = live ? _snap.Players[_snap.ActiveIndex].Info!.Value : SampleSong;
        Theme.Label(g, SteamStatusManager.GetStatusPreview(song, "yySync", _settings), Theme.Body, Theme.White,
            new RectangleF(card.X + 14, card.Y + 31, card.Width - 28, 22));
    }
    private void DrawStyleOptions(Graphics g)
    {
        var card = StyleCard;
        Theme.Card(g, card);
        var x = card.X + 14;
        var right = card.Right - 14;
        var y = card.Y + 6;
        Row(g, x, y, "显示歌手名");
        Toggle(g, "artist", SwitchAt(right, y), _settings.ShowArtistName,
            () => Change(() => _settings.ShowArtistName = !_settings.ShowArtistName));
        y += RowH;
        Divider(g, x, right, y);
        Row(g, x, y, "显示进度条");
        Toggle(g, "progress", SwitchAt(right, y), _settings.ShowProgressBar,
            () => Change(() => _settings.ShowProgressBar = !_settings.ShowProgressBar));
        y += RowH;
        Divider(g, x, right, y);
        Row(g, x, y, "显示播放时间");
        Toggle(g, "time", SwitchAt(right, y), _settings.ShowPlayTime,
            () => Change(() => _settings.ShowPlayTime = !_settings.ShowPlayTime));
        y += RowH;
        Divider(g, x, right, y);
        Row(g, x, y, "太长时优先保留");
        Segmented(g, "priority", new RectangleF(right - 148, y + (RowH - 28) / 2, 148, 28), PriorityOptions,
            _settings.StatusPriority == SteamStatusPriority.Artist ? 0 : 1,
            i => Change(() => _settings.StatusPriority =
                i == 0 ? SteamStatusPriority.Artist : SteamStatusPriority.ProgressBar));
        y += RowH;
        Divider(g, x, right, y);
        Row(g, x, y, "自定义前缀");
        InputFrame(g, PrefixFrame, _prefixBox);
        Toggle(g, "prefix", SwitchAt(right, y), _settings.EnableCustomPrefix,
            () => Change(() => _settings.EnableCustomPrefix = !_settings.EnableCustomPrefix));
    }
    private void DrawAccount(Graphics g)
    {
        Staggered(g, 0, DrawSyncCard);
        Staggered(g, 1, DrawAccountCard);
    }
    private void DrawSyncCard(Graphics g)
    {
        var card = SyncCard;
        Theme.Card(g, card);
        Theme.Label(g, "Steam 同步", Theme.Body, Theme.Soft, new RectangleF(card.X + 14, card.Y, 260, card.Height));
        Toggle(g, "sync", new PointF(card.Right - 14 - 36, card.Y + (card.Height - 20) / 2), _settings.EnableSteamSync,
            ToggleSync);
    }
    private string LoginMessage(out Color color)
    {
        color = _login.MessageIsError ? Theme.RedText : Theme.Nav;
        if (_login.Message.Length > 0) return _login.Message;
        if (_loginTarget is not { State: SteamSessionState.NotLoggedIn, LastError: { } error }) return "";
        color = Theme.AmberText;
        return error;
    }
    private float AccountHeight(AccountView view) => view switch
    {
        AccountView.Disabled => 0,
        AccountView.List => ListHead + Math.Min(_snap.Accounts.Length, ListRows) * ListRowH + 6,
        AccountView.Login => LoginMessage(out _).Length > 0 ? 130 : 104,
        AccountView.Code => 116,
        AccountView.DeviceChoice => 94,
        AccountView.Qr => QrTile + 28,
        _ => 72
    };
    private void DrawAccountCard(Graphics g)
    {
        var view = CurrentAccountView();
        var height = _motion.To("account-height", AccountHeight(view), 0.32f, Ease.OutQuint);
        var there = _motion.To("account-there", view == AccountView.Disabled ? 0 : 1, 0.22f);
        if (there <= 0.01f || height < 6) return;
        var card = AccountCard with { Height = height };
        Theme.Panel(g, card, Theme.Fade(Theme.CardFill, there), Theme.Fade(Theme.CardBorder, there), 8);
        Reveal(g, RectangleF.Inflate(card, -1.5f, -1.5f), 6.5f, _motion.Progress(_viewAt, ViewSeconds), 8, true,
            DrawAccountBody);
    }
    private void DrawAccountBody(Graphics g)
    {
        var card = AccountCard;
        var x = card.X + 14;
        var right = card.Right - 14;
        var width = right - x;
        switch (CurrentAccountView())
        {
            case AccountView.List:
                DrawAccountList(g, card);
                break;
            case AccountView.Login:
                DrawLoginForm(g, card);
                break;
            case AccountView.Busy:
                DrawWaiting(g, card, "正在登录…");
                break;
            case AccountView.WaitingPhone:
                DrawWaiting(g, card, "等待手机确认");
                break;
            case AccountView.Qr:
                DrawQr(g, card);
                break;
            case AccountView.Code:
                var hint = !_login.CodeIsEmail ? "见手机 Steam 令牌"
                    : _login.Email.Length > 0 ? $"已发到 {_login.Email}" : "已发到邮箱";
                Theme.Label(g, "输入验证码", Theme.Big, Theme.White, new RectangleF(x, card.Y + 13, width, 24));
                Theme.Label(g, _login.CodeWasWrong ? "验证码不对，请重输" : hint, Theme.Small,
                    _login.CodeWasWrong ? Theme.RedText : Theme.Dim, new RectangleF(x, card.Y + 41, width, 18));
                InputFrame(g, CodeFrame, _codeBox);
                Pill(g, "code-ok", new RectangleF(CodeFrame.Right + 12, CodeFrame.Y + 1, 64, 30), "确定",
                    () => _login.SubmitCode(_codeBox.Text));
                Pill(g, "cancel", new RectangleF(CodeFrame.Right + 84, CodeFrame.Y + 1, 64, 30), "取消",
                    _login.Cancel);
                break;
            case AccountView.DeviceChoice:
                Theme.Label(g, "手机令牌验证", Theme.Big, Theme.White, new RectangleF(x, card.Y + 13, width, 24));
                var approve = PillWidth(g, "在手机上确认");
                var typeCode = PillWidth(g, "输入验证码");
                Pill(g, "approve", new RectangleF(x, card.Y + 50, approve, 30), "在手机上确认",
                    () => _login.Choose(true));
                Pill(g, "type-code", new RectangleF(x + approve + 8, card.Y + 50, typeCode, 30), "输入验证码",
                    () => _login.Choose(false));
                Pill(g, "cancel", new RectangleF(x + approve + typeCode + 16, card.Y + 50, 64, 30), "取消",
                    _login.Cancel);
                break;
        }
    }
    private void DrawWaiting(Graphics g, RectangleF card, string text)
    {
        const float height = 72;
        Spinner(g, new PointF(card.X + 25, card.Y + height / 2), 8, Theme.Accent);
        Theme.Label(g, text, Theme.Big, Theme.White, new RectangleF(card.X + 46, card.Y, 260, height));
        Pill(g, "cancel", new RectangleF(card.Right - 14 - 64, card.Y + (height - 30) / 2, 64, 30), "取消",
            _login.Cancel);
    }
    private void DrawQr(Graphics g, RectangleF card)
    {
        var tile = new RectangleF(card.X + 14, card.Y + 14, QrTile, QrTile);
        Theme.FillRound(g, Color.White, tile, 6);
        if (_qrUrl != _login.QrUrl)
        {
            _qrUrl = _login.QrUrl;
            _qrCells = QrCells.Build(_qrUrl);
        }
        var cells = _qrCells;
        if (cells.Length > 0)
        {
            var cell = (float)Math.Floor((tile.Width - 16) * _scale / cells.Length);
            var left = (float)Math.Round(tile.X * _scale + (tile.Width * _scale - cell * cells.Length) / 2);
            var top = (float)Math.Round(tile.Y * _scale + (tile.Height * _scale - cell * cells.Length) / 2);
            var smoothing = g.SmoothingMode;
            if (_shift == 0) g.SmoothingMode = SmoothingMode.None;
            for (var row = 0; row < cells.Length; row++)
            {
                var line = cells[row];
                for (var start = 0; start < line.Length; start++)
                {
                    if (!line[start]) continue;
                    var end = start;
                    while (end + 1 < line.Length && line[end + 1]) end++;
                    g.FillRectangle(Brushes.Black, (left + start * cell) / _scale, (top + row * cell) / _scale,
                        (end - start + 1) * cell / _scale, cell / _scale);
                    start = end;
                }
            }
            g.SmoothingMode = smoothing;
        }
        var x = tile.Right + 18;
        Theme.Label(g, "用 Steam 手机 App 扫码", Theme.Big, Theme.White,
            new RectangleF(x, card.Y + 13, card.Right - 14 - x, 24));
        Theme.Label(g, "手机上若询问，选 Steam 客户端 (Steam Client)", Theme.Small, Theme.Dim,
            new RectangleF(x, card.Y + 39, card.Right - 14 - x, 18));
        Pill(g, "cancel", new RectangleF(x, card.Y + 68, 64, 30), "取消", _login.Cancel);
    }
    private void DrawAccountList(Graphics g, RectangleF card)
    {
        var x = card.X + 14;
        var right = card.Right - 14;
        var rows = _snap.Accounts;
        Theme.Label(g, $"{rows.Length} 个账号 · {_snap.Online} 在线", Theme.Small, Theme.Dim,
            new RectangleF(x, card.Y, 240, ListHead));
        var add = PillWidth(g, "添加账号");
        Pill(g, "account-add", new RectangleF(right - add, card.Y + (ListHead - 28) / 2, add, 28), "添加账号",
            () => BeginLogin(null));
        var shown = Math.Min(rows.Length, ListRows);
        var most = rows.Length - shown;
        var area = new RectangleF(card.X + 2, card.Y + ListHead, card.Width - 4, shown * ListRowH);
        _accountScroll = Math.Clamp(_accountScroll, 0, most);
        var scroll = _motion.To("account-scroll", _accountScroll, 0.24f, Ease.OutQuint);
        if (most > 0) right -= 8;
        var state = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        var collect = _collect;
        for (var i = 0; i < rows.Length; i++)
        {
            var y = area.Y + (i - scroll) * ListRowH;
            if (y + ListRowH <= area.Y || y >= area.Bottom) continue;
            _collect = collect && y > area.Y - 1 && y + ListRowH < area.Bottom + 1;
            DrawAccountRow(g, rows[i], x, right, y);
        }
        _collect = collect;
        g.Restore(state);
        if (most <= 0) return;
        var handle = Math.Max(20, area.Height * shown / rows.Length);
        Theme.FillRound(g, Theme.ScrollHandle,
            new RectangleF(card.Right - 9, area.Y + (area.Height - handle) * scroll / most, 4, handle), 2);
    }
    private void DrawAccountRow(Graphics g, AccountRow row, float x, float right, float y)
    {
        Divider(g, x, right, y);
        var session = row.Session;
        var edge = right;
        var removeId = K("account-remove:", row.Key);
        if (_removeArmed == row.Key && _motion.Now <= _removeArmedUntil)
        {
            var width = PillWidth(g, "确认移除");
            Pill(g, removeId, new RectangleF(edge - width, y + (ListRowH - 28) / 2, width, 28), "确认移除",
                () => RemoveAccount(row), true);
            edge -= width + 10;
        }
        else
        {
            Cross(g, removeId, new RectangleF(edge - 22, y + (ListRowH - 22) / 2, 22, 22), () => RemoveAccount(row));
            edge -= 22 + 8;
        }
        Toggle(g, K("account-on:", row.Key), new PointF(edge - 36, y + (ListRowH - 20) / 2), row.Enabled,
            () => ToggleAccount(session));
        edge -= 36 + 12;
        var action = row.State switch
        {
            SteamSessionState.NotLoggedIn => "登录",
            SteamSessionState.Reconnecting or SteamSessionState.Replaced => "立即重连",
            _ => null
        };
        if (action is not null)
        {
            var width = PillWidth(g, action);
            Pill(g, K("account-act:", row.Key), new RectangleF(edge - width, y + (ListRowH - 28) / 2, width, 28),
                action, () =>
                {
                    if (row.State == SteamSessionState.NotLoggedIn)
                    {
                        BeginLogin(session);
                        return;
                    }
                    session.Reconnect();
                    RefreshState();
                });
            edge -= width + 12;
        }
        var dot = row.State switch
        {
            SteamSessionState.LoggedOn => row.Blocked ? Theme.Amber : Theme.Green,
            SteamSessionState.Connecting or SteamSessionState.Reconnecting => Theme.Amber,
            SteamSessionState.Disabled => Theme.Gray,
            _ => Theme.Red
        };
        var color = row.State switch
        {
            SteamSessionState.LoggedOn => row.Blocked ? Theme.AmberText : Theme.Dim,
            SteamSessionState.Connecting or SteamSessionState.Reconnecting => Theme.AmberText,
            SteamSessionState.Disabled => Theme.Gray,
            _ => Theme.RedText
        };
        Theme.Dot(g, dot, new PointF(x + 4, y + ListRowH / 2), 3.5f);
        var left = x + 16;
        var name = Math.Min(Theme.Measure(g, row.Name, Theme.Body), Math.Min(150, edge - left));
        Theme.Label(g, row.Name, Theme.Body, row.Enabled ? Theme.White : Theme.Dim,
            new RectangleF(left, y, name, ListRowH));
        left += name + 10;
        Theme.Label(g, row.Text, Theme.Small, color, new RectangleF(left, y, edge - left, ListRowH));
    }
    private void DrawLoginForm(Graphics g, RectangleF card)
    {
        var x = card.X + 14;
        InputFrame(g, UserFrame, _userBox);
        InputFrame(g, PassFrame, _passBox);
        var y = UserFrame.Bottom + 14;
        Toggle(g, "remember", new PointF(x, y + 5), _remember, () => _remember = !_remember);
        Theme.Label(g, "记住登录", Theme.Body, Theme.Soft, new RectangleF(x + 46, y, 120, 30));
        var left = card.Right - 14 - 84;
        Pill(g, "login", new RectangleF(left, y, 84, 30), "登录", StartLogin);
        if (_snap.Accounts.Length > 0)
        {
            left -= 8 + 64;
            Pill(g, "login-back", new RectangleF(left, y, 64, 30), "返回", EndLogin);
        }
        var scan = PillWidth(g, "扫码登录");
        Pill(g, "login-qr", new RectangleF(left - 8 - scan, y, scan, 30), "扫码登录", StartQrLogin);
        var message = LoginMessage(out var color);
        Theme.Label(g, message, Theme.Small, color, new RectangleF(x, y + 38, card.Width - 28, 18));
    }
    private void DrawSettings(Graphics g)
    {
        Staggered(g, 0, DrawSettingsCard);
    }
    private void DrawSettingsCard(Graphics g)
    {
        var card = new RectangleF(Content.X, Content.Y, Content.Width, RowH * 5 + 12);
        Theme.Card(g, card);
        var x = card.X + 14;
        var right = card.Right - 14;
        var y = card.Y + 6;
        Row(g, x, y, "开机自启");
        Toggle(g, "autostart", SwitchAt(right, y), _autoStart, ToggleAutoStart);
        y += RowH;
        Divider(g, x, right, y);
        Row(g, x, y, "关闭时隐藏到托盘");
        Toggle(g, "close-tray", SwitchAt(right, y), _settings.CloseToTray,
            () => Change(() => _settings.CloseToTray = !_settings.CloseToTray));
        y += RowH;
        Divider(g, x, right, y);
        Row(g, x, y, "启动时隐藏到托盘");
        Toggle(g, "start-tray", SwitchAt(right, y), _settings.StartInTray,
            () => Change(() => _settings.StartInTray = !_settings.StartInTray));
        y += RowH;
        Divider(g, x, right, y);
        Row(g, x, y, "界面动画");
        Toggle(g, "animations", SwitchAt(right, y), _settings.UiAnimations, ToggleAnimations);
        y += RowH;
        Divider(g, x, right, y);
        Row(g, x, y, "内存占用");
        var clean = PillWidth(g, "清理缓存");
        Pill(g, "clean", new RectangleF(right - clean, y + (RowH - 28) / 2, clean, 28), "清理缓存", CleanCache);
        Theme.Label(g, _memoryText, Theme.Small, Theme.Dim, new RectangleF(x, y, right - clean - 12 - x, RowH),
            StringAlignment.Far);
        var version = Application.ProductVersion;
        var plus = version.IndexOf('+');
        if (plus > 0) version = version[..plus];
        Theme.Label(g, $"yySync {version}", Theme.Tiny, Theme.Gray,
            new RectangleF(Content.X + 2, card.Bottom + 10, Content.Width, 16));
    }
    private void DrawLog(Graphics g)
    {
        var card = Content;
        Theme.Card(g, card);
        if (_logVersion != Utils.Logger.EventVersion)
        {
            _logVersion = Utils.Logger.EventVersion;
            _logLines = Utils.Logger.RecentEvents();
        }
        const float lineHeight = 18;
        var area = new RectangleF(card.X + 14, card.Y + 14, card.Width - 36, 16 * lineHeight);
        if (_logLines.Length == 0)
        {
            Theme.Label(g, "暂无记录", Theme.Small, Theme.Gray, area with { Height = 24 });
            return;
        }
        var fits = area.Height / lineHeight;
        var most = Math.Max(0, (int)Math.Ceiling(_logLines.Length - fits));
        _logScroll = Math.Clamp(_logScroll, 0, most);
        var scroll = _motion.To("log-scroll", _logScroll, 0.24f, Ease.OutQuint);
        var count = _motion.To("log-count", _logLines.Length, 0.24f, Ease.OutQuint);
        var state = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        for (var i = _logLines.Length - 1; i >= 0; i--)
        {
            var y = area.Bottom - (count - i - scroll) * lineHeight;
            if (y >= area.Bottom) continue;
            if (y + lineHeight <= area.Y) break;
            Theme.Label(g, _logLines[i], Theme.Tiny, Theme.LogText, new RectangleF(area.X, y, area.Width, lineHeight));
        }
        g.Restore(state);
        if (_logLines.Length <= fits) return;
        var handle = Math.Max(20, area.Height * fits / _logLines.Length);
        var top = area.Y + (area.Height - handle) * (1 - scroll / Math.Max(1, _logLines.Length - fits));
        Theme.FillRound(g, Theme.ScrollHandle,
            new RectangleF(area.Right + 4, Math.Clamp(top, area.Y, area.Bottom - handle), 5, handle), 2.5f);
    }
}
