using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FlightDispatch.ViewModels;

/// <summary>A monitored flight in the sidebar watchlist.</summary>
public partial class WatchItemViewModel : ViewModelBase
{
    public WatchItemViewModel(
        FlightViewModel flight,
        IReadOnlyList<double> trend,
        string trendCaption,
        string phase,
        string altitude,
        string groundSpeed,
        string note)
    {
        Flight = flight;
        Trend = trend;
        TrendCaption = trendCaption;
        _phase = phase;
        Altitude = altitude;
        GroundSpeed = groundSpeed;
        Note = note;

        // The phase line follows the hold switch, so it never contradicts the status pill.
        flight.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FlightViewModel.IsHeld))
            {
                OnPropertyChanged(nameof(Phase));
            }
        };
    }

    private readonly string _phase;

    public FlightViewModel Flight { get; }

    /// <summary>Recent readings for the sparkline.</summary>
    public IReadOnlyList<double> Trend { get; }

    public string TrendCaption { get; }
    public string Phase => Flight.IsHeld ? "At gate, on hold" : _phase;
    public string Altitude { get; }
    public string GroundSpeed { get; }
    public string Note { get; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;
}

/// <summary>A fleet type in the utilization card.</summary>
public sealed class FleetItemViewModel
{
    public FleetItemViewModel(int index, string type, int inService, int total, double utilization, string hoursPerDay, int grounded)
    {
        Index = index;
        Type = type;
        InService = inService;
        Total = total;
        Utilization = utilization;
        HoursPerDay = hoursPerDay;
        Grounded = grounded;
    }

    /// <summary>Row position, used to stagger the bar animation.</summary>
    public int Index { get; }

    public string Type { get; }
    public int InService { get; }
    public int Total { get; }

    /// <summary>Share of the fleet type flying or turning, 0 to 1.</summary>
    public double Utilization { get; }

    public string HoursPerDay { get; }
    public int Grounded { get; }

    public string CountText => $"{InService}/{Total}";
    public string Detail => $"{InService} of {Total} flying · {HoursPerDay}";
    public string PercentText => $"{Utilization * 100:0}%";
    public bool HasGrounded => Grounded > 0;
    public string GroundedText => $"{Grounded} AOG";
}

/// <summary>A filter chip above the ops bulletin feed.</summary>
public sealed class BulletinCategoryViewModel
{
    public BulletinCategoryViewModel(string name, int count)
    {
        Name = name;
        Count = count;
    }

    public string Name { get; }
    public int Count { get; }
    public string CountText => Count.ToString();
}

/// <summary>A quick-select button in the delay stepper.</summary>
public sealed class DelayOption
{
    public DelayOption(int minutes) => Minutes = minutes;

    public int Minutes { get; }
    public string Label => $"+{Minutes}";
}
