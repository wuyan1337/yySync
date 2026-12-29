using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
namespace MusicRpc.Ui;
internal sealed partial class MainForm
{
    private static readonly string[] Digits = ["0", "1", "2", "3", "4", "5"];
    private const string OpenLog = "打开文件夹";
    private RectangleF _clip = new(0, 0, Theme.Width, Theme.Height);
    private bool _collect = true;
    private float _shift;
    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        _paints++;
        try
        {
            var area = e.ClipRectangle;
            var full = area.Contains(ClientRectangle);
            var clip = full
                ? new RectangleF(0, 0, Theme.Width, Theme.Height)
                : new RectangleF(area.X / _scale, area.Y / _scale, area.Width / _scale, area.Height / _scale);
            Render(e.Graphics, clip, full);
            if (full && _motion.Enabled &&
                (_motion.Busy || _ambient.Count > 0 || _inputsHeld))
            {
                _pacer ??= new FramePacer(this, OnFrame);
                _pacer.Request();
            }
        }
        catch (Exception ex)
        {
            ReportOnce($"界面绘制出错：{ex.GetType().Name}: {ex.Message}");
        }
    }
    private void Render(Graphics g, RectangleF clip, bool full)
    {
        _clip = clip;
        _collect = full;
        _shift = 0;
        if (full)
        {
            _zones.Clear();
            _ambient.Clear();
            _motion.Busy = false;
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.ScaleTransform(_scale, _scale);
        DrawShell(g);
        if (Shows(new RectangleF(0, 0, Content.X - 8, Theme.Height))) DrawSidebar(g);
        if (Shows(new RectangleF(Content.X - 4, 0, Theme.Width - Content.X + 4, 52))) DrawHeader(g);
        if (Shows(PageRegion))
        {
            Reveal(g, PageRegion, 0, _motion.Progress(_pageAt, PageSeconds), 10 * _pageDir, false, DrawPage);
        }
        DrawToast(g);
    }
    private void DrawPage(Graphics g)
    {
        switch (_page)
        {
            case PageId.Home:
                DrawHome(g);
                break;
            case PageId.Style:
                DrawStyle(g);
                break;
            case PageId.Account:
                DrawAccount(g);
                break;
            case PageId.Settings:
                DrawSettings(g);
                break;
            default:
                DrawLog(g);
                break;
        }
    }
    private bool Shows(RectangleF rect) => _clip.IntersectsWith(rect);
    private bool Hit(string id, RectangleF rect, Action click)
    {
        if (_collect) _zones.Add(new Zone(id, _shift == 0 ? rect : rect with { Y = rect.Y + _shift }, click));
        return _hot == id;
    }
    private void Ambient(RectangleF rect, bool fast = false)
    {
        if (_collect && _motion.Enabled) _ambient.Add((rect, fast));
    }
    private string K(string prefix, string id)
    {
        if (_keys.TryGetValue((prefix, id), out var key)) return key;
        return _keys[(prefix, id)] = prefix + id;
    }
    private void Reveal(Graphics g, RectangleF region, float radius, float progress, float distance, bool onCard,
        Action<Graphics> draw)
    {
        if (progress >= 1f)
        {
            draw(g);
            return;
        }
        var shown = Motion.Apply(Ease.OutCubic, progress);
        var shift = (1 - shown) * distance;
        var state = g.Save();
        if (radius > 0)
        {
            using var path = Theme.Round(region, radius);
            g.SetClip(path, CombineMode.Intersect);
        }
        else
        {
            g.SetClip(region, CombineMode.Intersect);
        }
        g.TranslateTransform(0, shift);
        _shift += shift;
        draw(g);
        _shift -= shift;
        g.TranslateTransform(0, -shift);
        using (var shell = Theme.ShellBrush(1 - shown))
        {
            g.FillRectangle(shell, region);
        }
        if (onCard)
        {
            using var card = new SolidBrush(Theme.Fade(Theme.CardFill, 1 - shown));
            g.FillRectangle(card, region);
        }
        g.Restore(state);
    }
    private void Staggered(Graphics g, int order, Action<Graphics> draw)
    {
        if (!_motion.Enabled)
        {
            draw(g);
            return;
        }
        var age = (float)(_motion.Now - _pageAt) - order * StaggerSeconds;
        if (age >= PageSeconds)
        {
            draw(g);
            return;
        }
        _motion.Busy = true;
        var shift = (1 - Motion.Apply(Ease.OutCubic, age / PageSeconds)) * 12 * _pageDir;
        g.TranslateTransform(0, shift);
        _shift += shift;
        draw(g);
        _shift -= shift;
        g.TranslateTransform(0, -shift);
    }
    private void DrawShell(Graphics g)
    {
        var width = (int)Math.Round(Theme.Width * _scale);
        var height = (int)Math.Round(Theme.Height * _scale);
        if (_shell is null || _shell.Width != width || _shell.Height != height || _shellRounded != _rounded)
        {
            _shell?.Dispose();
            _shell = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            _shellRounded = _rounded;
            using var paint = Graphics.FromImage(_shell);
            paint.SmoothingMode = SmoothingMode.AntiAlias;
            paint.PixelOffsetMode = PixelOffsetMode.Half;
            paint.ScaleTransform(_scale, _scale);
            var all = new RectangleF(0, 0, Theme.Width, Theme.Height);
            using (var brush = Theme.ShellBrush())
            {
                paint.FillRectangle(brush, all);
            }
            using (var side = new SolidBrush(Theme.Side))
            {
                paint.FillRectangle(side, 0, 0, 128, Theme.Height);
            }
            Theme.StrokeRound(paint, Theme.ShellBorder, all, _rounded ? 8 : 0);
        }
        var state = g.Save();
        g.ScaleTransform(1 / _scale, 1 / _scale);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(_shell, new Rectangle(0, 0, width, height));
        g.Restore(state);
    }
    private void DrawSidebar(Graphics g)
    {
        var logo = new RectangleF(PadL, PadT - 3, 100, 28);
        if (Shows(logo)) Theme.Label(g, "yySync", Theme.Logo, Theme.White, logo);
        if (Shows(new RectangleF(6, 80, 124, PageList.Length * 30 + 8))) DrawNav(g);
        if (Shows(RectangleF.Inflate(StatusChip, 2, 2))) DrawStatus(g);
    }
    private void DrawNav(Graphics g)
    {
        const float top = 84;
        const float step = 30;
        var index = (int)_page;
        var lead = _motion.To("nav-lead", index, 0.22f, Ease.OutQuint);
        var tail = _motion.To("nav-tail", index, 0.38f, Ease.OutCubic);
        var marker = new RectangleF(10, top + Math.Min(lead, tail) * step + 6, 3, Math.Abs(lead - tail) * step + 14);
        Theme.FillRound(g, Theme.Accent, marker, 1.5f);
        for (var i = 0; i < PageList.Length; i++)
        {
            var page = (PageId)i;
            var rect = new RectangleF(PadL, top + i * step, 100, 26);
            var hot = Hit(K("nav", Digits[i]), rect, () => Navigate(page));
            var on = _motion.To(K("nav-on", Digits[i]), _page == page ? 1 : 0, 0.22f);
            var hover = _motion.To(K("hv:nav", Digits[i]), hot ? 1 : 0, 0.12f);
            var color = Theme.Mix(Theme.Mix(Theme.Nav, Theme.NavHover, hover), Theme.White, on);
            var at = rect with { X = rect.X + 3 * on };
            if (on < 0.995f) Theme.Label(g, PageList[i].Nav, Theme.NavFont, Theme.Fade(color, 1 - on), at);
            if (on > 0.005f) Theme.Label(g, PageList[i].Nav, Theme.NavBold, Theme.Fade(color, on), at);
        }
    }
    private (Color Color, string Text, PageId Page) Health()
    {
        switch (_snap.Steam)
        {
            case SteamSessionState.Disabled:
                return (Theme.Gray, "同步已关闭", PageId.Account);
            case SteamSessionState.NotLoggedIn:
                return (Theme.Red, "未登录", PageId.Account);
            case SteamSessionState.Replaced:
                return (Theme.Red, "被顶替", PageId.Account);
            case SteamSessionState.Connecting:
                return (Theme.Amber, "连接中", PageId.Account);
            case SteamSessionState.Reconnecting:
                return (Theme.Amber, "重连中", PageId.Account);
        }
        var down = 0;
        var retrying = false;
        var connecting = false;
        foreach (var row in _snap.Accounts)
        {
            if (!row.Enabled) continue;
            if (row.State is SteamSessionState.NotLoggedIn or SteamSessionState.Replaced) down++;
            else if (row.State == SteamSessionState.Reconnecting) retrying = true;
            else if (row.State == SteamSessionState.Connecting) connecting = true;
        }
        if (down > 0) return (Theme.Red, $"{down} 个账号掉线", PageId.Account);
        if (retrying) return (Theme.Amber, "重连中", PageId.Account);
        if (connecting) return (Theme.Amber, "连接中", PageId.Account);
        foreach (var player in _snap.Players)
        {
            if (player.Error != RpcManager.ErrorCode.None) return (Theme.Amber, "播放器异常", PageId.Home);
        }
        return (Theme.Green, "正常运行中", PageId.Account);
    }
    private void DrawStatus(Graphics g)
    {
        var area = StatusChip;
        var (color, text, page) = Health();
        var hot = Hit("status", area, () => Navigate(page));
        var hover = _motion.To("hv:status", hot ? 1 : 0, 0.12f);
        Theme.Dot(g, color, new PointF(area.X + 14, area.Y + area.Height / 2), 3.5f);
        Theme.Label(g, text, Theme.Small, Theme.Mix(Theme.Nav, Theme.White, hover),
            new RectangleF(area.X + 25, area.Y, area.Width - 26, area.Height));
    }
    private void DrawHeader(Graphics g)
    {
        var arrive = Motion.Apply(Ease.OutCubic, _motion.Progress(_pageAt, PageSeconds));
        Theme.Label(g, PageList[(int)_page].Title, Theme.Title, Theme.Fade(Theme.White, arrive),
            new RectangleF(Content.X, PadT - 3 + (1 - arrive) * 6 * _pageDir, Content.Width - 170, 28));
        var close = new RectangleF(Theme.Width - PadR - 26, PadT - 2, 26, 26);
        var minimise = close with { X = close.X - 30 };
        var overMinimise = _motion.To("hv:minimise",
            Hit("minimise", minimise, () => WindowState = FormWindowState.Minimized) ? 1 : 0, 0.12f);
        var overClose = _motion.To("hv:close", Hit("close", close, Close) ? 1 : 0, 0.12f);
        Theme.FillRound(g, Theme.Alpha(Theme.White, (int)(24 * overMinimise)), minimise, 7);
        Theme.FillRound(g, Theme.Alpha(Theme.Red, (int)(215 * overClose)), close, 7);
        using var pen = new Pen(Theme.Mix(Theme.NavHover, Theme.White, overMinimise), 1.6f)
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round
        };
        g.DrawLine(pen, minimise.X + 8, minimise.Y + 13, minimise.Right - 8, minimise.Y + 13);
        pen.Color = Theme.Mix(Theme.NavHover, Theme.White, overClose);
        g.DrawLine(pen, close.X + 8.5f, close.Y + 8.5f, close.Right - 8.5f, close.Bottom - 8.5f);
        g.DrawLine(pen, close.Right - 8.5f, close.Y + 8.5f, close.X + 8.5f, close.Bottom - 8.5f);
        if (_page != PageId.Log) return;
        var width = PillWidth(g, OpenLog);
        Pill(g, "open-log", new RectangleF(minimise.X - 12 - width, PadT - 2, width, 26), OpenLog, OpenLogFolder);
    }
    private void Pill(Graphics g, string id, RectangleF rect, string text, Action click, bool danger = false)
    {
        var hot = Hit(id, rect, click);
        var hover = _motion.To(K("hv:", id), hot ? 1 : 0, 0.12f);
        var press = _motion.To(K("pr:", id), _pressed == id ? 1 : 0, 0.08f);
        var body = RectangleF.Inflate(rect, -1.5f * press, -1f * press);
        var fill = danger
            ? Theme.Mix(Theme.DangerFill, Theme.DangerFillHover, hover)
            : Theme.Mix(Theme.ButtonFill, Theme.ButtonFillHover, hover);
        var border = danger
            ? Theme.Mix(Theme.DangerBorder, Theme.DangerBorderHover, hover)
            : Theme.Mix(Theme.ButtonBorder, Theme.ButtonBorderHover, hover);
        Theme.Panel(g, body, fill, border, 6);
        Theme.Label(g, text, Theme.Small, Theme.Mix(danger ? Theme.DangerText : Theme.ButtonText, Theme.White, hover),
            body, StringAlignment.Center);
    }
    private static float PillWidth(Graphics g, string text) => Theme.Measure(g, text, Theme.Small) + 24;
    private void Cross(Graphics g, string id, RectangleF rect, Action click)
    {
        var hot = Hit(id, rect, click);
        var hover = _motion.To(K("hv:", id), hot ? 1 : 0, 0.12f);
        Theme.FillRound(g, Theme.Alpha(Theme.White, (int)(20 * hover)), rect, 6);
        using var pen = new Pen(Theme.Mix(Theme.Gray, Theme.RedText, hover), 1.5f)
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round
        };
        var centre = new PointF(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        g.DrawLine(pen, centre.X - 4, centre.Y - 4, centre.X + 4, centre.Y + 4);
        g.DrawLine(pen, centre.X + 4, centre.Y - 4, centre.X - 4, centre.Y + 4);
    }
    private void Toggle(Graphics g, string id, PointF at, bool on, Action toggle)
    {
        var rect = new RectangleF(at.X, at.Y, 36, 20);
        var hot = Hit(id, RectangleF.Inflate(rect, 5, 7), toggle);
        var hover = _motion.To(K("hv:", id), hot ? 1 : 0, 0.12f);
        var press = _motion.To(K("pr:", id), _pressed == id ? 1 : 0, 0.1f);
        var lead = _motion.To(K("sw-lead:", id), on ? 1 : 0, 0.16f, Ease.OutQuint);
        var tail = _motion.To(K("sw:", id), on ? 1 : 0, 0.28f, Ease.OutCubic);
        Theme.FillRound(g, Theme.Mix(Theme.Mix(Theme.SwitchOff, Theme.SwitchOn, tail), Theme.White, hover * 0.1f), rect, 10);
        var left = rect.X + 3 + 16 * Math.Min(lead, tail) - 2 * press * tail;
        var right = rect.X + 17 + 16 * Math.Max(lead, tail) + 2 * press * (1 - tail);
        Theme.FillRound(g, Theme.Mix(Theme.KnobOff, Theme.KnobOn, tail),
            new RectangleF(left, rect.Y + 3, right - left, 14), 7);
    }
    private PointF SwitchAt(float right, float rowTop) => new(right - 36, rowTop + (RowH - 20) / 2);
    private void Segmented(Graphics g, string id, RectangleF rect, string[] options, int selected,
        Action<int> select)
    {
        Theme.FillRound(g, Theme.Well, rect, 7);
        var width = rect.Width / options.Length;
        var at = _motion.To(K("seg:", id), selected, 0.26f, Ease.OutQuint);
        Theme.FillRound(g, Theme.ButtonFillHover,
            new RectangleF(rect.X + at * width + 2, rect.Y + 2, width - 4, rect.Height - 4), 5);
        for (var i = 0; i < options.Length; i++)
        {
            var index = i;
            var part = new RectangleF(rect.X + i * width, rect.Y, width, rect.Height);
            var hot = Hit(K(id, Digits[i]), part, () => select(index));
            var hover = _motion.To(K("hv:" + id, Digits[i]), hot ? 1 : 0, 0.12f);
            var under = 1 - Math.Min(1, Math.Abs(at - i));
            Theme.Label(g, options[i], Theme.Small,
                Theme.Mix(Theme.Mix(Theme.Nav, Theme.NavHover, hover), Theme.White, under), part,
                StringAlignment.Center);
        }
    }
    private static void Row(Graphics g, float x, float y, string name)
    {
        Theme.Label(g, name, Theme.Body, Theme.Soft, new RectangleF(x, y, 260, RowH));
    }
    private static void Divider(Graphics g, float x, float right, float y)
    {
        using var pen = new Pen(Theme.Alpha(Theme.White, 12), 1);
        g.DrawLine(pen, x, y, right, y);
    }
    private void InputFrame(Graphics g, RectangleF frame, InputBox box)
    {
        var focus = _motion.To(K("focus:", box.Name), box.Focused ? 1 : 0, 0.15f);
        Theme.Panel(g, frame, Theme.Well, Theme.Mix(Theme.WellBorder, Theme.WellFocus, focus), 6);
        if (!_inputsHeld) return;
        var bounds = InputBounds(box, frame);
        if (box.Bounds != bounds) box.Bounds = bounds;
        if (box.Snapshot() is not { } shot) return;
        var mode = g.InterpolationMode;
        if (_shift == 0) g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(shot, new RectangleF(bounds.X / _scale, bounds.Y / _scale, bounds.Width / _scale,
            bounds.Height / _scale));
        g.InterpolationMode = mode;
    }
    private void Spinner(Graphics g, PointF centre, float radius, Color color)
    {
        Theme.Ring(g, Theme.Alpha(color, 44), centre, radius, 2);
        using var pen = new Pen(color, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(pen, centre.X - radius, centre.Y - radius, radius * 2, radius * 2, _motion.Phase(0.9f) * 360 - 90,
            100);
        Ambient(new RectangleF(centre.X - radius - 3, centre.Y - radius - 3, radius * 2 + 6, radius * 2 + 6), true);
    }
    private static void Rise(Graphics g, string text, Font font, Color color, RectangleF r, float age, float delay)
    {
        var shown = Motion.Apply(Ease.OutCubic, (age - delay) / 0.3f);
        if (shown <= 0.005f) return;
        Theme.Label(g, text, font, Theme.Fade(color, shown), r with { Y = r.Y + (1 - shown) * 6 });
    }
    private static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:D2}:{time.Seconds:D2}"
            : $"{time.Minutes}:{time.Seconds:D2}";
    }
    private void DrawToast(Graphics g)
    {
        if (_toast.Length == 0) return;
        var age = (float)(_motion.Now - _toastAt);
        if (age >= ToastLife) return;
        var arrive = _motion.Enabled ? Motion.Apply(Ease.OutCubic, age / 0.24f) : 1;
        var leave = _motion.Enabled ? Motion.Apply(Ease.InOutCubic, (ToastLife - age) / 0.3f) : 1;
        var opacity = Math.Min(arrive, leave);
        var right = Theme.Width - PadR - 56 - 12;
        if (_page == PageId.Log) right -= PillWidth(g, OpenLog) + 12;
        var width = Math.Min(right - Content.X - 110, Theme.Measure(g, _toast, Theme.Small) + 28);
        var rect = new RectangleF(right - width, PadT - 2 - (1 - arrive) * 10, width, 26);
        var area = new RectangleF(rect.X - 2, PadT - 14, rect.Width + 4, 40);
        if (!Shows(area)) return;
        Theme.Panel(g, rect, Theme.Fade(Theme.ToastFill, opacity), Theme.Fade(Theme.ButtonBorder, opacity), 6);
        Theme.Label(g, _toast, Theme.Small, Theme.Fade(Theme.ButtonText, opacity), RectangleF.Inflate(rect, -12, 0),
            StringAlignment.Center);
        Ambient(area, true);
    }
}
