using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Media;
using BedsideMonitor.ViewModels;

namespace BedsideMonitor.Controls;

/// <summary>
/// One chart of the trends mode. The chart's Series collection cannot be
/// bound, so the chart is assembled here in code and fed through plain
/// properties. The horizontal axis is fixed at 0..1 (position inside the
/// visible range), which is what lets the cursor layer in the plot area line
/// up with the data in every stacked chart.
/// </summary>
public sealed class TrendChartView : Decorator
{
    public static readonly StyledProperty<IReadOnlyList<TrendPoint>?> Series1Property =
        AvaloniaProperty.Register<TrendChartView, IReadOnlyList<TrendPoint>?>(nameof(Series1));

    public static readonly StyledProperty<IReadOnlyList<TrendPoint>?> Series2Property =
        AvaloniaProperty.Register<TrendChartView, IReadOnlyList<TrendPoint>?>(nameof(Series2));

    public static readonly StyledProperty<IReadOnlyList<TrendPoint>?> Series3Property =
        AvaloniaProperty.Register<TrendChartView, IReadOnlyList<TrendPoint>?>(nameof(Series3));

    public static readonly StyledProperty<Color> AccentProperty =
        AvaloniaProperty.Register<TrendChartView, Color>(nameof(Accent), Colors.White);

    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<TrendChartView, double>(nameof(Minimum));

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<TrendChartView, double>(nameof(Maximum), 100);

    public static readonly StyledProperty<double> StepProperty =
        AvaloniaProperty.Register<TrendChartView, double>(nameof(Step), 20);

    public static readonly StyledProperty<double> CursorAProperty =
        AvaloniaProperty.Register<TrendChartView, double>(nameof(CursorA), 1,
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<double> CursorBProperty =
        AvaloniaProperty.Register<TrendChartView, double>(nameof(CursorB), 0.5,
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<IReadOnlyList<TrendMarker>?> MarkersProperty =
        AvaloniaProperty.Register<TrendChartView, IReadOnlyList<TrendMarker>?>(nameof(Markers));

    public static readonly StyledProperty<IReadOnlyList<TrendTick>?> TicksProperty =
        AvaloniaProperty.Register<TrendChartView, IReadOnlyList<TrendTick>?>(nameof(Ticks));

    public static readonly StyledProperty<bool> ShowTickLabelsProperty =
        AvaloniaProperty.Register<TrendChartView, bool>(nameof(ShowTickLabels));

    public IReadOnlyList<TrendPoint>? Series1
    {
        get => GetValue(Series1Property);
        set => SetValue(Series1Property, value);
    }

    public IReadOnlyList<TrendPoint>? Series2
    {
        get => GetValue(Series2Property);
        set => SetValue(Series2Property, value);
    }

    public IReadOnlyList<TrendPoint>? Series3
    {
        get => GetValue(Series3Property);
        set => SetValue(Series3Property, value);
    }

    public Color Accent
    {
        get => GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    public double Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Step
    {
        get => GetValue(StepProperty);
        set => SetValue(StepProperty, value);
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

    private static readonly IBrush GridBrush = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C));

    private readonly CartesianChart _chart;
    private readonly NumericalAxis _valueAxis;
    private readonly LineSeries[] _series = new LineSeries[3];
    private readonly bool[] _added = new bool[3];
    private readonly TrendCursorLayer _layer = new();

    public TrendChartView()
    {
        _valueAxis = new NumericalAxis
        {
            ShowLabels = false,
            ShowAxisLine = false,
            ShowTickLines = false,
            ShowGridLines = true,
            GridLineBrush = GridBrush
        };

        _chart = new CartesianChart
        {
            HorizontalAxis = new NumericalAxis
            {
                Minimum = 0,
                Maximum = 1,
                ShowLabels = false,
                ShowAxisLine = false,
                ShowTickLines = false,
                ShowGridLines = false
            },
            VerticalAxis = _valueAxis,
            ShowLegend = false,
            IsAnimationEnabled = false,
            IsTooltipEnabled = false,
            IsZoomEnabled = false,
            IsPanEnabled = false,
            Background = Brushes.Black,
            PlotAreaBackground = Brushes.Black,
            PlotAreaContent = _layer,
            // The chart's own 100 x 100 minimum would stop five of them sharing a short window.
            MinWidth = 0,
            MinHeight = 0
        };

        for (var i = 0; i < _series.Length; i++)
        {
            _series[i] = new LineSeries
            {
                CategoryPath = nameof(TrendPoint.X),
                ValuePath = nameof(TrendPoint.Value),
                ShowMarkers = false,
                ShowInLegend = false,
                IsTooltipEnabled = false,
                IsHighlightEnabled = false,
                EmptyPointMode = EmptyPointMode.Gap,
                StrokeThickness = i == 2 ? 1 : 1.6
            };
        }

        _layer.PropertyChanged += (_, e) =>
        {
            if (e.Property == TrendCursorLayer.CursorAProperty)
                SetCurrentValue(CursorAProperty, _layer.CursorA);
            else if (e.Property == TrendCursorLayer.CursorBProperty)
                SetCurrentValue(CursorBProperty, _layer.CursorB);
        };

        ApplyScale();
        ApplyAccent();
        Child = _chart;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        var p = change.Property;
        if (p == Series1Property) SetSeries(0, Series1);
        else if (p == Series2Property) SetSeries(1, Series2);
        else if (p == Series3Property) SetSeries(2, Series3);
        else if (p == AccentProperty) ApplyAccent();
        else if (p == MinimumProperty || p == MaximumProperty || p == StepProperty) ApplyScale();
        else if (p == CursorAProperty) _layer.CursorA = CursorA;
        else if (p == CursorBProperty) _layer.CursorB = CursorB;
        else if (p == MarkersProperty) _layer.Markers = Markers;
        else if (p == TicksProperty) _layer.Ticks = Ticks;
        else if (p == ShowTickLabelsProperty) _layer.ShowTickLabels = ShowTickLabels;
    }

    private void SetSeries(int index, IReadOnlyList<TrendPoint>? data)
    {
        _series[index].ItemsSource = data;
        if (data is null || _added[index]) return;
        _added[index] = true;
        _chart.Series.Add(_series[index]);
    }

    private void ApplyAccent()
    {
        var c = Accent;
        var solid = new SolidColorBrush(c);
        _series[0].Stroke = solid;
        _series[1].Stroke = solid;
        _series[2].Stroke = new SolidColorBrush(Color.FromArgb(0x8C, c.R, c.G, c.B));
        _layer.Accent = c;
    }

    private void ApplyScale()
    {
        _valueAxis.Minimum = Minimum;
        _valueAxis.Maximum = Maximum;
        _valueAxis.MajorStep = Step;
        _layer.ScaleMin = Minimum;
        _layer.ScaleMax = Maximum;
        _layer.ScaleStep = Step;
    }
}
