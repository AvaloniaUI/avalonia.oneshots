using System.Collections.Generic;
using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ProcessStudio.ViewModels;

// Charts read these types by property name. The DynamicDependency attributes keep their getters
// in the trimmed WebAssembly build, where nothing else calls them.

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

public sealed class Slice
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(Slice))]
    public Slice(string name, double value, IBrush brush)
    {
        Name = name;
        Value = value;
        Brush = brush;
    }

    public string Name { get; }
    public double Value { get; }
    public IBrush Brush { get; }
}

public sealed class CompPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(CompPoint))]
    public CompPoint(string stream, double value)
    {
        Stream = stream;
        Value = value;
    }

    public string Stream { get; }
    public double Value { get; }
}

public sealed class FlowLink
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(FlowLink))]
    public FlowLink(string source, string target, double value, int chainIndex)
    {
        Source = source;
        Target = target;
        Value = value;
        ChainIndex = chainIndex;
    }

    public string Source { get; }
    public string Target { get; }
    public double Value { get; }
    public int ChainIndex { get; }
}

public sealed class SpecRow
{
    public SpecRow(string label, string value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }
    public string Value { get; }
}

public sealed partial class MeasureRow : ObservableObject
{
    public MeasureRow(string key, string label, string unit)
    {
        Key = key;
        Label = label;
        Unit = unit;
    }

    public string Key { get; }
    public string Label { get; }
    public string Unit { get; }

    [ObservableProperty] private string _value = "—";
    [ObservableProperty] private IList<TrendPoint> _spark = new List<TrendPoint>();
    [ObservableProperty] private bool _isLost;
}

public sealed class EventItem
{
    public EventItem(double time, string clock, string text, string tag, Simulation.EventKind kind)
    {
        Time = time;
        Clock = clock;
        Text = text;
        Tag = tag;
        Kind = kind;
    }

    public double Time { get; }
    public string Clock { get; }
    public string Text { get; }
    public string Tag { get; }
    public Simulation.EventKind Kind { get; }
    public string KindText => Kind switch
    {
        Simulation.EventKind.Fault => "FAULT",
        Simulation.EventKind.Warning => "WARN",
        Simulation.EventKind.Edit => "EDIT",
        Simulation.EventKind.Scenario => "SCEN",
        _ => "INFO",
    };

    public IBrush KindBrush => Kind switch
    {
        Simulation.EventKind.Fault => Rendering.Bp.Brush(Rendering.Bp.Coral),
        Simulation.EventKind.Warning => Rendering.Bp.Brush(Rendering.Bp.Amber),
        Simulation.EventKind.Edit => Rendering.Bp.Brush(Rendering.Bp.Turquoise),
        Simulation.EventKind.Scenario => Rendering.Bp.Brush(Rendering.Bp.Violet),
        _ => Rendering.Bp.Brush(Rendering.Bp.Ink, 0.6),
    };
}

public sealed partial class PlotItem : ObservableObject
{
    public PlotItem(int instId, string tag, Model.InstKind kind, Color color)
    {
        InstId = instId;
        Tag = tag;
        Kind = kind;
        Color = color;
        Brush = Rendering.Bp.Brush(color);
    }

    public int InstId { get; }
    public string Tag { get; }
    public Model.InstKind Kind { get; }
    public Color Color { get; }
    public IBrush Brush { get; }

    [ObservableProperty] private string _readout = "—";
}

public sealed class ChoiceItem
{
    public ChoiceItem(int id, string label)
    {
        Id = id;
        Label = label;
    }

    public int Id { get; }
    public string Label { get; }
    public override string ToString() => Label;
}

public sealed partial class CompareRow : ObservableObject
{
    public CompareRow(string label, string unit)
    {
        Label = label;
        Unit = unit;
    }

    public string Label { get; }
    public string Unit { get; }
    [ObservableProperty] private string _a = "—";
    [ObservableProperty] private string _b = "—";
    [ObservableProperty] private string _delta = "";
}

public sealed partial class StreamRow : ObservableObject
{
    public StreamRow(int chainIndex, string code, string label)
    {
        ChainIndex = chainIndex;
        Code = code;
        Label = label;
    }

    public int ChainIndex { get; }
    public string Code { get; }
    public string Label { get; }
    [ObservableProperty] private string _rate = "";
    [ObservableProperty] private string _hour = "";
    [ObservableProperty] private string _main = "";
    [ObservableProperty] private IBrush _mainBrush = Rendering.Bp.Brush(Rendering.Bp.Ink);
    [ObservableProperty] private bool _isSelected;
}

public sealed class ProcessChoice
{
    public ProcessChoice(int index, string title, string drawing, string description, IBrush accent)
    {
        Index = index;
        Title = title;
        Drawing = drawing;
        Description = description;
        Accent = accent;
    }

    public int Index { get; }
    public string Title { get; }
    public string Drawing { get; }
    public string Description { get; }
    public IBrush Accent { get; }
}
