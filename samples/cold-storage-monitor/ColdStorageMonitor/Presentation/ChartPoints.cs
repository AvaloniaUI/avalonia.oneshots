using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;

namespace ColdStorageMonitor.Presentation;

/// <summary>One point of a time series. The charts read <see cref="Time"/> and <see cref="Value"/> by name.</summary>
public sealed class TelemetryPoint
{
    // The chart finds these properties by reflection, so the trimmer has to be told to keep them.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TelemetryPoint))]
    public TelemetryPoint(DateTime time, double value)
    {
        Time = time;
        Value = value;
    }

    public DateTime Time { get; }
    public double Value { get; }
}

/// <summary>One bar of the rack occupancy chart.</summary>
public sealed class OccupancyPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(OccupancyPoint))]
    public OccupancyPoint(string label, double value)
    {
        Label = label;
        Value = value;
        Brush = Palette.ForOccupancy(value);
    }

    public string Label { get; }
    public double Value { get; }
    public IBrush Brush { get; }
}
