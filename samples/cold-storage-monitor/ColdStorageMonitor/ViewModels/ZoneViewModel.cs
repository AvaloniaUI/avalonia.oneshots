using System;
using System.Collections.ObjectModel;
using System.Linq;
using ColdStorageMonitor.Models;
using ColdStorageMonitor.Presentation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ColdStorageMonitor.ViewModels;

/// <summary>Live state of one temperature zone: current reading, priority, history and rack fill.</summary>
public partial class ZoneViewModel : ViewModelBase
{
    public const int SparkSamples = 60;
    private const int TrendSamples = 15;

    private readonly int _historySamples;
    private double _secondsOutOfRange;

    public ZoneViewModel(ZoneSpec spec, int historySamples)
    {
        _historySamples = historySamples;
        Id = spec.Id;
        Name = spec.Name;
        Kind = spec.Kind;
        Setpoint = spec.Setpoint;
        LowLimit = spec.LowLimit;
        HighLimit = spec.HighLimit;
        CompressorId = spec.CompressorId;
        Aisles = new ObservableCollection<AisleViewModel>(spec.Aisles.Select(a => new AisleViewModel(a)));
        AxisMinimum = spec.LowLimit - 1;
        AxisMaximum = spec.HighLimit + 1;
    }

    public string Id { get; }
    public string Name { get; }
    public ZoneKind Kind { get; }
    public double Setpoint { get; }
    public double LowLimit { get; }
    public double HighLimit { get; }
    public string CompressorId { get; }

    public string KindText => Kind switch
    {
        ZoneKind.Freezer => "FREEZER",
        ZoneKind.Chiller => "CHILLER",
        ZoneKind.Pharma => "PHARMA",
        _ => "DOCK",
    };

    public string SetpointText => $"Setpoint {Format.Temp(Setpoint)}";
    public string RangeText => $"{Format.Number(LowLimit)} to {Format.Number(HighLimit)} °C";
    public string HighLimitText => $"High limit {Format.Number(HighLimit)}";
    public string LowLimitText => $"Low limit {Format.Number(LowLimit)}";

    /// <summary>Temperature trace for the detail chart.</summary>
    public ObservableCollection<TelemetryPoint> History { get; } = [];

    /// <summary>Last minute of readings for the card sparkline.</summary>
    public ObservableCollection<double> Spark { get; } = [];

    public ObservableCollection<AisleViewModel> Aisles { get; }

    [ObservableProperty]
    public partial double Temperature { get; set; }

    [ObservableProperty]
    public partial string TemperatureText { get; set; } = "--";

    [ObservableProperty]
    public partial string HumidityText { get; set; } = "--";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExcursion))]
    public partial Priority Priority { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "IN RANGE";

    [ObservableProperty]
    public partial string ExcursionText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PlantText { get; set; } = "Idle";

    [ObservableProperty]
    public partial string DoorText { get; set; } = "Doors closed";

    [ObservableProperty]
    public partial string TrendText { get; set; } = "Steady";

    [ObservableProperty]
    public partial string MinText { get; set; } = "--";

    [ObservableProperty]
    public partial string MaxText { get; set; } = "--";

    [ObservableProperty]
    public partial string AverageText { get; set; } = "--";

    [ObservableProperty]
    public partial double OccupancyPercent { get; set; }

    [ObservableProperty]
    public partial string OccupancyText { get; set; } = "--";

    [ObservableProperty]
    public partial double AxisMinimum { get; set; }

    [ObservableProperty]
    public partial double AxisMaximum { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public bool IsExcursion => Priority >= Priority.P2;

    public double SecondsOutOfRange => _secondsOutOfRange;

    public double Deviation => OperatingRules.Deviation(Temperature, LowLimit, HighLimit);

    public void Apply(ZoneReading reading, DateTime time, double sampleSeconds, bool plantOffline = false)
    {
        Temperature = reading.Temperature;
        TemperatureText = Format.Number(reading.Temperature);
        HumidityText = $"{Format.Number(reading.Humidity, "0")} % RH";

        History.Add(new TelemetryPoint(time, reading.Temperature));
        if (History.Count > _historySamples)
        {
            History.RemoveAt(0);
        }

        Spark.Add(reading.Temperature);
        if (Spark.Count > SparkSamples)
        {
            Spark.RemoveAt(0);
        }

        var deviation = Deviation;
        _secondsOutOfRange = deviation > 0 ? _secondsOutOfRange + sampleSeconds : 0;
        Priority = OperatingRules.ClassifyTemperature(reading.Temperature, LowLimit, HighLimit, _secondsOutOfRange);

        StatusText = Priority switch
        {
            Priority.P1 => "P1 CRITICAL",
            Priority.P2 => "P2 EXCURSION",
            Priority.P3 => "P3 NEAR LIMIT",
            _ => "IN RANGE",
        };

        if (deviation > 0)
        {
            var side = reading.Temperature > HighLimit ? "above high limit" : "below low limit";
            ExcursionText = $"{Format.Number(deviation)} °C {side} for {Format.Duration(_secondsOutOfRange)}";
        }
        else
        {
            var headroom = Math.Min(HighLimit - reading.Temperature, reading.Temperature - LowLimit);
            ExcursionText = $"{Format.Number(headroom)} °C inside the nearest limit";
        }

        PlantText = plantOffline ? "No cooling"
            : reading.Defrosting ? "Defrost cycle"
            : reading.Cooling ? "Cooling"
            : "Holding";
        DoorText = reading.OpenDoors switch
        {
            0 => "Doors closed",
            1 => "1 door open",
            _ => $"{reading.OpenDoors} doors open",
        };

        UpdateStatistics();
    }

    public void ApplyRacks(RackReading racks)
    {
        var used = 0;
        var capacity = 0;
        for (var i = 0; i < Aisles.Count && i < racks.UsedByAisle.Count; i++)
        {
            Aisles[i].Used = racks.UsedByAisle[i];
            used += racks.UsedByAisle[i];
            capacity += Aisles[i].Capacity;
        }

        OccupancyPercent = capacity == 0 ? 0 : Math.Round(100.0 * used / capacity, 1);
        OccupancyText = $"{used} of {capacity} pallet positions";
    }

    private void UpdateStatistics()
    {
        var min = double.MaxValue;
        var max = double.MinValue;
        var sum = 0.0;
        foreach (var point in History)
        {
            min = Math.Min(min, point.Value);
            max = Math.Max(max, point.Value);
            sum += point.Value;
        }

        MinText = Format.Temp(min);
        MaxText = Format.Temp(max);
        AverageText = Format.Temp(sum / History.Count);

        // Keep both limits on screen, and grow the axis when an excursion runs past them.
        AxisMinimum = Math.Floor(Math.Min(LowLimit, min) - 1);
        AxisMaximum = Math.Ceiling(Math.Max(HighLimit, max) + 1);

        if (History.Count > TrendSamples)
        {
            var then = History[History.Count - 1 - TrendSamples].Value;
            var perMinute = (Temperature - then) / TrendSamples * 60;
            TrendText = Math.Abs(perMinute) < 0.3
                ? "Steady"
                : $"{(perMinute > 0 ? "Rising" : "Falling")} {Format.Number(Math.Abs(perMinute))} °C/min";
        }
    }
}

public partial class AisleViewModel : ViewModelBase
{
    public AisleViewModel(AisleSpec spec)
    {
        Name = spec.Name;
        Capacity = spec.Capacity;
    }

    public string Name { get; }
    public int Capacity { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percent), nameof(Text), nameof(Level))]
    public partial int Used { get; set; }

    public double Percent => Capacity == 0 ? 0 : 100.0 * Used / Capacity;

    public string Text => $"{Used}/{Capacity}";

    /// <summary>Reuses the alert colours: nearly full is a warning, filling up is advisory.</summary>
    public Priority Level => Percent >= 92 ? Priority.P2 : Percent >= 80 ? Priority.P3 : Priority.None;
}
