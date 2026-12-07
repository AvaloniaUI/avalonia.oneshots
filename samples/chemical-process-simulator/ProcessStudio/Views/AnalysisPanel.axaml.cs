using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProcessStudio.Controls;
using ProcessStudio.Model;
using ProcessStudio.Rendering;
using ProcessStudio.Simulation;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Views;

/// <summary>
/// The analysis workspace: four trend charts that share one time window and one cursor, with event
/// annotations and scenario bands, plus a side-by-side comparison of two pieces of equipment.
/// </summary>
public partial class AnalysisPanel : UserControl
{
    private sealed class TrendCell
    {
        public required InstKind Kind;
        public required Border Root;
        public required CartesianChart Chart;
        public required DateTimeAxis X;
        public required CursorOverlay Overlay;
        public required TextBlock Empty;
        public readonly Dictionary<int, LineSeries> Lines = new();
    }

    private sealed class CompareCell
    {
        public required Border Root;
        public required CartesianChart Chart;
        public required DateTimeAxis X;
        public required LineSeries Temp;
        public required AreaSeries Level;
        public required CursorOverlay Overlay;
    }

    private static readonly (InstKind Kind, string Title)[] Quantities =
    {
        (InstKind.TT, "TEMPERATURE · °C"),
        (InstKind.PT, "PRESSURE · kPa"),
        (InstKind.LT, "VOLUME · LEVEL m"),
        (InstKind.FT, "FLOW · m³/h"),
    };

    private MainViewModel? _main;
    private AnalysisViewModel? _vm;
    private readonly List<TrendCell> _cells = new();
    private CompareCell? _a;
    private CompareCell? _b;
    private Border? _table;

    public AnalysisPanel()
    {
        InitializeComponent();
        foreach (var (kind, title) in Quantities) _cells.Add(MakeTrendCell(kind, title));
        foreach (var c in _cells) TrendGrid.Children.Add(c.Root);
        TrendScroll.SizeChanged += (_, _) => LayoutCells();
        CompareScroll.SizeChanged += (_, _) => LayoutCells();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == Responsive.NarrowProperty || e.Property == Responsive.MediumProperty) LayoutCells();
        };
    }

    /// <summary>The value a chart axis uses for a moment in time: the charts measure dates in ticks.</summary>
    private static double AxisValue(double minutes) => MainViewModel.ToDate(minutes).Ticks;

    public void Bind(MainViewModel? main)
    {
        if (_vm != null)
        {
            _vm.Updated -= OnUpdated;
            _vm.PlotsChanged -= OnPlotsChanged;
            _vm.PropertyChanged -= OnVmChanged;
        }
        _main = main;
        _vm = main?.Analysis;
        foreach (var c in _cells) c.Overlay.Bind(main);
        if (_vm == null) return;
        _vm.Updated += OnUpdated;
        _vm.PlotsChanged += OnPlotsChanged;
        _vm.PropertyChanged += OnVmChanged;
        BuildCompare();
        OnPlotsChanged();
        LayoutCells();
    }

    private bool Narrow => Responsive.GetNarrow(this);

    // ------------------------------------------------------------------ layout

    private void LayoutCells()
    {
        var narrow = Narrow;
        var columns = narrow ? 1 : 2;
        TrendGrid.ColumnDefinitions.Clear();
        TrendGrid.RowDefinitions.Clear();
        for (var i = 0; i < columns; i++) TrendGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var rows = (int)Math.Ceiling(_cells.Count / (double)columns);
        var available = TrendScroll.Bounds.Height - 12;
        var cellHeight = narrow ? 190 : Math.Max(150, available / rows);
        for (var r = 0; r < rows; r++) TrendGrid.RowDefinitions.Add(new RowDefinition(new GridLength(cellHeight)));
        for (var i = 0; i < _cells.Count; i++)
        {
            Grid.SetColumn(_cells[i].Root, i % columns);
            Grid.SetRow(_cells[i].Root, i / columns);
        }

        if (_a == null || _b == null || _table == null) return;
        CompareGrid.ColumnDefinitions.Clear();
        CompareGrid.RowDefinitions.Clear();
        var h = Math.Max(200, CompareScroll.Bounds.Height - 20);
        if (narrow)
        {
            CompareGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            CompareGrid.RowDefinitions.Add(new RowDefinition(new GridLength(230)));
            CompareGrid.RowDefinitions.Add(new RowDefinition(new GridLength(230)));
            CompareGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(_a.Root, 0, 0);
            Place(_b.Root, 1, 0);
            Place(_table, 2, 0);
        }
        else
        {
            CompareGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            CompareGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            CompareGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Bounds.Width > 1000 ? 300 : 240)));
            CompareGrid.RowDefinitions.Add(new RowDefinition(new GridLength(h)));
            Place(_a.Root, 0, 0);
            Place(_b.Root, 0, 1);
            Place(_table, 0, 2);
        }
    }

    private static void Place(Control c, int row, int column)
    {
        Grid.SetRow(c, row);
        Grid.SetColumn(c, column);
    }

    // ------------------------------------------------------------------ trend cells

    private TrendCell MakeTrendCell(InstKind kind, string title)
    {
        var chart = new CartesianChart { Margin = new Thickness(0, 2, 4, 0) };
        ChartTheme.Apply(chart);
        var x = ChartTheme.TimeAxis();
        chart.HorizontalAxis = x;
        chart.VerticalAxis = ChartTheme.Axis(new NumericalAxis { LabelFormat = kind == InstKind.PT ? "0" : "0.#" });
        var overlay = new CursorOverlay();
        chart.PlotAreaContent = overlay;

        var empty = new TextBlock
        {
            Text = $"DRAG A {kind} TAG FROM THE DRAWING HERE",
            FontFamily = ChartTheme.Mono,
            FontSize = 8.5,
            Foreground = Bp.Brush(Bp.Ink, 0.4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(8, 6, 8, 0) };
        head.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = ChartTheme.Mono,
            FontSize = 8.5,
            LetterSpacing = 1,
            Foreground = Bp.Brush(Bp.Ink, 0.7),
        });
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(head);
        Grid.SetRow(chart, 1);
        Grid.SetRow(empty, 1);
        grid.Children.Add(chart);
        grid.Children.Add(empty);
        var root = new Border
        {
            BorderBrush = Bp.Brush(Bp.Ink, 0.16),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(4),
            Child = grid,
        };
        return new TrendCell { Kind = kind, Root = root, Chart = chart, X = x, Overlay = overlay, Empty = empty };
    }

    private void OnPlotsChanged()
    {
        if (_vm == null) return;
        foreach (var cell in _cells)
        {
            cell.Chart.Series.Clear();
            cell.Lines.Clear();
            foreach (var plot in _vm.Plots.Where(p => p.Kind == cell.Kind))
            {
                var line = new LineSeries
                {
                    Title = plot.Tag,
                    CategoryPath = nameof(TrendPoint.Time),
                    ValuePath = nameof(TrendPoint.Value),
                    Stroke = plot.Brush,
                    StrokeThickness = 1.6,
                    EmptyPointMode = EmptyPointMode.Gap,
                    ShowMarkers = false,
                };
                cell.Lines[plot.InstId] = line;
                cell.Chart.Series.Add(line);
            }
            cell.Empty.IsVisible = cell.Lines.Count == 0;
        }
        OnUpdated();
    }

    private void OnUpdated()
    {
        var vm = _vm;
        if (vm == null) return;
        var start = MainViewModel.ToDate(vm.WindowStart);
        var end = MainViewModel.ToDate(vm.WindowEnd);
        var step = ChartTheme.MinuteStep(vm.WindowEnd - vm.WindowStart);
        var first = true;
        foreach (var cell in _cells)
        {
            cell.X.Minimum = start;
            cell.X.Maximum = end;
            cell.X.MajorStep = step;
            foreach (var (id, line) in cell.Lines)
            {
                if (vm.Series.TryGetValue(id, out var pts)) line.ItemsSource = pts;
            }
            ApplyBands(cell.X, vm);
            ApplyMarks(cell.Chart, vm, labelled: first);
            first = false;
            cell.Overlay.InvalidateVisual();
        }
        if (vm.IsCompare) UpdateCompare();
    }

    private static void ApplyBands(DateTimeAxis axis, AnalysisViewModel vm)
    {
        axis.PlotBands.Clear();
        foreach (var (from, to, label) in vm.Bands)
        {
            axis.PlotBands.Add(new ChartPlotBand
            {
                Start = AxisValue(from),
                End = AxisValue(Math.Max(to, from + 0.5)),
                Fill = Bp.Brush(Bp.Amber, 0.09),
                Stroke = Bp.Brush(Bp.Amber, 0.35),
                StrokeThickness = 1,
                Text = label,
                Foreground = Bp.Brush(Bp.Amber, 0.85),
                TextFontSize = 7.5,
                HorizontalTextAlignment = PlotBandTextAlignment.Start,
                VerticalTextAlignment = PlotBandTextAlignment.Start,
            });
        }
    }

    private static void ApplyMarks(CartesianChart chart, AnalysisViewModel vm, bool labelled)
    {
        chart.Annotations.Clear();
        // Labels only where they have room: at least a fifth of the window after the previous label.
        var gap = (vm.WindowEnd - vm.WindowStart) / 5;
        var lastLabel = double.NegativeInfinity;
        foreach (var (time, text, kind) in vm.Marks)
        {
            var label = labelled && kind is EventKind.Fault or EventKind.Warning or EventKind.Edit && time - lastLabel >= gap;
            if (label) lastLabel = time;
            var color = kind switch
            {
                EventKind.Fault => Bp.Coral,
                EventKind.Warning => Bp.Amber,
                EventKind.Edit => Bp.Turquoise,
                EventKind.Scenario => Bp.Violet,
                _ => Bp.Ink,
            };
            chart.Annotations.Add(new LineAnnotation
            {
                Orientation = Orientation.Vertical,
                Value = AxisValue(time),
                Stroke = Bp.Brush(color, 0.7),
                StrokeThickness = 1,
                DashStyle = new DashStyle(new double[] { 3, 3 }, 0),
                Label = label ? Short(text) : "",
                Foreground = Bp.Brush(color),
                FontSize = 7.5,
            });
        }
    }

    private static string Short(string text) => text.Length <= 26 ? text.ToUpperInvariant() : text[..25].ToUpperInvariant() + "…";

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AnalysisViewModel.CursorTime):
                foreach (var c in _cells) c.Overlay.InvalidateVisual();
                _a?.Overlay.InvalidateVisual();
                _b?.Overlay.InvalidateVisual();
                break;
            case nameof(AnalysisViewModel.IsCompare):
            case nameof(AnalysisViewModel.CompareA):
            case nameof(AnalysisViewModel.CompareB):
                if (_vm!.IsCompare) UpdateCompare();
                break;
        }
    }

    // ------------------------------------------------------------------ comparison

    private void BuildCompare()
    {
        if (_a != null || _vm == null) return;
        _a = MakeCompareCell(true);
        _b = MakeCompareCell(false);
        _table = MakeTable();
        CompareGrid.Children.Add(_a.Root);
        CompareGrid.Children.Add(_b.Root);
        CompareGrid.Children.Add(_table);
    }

    private CompareCell MakeCompareCell(bool isA)
    {
        var vm = _vm!;
        var chart = new CartesianChart();
        ChartTheme.Apply(chart);
        var x = ChartTheme.TimeAxis();
        chart.HorizontalAxis = x;
        chart.VerticalAxis = ChartTheme.Axis(new NumericalAxis { Title = "°C", LabelFormat = "0.#" });
        chart.SecondaryVerticalAxis = ChartTheme.Axis(new NumericalAxis { Title = "LEVEL % · FLOW", LabelFormat = "0" }, grid: false);
        var level = new AreaSeries
        {
            CategoryPath = nameof(TrendPoint.Time),
            ValuePath = nameof(TrendPoint.Value),
            YAxisPosition = YAxisPosition.Secondary,
            Fill = Bp.Brush(Bp.Turquoise),
            Stroke = Bp.Brush(Bp.Turquoise),
            StrokeThickness = 1.2,
            FillOpacity = 0.14,
            ShowMarkers = false,
        };
        var temp = new LineSeries
        {
            CategoryPath = nameof(TrendPoint.Time),
            ValuePath = nameof(TrendPoint.Value),
            Stroke = Bp.Brush(Bp.Amber),
            StrokeThickness = 1.8,
            ShowMarkers = false,
        };
        chart.Series.Add(level);
        chart.Series.Add(temp);
        var overlay = new CursorOverlay();
        overlay.Bind(_main);
        chart.PlotAreaContent = overlay;

        var title = new TextBlock
        {
            FontFamily = new FontFamily("avares://ProcessStudio/Assets/Fonts#Montserrat"),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(8, 0),
        };
        void SetTitle() => title.Text = isA ? vm.CompareATitle : vm.CompareBTitle;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(AnalysisViewModel.CompareATitle) or nameof(AnalysisViewModel.CompareBTitle)) SetTitle();
        };
        SetTitle();
        var prev = StepButton("M6,0 L0,5 L6,10 Z", isA ? vm.PrevACommand : vm.PrevBCommand, "Previous equipment");
        var next = StepButton("M0,0 L6,5 L0,10 Z", isA ? vm.NextACommand : vm.NextBCommand, "Next equipment");
        var badge = new Border
        {
            Background = Bp.Brush(isA ? Bp.Turquoise : Bp.Violet),
            Width = 22,
            Height = 22,
            Child = new TextBlock
            {
                Text = isA ? "A" : "B",
                FontFamily = ChartTheme.Mono,
                FontWeight = FontWeight.SemiBold,
                FontSize = 11,
                Foreground = Bp.Brush(Bp.PaperDeep),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(6, 6, 6, 2) };
        head.Children.Add(badge);
        Grid.SetColumn(prev, 1);
        Grid.SetColumn(title, 2);
        Grid.SetColumn(next, 3);
        head.Children.Add(prev);
        head.Children.Add(title);
        head.Children.Add(next);

        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(10, 0, 0, 2) };
        foreach (var (color, text) in new[] { (Bp.Amber, "TEMPERATURE"), (Bp.Turquoise, "LEVEL % / FLOW") })
        {
            legend.Children.Add(new Avalonia.Controls.Shapes.Rectangle { Width = 10, Height = 2, Fill = Bp.Brush(color), VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(new TextBlock
            {
                Text = text,
                FontFamily = ChartTheme.Mono,
                FontSize = 7.5,
                Foreground = Bp.Brush(Bp.Ink, 0.5),
                Margin = new Thickness(0, 0, 8, 0),
            });
        }
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        grid.Children.Add(head);
        Grid.SetRow(legend, 1);
        grid.Children.Add(legend);
        Grid.SetRow(chart, 2);
        grid.Children.Add(chart);
        var root = new Border
        {
            BorderBrush = Bp.Brush(Bp.Ink, 0.16),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(4),
            Child = grid,
        };
        return new CompareCell { Root = root, Chart = chart, X = x, Temp = temp, Level = level, Overlay = overlay };
    }

    private static Button StepButton(string data, System.Windows.Input.ICommand command, string tip)
    {
        var b = new Button
        {
            Width = 28,
            MinHeight = 26,
            Padding = new Thickness(0),
            Command = command,
            Content = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(data) },
        };
        ToolTip.SetTip(b, tip);
        return b;
    }

    private Border MakeTable()
    {
        var vm = _vm!;
        var stack = new StackPanel { Margin = new Thickness(12, 10, 12, 10), Spacing = 0 };
        stack.Children.Add(new TextBlock
        {
            Text = "SIDE BY SIDE · AT THE CURSOR",
            FontFamily = ChartTheme.Mono,
            FontSize = 8.5,
            LetterSpacing = 1,
            Foreground = Bp.Brush(Bp.Violet),
            Margin = new Thickness(0, 0, 0, 8),
        });
        stack.Children.Add(Row("", "A", "B", "B − A", header: true));
        var items = new ItemsControl { ItemsSource = vm.CompareRows };
        items.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<CompareRow>((row, _) =>
        {
            var g = Row($"{row.Label} · {row.Unit}", row.A, row.B, row.Delta, header: false);
            row.PropertyChanged += (_, _) =>
            {
                ((TextBlock)g.Children[1]).Text = row.A;
                ((TextBlock)g.Children[2]).Text = row.B;
                ((TextBlock)g.Children[3]).Text = row.Delta;
            };
            return g;
        });
        stack.Children.Add(items);
        return new Border
        {
            BorderBrush = Bp.Brush(Bp.Ink, 0.16),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(4),
            Child = new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
        };
    }

    private static Grid Row(string label, string a, string b, string d, bool header)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,52,52,52"), Height = 24 };
        TextBlock T(string text, int col, double opacity, bool right)
        {
            var t = new TextBlock
            {
                Text = text,
                FontFamily = ChartTheme.Mono,
                FontSize = header ? 8 : 9.5,
                Foreground = Bp.Brush(col == 1 ? Bp.Turquoise : col == 2 ? Bp.Violet : Bp.Ink, opacity),
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = right ? TextAlignment.Right : TextAlignment.Left,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            Grid.SetColumn(t, col);
            g.Children.Add(t);
            return t;
        }
        T(label, 0, header ? 0.5 : 0.7, false);
        T(a, 1, header ? 0.8 : 1, true);
        T(b, 2, header ? 0.8 : 1, true);
        T(d, 3, header ? 0.5 : 0.75, true);
        g.Children.Add(new Avalonia.Controls.Shapes.Rectangle
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Bottom,
            Fill = Bp.Brush(Bp.Ink, 0.12),
            [Grid.ColumnSpanProperty] = 4,
        });
        return g;
    }

    private void UpdateCompare()
    {
        var vm = _vm;
        if (vm == null || _a == null || _b == null) return;
        var start = MainViewModel.ToDate(vm.WindowStart);
        var end = MainViewModel.ToDate(vm.WindowEnd);
        var step = ChartTheme.MinuteStep(vm.WindowEnd - vm.WindowStart);
        foreach (var (cell, temp, level) in new[] { (_a, vm.ATemp, vm.ALevel), (_b, vm.BTemp, vm.BLevel) })
        {
            cell.X.Minimum = start;
            cell.X.Maximum = end;
            cell.X.MajorStep = step;
            cell.Temp.ItemsSource = temp;
            cell.Level.ItemsSource = level;
            ApplyBands(cell.X, vm);
            cell.Overlay.InvalidateVisual();
        }
    }
}

/// <summary>
/// Sits over a chart's plot area. It draws the shared cursor and the timeline playhead, reports the time under
/// the pointer to the analysis view model and moves the timeline when tapped.
/// </summary>
public sealed class CursorOverlay : Control
{
    private MainViewModel? _main;

    public void Bind(MainViewModel? main) => _main = main;

    private double TimeAt(double x)
    {
        var a = _main!.Analysis;
        var w = Math.Max(1, Bounds.Width);
        return a.WindowStart + Math.Clamp(x / w, 0, 1) * (a.WindowEnd - a.WindowStart);
    }

    private double XAt(double minutes)
    {
        var a = _main!.Analysis;
        var span = Math.Max(1e-6, a.WindowEnd - a.WindowStart);
        return (minutes - a.WindowStart) / span * Bounds.Width;
    }

    public override void Render(DrawingContext ctx)
    {
        var b = new Rect(Bounds.Size);
        ctx.DrawRectangle(Brushes.Transparent, null, b);
        if (_main == null || b.Width < 10) return;
        var a = _main.Analysis;

        // Timeline playhead, dashed, so the reading in review mode is visible on every chart.
        var px = XAt(_main.ViewTime);
        if (px >= 0 && px <= b.Width && _main.ViewTime < a.WindowEnd - 0.05)
        {
            ctx.DrawLine(Bp.Pen(Bp.Amber, 1, 0.8, new double[] { 2, 3 }), new Point(px, 0), new Point(px, b.Height));
        }

        if (double.IsNaN(a.CursorTime)) return;
        var x = Math.Round(XAt(a.CursorTime)) + 0.5;
        if (x < 0 || x > b.Width) return;
        ctx.DrawLine(Bp.P(Bp.Turquoise, 1, 0.9), new Point(x, 0), new Point(x, b.Height));
        var label = Bp.Text(Simulator.Clock(a.CursorTime), 8, Bp.PaperDeep);
        var lx = Math.Clamp(x - label.Width / 2 - 4, 0, Math.Max(0, b.Width - label.Width - 8));
        ctx.DrawRectangle(Bp.Brush(Bp.Turquoise), null, new Rect(lx, 0, label.Width + 8, label.Height + 2));
        ctx.DrawText(label, new Point(lx + 4, 1));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_main == null) return;
        _main.Analysis.CursorTime = TimeAt(e.GetPosition(this).X);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_main != null) _main.Analysis.CursorTime = double.NaN;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_main == null) return;
        var t = TimeAt(e.GetPosition(this).X);
        _main.Analysis.CursorTime = t;
        _main.ScrubToCommand.Execute(t);
        e.Handled = true;
    }
}
