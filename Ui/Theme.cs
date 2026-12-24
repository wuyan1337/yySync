using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
namespace MusicRpc.Ui;
internal static class Theme
{
    public const float Width = 620;
    public const float Height = 396;
    public static readonly Color ShellTop = Hex(0x1b1b1d);
    public static readonly Color ShellBottom = Hex(0x1b1b1d);
    public static readonly Color ShellBorder = Hex(0x2e2e31);
    public static readonly Color Side = Hex(0x161618);
    public static readonly Color White = Color.White;
    public static readonly Color Text = Hex(0xececee);
    public static readonly Color Soft = Hex(0xdcdcdf);
    public static readonly Color Dim = Hex(0x8e8e93);
    public static readonly Color Nav = Hex(0x9a9a9f);
    public static readonly Color NavHover = Hex(0xd2d2d6);
    public static readonly Color LogText = Hex(0xa9a9ae);
    public static readonly Color CardFill = Hex(0x252528);
    public static readonly Color CardBorder = Hex(0x252528);
    public static readonly Color Accent = Hex(0xe6e6e8);
    public static readonly Color ButtonFill = Hex(0x343438);
    public static readonly Color ButtonFillHover = Hex(0x424247);
    public static readonly Color ButtonBorder = Hex(0x343438);
    public static readonly Color ButtonBorderHover = Hex(0x424247);
    public static readonly Color ButtonText = Hex(0xececee);
    public static readonly Color DangerFill = Hex(0x343438);
    public static readonly Color DangerFillHover = Hex(0x4a2e30);
    public static readonly Color DangerBorder = Hex(0x343438);
    public static readonly Color DangerBorderHover = Hex(0x4a2e30);
    public static readonly Color DangerText = Hex(0xff7b72);
    public static readonly Color SwitchOn = Hex(0xe6e6e8);
    public static readonly Color SwitchOff = Hex(0x3a3a3e);
    public static readonly Color KnobOff = Hex(0xa2a2a7);
    public static readonly Color KnobOn = Hex(0x1b1b1d);
    public static readonly Color Well = Hex(0x18181a);
    public static readonly Color WellBorder = Hex(0x38383c);
    public static readonly Color WellFocus = Hex(0x8e8e93);
    public static readonly Color Track = Hex(0x3a3a3e);
    public static readonly Color ScrollHandle = Hex(0x4a4a4f);
    public static readonly Color ToastFill = Hex(0x343438);
    public static readonly Color Green = Hex(0x3fb950);
    public static readonly Color Red = Hex(0xf85149);
    public static readonly Color Amber = Hex(0xd9a520);
    public static readonly Color Gray = Hex(0x6e6e73);
    public static readonly Color RedText = Hex(0xff7b72);
    public static readonly Color AmberText = Hex(0xe3b341);
    private const string Family = "Microsoft YaHei UI";
    public static readonly Font Logo = MakeLogo();
    public static readonly Font Title = Make(18, true);
    public static readonly Font Big = Make(15, true);
    public static readonly Font Num = Make(14, true);
    public static readonly Font NavFont = Make(13, false);
    public static readonly Font NavBold = Make(13, true);
    public static readonly Font Body = Make(13, false);
    public static readonly Font Small = Make(12, false);
    public static readonly Font Tiny = Make(11, false);
    private static readonly Dictionary<float, Font> SymbolFonts = new();
    private static readonly StringFormat LineFormat = MakeFormat();
    private static Font MakeLogo()
    {
        try
        {
            return new Font("Segoe UI Semibold", 17, FontStyle.Regular, GraphicsUnit.Pixel);
        }
        catch (ArgumentException)
        {
            return Make(17, true);
        }
    }
    private static Font Make(float px, bool bold) =>
        new(Family, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    private static StringFormat MakeFormat()
    {
        var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.Trimming = StringTrimming.EllipsisCharacter;
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        format.FormatFlags |= StringFormatFlags.NoWrap;
        return format;
    }
    public static Color Hex(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
    public static Color Alpha(Color color, int alpha) =>
        Color.FromArgb(Math.Clamp(alpha, 0, 255), color.R, color.G, color.B);
    public static Color Fade(Color color, float opacity) =>
        Color.FromArgb((int)Math.Round(color.A * Math.Clamp(opacity, 0f, 1f)), color.R, color.G, color.B);
    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * t), (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));
    }
    public static LinearGradientBrush ShellBrush(float opacity = 1f) =>
        new(new RectangleF(-1, -1, Width + 2, Height + 2), Fade(ShellTop, opacity), Fade(ShellBottom, opacity),
            LinearGradientMode.ForwardDiagonal);
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
    public static void FillRound(Graphics g, Color fill, RectangleF r, float radius)
    {
        using var path = Round(r, radius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
    }
    public static void StrokeRound(Graphics g, Color color, RectangleF r, float radius, float width = 1)
    {
        var half = width / 2;
        using var path = Round(RectangleF.Inflate(r, -half, -half), Math.Max(0, radius - half));
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }
    public static void Panel(Graphics g, RectangleF r, Color fill, Color border, float radius)
    {
        FillRound(g, fill, r, radius);
        StrokeRound(g, border, r, radius);
    }
    public static void Card(Graphics g, RectangleF r) => FillRound(g, CardFill, r, 8);
    public static void Label(Graphics g, string text, Font font, Color color, RectangleF r,
        StringAlignment align = StringAlignment.Near)
    {
        if (string.IsNullOrEmpty(text) || r.Width <= 0) return;
        using var brush = new SolidBrush(color);
        LineFormat.LineAlignment = StringAlignment.Center;
        if (NeedsSymbolFont(text))
        {
            DrawRuns(g, text, font, brush, r, align);
            return;
        }
        LineFormat.Alignment = align;
        g.DrawString(text, font, brush, r, LineFormat);
    }
    private static bool NeedsSymbolFont(string text)
    {
        foreach (var c in text)
        {
            if (char.IsSurrogate(c)) return true;
        }
        return false;
    }
    private static void DrawRuns(Graphics g, string text, Font font, Brush brush, RectangleF r,
        StringAlignment align)
    {
        if (!SymbolFonts.TryGetValue(font.Size, out var symbols))
        {
            try
            {
                symbols = new Font("Segoe UI Emoji", font.Size * 0.92f, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            catch (ArgumentException)
            {
                symbols = font;
            }
            SymbolFonts[font.Size] = symbols;
        }
        var runs = new List<(string Text, Font Font, float Width)>();
        var start = 0;
        var total = 0f;
        LineFormat.Alignment = StringAlignment.Near;
        void Add(int end, bool symbol)
        {
            if (end <= start) return;
            var piece = text[start..end].Replace("\u200D", "").Replace("\uFE0F", "");
            start = end;
            if (piece.Length == 0) return;
            var pieceFont = symbol ? symbols : font;
            var width = g.MeasureString(piece, pieceFont, 10000, LineFormat).Width;
            runs.Add((piece, pieceFont, width));
            total += width;
        }
        var i = 0;
        while (i < text.Length)
        {
            if (char.IsSurrogate(text[i]))
            {
                Add(i, false);
                while (i < text.Length && char.IsSurrogate(text[i])) i++;
                Add(i, true);
            }
            else
            {
                i++;
            }
        }
        Add(text.Length, false);
        var x = align switch
        {
            StringAlignment.Center => r.X + Math.Max(0, (r.Width - total) / 2),
            StringAlignment.Far => r.Right - Math.Min(total, r.Width),
            _ => r.X
        };
        foreach (var run in runs)
        {
            var left = r.Right - x;
            if (left <= 1) break;
            g.DrawString(run.Text, run.Font, brush, new RectangleF(x, r.Y, left, r.Height), LineFormat);
            x += run.Width;
        }
    }
    public static float Measure(Graphics g, string text, Font font)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        LineFormat.Alignment = StringAlignment.Near;
        return (float)Math.Ceiling(g.MeasureString(text, font, 10000, LineFormat).Width) + 2;
    }
    public static void Dot(Graphics g, Color color, PointF centre, float radius)
    {
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, centre.X - radius, centre.Y - radius, radius * 2, radius * 2);
    }
    public static void Ring(Graphics g, Color color, PointF centre, float radius, float width)
    {
        using var pen = new Pen(color, width);
        g.DrawEllipse(pen, centre.X - radius, centre.Y - radius, radius * 2, radius * 2);
    }
    public static void Image(Graphics g, Image image, RectangleF r, float opacity)
    {
        if (opacity >= 0.995f)
        {
            g.DrawImage(image, r);
            return;
        }
        if (opacity <= 0.005f) return;
        using var attributes = new System.Drawing.Imaging.ImageAttributes();
        attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = opacity });
        PointF[] corners = [new(r.X, r.Y), new(r.Right, r.Y), new(r.X, r.Bottom)];
        g.DrawImage(image, corners, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, attributes);
    }
    public static void NoteTile(Graphics g, RectangleF r, float radius, float opacity = 1f)
    {
        if (opacity <= 0.005f) return;
        FillRound(g, Fade(ButtonFill, opacity), r, radius);
        var s = r.Width;
        PointF At(float x, float y) => new(r.X + s * x, r.Y + s * y);
        using var white = new SolidBrush(Fade(Gray, opacity));
        g.FillPolygon(white, [At(0.40f, 0.27f), At(0.72f, 0.21f), At(0.72f, 0.31f), At(0.40f, 0.37f)]);
        g.FillRectangle(white, r.X + s * 0.40f, r.Y + s * 0.29f, s * 0.055f, s * 0.38f);
        g.FillRectangle(white, r.X + s * 0.665f, r.Y + s * 0.23f, s * 0.055f, s * 0.38f);
        g.FillEllipse(white, r.X + s * 0.265f, r.Y + s * 0.58f, s * 0.19f, s * 0.15f);
        g.FillEllipse(white, r.X + s * 0.53f, r.Y + s * 0.52f, s * 0.19f, s * 0.15f);
    }
}
