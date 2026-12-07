using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using TheatreOps.Models;

namespace TheatreOps.ViewModels;

/// <summary>A labelled value the Pro charts read through ValuePath/CategoryPath.</summary>
public sealed class ChartPoint
{
    public ChartPoint(string label, double value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }
    public double Value { get; }
}

/// <summary>One span of a theatre's average session, read by the swimlane chart through its paths.</summary>
public sealed class TimeSegment
{
    public TimeSegment(string lane, string task, double start, double end, Avalonia.Media.IBrush brush)
    {
        Lane = lane;
        Task = task;
        Start = start;
        End = end;
        Brush = brush;
    }

    public string Lane { get; }
    public string Task { get; }
    public double Start { get; }
    public double End { get; }
    public Avalonia.Media.IBrush Brush { get; }
}

public sealed record PeriodOption(string Label, int From, int To);

public sealed class TheatreRing
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    public TheatreRing(string code, string spec, double percent, Avalonia.Media.IBrush brush)
    {
        Code = code;
        Speciality = spec;
        Percent = percent;
        SpecialityBrush = brush;
        Points = new List<ChartPoint> { new("Used", percent), new("Free", Math.Max(0, 100 - percent)) };
        Palette = Avalonia.Controls.Charts.ChartPalette.FromColors(new[] { Models.Palette.Cobalt, Models.Palette.Cornflower });
    }

    public string Code { get; }
    public string Speciality { get; }
    public double Percent { get; }
    public string PercentText => $"{Percent:0}%";
    public Avalonia.Media.IBrush SpecialityBrush { get; }
    public List<ChartPoint> Points { get; }
    public Avalonia.Controls.Charts.ChartPalette Palette { get; }
}

public partial class AnalysisViewModel : ObservableObject
{
    private readonly Hospital _hospital;

    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TimeSegment))]
    public AnalysisViewModel(Hospital hospital)
    {
        _hospital = hospital;
        var days = hospital.History;
        Periods = new List<PeriodOption>
        {
            new("Last 7 days", days.Count - 7, days.Count),
            new("Last 14 days", days.Count - 14, days.Count),
            new("All 28 days", 0, days.Count),
        };
        for (var w = 0; w < 4; w++)
            Periods.Add(new PeriodOption($"Week of {days[w * 7].Date:d MMM}", w * 7, w * 7 + 7));
        Specialities = hospital.Specialities;
        _specialityA = Specialities[0];
        _specialityB = Specialities[3];
        _period = Periods[2];
        _dayIndex = days.FindLastIndex(d => d.Date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));
        if (_dayIndex < 0) _dayIndex = days.Count - 1;
        Recalculate();
    }

    public List<PeriodOption> Periods { get; }
    public List<Speciality> Specialities { get; }
    public int MaxDayIndex => _hospital.History.Count - 1;

    [ObservableProperty] private PeriodOption _period;
    [ObservableProperty] private Speciality _specialityA;
    [ObservableProperty] private Speciality _specialityB;
    [ObservableProperty] private int _dayIndex;

    [ObservableProperty] private List<ChartPoint> _utilProcedure = new();
    [ObservableProperty] private List<ChartPoint> _utilPrep = new();
    [ObservableProperty] private List<ChartPoint> _utilTurnaround = new();
    [ObservableProperty] private List<ChartPoint> _utilIdle = new();
    [ObservableProperty] private List<TimeSegment> _timeSegments = new();

    public Avalonia.Controls.Charts.ChartPalette SharePalette { get; } = Avalonia.Controls.Charts.ChartPalette.FromColors(new[]
    {
        Avalonia.Media.Color.Parse("#1638B4"), Avalonia.Media.Color.Parse("#7F97E6"),
        Avalonia.Media.Color.Parse("#F29E5C"), Avalonia.Media.Color.Parse("#DCE4FA")
    });

    private static readonly Avalonia.Media.IBrush SegSurgery = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.Parse("#1638B4"));
    private static readonly Avalonia.Media.IBrush SegPrep = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.Parse("#7F97E6"));
    private static readonly Avalonia.Media.IBrush SegTurnaround = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.Parse("#F29E5C"));
    private static readonly Avalonia.Media.IBrush SegIdle = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.Parse("#DCE4FA"));
    [ObservableProperty] private List<ChartPoint> _departmentShare = new();
    [ObservableProperty] private List<TheatreRing> _rings = new();
    [ObservableProperty] private List<ChartPoint> _trendDepartment = new();
    [ObservableProperty] private List<ChartPoint> _trendA = new();
    [ObservableProperty] private List<ChartPoint> _trendB = new();
    [ObservableProperty] private List<ChartPoint> _distributionA = new();
    [ObservableProperty] private List<ChartPoint> _distributionB = new();

    [ObservableProperty] private string _medianTurnaround = "";
    [ObservableProperty] private string _medianDelta = "";
    [ObservableProperty] private string _utilisation = "";
    [ObservableProperty] private string _casesTotal = "";
    [ObservableProperty] private string _onTime = "";
    [ObservableProperty] private string _comparisonText = "";
    [ObservableProperty] private HistoryDay? _selectedDay;
    [ObservableProperty] private string _selectedDayText = "";
    [ObservableProperty] private string _worstNote = "";
    [ObservableProperty] private int _worstIndex;
    [ObservableProperty] private double _worstValue;
    [ObservableProperty] private int _protocolIndex = -1;

    public event Action? Recalculated;

    partial void OnPeriodChanged(PeriodOption value) => Recalculate();
    partial void OnSpecialityAChanged(Speciality value) => Recalculate();
    partial void OnSpecialityBChanged(Speciality value) => Recalculate();

    partial void OnDayIndexChanged(int value)
    {
        var d = _hospital.History[Math.Clamp(value, 0, _hospital.History.Count - 1)];
        SelectedDay = d;
        SelectedDayText = $"{d.Date:dddd d MMMM} · {d.Cases} cases · median turnaround {d.MedianTurnaround:0} min{(string.IsNullOrEmpty(d.Note) ? "" : " · " + d.Note)}";
    }

    private void Recalculate()
    {
        var days = _hospital.History.Skip(Period.From).Take(Period.To - Period.From).ToList();
        if (days.Count == 0) return;

        List<ChartPoint> Per(Func<HistoryTheatreDay, double> f) =>
            _hospital.Theatres.Select(t =>
            {
                var rows = days.Select(d => d.Theatres.First(x => x.Theatre == t.Number)).ToList();
                return new ChartPoint($"T{t.Code}", Math.Round(rows.Average(f) / 60, 2));
            }).Reverse().ToList();

        UtilProcedure = Per(x => x.ProcedureMinutes);
        UtilPrep = Per(x => x.PrepMinutes);
        UtilTurnaround = Per(x => x.TurnaroundMinutes);
        UtilIdle = Per(x => x.IdleMinutes);

        var segments = new List<TimeSegment>();
        foreach (var t in _hospital.Theatres)
        {
            var rows = days.Select(d => d.Theatres.First(x => x.Theatre == t.Number)).ToList();
            var at = 0.0;
            void Add(double minutes, Avalonia.Media.IBrush brush, bool label)
            {
                var h = Math.Round(minutes / 60, 2);
                if (h <= 0) return;
                segments.Add(new TimeSegment($"T{t.Code} {t.Speciality.Code}", label && h >= 1.2 ? $"{h:0.0}h" : "", at, at + h, brush));
                at += h;
            }
            Add(rows.Average(x => x.ProcedureMinutes), SegSurgery, true);
            Add(rows.Average(x => x.PrepMinutes), SegPrep, false);
            Add(rows.Average(x => x.TurnaroundMinutes), SegTurnaround, true);
            Add(rows.Average(x => x.IdleMinutes), SegIdle, false);
        }
        TimeSegments = segments;

        var allRows = days.SelectMany(d => d.Theatres).ToList();
        var proc = allRows.Sum(r => r.ProcedureMinutes);
        var prep = allRows.Sum(r => r.PrepMinutes);
        var turn = allRows.Sum(r => r.TurnaroundMinutes);
        var idle = allRows.Sum(r => r.IdleMinutes);
        DepartmentShare = new List<ChartPoint>
        {
            new("Surgery", Math.Round(proc / 60)),
            new("Anaesthesia & prep", Math.Round(prep / 60)),
            new("Turnaround", Math.Round(turn / 60)),
            new("Idle session time", Math.Round(idle / 60)),
        };

        Rings = _hospital.Theatres.Select(t =>
        {
            var rows = days.Select(d => d.Theatres.First(x => x.Theatre == t.Number)).Where(r => r.Cases > 0).ToList();
            var pct = rows.Count == 0 ? 0 : rows.Average(r => (r.ProcedureMinutes + r.PrepMinutes) / (r.ProcedureMinutes + r.PrepMinutes + r.TurnaroundMinutes + r.IdleMinutes) * 100);
            return new TheatreRing(t.Code, t.Speciality.Code, Math.Round(pct), t.Speciality.Brush);
        }).ToList();

        static double Median(IEnumerable<double> values)
        {
            var l = values.OrderBy(v => v).ToList();
            return l.Count == 0 ? 0 : l[l.Count / 2];
        }

        TrendDepartment = days.Select(d => new ChartPoint(d.Date.ToString("d MMM"), d.MedianTurnaround)).ToList();
        TrendA = days.Select(d => new ChartPoint(d.Date.ToString("d MMM"), Median(d.Turnarounds.Where(x => x.Spec == SpecialityA).Select(x => x.Minutes)))).ToList();
        TrendB = days.Select(d => new ChartPoint(d.Date.ToString("d MMM"), Median(d.Turnarounds.Where(x => x.Spec == SpecialityB).Select(x => x.Minutes)))).ToList();

        var worst = days.Select((d, i) => (d, i)).OrderByDescending(x => x.d.MedianTurnaround).First();
        WorstIndex = worst.i;
        WorstValue = worst.d.MedianTurnaround;
        WorstNote = string.IsNullOrEmpty(worst.d.Note) ? $"Peak {worst.d.MedianTurnaround:0} min" : worst.d.Note;
        ProtocolIndex = days.FindIndex(d => d.Note.StartsWith("New turnaround protocol introduced"));

        var bins = new[] { 30, 60, 90, 120, 150, 180, 240, 300, 9999 };
        string BinLabel(int i) => i == 0 ? "<30" : bins[i] == 9999 ? ">300" : $"{bins[i - 1]}–{bins[i]}";
        List<ChartPoint> Distribution(Speciality s)
        {
            var values = days.SelectMany(d => d.Durations.Where(x => x.Spec == s).Select(x => x.Minutes)).ToList();
            return bins.Select((b, i) => new ChartPoint(BinLabel(i), values.Count(v => v < b && (i == 0 || v >= bins[i - 1])))).ToList();
        }

        DistributionA = Distribution(SpecialityA);
        DistributionB = Distribution(SpecialityB);

        var all = days.SelectMany(d => d.Turnarounds.Select(x => x.Minutes));
        var med = Median(all);
        MedianTurnaround = $"{med:0}";
        var prevFrom = Math.Max(0, Period.From - days.Count);
        var prev = _hospital.History.Skip(prevFrom).Take(Period.From - prevFrom).SelectMany(d => d.Turnarounds.Select(x => x.Minutes)).ToList();
        MedianDelta = prev.Count == 0 ? "first period on record" : $"{(med - Median(prev) <= 0 ? "down" : "up")} {Math.Abs(med - Median(prev)):0} min on previous period";
        Utilisation = $"{(proc + prep) / Math.Max(1, proc + prep + turn + idle) * 100:0}";
        CasesTotal = $"{days.Sum(d => d.Cases)}";
        var firsts = allRows.Where(r => r.Segments.Count > 0).ToList();
        OnTime = firsts.Count == 0 ? "–" : $"{firsts.Count(r => r.Segments[0].Start <= 8 * 60 + 10) * 100.0 / firsts.Count:0}";

        var medA = Median(days.SelectMany(d => d.Durations.Where(x => x.Spec == SpecialityA).Select(x => x.Minutes)));
        var medB = Median(days.SelectMany(d => d.Durations.Where(x => x.Spec == SpecialityB).Select(x => x.Minutes)));
        var tA = Median(days.SelectMany(d => d.Turnarounds.Where(x => x.Spec == SpecialityA).Select(x => x.Minutes)));
        var tB = Median(days.SelectMany(d => d.Turnarounds.Where(x => x.Spec == SpecialityB).Select(x => x.Minutes)));
        ComparisonText = $"{SpecialityA.Name}: median case {medA:0} min, turnaround {tA:0} min  ·  {SpecialityB.Name}: median case {medB:0} min, turnaround {tB:0} min";

        DayIndex = Math.Clamp(DayIndex, 0, _hospital.History.Count - 1);
        OnDayIndexChanged(DayIndex);
        Recalculated?.Invoke();
    }
}
