using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using BedsideMonitor.Controls;
using BedsideMonitor.Simulation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BedsideMonitor.ViewModels;

/// <summary>The strict colour identity of each physiological parameter, and the alarm colours.</summary>
public static class Palette
{
    public static readonly Color Ecg = Color.Parse("#00FF5A");
    public static readonly Color Spo2 = Color.Parse("#00E5FF");
    public static readonly Color Art = Color.Parse("#FF3040");
    public static readonly Color Resp = Color.Parse("#FFE600");
    public static readonly Color Temp = Color.Parse("#B9A3FF");

    public static readonly Color AlarmHigh = Color.Parse("#FF1A2B");
    public static readonly Color AlarmMedium = Color.Parse("#FFD400");
    public static readonly Color AlarmTechnical = Color.Parse("#4FB3FF");

    public static readonly IBrush Black = Brushes.Black;
    public static readonly IBrush White = Brushes.White;
    public static readonly IBrush Neutral = new SolidColorBrush(Color.Parse("#8C8C8C")).ToImmutable();
    public static readonly IBrush Ok = new SolidColorBrush(Color.Parse("#39D98A")).ToImmutable();

    public static readonly IBrush AlarmHighBrush = new SolidColorBrush(AlarmHigh).ToImmutable();
    public static readonly IBrush AlarmHighDimBrush = new SolidColorBrush(Color.Parse("#6E0A12")).ToImmutable();
    public static readonly IBrush AlarmMediumBrush = new SolidColorBrush(AlarmMedium).ToImmutable();
    public static readonly IBrush AlarmMediumDimBrush = new SolidColorBrush(Color.Parse("#8C7400")).ToImmutable();
    public static readonly IBrush AlarmTechnicalBrush = new SolidColorBrush(AlarmTechnical).ToImmutable();

    public static Color ColorFor(AlarmPriority priority) => priority switch
    {
        AlarmPriority.High => AlarmHigh,
        AlarmPriority.Medium => AlarmMedium,
        AlarmPriority.Technical => AlarmTechnical,
        _ => Color.Parse("#8C8C8C")
    };

    public static IBrush BrushFor(AlarmPriority priority) => priority switch
    {
        AlarmPriority.High => AlarmHighBrush,
        AlarmPriority.Medium => AlarmMediumBrush,
        AlarmPriority.Technical => AlarmTechnicalBrush,
        _ => Neutral
    };
}

/// <summary>One horizontal monitoring channel: waveform on the left, numerics on the right.</summary>
public partial class ChannelViewModel : ViewModelBase
{
    private readonly double _baseWeight;

    public ChannelViewModel(MainViewModel root, string key, string title, VitalParam param, Color color,
        double baseWeight, int order)
    {
        Root = root;
        Key = key;
        Title = title;
        Param = param;
        Color = color;
        Brush = new SolidColorBrush(color).ToImmutable();
        DimBrush = new SolidColorBrush(Color.FromArgb(0xA6, color.R, color.G, color.B)).ToImmutable();
        FaintBrush = new SolidColorBrush(Color.FromArgb(0x38, color.R, color.G, color.B)).ToImmutable();
        _baseWeight = baseWeight;
        Order = order;
        Weight = baseWeight;
    }

    public MainViewModel Root { get; }
    public string Key { get; }
    public string Title { get; }
    public VitalParam Param { get; }
    public Color Color { get; }
    public IBrush Brush { get; }
    public IBrush DimBrush { get; }
    public IBrush FaintBrush { get; }

    // ---- layout ---------------------------------------------------------------
    [ObservableProperty] public partial int Order { get; set; }
    [ObservableProperty] public partial double Weight { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisibilityCaption))]
    public partial bool IsShown { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExpandCaption))]
    public partial bool IsExpanded { get; set; }

    public string VisibilityCaption => IsShown ? "HIDE" : "SHOW";
    public string ExpandCaption => IsExpanded ? "REDUCE" : "EXPAND";

    partial void OnIsExpandedChanged(bool value) => Weight = _baseWeight * (value ? 2.6 : 1);

    // ---- waveform ----------------------------------------------------------------
    [ObservableProperty] public partial IReadOnlyList<WaveTrace> Traces { get; set; } = [];
    [ObservableProperty] public partial double Speed { get; set; } = 25;
    [ObservableProperty] public partial string Subtitle { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; } = "";

    public bool HasStatus => StatusText.Length > 0;

    // ---- numerics ----------------------------------------------------------------
    [ObservableProperty] public partial string Value1 { get; set; } = "--";
    [ObservableProperty] public partial string Value2 { get; set; } = "--";
    [ObservableProperty] public partial string Value3 { get; set; } = "--";
    [ObservableProperty] public partial string Detail { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<double> Spark { get; set; } = [];

    public string LimitHigh { get; init; } = "";
    public string LimitLow { get; init; } = "";
    public string Unit { get; init; } = "";
    public string NumericLabel { get; init; } = "";

    // The sparkline glides from its previous shape to the new one instead of
    // jumping, by interpolating the whole data set over a few frames.
    private double[] _sparkFrom = [], _sparkTo = [];
    private double _sparkT = 1;

    public void SetSparkTarget(double[] target, bool animate)
    {
        if (!animate || Spark.Count != target.Length)
        {
            _sparkTo = target;
            _sparkT = 1;
            Spark = target;
            return;
        }

        _sparkFrom = [.. Spark];
        _sparkTo = target;
        _sparkT = 0;
    }

    public void StepSpark(double dt)
    {
        if (_sparkT >= 1) return;
        _sparkT = Math.Min(1, _sparkT + dt / 0.45);
        if (_sparkT >= 1)
        {
            Spark = _sparkTo;
            return;
        }

        var e = 1 - Math.Pow(1 - _sparkT, 3);
        var frame = new double[_sparkTo.Length];
        for (var i = 0; i < frame.Length; i++)
            frame[i] = _sparkFrom[i] + (_sparkTo[i] - _sparkFrom[i]) * e;
        Spark = frame;
    }

    // ---- alarm boundary -----------------------------------------------------------
    [ObservableProperty] public partial bool FrameVisible { get; set; }
    [ObservableProperty] public partial IBrush FrameBrush { get; set; } = Brushes.Transparent;
    [ObservableProperty] public partial double FrameOpacity { get; set; } = 1;
    [ObservableProperty] public partial bool IsInAlarm { get; set; }

    [RelayCommand]
    private void ToggleExpand() => Root.ToggleExpand(this);

    [RelayCommand]
    private void MoveUp() => Root.Move(this, -1);

    [RelayCommand]
    private void MoveDown() => Root.Move(this, 1);

    [RelayCommand]
    private void ToggleShown() => Root.ToggleShown(this);
}

/// <summary>A point on a trend chart. X is the position inside the visible range, 0 to 1.</summary>
public sealed class TrendPoint
{
    // The charts read X and Value by name through reflection. Nothing else
    // calls the getters, so without this the trimmer removes them and the
    // published charts come up empty.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TrendPoint))]
    public TrendPoint(double x, double value)
    {
        X = x;
        Value = value;
    }

    public double X { get; }
    public double Value { get; }
}

public partial class ScenarioViewModel(Scenario scenario) : ViewModelBase
{
    public Scenario Scenario { get; } = scenario;
    public string Name => Scenario.Name;
    public string Summary => Scenario.Summary;

    public string Targets =>
        $"HR {Scenario.Hr:0}   SpO2 {(Scenario.Spo2SensorOff ? "--" : Scenario.Spo2.ToString("0"))}   " +
        $"ART {Scenario.Sys:0}/{Scenario.Dia:0}   RR {Scenario.Rr:0}   T {Scenario.Temp:0.0}";

    [ObservableProperty] public partial bool IsActive { get; set; }
}

public sealed class LogItemViewModel(AlarmLogEntry entry)
{
    public AlarmLogEntry Entry { get; } = entry;
    public string Time { get; } = entry.Time.ToString("HH:mm:ss");
    public string Date { get; } = entry.Time.ToString("dd MMM").ToUpperInvariant();
    public string Text { get; } = entry.Text;

    public string Tag { get; } = entry.Kind switch
    {
        LogKind.Alarm => entry.Priority switch
        {
            AlarmPriority.High => "HIGH",
            AlarmPriority.Medium => "MED",
            _ => "TECH"
        },
        LogKind.Resolved => "END",
        LogKind.Acknowledge => "ACK",
        LogKind.Audio => "AUDIO",
        LogKind.Scenario => "SIM",
        LogKind.Mark => "MARK",
        _ => "INFO"
    };

    public IBrush TagBrush { get; } = entry.Kind == LogKind.Alarm
        ? Palette.BrushFor(entry.Priority)
        : entry.Kind == LogKind.Mark ? Palette.White : Palette.Neutral;

    public IBrush TextBrush { get; } = entry.Kind == LogKind.Alarm ? Palette.White : Palette.Neutral;
}

/// <summary>One choice in a segmented control (sweep speed, gain, lead, time range).</summary>
public partial class OptionViewModel(string label, Action<OptionViewModel> select) : ViewModelBase
{
    public string Label { get; } = label;
    public double Value { get; init; }

    [ObservableProperty] public partial bool IsActive { get; set; }

    [RelayCommand]
    private void Select() => select(this);
}

/// <summary>One of the synchronised charts in trends mode.</summary>
public partial class TrendRowViewModel(string title, string unit, Color color, double min, double max, double step)
    : ViewModelBase
{
    public string Title { get; } = title;
    public string Unit { get; } = unit;
    public Color Color { get; } = color;
    public IBrush Brush { get; } = new SolidColorBrush(color).ToImmutable();
    public double Min { get; } = min;
    public double Max { get; } = max;
    public double Step { get; } = step;
    public bool IsLast { get; init; }
    public required MainViewModel Root { get; init; }

    [ObservableProperty] public partial IReadOnlyList<TrendPoint>? Series1 { get; set; }
    [ObservableProperty] public partial IReadOnlyList<TrendPoint>? Series2 { get; set; }
    [ObservableProperty] public partial IReadOnlyList<TrendPoint>? Series3 { get; set; }
    [ObservableProperty] public partial string ValueA { get; set; } = "--";
    [ObservableProperty] public partial string ValueB { get; set; } = "--";
}
