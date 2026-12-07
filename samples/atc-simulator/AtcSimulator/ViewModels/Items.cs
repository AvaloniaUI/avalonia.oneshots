using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AtcSimulator.Simulation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtcSimulator.ViewModels;

public enum RadarTool { Select, Measure, Sector }
public enum StripBay { Arrival, Departure, Transit, Completed }

/// <summary>Shared brushes for the instrument panels. Amber and red are used for traffic alerts only.</summary>
public static class Ink
{
    public static readonly IBrush Ivory = Make("#EDE6D3");
    public static readonly IBrush IvoryDim = Make("#A8A493");
    public static readonly IBrush Mint = Make("#B9F2D4");
    public static readonly IBrush Slate = Make("#8894A0");
    public static readonly IBrush GeoBlue = Make("#7FA0B8");
    public static readonly IBrush Amber = Make("#EDA63A");
    public static readonly IBrush Red = Make("#E5533F");
    public static readonly IBrush BayArrival = Make("#5B83A6");
    public static readonly IBrush BayDeparture = Make("#5C9A78");
    public static readonly IBrush BayTransit = Make("#8882AE");
    public static readonly IBrush BayDone = Make("#8E8C7E");
    public static readonly IBrush Graphite = Make("#3A3F45");
    public static readonly IBrush PenBlue = Make("#234684");

    private static IBrush Make(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));

    public static IBrush Bay(StripBay bay) => bay switch
    {
        StripBay.Arrival => BayArrival,
        StripBay.Departure => BayDeparture,
        StripBay.Transit => BayTransit,
        _ => BayDone,
    };
}

/// <summary>One point of a chart series. The chart reads both properties by name.</summary>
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

/// <summary>One option of a mutually exclusive set, shown as a square button.</summary>
public sealed partial class ChoiceViewModel : ObservableObject
{
    private readonly Action _pick;

    public ChoiceViewModel(string label, Action pick, string detail = "")
    {
        Label = label;
        Detail = detail;
        _pick = pick;
    }

    public string Label { get; }
    public string Detail { get; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    [RelayCommand]
    private void Pick() => _pick();
}

/// <summary>A label and a live value in one of the detail tables.</summary>
public sealed partial class FieldViewModel : ObservableObject
{
    public FieldViewModel(string label) => Label = label;

    public string Label { get; }

    [ObservableProperty]
    public partial string Value { get; set; } = "-";
}

public sealed partial class EventViewModel : ObservableObject
{
    private readonly Action<int> _select;

    public EventViewModel(SimEvent e, Action<int> select)
    {
        _select = select;
        FlightId = e.FlightId;
        Time = SimEngine.Hms(e.Clock);
        Text = e.Text;
        (Tag, Brush) = e.Kind switch
        {
            EventKind.System => ("SYS", Ink.Slate),
            EventKind.Departure => ("DEP", Ink.Ivory),
            EventKind.Arrival => ("ARR", Ink.Ivory),
            EventKind.Level => ("LVL", Ink.Ivory),
            EventKind.Handoff => ("HND", Ink.IvoryDim),
            EventKind.Weather => ("WX ", Ink.GeoBlue),
            EventKind.Hold => ("HLD", Ink.Mint),
            EventKind.AlertAmber => ("MTCD", Ink.Amber),
            EventKind.AlertRed => ("STCA", Ink.Red),
            _ => ("INF", Ink.IvoryDim),
        };
    }

    public int FlightId { get; }
    public string Time { get; }
    public string Tag { get; }
    public string Text { get; }
    public IBrush Brush { get; }

    [RelayCommand]
    private void Select()
    {
        if (FlightId >= 0) _select(FlightId);
    }
}

/// <summary>A paper-style flight progress strip.</summary>
public sealed partial class FlightStripViewModel : ObservableObject
{
    public FlightStripViewModel(Flight f, StripBay bay)
    {
        Flight = f;
        Id = f.Id;
        Bay = bay;
        Callsign = f.Callsign;
        TypeText = $"{f.Type.Code}/{f.Type.Wake}";
        Squawk = f.Squawk;
        Dep = f.DepCode;
        Arr = f.ArrCode;
        var names = new System.Collections.Generic.List<string>();
        foreach (var rp in f.Route)
            if (rp.IsFix) names.Add(rp.Name);
        RouteText = string.Join(" ", names);
        MarkerBrush = Ink.Bay(bay);
    }

    public Flight Flight { get; }
    public int Id { get; }
    public string Callsign { get; }
    public string TypeText { get; }
    public string Squawk { get; }
    public string Dep { get; }
    public string Arr { get; }
    public string RouteText { get; }

    [ObservableProperty] public partial StripBay Bay { get; set; }
    [ObservableProperty] public partial string Level { get; set; } = "";
    [ObservableProperty] public partial string Cleared { get; set; } = "";
    [ObservableProperty] public partial string Fix { get; set; } = "";
    [ObservableProperty] public partial string Eta { get; set; } = "";
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial IBrush MarkerBrush { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsDone { get; set; }
}

/// <summary>A pinned aircraft shown in the monitor stack over the radar.</summary>
public sealed partial class PinnedViewModel : ObservableObject
{
    private readonly Action<int> _select, _unpin;

    public PinnedViewModel(int id, string callsign, Action<int> select, Action<int> unpin)
    {
        Id = id;
        Callsign = callsign;
        _select = select;
        _unpin = unpin;
    }

    public int Id { get; }
    public string Callsign { get; }

    [ObservableProperty] public partial string Line1 { get; set; } = "";
    [ObservableProperty] public partial string Line2 { get; set; } = "";
    [ObservableProperty] public partial IBrush Brush { get; set; } = Ink.Ivory;

    [RelayCommand]
    private void Select() => _select(Id);

    [RelayCommand]
    private void Unpin() => _unpin(Id);
}
