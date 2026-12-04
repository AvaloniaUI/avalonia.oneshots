using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrailCrew.Localization;
using TrailCrew.Models;
using TrailCrew.Services;
using TrailCrew.Theme;

namespace TrailCrew.ViewModels;

public enum RunStatus { Live, Soon, Today, Upcoming, Full, Completed, Cancelled }

/// <summary>The weekly run schedule.</summary>
public partial class RunsViewModel : ViewModelBase
{
    private readonly IClubCloud _cloud;
    private readonly SyncTracker _sync;
    private readonly List<RunVm> _all = [];
    private DayChipVm? _selectedDay;

    public RunsViewModel(IClubCloud cloud, SyncTracker sync)
    {
        _cloud = cloud;
        _sync = sync;
    }

    public ObservableCollection<DayChipVm> Days { get; } = [];

    public ObservableCollection<RunVm> VisibleRuns { get; } = [];

    /// <summary>The next session that has not started yet, shown in the banner.</summary>
    [ObservableProperty]
    public partial RunVm? NextUp { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    public void Load(ClubData data)
    {
        foreach (var run in data.Runs.OrderBy(r => r.Start))
            _all.Add(new RunVm(run, data.Me.Id, this));

        Days.Add(new DayChipVm(null, this) { IsSelected = true });
        foreach (var date in _all.Select(r => r.Date).Distinct())
            Days.Add(new DayChipVm(date, this));
        _selectedDay = Days[0];

        ApplyFilter();
        PickNext();
    }

    public void OnRunChanged(string id)
    {
        _all.FirstOrDefault(r => r.Id == id)?.RefreshAll();
        PickNext();
    }

    /// <summary>Called on a clock tick and on a language change.</summary>
    public void Refresh()
    {
        foreach (var run in _all) run.RefreshAll();
        foreach (var day in Days) day.RefreshAll();
        PickNext();
    }

    internal void SelectDay(DayChipVm chip)
    {
        if (_selectedDay is not null) _selectedDay.IsSelected = false;
        _selectedDay = chip;
        chip.IsSelected = true;
        ApplyFilter();
    }

    internal void SetRsvp(RunVm run, RsvpStatus status) =>
        _ = _sync.Run(_cloud.SetRunRsvpAsync(run.Id, status));

    private void ApplyFilter()
    {
        VisibleRuns.Clear();
        var date = _selectedDay?.Date;
        foreach (var run in _all.Where(r => date is null || r.Date == date))
            VisibleRuns.Add(run);
        IsEmpty = VisibleRuns.Count == 0;
    }

    private void PickNext()
    {
        var now = DateTime.Now;
        NextUp = _all.FirstOrDefault(r => r.Start > now && r.Status is not (RunStatus.Cancelled or RunStatus.Full));
    }
}

public partial class DayChipVm : ViewModelBase
{
    private readonly RunsViewModel _owner;

    public DayChipVm(DateTime? date, RunsViewModel owner)
    {
        Date = date;
        _owner = owner;
    }

    /// <summary>Null for the "all week" chip.</summary>
    public DateTime? Date { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string Label => Date switch
    {
        null => Loc.T("AllDays"),
        { } d when d == DateTime.Today => Loc.T("StToday"),
        { } d => $"{Loc.Days[(int)d.DayOfWeek]} {d.Day}",
    };

    [RelayCommand]
    private void Select() => _owner.SelectDay(this);
}

public partial class RunVm : ViewModelBase
{
    private readonly RunSession _run;
    private readonly string _me;
    private readonly RunsViewModel _owner;

    public RunVm(RunSession run, string me, RunsViewModel owner)
    {
        _run = run;
        _me = me;
        _owner = owner;
    }

    public string Id => _run.Id;
    public string Title => _run.Title;
    public string Location => _run.Location;
    public DateTime Start => _run.Start;
    public DateTime Date => _run.Start.Date;
    public bool HasHydration => _run.HasHydration;

    public string DayText => Loc.Date(_run.Start).ToUpperInvariant();
    public string TimeText => Loc.Time(_run.Start);
    public string DistanceText => $"{Loc.Num(_run.DistanceKm)} km";
    public string ElevationText => $"{_run.ElevationM} m";
    public string PaceText => Loc.T("Pace" + _run.Pace);

    private RsvpStatus Mine => _run.Rsvps.GetValueOrDefault(_me);
    private int Going => _run.Rsvps.Values.Count(v => v == RsvpStatus.Going);
    private int MaybeCount => _run.Rsvps.Values.Count(v => v == RsvpStatus.Maybe);

    public RunStatus Status
    {
        get
        {
            var now = DateTime.Now;
            if (_run.Cancelled) return RunStatus.Cancelled;
            if (now >= _run.End) return RunStatus.Completed;
            if (now >= _run.Start) return RunStatus.Live;
            if ((_run.Start - now).TotalMinutes <= 120) return RunStatus.Soon;
            if (Going >= _run.Capacity && Mine != RsvpStatus.Going) return RunStatus.Full;
            return _run.Start.Date == now.Date ? RunStatus.Today : RunStatus.Upcoming;
        }
    }

    public string StatusText => Loc.T("St" + Status);
    public bool IsLive => Status == RunStatus.Live;
    public double CardOpacity => Status is RunStatus.Completed or RunStatus.Cancelled ? 0.62 : 1;

    public IBrush StatusFg => Status switch
    {
        RunStatus.Live or RunStatus.Today => Palette.Ink,
        RunStatus.Soon => Palette.Amber,
        RunStatus.Upcoming => Palette.Teal,
        RunStatus.Full => Palette.Muted,
        RunStatus.Completed => Palette.Muted,
        _ => Palette.Coral,
    };

    public IBrush StatusBg => Status switch
    {
        RunStatus.Live => Palette.Amber,
        RunStatus.Soon => Palette.AmberSoft,
        RunStatus.Today => Palette.Teal,
        RunStatus.Upcoming => Palette.TealSoft,
        RunStatus.Cancelled => Palette.CoralSoft,
        _ => Palette.MutedSoft,
    };

    public IBrush Stripe => Status switch
    {
        RunStatus.Live or RunStatus.Soon => Palette.Amber,
        RunStatus.Today or RunStatus.Upcoming => Palette.Teal,
        RunStatus.Cancelled => Palette.Coral,
        _ => Palette.Stroke,
    };

    /// <summary>"Starts in 40 min" for the banner.</summary>
    public string CountdownText
    {
        get
        {
            var minutes = (int)Math.Ceiling((_run.Start - DateTime.Now).TotalMinutes);
            if (minutes <= 0) return Loc.F("StartedAgo", -minutes);
            if (minutes < 60) return Loc.F("StartsInMin", minutes);
            if (minutes < 24 * 60) return Loc.F("StartsInHours", minutes / 60, minutes % 60);
            return $"{Loc.Date(_run.Start)} · {TimeText}";
        }
    }

    public double GoingValue => Going;
    public double CapacityValue => _run.Capacity;
    public string GoingText => Loc.F("GoingCountFmt", Going, _run.Capacity);
    public string MaybeText => Loc.F("MaybeCountFmt", MaybeCount);

    public bool IsGoing => Mine == RsvpStatus.Going;
    public bool IsMaybe => Mine == RsvpStatus.Maybe;
    public bool IsOut => Mine == RsvpStatus.Declined;
    public bool CanRsvp => Status is not (RunStatus.Completed or RunStatus.Cancelled or RunStatus.Live);
    public bool CanGo => CanRsvp && (IsGoing || Going < _run.Capacity);

    /// <summary>Sets the RSVP; choosing the current answer again clears it.</summary>
    [RelayCommand]
    private void Rsvp(string status)
    {
        var chosen = Enum.Parse<RsvpStatus>(status);
        _owner.SetRsvp(this, chosen == Mine ? RsvpStatus.None : chosen);
    }
}
