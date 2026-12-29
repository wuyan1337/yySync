using System;
using System.Runtime.InteropServices;
namespace MusicRpc.Ui;
internal static partial class Native
{
    public const int WmNcLButtonDown = 0xA1;
    public const int HtCaption = 2;
    public const int WsMinimizeBox = 0x00020000;
    public const int WsSysMenu = 0x00080000;
    public const int CsDropShadow = 0x00020000;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwcpRound = 2;
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ReleaseCapture();
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    public static partial IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [LibraryImport("user32.dll")]
    public static partial IntPtr SetFocus(IntPtr hWnd);
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [LibraryImport("dwmapi.dll")]
    public static partial int DwmFlush();
    private const int EmSetMargins = 0xD3;
    private const int EmSetCueBanner = 0x1501;
    public const int EmShowBalloonTip = 0x1503;
    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    public static void ZeroMargins(IntPtr edit) => SendMessage(edit, EmSetMargins, 3, 0);
    public static void SetCue(IntPtr edit, string text) => SendMessage(edit, EmSetCueBanner, 1, text);
    public static bool RoundCorners(IntPtr hwnd, System.Drawing.Color border)
    {
        try
        {
            var preference = DwmwcpRound;
            if (DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref preference, sizeof(int)) != 0)
            {
                return false;
            }
            var colorRef = border.R | (border.G << 8) | (border.B << 16);
            _ = DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref colorRef, sizeof(int));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
