using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HarborRadar.Models;
using HarborRadar.Services;

namespace HarborRadar.ViewModels;

/// <summary>The station: connects to the harbour backend, follows its live feed and owns what the operator has chosen.</summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly IHarborBackend _backend;
    private readonly IPhosphorTheme _theme;
    private readonly Dictionary<int, VesselViewModel> _vessels;
    private CancellationTokenSource? _stream;
    private bool _loading = true;
    private string _storeName = "STORE";

    public MainViewModel(IHarborBackend backend, IPhosphorTheme theme)
    {
        _backend = backend;
        _theme = theme;
        _vessels = backend.Fleet.ToDictionary(info => info.Mmsi, info => new VesselViewModel(info));
    }

    public string StationName => HarborChart.StationName;

    /// <summary>Vessels inside radar coverage, in the order they were last sorted or picked up.</summary>
    public ObservableCollection<VesselViewModel> Contacts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial VesselViewModel? SelectedVessel { get; set; }

    public bool HasSelection => SelectedVessel is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RangeText), nameof(RingText))]
    [NotifyCanExecuteChangedFor(nameof(RangeUpCommand), nameof(RangeDownCommand))]
    public partial double RangeNm { get; set; } = 6;

    public string RangeText => Format.Range(RangeNm) + " NM";

    public string RingText => "RINGS " + Format.Range(RangeNm / 3) + " NM";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGreen))]
    public partial bool IsAmber { get; set; }

    public bool IsGreen => !IsAmber;

    [ObservableProperty]
    public partial string ClockText { get; set; } = "--:--:--Z";

    [ObservableProperty]
    public partial string LinkText { get; set; } = "CONNECTING";

    [ObservableProperty]
    public partial bool IsLive { get; set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [ObservableProperty]
    public partial string SyncText { get; set; } = "PULL DOWN TO RE-SYNC";

    [ObservableProperty]
    public partial string StoreText { get; set; } = "OPENING STORE";

    [ObservableProperty]
    public partial string ContactCountText { get; set; } = "0";

    [ObservableProperty]
    public partial string UnderwayText { get; set; } = "0 UNDERWAY";

    [ObservableProperty]
    public partial string DistressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasDistress { get; set; }

    /// <summary>Connects, shows the stored picture, then follows the live feed until stopped.</summary>
    public async Task StartAsync()
    {
        if (_stream is not null)
        {
            return;
        }

        _stream = new CancellationTokenSource();
        try
        {
            var session = await _backend.ConnectAsync();
            _storeName = session.StoreName;

            IsAmber = session.Settings.Theme == "amber";
            _theme.Apply(IsAmber ? Phosphor.Amber : Phosphor.Green);
            if (HarborChart.Ranges.Contains(session.Settings.RangeNm))
            {
                RangeNm = session.Settings.RangeNm;
            }

            _loading = false;

            Show(session.Snapshot);
            ClockText = Format.Clock(DateTime.UtcNow);
            SyncText = "PULL DOWN TO RE-SYNC";
            StoreText = session.Restored
                ? $"{_storeName} · RESTORED {session.Snapshot.Vessels.Count} TRACKS FROM {Format.Clock(session.Snapshot.SavedAt)}"
                : $"{_storeName} · NEW PLOT STARTED {Format.Clock(session.Snapshot.SavedAt)}";
            LinkText = "LIVE";
            IsLive = true;

            await foreach (var frame in _backend.StreamAsync(_stream.Token))
            {
                Apply(frame);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped on purpose.
        }
        finally
        {
            IsLive = false;
            LinkText = "OFFLINE";
        }
    }

    public void Stop() => _stream?.Cancel();

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (_loading || IsRefreshing)
        {
            return;
        }

        IsRefreshing = true;
        SyncText = "SYNCING WITH HARBOUR FEED";
        try
        {
            var snapshot = await _backend.RefreshAsync();
            Show(snapshot);
            SyncText = $"SYNCED {Format.Clock(snapshot.SavedAt)} · PULL DOWN TO RE-SYNC";
            StoreText = $"{_storeName} · SAVED {Format.Clock(snapshot.SavedAt)}";
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRangeUp))]
    private void RangeUp() => StepRange(1);

    [RelayCommand(CanExecute = nameof(CanRangeDown))]
    private void RangeDown() => StepRange(-1);

    private bool CanRangeUp() => RangeNm < HarborChart.Ranges[^1];

    private bool CanRangeDown() => RangeNm > HarborChart.Ranges[0];

    [RelayCommand]
    private void UseGreen() => IsAmber = false;

    [RelayCommand]
    private void UseAmber() => IsAmber = true;

    [RelayCommand]
    private void ClearSelection() => SelectedVessel = null;

    partial void OnIsAmberChanged(bool value)
    {
        if (_loading)
        {
            return;
        }

        _theme.Apply(value ? Phosphor.Amber : Phosphor.Green);
        SaveSettings();
    }

    partial void OnRangeNmChanged(double value)
    {
        if (!_loading)
        {
            SaveSettings();
        }
    }

    partial void OnSelectedVesselChanged(VesselViewModel? oldValue, VesselViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is null)
        {
            return;
        }

        newValue.IsSelected = true;

        // Picked from the list while off the edge of the scope: open the range out to show it.
        if (newValue.DistanceNm > RangeNm)
        {
            RangeNm = HarborChart.Ranges.FirstOrDefault(r => r >= newValue.DistanceNm, HarborChart.Ranges[^1]);
        }
    }

    private void StepRange(int direction)
    {
        var index = Array.IndexOf(HarborChart.Ranges, RangeNm) + direction;
        RangeNm = HarborChart.Ranges[Math.Clamp(index, 0, HarborChart.Ranges.Length - 1)];
    }

    private void SaveSettings() =>
        _ = _backend.SaveSettingsAsync(new StationSettings { Theme = IsAmber ? "amber" : "green", RangeNm = RangeNm });

    /// <summary>Loads a full snapshot and lists the contacts nearest first.</summary>
    private void Show(HarborSnapshot snapshot)
    {
        foreach (var record in snapshot.Vessels)
        {
            if (_vessels.TryGetValue(record.Mmsi, out var vessel))
            {
                vessel.Load(record);
            }
        }

        var selected = SelectedVessel;
        var wanted = _vessels.Values
            .Where(v => v.DistanceNm <= HarborChart.CoverageNm)
            .OrderBy(v => v.DistanceNm)
            .ToArray();

        if (!wanted.SequenceEqual(Contacts))
        {
            Contacts.Clear();
            foreach (var vessel in wanted)
            {
                Contacts.Add(vessel);
            }
        }

        SelectedVessel = selected is not null && Contacts.Contains(selected) ? selected : null;
        Count();
    }

    private void Apply(HarborFrame frame)
    {
        foreach (var report in frame.Reports)
        {
            if (!_vessels.TryGetValue(report.Mmsi, out var vessel))
            {
                continue;
            }

            vessel.Apply(report);

            var covered = vessel.DistanceNm <= HarborChart.CoverageNm;
            var listed = Contacts.Contains(vessel);
            if (covered && !listed)
            {
                Contacts.Add(vessel);
            }
            else if (!covered && listed)
            {
                if (ReferenceEquals(SelectedVessel, vessel))
                {
                    SelectedVessel = null;
                }

                Contacts.Remove(vessel);
            }
        }

        ClockText = Format.Clock(frame.Utc);
        if (frame.SavedUtc is { } saved && !IsRefreshing)
        {
            StoreText = $"{_storeName} · SAVED {Format.Clock(saved)}";
        }

        Count();
    }

    private void Count()
    {
        var underway = Contacts.Count(v => v.IsUnderway);
        var distress = Contacts.Count(v => v.IsDistress);
        ContactCountText = Contacts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        UnderwayText = $"{underway} UNDERWAY";
        HasDistress = distress > 0;
        DistressText = distress > 0 ? $"{distress} DISTRESS" : string.Empty;
    }
}
