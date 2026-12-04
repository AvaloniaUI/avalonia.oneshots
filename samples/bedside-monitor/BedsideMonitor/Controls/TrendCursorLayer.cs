using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace BedsideMonitor.Controls;

/// <summary>A recorded event positioned on the trend time axis (0 = range start, 1 = now).</summary>
public sealed record TrendMarker(double X, Color Color);

/// <summary>A time-axis tick positioned on the trend time axis.</summary>
public sealed record TrendTick(double X, string Label);

/// <summary>
/// Sits in a chart's plot area and adds what must stay synchronised across
/// the stacked trend charts: the two draggable inspection cursors, the event
/// markers and the shared time divisions. Every chart hosts one of these and
/// they all bind to the same cursor positions.
/// </summary>
public sealed class TrendCursorLayer : Control
{
    public static readonly StyledProperty<double> CursorAProperty =
        AvaloniaProperty.Register<TrendCursorLayer, double>(nameof(CursorA), 1,
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<double> CursorBProperty =
        AvaloniaProperty.Register<TrendCursorLayer, double>(nameof(CursorB), 0.5,
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<IReadOnlyList<TrendMarker>?> MarkersProperty =
        AvaloniaProperty.Register<TrendCursorLayer, IReadOnlyList<TrendMarker>?>(nameof(Markers));

    public static readonly StyledProperty<IReadOnlyList<TrendTick>?> TicksProperty =
        AvaloniaProperty.Register<TrendCursorLayer, IReadOnlyList<TrendTick>?>(nameof(Ticks));

    public static readonly StyledProperty<bool> ShowTickLabelsProperty =
        AvaloniaProperty.Register<TrendCursorLayer, bool>(nameof(ShowTickLabels));

    public static readonly StyledProperty<Color> AccentProperty =
        AvaloniaProperty.Register<TrendCursorLayer, Color>(nameof(Accent), Colors.White);

    public static readonly StyledProperty<double> ScaleMinProperty =
        AvaloniaProperty.Register<TrendCursorLayer, double>(nameof(ScaleMin));

    public static readonly StyledProperty<double> ScaleMaxProperty =
        AvaloniaProperty.Register<TrendCursorLayer, double>(nameof(ScaleMax), 100);

    public static readonly StyledProperty<double> ScaleStepProperty =
        AvaloniaProperty.Register<TrendCursorLayer, double>(nameof(ScaleStep), 20);

    static TrendCursorLayer()
    {
        AffectsRender<TrendCursorLayer>(CursorAProperty, CursorBProperty, MarkersProperty, TicksProperty,
            ShowTickLabelsProperty, AccentProperty, ScaleMinProperty, ScaleMaxProperty, ScaleStepProperty);
    }

    public double CursorA
    {
        get => GetValue(CursorAProperty);
        set => SetValue(CursorAProperty, value);
    }

    public double CursorB
    {
        get => GetValue(CursorBProperty);
        set => SetValue(CursorBProperty, value);
    }

    public IReadOnlyList<TrendMarker>? Markers
    {
        get => GetValue(MarkersProperty);
        set => SetValue(MarkersProperty, value);
    }

    public IReadOnlyList<TrendTick>? Ticks
    {
        get => GetValue(TicksProperty);
        set => SetValue(TicksProperty, value);
    }

    public bool ShowTickLabels
    {
        get => GetValue(ShowTickLabelsProperty);
        set => SetValue(ShowTickLabelsProperty, value);
    }

    public Color Accent
    {
        get => GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    public double ScaleMin
    {
        get => GetValue(ScaleMinProperty);
        set => SetValue(ScaleMinProperty, value);
    }

    public double ScaleMax
    {
        get => GetValue(ScaleMaxProperty);
        set => SetValue(ScaleMaxProperty, value);
    }

    public double ScaleStep
    {
        get => GetValue(ScaleStepProperty);
        set => SetValue(ScaleStepProperty, value);
    }

    private static readonly IPen TimePen = new Pen(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C)), 1);
    private static readonly IPen CursorAPen = new Pen(Brushes.White, 1.5);
    private static readonly IPen CursorBPen = new Pen(new SolidColorBrush(Color.FromRgb(0xB0, 0xB0, 0xB0)), 1.5,
        new DashStyle([4, 3], 0));
    private static readonly IBrush TickBrush = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x8A));
    private static readonly IBrush HandleBBrush = new SolidColorBrush(Color.FromRgb(0xB0, 0xB0, 0xB0));

    private int _dragging; // 0 none, 1 = A, 2 = B

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 4 || h < 4) return;
        context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));

        // Shared time divisions.
        if (Ticks is { } ticks)
        {
            // On a narrow chart the labels would run into each other, so a
            // label is dropped when it would touch the one drawn before it.
            var labelEnd = double.NegativeInfinity;
            foreach (var tick in ticks)
            {
                var x = Math.Round(tick.X * w) + 0.5;
                context.DrawLine(TimePen, new Point(x, 0), new Point(x, h));
                if (!ShowTickLabels) continue;
                var text = Mono(tick.Label, 10, TickBrush);
                var tx = Math.Clamp(x - text.Width / 2, 2, w - text.Width - 2);
                if (tx < labelEnd + 8) continue;
                context.DrawText(text, new Point(tx, h - 14));
                labelEnd = tx + text.Width;
            }
        }

        // Value scale, drawn inside the plot so every chart keeps the same plot width.
        var accent = Accent;
        var scaleBrush = new SolidColorBrush(Color.FromArgb(0xB4, accent.R, accent.G, accent.B));
        var range = ScaleMax - ScaleMin;
        if (range > 0 && ScaleStep > 0)
        {
            for (var v = ScaleMin + ScaleStep; v < ScaleMax - 1e-6; v += ScaleStep)
            {
                var y = h - (v - ScaleMin) / range * h;
                if (y < 12) continue;
                var label = Mono(v.ToString("0.#", CultureInfo.InvariantCulture), 10, scaleBrush);
                context.FillRectangle(Brushes.Black, new Rect(2, y - 13, label.Width + 4, 12));
                context.DrawText(label, new Point(4, y - 13));
            }
        }

        // Recorded events.
        if (Markers is { } markers)
        {
            foreach (var marker in markers)
            {
                var x = Math.Round(marker.X * w) + 0.5;
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x90, marker.Color.R, marker.Color.G, marker.Color.B)),
                    1, new DashStyle([1, 3], 0));
                context.DrawLine(pen, new Point(x, 0), new Point(x, h));
                var flag = new StreamGeometry();
                using (var g = flag.Open())
                {
                    g.BeginFigure(new Point(x - 4.5, 0), true);
                    g.LineTo(new Point(x + 4.5, 0));
                    g.LineTo(new Point(x, 7));
                    g.EndFigure(true);
                }

                context.DrawGeometry(new SolidColorBrush(marker.Color), null, flag);
            }
        }

        DrawCursor(context, CursorB, CursorBPen, HandleBBrush, "B", w, h);
        DrawCursor(context, CursorA, CursorAPen, Brushes.White, "A", w, h);
    }

    private static void DrawCursor(DrawingContext context, double position, IPen pen, IBrush brush, string name,
        double w, double h)
    {
        var x = Math.Round(Math.Clamp(position, 0, 1) * (w - 1)) + 0.5;
        context.DrawLine(pen, new Point(x, 0), new Point(x, h));
        var label = Mono(name, 10, Brushes.Black);
        var left = x + 15 > w ? x - 14 : x;
        context.FillRectangle(brush, new Rect(left, 9, 14, 14));
        context.DrawText(label, new Point(left + (14 - label.Width) / 2, 9));
    }

    private static FormattedText Mono(string text, double size, IBrush brush) => new(text,
        CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonitorFonts.MonoTypeface, size, brush);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var w = Math.Max(1, Bounds.Width);
        var x = e.GetPosition(this).X;
        var dA = Math.Abs(x - CursorA * w);
        var dB = Math.Abs(x - CursorB * w);
        _dragging = dB < dA && dB < 28 ? 2 : 1;
        e.Pointer.Capture(this);
        Move(x);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging == 0) return;
        Move(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging == 0) return;
        _dragging = 0;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = 0;
    }

    private void Move(double x)
    {
        var value = Math.Clamp(x / Math.Max(1, Bounds.Width), 0, 1);
        SetCurrentValue(_dragging == 2 ? CursorBProperty : CursorAProperty, value);
    }
}
