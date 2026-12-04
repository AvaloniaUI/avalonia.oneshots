using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using BedsideMonitor.Simulation;

namespace BedsideMonitor.Controls;

public enum WaveScale
{
    None,
    Millivolt,
    Pressure
}

/// <summary>One trace inside a channel: which buffer to read and how to scale it.</summary>
public sealed record WaveTrace(
    SignalBuffer Buffer,
    string Label,
    double Min,
    double Max,
    WaveScale Scale = WaveScale.None,
    string ReadoutFormat = "");

/// <summary>Raised once per rendered frame by the view; custom-drawn controls redraw on it.</summary>
public static class FrameTicker
{
    public static event Action? Tick;

    public static void Raise() => Tick?.Invoke();
}

public static class MonitorFonts
{
    public static readonly FontFamily Numeric = new("avares://BedsideMonitor/Assets/Fonts#Poppins");
    public static readonly FontFamily Label = new("avares://BedsideMonitor/Assets/Fonts#Barlow Condensed");
    public static readonly FontFamily Mono = new("avares://BedsideMonitor/Assets/Fonts#IBM Plex Mono");

    public static readonly Typeface MonoTypeface = new(Mono);
    public static readonly Typeface LabelTypeface = new(Label, FontStyle.Normal, FontWeight.SemiBold);
}

/// <summary>
/// Custom-drawn physiological waveform. Live, it behaves like a bedside
/// monitor: the trace is written left to right and an erase bar clears the
/// previous sweep just ahead of the write head. Frozen, it becomes a static
/// strip that can be dragged back through the captured history.
/// </summary>
public sealed class WaveformView : Control
{
    private const double PxPerMm = 3.78; // 96 dpi
    private const double GapPx = 18;
    private const int Fs = VitalsEngine.Fs;

    public static readonly StyledProperty<IReadOnlyList<WaveTrace>?> TracesProperty =
        AvaloniaProperty.Register<WaveformView, IReadOnlyList<WaveTrace>?>(nameof(Traces));

    public static readonly StyledProperty<Color> StrokeProperty =
        AvaloniaProperty.Register<WaveformView, Color>(nameof(Stroke), Colors.Lime);

    public static readonly StyledProperty<double> SpeedProperty =
        AvaloniaProperty.Register<WaveformView, double>(nameof(Speed), 25);

    public static readonly StyledProperty<double> GainProperty =
        AvaloniaProperty.Register<WaveformView, double>(nameof(Gain), 1);

    public static readonly StyledProperty<bool> ShowGridProperty =
        AvaloniaProperty.Register<WaveformView, bool>(nameof(ShowGrid), true);

    public static readonly StyledProperty<bool> IsFrozenProperty =
        AvaloniaProperty.Register<WaveformView, bool>(nameof(IsFrozen));

    public static readonly StyledProperty<double> FreezeOffsetProperty =
        AvaloniaProperty.Register<WaveformView, double>(nameof(FreezeOffset),
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    static WaveformView()
    {
        AffectsRender<WaveformView>(TracesProperty, StrokeProperty, SpeedProperty, GainProperty,
            ShowGridProperty, IsFrozenProperty, FreezeOffsetProperty);
        ClipToBoundsProperty.OverrideDefaultValue<WaveformView>(true);
    }

    public IReadOnlyList<WaveTrace>? Traces
    {
        get => GetValue(TracesProperty);
        set => SetValue(TracesProperty, value);
    }

    public Color Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>Sweep speed in mm/s.</summary>
    public double Speed
    {
        get => GetValue(SpeedProperty);
        set => SetValue(SpeedProperty, value);
    }

    public double Gain
    {
        get => GetValue(GainProperty);
        set => SetValue(GainProperty, value);
    }

    public bool ShowGrid
    {
        get => GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    public bool IsFrozen
    {
        get => GetValue(IsFrozenProperty);
        set => SetValue(IsFrozenProperty, value);
    }

    /// <summary>Seconds before the freeze instant that the inspection reticle sits at.</summary>
    public double FreezeOffset
    {
        get => GetValue(FreezeOffsetProperty);
        set => SetValue(FreezeOffsetProperty, value);
    }

    // ---- drawing resources, rebuilt when the colour changes ------------------
    private Color _resourceColor;
    private IPen? _tracePen, _gridMajor, _gridMinor, _scalePen, _reticlePen;
    private IBrush? _labelBrush, _dimBrush, _headBrush;
    private readonly Dictionary<string, FormattedText> _text = new();

    private bool _dragging;
    private double _dragX, _dragOffset;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        FrameTicker.Tick += OnFrame;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        FrameTicker.Tick -= OnFrame;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnFrame()
    {
        if (!IsFrozen && IsEffectivelyVisible) InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsFrozenProperty)
            Cursor = IsFrozen ? new Cursor(StandardCursorType.SizeWestEast) : Cursor.Default;
    }

    private double PixelsPerSecond => Math.Max(4, Speed * PxPerMm);

    private void EnsureResources()
    {
        var c = Stroke;
        if (_tracePen is not null && c == _resourceColor) return;
        _resourceColor = c;
        _text.Clear();
        _tracePen = new Pen(new SolidColorBrush(c), 1.75, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        _gridMajor = new Pen(new SolidColorBrush(Color.FromArgb(0x34, c.R, c.G, c.B)), 1);
        _gridMinor = new Pen(new SolidColorBrush(Color.FromArgb(0x16, c.R, c.G, c.B)), 1);
        _scalePen = new Pen(new SolidColorBrush(Color.FromArgb(0x70, c.R, c.G, c.B)), 1,
            new DashStyle([2, 5], 0));
        _reticlePen = new Pen(new SolidColorBrush(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF)), 1);
        _labelBrush = new SolidColorBrush(c);
        _dimBrush = new SolidColorBrush(Color.FromArgb(0xA0, c.R, c.G, c.B));
        _headBrush = new SolidColorBrush(Color.FromRgb(
            (byte)(c.R + (255 - c.R) * 0.6), (byte)(c.G + (255 - c.G) * 0.6), (byte)(c.B + (255 - c.B) * 0.6)));
    }

    private FormattedText Text(string value, bool mono, double size, IBrush brush)
    {
        var key = (mono ? "m" : "l") + size.ToString(CultureInfo.InvariantCulture) + value;
        if (_text.TryGetValue(key, out var cached)) return cached;
        var ft = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            mono ? MonitorFonts.MonoTypeface : MonitorFonts.LabelTypeface, size, brush);
        _text[key] = ft;
        return ft;
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 4 || h < 4) return;

        // Transparent fill keeps the whole area hit-testable for drag-to-review.
        context.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));

        var traces = Traces;
        if (traces is null || traces.Count == 0) return;
        EnsureResources();

        var pxPerSec = PixelsPerSecond;
        var bandHeight = h / traces.Count;
        var frozen = IsFrozen;

        for (var k = 0; k < traces.Count; k++)
        {
            var trace = traces[k];
            var band = new Rect(0, k * bandHeight, w, bandHeight);
            using (context.PushClip(band))
            {
                var snapshot = frozen ? trace.Buffer.Frozen : null;
                if (snapshot is not null)
                    DrawFrozen(context, band, trace, snapshot, pxPerSec);
                else
                    DrawLive(context, band, trace, pxPerSec);

                if (traces.Count > 1 || trace.Scale == WaveScale.Millivolt)
                    context.DrawText(Text(trace.Label, false, 13, _labelBrush!),
                        new Point(trace.Scale == WaveScale.Millivolt ? 14 : 6, band.Top + (k == 0 ? 21 : 3)));
            }
        }
    }

    // ---- scaling ---------------------------------------------------------------

    private double GainFor(WaveTrace trace) => trace.Scale == WaveScale.Millivolt ? Gain : 1;

    private static double MapY(Rect band, WaveTrace trace, double value)
    {
        const double pad = 5;
        var usable = Math.Max(1, band.Height - pad * 2);
        return band.Bottom - pad - (value - trace.Min) / (trace.Max - trace.Min) * usable;
    }

    // ---- grid --------------------------------------------------------------------

    private void DrawGrid(DrawingContext context, Rect band, WaveTrace trace, double pxPerSec, double phasePx)
    {
        // Vertical time divisions: 1 s major, 0.2 s minor when there is room.
        if (ShowGrid)
        {
            var minor = pxPerSec / 5;
            if (minor >= 6)
            {
                var start = phasePx % minor;
                if (start > 0) start -= minor;
                var index = (int)Math.Round((start - phasePx) / minor);
                for (var x = start; x < band.Width; x += minor, index++)
                {
                    if (x < 0 || index % 5 == 0) continue;
                    var px = Math.Round(x) + 0.5;
                    context.DrawLine(_gridMinor!, new Point(px, band.Top), new Point(px, band.Bottom));
                }
            }

            var first = phasePx % pxPerSec;
            if (first > 0) first -= pxPerSec;
            for (var x = first; x < band.Width; x += pxPerSec)
            {
                if (x < 0) continue;
                var px = Math.Round(x) + 0.5;
                context.DrawLine(_gridMajor!, new Point(px, band.Top), new Point(px, band.Bottom));
            }
        }

        switch (trace.Scale)
        {
            case WaveScale.Millivolt:
            {
                var gain = GainFor(trace);
                if (ShowGrid)
                {
                    for (var mv = Math.Ceiling(trace.Min / gain * 2) / 2; mv * gain <= trace.Max; mv += 0.5)
                    {
                        var y = Math.Round(MapY(band, trace, mv * gain)) + 0.5;
                        context.DrawLine(Math.Abs(mv) < 1e-6 ? _gridMajor! : _gridMinor!,
                            new Point(0, y), new Point(band.Width, y));
                    }
                }

                // 1 mV calibration bar.
                var y0 = MapY(band, trace, 0);
                var y1 = MapY(band, trace, gain);
                context.DrawLine(_tracePen!, new Point(6.5, y0), new Point(6.5, y1));
                context.DrawLine(_tracePen!, new Point(3, y0), new Point(10, y0));
                context.DrawLine(_tracePen!, new Point(3, y1), new Point(10, y1));
                break;
            }
            case WaveScale.Pressure:
            {
                for (var v = Math.Ceiling(trace.Min / 40) * 40; v <= trace.Max; v += 40)
                {
                    var y = Math.Round(MapY(band, trace, v)) + 0.5;
                    context.DrawLine(_scalePen!, new Point(0, y), new Point(band.Width, y));
                    context.DrawText(Text(v.ToString("0", CultureInfo.InvariantCulture), true, 10, _dimBrush!),
                        new Point(4, y - 13));
                }

                break;
            }
            default:
            {
                if (!ShowGrid) break;
                for (var i = 1; i < 4; i++)
                {
                    var y = Math.Round(band.Top + band.Height * i / 4) + 0.5;
                    context.DrawLine(_gridMinor!, new Point(0, y), new Point(band.Width, y));
                }

                break;
            }
        }
    }

    // ---- live sweep ----------------------------------------------------------------

    private void DrawLive(DrawingContext context, Rect band, WaveTrace trace, double pxPerSec)
    {
        DrawGrid(context, band, trace, pxPerSec, 0);

        var buffer = trace.Buffer;
        var count = buffer.Count;
        if (count < 2) return;

        var width = band.Width;
        var samplesPerSweep = Math.Max(8, (long)Math.Round(width / pxPerSec * Fs));
        var sx = width / samplesPerSweep;
        var head = count - 1;
        var position = head % samplesPerSweep;
        var sweepStart = head - position;
        var gap = Math.Max(2, (long)(GapPx / sx));
        var gain = GainFor(trace);

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            // What has been written so far in this sweep.
            AppendRun(g, band, trace, gain, Math.Max(sweepStart, buffer.First), head + 1, sweepStart, sx,
                i => buffer[i]);

            // What is left of the previous sweep, beyond the erase bar.
            var previousStart = sweepStart - samplesPerSweep;
            var from = previousStart + position + gap;
            if (from < sweepStart)
                AppendRun(g, band, trace, gain, Math.Max(from, buffer.First), sweepStart, previousStart, sx,
                    i => buffer[i]);
        }

        context.DrawGeometry(null, _tracePen, geometry);

        var headX = position * sx;
        var headY = MapY(band, trace, buffer[head] * gain);
        context.DrawEllipse(_headBrush, null, new Point(headX, Math.Clamp(headY, band.Top + 2, band.Bottom - 2)), 2.3, 2.3);
    }

    // ---- frozen review ---------------------------------------------------------------

    private void DrawFrozen(DrawingContext context, Rect band, WaveTrace trace, SignalSnapshot snapshot, double pxPerSec)
    {
        var width = band.Width;
        var sx = pxPerSec / Fs;
        var window = width / sx;
        var newest = snapshot.End - 1;
        var center = Math.Clamp(newest - FreezeOffset * Fs, snapshot.First, newest);
        var right = Math.Min(center + window / 2, newest);
        var left = right - window;

        DrawGrid(context, band, trace, pxPerSec, -(left % Fs) * sx);

        var i0 = Math.Max((long)Math.Ceiling(left), snapshot.First);
        var i1 = (long)Math.Floor(right) + 1;
        var gain = GainFor(trace);
        if (i1 - i0 >= 2)
        {
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
                AppendRun(g, band, trace, gain, i0, i1, left, sx, i => snapshot[i]);
            context.DrawGeometry(null, _tracePen, geometry);
        }

        // Inspection reticle with the sample value under it.
        var rx = Math.Round((center - left) * sx) + 0.5;
        context.DrawLine(_reticlePen!, new Point(rx, band.Top), new Point(rx, band.Bottom));
        var value = snapshot[(long)Math.Round(center)];
        context.DrawEllipse(Brushes.White, null, new Point(rx, MapY(band, trace, value * gain)), 3, 3);

        if (trace.ReadoutFormat.Length > 0)
        {
            var text = new FormattedText(value.ToString(trace.ReadoutFormat, CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonitorFonts.MonoTypeface, 11, Brushes.White);
            var tx = rx + 6 + text.Width > width ? rx - 6 - text.Width : rx + 6;
            context.FillRectangle(Brushes.Black, new Rect(tx - 2, band.Bottom - 18, text.Width + 4, 15));
            context.DrawText(text, new Point(tx, band.Bottom - 18));
        }
    }

    /// <summary>
    /// Appends samples [i0, i1) as one figure. When several samples share a
    /// pixel the run is reduced to a min/max envelope, which keeps narrow
    /// features such as the QRS spike at full height at any width.
    /// </summary>
    private static void AppendRun(StreamGeometryContext g, Rect band, WaveTrace trace, double gain,
        long i0, long i1, double origin, double sx, Func<long, float> read)
    {
        if (i1 - i0 < 2) return;

        var group = sx >= 0.6 ? 1 : Math.Max(1, (int)(1 / sx));
        if (group == 1)
        {
            g.BeginFigure(new Point((i0 - origin) * sx, MapY(band, trace, read(i0) * gain)), false);
            for (var i = i0 + 1; i < i1; i++)
                g.LineTo(new Point((i - origin) * sx, MapY(band, trace, read(i) * gain)));
            g.EndFigure(false);
            return;
        }

        var started = false;
        for (var a = i0; a < i1; a += group)
        {
            var b = Math.Min(a + group, i1);
            float min = float.MaxValue, max = float.MinValue;
            long iMin = a, iMax = a;
            for (var i = a; i < b; i++)
            {
                var v = read(i);
                if (v < min)
                {
                    min = v;
                    iMin = i;
                }

                if (v > max)
                {
                    max = v;
                    iMax = i;
                }
            }

            var x = (a + (b - a) / 2.0 - origin) * sx;
            var first = iMin <= iMax ? min : max;
            var second = iMin <= iMax ? max : min;
            var p1 = new Point(x, MapY(band, trace, first * gain));
            if (!started)
            {
                g.BeginFigure(p1, false);
                started = true;
            }
            else
            {
                g.LineTo(p1);
            }

            if (iMin != iMax) g.LineTo(new Point(x, MapY(band, trace, second * gain)));
        }

        if (started) g.EndFigure(false);
    }

    // ---- drag to review ------------------------------------------------------------------

    private double MaxOffset()
    {
        var traces = Traces;
        if (traces is null || traces.Count == 0 || traces[0].Buffer.Frozen is not { } snapshot) return 0;
        return Math.Max(0, (snapshot.End - snapshot.First - 1) / (double)Fs);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsFrozen) return;
        _dragging = true;
        _dragX = e.GetPosition(this).X;
        _dragOffset = FreezeOffset;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        var dx = e.GetPosition(this).X - _dragX;
        SetCurrentValue(FreezeOffsetProperty, Math.Clamp(_dragOffset + dx / PixelsPerSecond, 0, MaxOffset()));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }
}
