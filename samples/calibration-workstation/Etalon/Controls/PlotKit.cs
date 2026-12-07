using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Etalon.Core;
using Etalon.ViewModels;

namespace Etalon.Controls;

/// <summary>Maps data coordinates to a pixel rectangle.</summary>
public readonly record struct Frame(Rect R, double X0, double X1, double Y0, double Y1)
{
    public double X(double v) => R.X + (v - X0) / (X1 - X0) * R.Width;
    public double Y(double v) => R.Bottom - (v - Y0) / (Y1 - Y0) * R.Height;
    public Point P(double x, double y) => new(X(x), Y(y));
    public double InvX(double px) => X0 + (px - R.X) / R.Width * (X1 - X0);
    public double InvY(double py) => Y0 + (R.Bottom - py) / R.Height * (Y1 - Y0);
    public double SX => R.Width / (X1 - X0);
    public double SY => R.Height / (Y1 - Y0);
}

public static class PlotKit
{
    private static double Snap(double v) => Math.Round(v - 0.5) + 0.5;

    /// <summary>Warm white plotting paper ruled with micro, minor and major lines aligned to the data scale.</summary>
    public static (double xStep, double yStep) DrawPaper(DrawingContext dc, Frame f, double xTarget = 8, double yTarget = 6, bool micro = true)
    {
        dc.DrawRectangle(Palette.PaperBrush, null, f.R);
        var xs = Ticks.Nice(f.X1 - f.X0, xTarget);
        var ys = Ticks.Nice(f.Y1 - f.Y0, yTarget);
        var xm = xs / Ticks.MinorDivisions(xs);
        var ym = ys / Ticks.MinorDivisions(ys);
        using (dc.PushClip(f.R))
        {
            if (micro && f.SX * xm / 2 > 3.5)
                foreach (var v in Ticks.Range(f.X0, f.X1, xm / 2)) dc.DrawLine(Palette.MicroPen, new Point(Snap(f.X(v)), f.R.Top), new Point(Snap(f.X(v)), f.R.Bottom));
            if (micro && f.SY * ym / 2 > 3.5)
                foreach (var v in Ticks.Range(f.Y0, f.Y1, ym / 2)) dc.DrawLine(Palette.MicroPen, new Point(f.R.Left, Snap(f.Y(v))), new Point(f.R.Right, Snap(f.Y(v))));
            foreach (var v in Ticks.Range(f.X0, f.X1, xm)) dc.DrawLine(Palette.MinorPen, new Point(Snap(f.X(v)), f.R.Top), new Point(Snap(f.X(v)), f.R.Bottom));
            foreach (var v in Ticks.Range(f.Y0, f.Y1, ym)) dc.DrawLine(Palette.MinorPen, new Point(f.R.Left, Snap(f.Y(v))), new Point(f.R.Right, Snap(f.Y(v))));
            foreach (var v in Ticks.Range(f.X0, f.X1, xs)) dc.DrawLine(Palette.MajorPen, new Point(Snap(f.X(v)), f.R.Top), new Point(Snap(f.X(v)), f.R.Bottom));
            foreach (var v in Ticks.Range(f.Y0, f.Y1, ys)) dc.DrawLine(Palette.MajorPen, new Point(f.R.Left, Snap(f.Y(v))), new Point(f.R.Right, Snap(f.Y(v))));
        }
        return (xs, ys);
    }

    /// <summary>Frame, outward ticks and mono tick labels in the style of a printed scale.</summary>
    public static void DrawAxes(DrawingContext dc, Frame f, double xs, double ys, bool xLabels = true, bool yLabels = true,
        Func<double, string>? xf = null, Func<double, string>? yf = null, double fontSize = 10)
    {
        var tick = Palette.P(Palette.Ink2, 0.8);
        var xm = xs / Ticks.MinorDivisions(xs);
        var ym = ys / Ticks.MinorDivisions(ys);
        var xd = Ticks.Decimals(xs);
        var yd = Ticks.Decimals(ys);
        xf ??= v => FormatTick(v, xd);
        yf ??= v => FormatTick(v, yd);

        foreach (var v in Ticks.Range(f.X0, f.X1, xm))
        {
            var x = Snap(f.X(v));
            var major = Math.Abs(v / xs - Math.Round(v / xs)) < 1e-6;
            dc.DrawLine(tick, new Point(x, f.R.Bottom), new Point(x, f.R.Bottom + (major ? 5 : 2.5)));
            if (major && xLabels) Palette.DrawText(dc, xf(v), Palette.Mono, fontSize, Palette.Ink2Brush, new Point(x, f.R.Bottom + 6), 0.5, 0);
        }
        foreach (var v in Ticks.Range(f.Y0, f.Y1, ym))
        {
            var y = Snap(f.Y(v));
            var major = Math.Abs(v / ys - Math.Round(v / ys)) < 1e-6;
            dc.DrawLine(tick, new Point(f.R.Left - (major ? 5 : 2.5), y), new Point(f.R.Left, y));
            if (major && yLabels) Palette.DrawText(dc, yf(v), Palette.Mono, fontSize, Palette.Ink2Brush, new Point(f.R.Left - 7, y), 1, 0.5);
        }
        dc.DrawRectangle(null, Palette.P(Palette.Graphite, 1), new Rect(Snap(f.R.X), Snap(f.R.Y), Math.Round(f.R.Width), Math.Round(f.R.Height)));
    }

    public static string FormatTick(double v, int decimals)
    {
        var s = v.ToString("F" + Math.Min(decimals, 6), Palette.Inv);
        return s.StartsWith('-') ? "−" + s[1..] : s;
    }

    /// <summary>Burgundy value tag sitting on an axis, used by the crosshair.</summary>
    public static void AxisTag(DrawingContext dc, string text, Point anchor, bool vertical)
    {
        var ft = Palette.Text(text, Palette.MonoMedium, 9.5, Brushes.White);
        var w = ft.Width + 8;
        var h = ft.Height + 2;
        var r = vertical
            ? new Rect(anchor.X - w, anchor.Y - h / 2, w, h)
            : new Rect(anchor.X - w / 2, anchor.Y, w, h);
        dc.DrawRectangle(Palette.BurgundyBrush, null, r);
        dc.DrawText(ft, new Point(r.X + 4, r.Y + 1));
    }

    public static void Label(DrawingContext dc, string text, Point p, double ax = 0, double ay = 0, double size = 9.5, Color? c = null)
        => Palette.DrawText(dc, text, Palette.SansMedium, size, c ?? Palette.Ink3, p, ax, ay);

    public static Color StatusColor(MeasureStatus s) => s switch
    {
        MeasureStatus.Pass => Palette.Ok,
        MeasureStatus.Marginal => Palette.Warn,
        MeasureStatus.Fail => Palette.Fail,
        _ => Palette.Ink4
    };

    public static double Ease(double t) => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
}

/// <summary>Base for controls that draw a <see cref="SensorSession"/> and redraw when it changes.</summary>
public abstract class SessionControl : Control
{
    public static readonly StyledProperty<SensorSession?> SessionProperty =
        AvaloniaProperty.Register<SessionControl, SensorSession?>(nameof(Session));

    private SensorSession? _subscribed;
    private bool _attached;

    public SensorSession? Session
    {
        get => GetValue(SessionProperty);
        set => SetValue(SessionProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SessionProperty) Resubscribe();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Resubscribe();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Resubscribe();
    }

    private void Resubscribe()
    {
        var target = _attached ? Session : null;
        if (target == _subscribed) return;
        if (_subscribed != null)
        {
            _subscribed.Changed -= OnChanged;
            _subscribed.View.Changed -= OnViewChanged;
            _subscribed.Captured -= OnCaptured;
        }
        _subscribed = target;
        if (_subscribed != null)
        {
            _subscribed.Changed += OnChanged;
            _subscribed.View.Changed += OnViewChanged;
            _subscribed.Captured += OnCaptured;
        }
        OnSessionSwapped();
        InvalidateVisual();
    }

    protected virtual void OnSessionSwapped() { }
    protected virtual void OnChanged(ChangeKind kind) => InvalidateVisual();
    protected virtual void OnViewChanged() => InvalidateVisual();
    protected virtual void OnCaptured(int id) { }
}
