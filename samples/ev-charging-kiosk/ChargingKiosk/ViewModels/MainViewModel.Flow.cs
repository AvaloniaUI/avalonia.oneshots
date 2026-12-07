using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Media;
using ChargingKiosk.Simulation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChargingKiosk.ViewModels;

// The guided journey: plug in, preferences, payment, live charging and completion.
public partial class MainViewModel
{
    // ───────────────────────── vehicle connection ─────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPlugWaiting), nameof(IsHandshaking), nameof(IsVehicleReady), nameof(PlugStageIndex),
        nameof(PlugHeadline), nameof(PlugDetail))]
    public partial PlugStage PlugStage { get; set; }

    public bool IsPlugWaiting => PlugStage == PlugStage.Waiting;
    public bool IsHandshaking => PlugStage == PlugStage.Handshake;
    public bool IsVehicleReady => PlugStage == PlugStage.Ready;
    public int PlugStageIndex => (int)PlugStage;

    public string PlugHeadline => PlugStage switch
    {
        PlugStage.Waiting => $"Plug in\nconnector {SelectedConnector.Id}.",
        PlugStage.Handshake => "Saying hello\nto your car.",
        _ => "Connected.\nNice car."
    };

    public string PlugDetail => PlugStage switch
    {
        PlugStage.Waiting => "Lift the connector from its holster and push it into your car's charge port until it clicks.",
        PlugStage.Handshake => "Checking the cable lock, the battery and how much power it can take.",
        _ => $"{VehicleModel} is locked in at {ArrivalPercentText} and ready to charge."
    };

    [ObservableProperty]
    public partial string VehicleName { get; set; } = "";

    [ObservableProperty]
    public partial string VehicleModel { get; set; } = "";

    [ObservableProperty]
    public partial string VehicleSpecText { get; set; } = "";

    [ObservableProperty]
    public partial string ArrivalPercentText { get; set; } = "";

    [ObservableProperty]
    public partial double ArrivalSoc { get; set; }

    [ObservableProperty]
    public partial VehicleKind VehicleKind { get; set; }

    private void RefreshVehicleTexts()
    {
        var v = _model.Vehicle;
        VehicleKind = v.Kind;
        VehicleName = v.Name;
        VehicleModel = v.Model;
        VehicleSpecText = $"{_model.CapacityKwh:0} kWh · up to {_model.CeilingKw:0} kW here";
        ArrivalSoc = InitialSocPercent / 100.0;
        ArrivalPercentText = $"{InitialSocPercent:0}%";
        OnPropertyChanged(nameof(PlugDetail));
        OnPropertyChanged(nameof(MinTargetPercent));
        if (TargetPercent < MinTargetPercent)
            TargetPercent = MinTargetPercent;
    }

    [RelayCommand]
    private async Task PlugIn()
    {
        if (PlugStage != PlugStage.Waiting)
            return;
        PlugStage = PlugStage.Handshake;
        await Task.Delay(2400);
        if (Screen != Screen.Plug || PlugStage != PlugStage.Handshake)
            return;
        RefreshVehicleTexts();
        PlugStage = PlugStage.Ready;
    }

    [RelayCommand]
    private void ContinueFromPlug()
    {
        if (PlugStage != PlugStage.Ready)
            return;
        UpdateEstimate();
        Go(Screen.Preferences);
    }

    // ───────────────────────── charging preferences ─────────────────────────

    public IReadOnlyList<ChipVm> TargetChips { get; }
    public IReadOnlyList<ChipVm> BudgetChips { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTargetMode))]
    public partial bool IsBudgetMode { get; set; }

    public bool IsTargetMode => !IsBudgetMode;

    [ObservableProperty]
    public partial double TargetPercent { get; set; } = 80;

    [ObservableProperty]
    public partial double BudgetEuro { get; set; } = 20;

    public double MinTargetPercent => Math.Min(95, Math.Ceiling((InitialSocPercent + 5) / 5.0) * 5);

    [ObservableProperty] public partial string TargetPercentText { get; set; } = "80";
    [ObservableProperty] public partial string BudgetText { get; set; } = "20";
    [ObservableProperty] public partial string EstDuration { get; set; } = "";
    [ObservableProperty] public partial string EstCost { get; set; } = "";
    [ObservableProperty] public partial string EstEnergy { get; set; } = "";
    [ObservableProperty] public partial string EstRange { get; set; } = "";
    [ObservableProperty] public partial string EstEndPercent { get; set; } = "";
    [ObservableProperty] public partial string EstFinish { get; set; } = "";
    [ObservableProperty] public partial string EstNote { get; set; } = "";
    [ObservableProperty] public partial double PreviewSoc { get; set; }

    partial void OnTargetPercentChanged(double value)
    {
        var snapped = Math.Round(Math.Clamp(value, MinTargetPercent, 100));
        if (Math.Abs(snapped - value) > 0.001)
        {
            TargetPercent = snapped;
            return;
        }

        UpdateEstimate();
    }

    partial void OnBudgetEuroChanged(double value)
    {
        var snapped = Math.Round(Math.Clamp(value, 5, 60));
        if (Math.Abs(snapped - value) > 0.001)
        {
            BudgetEuro = snapped;
            return;
        }

        UpdateEstimate();
    }

    partial void OnIsBudgetModeChanged(bool value) => UpdateEstimate();

    [RelayCommand]
    private void UseTargetMode() => IsBudgetMode = false;

    [RelayCommand]
    private void UseBudgetMode() => IsBudgetMode = true;

    [RelayCommand]
    private void PickTarget(ChipVm? chip)
    {
        if (chip is not null)
            TargetPercent = Math.Max(chip.Value, MinTargetPercent);
    }

    [RelayCommand]
    private void PickBudget(ChipVm? chip)
    {
        if (chip is not null)
            BudgetEuro = chip.Value;
    }

    private Projection ProjectPreference(DateTime start)
    {
        var soc = InitialSocPercent / 100.0;
        return IsBudgetMode
            ? Projection.Run(_model, soc, start, 1, BudgetEuro)
            : Projection.Run(_model, soc, start, TargetPercent / 100.0);
    }

    private void UpdateEstimate()
    {
        if (TargetChips is null)
            return;

        TargetPercentText = TargetPercent.ToString("0");
        BudgetText = BudgetEuro.ToString("0");
        foreach (var chip in TargetChips)
            chip.IsSelected = Math.Abs(chip.Value - TargetPercent) < 0.5;
        foreach (var chip in BudgetChips)
            chip.IsSelected = Math.Abs(chip.Value - BudgetEuro) < 0.5;

        var p = ProjectPreference(_clock);
        EstDuration = FormatDuration(p.Minutes);
        EstCost = $"€{p.Cost:0.00}";
        EstEnergy = $"{p.EnergyKwh:0.0}";
        EstRange = $"{_model.RangeKm(p.EnergyKwh):0}";
        EstEndPercent = $"{p.EndSoc * 100:0}%";
        var finish = _clock.AddMinutes(p.Minutes);
        EstFinish = $"Ready by {finish:HH:mm}";
        PreviewSoc = p.EndSoc;

        var tariff = _model.Tariff;
        if (finish.Hour != _clock.Hour && tariff.IsPeak(finish.Hour) != tariff.IsPeak(_clock.Hour))
            EstNote = tariff.IsPeak(finish.Hour)
                ? $"Peak pricing starts at {NextBandChange():00}:00, so part of this charge costs more."
                : $"Off-peak pricing starts at {NextBandChange():00}:00, so part of this charge costs less.";
        else if (IsBudgetMode && p.EndSoc >= 0.999)
            EstNote = "Your battery will be full before the budget is used up.";
        else if (_model.TempFactor < 0.9)
            EstNote = "It's cold out, so the battery will take power a little more slowly.";
        else
            EstNote = IsBudgetMode
                ? "We stop the moment your budget is reached. You only pay for what you use."
                : "Charging slows above 80% to protect the battery.";

        UpdateTariffPick();
    }

    private int NextBandChange()
    {
        var tariff = _model.Tariff;
        var now = tariff.IsPeak(_clock.Hour);
        for (var i = 1; i <= 24; i++)
            if (tariff.IsPeak((_clock.Hour + i) % 24) != now)
                return (_clock.Hour + i) % 24;
        return _clock.Hour;
    }

    private static string FormatDuration(double minutes)
    {
        if (minutes < 1) return "under 1 min";
        if (minutes < 90) return $"{Math.Ceiling(minutes):0} min";
        var h = (int)(minutes / 60);
        var m = (int)Math.Round(minutes - h * 60);
        return m == 0 ? $"{h} h" : $"{h} h {m:00} min";
    }

    [RelayCommand]
    private void ContinueFromPreferences()
    {
        PayStage = PayStage.Choose;
        var p = ProjectPreference(_clock);
        var hold = IsBudgetMode ? BudgetEuro : Math.Ceiling(p.Cost / 5 + 1) * 5;
        HoldText = $"€{hold:0.00}";
        Go(Screen.Payment);
    }

    // ───────────────────────── payment ─────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPayChoose), nameof(IsAuthorising), nameof(IsApproved), nameof(PayStageIndex),
        nameof(PayHeadline), nameof(PayDetail))]
    public partial PayStage PayStage { get; set; }

    public bool IsPayChoose => PayStage == PayStage.Choose;
    public bool IsAuthorising => PayStage == PayStage.Authorising;
    public bool IsApproved => PayStage == PayStage.Approved;
    public int PayStageIndex => (int)PayStage;

    [ObservableProperty]
    public partial string HoldText { get; set; } = "€0.00";

    [ObservableProperty]
    public partial string PayMethod { get; set; } = "Contactless card";

    public string PayHeadline => PayStage switch
    {
        PayStage.Choose => "Tap to\npay.",
        PayStage.Authorising => "One\nmoment.",
        _ => "You're\ngood to go."
    };

    public string PayDetail => PayStage switch
    {
        PayStage.Choose => $"We place a temporary hold of {HoldText} and charge only for the energy you take. This is a simulation: nothing is charged.",
        PayStage.Authorising => $"Asking your bank to approve a hold of {HoldText}.",
        _ => $"{PayMethod} approved. Starting your charge."
    };

    [RelayCommand]
    private async Task Pay(string? method)
    {
        if (PayStage != PayStage.Choose)
            return;
        PayMethod = method ?? "Contactless card";
        PayStage = PayStage.Authorising;
        await Task.Delay(2200);
        if (Screen != Screen.Payment || PayStage != PayStage.Authorising)
            return;
        PayStage = PayStage.Approved;
        await Task.Delay(1500);
        if (Screen != Screen.Payment || PayStage != PayStage.Approved)
            return;
        StartCharging();
    }

    // ───────────────────────── live charging ─────────────────────────

    [ObservableProperty] public partial double SocPercent { get; set; }
    [ObservableProperty] public partial double SocFraction { get; set; }
    [ObservableProperty] public partial double PowerKw { get; set; }
    [ObservableProperty] public partial double PowerFraction { get; set; }
    [ObservableProperty] public partial double EnergyKwh { get; set; }
    [ObservableProperty] public partial double Cost { get; set; }
    [ObservableProperty] public partial double RangeAddedKm { get; set; }
    [ObservableProperty] public partial string RemainingValue { get; set; } = "0";
    [ObservableProperty] public partial string RemainingUnit { get; set; } = "min left";
    [ObservableProperty] public partial string FinishClockText { get; set; } = "";
    [ObservableProperty] public partial string ProjectedCostText { get; set; } = "";
    [ObservableProperty] public partial string ChargeStatus { get; set; } = "";
    [ObservableProperty] public partial string GoalText { get; set; } = "";
    [ObservableProperty] public partial string ElapsedText { get; set; } = "";
    [ObservableProperty] public partial bool IsFlowing { get; set; }
    [ObservableProperty] public partial bool IsSessionActive { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurveToggleText))]
    public partial bool IsCurveExpanded { get; set; }

    public string CurveToggleText => IsCurveExpanded ? "Hide charging curve" : "Show charging curve";

    [ObservableProperty] public partial IReadOnlyList<CurvePoint> CurvePoints { get; set; } = [];
    [ObservableProperty] public partial int CurveSelectedIndex { get; set; } = -1;
    [ObservableProperty] public partial string CurveInspectTitle { get; set; } = "Tap the curve";
    [ObservableProperty] public partial string CurveInspectDetail { get; set; } = "Pick any point to inspect delivered or projected power.";
    [ObservableProperty] public partial double CurveAxisMax { get; set; } = 100;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFaulted), nameof(FaultTitle), nameof(FaultBody), nameof(FaultAction), nameof(IsDisconnected))]
    public partial FaultKind Fault { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FaultAction))]
    public partial bool IsRecovering { get; set; }

    // A fault washes the whole kiosk coral, top bar included; clearing it restores the charging backdrop.
    partial void OnFaultChanged(FaultKind value)
    {
        if (Screen != Screen.Charging)
            return;

        (Backdrop, Chrome) = value == FaultKind.None
            ? ((IBrush)Palette.Deep, (IBrush)Palette.Cream)
            : (Palette.Coral, Palette.Ink);
    }

    public bool IsFaulted => Fault != FaultKind.None;
    public bool IsDisconnected => Fault == FaultKind.Disconnected;

    public string FaultTitle => Fault switch
    {
        FaultKind.Disconnected => "The connector\ncame out.",
        FaultKind.Interrupted => "Charging\npaused.",
        _ => ""
    };

    public string FaultBody => Fault switch
    {
        FaultKind.Disconnected => "Your session is safe and nothing more is being charged. Push the connector back in until it clicks and we'll carry on from where you were.",
        FaultKind.Interrupted => "We lost contact with your car for a moment. Your session is safe. Try again, or end here and pay only for the energy delivered so far.",
        _ => ""
    };

    public string FaultAction => IsRecovering
        ? "Reconnecting"
        : Fault == FaultKind.Disconnected ? "I've plugged back in" : "Try again";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowReductionBanner))]
    public partial bool IsReduced { get; set; }
    [ObservableProperty] public partial string ReductionText { get; set; } = "";

    private void StartCharging()
    {
        _model.ConnectorMaxKw = SelectedConnector.RatedKw;
        var soc = InitialSocPercent / 100.0;
        var session = IsBudgetMode
            ? new ChargingSession(_model, soc, 1, BudgetEuro, _clock)
            : new ChargingSession(_model, soc, TargetPercent / 100.0, null, _clock);
        session.Start();
        _session = session;
        _projectionTimer = 10;
        _curveTimer = 10;
        Fault = FaultKind.None;
        IsRecovering = false;
        IsReduced = false;
        IsCurveExpanded = false;
        CurveSelectedIndex = -1;
        CurveInspectTitle = "Tap the curve";
        CurveInspectDetail = "Pick any point to inspect delivered or projected power.";
        GoalText = IsBudgetMode ? $"Budget €{BudgetEuro:0}" : $"Target {TargetPercent:0}%";
        SelectedConnector.Status = BayStatus.Occupied;
        UpdateAvailability();
        IsSessionActive = true;
        PublishSession(session, 0);
        Go(Screen.Charging);
    }

    private void PublishSession(ChargingSession s, double dt)
    {
        SocFraction = s.Soc;
        SocPercent = s.Soc * 100;
        PowerKw = s.PowerKw;
        PowerFraction = Math.Clamp(s.PowerKw / Math.Max(60, _model.StationMaxKw), 0, 1);
        EnergyKwh = s.EnergyKwh;
        Cost = s.Cost;
        RangeAddedKm = _model.RangeKm(s.EnergyKwh);
        IsFlowing = s.State == SessionState.Charging && s.PowerKw > 1;
        ElapsedText = FormatDuration(s.ElapsedSeconds / 60.0);

        var reduced = s.IsReduced;
        if (reduced != IsReduced)
            IsReduced = reduced;
        if (reduced)
            ReductionText = $"The grid asked us to ease off. Charging at {s.Reduction * 100:0}% for about {Math.Max(1, Math.Ceiling(s.ReductionSecondsLeft / 60)):0} more min.";

        ChargeStatus = s.State switch
        {
            SessionState.Disconnected => "Connector unplugged",
            SessionState.Interrupted => "Paused",
            _ when reduced => "Power reduced",
            _ when s.Soc > _model.Vehicle.KneeSoc + 0.02 => "Tapering to protect the battery",
            _ when _model.TempFactor < 0.9 => "Cold battery, warming up",
            _ => "Full power"
        };

        _projectionTimer += dt;
        if (_projectionTimer >= 0.3)
        {
            _projectionTimer = 0;
            var p = Projection.Run(_model, s.Soc, _clock, s.TargetSoc, s.Budget, s.Cost, s.Reduction);
            var minutes = p.Minutes;
            if (minutes >= 90)
            {
                RemainingValue = $"{minutes / 60:0.0}";
                RemainingUnit = "hours left";
            }
            else
            {
                RemainingValue = $"{Math.Ceiling(minutes):0}";
                RemainingUnit = "min left";
            }

            FinishClockText = $"Done by {_clock.AddMinutes(minutes):HH:mm}";
            ProjectedCostText = $"€{p.Cost:0.00} projected";

            _curveTimer += 0.3;
            if (_curveTimer >= 1.0)
            {
                _curveTimer = 0;
                RebuildCurve(s, p);
            }
        }
    }

    private void RebuildCurve(ChargingSession s, Projection p)
    {
        // Resample the delivered history and the projection onto one shared time axis.
        var elapsed = s.ElapsedSeconds / 60.0;
        var total = Math.Max(2, elapsed + p.Minutes);
        const int count = 36;
        var points = new List<CurvePoint>(count + 1);
        var peak = 10.0;

        for (var i = 0; i <= count; i++)
        {
            var minute = total * i / count;
            double delivered = double.NaN, projected = double.NaN, soc;
            if (minute <= elapsed + 1e-6)
            {
                delivered = SampleAt(s.Samples, minute, s.PowerKw);
                soc = s.StartSoc + (s.Soc - s.StartSoc) * (elapsed <= 0 ? 0 : minute / elapsed);
                if (i < count && total * (i + 1) / count > elapsed)
                    projected = delivered;
            }
            else
            {
                (projected, soc) = ProjectionAt(p.Points, minute - elapsed);
            }

            var v = double.IsNaN(delivered) ? projected : delivered;
            if (v > peak) peak = v;
            points.Add(new CurvePoint(minute, delivered, projected, soc));
        }

        CurveAxisMax = Math.Ceiling(peak * 1.15 / 25) * 25;
        var selected = CurveSelectedIndex;
        CurvePoints = points;
        if (selected >= 0 && selected < points.Count)
        {
            CurveSelectedIndex = selected;
            DescribeCurvePoint(points[selected]);
        }
    }

    private static double SampleAt(List<(double Minutes, double Kw)> samples, double minute, double fallback)
    {
        if (samples.Count == 0) return fallback;
        if (minute <= samples[0].Minutes) return samples[0].Kw;
        for (var i = 1; i < samples.Count; i++)
        {
            if (samples[i].Minutes < minute) continue;
            var a = samples[i - 1];
            var b = samples[i];
            var t = (minute - a.Minutes) / Math.Max(1e-6, b.Minutes - a.Minutes);
            return a.Kw + (b.Kw - a.Kw) * t;
        }

        return fallback;
    }

    private static (double Kw, double Soc) ProjectionAt(List<ProjectionPoint> points, double minute)
    {
        if (points.Count == 0) return (0, 0);
        if (minute <= points[0].Minutes) return (points[0].PowerKw, points[0].Soc);
        for (var i = 1; i < points.Count; i++)
        {
            if (points[i].Minutes < minute) continue;
            var a = points[i - 1];
            var b = points[i];
            var t = (minute - a.Minutes) / Math.Max(1e-6, b.Minutes - a.Minutes);
            return (a.PowerKw + (b.PowerKw - a.PowerKw) * t, a.Soc + (b.Soc - a.Soc) * t);
        }

        var last = points[^1];
        return (last.PowerKw, last.Soc);
    }

    partial void OnCurveSelectedIndexChanged(int value)
    {
        var points = CurvePoints;
        if (value >= 0 && value < points.Count)
            DescribeCurvePoint(points[value]);
    }

    private void DescribeCurvePoint(CurvePoint point)
    {
        var isProjected = double.IsNaN(point.Delivered);
        var kw = isProjected ? point.Projected : point.Delivered;
        CurveInspectTitle = $"{kw:0} kW at {point.Soc * 100:0}%";
        CurveInspectDetail = isProjected
            ? $"Projected for minute {point.Minutes:0}, around {(_session?.StartClock ?? _clock).AddMinutes(point.Minutes):HH:mm}."
            : $"Delivered at minute {point.Minutes:0}, around {(_session?.StartClock ?? _clock).AddMinutes(point.Minutes):HH:mm}.";
    }

    [RelayCommand]
    private void ToggleCurve() => IsCurveExpanded = !IsCurveExpanded;

    [RelayCommand]
    private void StopCharging()
    {
        if (_session is null)
            return;
        _session.Finish();
        CompleteSession();
    }

    [RelayCommand]
    private async Task Recover()
    {
        if (_session is null || Fault == FaultKind.None || IsRecovering)
            return;
        IsRecovering = true;
        await Task.Delay(1800);
        IsRecovering = false;
        if (_session is null || Screen != Screen.Charging)
            return;
        _session.Resume();
        Fault = FaultKind.None;
    }

    [RelayCommand]
    private void KeepCharging()
    {
        // Dismisses the banner. The reduction itself lifts when the grid recovers.
        IsReducedBannerDismissed = true;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowReductionBanner))]
    public partial bool IsReducedBannerDismissed { get; set; }

    public bool ShowReductionBanner => IsReduced && !IsReducedBannerDismissed;

    // ───────────────────────── completion ─────────────────────────

    [ObservableProperty] public partial ReceiptVm? LastReceipt { get; set; }
    [ObservableProperty] public partial string CompleteEnergy { get; set; } = "0.0";
    [ObservableProperty] public partial string CompleteRange { get; set; } = "0";
    [ObservableProperty] public partial string CompleteHeadline { get; set; } = "All\ncharged.";

    private void CompleteSession()
    {
        var s = _session;
        if (s is null)
            return;
        _session = null;
        IsSessionActive = false;
        IsFlowing = false;
        Fault = FaultKind.None;
        IsRecovering = false;
        IsReduced = false;

        var energy = s.EnergyKwh;
        var range = _model.RangeKm(energy);
        var end = _clock;
        var receipt = new ReceiptVm
        {
            Number = $"VH-{end:yyMM}-{++_receiptCounter:0000}",
            DateText = end.ToString("d MMMM yyyy"),
            ShortDate = end.ToString("d MMM"),
            TimeText = $"{s.StartClock:HH:mm} to {end:HH:mm}",
            DurationText = FormatDuration(s.ElapsedSeconds / 60.0),
            VehicleText = _model.Vehicle.Model,
            Kind = _model.Vehicle.Kind,
            ConnectorText = $"{SelectedConnector.Id} · CCS2 {SelectedConnector.RatedKw:0} kW",
            EnergyKwh = energy,
            RangeKm = range,
            Total = s.Cost,
            SocText = $"{s.StartSoc * 100:0}% to {s.Soc * 100:0}%",
            PeakText = $"{s.PeakKw:0} kW",
            AvgPriceText = energy > 0.01 ? $"€{s.Cost / energy:0.000} per kWh" : "n/a",
            MethodText = $"{PayMethod} ···· 4071"
        };

        LastReceipt = receipt;
        CompleteEnergy = energy.ToString("0.0");
        CompleteRange = range.ToString("0");
        CompleteHeadline = s.Soc >= 0.995 ? "Full\nto the brim." : energy < 0.5 ? "Stopped\nearly." : "All\ncharged.";
        History.Insert(0, receipt);
        RebuildHistory();

        SelectedConnector.Status = BayStatus.Available;
        UpdateAvailability();
        Go(Screen.Complete);
    }

    [RelayCommand]
    private void Done()
    {
        PlugStage = PlugStage.Waiting;
        PayStage = PayStage.Choose;
        RefreshVehicleTexts();
        UpdateEstimate();
        Go(Screen.Welcome, true);
    }
}
