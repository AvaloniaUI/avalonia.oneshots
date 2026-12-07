using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Layout;
using Avalonia.Media;
using Atrium.Rendering;
using Atrium.ViewModels;

namespace Atrium.Views;

/// <summary>
/// Historical analysis. Series are rebuilt in code because their number changes with the scope;
/// one day cursor drives the dashed line on the stacked chart, the figures and the day's Sankey.
/// </summary>
public partial class AnalysisView : UserControl
{
    AnalysisViewModel? _vm;
    readonly LineAnnotation _cursor = new()
    {
        Orientation = Orientation.Vertical,
        Stroke = Palette.Brush(Palette.Ink),
        StrokeThickness = 1.5,
        DashStyle = new DashStyle([4, 3], 0),
    };

    public AnalysisView()
    {
        InitializeComponent();
        StackChart.Annotations.Add(_cursor);
        StackChart.DataPointClicked += (_, e) => { if (_vm is not null && e.DataPointIndex >= 0) _vm.Cursor = Math.Min(e.DataPointIndex, _vm.CursorMax); };
        Heat.DataPointClicked += (_, e) =>
        {
            if (_vm is null || e.DataItem is not HeatCell cell) return;
            // latest day in range whose weekday matches the clicked row
            for (int i = _vm.CursorMax; i >= 0; i--)
                if (_vm.Categories.Count > i && _vm.Categories[i].StartsWith(cell.Row, StringComparison.Ordinal)) { _vm.Cursor = i; break; }
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) { _vm.DataChanged -= Rebuild; _vm.CursorChanged -= Place; }
        _vm = DataContext as AnalysisViewModel;
        if (_vm is not null) { _vm.DataChanged += Rebuild; _vm.CursorChanged += Place; Rebuild(); Place(); }
    }

    void Rebuild()
    {
        if (_vm is null) return;
        StackChart.Series.Clear();
        foreach (var s in _vm.Stacked)
            StackChart.Series.Add(new StackedAreaSeries
            {
                Title = s.Title,
                ItemsSource = s.Points,
                ValuePath = "Value",
                CategoryPath = "Label",
                Fill = new SolidColorBrush(s.Fill),
                Stroke = new SolidColorBrush(Palette.Shade(s.Fill, 0.25)),
                StrokeThickness = 1,
                FillOpacity = 0.92,
            });
        StackChart.Palette = ChartPalette.FromColors(_vm.Stacked.Select(s => s.Fill).ToArray());
        StackLegend.Children.Clear();
        foreach (var s in _vm.Stacked)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            item.Children.Add(new Border
            {
                Width = 11, Height = 11, CornerRadius = new Avalonia.CornerRadius(2),
                Background = new SolidColorBrush(s.Fill),
                BorderBrush = new SolidColorBrush(Palette.Shade(s.Fill, 0.25)), BorderThickness = new Avalonia.Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
            });
            var label = new TextBlock { Text = s.Title, VerticalAlignment = VerticalAlignment.Center };
            label.Classes.Add("small");
            item.Children.Add(label);
            StackLegend.Children.Add(item);
        }

        Heat.ItemsSource = _vm.Heat;

        CompareChart.Series.Clear();
        CompareChart.Series.Add(new BarSeries
        {
            Title = _vm.CompareBLabel, ItemsSource = _vm.CompareB, ValuePath = "Value", CategoryPath = "Label",
            Fill = Palette.Brush(Palette.ButterDeep), BarCornerRadius = new Avalonia.CornerRadius(2),
        });
        CompareChart.Series.Add(new BarSeries
        {
            Title = _vm.CompareALabel, ItemsSource = _vm.CompareA, ValuePath = "Value", CategoryPath = "Label",
            Fill = Palette.Brush(Palette.Ink), BarCornerRadius = new Avalonia.CornerRadius(2),
        });
        CompareChart.Palette = ChartPalette.FromColors([Palette.ButterDeep, Palette.Ink]);
        Place();
    }

    void Place()
    {
        if (_vm is null) return;
        _cursor.Value = _vm.Cursor;
        DaySankey.Palette = _vm.Main.Flow.PaletteFor(_vm.CursorLinks);
    }
}
