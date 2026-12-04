using System;
using System.Diagnostics.CodeAnalysis;

namespace FlightDispatch.Models;

// The chart controls read these by property name ("ValuePath", "CategoryPath", "TooltipText").
// Nothing in the app calls the getters directly, so the trimmer would drop them from the
// WebAssembly build and the charts would come up empty. The DynamicDependency on each
// constructor keeps the public properties for as long as instances can be created.

/// <summary>One category/value point for a cartesian series.</summary>
public sealed class ChartPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    public ChartPoint()
    {
    }

    public string Label { get; init; } = "";
    public double Value { get; init; }

    /// <summary>Shown by the chart's default tooltip in place of the generated text.</summary>
    public string TooltipText { get; init; } = "";
}

/// <summary>One bar in the turnaround Gantt chart.</summary>
public sealed class PhaseTask
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(PhaseTask))]
    public PhaseTask()
    {
    }

    public string TaskName { get; init; } = "";
    public DateTime Start { get; init; }
    public DateTime End { get; init; }
    public double Progress { get; init; }
}
