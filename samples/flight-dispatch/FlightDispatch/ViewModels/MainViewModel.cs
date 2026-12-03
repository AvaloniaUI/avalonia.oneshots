using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls.Charts;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightDispatch.Models;
using FlightDispatch.Services;

namespace FlightDispatch.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private const string AllCategories = "All";

    private readonly List<FlightViewModel> _flights;
    private readonly List<WatchItemViewModel> _watchlist;
    private readonly IReadOnlyList<Bulletin> _bulletins;
    private readonly DispatcherTimer _timer;
    private readonly Random _random = new(11);
    private readonly double _delayTotal;
    private int _ticks;

    public MainViewModel()
    {
        var now = DateTime.UtcNow;

        Drawer = new ActionDrawerViewModel(_ => RefreshBoard());
        _flights = OpsData.CreateFlights(now, SelectFlight, flight => Drawer.Open(flight));
        _watchlist = OpsData.CreateWatchlist(_flights);
        _bulletins = OpsData.CreateBulletins(now);

        Timeframes = OpsData.CreateTimeframes(now);
        SelectedTimeframe = Timeframes[1];

        Fleet = OpsData.CreateFleet();
        DelayCauses = OpsData.CreateDelayCauses();
        DelayPalette = ChartPalette.FromBrushes(DelayCauses.Select(c => c.Swatch).ToArray());
        _delayTotal = DelayCauses.Sum(c => c.Minutes);

        Categories = new[] { AllCategories }
            .Concat(_bulletins.Select(b => b.Category).Distinct())
            .Select(name => new BulletinCategoryViewModel(
                name,
                name == AllCategories ? _bulletins.Count : _bulletins.Count(b => b.Category == name)))
            .ToList();
        SelectedCategory = Categories[0];

        VisibleFlights = _flights;
        VisibleWatchlist = _watchlist;
        VisibleBulletins = _bulletins;
        TickerItems = [];
        ClockText = "";
        DateText = "";
        DonutValue = "";
        DonutLabel = "";
        SearchText = "";

        HoverCause(-1);
        UpdateClock();
        RefreshBoard();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
    }

    public ActionDrawerViewModel Drawer { get; }

    public IReadOnlyList<TimeframeData> Timeframes { get; }
    public IReadOnlyList<FleetItemViewModel> Fleet { get; }
    public IReadOnlyList<DelayCause> DelayCauses { get; }
    public ChartPalette DelayPalette { get; }
    public IReadOnlyList<BulletinCategoryViewModel> Categories { get; }

    public string HubCode => OpsData.Hub;

    [ObservableProperty]
    public partial string ClockText { get; set; }

    [ObservableProperty]
    public partial string DateText { get; set; }

    [ObservableProperty]
    public partial int ActiveFlights { get; set; } = 147;

    [ObservableProperty]
    public partial int OnTimeCount { get; set; }

    [ObservableProperty]
    public partial int DelayedCount { get; set; }

    [ObservableProperty]
    public partial int PriorityCount { get; set; }

    [ObservableProperty]
    public partial string OnTimeRate { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<TickerItem> TickerItems { get; set; }

    [ObservableProperty]
    public partial TimeframeData SelectedTimeframe { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoFlights), nameof(HasNoWatchItems), nameof(FlightCountText))]
    public partial IReadOnlyList<FlightViewModel> VisibleFlights { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoWatchItems))]
    public partial IReadOnlyList<WatchItemViewModel> VisibleWatchlist { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Bulletin> VisibleBulletins { get; set; }

    [ObservableProperty]
    public partial BulletinCategoryViewModel SelectedCategory { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFlightMode), nameof(IsOverviewMode))]
    public partial FlightViewModel? SelectedFlight { get; set; }

    [ObservableProperty]
    public partial string DonutValue { get; set; }

    [ObservableProperty]
    public partial string DonutLabel { get; set; }

    public bool IsFlightMode => SelectedFlight is not null;
    public bool IsOverviewMode => SelectedFlight is null;
    public bool HasNoFlights => VisibleFlights.Count == 0;
    public bool HasNoWatchItems => VisibleWatchlist.Count == 0;
    public string FlightCountText => $"{VisibleFlights.Count} of {_flights.Count} departures";

    /// <summary>Updates the donut's centre label for the hovered slice; -1 shows the total.</summary>
    public void HoverCause(int index)
    {
        if (index >= 0 && index < DelayCauses.Count)
        {
            var cause = DelayCauses[index];
            DonutValue = $"{cause.Minutes:0}";
            DonutLabel = $"{cause.Label} · {cause.Share}";
        }
        else
        {
            DonutValue = $"{_delayTotal:N0}";
            DonutLabel = "delay minutes today";
        }
    }

    [RelayCommand]
    private void BackToOverview() => SelectedFlight = null;

    [RelayCommand]
    private void ClearSearch() => SearchText = "";

    private void SelectFlight(FlightViewModel flight) => SelectedFlight = flight;

    partial void OnSelectedFlightChanged(FlightViewModel? oldValue, FlightViewModel? newValue)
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

    partial void OnSearchTextChanged(string value) => ApplyFilters();

    partial void OnSelectedCategoryChanged(BulletinCategoryViewModel value) => ApplyFilters();

    private void ApplyFilters()
    {
        var query = (SearchText ?? "").Trim();

        bool Matches(FlightViewModel f) =>
            query.Length == 0
            || Contains(f.FlightNumber, query)
            || Contains(f.FlightNumber.Replace(" ", ""), query)
            || Contains(f.Tail, query)
            || Contains(f.Destination, query)
            || Contains(f.Gate, query)
            || Contains(f.Aircraft, query)
            || Contains(f.StatusText, query);

        VisibleFlights = query.Length == 0 ? _flights : _flights.Where(Matches).ToList();
        VisibleWatchlist = query.Length == 0 ? _watchlist : _watchlist.Where(w => Matches(w.Flight)).ToList();

        var category = SelectedCategory?.Name ?? AllCategories;
        VisibleBulletins = _bulletins
            .Where(b => category == AllCategories || b.Category == category)
            .Where(b => query.Length == 0 || Contains(b.Title, query) || Contains(b.Body, query) || Contains(b.Category, query))
            .ToList();
    }

    private static bool Contains(string text, string query) =>
        text.Contains(query, StringComparison.OrdinalIgnoreCase);

    /// <summary>Recomputes everything derived from flight state after a dispatch action.</summary>
    private void RefreshBoard()
    {
        var onTime = _flights.Count(f => f.IsOnTime);
        var delayed = _flights.Count(f => f.IsDelayed);

        // The board shows the next departures; the rest of today's schedule is a fixed baseline.
        OnTimeCount = 238 + onTime;
        DelayedCount = 21 + delayed;
        PriorityCount = _flights.Count(f => f.IsPriority);
        OnTimeRate = $"{OnTimeCount * 100.0 / (OnTimeCount + DelayedCount):0.0}%";

        var items = _flights
            .Select(f => new TickerItem(
                f.FlightNumber,
                f.Route,
                f.Gate,
                f.IsCancelled || f.IsHeld ? f.StatusText : $"{f.StatusText} · {f.EstimatedText}",
                f.IsOnTime,
                f.IsDelayed,
                f.IsPriority))
            .ToList();

        // Twice over, so the strip can loop without a seam.
        TickerItems = items.Concat(items).ToList();
    }

    private void OnTick()
    {
        UpdateClock();

        _ticks++;
        if (_ticks % 4 == 0)
        {
            // Wheels-up and wheels-down events from the live feed.
            ActiveFlights = Math.Clamp(ActiveFlights + _random.Next(-2, 3), 139, 156);
        }
    }

    private void UpdateClock()
    {
        var now = DateTime.UtcNow;
        ClockText = now.ToString("HH:mm:ss");
        DateText = now.ToString("ddd dd MMM").ToUpperInvariant();
    }
}
