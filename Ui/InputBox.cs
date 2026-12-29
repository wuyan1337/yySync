using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
namespace MusicRpc.Ui;
internal sealed class InputBox : TextBox
{
    private Bitmap? _shot;
    private string _shotKey = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Hint { get; init; } = "";
    public Bitmap? Snapshot()
    {
        if (Width <= 0 || Height <= 0) return null;
        var text = UseSystemPasswordChar ? TextLength.ToString() : Text;
        var key = $"{text}\n{Width}x{Height}\n{ForeColor.ToArgb()}\n{Font.SizeInPoints}";
        if (_shot is not null && key == _shotKey) return _shot;
        _shot?.Dispose();
        _shot = new Bitmap(Width, Height, PixelFormat.Format32bppRgb);
        DrawToBitmap(_shot, new Rectangle(0, 0, Width, Height));
        _shotKey = key;
        return _shot;
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.ZeroMargins(Handle);
        Native.SetCue(Handle, Hint);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _shot?.Dispose();
        base.Dispose(disposing);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.EmShowBalloonTip) return;
        base.WndProc(ref m);
    }
}
