using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using ChargingKiosk.Simulation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ChargingKiosk.ViewModels;

public enum Screen
{
    Welcome,
    Connector,
    Plug,
    Preferences,
    Payment,
    Charging,
    Complete,
    Pricing,
    Station,
    History
}

/// <summary>What the page host shows. A new instance per navigation drives the page transition.</summary>
public sealed record ScreenRoute(Screen Screen, MainViewModel Vm);

public enum BayStatus
{
    Available,
    Occupied,
    Unavailable
}

public enum PlugStage
{
    Waiting,
    Handshake,
    Ready
}

public enum PayStage
{
    Choose,
    Authorising,
    Approved
}

public enum FaultKind
{
    None,
    Disconnected,
    Interrupted
}

public partial class ConnectorVm : ObservableObject
{
    public ConnectorVm(string id, string typeName, double ratedKw, BayStatus status)
    {
        Id = id;
        TypeName = typeName;
        RatedKw = ratedKw;
        Status = status;
    }

    public string Id { get; }
    public string TypeName { get; }
    public double RatedKw { get; }
    public string RatedText => $"{RatedKw:0} kW";
    public string Title => $"Connector {Id}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAvailable), nameof(IsOccupied), nameof(IsUnavailable), nameof(StatusText), nameof(StatusDetail))]
    public partial BayStatus Status { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public bool IsAvailable => Status == BayStatus.Available;
    public bool IsOccupied => Status == BayStatus.Occupied;
    public bool IsUnavailable => Status == BayStatus.Unavailable;

    public string StatusText => Status switch
    {
        BayStatus.Available => "Available",
        BayStatus.Occupied => "In use",
        _ => "Out of service"
    };

    public string StatusDetail => Status switch
    {
        BayStatus.Available => "Ready when you are",
        BayStatus.Occupied => "Another driver is charging here",
        _ => "A technician is on the way"
    };
}

public partial class BayVm : ObservableObject
{
    public BayVm(int number, BayStatus status)
    {
        Number = number;
        Status = status;
    }

    public int Number { get; }
    public string Label => Number.ToString("00");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAvailable), nameof(IsOccupied), nameof(IsUnavailable))]
    public partial BayStatus Status { get; set; }

    public bool IsAvailable => Status == BayStatus.Available;
    public bool IsOccupied => Status == BayStatus.Occupied;
    public bool IsUnavailable => Status == BayStatus.Unavailable;
}

public partial class ChipVm : ObservableObject
{
    public ChipVm(string label, double value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }
    public double Value { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public partial class VehicleOptionVm : ObservableObject
{
    public VehicleOptionVm(VehicleProfile profile) => Profile = profile;

    public VehicleProfile Profile { get; }
    public VehicleKind Kind => Profile.Kind;
    public string Name => Profile.Name;
    public string Spec => $"{Profile.CapacityKwh:0} kWh · {Profile.PeakKw:0} kW";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>One hour of the tariff timeline. The chart reads Label, Price and Brush by name.</summary>
public sealed class TariffHour
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TariffHour))]
    public TariffHour(int hour, double price, bool isPeak, IBrush brush)
    {
        Hour = hour;
        Label = hour.ToString("00");
        Price = price;
        IsPeak = isPeak;
        Brush = brush;
    }

    public int Hour { get; }
    public string Label { get; }
    public double Price { get; }
    public bool IsPeak { get; }
    public IBrush Brush { get; }
}

/// <summary>One sample of the charging curve. The chart reads Label, Delivered and Projected by name.</summary>
public sealed class CurvePoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(CurvePoint))]
    public CurvePoint(double minutes, double delivered, double projected, double soc)
    {
        Minutes = minutes;
        Label = minutes.ToString("0");
        Delivered = delivered;
        Projected = projected;
        Soc = soc;
    }

    public double Minutes { get; }
    public string Label { get; }
    public double Delivered { get; }
    public double Projected { get; }
    public double Soc { get; }
}

/// <summary>One bar of the session history chart. The chart reads Label, Kwh and Brush by name.</summary>
public sealed class HistoryBar
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(HistoryBar))]
    public HistoryBar(string label, double kwh, IBrush brush)
    {
        Label = label;
        Kwh = kwh;
        Brush = brush;
    }

    public string Label { get; }
    public double Kwh { get; }
    public IBrush Brush { get; }
}

public sealed record Amenity(string Name, string Detail, string Glyph)
{
    /// <summary>Parsed once here so the view binds a geometry, not a string that needs a type converter.</summary>
    public Geometry Icon { get; } = Geometry.Parse(Glyph);
}

public partial class ReceiptVm : ObservableObject
{
    public required string Number { get; init; }
    public required string DateText { get; init; }
    public required string ShortDate { get; init; }
    public required string TimeText { get; init; }
    public required string DurationText { get; init; }
    public required string VehicleText { get; init; }
    public required VehicleKind Kind { get; init; }
    public required string ConnectorText { get; init; }
    public required double EnergyKwh { get; init; }
    public required double RangeKm { get; init; }
    public required double Total { get; init; }
    public required string SocText { get; init; }
    public required string PeakText { get; init; }
    public required string AvgPriceText { get; init; }
    public required string MethodText { get; init; }

    public string EnergyText => $"{EnergyKwh:0.0} kWh";
    public string RangeText => $"+{RangeKm:0} km";
    public string TotalText => $"€{Total:0.00}";
    public string NetText => $"€{Total / 1.25:0.00}";
    public string VatText => $"€{Total - Total / 1.25:0.00}";
    public string StationText => "Volthavn Nordkaia · Unit NK-07";

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }
}
