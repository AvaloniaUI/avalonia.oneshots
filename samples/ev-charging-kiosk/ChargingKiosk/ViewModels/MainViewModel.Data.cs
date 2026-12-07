using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Media;
using ChargingKiosk.Simulation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChargingKiosk.ViewModels;

// Pricing explorer, energy mix, session history and the demonstration controls.
public partial class MainViewModel
{
    // ───────────────────────── pricing ─────────────────────────

    [ObservableProperty] public partial IReadOnlyList<TariffHour> TariffHours { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TariffScrub))]
    public partial int SelectedTariffIndex { get; set; }

    /// <summary>The scrubber under the timeline. Mirrors the selected hour.</summary>
    public double TariffScrub
    {
        get => SelectedTariffIndex;
        set
        {
            var index = (int)Math.Round(Math.Clamp(value, 0, 23));
            if (index != SelectedTariffIndex)
                SelectedTariffIndex = index;
        }
    }

    [ObservableProperty] public partial string PickHourText { get; set; } = "";
    [ObservableProperty] public partial string PickPriceText { get; set; } = "";
    [ObservableProperty] public partial string PickBandText { get; set; } = "";
    [ObservableProperty] public partial bool PickIsPeak { get; set; }
    [ObservableProperty] public partial string PickCostText { get; set; } = "";
    [ObservableProperty] public partial string PickDeltaText { get; set; } = "";
    [ObservableProperty] public partial bool PickIsCheaper { get; set; }
    [ObservableProperty] public partial string PickDurationText { get; set; } = "";
    [ObservableProperty] public partial string ReferenceChargeText { get; set; } = "";
    [ObservableProperty] public partial string CheapestText { get; set; } = "";
    [ObservableProperty] public partial string PeakRangeText { get; set; } = "";
    [ObservableProperty] public partial double TariffAxisMax { get; set; } = 0.8;

    partial void OnSelectedTariffIndexChanged(int value)
    {
        // The chart clears its selection when the data is replaced. Keep an hour selected.
        if (value < 0 || value > 23)
        {
            SelectedTariffIndex = _clock.Hour;
            return;
        }

        UpdateTariffPick();
    }

    private void RebuildTariff()
    {
        var tariff = _model.Tariff;
        var hours = new List<TariffHour>(24);
        for (var h = 0; h < 24; h++)
        {
            var peak = tariff.IsPeak(h);
            hours.Add(new TariffHour(h, Math.Round(tariff.PriceAt(h), 3), peak, peak ? Palette.Coral : Palette.Ultra));
        }

        var selected = SelectedTariffIndex;
        TariffAxisMax = Math.Ceiling(Math.Max(tariff.Peak, tariff.OffPeak) * 1.2 * 10) / 10;
        TariffHours = hours;
        SelectedTariffIndex = selected is >= 0 and <= 23 ? selected : _clock.Hour;
        PeakRangeText = $"Peak €{tariff.Peak:0.00} · Off-peak from €{tariff.OffPeak:0.00}";
        _lastClockMinute = -1;
    }

    private Projection ProjectReference(int startHour)
    {
        var start = _clock.Date.AddHours(startHour);
        var soc = InitialSocPercent / 100.0;
        return Projection.Run(_model, soc, start, Math.Max(0.8, Math.Min(1, soc + 0.05)));
    }

    private void UpdateTariffPick()
    {
        if (TariffHours.Count != 24 || SelectedTariffIndex is < 0 or > 23)
            return;

        var hour = TariffHours[SelectedTariffIndex];
        var isNow = hour.Hour == _clock.Hour;
        PickHourText = $"{hour.Hour:00}:00 to {(hour.Hour + 1) % 24:00}:00";
        PickPriceText = hour.Price.ToString("0.00");
        PickIsPeak = hour.IsPeak;
        PickBandText = hour.IsPeak ? "PEAK" : "OFF-PEAK";

        var pick = isNow ? Projection.Run(_model, InitialSocPercent / 100.0, _clock, Math.Max(0.8, Math.Min(1, InitialSocPercent / 100.0 + 0.05)))
                         : ProjectReference(hour.Hour);
        var now = Projection.Run(_model, InitialSocPercent / 100.0, _clock, Math.Max(0.8, Math.Min(1, InitialSocPercent / 100.0 + 0.05)));
        PickCostText = $"€{pick.Cost:0.00}";
        PickDurationText = $"{FormatDuration(pick.Minutes)} for {pick.EnergyKwh:0.0} kWh";
        var delta = pick.Cost - now.Cost;
        PickIsCheaper = delta < -0.005;
        PickDeltaText = isNow || Math.Abs(delta) < 0.005
            ? "That's what charging right now costs."
            : delta < 0
                ? $"€{-delta:0.00} less than charging right now."
                : $"€{delta:0.00} more than charging right now.";

        ReferenceChargeText = $"{_model.Vehicle.Model}, {InitialSocPercent:0}% to {pick.EndSoc * 100:0}%";

        var best = 0;
        var bestCost = double.MaxValue;
        for (var h = 0; h < 24; h++)
        {
            var c = ProjectReference(h).Cost;
            if (c < bestCost - 1e-9)
            {
                bestCost = c;
                best = h;
            }
        }

        CheapestText = $"Cheapest start today is {best:00}:00, at €{bestCost:0.00}.";
    }

    [RelayCommand]
    private void PickHourNow() => SelectedTariffIndex = _clock.Hour;

    // ───────────────────────── energy mix ─────────────────────────

    [ObservableProperty] public partial double WindShare { get; set; }
    [ObservableProperty] public partial double SolarShare { get; set; }
    [ObservableProperty] public partial double GridShare { get; set; }
    [ObservableProperty] public partial string WindText { get; set; } = "";
    [ObservableProperty] public partial string SolarText { get; set; } = "";
    [ObservableProperty] public partial string GridText { get; set; } = "";
    [ObservableProperty] public partial string RenewableText { get; set; } = "";
    [ObservableProperty] public partial string MixNote { get; set; } = "";

    private void RefreshEnergyMix()
    {
        var hour = _clock.Hour + _clock.Minute / 60.0;
        var daylight = Math.Max(0, Math.Sin(Math.PI * (hour - 6.5) / 11.5));
        // Warm, bright days favour solar; cold fronts bring wind.
        var solar = 0.38 * daylight * Math.Clamp(0.55 + AmbientC / 40.0, 0.35, 1.1);
        var wind = 0.46 + 0.16 * Math.Sin(hour / 24.0 * Math.PI * 2 + 1.1) + Math.Clamp((10 - AmbientC) / 100.0, -0.1, 0.12);
        var renewable = Math.Min(0.97, solar + wind);
        var scale = renewable / (solar + wind);
        solar *= scale;
        wind *= scale;
        // Whole percentages that add up to 100, so the headline, the diagram and the legend always agree.
        var windPct = (int)Math.Round(wind * 100);
        var solarPct = (int)Math.Round(solar * 100);
        var gridPct = 100 - windPct - solarPct;
        WindShare = windPct / 100.0;
        SolarShare = solarPct / 100.0;
        GridShare = gridPct / 100.0;
        WindText = $"{windPct}%";
        SolarText = $"{solarPct}%";
        GridText = $"{gridPct}%";
        RenewableText = $"{windPct + solarPct}%";
        MixNote = solar < 0.02
            ? "The sun is down, so wind is doing the heavy lifting."
            : solar > wind ? "Bright skies: solar is leading right now." : "Wind leads, with solar topping up.";
    }

    // ───────────────────────── history ─────────────────────────

    public ObservableCollection<ReceiptVm> History { get; } = [];

    [ObservableProperty] public partial IReadOnlyList<HistoryBar> HistoryBars { get; set; } = [];
    [ObservableProperty] public partial int SelectedHistoryIndex { get; set; } = -1;
    [ObservableProperty] public partial string TotalEnergyText { get; set; } = "";
    [ObservableProperty] public partial string TotalSpendText { get; set; } = "";
    [ObservableProperty] public partial string TotalRangeText { get; set; } = "";
    [ObservableProperty] public partial string TotalSessionsText { get; set; } = "";
    [ObservableProperty] public partial string AveragePriceText { get; set; } = "";
    [ObservableProperty] public partial string CarbonText { get; set; } = "";

    private void SeedHistory()
    {
        var day = _clock.Date;
        Add(-2, 18, 12, 31, VehicleKind.Suv, "A", 300, 44.8, 23.92, 22, 77, 171);
        Add(-6, 7, 48, 22, VehicleKind.Saloon, "A", 300, 58.1, 33.41, 18, 73, 262);
        Add(-9, 13, 5, 38, VehicleKind.Van, "B", 150, 49.6, 17.11, 12, 76, 114);
        Add(-13, 22, 30, 19, VehicleKind.City, "B", 150, 21.4, 6.63, 31, 82, 84);
        Add(-17, 16, 20, 27, VehicleKind.Suv, "A", 300, 39.2, 19.02, 30, 78, 168);
        Add(-22, 11, 40, 44, VehicleKind.Van, "A", 300, 61.3, 24.28, 9, 89, 115);
        Add(-27, 2, 15, 35, VehicleKind.Saloon, "A", 300, 71.9, 21.57, 14, 82, 268);
        RebuildHistory();
        return;

        void Add(int dayOffset, int hour, int minute, int minutes, VehicleKind kind, string connector, int rated,
            double kwh, double total, int fromPct, int toPct, int peak)
        {
            var start = day.AddDays(dayOffset).AddHours(hour).AddMinutes(minute);
            var profile = VehicleProfile.For(kind);
            History.Add(new ReceiptVm
            {
                Number = $"VH-{start:yyMM}-{++_receiptCounter - 40:0000}",
                DateText = start.ToString("d MMMM yyyy"),
                ShortDate = start.ToString("d MMM"),
                TimeText = $"{start:HH:mm} to {start.AddMinutes(minutes):HH:mm}",
                DurationText = FormatDuration(minutes),
                VehicleText = profile.Model,
                Kind = kind,
                ConnectorText = $"{connector} · CCS2 {rated} kW",
                EnergyKwh = kwh,
                RangeKm = kwh / profile.KwhPer100Km * 100,
                Total = total,
                SocText = $"{fromPct}% to {toPct}%",
                PeakText = $"{peak} kW",
                AvgPriceText = $"€{total / kwh:0.000} per kWh",
                MethodText = "Contactless card ···· 4071"
            });
        }
    }

    private void RebuildHistory()
    {
        // Oldest on the left, newest on the right.
        var bars = new List<HistoryBar>(History.Count);
        double energy = 0, spend = 0, range = 0;
        for (var i = History.Count - 1; i >= 0; i--)
        {
            var r = History[i];
            bars.Add(new HistoryBar(r.ShortDate, Math.Round(r.EnergyKwh, 1), Palette.Ultra));
            energy += r.EnergyKwh;
            spend += r.Total;
            range += r.RangeKm;
        }

        HistoryBars = bars;
        SelectedHistoryIndex = -1;
        TotalEnergyText = energy.ToString("0");
        TotalSpendText = $"€{spend:0.00}";
        TotalRangeText = $"{range:#,0} km";
        TotalSessionsText = History.Count.ToString();
        AveragePriceText = energy > 0 ? $"€{spend / energy:0.00}" : "n/a";
        // Compared with a petrol car at roughly 120 g CO2 per km.
        CarbonText = $"{range * 0.12:0} kg";
    }

    partial void OnSelectedHistoryIndexChanged(int value)
    {
        if (value < 0 || value >= History.Count)
            return;
        var target = History[History.Count - 1 - value];
        foreach (var r in History)
            r.IsExpanded = ReferenceEquals(r, target);
    }

    [RelayCommand]
    private void ToggleReceipt(ReceiptVm? receipt)
    {
        if (receipt is null)
            return;
        var expand = !receipt.IsExpanded;
        foreach (var r in History)
            r.IsExpanded = false;
        receipt.IsExpanded = expand;
    }

    // ───────────────────────── demonstration controls ─────────────────────────

    public ObservableCollection<VehicleOptionVm> Vehicles { get; } = [];

    [ObservableProperty] public partial bool IsDemoOpen { get; set; }
    [ObservableProperty] public partial double InitialSocPercent { get; set; } = 28;
    [ObservableProperty] public partial double CapacityKwh { get; set; } = 82;
    [ObservableProperty] public partial double StationMaxKw { get; set; } = 300;
    [ObservableProperty] public partial double OffPeakPrice { get; set; } = 0.29;
    [ObservableProperty] public partial double PeakPrice { get; set; } = 0.59;
    [ObservableProperty] public partial double AmbientC { get; set; } = 12;
    [ObservableProperty] public partial double SimSpeed { get; set; } = 40;

    public string InitialSocLabel => $"{InitialSocPercent:0}%";
    public string CapacityLabel => $"{CapacityKwh:0} kWh";
    public string StationMaxLabel => $"{StationMaxKw:0} kW";
    public string OffPeakLabel => $"€{OffPeakPrice:0.00}";
    public string PeakLabel => $"€{PeakPrice:0.00}";
    public string AmbientLabel => $"{AmbientC:0} °C";
    public string SimSpeedLabel => $"{SimSpeed:0}×";

    [RelayCommand]
    private void ToggleDemo() => IsDemoOpen = !IsDemoOpen;

    [RelayCommand]
    private void CloseDemo() => IsDemoOpen = false;

    [RelayCommand]
    private void SelectVehicle(VehicleOptionVm? option)
    {
        if (option is null || IsSessionActive)
            return;
        ApplyVehicle(option.Profile);
        RefreshVehicleTexts();
        UpdateEstimate();
    }

    private void ApplyVehicle(VehicleProfile profile)
    {
        _model.Vehicle = profile;
        foreach (var v in Vehicles)
            v.IsSelected = v.Profile == profile;
        CapacityKwh = profile.CapacityKwh;
        _model.CapacityKwh = profile.CapacityKwh;
    }

    partial void OnInitialSocPercentChanged(double value)
    {
        var snapped = Math.Round(Math.Clamp(value, 5, 90));
        if (Math.Abs(snapped - value) > 0.001)
        {
            InitialSocPercent = snapped;
            return;
        }

        OnPropertyChanged(nameof(InitialSocLabel));
        if (Vehicles.Count == 0 || IsSessionActive)
            return;
        RefreshVehicleTexts();
        UpdateEstimate();
    }

    partial void OnCapacityKwhChanged(double value)
    {
        var snapped = Math.Round(Math.Clamp(value, 20, 140));
        if (Math.Abs(snapped - value) > 0.001)
        {
            CapacityKwh = snapped;
            return;
        }

        OnPropertyChanged(nameof(CapacityLabel));
        if (IsSessionActive)
            return;
        _model.CapacityKwh = snapped;
        if (TargetChips is null)
            return;
        RefreshVehicleTexts();
        UpdateEstimate();
    }

    partial void OnStationMaxKwChanged(double value)
    {
        var snapped = Math.Round(Math.Clamp(value, 50, 350) / 10) * 10;
        if (Math.Abs(snapped - value) > 0.001)
        {
            StationMaxKw = snapped;
            return;
        }

        _model.StationMaxKw = snapped;
        OnPropertyChanged(nameof(StationMaxLabel));
        OnPropertyChanged(nameof(ConnectorHint));
        if (TargetChips is null)
            return;
        RefreshVehicleTexts();
        UpdateEstimate();
    }

    partial void OnOffPeakPriceChanged(double value)
    {
        var snapped = Math.Round(Math.Clamp(value, 0.10, 0.60), 2);
        if (Math.Abs(snapped - value) > 0.0001)
        {
            OffPeakPrice = snapped;
            return;
        }

        _model.Tariff.OffPeak = snapped;
        OnPropertyChanged(nameof(OffPeakLabel));
        TariffChanged();
    }

    partial void OnPeakPriceChanged(double value)
    {
        var snapped = Math.Round(Math.Clamp(value, 0.30, 1.20), 2);
        if (Math.Abs(snapped - value) > 0.0001)
        {
            PeakPrice = snapped;
            return;
        }

        _model.Tariff.Peak = snapped;
        OnPropertyChanged(nameof(PeakLabel));
        TariffChanged();
    }

    private void TariffChanged()
    {
        if (TargetChips is null)
            return;
        RebuildTariff();
        RefreshClock(force: true);
        UpdateEstimate();
    }

    partial void OnAmbientCChanged(double value)
    {
        var snapped = Math.Round(Math.Clamp(value, -20, 45));
        if (Math.Abs(snapped - value) > 0.001)
        {
            AmbientC = snapped;
            return;
        }

        _model.AmbientC = snapped;
        OnPropertyChanged(nameof(AmbientLabel));
        if (TargetChips is null)
            return;
        RefreshEnergyMix();
        UpdateEstimate();
    }

    partial void OnSimSpeedChanged(double value)
    {
        var snapped = Math.Round(Math.Clamp(value, 1, 240));
        if (Math.Abs(snapped - value) > 0.001)
        {
            SimSpeed = snapped;
            return;
        }

        OnPropertyChanged(nameof(SimSpeedLabel));
    }

    [RelayCommand]
    private void CycleConnector(string? id)
    {
        var connector = ConnectorById(id);
        // The connector in use by the live session stays occupied.
        if (IsSessionActive && connector == SelectedConnector)
            return;
        connector.Status = connector.Status switch
        {
            BayStatus.Available => BayStatus.Occupied,
            BayStatus.Occupied => BayStatus.Unavailable,
            _ => BayStatus.Available
        };
        UpdateAvailability();
    }

    [RelayCommand]
    private void SimulateDisconnect()
    {
        if (_session is null || Fault != FaultKind.None)
            return;
        _session.Disconnect();
        Fault = FaultKind.Disconnected;
        IsDemoOpen = false;
    }

    [RelayCommand]
    private void SimulateInterrupt()
    {
        if (_session is null || Fault != FaultKind.None)
            return;
        _session.Interrupt();
        Fault = FaultKind.Interrupted;
        IsDemoOpen = false;
    }

    [RelayCommand]
    private void SimulateReduction()
    {
        if (_session is null)
            return;
        if (_session.IsReduced)
        {
            _session.RestorePower();
            return;
        }

        _session.ReducePower(0.4, 6 * 60);
        IsReducedBannerDismissed = false;
        IsDemoOpen = false;
    }

    [RelayCommand]
    private void ResetDemo()
    {
        if (IsSessionActive)
            return;
        SimSpeed = 40;
        AmbientC = 12;
        StationMaxKw = 300;
        OffPeakPrice = 0.29;
        PeakPrice = 0.59;
        InitialSocPercent = 28;
        ConnectorA.Status = BayStatus.Available;
        ConnectorB.Status = BayStatus.Occupied;
        ApplyVehicle(VehicleProfile.For(VehicleKind.Suv));
        RefreshVehicleTexts();
        UpdateAvailability();
        UpdateEstimate();
    }
}
