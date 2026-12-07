using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Taktwerk.Sim;

namespace Taktwerk.Controls;

/// <summary>
/// The full-width operation timeline: one block per operation with a miniature of the part as that
/// operation leaves it, its duration and progress. Drag anywhere to scrub the programme clock.
/// </summary>
public sealed class TimelineView : Control
{
    private Programme? _prog;
    private WriteableBitmap?[] _thumbs = Array.Empty<WriteableBitmap?>();
    private FormattedText?[] _titles = Array.Empty<FormattedText?>();
    private FormattedText?[] _meta = Array.Empty<FormattedText?>();
    private double[] _x = Array.Empty<double>(), _w = Array.Empty<double>();
    private double _layoutW = -1, _lastTime = -1, _lastPaint;
    private int _lastHighlight = -2;
    private bool _drag;

    public Machine? Machine { get; set; }
    public int HighlightOp { get; set; } = -1;

    public event Action<double>? Scrubbed;

    public TimelineView()
    {
        ClipToBounds = true;
    }

    public static uint StageColour(string stage) => stage switch
    {
        "FACING" => Ui.Ice,
        "ROUGHING" => Ui.Orange,
        "DRILLING" => Ui.Amber,
        "TAPPING" => 0xFFE0C068,
        "CONTOURING" => Ui.Cyan,
        "FINISHING" => Ui.Green,
        _ => 0xFFFFFFFF
    };

    public static WriteableBitmap ToBitmap(byte[] bgra, int w, int h)
    {
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = bmp.Lock();
        for (int y = 0; y < h; y++)
            Marshal.Copy(bgra, y * w * 4, fb.Address + y * fb.RowBytes, w * 4);
        return bmp;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FrameClock.Tick += OnTick;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        FrameClock.Tick -= OnTick;
    }

    private void OnTick(double clock)
    {
        var m = Machine;
        if (m == null || m.Prog.Ops.Length == 0) return;
        if (!ReferenceEquals(m.Prog, _prog) || (m.Time != _lastTime && clock - _lastPaint > 0.03) || HighlightOp != _lastHighlight)
        {
            _lastPaint = clock;
            InvalidateVisual();
        }
    }

    private void Prepare(Machine m)
    {
        if (!ReferenceEquals(m.Prog, _prog))
        {
            foreach (var t in _thumbs) t?.Dispose();
            _prog = m.Prog;
            int n = _prog.Ops.Length;
            _thumbs = new WriteableBitmap?[n];
            _titles = new FormattedText?[n];
            _meta = new FormattedText?[n];
            _x = new double[n];
            _w = new double[n];
            _layoutW = -1;
            for (int i = 0; i < n; i++)
                if (_prog.Ops[i].Thumb.Length == Programme.ThumbW * Programme.ThumbH * 4)
                    _thumbs[i] = ToBitmap(_prog.Ops[i].Thumb, Programme.ThumbW, Programme.ThumbH);
        }

        double w = Bounds.Width;
        if (w == _layoutW) return;
        _layoutW = w;
        var ops = _prog!.Ops;
        double min = Math.Min(96, w / ops.Length * 0.82);
        double rest = w - min * ops.Length, x = 0;
        for (int i = 0; i < ops.Length; i++)
        {
            _x[i] = x;
            _w[i] = min + rest * ops[i].Duration / Math.Max(1e-6, _prog.Total);
            x += _w[i];
            _titles[i] = null;
            _meta[i] = null;
        }
    }

    private double TimeToX(double t)
    {
        var ops = _prog!.Ops;
        int i = _prog.FindOp(t);
        double f = ops[i].Duration > 0 ? Math.Clamp((t - ops[i].T0) / ops[i].Duration, 0, 1) : 0;
        return _x[i] + _w[i] * f;
    }

    private double XToTime(double x)
    {
        var ops = _prog!.Ops;
        for (int i = 0; i < ops.Length; i++)
            if (x < _x[i] + _w[i] || i == ops.Length - 1)
                return ops[i].T0 + ops[i].Duration * Math.Clamp((x - _x[i]) / Math.Max(1, _w[i]), 0, 1);
        return 0;
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        context.FillRectangle(Ui.Brush(Ui.Graphite1), new Rect(0, 0, w, h));
        var m = Machine;
        if (m == null || m.Prog.Ops.Length == 0 || w < 20) return;
        Prepare(m);
        _lastTime = m.Time;
        _lastHighlight = HighlightOp;
        var ops = _prog!.Ops;
        double t = m.Time;
        int cur = m.OpIndex;
        const double bar = 5;
        double bodyH = h - bar - 3;

        for (int i = 0; i < ops.Length; i++)
        {
            var op = ops[i];
            double x = _x[i], bw = _w[i];
            double f = op.Duration > 0 ? Math.Clamp((t - op.T0) / op.Duration, 0, 1) : (t >= op.T1 ? 1 : 0);
            bool done = f >= 1, active = i == cur && !done;
            uint stage = StageColour(op.Stage);
            var rect = new Rect(x, 0, bw, h);
            context.FillRectangle(Ui.Brush(active ? Ui.Graphite4 : done ? Ui.Graphite3 : Ui.Graphite2), rect);
            context.FillRectangle(Ui.Brush(stage, done || active ? 1 : 0.4), new Rect(x, 0, bw - 1, 3));
            context.FillRectangle(Ui.Brush(Ui.Graphite0), new Rect(x + bw - 1, 0, 1, h));

            // Miniature of the part after this operation
            double th = Math.Min(46, bodyH - 12), tw = th * 1.5;
            bool wide = bw > tw + 58;
            double tx = wide ? x + 8 : x + Math.Max(2, (bw - tw) / 2);
            if (!wide && bw < tw + 4)
            {
                tw = Math.Max(8, bw - 4);
                th = tw / 1.5;
                tx = x + 2;
            }

            double ty = wide ? 3 + (bodyH - th) / 2 : 9;
            var bmp = _thumbs[i];
            if (bmp != null)
            {
                context.FillRectangle(Ui.Brush(Ui.Graphite0), new Rect(tx, ty, tw, th));
                using (context.PushOpacity(done || active ? 1 : 0.4))
                    context.DrawImage(bmp, new Rect(0, 0, Programme.ThumbW, Programme.ThumbH), new Rect(tx, ty, tw, th));
                context.DrawRectangle(null, Ui.Pen(active ? Ui.Orange : Ui.Line, 1), new Rect(tx + 0.5, ty + 0.5, tw - 1, th - 1));
            }

            // Captions
            if (wide)
            {
                double cx = tx + tw + 8, cw = x + bw - cx - 4;
                _titles[i] ??= Ui.Text(op.Title, Ui.Display(), 14, Ui.Brush(Ui.Fg));
                _meta[i] ??= Ui.Text($"N{op.Number}  {op.Tool.Label}  {Geo.Clock(op.Duration)[3..]}", Ui.Mono(), 10.5, Ui.Brush(Ui.Dim));
                using (context.PushClip(new Rect(cx, 0, Math.Max(0, cw), h)))
                {
                    using (context.PushOpacity(done || active ? 1 : 0.62))
                        context.DrawText(_titles[i]!, new Point(cx, 10));
                    context.DrawText(_meta[i]!, new Point(cx, 29));
                    var st = Ui.Text(op.Stage, Ui.Display(FontWeight.Medium), 11.5, Ui.Brush(stage, done || active ? 0.95 : 0.55));
                    context.DrawText(st, new Point(cx, 44));
                }
            }
            else
            {
                _meta[i] ??= Ui.Text($"N{op.Number}", Ui.Mono(), 10, Ui.Brush(Ui.Dim));
                if (bw > _meta[i]!.Width + 2)
                    context.DrawText(_meta[i]!, new Point(x + (bw - _meta[i]!.Width) / 2, ty + th + 2));
            }

            // Progress
            context.FillRectangle(Ui.Brush(Ui.Graphite0), new Rect(x, h - bar, bw - 1, bar));
            if (f > 0) context.FillRectangle(Ui.Brush(done ? Ui.Cyan : Ui.Orange), new Rect(x, h - bar, (bw - 1) * f, bar));
            if (i == HighlightOp)
                context.DrawRectangle(null, Ui.Pen(Ui.Ice, 1.5), new Rect(x + 0.75, 0.75, bw - 2.5, h - 1.5));
        }

        // Anomalies
        foreach (var s in m.Tele.Spans)
        {
            double ax = TimeToX(s.T0);
            context.DrawGeometry(Ui.Brush(Ui.Amber), null,
                Ui.Polygon(new Point(ax - 4.5, 3), new Point(ax + 4.5, 3), new Point(ax, 11)));
        }

        // Cursor
        double px = TimeToX(t);
        context.FillRectangle(Ui.Brush(0x66000000), new Rect(px - 2, 0, 5, h));
        context.FillRectangle(Ui.Brush(Ui.Orange), new Rect(px - 0.75, 0, 1.5, h));
        context.DrawGeometry(Ui.Brush(Ui.Orange), null,
            Ui.Polygon(new Point(px - 6, h), new Point(px + 6, h), new Point(px, h - 9)));
        var label = Ui.Text(Geo.Clock(t), Ui.Mono(FontWeight.Medium), 10.5, Ui.Brush(Ui.Graphite0));
        double lw = label.Width + 8, lx = Math.Clamp(px + 4, 0, w - lw);
        if (px + 4 + lw > w) lx = px - 4 - lw;
        context.FillRectangle(Ui.Brush(Ui.Orange), new Rect(lx, h - bar - 17, lw, 15));
        context.DrawText(label, new Point(lx + 4, h - bar - 16.5));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_prog == null) return;
        _drag = true;
        e.Pointer.Capture(this);
        e.Handled = true;
        Scrubbed?.Invoke(XToTime(e.GetPosition(this).X));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag && _prog != null) Scrubbed?.Invoke(XToTime(e.GetPosition(this).X));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _drag = false;
    }
}
