using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ForecastPlanner.Controls;
using ForecastPlanner.Models;
using ForecastPlanner.Services;

namespace ForecastPlanner.ViewModels;

/// <summary>
/// The single view model behind <c>MainView</c>: navigation, the current location and its forecast,
/// and the settings that change how everything is formatted. Planner and places live in the other
/// half of this partial class.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly Units _units = new();
    private Forecast _forecast;
    private bool _loading;

    public MainViewModel()
    {
        NavItems =
        [
            new NavItem("Forecast", Icons.Cloud, null, NavigateCommand,
                new NavItem("Today", Icons.Today, Section.Today, NavigateCommand),
                new NavItem("Hourly", Icons.Clock, Section.Hourly, NavigateCommand),
                new NavItem("10-day outlook", Icons.Calendar, Section.Outlook, NavigateCommand))
            {
                IsExpanded = true
            },
            new NavItem("Planner", Icons.Clipboard, null, NavigateCommand,
                new NavItem("My day", Icons.Checklist, Section.Planner, NavigateCommand),
                new NavItem("Week ahead", Icons.Week, Section.Week, NavigateCommand))
            {
                IsExpanded = true
            },
            new NavItem("Places", Icons.Pin, Section.Places, NavigateCommand),
            new NavItem("Settings", Icons.Settings, Section.Settings, NavigateCommand)
        ];

        CurrentCity = CityCatalog.Default;
        _forecast = ForecastGenerator.Create(CurrentCity, DateTime.UtcNow);

        SeedTasks();
        SeedPlaces();
        Rebuild();
        UpdateNavigation();
    }

    /// <summary>Raised when a day should open as a detail page on top of the current section.</summary>
    public event Action? DayDetailRequested;

    /// <summary>Raised when the section that is already showing is picked again in the navigation pane.</summary>
    public event Action? SectionReselected;

    public IReadOnlyList<NavItem> NavItems { get; }

    public IReadOnlyList<City> AllCities => CityCatalog.All;

    public string[] WindUnitChoices { get; } = ["Kilometres per hour", "Miles per hour", "Metres per second"];

    public string[] ThemeChoices { get; } = ["Match system", "Light", "Dark"];

    // ----- shell -------------------------------------------------------------------------------

    [ObservableProperty]
    public partial Section CurrentSection { get; set; }

    [ObservableProperty]
    public partial string BarTitle { get; set; } = "Today";

    [ObservableProperty]
    public partial bool IsDetailOpen { get; set; }

    [ObservableProperty]
    public partial City CurrentCity { get; set; }

    [ObservableProperty]
    public partial string LocationTitle { get; set; } = "";

    [ObservableProperty]
    public partial string LocationSubtitle { get; set; } = "";

    [ObservableProperty]
    public partial WeatherCondition CurrentCondition { get; set; }

    [ObservableProperty]
    public partial bool IsNight { get; set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Up to date";

    // ----- settings ----------------------------------------------------------------------------

    [ObservableProperty]
    public partial int ThemeIndex { get; set; }

    /// <summary>Set by the view, which is the only place that knows the resolved theme.</summary>
    [ObservableProperty]
    public partial bool IsDarkActive { get; set; }

    [ObservableProperty]
    public partial bool ReduceMotion { get; set; }

    [ObservableProperty]
    public partial bool UseFahrenheit { get; set; }

    [ObservableProperty]
    public partial int WindUnitIndex { get; set; }

    [ObservableProperty]
    public partial bool Use24Hour { get; set; } = true;

    // ----- today -------------------------------------------------------------------------------

    [ObservableProperty]
    public partial string CurrentTemp { get; set; } = "";

    [ObservableProperty]
    public partial string ConditionText { get; set; } = "";

    [ObservableProperty]
    public partial string FeelsLike { get; set; } = "";

    [ObservableProperty]
    public partial string HighLow { get; set; } = "";

    [ObservableProperty]
    public partial string Headline { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<HourItem> HourlyStrip { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MetricItem> Metrics { get; set; } = [];

    // ----- hourly and outlook ------------------------------------------------------------------

    [ObservableProperty]
    public partial IReadOnlyList<HourItem> HourlyRows { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TrendPoint> HourlyTrend { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<DayItem> Days { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TrendPoint> DailyTrend { get; set; } = [];

    [ObservableProperty]
    public partial string TempAxisTitle { get; set; } = "°C";

    [ObservableProperty]
    public partial string WindAxisTitle { get; set; } = "km/h";

    // ----- day detail --------------------------------------------------------------------------

    [ObservableProperty]
    public partial DayItem? SelectedDay { get; set; }

    [ObservableProperty]
    public partial string DetailTitle { get; set; } = "";

    [ObservableProperty]
    public partial string DetailSummary { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<HourItem> DetailHours { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MetricItem> DetailMetrics { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TrendPoint> DetailTrend { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<PlanTask> DetailTasks { get; set; } = [];

    [ObservableProperty]
    public partial bool DetailHasTasks { get; set; }

    // ----- commands ----------------------------------------------------------------------------

    [RelayCommand]
    private void Navigate(NavItem? item)
    {
        if (item is null)
            return;

        if (item.IsGroup)
            item.IsExpanded = !item.IsExpanded;
        else if (item.Section is { } section)
        {
            if (CurrentSection == section)
                SectionReselected?.Invoke();
            else
                CurrentSection = section;
        }
    }

    [RelayCommand]
    private void GoTo(Section section) => CurrentSection = section;

    [RelayCommand]
    private void OpenDay(DayItem? day)
    {
        if (day is null)
            return;

        SelectedDay = day;
        BuildDetail(day.Index);
        DayDetailRequested?.Invoke();
    }

    [RelayCommand]
    private void SelectCity(City? city)
    {
        if (city is null || city == CurrentCity)
            return;
        CurrentCity = city;
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsRefreshing)
            return;

        IsRefreshing = true;
        StatusText = "Updating";
        await Task.Delay(1100);
        Rebuild();
        IsRefreshing = false;
        StatusText = "Updated " + _units.Time(_forecast.LocalNow);
    }

    [RelayCommand]
    private void ToggleTheme() => ThemeIndex = IsDarkActive ? 1 : 2;

    // ----- change handlers ---------------------------------------------------------------------

    partial void OnCurrentSectionChanged(Section value) => UpdateNavigation();

    partial void OnIsDetailOpenChanged(bool value) => UpdateBarTitle();

    partial void OnCurrentCityChanged(City value)
    {
        if (_forecast is null)
            return;
        Rebuild();
    }

    partial void OnUseFahrenheitChanged(bool value) => Rebuild();

    partial void OnWindUnitIndexChanged(int value) => Rebuild();

    partial void OnUse24HourChanged(bool value) => Rebuild();

    partial void OnReduceMotionChanged(bool value) => Motion.Enabled = !value;

    private void UpdateNavigation()
    {
        foreach (var item in NavItems)
        {
            item.IsSelected = item.Section == CurrentSection;
            var any = false;
            foreach (var child in item.Children)
            {
                child.IsSelected = child.Section == CurrentSection;
                any |= child.IsSelected;
            }

            item.HasSelectedChild = any;
        }

        UpdateBarTitle();
    }

    private void UpdateBarTitle()
    {
        BarTitle = IsDetailOpen
            ? DetailTitle
            : CurrentSection switch
            {
                Section.Today => "Today",
                Section.Hourly => "Hourly forecast",
                Section.Outlook => "10-day outlook",
                Section.Planner => "My day",
                Section.Week => "Week ahead",
                Section.Places => "Places",
                _ => "Settings"
            };
    }

    // ----- building display data ---------------------------------------------------------------

    private void Rebuild()
    {
        if (_loading)
            return;

        _loading = true;
        try
        {
            _units.Fahrenheit = UseFahrenheit;
            _units.Wind = (WindUnit)Math.Clamp(WindUnitIndex, 0, 2);
            _units.Use24Hour = Use24Hour;
            _forecast = ForecastGenerator.Create(CurrentCity, DateTime.UtcNow);

            TempAxisTitle = _units.TempSymbol;
            WindAxisTitle = _units.WindSymbol;

            BuildToday();
            BuildHourly();
            BuildOutlook();
            BuildPlanner();
            BuildPlaces();
            if (SelectedDay is { } day)
                BuildDetail(day.Index);
        }
        finally
        {
            _loading = false;
        }
    }

    private void BuildToday()
    {
        var now = _forecast.Current;
        var today = _forecast.Today;
        var next = _forecast.Upcoming(24);

        CurrentCondition = now.Condition;
        IsNight = now.IsNight;
        LocationTitle = CurrentCity.DisplayName;
        LocationSubtitle = Units.LongDate(_forecast.LocalNow) + " · " + _units.Time(_forecast.LocalNow);

        CurrentTemp = _units.Temp(now.TempC);
        ConditionText = Units.Describe(now.Condition, now.IsNight);
        FeelsLike = "Feels like " + _units.Temp(now.FeelsC);
        HighLow = "High " + _units.Temp(today.HighC) + " · Low " + _units.Temp(today.LowC);
        Headline = BuildHeadline(next);

        var strip = new List<HourItem>(next.Count);
        for (var i = 0; i < next.Count; i++)
            strip.Add(ToHourItem(next[i], i == 0));
        HourlyStrip = strip;

        var later = next[Math.Min(3, next.Count - 1)];
        var trend = later.PressureHpa - now.PressureHpa;
        Metrics =
        [
            new MetricItem
            {
                Icon = Icons.Wind,
                Title = "Wind",
                Value = _units.WindSpeed(now.WindKph),
                Detail = "From the " + Units.Direction(now.WindDirection) + ", gusts " + _units.WindSpeed(now.GustKph)
            },
            new MetricItem
            {
                Icon = Icons.Drop,
                Title = "Humidity",
                Value = now.Humidity + "%",
                Detail = "Dew point " + _units.Temp(now.TempC - (100 - now.Humidity) / 5.0)
            },
            new MetricItem
            {
                Icon = Icons.Sun,
                Title = "UV index",
                Value = Math.Round(now.Uv).ToString("0", CultureInfo.InvariantCulture),
                Detail = Units.UvLevel(now.Uv) + ", peaks at " +
                         Math.Round(today.UvMax).ToString("0", CultureInfo.InvariantCulture)
            },
            new MetricItem
            {
                Icon = Icons.Gauge,
                Title = "Pressure",
                Value = Math.Round(now.PressureHpa).ToString("0", CultureInfo.InvariantCulture) + " hPa",
                Detail = trend > 0.6 ? "Rising" : trend < -0.6 ? "Falling" : "Steady"
            },
            new MetricItem
            {
                Icon = Icons.Eye,
                Title = "Visibility",
                Value = Distance(now.VisibilityKm),
                Detail = now.VisibilityKm switch
                {
                    < 1 => "Dense fog",
                    < 6 => "Reduced",
                    < 12 => "Good",
                    _ => "Clear view"
                }
            },
            new MetricItem
            {
                Icon = Icons.Sunrise,
                Title = "Sunrise",
                Value = _units.Time(today.Sunrise),
                Detail = "Sunset " + _units.Time(today.Sunset)
            }
        ];
    }

    private void BuildHourly()
    {
        var next = _forecast.Upcoming(24);
        var rows = new List<HourItem>(next.Count);
        var points = new List<TrendPoint>(next.Count);
        for (var i = 0; i < next.Count; i++)
        {
            var hour = next[i];
            rows.Add(ToHourItem(hour, i == 0));
            points.Add(ToTrendPoint(hour));
        }

        HourlyRows = rows;
        HourlyTrend = points;
    }

    private void BuildOutlook()
    {
        double min = double.MaxValue, max = double.MinValue;
        foreach (var day in _forecast.Days)
        {
            min = Math.Min(min, day.LowC);
            max = Math.Max(max, day.HighC);
        }

        var range = Math.Max(1, max - min);
        var items = new List<DayItem>(_forecast.Days.Count);
        var points = new List<TrendPoint>(_forecast.Days.Count);
        for (var i = 0; i < _forecast.Days.Count; i++)
        {
            var day = _forecast.Days[i];
            items.Add(new DayItem
            {
                Day = day,
                Index = i,
                Name = i == 0 ? "Today" : i == 1 ? "Tomorrow" : Units.Day(day.Date),
                Date = Units.ShortDate(day.Date),
                Condition = day.Condition,
                Summary = Units.Describe(day.Condition),
                High = _units.Temp(day.HighC),
                Low = _units.Temp(day.LowC),
                Rain = day.PrecipChance + "%",
                Wind = _units.WindSpeed(day.WindKph),
                BarStart = (day.LowC - min) / range,
                BarEnd = (day.HighC - min) / range,
                OpenCommand = OpenDayCommand
            });
            points.Add(new TrendPoint
            {
                Label = Units.ShortDay(day.Date) + " " + day.Date.Day.ToString(CultureInfo.InvariantCulture),
                High = _units.TempValue(day.HighC),
                Low = _units.TempValue(day.LowC),
                Rain = day.PrecipChance,
                Wind = _units.WindValue(day.WindKph)
            });
        }

        Days = items;
        DailyTrend = points;
    }

    private void BuildDetail(int index)
    {
        index = Math.Clamp(index, 0, _forecast.Days.Count - 1);
        var day = _forecast.Days[index];

        DetailTitle = index == 0 ? "Today" : Units.LongDate(day.Date);
        DetailSummary = Units.Describe(day.Condition) + " · High " + _units.Temp(day.HighC) +
                        " · Low " + _units.Temp(day.LowC);

        var hours = new List<HourItem>(24);
        var points = new List<TrendPoint>(24);
        foreach (var hour in day.Hours)
        {
            points.Add(ToTrendPoint(hour));
            if (hour.Time.Hour % 3 == 0)
                hours.Add(ToHourItem(hour, false));
        }

        DetailHours = hours;
        DetailTrend = points;
        DetailMetrics =
        [
            new MetricItem
            {
                Icon = Icons.Umbrella,
                Title = "Precipitation",
                Value = day.PrecipChance + "%",
                Detail = day.PrecipMm < 0.05
                    ? "Hardly any expected"
                    : day.PrecipMm.ToString("0.0", CultureInfo.InvariantCulture) + " mm expected"
            },
            new MetricItem
            {
                Icon = Icons.Wind,
                Title = "Wind",
                Value = _units.WindSpeed(day.WindKph),
                Detail = "Strongest of the day"
            },
            new MetricItem
            {
                Icon = Icons.Sun,
                Title = "UV index",
                Value = Math.Round(day.UvMax).ToString("0", CultureInfo.InvariantCulture),
                Detail = Units.UvLevel(day.UvMax)
            },
            new MetricItem
            {
                Icon = Icons.Drop,
                Title = "Humidity",
                Value = day.Humidity + "%",
                Detail = "Daily average"
            },
            new MetricItem
            {
                Icon = Icons.Sunrise,
                Title = "Sunrise",
                Value = _units.Time(day.Sunrise),
                Detail = "First light"
            },
            new MetricItem
            {
                Icon = Icons.Sunset,
                Title = "Sunset",
                Value = _units.Time(day.Sunset),
                Detail = DayLength(day)
            }
        ];

        var tasks = new List<PlanTask>();
        foreach (var task in _tasks)
        {
            if (task.DayOffset == index)
                tasks.Add(task);
        }

        tasks.Sort((a, b) => a.Hour.CompareTo(b.Hour));
        DetailTasks = tasks;
        DetailHasTasks = tasks.Count > 0;
        UpdateBarTitle();
    }

    private HourItem ToHourItem(HourForecast hour, bool isNow) => new()
    {
        Time = isNow ? "Now" : _units.Hour(hour.Time),
        Condition = hour.Condition,
        IsNight = hour.IsNight,
        Temp = _units.Temp(hour.TempC),
        Feels = _units.Temp(hour.FeelsC),
        Rain = hour.PrecipChance + "%",
        Wind = _units.WindSpeed(hour.WindKph),
        Humidity = hour.Humidity + "%",
        Summary = Units.Describe(hour.Condition, hour.IsNight),
        IsNow = isNow
    };

    private TrendPoint ToTrendPoint(HourForecast hour) => new()
    {
        Label = _units.HourTick(hour.Time),
        Temp = _units.TempValue(hour.TempC),
        Feels = _units.TempValue(hour.FeelsC),
        Rain = hour.PrecipChance,
        Wind = _units.WindValue(hour.WindKph),
        Gust = _units.WindValue(hour.GustKph)
    };

    private string BuildHeadline(List<HourForecast> next)
    {
        var now = next[0];
        var wetNow = now.PrecipChance >= 50;
        for (var i = 1; i < Math.Min(12, next.Count); i++)
        {
            var hour = next[i];
            if (wetNow && hour.PrecipChance < 35)
                return Noun(now.Condition) + " easing around " + _units.Hour(hour.Time);
            if (!wetNow && hour.PrecipChance >= 50)
                return Noun(hour.Condition) + " expected around " + _units.Hour(hour.Time);
        }

        return wetNow
            ? Noun(now.Condition) + " continuing through the next 12 hours"
            : "Dry for the next 12 hours";

        static string Noun(WeatherCondition condition) => condition switch
        {
            WeatherCondition.Snow => "Snow",
            WeatherCondition.Thunderstorm => "Storms",
            _ => "Rain"
        };
    }

    private string Distance(double km) => _units.Wind == WindUnit.MilesPerHour
        ? Math.Round(km * 0.621371).ToString("0", CultureInfo.InvariantCulture) + " mi"
        : Math.Round(km).ToString("0", CultureInfo.InvariantCulture) + " km";

    private static string DayLength(DayForecast day)
    {
        var length = day.Sunset - day.Sunrise;
        return length.Hours + " h " + length.Minutes + " min of daylight";
    }
}
