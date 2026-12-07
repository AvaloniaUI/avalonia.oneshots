using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Media;
using ProcessStudio.Controls;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Views;

public partial class InspectorPanel : UserControl
{
    private InspectorViewModel? _vm;
    private readonly DateTimeAxis _time;
    private readonly NumericalAxis _value;
    private readonly AreaSeries _area;
    private readonly PieSeries _pie;

    public InspectorPanel()
    {
        InitializeComponent();

        // History chart: one area series on a time axis that follows the timeline.
        ChartTheme.Apply(HistoryChart);
        _time = ChartTheme.TimeAxis();
        _value = ChartTheme.Axis(new NumericalAxis { LabelFormat = "0.#" });
        HistoryChart.HorizontalAxis = _time;
        HistoryChart.VerticalAxis = _value;
        _area = new AreaSeries
        {
            CategoryPath = nameof(TrendPoint.Time),
            ValuePath = nameof(TrendPoint.Value),
            StrokeThickness = 1.6,
            FillOpacity = 0.16,
            EmptyPointMode = EmptyPointMode.Gap,
            ShowMarkers = false,
        };
        HistoryChart.Series.Add(_area);

        // Composition donut for a selected stream.
        ChartTheme.Apply(CompositionChart, animate: true);
        _pie = new PieSeries
        {
            ValuePath = nameof(Slice.Value),
            LabelPath = nameof(Slice.Name),
            PointBrushPath = nameof(Slice.Brush),
            ShowLabels = false,
            StrokeThickness = 1,
            Stroke = Rendering.Bp.Brush(Rendering.Bp.PaperDeep),
        };
        CompositionChart.Series.Add(_pie);

        RunToggle.Click += (_, _) =>
        {
            if (_vm != null) _vm.IsRunning = !_vm.IsRunning;
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as InspectorViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmChanged;
            UpdateHistory();
            UpdateComposition();
        }
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(InspectorViewModel.History):
            case nameof(InspectorViewModel.HistoryBrush):
                UpdateHistory();
                break;
            case nameof(InspectorViewModel.Composition):
                UpdateComposition();
                break;
        }
    }

    private void UpdateHistory()
    {
        if (_vm == null) return;
        var span = (_vm.HistoryEnd - _vm.HistoryStart).TotalMinutes;
        _time.Minimum = _vm.HistoryStart;
        _time.Maximum = _vm.HistoryEnd;
        _time.MajorStep = ChartTheme.MinuteStep(span);

        // A near-flat signal keeps a minimum visible span, so it reads as steady and its labels stay distinct.
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (var p in _vm.History)
        {
            if (double.IsNaN(p.Value)) continue;
            lo = Math.Min(lo, p.Value);
            hi = Math.Max(hi, p.Value);
        }
        if (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            var half = Math.Max((hi - lo) / 2 * 1.15, Math.Max(0.5, Math.Abs(mid) * 0.04));
            _value.Minimum = lo >= 0 ? Math.Max(0, mid - half) : mid - half;
            _value.Maximum = mid + half;
        }
        _area.Stroke = _vm.HistoryBrush;
        _area.Fill = _vm.HistoryBrush;
        _area.ItemsSource = _vm.History;
    }

    private void UpdateComposition()
    {
        if (_vm == null) return;
        _pie.ItemsSource = _vm.Composition;
        CompositionLegend.ItemsSource = _vm.Composition;
    }
}
