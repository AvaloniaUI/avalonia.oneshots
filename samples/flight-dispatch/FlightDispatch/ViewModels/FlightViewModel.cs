using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightDispatch.Models;

namespace FlightDispatch.ViewModels;

/// <summary>A departure on the dispatch board.</summary>
public partial class FlightViewModel : ViewModelBase
{
    private readonly Action<FlightViewModel> _select;
    private readonly Action<FlightViewModel> _openActions;

    public FlightViewModel(
        string flightNumber,
        string tail,
        string aircraft,
        string origin,
        string destination,
        string gate,
        DateTime scheduledUtc,
        int delayMinutes,
        bool isBoarding,
        bool isCancelled,
        int passengers,
        int connections,
        int crewMarginMinutes,
        Action<FlightViewModel> select,
        Action<FlightViewModel> openActions)
    {
        FlightNumber = flightNumber;
        Tail = tail;
        Aircraft = aircraft;
        Origin = origin;
        Destination = destination;
        Gate = gate;
        ScheduledUtc = scheduledUtc;
        DelayMinutes = delayMinutes;
        IsBoarding = isBoarding;
        IsCancelled = isCancelled;
        Passengers = passengers;
        Connections = connections;
        CrewMarginMinutes = crewMarginMinutes;
        _select = select;
        _openActions = openActions;
    }

    public string FlightNumber { get; }
    public string Tail { get; }
    public string Aircraft { get; }
    public string Origin { get; }
    public string Destination { get; }
    public string Gate { get; }
    public DateTime ScheduledUtc { get; }
    public bool IsBoarding { get; }
    public bool IsCancelled { get; }
    public int Passengers { get; }
    public int Connections { get; }
    public int CrewMarginMinutes { get; }

    public string Route => $"{Origin} → {Destination}";
    public string ScheduledText => ScheduledUtc.ToString("HH:mm") + "Z";
    public string PassengersText => $"{Passengers} pax · {Connections} connecting";
    public string Summary => $"{Aircraft} · {Tail} · Gate {Gate}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedText), nameof(StatusText), nameof(IsOnTime), nameof(IsDelayed), nameof(Milestones), nameof(Phases))]
    public partial int DelayMinutes { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsOnTime), nameof(IsDelayed), nameof(IsPriority), nameof(Milestones))]
    public partial bool IsHeld { get; set; }

    [ObservableProperty]
    public partial string DelayReason { get; set; } = "";

    /// <summary>True while this flight's timeline is on the main chart.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public DateTime EstimatedUtc => ScheduledUtc.AddMinutes(DelayMinutes);
    public string EstimatedText => EstimatedUtc.ToString("HH:mm") + "Z";

    public string StatusText =>
        IsCancelled ? "CANCELLED"
        : IsHeld ? "HOLD"
        : DelayMinutes > 0 ? $"DELAYED +{DelayMinutes}"
        : IsBoarding ? "BOARDING"
        : "ON TIME";

    /// <summary>On-time colour: departing as scheduled.</summary>
    public bool IsOnTime => !IsCancelled && !IsHeld && DelayMinutes == 0;

    /// <summary>Delay colour: late or cancelled.</summary>
    public bool IsDelayed => IsCancelled || (!IsHeld && DelayMinutes > 0);

    /// <summary>Accent colour: waiting on a dispatcher.</summary>
    public bool IsPriority => IsHeld && !IsCancelled;

    /// <summary>Turnaround milestones, measured back from the estimated departure.</summary>
    public IReadOnlyList<Milestone> Milestones
    {
        get
        {
            var now = DateTime.UtcNow;
            var etd = EstimatedUtc;
            (string Name, int Offset, bool SlipsWithDelay)[] plan =
            [
                ("On blocks", -55, false),
                ("Deplaned", -43, false),
                ("Cabin ready", -34, false),
                ("Fuel complete", -27, true),
                ("Boarding", -24, true),
                ("Doors closed", -6, true),
                ("Pushback", 0, true)
            ];

            var result = new List<Milestone>(plan.Length);
            var activeAssigned = false;
            foreach (var (name, offset, slips) in plan)
            {
                var time = (slips ? etd : ScheduledUtc).AddMinutes(offset);
                MilestoneState state;
                if (IsCancelled)
                {
                    state = time <= now ? MilestoneState.Done : MilestoneState.Late;
                }
                else if (time <= now && !(IsHeld && slips))
                {
                    state = MilestoneState.Done;
                }
                else if (!activeAssigned)
                {
                    state = IsHeld ? MilestoneState.Late : MilestoneState.Active;
                    activeAssigned = true;
                }
                else
                {
                    state = slips && DelayMinutes > 0 ? MilestoneState.Late : MilestoneState.Pending;
                }

                result.Add(new Milestone(name, time.ToString("HH:mm") + "Z", state));
            }

            return result;
        }
    }

    /// <summary>Turnaround phases for the Gantt view.</summary>
    public IReadOnlyList<PhaseTask> Phases
    {
        get
        {
            var now = DateTime.UtcNow;
            var etd = EstimatedUtc;
            (string Name, DateTime Start, DateTime End)[] plan =
            [
                ("Deplaning", ScheduledUtc.AddMinutes(-55), ScheduledUtc.AddMinutes(-43)),
                ("Cabin service", ScheduledUtc.AddMinutes(-45), ScheduledUtc.AddMinutes(-34)),
                ("Catering", ScheduledUtc.AddMinutes(-41), ScheduledUtc.AddMinutes(-31)),
                ("Fuelling", ScheduledUtc.AddMinutes(-42), etd.AddMinutes(-27)),
                ("Boarding", etd.AddMinutes(-24), etd.AddMinutes(-6)),
                ("Pushback", etd.AddMinutes(-6), etd.AddMinutes(2))
            ];

            var result = new List<PhaseTask>(plan.Length);
            foreach (var (name, start, end) in plan)
            {
                var span = (end - start).TotalMinutes;
                var done = span <= 0 ? 0 : Math.Clamp((now - start).TotalMinutes / span, 0, 1);
                result.Add(new PhaseTask { TaskName = name, Start = start, End = end, Progress = Math.Round(done * 100) });
            }

            return result;
        }
    }

    [RelayCommand]
    private void Select() => _select(this);

    [RelayCommand]
    private void OpenActions() => _openActions(this);
}
