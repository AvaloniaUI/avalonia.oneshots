using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Atrium.Models;

namespace Atrium.ViewModels;

public sealed class Scope
{
    public required string Label { get; init; }
    public required List<Ward> Wards { get; init; }
    public required string Kind { get; init; }
    public override string ToString() => Label;
}

public sealed record SeriesData(string Title, Color Fill, List<ChartPoint> Points);

/// <summary>
/// Historical analysis over the six weeks of generated history plus whatever the live simulation has added:
/// occupancy by department over time, a weekday × hour heatmap, a comparison of two periods and the flow on a
/// chosen day. One cursor (a day) is shared by every chart.
/// </summary>
public sealed partial class AnalysisViewModel : ViewModelBase
{
    public MainViewModel Main { get; }
    public ObservableCollection<Scope> Scopes { get; } = new();
    public Choice<int>[] Ranges { get; } = [new() { Label = "7 days", Value = 7 }, new() { Label = "14 days", Value = 14 }, new() { Label = "28 days", Value = 28 }, new() { Label = "42 days", Value = 42 }];

    [ObservableProperty] public partial Scope? SelectedScope { get; set; }
    [ObservableProperty] public partial Choice<int> Range { get; set; }
    [ObservableProperty] public partial int Cursor { get; set; }
    [ObservableProperty] public partial int CursorMax { get; set; }
    [ObservableProperty] public partial string CursorTitle { get; set; } = "";
    [ObservableProperty] public partial string CursorOccupancy { get; set; } = "";
    [ObservableProperty] public partial string CursorAdmissions { get; set; } = "";
    [ObservableProperty] public partial string CursorDischarges { get; set; } = "";
    [ObservableProperty] public partial string CursorPeak { get; set; } = "";
    [ObservableProperty] public partial string CompareTitle { get; set; } = "";
    [ObservableProperty] public partial string CompareSummary { get; set; } = "";
    [ObservableProperty] public partial string AverageText { get; set; } = "";
    [ObservableProperty] public partial string PeakText { get; set; } = "";
    [ObservableProperty] public partial string TurnoverText { get; set; } = "";
    [ObservableProperty] public partial string StayText { get; set; } = "";
    [ObservableProperty] public partial List<SankeyLink> CursorLinks { get; set; } = new();

    public List<string> Categories { get; private set; } = new();
    public List<SeriesData> Stacked { get; private set; } = new();
    public List<HeatCell> Heat { get; private set; } = new();
    public List<ChartPoint> CompareA { get; private set; } = new();
    public List<ChartPoint> CompareB { get; private set; } = new();
    public string CompareALabel { get; private set; } = "";
    public string CompareBLabel { get; private set; } = "";

    /// <summary>Raised when the series need rebuilding (scope, range or new data).</summary>
    public event Action? DataChanged;
    public event Action? CursorChanged;

    public AnalysisViewModel(MainViewModel main)
    {
        Main = main;
        var h = main.Hospital;
        Scopes.Add(new Scope { Label = "Whole hospital", Wards = h.Wards.ToList(), Kind = "hospital" });
        foreach (var f in h.Floors.OrderByDescending(f => f.Level)) Scopes.Add(new Scope { Label = $"{f.LevelName} · {f.Title}", Wards = f.Wards.ToList(), Kind = "floor" });
        foreach (var d in h.Departments) Scopes.Add(new Scope { Label = $"Department · {d.Name}", Wards = d.Wards.ToList(), Kind = "department" });
        foreach (var w in h.Wards) Scopes.Add(new Scope { Label = $"Ward · {w.Name}", Wards = [w], Kind = "ward" });
        Range = Ranges[2];
        SelectedScope = Scopes[0];
    }

    partial void OnSelectedScopeChanged(Scope? value) => Rebuild();
    partial void OnRangeChanged(Choice<int> value) => Rebuild();
    partial void OnCursorChanged(int value) => UpdateCursor();

    int _lastHours = -1;
    public void Refresh()
    {
        // Rebuild when a new hourly sample has arrived.
        if (Main.Sim.History.Hours != _lastHours) Rebuild();
    }

    public void Rebuild()
    {
        if (SelectedScope is null) return;
        var sim = Main.Sim;
        var h = sim.History;
        _lastHours = h.Hours;
        int hours = h.Hours;
        int totalDays = (int)Math.Ceiling(hours / 24.0);
        int days = Math.Min(Range.Value, totalDays);
        int firstDay = totalDays - days;
        var wards = SelectedScope.Wards;

        Categories = Enumerable.Range(firstDay, days).Select(d => h.Start.AddDays(d).ToString("ddd d")).ToList();

        // Stacked area: daily mean occupied beds per group (department, or ward inside one department/ward scope).
        bool byWard = SelectedScope.Kind is "department" or "ward";
        var groups = byWard
            ? wards.Select(w => (Title: w.Name, Fill: w.Wing == 0 ? w.Department.Tint : Rendering.Palette.Lerp(w.Department.Tint, w.Department.Deep, 0.35), Wards: new List<Ward> { w })).ToList()
            : wards.GroupBy(w => w.Department).Select(g => (Title: g.Key.Name, Fill: g.Key.Tint, Wards: g.ToList())).ToList();
        Stacked = groups.Select(g => new SeriesData(g.Title, g.Fill, Enumerable.Range(firstDay, days).Select(d => new ChartPoint
        {
            Label = h.Start.AddDays(d).ToString("ddd d"),
            Value = Math.Round(DailyMean(h, g.Wards, d, hours), 1),
        }).ToList())).ToList();

        // Heatmap: mean occupancy (% of beds) by weekday and hour.
        int capacity = wards.Sum(w => w.Beds.Count);
        var sums = new double[7, 24];
        var counts = new int[7, 24];
        for (int i = firstDay * 24; i < hours; i++)
        {
            var t = h.HourTime(i);
            int dow = ((int)t.DayOfWeek + 6) % 7;
            double occ = wards.Sum(w => h.Occupied[w][i]);
            sums[dow, t.Hour] += occ;
            counts[dow, t.Hour]++;
        }
        string[] dayNames = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
        Heat = new List<HeatCell>();
        for (int d = 0; d < 7; d++)
            for (int hr = 0; hr < 24; hr += 2)
            {
                double v = 0; int n = 0;
                for (int k = hr; k < hr + 2; k++) { v += sums[d, k]; n += counts[d, k]; }
                Heat.Add(new HeatCell { Row = dayNames[d], Column = $"{hr:00}", Value = n == 0 || capacity == 0 ? 0 : Math.Round(v / n / capacity * 100, 1) });
            }

        // Period comparison: utilisation per group, this period against the one before it.
        int span = days > 21 ? days / 2 : days;
        int aFrom = totalDays - span, bFrom = Math.Max(0, aFrom - span);
        int bSpan = aFrom - bFrom;
        CompareALabel = $"Last {span} days";
        CompareBLabel = bSpan > 0 ? $"Previous {bSpan} days" : "Previous period";
        CompareA = groups.Select(g => new ChartPoint { Label = Short(g.Title), Value = Math.Round(Util(h, g.Wards, aFrom, totalDays, hours) * 100, 1) }).ToList();
        CompareB = groups.Select(g => new ChartPoint { Label = Short(g.Title), Value = Math.Round(Util(h, g.Wards, bFrom, aFrom, hours) * 100, 1) }).ToList();
        double ua = Util(h, wards, aFrom, totalDays, hours), ub = Util(h, wards, bFrom, aFrom, hours);
        CompareTitle = $"{CompareALabel} vs {CompareBLabel.ToLowerInvariant()}";
        CompareSummary = bSpan > 0 ? $"{ua:P1} against {ub:P1} ({(ua - ub) * 100:+0.0;-0.0;0.0} points)" : $"{ua:P1}";

        // Headline figures for the range.
        var daily = Enumerable.Range(firstDay, days).Select(d => DailyMean(h, wards, d, hours)).ToList();
        double peak = 0; int peakHour = firstDay * 24;
        for (int i = firstDay * 24; i < hours; i++) { double o = wards.Sum(w => h.Occupied[w][i]); if (o > peak) { peak = o; peakHour = i; } }
        AverageText = capacity == 0 ? "—" : $"{daily.Average() / capacity:P0}";
        PeakText = capacity == 0 ? "—" : $"{peak / capacity:P0} · {h.HourTime(peakHour):ddd HH:00}";
        var wardSet = wards.ToHashSet();
        var from = h.Start.AddDays(firstDay);
        var stays = h.Episodes.Where(e => e.Kind == EpisodeKind.Stay && wardSet.Contains(e.Bed.Ward) && e.End > from && e.End <= sim.Now).ToList();
        var turns = h.Episodes.Where(e => e.Kind == EpisodeKind.Turnover && wardSet.Contains(e.Bed.Ward) && e.End > from && e.End <= sim.Now).ToList();
        StayText = stays.Count > 0 ? $"{stays.Average(e => (e.End - e.Start).TotalDays):0.0} days" : "—";
        TurnoverText = turns.Count > 0 ? $"{turns.Average(e => (e.End - e.Start).TotalMinutes):0} min" : "—";

        CursorMax = Math.Max(0, days - 1);
        _firstDay = firstDay;
        if (Cursor > CursorMax || Cursor == 0) Cursor = CursorMax; else UpdateCursor();
        DataChanged?.Invoke();
        UpdateCursor();
    }

    int _firstDay;

    static string Short(string s) => s.Replace("General ", "").Replace("Intensive Care", "ICU").Replace("High Dependency", "HDU").Replace("Surgical ", "").Replace(" Ward", "");

    static double DailyMean(History h, List<Ward> wards, int day, int hours)
    {
        int a = day * 24, b = Math.Min(hours, a + 24);
        if (b <= a) return 0;
        double s = 0;
        for (int i = a; i < b; i++) foreach (var w in wards) s += h.Occupied[w][i];
        return s / (b - a);
    }

    static double Util(History h, List<Ward> wards, int fromDay, int toDay, int hours)
    {
        int a = Math.Max(0, fromDay * 24), b = Math.Min(hours, toDay * 24);
        if (b <= a) return 0;
        double occ = 0, cap = 0;
        for (int i = a; i < b; i++)
            foreach (var w in wards) { occ += h.Occupied[w][i]; cap += w.Beds.Count - h.OutOfUse[w][i]; }
        return cap <= 0 ? 0 : occ / cap;
    }

    void UpdateCursor()
    {
        if (SelectedScope is null) return;
        var sim = Main.Sim;
        var h = sim.History;
        int day = _firstDay + Cursor;
        var wards = SelectedScope.Wards;
        int cap = wards.Sum(w => w.Beds.Count);
        double mean = DailyMean(h, wards, day, h.Hours);
        var date = h.Start.AddDays(day);
        CursorTitle = date.ToString("dddd d MMMM");
        CursorOccupancy = cap == 0 ? "—" : $"{mean / cap:P0}";
        var wardSet = wards.ToHashSet();
        int adm = day < h.AdmissionsByDay.Count ? h.AdmissionsByDay[day].Count(e => wardSet.Contains(e.Bed.Ward)) : 0;
        int dis = day < h.DischargesByDay.Count ? h.DischargesByDay[day].Count(e => wardSet.Contains(e.Bed.Ward)) : 0;
        CursorAdmissions = adm.ToString();
        CursorDischarges = dis.ToString();
        double peak = 0;
        for (int i = day * 24; i < Math.Min(h.Hours, day * 24 + 24); i++) peak = Math.Max(peak, wards.Sum(w => h.Occupied[w][i]));
        CursorPeak = cap == 0 ? "—" : $"{peak / cap:P0}";
        // The flow on the cursor's day, restricted to the scope's departments.
        var depts = wards.Select(w => w.Department.Name).ToHashSet();
        var flows = FlowViewModel.Compute(sim, day, day).Where(k => depts.Contains(k.Key.Item1) || depts.Contains(k.Key.Item2));
        CursorLinks = flows.Where(k => k.Key.Item2 != "Still in hospital" || day == (int)Math.Floor((sim.Now - h.Start).TotalDays))
            .Select(k => new SankeyLink { Source = k.Key.Item1, Target = k.Key.Item2, Value = k.Value }).ToList();
        CursorChanged?.Invoke();
    }

    [RelayCommand] void PreviousDay() { if (Cursor > 0) Cursor--; }
    [RelayCommand] void NextDay() { if (Cursor < CursorMax) Cursor++; }
}
