using System;
using System.Threading;
using System.Threading.Tasks;
using ColdStorageMonitor.Models;
using ColdStorageMonitor.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ColdStorageMonitor.ViewModels;

/// <summary>Shell: owns the telemetry feed and hands each frame to the three tabs.</summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly ITelemetryFeed _feed;
    private readonly double _sampleSeconds = ColdStoreSimulator.SampleInterval.TotalSeconds;
    private CancellationTokenSource? _stream;

    public MainViewModel(ITelemetryFeed feed)
    {
        _feed = feed;
        SiteName = feed.Facility.Name;
        Zones = new ZonesViewModel(feed.Facility, ColdStoreSimulator.HistorySamples);
        Equipment = new EquipmentViewModel(feed.Facility, ColdStoreSimulator.HistorySamples);
        Alerts = new AlertsViewModel(feed.Facility, ShowZone);

        foreach (var frame in feed.ReadHistory())
        {
            Apply(frame);
        }
    }

    public string SiteName { get; }

    public ZonesViewModel Zones { get; }

    public AlertsViewModel Alerts { get; }

    public EquipmentViewModel Equipment { get; }

    [ObservableProperty]
    public partial int SelectedTabIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LiveText), nameof(ToggleText))]
    public partial bool IsLive { get; set; }

    [ObservableProperty]
    public partial string ClockText { get; set; } = "--:--:--";

    public string LiveText => IsLive ? "LIVE" : "PAUSED";

    public string ToggleText => IsLive ? "Pause" : "Resume";

    /// <summary>Starts reading the live stream. Safe to call more than once.</summary>
    public void Start()
    {
        if (_stream is not null)
        {
            return;
        }

        _stream = new CancellationTokenSource();
        IsLive = true;
        _ = ReadStreamAsync(_stream.Token);
    }

    public void Stop()
    {
        _stream?.Cancel();
        _stream?.Dispose();
        _stream = null;
        IsLive = false;
    }

    [RelayCommand]
    private void ToggleLive()
    {
        if (IsLive)
        {
            Stop();
        }
        else
        {
            Start();
        }
    }

    private async Task ReadStreamAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var frame in _feed.StreamAsync(cancellationToken))
            {
                Apply(frame);
            }
        }
        catch (OperationCanceledException)
        {
            // Paused by the operator.
        }
    }

    private void Apply(TelemetryFrame frame)
    {
        Zones.Apply(frame, _sampleSeconds);
        Equipment.Apply(frame);
        Alerts.Evaluate(frame.Timestamp, Zones.All, Equipment.Compressors, Equipment.Doors);
        ClockText = Format.Clock(frame.Timestamp);
    }

    private void ShowZone(string zoneId)
    {
        Zones.Show(zoneId);
        SelectedTabIndex = 0;
    }
}
