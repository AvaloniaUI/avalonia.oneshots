using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ForecastPlanner.Models;
using ForecastPlanner.Services;

namespace ForecastPlanner.ViewModels;

// The planning half of the view model: tasks scored against the forecast, the week, and saved places.
public partial class MainViewModel
{
    private const int PlanDayCount = 7;
    private const int FirstHour = 6;
    private const int LastHour = 22;

    private readonly List<PlanTask> _tasks = [];

    public ObservableCollection<PlaceItem> Places { get; } = [];

    public string[] KindChoices { get; } = ["Outdoors", "Exercise", "Errand", "Indoors"];

    [ObservableProperty]
    public partial IReadOnlyList<PlanDay> PlanDays { get; set; } = [];

    [ObservableProperty]
    public partial PlanDay? SelectedPlanDay { get; set; }

    [ObservableProperty]
    public partial int SelectedPlanOffset { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<WindowItem> BestWindows { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<PlanTask> UpNext { get; set; } = [];

    [ObservableProperty]
    public partial string UpNextSummary { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<string> HourChoices { get; set; } = [];

    [ObservableProperty]
    public partial string NewTaskTitle { get; set; } = "";

    [ObservableProperty]
    public partial int NewTaskHourIndex { get; set; } = 6;

    [ObservableProperty]
    public partial int NewTaskKindIndex { get; set; }

    [ObservableProperty]
    public partial bool IsCurrentSaved { get; set; }

    [ObservableProperty]
    public partial string SavePlaceLabel { get; set; } = "";

    // ----- commands ----------------------------------------------------------------------------

    [RelayCommand]
    private void SelectPlanDay(PlanDay? day)
    {
        if (day is null)
            return;

        SelectedPlanOffset = day.Offset;
        ApplyPlanSelection();
    }

    [RelayCommand]
    private void OpenPlanDay(PlanDay? day)
    {
        SelectPlanDay(day);
        CurrentSection = Section.Planner;
    }

    [RelayCommand]
    private void AddTask()
    {
        var title = NewTaskTitle.Trim();
        if (title.Length == 0)
            return;

        var hour = FirstHour + Math.Clamp(NewTaskHourIndex, 0, LastHour - FirstHour);
        var kind = (TaskKind)Math.Clamp(NewTaskKindIndex, 0, 3);
        AddTask(title, SelectedPlanOffset, hour, kind);
        NewTaskTitle = "";
        BuildPlanner();
    }

    [RelayCommand]
    private void RemoveTask(PlanTask? task)
    {
        if (task is null || !_tasks.Remove(task))
            return;

        task.PropertyChanged -= OnTaskChanged;
        BuildPlanner();
        if (SelectedDay is { } day)
            BuildDetail(day.Index);
    }

    [RelayCommand]
    private void SelectPlace(PlaceItem? place)
    {
        if (place is not null)
            CurrentCity = place.City;
    }

    [RelayCommand]
    private void RemovePlace(PlaceItem? place)
    {
        if (place is null || Places.Count <= 1)
            return;

        Places.Remove(place);
        UpdateSavedState();
    }

    [RelayCommand]
    private void SaveCurrentPlace()
    {
        if (IsCurrentSaved)
            return;

        Places.Add(NewPlace(CurrentCity));
        BuildPlaces();
    }

    // ----- tasks -------------------------------------------------------------------------------

    private void SeedTasks()
    {
        var nowHour = _forecast.LocalNow.Hour;
        AddTask("Morning run", 0, 7, TaskKind.Exercise).IsDone = nowHour > 8;
        AddTask("Team stand-up", 0, 9, TaskKind.Indoor).IsDone = nowHour > 9;
        AddTask("Lunch on the terrace", 0, 12, TaskKind.Outdoor);
        AddTask("Collect parcel from the depot", 0, 15, TaskKind.Errand);
        AddTask("Water the garden", 0, 17, TaskKind.Outdoor);
        AddTask("Evening bike ride", 0, 19, TaskKind.Exercise);
        AddTask("Walk the school run", 1, 8, TaskKind.Errand);
        AddTask("Dentist appointment", 1, 13, TaskKind.Indoor);
        AddTask("Football practice", 1, 18, TaskKind.Exercise);
        AddTask("Farmers' market", 2, 10, TaskKind.Outdoor);
        AddTask("Tennis with Sam", 2, 16, TaskKind.Exercise);
        AddTask("Paint the fence", 3, 9, TaskKind.Outdoor);
        AddTask("Film night", 3, 20, TaskKind.Indoor);
        AddTask("Airport pick-up", 4, 11, TaskKind.Errand);
        AddTask("Long hike", 5, 10, TaskKind.Exercise);
        AddTask("Picnic in the park", 5, 14, TaskKind.Outdoor);
        AddTask("Meal prep", 6, 9, TaskKind.Indoor);
        AddTask("Barbecue with friends", 6, 13, TaskKind.Outdoor);
    }

    private PlanTask AddTask(string title, int dayOffset, int hour, TaskKind kind)
    {
        var task = new PlanTask(title, dayOffset, hour, kind, RemoveTaskCommand);
        task.PropertyChanged += OnTaskChanged;
        _tasks.Add(task);
        return task;
    }

    private void OnTaskChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PlanTask.IsDone) || _loading)
            return;

        if (sender is PlanTask task)
            Evaluate(task);
        UpdateProgress();
    }

    private void BuildPlanner()
    {
        var choices = new List<string>(LastHour - FirstHour + 1);
        for (var h = FirstHour; h <= LastHour; h++)
            choices.Add(_units.Hour(_forecast.Today.Date.AddHours(h)));
        var hourIndex = NewTaskHourIndex;
        HourChoices = choices;
        NewTaskHourIndex = hourIndex;

        var days = new List<PlanDay>(PlanDayCount);
        for (var offset = 0; offset < PlanDayCount; offset++)
        {
            var forecast = _forecast.Days[offset];
            var day = new PlanDay
            {
                Offset = offset,
                Name = offset == 0 ? "Today" : offset == 1 ? "Tomorrow" : Units.Day(forecast.Date),
                ShortName = offset == 0 ? "Today" : Units.ShortDay(forecast.Date),
                DayNumber = forecast.Date.Day.ToString(System.Globalization.CultureInfo.InvariantCulture),
                DateLabel = Units.LongDate(forecast.Date),
                Condition = forecast.Condition,
                ConditionText = Units.Describe(forecast.Condition),
                High = _units.Temp(forecast.HighC),
                Low = _units.Temp(forecast.LowC),
                Rain = forecast.PrecipChance + "%",
                SelectCommand = SelectPlanDayCommand,
                OpenCommand = OpenPlanDayCommand
            };

            var tasks = new List<PlanTask>();
            foreach (var task in _tasks)
            {
                if (task.DayOffset != offset)
                    continue;
                Evaluate(task);
                tasks.Add(task);
            }

            tasks.Sort((a, b) => a.Hour.CompareTo(b.Hour));
            foreach (var task in tasks)
                day.Tasks.Add(task);
            days.Add(day);
        }

        PlanDays = days;
        ApplyPlanSelection();
    }

    private void ApplyPlanSelection()
    {
        if (PlanDays.Count == 0)
            return;

        var offset = Math.Clamp(SelectedPlanOffset, 0, PlanDays.Count - 1);
        foreach (var day in PlanDays)
            day.IsSelected = day.Offset == offset;

        SelectedPlanDay = PlanDays[offset];
        BestWindows = FindWindows(_forecast.Days[offset], offset == 0 ? _forecast.LocalNow.Hour : 0);
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        foreach (var day in PlanDays)
        {
            var done = 0;
            foreach (var task in day.Tasks)
            {
                if (task.IsDone)
                    done++;
            }

            day.IsEmpty = day.Tasks.Count == 0;
            day.Progress = day.Tasks.Count == 0
                ? "Nothing planned"
                : done + " of " + day.Tasks.Count + " done";
        }

        if (PlanDays.Count == 0)
            return;

        var next = new List<PlanTask>();
        foreach (var task in PlanDays[0].Tasks)
        {
            if (!task.IsDone && next.Count < 4)
                next.Add(task);
        }

        UpNext = next;
        UpNextSummary = next.Count == 0 ? "Everything for today is done." : PlanDays[0].Progress;
    }

    /// <summary>Scores an hour for being outside: 100 is ideal, 0 is stay in.</summary>
    private static double Score(HourForecast hour, TaskKind kind)
    {
        var score = 100 - hour.PrecipChance * 0.9;
        if (hour.WindKph > 28)
            score -= (hour.WindKph - 28) * 1.6;

        var (cold, hot) = kind == TaskKind.Exercise ? (4d, 24d) : (9d, 28d);
        if (hour.FeelsC < cold)
            score -= (cold - hour.FeelsC) * 4;
        if (hour.FeelsC > hot)
            score -= (hour.FeelsC - hot) * 5;

        if (hour.IsNight)
            score -= kind == TaskKind.Errand ? 5 : 18;

        score -= hour.Condition switch
        {
            WeatherCondition.Thunderstorm => 35,
            WeatherCondition.Snow => 10,
            WeatherCondition.Fog => 8,
            _ => 0
        };

        return Math.Clamp(score, 0, 100);
    }

    private static Suitability Rate(double score) =>
        score >= 68 ? Suitability.Good : score >= 42 ? Suitability.Fair : Suitability.Poor;

    private void Evaluate(PlanTask task)
    {
        var day = _forecast.Days[Math.Clamp(task.DayOffset, 0, _forecast.Days.Count - 1)];
        var hour = day.Hours[Math.Clamp(task.Hour, 0, 23)];

        task.TimeLabel = _units.Hour(hour.Time);
        task.Condition = hour.Condition;
        task.IsNight = hour.IsNight;
        task.TempLabel = _units.Temp(hour.TempC);

        if (task.Kind == TaskKind.Indoor)
        {
            task.Status = Suitability.Neutral;
            task.StatusText = "Indoors";
            task.Advice = Units.Describe(hour.Condition, hour.IsNight) + " outside. The weather will not affect this.";
            return;
        }

        var score = Score(hour, task.Kind);
        task.Status = Rate(score);
        task.StatusText = task.Status switch
        {
            Suitability.Good => "Good conditions",
            Suitability.Fair => "Mixed conditions",
            _ => "Poor conditions"
        };

        var reason = Reason(hour, task.Kind);
        if (task.Status == Suitability.Good || task.IsDone)
        {
            task.Advice = reason + ".";
            return;
        }

        // Only suggest a slot that is still ahead: today that means later than the current hour.
        var first = task.DayOffset == 0 ? Math.Max(7, _forecast.LocalNow.Hour + 1) : 7;
        HourForecast? better = null;
        var best = score + 15;
        for (var h = first; h <= 21; h++)
        {
            var candidate = Score(day.Hours[h], task.Kind);
            if (candidate > best)
            {
                best = candidate;
                better = day.Hours[h];
            }
        }

        task.Advice = better is null
            ? reason + (task.DayOffset == 0 ? ". No clearly better slot left today." : ". No clearly better slot that day.")
            : reason + ". Better around " + _units.Hour(better.Time) + ": " +
              Units.Describe(better.Condition, better.IsNight).ToLowerInvariant() + ", " +
              _units.Temp(better.TempC) + ".";
    }

    private string Reason(HourForecast hour, TaskKind kind)
    {
        if (hour.Condition == WeatherCondition.Thunderstorm)
            return "Thunderstorms likely (" + hour.PrecipChance + "%)";
        if (hour.Condition == WeatherCondition.Snow)
            return "Snow likely (" + hour.PrecipChance + "%)";
        if (hour.PrecipChance >= 50)
            return "Rain likely (" + hour.PrecipChance + "%)";
        if (hour.WindKph > 28)
            return "Windy, gusts to " + _units.WindSpeed(hour.GustKph);

        var (cold, hot) = kind == TaskKind.Exercise ? (4d, 24d) : (9d, 28d);
        if (hour.FeelsC < cold)
            return "Cold, feels like " + _units.Temp(hour.FeelsC);
        if (hour.FeelsC > hot)
            return "Hot, feels like " + _units.Temp(hour.FeelsC);
        if (hour.IsNight && kind != TaskKind.Errand)
            return "After dark, " + _units.Temp(hour.TempC);

        return Units.Describe(hour.Condition, hour.IsNight) + ", " + _units.Temp(hour.TempC) + ", " +
               hour.PrecipChance + "% chance of rain";
    }

    /// <summary>The three best two-hour stretches of the day for being outside, earliest first.</summary>
    private List<WindowItem> FindWindows(DayForecast day, int fromHour)
    {
        var candidates = new List<(int Hour, double Score)>();
        for (var h = Math.Max(7, fromHour); h <= 20; h++)
        {
            var score = (Score(day.Hours[h], TaskKind.Outdoor) + Score(day.Hours[h + 1], TaskKind.Outdoor)) / 2;
            candidates.Add((h, score));
        }

        candidates.Sort((a, b) => b.Score.CompareTo(a.Score));
        var picked = new List<(int Hour, double Score)>();
        foreach (var candidate in candidates)
        {
            var overlaps = false;
            foreach (var chosen in picked)
                overlaps |= Math.Abs(chosen.Hour - candidate.Hour) < 2;
            if (!overlaps)
                picked.Add(candidate);
            if (picked.Count == 3)
                break;
        }

        picked.Sort((a, b) => a.Hour.CompareTo(b.Hour));
        var windows = new List<WindowItem>(picked.Count);
        foreach (var (h, score) in picked)
        {
            var hour = day.Hours[h];
            var rating = Rate(score);
            windows.Add(new WindowItem
            {
                Range = _units.Hour(hour.Time) + " to " + _units.Hour(hour.Time.AddHours(2)),
                Condition = hour.Condition,
                IsNight = hour.IsNight,
                Detail = _units.Temp(hour.TempC) + " · " + hour.PrecipChance + "% rain · " +
                         _units.WindSpeed(hour.WindKph),
                Rating = rating,
                RatingText = rating switch
                {
                    Suitability.Good => "Good",
                    Suitability.Fair => "Mixed",
                    _ => "Poor"
                }
            });
        }

        return windows;
    }

    // ----- places ------------------------------------------------------------------------------

    private void SeedPlaces()
    {
        foreach (var name in new[] { "Lisbon", "London", "Tallinn", "New York", "Tokyo", "Sydney" })
            Places.Add(NewPlace(CityCatalog.Find(name)));
    }

    private PlaceItem NewPlace(City city) => new()
    {
        City = city,
        SelectCommand = SelectPlaceCommand,
        RemoveCommand = RemovePlaceCommand
    };

    private void BuildPlaces()
    {
        var utcNow = DateTime.UtcNow;
        foreach (var place in Places)
        {
            var forecast = place.City == CurrentCity ? _forecast : ForecastGenerator.Create(place.City, utcNow);
            var now = forecast.Current;
            place.Temp = _units.Temp(now.TempC);
            place.Condition = now.Condition;
            place.IsNight = now.IsNight;
            place.LocalTime = _units.Time(forecast.LocalNow);
            place.Summary = Units.Describe(now.Condition, now.IsNight);
            place.HighLow = "High " + _units.Temp(forecast.Today.HighC) + " · Low " + _units.Temp(forecast.Today.LowC);
        }

        UpdateSavedState();
    }

    private void UpdateSavedState()
    {
        var saved = false;
        foreach (var place in Places)
        {
            place.IsCurrent = place.City == CurrentCity;
            saved |= place.IsCurrent;
        }

        IsCurrentSaved = saved;
        SavePlaceLabel = saved ? CurrentCity.Name + " is saved" : "Save " + CurrentCity.Name;
    }
}
