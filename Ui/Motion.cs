using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
namespace MusicRpc.Ui;
internal enum Ease
{
    Linear,
    OutCubic,
    OutQuint,
    InOutCubic
}
internal sealed class Motion
{
    private struct Tween
    {
        public float From;
        public float To;
        public double Start;
        public float Seconds;
        public Ease Ease;
    }
    private struct Shade
    {
        public Color From;
        public Color To;
        public double Start;
        public float Seconds;
    }
    private struct Mark
    {
        public int Number;
        public string? Text;
        public double At;
    }
    private readonly Dictionary<string, Tween> _tweens = new();
    private readonly Dictionary<string, Shade> _shades = new();
    private readonly Dictionary<string, Mark> _marks = new();
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    public bool Enabled { get; set; } = true;
    public bool Busy { get; set; }
    public double Now => _watch.Elapsed.TotalSeconds;
    public static float Apply(Ease ease, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        switch (ease)
        {
            case Ease.OutCubic:
            {
                var u = 1 - t;
                return 1 - u * u * u;
            }
            case Ease.OutQuint:
            {
                var u = 1 - t;
                return 1 - u * u * u * u * u;
            }
            case Ease.InOutCubic:
                return t < 0.5f ? 4 * t * t * t : 1 - (float)Math.Pow(-2 * t + 2, 3) / 2;
            default:
                return t;
        }
    }
    public float To(string key, float target, float seconds = 0.18f, Ease ease = Ease.OutCubic)
    {
        var now = Now;
        if (!Enabled || !_tweens.TryGetValue(key, out var tween))
        {
            _tweens[key] = new Tween { From = target, To = target, Start = now - seconds, Seconds = seconds, Ease = ease };
            return target;
        }
        if (tween.To != target)
        {
            tween = new Tween { From = Value(tween, now), To = target, Start = now, Seconds = seconds, Ease = ease };
            _tweens[key] = tween;
        }
        if (now - tween.Start < tween.Seconds) Busy = true;
        return Value(tween, now);
    }
    private static float Value(in Tween tween, double now)
    {
        if (tween.Seconds <= 0) return tween.To;
        var t = (float)((now - tween.Start) / tween.Seconds);
        return t >= 1 ? tween.To : tween.From + (tween.To - tween.From) * Apply(tween.Ease, t);
    }
    public Color To(string key, Color target, float seconds = 0.3f)
    {
        var now = Now;
        if (!Enabled || !_shades.TryGetValue(key, out var shade))
        {
            _shades[key] = new Shade { From = target, To = target, Start = now - seconds, Seconds = seconds };
            return target;
        }
        if (shade.To.ToArgb() != target.ToArgb())
        {
            shade = new Shade { From = Value(shade, now), To = target, Start = now, Seconds = seconds };
            _shades[key] = shade;
        }
        if (now - shade.Start < shade.Seconds) Busy = true;
        return Value(shade, now);
    }
    private static Color Value(in Shade shade, double now)
    {
        var t = (float)((now - shade.Start) / shade.Seconds);
        return t >= 1 ? shade.To : Theme.Mix(shade.From, shade.To, Apply(Ease.OutCubic, t));
    }
    public float Since(string key, int number, string? text, float span)
    {
        var now = Now;
        if (!Enabled || !_marks.TryGetValue(key, out var mark))
        {
            _marks[key] = new Mark { Number = number, Text = text, At = now - span };
            return span;
        }
        if (mark.Number != number || mark.Text != text)
        {
            mark = new Mark { Number = number, Text = text, At = now };
            _marks[key] = mark;
        }
        var elapsed = now - mark.At;
        if (elapsed >= span) return span;
        Busy = true;
        return (float)Math.Max(0, elapsed);
    }
    public float Progress(double startedAt, float seconds)
    {
        if (!Enabled || seconds <= 0) return 1;
        var t = (Now - startedAt) / seconds;
        if (t >= 1) return 1;
        Busy = true;
        return (float)Math.Max(0, t);
    }
    public float Phase(float period)
    {
        if (!Enabled) return 0.3f;
        return (float)(Now % period / period);
    }
}
internal sealed class FramePacer
{
    private readonly Control _owner;
    private readonly Action _frame;
    private readonly Action _deliver;
    private readonly ManualResetEventSlim _wanted = new(false);
    private volatile bool _stopped;
    private int _queued;
    public FramePacer(Control owner, Action frame)
    {
        _owner = owner;
        _frame = frame;
        _deliver = Deliver;
        new Thread(Run) { IsBackground = true, Name = "yySync frames" }.Start();
    }
    public void Request() => _wanted.Set();
    public void Pause() => _wanted.Reset();
    public void Stop()
    {
        _stopped = true;
        _wanted.Set();
    }
    private void Run()
    {
        while (!_stopped)
        {
            _wanted.Wait();
            if (_stopped) return;
            WaitForRefresh();
            if (Interlocked.CompareExchange(ref _queued, 1, 0) != 0) continue;
            try
            {
                _owner.BeginInvoke(_deliver);
            }
            catch (Exception)
            {
                Volatile.Write(ref _queued, 0);
                Thread.Sleep(50);
            }
        }
    }
    private void Deliver()
    {
        try
        {
            if (!_stopped) _frame();
        }
        finally
        {
            Volatile.Write(ref _queued, 0);
        }
    }
    private static void WaitForRefresh()
    {
        var start = Stopwatch.GetTimestamp();
        int result;
        try
        {
            result = Native.DwmFlush();
        }
        catch (Exception)
        {
            result = -1;
        }
        if (result != 0)
        {
            Thread.Sleep(8);
            return;
        }
        if (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 1.5) Thread.Sleep(3);
    }
}
