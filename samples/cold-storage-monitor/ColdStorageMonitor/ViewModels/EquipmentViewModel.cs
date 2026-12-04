using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ColdStorageMonitor.Models;
using ColdStorageMonitor.Presentation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ColdStorageMonitor.ViewModels;

/// <summary>The Equipment tab: compressor health, site power draw and dock doors.</summary>
public partial class EquipmentViewModel : ViewModelBase
{
    private readonly int _historySamples;

    public EquipmentViewModel(FacilitySpec facility, int historySamples)
    {
        _historySamples = historySamples;
        DemandLimitKw = facility.DemandLimitKw;
        DemandLimitText = $"Demand limit {Format.Number(facility.DemandLimitKw, "0")} kW";
        Compressors = facility.Compressors.Select(c => new CompressorViewModel(c, historySamples)).ToArray();
        Doors = facility.Doors.Select(d => new DockDoorViewModel(d)).ToArray();
        SelectedCompressor = Compressors[0];
    }

    public IReadOnlyList<CompressorViewModel> Compressors { get; }

    public IReadOnlyList<DockDoorViewModel> Doors { get; }

    /// <summary>Total site power, for the power draw chart.</summary>
    public ObservableCollection<TelemetryPoint> PowerHistory { get; } = [];

    public double DemandLimitKw { get; }

    public string DemandLimitText { get; }

    [ObservableProperty]
    public partial CompressorViewModel? SelectedCompressor { get; set; }

    [ObservableProperty]
    public partial string TotalPowerText { get; set; } = "--";

    [ObservableProperty]
    public partial string PeakPowerText { get; set; } = "--";

    [ObservableProperty]
    public partial string RunningText { get; set; } = "--";

    [ObservableProperty]
    public partial string DoorsOpenText { get; set; } = "--";

    [ObservableProperty]
    public partial string FleetHealthText { get; set; } = "--";

    [ObservableProperty]
    public partial double PowerAxisMaximum { get; set; } = 200;

    public void Apply(TelemetryFrame frame)
    {
        foreach (var reading in frame.Compressors)
        {
            Compressors.FirstOrDefault(c => c.Id == reading.Id)?.Apply(reading, frame.Timestamp);
        }

        foreach (var reading in frame.Doors)
        {
            Doors.FirstOrDefault(d => d.Id == reading.Id)?.Apply(reading);
        }

        PowerHistory.Add(new TelemetryPoint(frame.Timestamp, frame.TotalPowerKw));
        if (PowerHistory.Count > _historySamples)
        {
            PowerHistory.RemoveAt(0);
        }

        var peak = PowerHistory.Max(p => p.Value);
        TotalPowerText = Format.Number(frame.TotalPowerKw);
        PeakPowerText = $"Peak {Format.Number(peak)} kW in window";
        PowerAxisMaximum = Math.Ceiling(Math.Max(DemandLimitKw + 15, peak + 10) / 20) * 20;

        var running = Compressors.Count(c => c.Status == CompressorStatus.Running);
        RunningText = $"{running}/{Compressors.Count}";
        DoorsOpenText = $"{Doors.Count(d => d.IsOpen)}/{Doors.Count}";
        FleetHealthText = $"{Format.Number(Compressors.Average(c => c.Health), "0")} %";
    }

    [RelayCommand]
    private void SelectCompressor(CompressorViewModel compressor) => SelectedCompressor = compressor;

    partial void OnSelectedCompressorChanged(CompressorViewModel? oldValue, CompressorViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }
    }
}

public partial class CompressorViewModel : ViewModelBase
{
    public const int SparkSamples = 60;
    private readonly int _historySamples;

    public CompressorViewModel(CompressorSpec spec, int historySamples)
    {
        _historySamples = historySamples;
        Id = spec.Id;
        Model = spec.Model;
        ZoneIds = spec.ZoneIds;
        ServesText = $"Serves {string.Join(", ", spec.ZoneIds)}";
        RatedText = $"{Format.Number(spec.RatedKw, "0")} kW rated";
    }

    public string Id { get; }
    public string Model { get; }
    public IReadOnlyList<string> ZoneIds { get; }
    public string ServesText { get; }
    public string RatedText { get; }

    public ObservableCollection<TelemetryPoint> PowerHistory { get; } = [];

    public ObservableCollection<double> PowerSpark { get; } = [];

    [ObservableProperty]
    public partial CompressorStatus Status { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "IDLE";

    [ObservableProperty]
    public partial Priority Priority { get; set; }

    [ObservableProperty]
    public partial int Health { get; set; } = 100;

    [ObservableProperty]
    public partial string HealthText { get; set; } = "--";

    [ObservableProperty]
    public partial double LoadPercent { get; set; }

    [ObservableProperty]
    public partial string LoadText { get; set; } = "--";

    [ObservableProperty]
    public partial string PowerText { get; set; } = "--";

    [ObservableProperty]
    public partial string SuctionText { get; set; } = "--";

    [ObservableProperty]
    public partial string DischargeText { get; set; } = "--";

    [ObservableProperty]
    public partial string DischargeTempText { get; set; } = "--";

    [ObservableProperty]
    public partial string OilText { get; set; } = "--";

    [ObservableProperty]
    public partial string VibrationText { get; set; } = "--";

    [ObservableProperty]
    public partial string RunHoursText { get; set; } = "--";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public CompressorReading? Latest { get; private set; }

    public void Apply(CompressorReading reading, DateTime time)
    {
        Latest = reading;
        Status = reading.Status;

        // Smooth the score a little so a single load step does not flip the badge.
        var instant = OperatingRules.CompressorHealth(reading);
        Health = reading.Status == CompressorStatus.Fault || PowerHistory.Count == 0
            ? instant
            : (int)Math.Round(Health + (instant - Health) * 0.15);
        Priority = OperatingRules.ClassifyCompressor(reading.Status, Health);

        StatusText = reading.Status switch
        {
            CompressorStatus.Fault => "TRIPPED",
            CompressorStatus.Running when Priority != Priority.None => "DEGRADED",
            CompressorStatus.Running => "RUNNING",
            _ => "IDLE",
        };

        HealthText = reading.Status == CompressorStatus.Fault ? "Offline" : $"{Health} %";
        LoadPercent = reading.LoadPercent;
        LoadText = $"{Format.Number(reading.LoadPercent, "0")} %";
        PowerText = $"{Format.Number(reading.PowerKw)} kW";
        SuctionText = $"{Format.Number(reading.SuctionBar, "0.00")} bar";
        DischargeText = $"{Format.Number(reading.DischargeBar)} bar";
        DischargeTempText = Format.Temp(reading.DischargeTempC);
        OilText = $"{Format.Number(reading.OilPressureBar, "0.00")} bar";
        VibrationText = $"{Format.Number(reading.VibrationMmS)} mm/s";
        RunHoursText = $"{Format.Number(reading.RunHours, "#,0")} h";

        PowerHistory.Add(new TelemetryPoint(time, reading.PowerKw));
        if (PowerHistory.Count > _historySamples)
        {
            PowerHistory.RemoveAt(0);
        }

        PowerSpark.Add(reading.PowerKw);
        if (PowerSpark.Count > SparkSamples)
        {
            PowerSpark.RemoveAt(0);
        }
    }
}

public partial class DockDoorViewModel : ViewModelBase
{
    public DockDoorViewModel(DoorSpec spec)
    {
        Id = spec.Id;
        LaneZoneId = spec.LaneZoneId;
        LaneText = $"Lane to {spec.LaneZoneId}";
    }

    public string Id { get; }
    public string LaneZoneId { get; }
    public string LaneText { get; }

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    public partial double OpenSeconds { get; set; }

    [ObservableProperty]
    public partial Priority Priority { get; set; }

    [ObservableProperty]
    public partial string StateText { get; set; } = "CLOSED";

    [ObservableProperty]
    public partial string OpenText { get; set; } = "Sealed";

    [ObservableProperty]
    public partial string TrailerText { get; set; } = "No trailer on dock";

    public string? Trailer { get; private set; }

    public bool SealEngaged { get; private set; } = true;

    public void Apply(DoorReading reading)
    {
        IsOpen = reading.IsOpen;
        OpenSeconds = reading.OpenSeconds;
        Trailer = reading.Trailer;
        SealEngaged = reading.SealEngaged;
        Priority = OperatingRules.ClassifyDoor(reading.IsOpen, reading.OpenSeconds);

        StateText = !reading.IsOpen ? "CLOSED" : Priority >= Priority.P2 ? "HELD OPEN" : "OPEN";
        OpenText = !reading.IsOpen
            ? "Sealed"
            : $"Open {Format.Duration(reading.OpenSeconds)}{(reading.SealEngaged ? string.Empty : ", seal not engaged")}";
        TrailerText = reading.Trailer is null ? "No trailer on dock" : $"Trailer {reading.Trailer}";
    }
}
