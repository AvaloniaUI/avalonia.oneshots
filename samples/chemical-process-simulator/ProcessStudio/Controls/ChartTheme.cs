using System;
using Avalonia.Controls.Charts;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using ProcessStudio.Rendering;

namespace ProcessStudio.Controls;

/// <summary>Drawing-office styling for the Pro charts: hairline axes, ivory figures, no chart chrome.</summary>
public static class ChartTheme
{
    public static readonly IBrush Label = Bp.Brush(Bp.Ink, 0.6);
    public static readonly IBrush Grid = Bp.Brush(Bp.Ink, 0.07);
    public static readonly IBrush AxisLine = Bp.Brush(Bp.Ink, 0.38);
    public static readonly IBrush Track = Bp.Brush(Bp.Ink, 0.1);
    public static readonly FontFamily Mono = new("avares://ProcessStudio/Assets/Fonts#IBM Plex Mono");

    public static void Apply(ChartBase chart, bool animate = false)
    {
        chart.Background = Brushes.Transparent;
        chart.LabelForeground = Label;
        chart.ShowLegend = false;
        chart.IsTooltipEnabled = false;
        chart.IsAnimationEnabled = animate;
        if (animate) chart.AnimationDuration = TimeSpan.FromMilliseconds(650);
        chart.SetValue(TextElement.FontFamilyProperty, Mono);
        chart.SetValue(TextElement.FontSizeProperty, 9.0);
        if (chart is CartesianChart c)
        {
            c.PlotAreaBackground = Brushes.Transparent;
            c.AxisBrush = AxisLine;
            c.GridLineBrush = Grid;
        }
    }

    public static T Axis<T>(T axis, bool grid = true) where T : ChartAxis
    {
        axis.LabelFontSize = 8.5;
        axis.LabelForeground = Label;
        axis.TitleForeground = Label;
        axis.TitleFontSize = 8.5;
        axis.ShowGridLines = grid;
        axis.GridLineBrush = Grid;
        axis.ShowAxisLine = true;
        axis.AxisLineStroke = AxisLine;
        axis.AxisLineStrokeThickness = 1;
        axis.ShowTickLines = true;
        axis.TickLineStroke = AxisLine;
        axis.TickLineLength = 4;
        axis.FontFamily = Mono;
        return axis;
    }

    public static DateTimeAxis TimeAxis() => Axis(new DateTimeAxis
    {
        DateFormat = "HH:mm",
        MajorStepUnit = DateTimeUnit.Minute,
        MajorStep = 15,
        AlignMajorTicksToStep = true,
        ShowGridLines = true,
    });

    /// <summary>Picks a major step that gives five to eight labelled ticks across a time window.</summary>
    public static double MinuteStep(double windowMinutes) => windowMinutes switch
    {
        <= 20 => 2,
        <= 40 => 5,
        <= 75 => 10,
        <= 150 => 20,
        <= 300 => 30,
        <= 600 => 60,
        _ => 120,
    };

    public static ChartPalette Palette(params Color[] colors)
    {
        var p = new ChartPalette();
        foreach (var c in colors)
        {
            p.Colors.Add(c);
            p.Brushes.Add(Bp.Brush(c));
        }
        return p;
    }
}
