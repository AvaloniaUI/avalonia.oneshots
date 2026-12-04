using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;

namespace FlightDispatch.Models;

public enum MilestoneState
{
    Done,
    Active,
    Pending,
    Late
}

/// <summary>A point on a flight's turnaround timeline.</summary>
public sealed record Milestone(string Name, string Time, MilestoneState State)
{
    public bool IsDone => State == MilestoneState.Done;
    public bool IsActive => State == MilestoneState.Active;
    public bool IsLate => State == MilestoneState.Late;
    public bool IsPending => State == MilestoneState.Pending;

    public string StateText => State switch
    {
        MilestoneState.Done => "Done",
        MilestoneState.Active => "In progress",
        MilestoneState.Late => "Slipping",
        _ => "Planned"
    };
}

/// <summary>An entry in the scrolling status strip.</summary>
public sealed record TickerItem(string Flight, string Route, string Gate, string Status, bool IsOnTime, bool IsDelayed, bool IsPriority);

/// <summary>An entry in the ops bulletin feed.</summary>
public sealed record Bulletin(string Category, string Title, string Body, string Time, bool IsAlert, bool IsPriority)
{
    public string CategoryLabel => Category.ToUpperInvariant();
}

/// <summary>A delay cause. Read by the donut and bar charts through property paths.</summary>
[method: DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(DelayCause))]
public sealed record DelayCause(string Code, string Label, double Minutes, string Share, string Detail, IBrush Swatch)
{
    public string MinutesText => $"{Minutes:0} min";
    public string TooltipText => $"{Label}  ·  {Minutes:0} min  ·  {Share}";
}

/// <summary>One timeframe of the turnaround chart.</summary>
public sealed record TimeframeData(
    string Key,
    string Caption,
    IReadOnlyList<ChartPoint> Actual,
    IReadOnlyList<ChartPoint> Target,
    string Average,
    string Best,
    string Worst,
    string Turns);

/// <summary>A line in the drawer's impact summary.</summary>
public sealed record ImpactRow(string Label, string Value, bool IsRisk)
{
    public bool IsClear => !IsRisk;
}
