using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using ForecastPlanner.Models;

namespace ForecastPlanner.ViewModels;

public enum Section
{
    Today,
    Hourly,
    Outlook,
    Planner,
    Week,
    Places,
    Settings
}

public enum TaskKind
{
    Outdoor,
    Exercise,
    Errand,
    Indoor
}

public enum Suitability
{
    Neutral,
    Good,
    Fair,
    Poor
}

/// <summary>One entry in the navigation tree. A group has children and no section of its own.</summary>
public partial class NavItem : ObservableObject
{
    public NavItem(string title, Geometry icon, Section? section, ICommand command, params NavItem[] children)
    {
        Title = title;
        Icon = icon;
        Section = section;
        Command = command;
        Children = children;
        foreach (var child in children)
            child.IsChild = true;
    }

    public string Title { get; }
    public Geometry Icon { get; }
    public Section? Section { get; }
    public ICommand Command { get; }
    public IReadOnlyList<NavItem> Children { get; }
    public bool IsGroup => Children.Count > 0;
    public bool IsChild { get; private set; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool HasSelectedChild { get; set; }
}

public sealed class HourItem
{
    public required string Time { get; init; }
    public WeatherCondition Condition { get; init; }
    public bool IsNight { get; init; }
    public required string Temp { get; init; }
    public string Feels { get; init; } = "";
    public string Rain { get; init; } = "";
    public string Wind { get; init; } = "";
    public string Humidity { get; init; } = "";
    public string Summary { get; init; } = "";
    public bool IsNow { get; init; }
}

public sealed class MetricItem
{
    public required Geometry Icon { get; init; }
    public required string Title { get; init; }
    public required string Value { get; init; }
    public string Detail { get; init; } = "";
}

/// <summary>
/// One point on a trend chart. The chart series read these properties by name (ValuePath, CategoryPath),
/// which is reflection, so the constructor pins every public property against trimming in the WASM build.
/// </summary>
public sealed class TrendPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TrendPoint))]
    public TrendPoint()
    {
    }

    public string Label { get; init; } = "";
    public double Temp { get; init; }
    public double Feels { get; init; }
    public double Rain { get; init; }
    public double Wind { get; init; }
    public double Gust { get; init; }
    public double High { get; init; }
    public double Low { get; init; }
}

public sealed class DayItem
{
    public required DayForecast Day { get; init; }
    public int Index { get; init; }
    public required string Name { get; init; }
    public required string Date { get; init; }
    public WeatherCondition Condition { get; init; }
    public string Summary { get; init; } = "";
    public string High { get; init; } = "";
    public string Low { get; init; } = "";
    public string Rain { get; init; } = "";
    public string Wind { get; init; } = "";

    // Where this day's low and high sit, from 0 to 1, on the scale shared by all ten days.
    public double BarStart { get; init; }
    public double BarEnd { get; init; }

    public required ICommand OpenCommand { get; init; }
}

public partial class PlanTask : ObservableObject
{
    public PlanTask(string title, int dayOffset, int hour, TaskKind kind, ICommand removeCommand)
    {
        Title = title;
        DayOffset = dayOffset;
        Hour = hour;
        Kind = kind;
        RemoveCommand = removeCommand;
    }

    public string Title { get; }
    public int DayOffset { get; }
    public int Hour { get; }
    public TaskKind Kind { get; }
    public ICommand RemoveCommand { get; }

    public string KindLabel => Kind switch
    {
        TaskKind.Outdoor => "Outdoors",
        TaskKind.Exercise => "Exercise",
        TaskKind.Errand => "Errand",
        _ => "Indoors"
    };

    [ObservableProperty]
    public partial bool IsDone { get; set; }

    [ObservableProperty]
    public partial string TimeLabel { get; set; } = "";

    [ObservableProperty]
    public partial WeatherCondition Condition { get; set; }

    [ObservableProperty]
    public partial bool IsNight { get; set; }

    [ObservableProperty]
    public partial string TempLabel { get; set; } = "";

    [ObservableProperty]
    public partial string StatusText { get; set; } = "";

    [ObservableProperty]
    public partial string Advice { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGood), nameof(IsFair), nameof(IsPoor), nameof(IsNeutral))]
    public partial Suitability Status { get; set; }

    public bool IsGood => Status == Suitability.Good;
    public bool IsFair => Status == Suitability.Fair;
    public bool IsPoor => Status == Suitability.Poor;
    public bool IsNeutral => Status == Suitability.Neutral;
}

public partial class PlanDay : ObservableObject
{
    public int Offset { get; init; }
    public required string Name { get; init; }
    public required string ShortName { get; init; }
    public required string DayNumber { get; init; }
    public required string DateLabel { get; init; }
    public WeatherCondition Condition { get; init; }
    public string ConditionText { get; init; } = "";
    public string High { get; init; } = "";
    public string Low { get; init; } = "";
    public string Rain { get; init; } = "";
    public ObservableCollection<PlanTask> Tasks { get; } = [];
    public required ICommand SelectCommand { get; init; }
    public required ICommand OpenCommand { get; init; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial string Progress { get; set; } = "";

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }
}

public sealed class WindowItem
{
    public required string Range { get; init; }
    public WeatherCondition Condition { get; init; }
    public bool IsNight { get; init; }
    public string Detail { get; init; } = "";
    public string RatingText { get; init; } = "";
    public Suitability Rating { get; init; }
    public bool IsGood => Rating == Suitability.Good;
    public bool IsFair => Rating == Suitability.Fair;
    public bool IsPoor => Rating == Suitability.Poor;
}

public partial class PlaceItem : ObservableObject
{
    public required City City { get; init; }
    public required ICommand SelectCommand { get; init; }
    public required ICommand RemoveCommand { get; init; }

    [ObservableProperty]
    public partial string Temp { get; set; } = "";

    [ObservableProperty]
    public partial WeatherCondition Condition { get; set; }

    [ObservableProperty]
    public partial bool IsNight { get; set; }

    [ObservableProperty]
    public partial string LocalTime { get; set; } = "";

    [ObservableProperty]
    public partial string Summary { get; set; } = "";

    [ObservableProperty]
    public partial string HighLow { get; set; } = "";

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}
