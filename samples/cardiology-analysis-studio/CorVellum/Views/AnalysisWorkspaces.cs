using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Layout;
using Avalonia.Media;
using CorVellum.Model;

namespace CorVellum.Views;

public partial class MainView
{
    private readonly List<InspectionLine> _linkedPlots = [];
    private int _beatOffset = 2, _alignment, _beatLead = 1, _hrvSeconds = 60;
    private double _alpha = .57;
    private bool _differences;
    private double _holterStart;
    private int _holterSpan = 86400;
    private StripPlate? _holter;
    private AxisPlate? _axisDiagram;
    private CartesianSeries? _axisSeries;
    private readonly HashSet<string> _selectedRecords = [Examination.Library[0].Id, Examination.Library[1].Id];
    private bool _overlayRecords;
    private double _compareTime;
    private Recording Archived(Examination e)
    {
        if (Rec.Exam.Id == e.Id) return Rec;
        if (!_archive.TryGetValue(e.Id, out var r)) _archive[e.Id] = r = new(e, e.Preset);
        return r;
    }
    private static NumericalAxis Axis(string title, string format) => new()
    {
        Title = title,
        LabelFormat = format,
        LabelFontSize = 9,
        TitleFontSize = 10,
        ShowGridLines = true,
        LabelForeground = Ink.B(Ink.Sub),
        TitleForeground = Ink.B(Ink.Sub),
        GridLineBrush = Ink.B("#D9D0C2"),
        GridLineStrokeThickness = .6
    };
    private static CartesianChart Chart(string x, string y, double height = 205, string format = "0.##")
        => new()
        {
            Height = height,
            HorizontalAxis = Axis(x, format),
            VerticalAxis = Axis(y, "0.##"),
            IsAnimationEnabled = false,
            ShowLegend = false,
            IsTooltipEnabled = true,
            Background = Ink.B(Ink.Paper),
            Foreground = Ink.B(Ink.Sub),
            FontFamily = Ink.Mono
        };
    private static CartesianSeries Series(CartesianChart chart, List<SamplePoint> data, string title, string color, string type = "line", double opacity = 1)
    {
        CartesianSeries series = type switch { "bar" => new BarSeries(), "scatter" => new ScatterSeries(), _ => new LineSeries() };
        series.ItemsSource = data; series.CategoryPath = nameof(SamplePoint.X); series.ValuePath = nameof(SamplePoint.Value);
        var b = new SolidColorBrush(Color.Parse(color), opacity);
        series.Title = title; series.Fill = b; series.Stroke = b; series.ShowMarkers = type == "scatter"; series.MarkerSize = 3;
        series.MarkerFill = b; series.IsSelectionEnabled = true; series.StrokeThickness = type == "line" ? 1.55 : 1;
        chart.Series.Add(series); return series;
    }
    private Control PlotPanel(string title, CartesianChart chart, bool linked = false, Action<double>? picked = null)
    {
        var s = Stack(3); Add(s, T(title, 21, Ink.Wine, Ink.Serif));
        var canvas = new Grid(); canvas.Children.Add(chart);
        var guide = new InspectionLine { IsHitTestVisible = false };
        if (linked || picked != null) chart.PlotAreaContent = guide;
        if (linked)
        {
            _linkedPlots.Add(guide);
            chart.PointerMoved += (_, e) => { double fraction = e.GetPosition(guide).X / Math.Max(1, guide.Bounds.Width); foreach (var l in _linkedPlots) { l.Fraction = fraction; l.InvalidateVisual(); } };
            chart.PointerExited += (_, _) => { foreach (var l in _linkedPlots) { l.Fraction = double.NaN; l.InvalidateVisual(); } };
        }
        if (picked != null) chart.PointerPressed += (_, e) => picked(Math.Clamp(e.GetPosition(guide).X / Math.Max(1, guide.Bounds.Width), 0, 1));
        s.Children.Add(canvas); return Frame(s);
    }
    private static Slider SliderFor(double min, double max, double current, double step, Action<double> update, string name)
    {
        var slider = new Slider { Minimum = min, Maximum = max, Value = current, SmallChange = step, TickFrequency = step, IsSnapToTickEnabled = true };
        Avalonia.Automation.AutomationProperties.SetName(slider, name);
        slider.ValueChanged += (_, _) => update(slider.Value); return slider;
    }
    private static Control Field(string title, Control control)
    {
        var p = Stack(4); Add(p, Caption(title), control); return p;
    }
    private static Control Segments(string[] labels, int selected, Action<int> change)
    {
        var r = Wrap();
        for (int i = 0; i < labels.Length; i++)
        {
            int k = i; var b = Btn(labels[i], () => change(k), null, "segment"); b.Classes.Set("active", selected == i); b.Margin = new Thickness(0, 0, 2, 2); r.Children.Add(b);
        }
        return r;
    }
    private void BuildBeats()
    {
        var tools = Wrap();
        Add(tools, Field("REFERENCE", Combo(["R peak", "P onset", "T endpoint"], _alignment, i => { _alignment = i; RenderPage(false); }, "Beat alignment")),
            Field("LEAD", Combo(Recording.Leads, _beatLead, i => { _beatLead = i; RenderPage(false); }, "Comparison lead")),
            Btn("Previous five", () => { _beatOffset = Math.Max(1, _beatOffset - 5); RenderPage(false); }, "left", "flat"),
            Btn("Next five", () => { _beatOffset += 5; RenderPage(false); }, "right", "flat"));
        Add(ContentStack, Rule(), tools);
        int start = Math.Min(Rec.Index(Recording.Duration) - 6, Math.Max(0, Rec.Index(Studio.Position) + _beatOffset));
        var chart = Chart("Time from reference (ms)", "Amplitude (mV)", 290, "0");
        var average = new double[201];
        var colorSeries = new List<CartesianSeries>();
        var intervalData = new List<SamplePoint>();
        var legend = Wrap();
        for (int k = 0; k < 5; k++)
        {
            int beat = start + k; var f = Rec.Features(beat);
            double reference = _alignment switch { 1 => f.P, 2 => f.T, _ => Rec.Peak(beat) };
            var data = new List<SamplePoint>();
            double begin = _alignment switch { 1 => -.075, 2 => -.61, _ => -.26 };
            for (int j = 0; j < average.Length; j++)
            {
                double t = begin + j * .004; double v = Rec.Voltage(_beatLead, reference + t);
                average[j] += v / 5; data.Add(new(t * 1000, v));
            }
            var s = Series(chart, data, "Beat " + (beat + 1), StripPlate.Colors[k], "line", _alpha); colorSeries.Add(s);
            intervalData.Add(new(beat + 1, Rec.RR(beat) * 1000));
            var l = T("●  " + (beat + 1), 11, StripPlate.Colors[k], Ink.Mono); l.Margin = new Thickness(0, 0, 13, 0); legend.Children.Add(l);
        }
        var basis = (List<SamplePoint>)colorSeries[0].ItemsSource!;
        if (_differences)
        {
            foreach (var trace in colorSeries)
            {
                var original = (List<SamplePoint>)trace.ItemsSource!;
                trace.ItemsSource = original.Select((p, i) => new SamplePoint(p.X, p.Value - average[i])).ToList();
            }
        }
        var mean = Series(chart, average.Select((v, i) => new SamplePoint(basis[i].X, _differences ? 0 : v)).ToList(), "Mean cycle", "#282C2D"); mean.StrokeThickness = 2.5;
        legend.Children.Add(T("━  Mean", 11, Ink.Text, Ink.Mono));
        Add(ContentStack, Segments(["Overlay", "Difference from mean"], _differences ? 1 : 0, i => { _differences = i == 1; RenderPage(false); }),
            PlotPanel(_differences ? "Residual amplitudes" : "Superimposed cycles", chart, true), legend);
        var opacityLabel = Caption("OVERLAY OPACITY  " + _alpha.ToString("P0"));
        var opacity = SliderFor(.1, 1, _alpha, .05, v =>
        {
            _alpha = v; opacityLabel.Text = "OVERLAY OPACITY  " + v.ToString("P0");
            for (int i = 0; i < colorSeries.Count; i++) colorSeries[i].Stroke = new SolidColorBrush(Color.Parse(StripPlate.Colors[i]), v);
        }, "Overlay opacity"); opacity.MaxWidth = 320; opacity.HorizontalAlignment = HorizontalAlignment.Stretch;
        var op = Stack(4); op.HorizontalAlignment = HorizontalAlignment.Left; opacity.Width = 240; Add(op, opacityLabel, opacity); ContentStack.Children.Add(op);
        var bars = Chart("RR (ms)", "Cycles", 155);
        bars.HorizontalAxis = new CategoryAxis { Title = "RR interval (ms)", LabelFontSize = 9 };
        var bar = Series(bars, Recording.Histogram(intervalData), "Intervals", Ink.Blue, "bar"); bar.CategoryPath = nameof(SamplePoint.Label);
        ContentStack.Children.Add(PlotPanel("Interval distribution", bars));
    }
    private void BuildHrv()
    {
        double start = Math.Clamp(Studio.Position, 0, Recording.Duration - _hrvSeconds);
        var data = Rec.Intervals(start, _hrvSeconds);
        double mean = data.Average(p => p.Value);
        double sd = Math.Sqrt(data.Sum(p => Math.Pow(p.Value - mean, 2)) / Math.Max(1, data.Count - 1));
        double rmssd = Math.Sqrt(data.Zip(data.Skip(1), (a, b) => Math.Pow(a.Value - b.Value, 2)).Average());
        Add(ContentStack, Rule(), Segments(["1 minute", "5 minutes", "10 minutes"], Array.IndexOf(new[] { 60, 300, 600 }, _hrvSeconds), i => { _hrvSeconds = new[] { 60, 300, 600 }[i]; RenderPage(false); }),
            T($"Mean RR  {mean:0.0} ms      SDNN  {sd:0.0} ms      RMSSD  {rmssd:0.0} ms      {data.Count} intervals", 13, Ink.Blue, Ink.Mono));
        var dist = Chart("RR interval (ms)", "Count", 170);
        dist.HorizontalAxis = new CategoryAxis { Title = "RR interval (ms)", LabelFontSize = 9 };
        Series(dist, Recording.Histogram(data), "RR frequency", Ink.Wine, "bar").CategoryPath = nameof(SamplePoint.Label);
        var pairs = Chart("RR[n] (ms)", "RR[n+1] (ms)", 200, "0");
        var limits = (Min: Math.Floor(data.Min(p => p.Value) - 2), Max: Math.Ceiling(data.Max(p => p.Value) + 2));
        foreach (var axis in new[] { (NumericalAxis)pairs.HorizontalAxis!, (NumericalAxis)pairs.VerticalAxis! }) { axis.Minimum = limits.Min; axis.Maximum = limits.Max; }
        Series(pairs, data.Zip(data.Skip(1), (a, b) => new SamplePoint(a.Value, b.Value)).ToList(), "RR pairs", Ink.Blue, "scatter");
        var spec = Chart("Frequency (Hz)", "Power (ms²)", 175);
        Series(spec, Rec.Spectrum(start, _hrvSeconds), "Windowed spectrum", "#81683B");
        var trend = Chart("Elapsed time (s)", "RR (ms)", 170);
        Series(trend, data.Select(x => new SamplePoint(x.X - start, x.Value)).ToList(), "Beat intervals", Ink.Blue);
        var hist = Chart("Examination", "Mean RR (ms)", 160);
        hist.HorizontalAxis = new CategoryAxis { Title = "Recording date", LabelFontSize = 9 };
        Series(hist, Examination.Library.Reverse().Select((e, i) => new SamplePoint(i, Archived(e).Intervals(0, _hrvSeconds).Average(p => p.Value), e.Date[..6])).ToList(), "Study mean", Ink.Wine).CategoryPath = nameof(SamplePoint.Label);
        Add(ContentStack, PlotPanel("Successive intervals · Poincaré", pairs, true), PlotPanel("Interval distribution", dist, true), PlotPanel("Frequency spectrum", spec, true), PlotPanel("Interval tachogram", trend, true), PlotPanel("Historical trend", hist));
    }
    private void SetHolter(double t, int span)
    {
        _holterSpan = span; _holterStart = Math.Clamp(t - span * .5, 0, Recording.Duration - span);
        RenderPage(false);
    }
    private void GoToSignal(double t)
    {
        Studio.Position = Math.Clamp(t - 1.5, 0, Recording.Duration - 8); Studio.Playhead = t;
        _paper.Start = Studio.Position; _paper.Range(_paper.Mode, t); Navigate(Pages[0].Page);
    }
    private void BuildHolter()
    {
        Add(ContentStack, Rule(), Segments(["24 hours", "1 hour", "5 minutes", "30 seconds"], Array.IndexOf(new[] { 86400, 3600, 300, 30 }, _holterSpan),
            i => SetHolter(_holterStart + _holterSpan * .5, new[] { 86400, 3600, 300, 30 }[i])));
        var nav = Chart("Hour of examination", "Rate (bpm)", 145, "0");
        ((NumericalAxis)nav.HorizontalAxis!).Minimum = 0; ((NumericalAxis)nav.HorizontalAxis!).Maximum = 24;
        var rate = new List<SamplePoint>();
        for (int i = 0; i < 145; i++) { double t = i * 600d; rate.Add(new(t / 3600, 60 / Rec.RR(Rec.Index(t)))); }
        Series(nav, rate, "Heart rate", Ink.Blue);
        Add(ContentStack, PlotPanel("Day navigator", nav, false, f => SetHolter(f * Recording.Duration, Math.Min(3600, _holterSpan))));
        var actions = Wrap(); Add(actions, Btn("Earlier", () => SetHolter(_holterStart - _holterSpan * .5, _holterSpan), "left", "flat"),
            Btn("Later", () => SetHolter(_holterStart + _holterSpan * 1.5, _holterSpan), "right", "flat"),
            Btn("Bookmark window", () => ShowNote("Bookmark", _holterStart + _holterSpan * .5), "bookmark", "flat"));
        Add(ContentStack, Ends(T(Recording.Clock(_holterStart) + " – " + Recording.Clock(_holterStart + _holterSpan), 14, Ink.Wine, Ink.Mono), new Border()), actions);
        int rows = _holterSpan == 86400 ? 24 : _holterSpan == 3600 ? 12 : _holterSpan == 300 ? 10 : 6;
        _holter = new StripPlate { Records = [Rec], Start = _holterStart, Duration = _holterSpan, Count = rows, Height = rows * 29, Marks = Studio.Journal.Where(m => m.Exam == Rec.Exam).ToList() };
        _holter.Selected += t => { if (_holterSpan <= 30) GoToSignal(t); else SetHolter(t, _holterSpan == 86400 ? 3600 : _holterSpan == 3600 ? 300 : 30); };
        Add(ContentStack, Frame(_holter, new Thickness(0)), T("Select a strip to inspect a shorter interval.", 11, Ink.Sub), JournalList(true));
    }
    private void BuildAxis()
    {
        Add(ContentStack, Rule());
        var plot = new AxisPlate { Angle = Rec.Settings.Axis, Height = 260 };
        _axisDiagram = plot;
        var slider = SliderFor(-180, 180, Rec.Settings.Axis, 1, v => QueueAxis(v), "Frontal plane axis");
        plot.Selected += angle => slider.Value = angle;
        var read = T(Rec.Settings.Axis.ToString("+0;-0;0") + "°", 20, Ink.Blue, Ink.Mono);
        slider.ValueChanged += (_, _) => { read.Text = slider.Value.ToString("+0;-0;0") + "°"; plot.Angle = slider.Value; plot.InvalidateVisual(); };
        var side = Stack(6); Add(side, SectionHeader("VECTOR STUDY", "Frontal-plane projection"), plot, Ends(Caption("ELECTRICAL ORIENTATION"), read), slider);
        var grid = new Grid { ColumnDefinitions = new("*,Auto"), RowDefinitions = new("Auto,Auto") }; grid.Classes.Add("instrument"); Put(grid, Frame(side), 0);
        var atlas = Atlas(); atlas.Classes.Add("atlas"); grid.Children.Add(atlas); ContentStack.Children.Add(grid);
        var data = Chart("Limb lead", "R amplitude (mV)", 200);
        data.HorizontalAxis = new CategoryAxis { Title = "Lead", LabelFontSize = 11 };
        _axisSeries = Series(data, LeadAmplitudes(), "Measured amplitude", Ink.Wine, "bar");
        _axisSeries.CategoryPath = nameof(SamplePoint.Label);
        Add(ContentStack, PlotPanel("Synchronous lead measurements", data));
    }
    private List<SamplePoint> LeadAmplitudes() => Enumerable.Range(0, 6).Select(i => new SamplePoint(i, Rec.Voltage(i, Rec.Peak(Rec.Nearest(Studio.Playhead))), Recording.Leads[i])).ToList();
    private void QueueAxis(double v)
    {
        _pendingSettings = Rec.Settings with { Axis = v };
        _labDelay.Stop(); _labDelay.Start();
    }
}

