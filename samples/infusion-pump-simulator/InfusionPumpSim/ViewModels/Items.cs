using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using InfusionPumpSim.Simulation;

namespace InfusionPumpSim.ViewModels;

public static class Fmt
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Num(double v, string format = "0.0") => v.ToString(format, Inv);

    /// <summary>Session time as T+h:mm.</summary>
    public static string Session(double seconds)
    {
        int m = (int)Math.Floor(Math.Max(0, seconds) / 60);
        return $"T+{m / 60}:{m % 60:00}";
    }

    public static string SessionShort(double seconds)
    {
        int m = (int)Math.Floor(Math.Max(0, seconds) / 60);
        return $"{m / 60}:{m % 60:00}";
    }

    /// <summary>The simulated wall clock. Every session starts at 08:00.</summary>
    public static string Clock(double seconds)
    {
        int m = (8 * 60 + (int)Math.Floor(Math.Max(0, seconds) / 60)) % (24 * 60);
        return $"{m / 60:00}:{m % 60:00}";
    }

    public static string Duration(double seconds)
    {
        int m = (int)Math.Round(Math.Max(0, seconds) / 60);
        if (m < 1) return "under 1 min";
        return m < 60 ? $"{m} min" : $"{m / 60} h {m % 60:00} min";
    }
}

/// <summary>One sampled moment of session history, read by the charts through property paths.</summary>
public sealed class HistoryPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(HistoryPoint))]
    public HistoryPoint()
    {
    }

    public string Label { get; set; } = "";
    public double RateA { get; set; }
    public double RateB { get; set; }
    public double VolA { get; set; }
    public double VolB { get; set; }
    public double PresA { get; set; }
    public double PresB { get; set; }
    public int SampleIndex { get; set; }
}

/// <summary>One point of the profile preview chart.</summary>
public sealed class PreviewPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(PreviewPoint))]
    public PreviewPoint()
    {
    }

    public string Label { get; set; } = "";
    public double Value { get; set; }
}

public partial class SegmentViewModel : ObservableObject
{
    [ObservableProperty] private double _minutes;
    [ObservableProperty] private double _rate;

    public SegmentViewModel(double minutes, double rate)
    {
        _minutes = minutes;
        _rate = rate;
    }
}

public sealed class EventItem
{
    public string TimeText { get; init; } = "";
    public string ClockText { get; init; } = "";
    public string Text { get; init; } = "";
    public IBrush Dot { get; init; } = Brushes.Gray;
    public double Time { get; init; }
}

public readonly record struct TimelineMark(double Time, Severity Severity);

public partial class TelemetryRow : ObservableObject
{
    [ObservableProperty] private string _label = "";
    [ObservableProperty] private string _value = "";
}

public partial class SubsystemViewModel : ObservableObject
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Short { get; init; } = "";
    public string Blurb { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }

    [ObservableProperty] private IBrush _led = Brushes.Gray;
    [ObservableProperty] private string _stateText = "";
    [ObservableProperty] private bool _isSelected;
}

public partial class ScenarioOption : ObservableObject
{
    public ScenarioKind Kind { get; init; }
    public string Title { get; init; } = "";
    public string Blurb { get; init; } = "";
    [ObservableProperty] private bool _isActive;
}

public partial class DemoProfileOption : ObservableObject
{
    public DemoProfile Profile { get; init; } = DemoProfiles.All[0];
    public string Name => Profile.Name;
    public string Kind => Profile.Kind;
    public string Blurb => Profile.Blurb;
    [ObservableProperty] private bool _isActive;
}

public partial class FluidOption : ObservableObject
{
    public string Id { get; init; } = "";
    [ObservableProperty] private bool _isActive;
}
