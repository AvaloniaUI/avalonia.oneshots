using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightDispatch.Models;

namespace FlightDispatch.ViewModels;

/// <summary>The slide-over drawer for dispatching a hold, release or delay on one flight.</summary>
public partial class ActionDrawerViewModel : ViewModelBase
{
    private const int MaxDelay = 180;
    private const int Step = 5;
    private static readonly TimeSpan AutoCloseAfter = TimeSpan.FromMilliseconds(1900);

    private readonly Action<FlightViewModel> _applied;
    private int _session;

    public ActionDrawerViewModel(Action<FlightViewModel> applied)
    {
        _applied = applied;
        SelectedReason = Reasons[0];
    }

    public IReadOnlyList<DelayOption> QuickOptions { get; } =
        [new(15), new(30), new(45), new(60), new(90)];

    public IReadOnlyList<string> Reasons { get; } =
        ["Weather", "Crew", "Maintenance", "ATC flow", "Late inbound", "Ground handling"];

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    public partial bool IsConfirmed { get; set; }

    [ObservableProperty]
    public partial FlightViewModel? Flight { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HoldCaption), nameof(HoldDetail))]
    public partial bool IsHold { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DelayText))]
    public partial int DelayMinutes { get; set; }

    [ObservableProperty]
    public partial string SelectedReason { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ImpactRow> Impact { get; set; } = [];

    [ObservableProperty]
    public partial string ImpactHeadline { get; set; } = "";

    [ObservableProperty]
    public partial bool HasChanges { get; set; }

    [ObservableProperty]
    public partial string ConfirmLabel { get; set; } = "No changes";

    [ObservableProperty]
    public partial string ConfirmationTitle { get; set; } = "";

    [ObservableProperty]
    public partial string ConfirmationDetail { get; set; } = "";

    public bool IsEditing => !IsConfirmed;
    public string DelayText => DelayMinutes.ToString("00");
    public string HoldCaption => IsHold ? "Holding at gate" : "Released to depart";
    public string HoldDetail => IsHold
        ? "Pushback is blocked until a dispatcher releases the flight."
        : "The flight departs at its estimated time.";

    public void Open(FlightViewModel flight)
    {
        _session++;
        Flight = flight;
        IsConfirmed = false;
        IsHold = flight.IsHeld;
        DelayMinutes = flight.DelayMinutes;
        SelectedReason = string.IsNullOrEmpty(flight.DelayReason) ? Reasons[0] : flight.DelayReason;
        Recalculate();
        IsOpen = true;
    }

    [RelayCommand]
    private void Close()
    {
        _session++;
        IsOpen = false;
    }

    [RelayCommand]
    private void Increase() => DelayMinutes = Math.Min(MaxDelay, DelayMinutes + Step);

    [RelayCommand]
    private void Decrease() => DelayMinutes = Math.Max(0, DelayMinutes - Step);

    [RelayCommand]
    private void SetDelay(DelayOption? option)
    {
        if (option is not null)
        {
            DelayMinutes = option.Minutes;
        }
    }

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (Flight is not { } flight || !HasChanges || IsConfirmed)
        {
            return;
        }

        var wasHeld = flight.IsHeld;
        flight.DelayMinutes = DelayMinutes;
        flight.IsHeld = IsHold;
        flight.DelayReason = DelayMinutes > 0 || IsHold ? SelectedReason : "";
        _applied(flight);

        ConfirmationTitle = IsHold && !wasHeld ? $"{flight.FlightNumber} is on hold"
            : !IsHold && wasHeld ? $"{flight.FlightNumber} released"
            : DelayMinutes > 0 ? $"{flight.FlightNumber} delayed {DelayMinutes} min"
            : $"{flight.FlightNumber} back on schedule";
        ConfirmationDetail = IsHold
            ? $"Gate {flight.Gate} and crew notified. Reason logged: {SelectedReason}."
            : $"New departure {flight.EstimatedText} sent to gate {flight.Gate}, crew and load control.";
        IsConfirmed = true;

        var session = ++_session;
        await Task.Delay(AutoCloseAfter);
        if (session == _session)
        {
            IsOpen = false;
        }
    }

    partial void OnIsHoldChanged(bool value) => Recalculate();

    partial void OnDelayMinutesChanged(int value) => Recalculate();

    partial void OnSelectedReasonChanged(string value) => Recalculate();

    private void Recalculate()
    {
        if (Flight is not { } flight)
        {
            return;
        }

        var etd = flight.ScheduledUtc.AddMinutes(DelayMinutes);
        var atRisk = IsHold
            ? flight.Connections
            : (int)Math.Round(flight.Connections * Math.Min(1, DelayMinutes / 75.0));
        var crewMargin = flight.CrewMarginMinutes - DelayMinutes;
        var gateBuffer = 40 - DelayMinutes;

        Impact =
        [
            new("New departure", IsHold ? "Held, time open" : etd.ToString("HH:mm") + "Z", IsHold),
            new("Connections at risk", atRisk == 0 ? "None" : $"{atRisk} of {flight.Connections} pax", atRisk > 0),
            new("Crew duty margin", crewMargin >= 0 ? $"{crewMargin} min left" : $"Exceeded by {-crewMargin} min", crewMargin < 30),
            new("Gate " + flight.Gate, gateBuffer >= 0 && !IsHold ? $"Clear, {gateBuffer} min buffer" : "Conflict, swap needed", gateBuffer < 0 || IsHold)
        ];

        ImpactHeadline = IsHold
            ? $"{flight.Passengers} passengers wait at gate {flight.Gate}"
            : DelayMinutes == 0 ? "Departs on schedule"
            : $"{flight.Passengers} passengers leave {DelayMinutes} min late";

        var holdChanged = IsHold != flight.IsHeld;
        var delayChanged = DelayMinutes != flight.DelayMinutes;
        var reasonChanged = (IsHold || DelayMinutes > 0) && SelectedReason != flight.DelayReason;
        HasChanges = holdChanged || delayChanged || reasonChanged;

        ConfirmLabel = !HasChanges ? "No changes"
            : holdChanged && IsHold ? "Apply hold"
            : holdChanged ? "Release flight"
            : delayChanged && DelayMinutes == 0 ? "Clear delay"
            : delayChanged ? $"Apply +{DelayMinutes} min"
            : "Update reason";
    }
}
