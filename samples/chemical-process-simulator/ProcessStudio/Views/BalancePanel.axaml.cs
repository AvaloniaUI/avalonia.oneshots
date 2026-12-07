using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using ProcessStudio.Controls;
using ProcessStudio.Rendering;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Views;

/// <summary>The material balance: an animated Sankey of stream flows, compositions per stream and hourly volumes.</summary>
public partial class BalancePanel : UserControl
{
    private BalanceViewModel? _vm;
    private readonly CategoryAxis _streamAxis;
    private readonly List<Stacked100PercentBarSeries> _bars = new();
    private string _legendKey = "";

    public BalancePanel()
    {
        InitializeComponent();
        ChartTheme.Apply(Sankey, animate: true);
        Sankey.SourcePath = nameof(FlowLink.Source);
        Sankey.TargetPath = nameof(FlowLink.Target);
        Sankey.ValuePath = nameof(FlowLink.Value);
        Sankey.IsTooltipEnabled = true;
        Sankey.Palette = ChartTheme.Palette(Bp.Turquoise, Bp.Violet, Bp.Amber, Bp.Utility, Color.Parse("#B6E07A"),
            Bp.Coral, Color.Parse("#E58FB8"), Color.Parse("#6FD0A0"), Color.Parse("#D9A84B"), Bp.Ink);
        Sankey.LabelForeground = Bp.Brush(Bp.Ink, 0.85);
        // Node labels sit between columns; a slightly smaller face keeps them inside the gap.
        Sankey.SetValue(Avalonia.Controls.Documents.TextElement.FontSizeProperty, 8.0);
        // A band or node selects its stream or equipment. The chart may report its own link and node objects or
        // only a "SOURCE → TARGET" category, so each form is resolved; a release over a hovered band also counts.
        Sankey.DataPointClicked += (_, e) =>
        {
            if (Resolve(e.DataItem) || Resolve(e.Category)) _clickHandled = true;
        };
        Sankey.DataPointHovered += (_, e) => _hovered = e.Source;
        Sankey.PointerExited += (_, _) => _hovered = null;
        Sankey.AddHandler(PointerPressedEvent, (_, _) => _clickHandled = false, Avalonia.Interactivity.RoutingStrategies.Tunnel, true);
        Sankey.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            var hovered = _hovered;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (!_clickHandled) Resolve(hovered);
            });
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, true);

        ChartTheme.Apply(CompChart, animate: true);
        _streamAxis = ChartTheme.Axis(new CategoryAxis { GapLength = 0.3, LabelFitMode = LabelFitMode.Hide }, grid: false);
        _streamAxis.LabelFontSize = 7.5;
        CompChart.HorizontalAxis = _streamAxis;
        CompChart.VerticalAxis = ChartTheme.Axis(new NumericalAxis { Minimum = 0, Maximum = 100, MajorStep = 25, LabelFormat = "0" });

        Scroll.SizeChanged += (_, _) => LayoutCells();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == Responsive.NarrowProperty) LayoutCells();
        };
    }

    private object? _hovered;
    private bool _clickHandled;

    private bool Resolve(object? item)
    {
        var vm = _vm;
        if (vm == null) return false;
        switch (item)
        {
            case FlowLink f:
                vm.SelectLink(f);
                return true;
            case SankeyLink l:
                vm.SelectFlow(l.Source, l.Target);
                return true;
            case SankeyNode n:
                vm.SelectNamed(n.Name);
                return true;
            case string s when s.Contains('→'):
                var parts = s.Split('→', 2, StringSplitOptions.TrimEntries);
                vm.SelectFlow(parts[0], parts[1]);
                return true;
            case string s when s.Length > 0:
                vm.SelectNamed(s.Trim());
                return true;
            default:
                return false;
        }
    }

    public void Bind(MainViewModel? main)
    {
        if (_vm != null) _vm.Updated -= OnUpdated;
        _vm = main?.Balance;
        if (_vm == null) return;
        _vm.Updated += OnUpdated;
        OnUpdated();
        LayoutCells();
    }

    private void LayoutCells()
    {
        var narrow = Responsive.GetNarrow(this);
        Body.ColumnDefinitions.Clear();
        Body.RowDefinitions.Clear();
        if (narrow)
        {
            Body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Body.RowDefinitions.Add(new RowDefinition(new GridLength(340)));
            Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(SideCell, 1);
            Grid.SetColumn(SideCell, 0);
            StreamScroll.MaxHeight = double.PositiveInfinity;
        }
        else
        {
            Body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(3, GridUnitType.Star)));
            Body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(2, GridUnitType.Star)) { MinWidth = 320 });
            Body.RowDefinitions.Add(new RowDefinition(new GridLength(Math.Max(300, Scroll.Bounds.Height - 18))));
            Grid.SetRow(SideCell, 0);
            Grid.SetColumn(SideCell, 1);
            StreamScroll.MaxHeight = double.PositiveInfinity;
        }
        Grid.SetRow(SankeyCell, 0);
        Grid.SetColumn(SankeyCell, 0);
    }

    private void OnUpdated()
    {
        var vm = _vm;
        if (vm == null) return;
        Sankey.ItemsSource = vm.Links;

        // One stacked series per material; rebuilt only when the process (and so the materials) changes.
        var key = string.Join("|", vm.CompositionSeries.ConvertAll(s => s.Material.Name));
        if (key != _legendKey)
        {
            _legendKey = key;
            CompChart.Series.Clear();
            _bars.Clear();
            MaterialLegend.Items.Clear();
            foreach (var (material, _) in vm.CompositionSeries)
            {
                var series = new Stacked100PercentBarSeries
                {
                    Title = material.Name,
                    StackGroup = "composition",
                    CategoryPath = nameof(CompPoint.Stream),
                    ValuePath = nameof(CompPoint.Value),
                    Fill = Bp.Brush(material.Color, 0.85),
                    Stroke = Bp.Brush(Bp.PaperDeep),
                    StrokeThickness = 0.5,
                    BarWidth = 0.7,
                };
                _bars.Add(series);
                CompChart.Series.Add(series);
                MaterialLegend.Items.Add(LegendItem(material.Color, material.Name));
            }
        }
        for (var i = 0; i < _bars.Count && i < vm.CompositionSeries.Count; i++) _bars[i].ItemsSource = vm.CompositionSeries[i].Points;
    }

    private static Control LegendItem(Color color, string name)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(0, 2, 12, 2) };
        panel.Children.Add(new Rectangle { Width = 8, Height = 8, Fill = Bp.Brush(color), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(new TextBlock
        {
            Text = name.ToUpperInvariant(),
            FontFamily = ChartTheme.Mono,
            FontSize = 8,
            Foreground = Bp.Brush(Bp.Ink, 0.7),
            VerticalAlignment = VerticalAlignment.Center,
        });
        return panel;
    }
}
