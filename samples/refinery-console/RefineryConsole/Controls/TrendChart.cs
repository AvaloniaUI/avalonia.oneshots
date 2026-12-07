using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Input;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RefineryConsole.Models;
using RefineryConsole.Rendering;
using RefineryConsole.Simulation;

namespace RefineryConsole.Controls;

/// <summary>One sample of a trend. The chart reads these properties by name.</summary>
public sealed class TrendPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TrendPoint))]
    public TrendPoint(DateTime time, double value)
    {
        Time = time;
        Value = value;
    }

    public DateTime Time { get; }
    public double Value { get; }
}

/// <summary>Time window, cursors and overlay options shared by every trend chart that should stay in step.</summary>
public sealed class TrendShared
{
    public int RangeSteps = 180;
    public long EndOffset;
    public double CursorA = 0.42, CursorB = 0.86;
    public bool ComparePeriod, Normalise;
    public bool ShowCursors = true;

    /// <summary>Window or options changed: data must be rebuilt.</summary>
    public event Action? Changed;
    /// <summary>Only a cursor moved.</summary>
    public event Action? CursorChanged;

    public void Raise() => Changed?.Invoke();
    public void RaiseCursor() => CursorChanged?.Invoke();

    public (long Start, long End) Window(ConsoleContext ctx)
    {
        long end = Math.Clamp(ctx.ViewStep - EndOffset, Math.Min(ctx.Sim.Latest, ctx.Sim.Oldest + 4), ctx.Sim.Latest);
        return (end - RangeSteps, end);
    }
}

public partial class TrendSeriesVm : ObservableObject
{
    public TrendSeriesVm(Tag tag, IBrush brush, Action<TrendSeriesVm> remove)
    {
        Tag = tag;
        Brush = brush;
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    public Tag Tag { get; }
    public IBrush Brush { get; }
    public string Id => Tag.Id;
    public string Unit => Tag.Unit;
    public string Description => Tag.Eq.Id + "  " + Tag.Description;
    public IRelayCommand RemoveCommand { get; }

    [ObservableProperty] public partial string NowText { get; set; } = "";
    [ObservableProperty] public partial string AText { get; set; } = "";
    [ObservableProperty] public partial string BText { get; set; } = "";
    [ObservableProperty] public partial string DeltaText { get; set; } = "";
}

/// <summary>A set of measurements drawn on one chart.</summary>
public partial class TrendPane : ObservableObject
{
    public const int MaxSeries = 6;

    public TrendPane(ConsoleContext ctx, TrendShared shared, string title)
    {
        Ctx = ctx;
        Shared = shared;
        Title = title;
    }

    public ConsoleContext Ctx { get; }
    public TrendShared Shared { get; }
    public ObservableCollection<TrendSeriesVm> Series { get; } = new();
    public event Action? SeriesChanged;

    [ObservableProperty] public partial string Title { get; set; }
    [ObservableProperty] public partial bool IsActive { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; } = true;
    [ObservableProperty] public partial string ScaleText { get; set; } = "";

    public bool Normalised => Shared.Normalise || Series.Select(s => s.Tag.Unit).Distinct().Count() > 1;

    public bool Add(Tag tag)
    {
        if (Series.Count >= MaxSeries || Series.Any(s => s.Tag == tag)) return false;
        var used = Series.Select(s => s.Brush).ToHashSet();
        IBrush brush = Pal.Series.FirstOrDefault(b => !used.Contains(b)) ?? Pal.Series[0];
        Series.Add(new TrendSeriesVm(tag, brush, Remove));
        Changed();
        return true;
    }

    public void Remove(TrendSeriesVm s)
    {
        if (Series.Remove(s)) Changed();
    }

    public void Set(IEnumerable<Tag> tags)
    {
        Series.Clear();
        foreach (var t in tags.Take(MaxSeries))
            Series.Add(new TrendSeriesVm(t, Pal.Series[Series.Count], Remove));
        Changed();
    }

    private void Changed()
    {
        IsEmpty = Series.Count == 0;
        SeriesChanged?.Invoke();
        Refresh();
    }

    /// <summary>Update the readouts at the cursors.</summary>
    public void Refresh()
    {
        var (start, end) = Shared.Window(Ctx);
        long a = start + (long)Math.Round(Shared.CursorA * (end - start));
        long b = start + (long)Math.Round(Shared.CursorB * (end - start));
        foreach (var s in Series)
        {
            double va = Ctx.Sim.ValueAt(s.Tag, a), vb = Ctx.Sim.ValueAt(s.Tag, b), now = Ctx.Sim.ValueAt(s.Tag, end);
            s.NowText = s.Tag.Text(now);
            s.AText = s.Tag.Text(va);
            s.BText = s.Tag.Text(vb);
            double d = vb - va;
            string mag = double.IsNaN(d) ? "-----" : s.Tag.Text(Math.Abs(d));
            bool zero = mag.Trim('0', '.', ' ').Length == 0;
            s.DeltaText = double.IsNaN(d) || zero ? mag : (d >= 0 ? "+" : "-") + mag;
        }
        ScaleText = Series.Count == 0 ? "" : Normalised ? "% OF SPAN IN WINDOW" : Series[0].Tag.Unit;
    }

    public List<(double Frac, Severity Sev, string Text)> Events()
    {
        var (start, end) = Shared.Window(Ctx);
        var eqs = Series.Select(s => s.Tag.Eq).ToHashSet();
        var list = new List<(double, Severity, string)>();
        foreach (var ev in Ctx.Sim.Events)
        {
            if (ev.Step < start || ev.Step > end) continue;
            bool related = ev.Equipment != null && eqs.Contains(ev.Equipment);
            if (!related && ev.Severity == Severity.Advisory) continue;
            list.Add(((ev.Step - start) / (double)(end - start), ev.Severity,
                Ctx.Sim.TimeAt(ev.Step).ToString("HH:mm", CultureInfo.InvariantCulture) + "  " + ev.Source + "  " + ev.Message));
        }
        return list.Count > 40 ? list.GetRange(list.Count - 40, 40) : list;
    }
}

/// <summary>Hosts an Avalonia Pro Cartesian chart for one <see cref="TrendPane"/> and keeps it up to date.</summary>
public sealed class TrendChartHost : Decorator
{
    public static readonly StyledProperty<TrendPane?> PaneProperty =
        AvaloniaProperty.Register<TrendChartHost, TrendPane?>(nameof(Pane));

    public TrendPane? Pane
    {
        get => GetValue(PaneProperty);
        set => SetValue(PaneProperty, value);
    }

    private readonly CartesianChart _chart;
    private readonly DateTimeAxis _x;
    private readonly NumericalAxis _y;
    private readonly TrendOverlay _overlay = new();
    private readonly List<LineSeries> _main = new(), _compare = new();
    private TrendPane? _hooked;
    private bool _attached;

    public TrendChartHost()
    {
        _x = new DateTimeAxis
        {
            DateFormat = "HH:mm", ShowGridLines = true, LabelFontSize = 10, LabelForeground = Pal.Ink2,
            MajorStepUnit = DateTimeUnit.Minute, AlignMajorTicksToStep = true, ShowRangeEndTick = false
        };
        _y = new NumericalAxis { ShowGridLines = true, LabelFontSize = 10, LabelForeground = Pal.Ink2 };
        _chart = new CartesianChart
        {
            HorizontalAxis = _x, VerticalAxis = _y, ShowLegend = false, IsAnimationEnabled = false, IsTooltipEnabled = false,
            IsZoomEnabled = false, IsPanEnabled = false, Background = Brushes.Transparent, PlotAreaBackground = Pal.Ivory,
            GridLineBrush = Pal.GridMajor, AxisBrush = Pal.Ink3, LabelForeground = Pal.Ink2, FontFamily = Pal.Mono,
            FontSize = 10, PlotAreaContent = _overlay
        };
        Child = _chart;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PaneProperty && _attached) Hook(Pane);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Hook(Pane);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Hook(null);
    }

    private void Hook(TrendPane? pane)
    {
        if (_hooked != null)
        {
            _hooked.SeriesChanged -= Rebuild;
            _hooked.Shared.Changed -= Rebuild;
            _hooked.Ctx.Tick -= OnTick;
        }
        _hooked = pane;
        _overlay.Pane = pane;
        if (pane == null) return;
        pane.SeriesChanged += Rebuild;
        pane.Shared.Changed += Rebuild;
        pane.Ctx.Tick += OnTick;
        Rebuild();
    }

    private void OnTick()
    {
        if (IsEffectivelyVisible) Update();
    }

    private void Rebuild()
    {
        var pane = _hooked;
        if (pane == null) return;
        _chart.Series.Clear();
        _main.Clear();
        _compare.Clear();
        foreach (var s in pane.Series)
        {
            if (pane.Shared.ComparePeriod)
            {
                var cs = new LineSeries
                {
                    Title = s.Id + " previous", ValuePath = nameof(TrendPoint.Value), CategoryPath = nameof(TrendPoint.Time),
                    Stroke = s.Brush, StrokeThickness = 1.1, StrokeDashStyle = new DashStyle(new double[] { 3, 3 }, 0),
                    ShowMarkers = false, EmptyPointMode = EmptyPointMode.Gap, Opacity = 0.7
                };
                _compare.Add(cs);
                _chart.Series.Add(cs);
            }
            var ls = new LineSeries
            {
                Title = s.Id, ValuePath = nameof(TrendPoint.Value), CategoryPath = nameof(TrendPoint.Time), Stroke = s.Brush,
                StrokeThickness = 1.7, ShowMarkers = false, EmptyPointMode = EmptyPointMode.Gap
            };
            _main.Add(ls);
            _chart.Series.Add(ls);
        }
        Update();
    }

    private void Update()
    {
        var pane = _hooked;
        if (pane == null) return;
        var ctx = pane.Ctx;
        var (start, end) = pane.Shared.Window(ctx);
        int range = (int)(end - start);
        int stride = Math.Max(1, range / 200);
        bool norm = pane.Normalised;
        _x.Minimum = ctx.Sim.TimeAt(start);
        _x.Maximum = ctx.Sim.TimeAt(end);
        // one time label for every 130 px or so of chart, on round minutes
        double minutes = range * Simulator.StepSeconds / 60.0;
        double want = minutes / Math.Clamp(Bounds.Width / 130, 2, 6.5);
        double stepMin = 1;
        foreach (double cand in new double[] { 1, 2, 5, 10, 15, 20, 30, 60, 120, 180 })
        {
            stepMin = cand;
            if (cand >= want) break;
        }
        _x.MajorStep = stepMin;
        double yLo = double.MaxValue, yHi = double.MinValue;
        for (int i = 0; i < pane.Series.Count && i < _main.Count; i++)
        {
            var tag = pane.Series[i].Tag;
            var now = Sample(ctx, tag, start, end, stride, 0);
            var prev = _compare.Count > i ? Sample(ctx, tag, start, end, stride, range) : null;
            if (norm)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (var list in new[] { now, prev })
                    if (list != null)
                        foreach (var (_, v) in list)
                            if (!double.IsNaN(v)) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                double span = hi - lo;
                if (lo > hi) { lo = 0; span = 1; }
                else if (span < Math.Max(Math.Abs(hi) * 0.002, 1e-6)) { lo -= 0.5; span = 1; }
                _main[i].ItemsSource = now.Select(p => new TrendPoint(p.Time, (p.Value - lo) / span * 100)).ToList();
                if (prev != null) _compare[i].ItemsSource = prev.Select(p => new TrendPoint(p.Time, (p.Value - lo) / span * 100)).ToList();
            }
            else
            {
                foreach (var list in new[] { now, prev })
                    if (list != null)
                        foreach (var (_, v) in list)
                            if (!double.IsNaN(v)) { yLo = Math.Min(yLo, v); yHi = Math.Max(yHi, v); }
                _main[i].ItemsSource = now.Select(p => new TrendPoint(p.Time, p.Value)).ToList();
                if (prev != null) _compare[i].ItemsSource = prev.Select(p => new TrendPoint(p.Time, p.Value)).ToList();
            }
        }

        // the value axis follows the data, on round numbers, so small movements stay readable
        if (norm || yLo > yHi)
        {
            _y.Minimum = 0;
            _y.Maximum = 100;
            _y.MajorStep = 25;
        }
        else
        {
            double pad = Math.Max((yHi - yLo) * 0.18, Math.Max(Math.Abs(yHi) * 0.004, 0.02));
            double raw = (yHi - yLo + 2 * pad) / 4;
            double mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double f = raw / mag;
            double step = (f <= 1 ? 1 : f <= 2 ? 2 : f <= 2.5 ? 2.5 : f <= 5 ? 5 : 10) * mag;
            double lo = Math.Floor((yLo - pad) / step) * step, hi = Math.Ceiling((yHi + pad) / step) * step;
            if (yLo >= 0 && lo < 0) lo = 0;
            _y.Minimum = lo;
            _y.Maximum = hi;
            _y.MajorStep = step;
        }
        _overlay.InvalidateVisual();
    }

    private static List<(DateTime Time, double Value)> Sample(ConsoleContext ctx, Tag tag, long start, long end, int stride, int shift)
    {
        var list = new List<(DateTime, double)>((int)((end - start) / stride) + 2);
        for (long s = start; s < end; s += stride)
            list.Add((ctx.Sim.TimeAt(s), ctx.Sim.ValueAt(tag, s - shift)));
        list.Add((ctx.Sim.TimeAt(end), ctx.Sim.ValueAt(tag, end - shift)));
        return list;
    }
}

/// <summary>Drawn over the plot area: two draggable inspection cursors and event markers.</summary>
public sealed class TrendOverlay : Control
{
    private TrendPane? _pane;
    private int _drag;
    private double _hoverX = -1;

    public TrendPane? Pane
    {
        get => _pane;
        set
        {
            if (_pane != null) _pane.Shared.CursorChanged -= InvalidateVisual;
            _pane = value;
            if (_pane != null) _pane.Shared.CursorChanged += InvalidateVisual;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext c)
    {
        var size = Bounds.Size;
        c.DrawRectangle(Brushes.Transparent, null, new Rect(size));
        var pane = _pane;
        if (pane == null || size.Width < 20) return;
        var sh = pane.Shared;
        var (start, end) = sh.Window(pane.Ctx);

        // event annotations
        string? label = null;
        double labelX = 0;
        IBrush labelBrush = Pal.Ink;
        foreach (var (frac, sev, text) in pane.Events())
        {
            double x = Math.Round(frac * size.Width) + 0.5;
            IBrush b = Pal.Sev(sev);
            c.DrawLine(new Pen(b, 1, new DashStyle(new double[] { 2, 3 }, 0)), new Point(x, 9), new Point(x, size.Height));
            var g = new StreamGeometry();
            using (var gc = g.Open())
            {
                gc.BeginFigure(new Point(x - 4.5, 0), true);
                gc.LineTo(new Point(x + 4.5, 0));
                gc.LineTo(new Point(x, 8));
                gc.EndFigure(true);
            }
            c.DrawGeometry(b, null, g);
            if (_hoverX >= 0 && Math.Abs(_hoverX - x) < 7) { label = text; labelX = x; labelBrush = b; }
        }

        if (sh.ShowCursors)
        {
            double xa = Math.Round(sh.CursorA * size.Width) + 0.5, xb = Math.Round(sh.CursorB * size.Width) + 0.5;
            c.DrawRectangle(Pal.BlueWash, null, new Rect(Math.Min(xa, xb), 0, Math.Abs(xb - xa), size.Height));
            DrawCursor(c, xa, "A", Pal.BlueDeep, size, pane.Ctx.Sim.TimeAt(start + (long)Math.Round(sh.CursorA * (end - start))));
            DrawCursor(c, xb, "B", Pal.Ink, size, pane.Ctx.Sim.TimeAt(start + (long)Math.Round(sh.CursorB * (end - start))));
        }

        if (label != null)
        {
            double w = Txt.Width(label, Pal.MonoR, 9.5) + 12;
            double lx = Math.Clamp(labelX - w / 2, 0, Math.Max(0, size.Width - w));
            c.DrawRectangle(Pal.Ivory, new Pen(labelBrush, 1), new Rect(lx, 12, w, 17));
            Txt.Draw(c, label, lx + 6, 20.5, 9.5, Pal.MonoR, Pal.Ink, 0, 1);
        }
    }

    private static void DrawCursor(DrawingContext c, double x, string name, IBrush b, Size size, DateTime time)
    {
        c.DrawLine(new Pen(b, 1.3), new Point(x, 0), new Point(x, size.Height));
        c.DrawRectangle(b, null, new Rect(x - 7, 0, 14, 14));
        Txt.Draw(c, name, x, 7, 10, Pal.MonoM, Pal.Ivory, 1, 1);
        string t = time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        double w = Txt.Width(t, Pal.MonoR, 9) + 8;
        double lx = Math.Clamp(x - w / 2, 0, Math.Max(0, size.Width - w));
        c.DrawRectangle(Pal.Ivory, new Pen(b, 1), new Rect(lx, size.Height - 15, w, 14));
        Txt.Draw(c, t, lx + 4, size.Height - 8, 9, Pal.MonoR, Pal.Ink, 0, 1);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pane = _pane;
        if (pane == null || !pane.Shared.ShowCursors || Bounds.Width <= 0) return;
        double f = e.GetPosition(this).X / Bounds.Width;
        _drag = Math.Abs(f - pane.Shared.CursorA) <= Math.Abs(f - pane.Shared.CursorB) ? 1 : 2;
        e.Pointer.Capture(this);
        Move(f);
        e.Handled = true;
    }

    private void Move(double f)
    {
        var pane = _pane;
        if (pane == null) return;
        f = Math.Clamp(f, 0, 1);
        if (_drag == 1) pane.Shared.CursorA = f; else pane.Shared.CursorB = f;
        pane.Shared.RaiseCursor();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_drag != 0 && Bounds.Width > 0) Move(p.X / Bounds.Width);
        else
        {
            _hoverX = p.X;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _drag = 0;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverX = -1;
        InvalidateVisual();
    }
}
