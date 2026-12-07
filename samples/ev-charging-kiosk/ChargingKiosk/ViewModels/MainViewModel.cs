using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using ChargingKiosk.Simulation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChargingKiosk.ViewModels;

/// <summary>
/// The whole kiosk: navigation, the guided charging flow, the live session, pricing,
/// station information, history and the demonstration controls.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly DispatcherTimer _timer;
    private readonly ChargeModel _model = new();
    private DateTime _lastTick = DateTime.UtcNow;
    private DateTime _clock = DateTime.Today.AddHours(16).AddMinutes(41);
    private int _lastClockMinute = -1;
    private Screen _returnTo = Screen.Welcome;
    private ChargingSession? _session;
    private double _projectionTimer;
    private double _curveTimer;
    private int _receiptCounter = 194;

    public MainViewModel()
    {
        ConnectorA = new ConnectorVm("A", "CCS2 · High power", 300, BayStatus.Available) { IsSelected = true };
        ConnectorB = new ConnectorVm("B", "CCS2 · Fast", 150, BayStatus.Occupied);
        SelectedConnector = ConnectorA;

        Bays =
        [
            new BayVm(1, BayStatus.Available), new BayVm(2, BayStatus.Occupied), new BayVm(3, BayStatus.Available),
            new BayVm(4, BayStatus.Occupied), new BayVm(5, BayStatus.Available), new BayVm(6, BayStatus.Unavailable)
        ];

        foreach (var p in VehicleProfile.All)
            Vehicles.Add(new VehicleOptionVm(p) { IsSelected = p.Kind == VehicleKind.Suv });

        TargetChips = [new ChipVm("80%", 80), new ChipVm("90%", 90), new ChipVm("100%", 100)];
        BudgetChips = [new ChipVm("€10", 10), new ChipVm("€20", 20), new ChipVm("€30", 30), new ChipVm("€50", 50)];

        Amenities =
        [
            new Amenity("Kaffebar", "Open 06 to 22, 40 m", "M4 9h12v5a5 5 0 0 1-5 5h-2a5 5 0 0 1-5-5V9Zm12 1h2a2.5 2.5 0 0 1 0 5h-2M7 3v3M10 3v3M13 3v3"),
            new Amenity("Toilets", "Step-free, always open", "M8 3a2 2 0 1 0 0 4a2 2 0 0 0 0-4ZM16 3a2 2 0 1 0 0 4a2 2 0 0 0 0-4ZM5 21v-6H4l2-6h4l2 6h-1v6M14 21v-5h-1V9h6v7h-1v5"),
            new Amenity("Free Wi-Fi", "Network: Volthavn Guest", "M2 9a15 15 0 0 1 20 0M5 12.5a10.5 10.5 0 0 1 14 0M8.5 16a6 6 0 0 1 7 0M12 19.5v.5"),
            new Amenity("Canopy", "Covered bays, lit at night", "M2 9l10-5l10 5M5 9v11M19 9v11M9 14h6M9 17h6"),
            new Amenity("Step-free bay", "Bay 01, extra wide", "M12 3a2 2 0 1 0 0 4a2 2 0 0 0 0-4ZM11 8v6h5l2 5M9 11a5.5 5.5 0 1 0 6 8"),
            new Amenity("Tyre air", "Free, beside bay 06", "M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18ZM12 9a3 3 0 1 0 0 6a3 3 0 0 0 0-6ZM12 3v6M12 15v6M3 12h6M15 12h6")
        ];

        Route = new ScreenRoute(Screen.Welcome, this);
        Backdrop = Palette.Ultra;
        Chrome = Palette.Cream;

        ApplyVehicle(VehicleProfile.For(VehicleKind.Suv));
        SeedHistory();
        RebuildTariff();
        RefreshClock(force: true);
        RefreshEnergyMix();
        RefreshVehicleTexts();
        UpdateEstimate();
        UpdateAvailability();

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Background, (_, _) => Tick());
        _timer.Start();
    }

    // ───────────────────────── navigation ─────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoBack), nameof(FlowStep), nameof(IsInFlow), nameof(IsWelcome),
        nameof(Step1), nameof(Step2), nameof(Step3), nameof(Step4), nameof(Step5))]
    public partial Screen Screen { get; set; } = Screen.Welcome;

    [ObservableProperty]
    public partial ScreenRoute Route { get; set; }

    [ObservableProperty]
    public partial bool IsBack { get; set; }

    [ObservableProperty]
    public partial IBrush Backdrop { get; set; }

    [ObservableProperty]
    public partial IBrush Chrome { get; set; }

    public bool IsWelcome => Screen == Screen.Welcome;
    public bool CanGoBack => Screen is not (Screen.Welcome or Screen.Charging or Screen.Complete);

    public int FlowStep => Screen switch
    {
        Screen.Connector => 1,
        Screen.Plug => 2,
        Screen.Preferences => 3,
        Screen.Payment => 4,
        Screen.Charging => 5,
        _ => 0
    };

    public bool IsInFlow => FlowStep > 0;
    public bool Step1 => FlowStep >= 1;
    public bool Step2 => FlowStep >= 2;
    public bool Step3 => FlowStep >= 3;
    public bool Step4 => FlowStep >= 4;
    public bool Step5 => FlowStep >= 5;

    private void Go(Screen screen, bool back = false)
    {
        IsBack = back;
        Screen = screen;
        (Backdrop, Chrome) = screen switch
        {
            Screen.Plug or Screen.Payment or Screen.Pricing or Screen.History => ((IBrush)Palette.Cream, (IBrush)Palette.Ink),
            Screen.Charging or Screen.Station => (Palette.Deep, Palette.Cream),
            Screen.Complete => (Palette.Acid, Palette.Ink),
            _ => (Palette.Ultra, Palette.Cream)
        };
        Route = new ScreenRoute(screen, this);
    }

    [RelayCommand]
    private void Back()
    {
        switch (Screen)
        {
            case Screen.Connector: Go(Screen.Welcome, true); break;
            case Screen.Plug: Go(Screen.Connector, true); break;
            case Screen.Preferences: Go(Screen.Plug, true); break;
            case Screen.Payment:
                PayStage = PayStage.Choose;
                Go(Screen.Preferences, true);
                break;
            case Screen.Pricing or Screen.Station or Screen.History: Go(_returnTo, true); break;
        }
    }

    [RelayCommand]
    private void ShowPricing() => OpenAside(Screen.Pricing);

    [RelayCommand]
    private void ShowStation() => OpenAside(Screen.Station);

    [RelayCommand]
    private void ShowHistory() => OpenAside(Screen.History);

    private void OpenAside(Screen screen)
    {
        if (Screen is not (Screen.Pricing or Screen.Station or Screen.History))
            _returnTo = Screen;
        if (screen == Screen.Pricing)
        {
            SelectedTariffIndex = _clock.Hour;
            UpdateTariffPick();
        }

        Go(screen);
    }

    // ───────────────────────── clock and price ─────────────────────────

    [ObservableProperty]
    public partial string ClockText { get; set; } = "";

    [ObservableProperty]
    public partial string PriceNowText { get; set; } = "";

    [ObservableProperty]
    public partial string PriceBandText { get; set; } = "";

    [ObservableProperty]
    public partial bool IsPeakNow { get; set; }

    public double PriceNow => _model.Tariff.PriceAt(_clock);

    private void RefreshClock(bool force = false)
    {
        var minute = _clock.Hour * 60 + _clock.Minute;
        if (!force && minute == _lastClockMinute)
            return;
        var hourChanged = force || minute / 60 != _lastClockMinute / 60;
        _lastClockMinute = minute;
        ClockText = _clock.ToString("HH:mm");
        if (!hourChanged)
            return;

        var tariff = _model.Tariff;
        IsPeakNow = tariff.IsPeak(_clock.Hour);
        PriceNowText = tariff.PriceAt(_clock).ToString("0.00");
        var h = _clock.Hour;
        var until = h;
        for (var i = 1; i <= 24; i++)
        {
            until = (h + i) % 24;
            if (tariff.IsPeak(until) != IsPeakNow)
                break;
        }

        PriceBandText = $"{(IsPeakNow ? "Peak" : "Off-peak")} until {until:00}:00";
        OnPropertyChanged(nameof(PriceNow));
        RefreshEnergyMix();
        if (Screen != Screen.Charging)
            UpdateEstimate();
    }

    // ───────────────────────── simulation tick ─────────────────────────

    private void Tick()
    {
        var now = DateTime.UtcNow;
        var dt = Math.Clamp((now - _lastTick).TotalSeconds, 0, 0.25);
        _lastTick = now;

        var session = _session;
        var charging = session is { State: SessionState.Charging };
        var simSeconds = dt * (charging ? SimSpeed : 1);

        if (session is not null && session.State != SessionState.Finished && session.State != SessionState.Idle)
        {
            var finished = session.Advance(simSeconds, _clock);
            _clock = _clock.AddSeconds(simSeconds);
            PublishSession(session, dt);
            if (finished)
                CompleteSession();
        }
        else
        {
            _clock = _clock.AddSeconds(simSeconds);
        }

        RefreshClock();
    }

    // ───────────────────────── station and connectors ─────────────────────────

    public ConnectorVm ConnectorA { get; }
    public ConnectorVm ConnectorB { get; }
    public ObservableCollection<BayVm> Bays { get; }
    public IReadOnlyList<Amenity> Amenities { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanContinueFromConnector), nameof(ConnectorHint))]
    public partial ConnectorVm SelectedConnector { get; set; }

    [ObservableProperty]
    public partial string AvailabilityText { get; set; } = "";

    [ObservableProperty]
    public partial string AvailabilityDetail { get; set; } = "";

    public bool CanContinueFromConnector => SelectedConnector.IsAvailable;

    public string ConnectorHint => SelectedConnector.Status switch
    {
        BayStatus.Available => $"Connector {SelectedConnector.Id} delivers up to {Math.Min(SelectedConnector.RatedKw, StationMaxKw):0} kW.",
        BayStatus.Occupied => $"Connector {SelectedConnector.Id} is in use. Pick the other one, or wait for it to free up.",
        _ => $"Connector {SelectedConnector.Id} is out of service. Please use the other one."
    };

    private ConnectorVm ConnectorById(string? id) => id == "B" ? ConnectorB : ConnectorA;

    private void UpdateAvailability()
    {
        Bays[0].Status = ConnectorA.Status;
        Bays[1].Status = ConnectorB.Status;
        var free = 0;
        foreach (var bay in Bays)
            if (bay.IsAvailable)
                free++;
        AvailabilityText = $"{free} of {Bays.Count}";
        AvailabilityDetail = free == 0 ? "bays free, please wait" : free == 1 ? "bay free right now" : "bays free right now";
        OnPropertyChanged(nameof(CanContinueFromConnector));
        OnPropertyChanged(nameof(ConnectorHint));
        BeginCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void SelectConnector(string? id)
    {
        var connector = ConnectorById(id);
        ConnectorA.IsSelected = connector == ConnectorA;
        ConnectorB.IsSelected = connector == ConnectorB;
        SelectedConnector = connector;
        if (Screen == Screen.Welcome)
            Go(Screen.Connector);
    }

    [RelayCommand]
    private void Begin()
    {
        // Start on whichever connector is free.
        if (!SelectedConnector.IsAvailable)
        {
            var other = SelectedConnector == ConnectorA ? ConnectorB : ConnectorA;
            if (other.IsAvailable)
            {
                ConnectorA.IsSelected = other == ConnectorA;
                ConnectorB.IsSelected = other == ConnectorB;
                SelectedConnector = other;
            }
        }

        Go(Screen.Connector);
    }

    [RelayCommand]
    private void ContinueFromConnector()
    {
        if (!SelectedConnector.IsAvailable)
            return;
        _model.ConnectorMaxKw = SelectedConnector.RatedKw;
        PlugStage = PlugStage.Waiting;
        RefreshVehicleTexts();
        Go(Screen.Plug);
    }
}
