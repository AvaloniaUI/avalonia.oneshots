using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using PcbThermal.Models;
using PcbThermal.Rendering;

namespace PcbThermal.ViewModels;

/// <summary>One point of a chart series. The charts read these properties by name, so they must survive trimming.</summary>
public sealed class ChartPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    public ChartPoint(string label, double value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }
    public double Value { get; }
}

/// <summary>A row of the component explorer: a group of parts or a single part.</summary>
public partial class ComponentNode : ObservableObject
{
    public ComponentNode(string title, string subtitle, PcbComponent? component)
    {
        Title = title;
        Subtitle = subtitle;
        Component = component;
    }

    public string Title { get; }
    public string Subtitle { get; }
    public PcbComponent? Component { get; }
    public bool IsGroup => Component == null;
    public FontWeight TitleWeight => IsGroup ? FontWeight.SemiBold : FontWeight.Medium;
    public FontFamily TitleFont => IsGroup ? Theme.LabelFamily : Theme.MonoFamily;
    public double TitleSize => IsGroup ? 13.5 : 12;
    public ObservableCollection<ComponentNode> Children { get; } = [];

    [ObservableProperty] public partial string TempText { get; set; } = "";
    [ObservableProperty] public partial IBrush StatusBrush { get; set; } = Theme.B(Theme.Ok);
    [ObservableProperty] public partial bool IsExpanded { get; set; }
}

public sealed class Probe
{
    public int Id { get; init; }
    public Point Pos { get; init; }
}

public sealed class RegionBox
{
    public int Id { get; init; }
    public Rect Rect { get; set; }
}

public sealed class GradientLine
{
    public int Id { get; init; }
    public Point A { get; init; }
    public Point B { get; set; }
}

public enum NavAction
{
    ZoomIn,
    ZoomOut,
    Fit,
    RotateLeft,
    RotateRight,
    Centre,
}
