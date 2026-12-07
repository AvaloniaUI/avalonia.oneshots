using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProcessStudio.Model;
using ProcessStudio.Rendering;
using ProcessStudio.Simulation;

namespace ProcessStudio.ViewModels;

/// <summary>Synchronised trend charts built from instrument tags, plus side-by-side equipment comparison.</summary>
public partial class AnalysisViewModel : ObservableObject
{
    public static readonly int[] Ranges = { 30, 60, 120, 360, 0 };
    public static readonly string[] RangeNames = { "30 MIN", "1 H", "2 H", "6 H", "ALL" };

    private static readonly Color[] PlotColors =
    {
        Color.Parse("#E7B65C"), Color.Parse("#45D3CB"), Color.Parse("#A699DD"), Color.Parse("#E87C6C"),
        Color.Parse("#7FB2E8"), Color.Parse("#B6E07A"), Color.Parse("#E58FB8"), Color.Parse("#EFE8D4"),
        Color.Parse("#D9A84B"), Color.Parse("#6FD0A0"),
    };

    private readonly MainViewModel _m;

    public AnalysisViewModel(MainViewModel m) => _m = m;

    public ObservableCollection<PlotItem> Plots { get; } = new();
    public ObservableCollection<ChoiceItem> Equipment { get; } = new();
    public ObservableCollection<CompareRow> CompareRows { get; } = new();

    [ObservableProperty] private int _rangeIndex = 2;
    [ObservableProperty] private double _cursorTime = double.NaN;
    [ObservableProperty] private string _cursorText = "Hover a chart to read every trend at once · tap to move the timeline";
    [ObservableProperty] private bool _isCompare;
    [ObservableProperty] private ChoiceItem? _compareA;
    [ObservableProperty] private ChoiceItem? _compareB;
    [ObservableProperty] private string _compareATitle = "";
    [ObservableProperty] private string _compareBTitle = "";
    [ObservableProperty] private bool _isDropTarget;

    public double WindowStart { get; private set; }
    public double WindowEnd { get; private set; }
    public Dictionary<int, List<TrendPoint>> Series { get; } = new();
    public List<(double Time, string Text, EventKind Kind)> Marks { get; } = new();
    public List<(double From, double To, string Label)> Bands { get; } = new();
    public List<TrendPoint> ATemp { get; private set; } = new();
    public List<TrendPoint> ALevel { get; private set; } = new();
    public List<TrendPoint> BTemp { get; private set; } = new();
    public List<TrendPoint> BLevel { get; private set; } = new();

    /// <summary>Raised after new data is ready, so the charts can be updated.</summary>
    public event Action? Updated;

    /// <summary>Raised when plots are added or removed, so chart series can be rebuilt.</summary>
    public event Action? PlotsChanged;

    public string RangeName => RangeNames[RangeIndex];

    public bool Range0 => RangeIndex == 0;
    public bool Range1 => RangeIndex == 1;
    public bool Range2 => RangeIndex == 2;
    public bool Range3 => RangeIndex == 3;
    public bool Range4 => RangeIndex == 4;

    partial void OnRangeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(RangeName));
        OnPropertyChanged(nameof(Range0));
        OnPropertyChanged(nameof(Range1));
        OnPropertyChanged(nameof(Range2));
        OnPropertyChanged(nameof(Range3));
        OnPropertyChanged(nameof(Range4));
        Refresh();
    }

    private ChoiceItem? Step(ChoiceItem? current, int delta)
    {
        if (Equipment.Count == 0) return null;
        var i = current == null ? 0 : Equipment.IndexOf(current);
        if (i < 0) i = 0;
        return Equipment[((i + delta) % Equipment.Count + Equipment.Count) % Equipment.Count];
    }

    [RelayCommand]
    private void PrevA() => CompareA = Step(CompareA, -1);

    [RelayCommand]
    private void NextA() => CompareA = Step(CompareA, 1);

    [RelayCommand]
    private void PrevB() => CompareB = Step(CompareB, -1);

    [RelayCommand]
    private void NextB() => CompareB = Step(CompareB, 1);

    partial void OnCompareAChanged(ChoiceItem? value) => Refresh();

    partial void OnCompareBChanged(ChoiceItem? value) => Refresh();

    partial void OnCursorTimeChanged(double value) => UpdateReadouts();

    [RelayCommand]
    private void SetRange(string index)
    {
        if (int.TryParse(index, out var i)) RangeIndex = Math.Clamp(i, 0, Ranges.Length - 1);
    }

    [RelayCommand]
    private void ShowTrends() => IsCompare = false;

    [RelayCommand]
    private void ShowCompare()
    {
        IsCompare = true;
        Refresh();
    }

    [RelayCommand]
    private void SwapCompare() => (CompareA, CompareB) = (CompareB, CompareA);

    public void ResetForProcess()
    {
        Plots.Clear();
        var insts = _m.Sheet.Instruments;
        var picks = new List<Instrument>();
        picks.AddRange(insts.Where(i => i.Kind == InstKind.TT).Take(2));
        picks.AddRange(insts.Where(i => i.Kind == InstKind.PT).Take(1));
        picks.AddRange(insts.Where(i => i.Kind == InstKind.LT).Take(2));
        picks.AddRange(insts.Where(i => i.Kind == InstKind.FT).Take(2));
        foreach (var i in picks) Plots.Add(new PlotItem(i.Id, i.Tag, i.Kind, NextColor()));
        RebuildEquipment();
        var vessels = _m.Sheet.Nodes.Where(n => n.Info.IsVessel && n.Type != EqType.Feed).ToList();
        CompareA = Equipment.FirstOrDefault(e => vessels.Count > 0 && e.Id == vessels[0].Id) ?? Equipment.FirstOrDefault();
        CompareB = Equipment.FirstOrDefault(e => vessels.Count > 1 && e.Id == vessels[^1].Id) ?? Equipment.LastOrDefault();
        CursorTime = double.NaN;
        PlotsChanged?.Invoke();
    }

    private void RebuildEquipment()
    {
        var a = CompareA?.Id;
        var b = CompareB?.Id;
        Equipment.Clear();
        foreach (var n in _m.Sheet.Nodes.OrderBy(n => n.Tag)) Equipment.Add(new ChoiceItem(n.Id, $"{n.Tag} · {n.Name}"));
        CompareA = Equipment.FirstOrDefault(e => e.Id == a) ?? Equipment.FirstOrDefault();
        CompareB = Equipment.FirstOrDefault(e => e.Id == b) ?? Equipment.Skip(1).FirstOrDefault();
    }

    public void SyncAfterEdit()
    {
        var removed = Plots.Where(p => _m.Sheet.FindInstrument(p.InstId) == null).ToList();
        foreach (var p in removed) Plots.Remove(p);
        RebuildEquipment();
        if (removed.Count > 0) PlotsChanged?.Invoke();
    }

    private Color NextColor()
    {
        foreach (var c in PlotColors)
        {
            if (Plots.All(p => p.Color != c)) return c;
        }
        return PlotColors[Plots.Count % PlotColors.Length];
    }

    public void AddPlot(int instId)
    {
        var inst = _m.Sheet.FindInstrument(instId);
        if (inst == null) return;
        if (Plots.Any(p => p.InstId == instId))
        {
            _m.ShowToast($"{inst.Tag} is already plotted");
            return;
        }
        if (Plots.Count >= 10) Plots.RemoveAt(0);
        Plots.Add(new PlotItem(inst.Id, inst.Tag, inst.Kind, NextColor()));
        IsCompare = false;
        PlotsChanged?.Invoke();
        Refresh();
        _m.ShowToast($"{inst.Tag} plotted on the {Instrument.Quantity(inst.Kind).ToLowerInvariant()} chart");
    }

    [RelayCommand]
    private void RemovePlot(PlotItem? p)
    {
        if (p == null) return;
        Plots.Remove(p);
        PlotsChanged?.Invoke();
        Refresh();
    }

    [RelayCommand]
    private void ClearPlots()
    {
        Plots.Clear();
        PlotsChanged?.Invoke();
        Refresh();
    }

    public void Refresh()
    {
        var sim = _m.Sim;
        var end = sim.Time;
        var range = Ranges[RangeIndex];
        var start = range == 0 ? sim.EarliestTime : Math.Max(sim.EarliestTime, end - range);
        if (end - start < 5) start = end - 5;
        WindowStart = start;
        WindowEnd = end;

        Series.Clear();
        foreach (var plot in Plots)
        {
            var list = new List<TrendPoint>();
            foreach (var f in sim.History)
            {
                if (f.Time < start - 1e-6) continue;
                list.Add(new TrendPoint(MainViewModel.ToDate(f.Time), f.TryInst(plot.InstId, out var s) && !s.Lost ? s.Value : double.NaN));
            }
            list.Add(new TrendPoint(MainViewModel.ToDate(end), sim.Live.TryInst(plot.InstId, out var cur) && !cur.Lost ? cur.Value : double.NaN));
            Series[plot.InstId] = list;
        }

        Marks.Clear();
        foreach (var e in sim.Events)
        {
            if (e.Time < start || e.Time > end) continue;
            if (e.Kind == EventKind.Info && !e.Text.Contains("dispatch")) continue;
            Marks.Add((e.Time, e.Text, e.Kind));
        }
        if (Marks.Count > 24) Marks.RemoveRange(0, Marks.Count - 24);

        Bands.Clear();
        double? bandStart = null;
        var bandLabel = "";
        foreach (var e in sim.Events.Where(e => e.Kind == EventKind.Scenario))
        {
            if (bandStart != null) Bands.Add((bandStart.Value, e.Time, bandLabel));
            bandStart = null;
            if (!e.Text.Contains("normal"))
            {
                bandStart = e.Time;
                bandLabel = e.Text.Replace("Scenario: ", "").ToUpperInvariant();
            }
        }
        if (bandStart != null) Bands.Add((bandStart.Value, end, bandLabel));
        for (var i = Bands.Count - 1; i >= 0; i--)
        {
            var (f, t, l) = Bands[i];
            if (t < start) Bands.RemoveAt(i);
            else Bands[i] = (Math.Max(f, start), t, l);
        }

        if (IsCompare) RefreshCompare(start, end);
        UpdateReadouts();
        Updated?.Invoke();
    }

    private void RefreshCompare(double start, double end)
    {
        var a = CompareA != null ? _m.Sheet.FindNode(CompareA.Id) : null;
        var b = CompareB != null ? _m.Sheet.FindNode(CompareB.Id) : null;
        CompareATitle = a == null ? "—" : $"{a.Tag} · {a.Name}";
        CompareBTitle = b == null ? "—" : $"{b.Tag} · {b.Name}";
        (ATemp, ALevel) = Trends(a, start, end);
        (BTemp, BLevel) = Trends(b, start, end);

        if (CompareRows.Count == 0)
        {
            foreach (var (label, unit) in new[]
                     {
                         ("Temperature", "°C"), ("Pressure", "kPa"), ("Volume", "m³"), ("Level", "%"), ("Inflow", "m³/h"),
                         ("Outflow", "m³/h"), ("Agitation", "%"), ("Heating", "%"),
                     })
                CompareRows.Add(new CompareRow(label, unit));
        }
        var f = _m.View;
        NodeState sa = default, sb = default;
        var hasA = a != null && f.TryNode(a.Id, out sa);
        var hasB = b != null && f.TryNode(b.Id, out sb);
        string[] keys = { "t", "p", "v", "level", "qin", "qout", "mix", "heat" };
        for (var i = 0; i < keys.Length; i++)
        {
            var va = hasA ? Value(keys[i], sa, a!) : double.NaN;
            var vb = hasB ? Value(keys[i], sb, b!) : double.NaN;
            var row = CompareRows[i];
            row.A = double.IsNaN(va) ? "—" : va.ToString(keys[i] is "p" or "level" or "mix" or "heat" ? "0" : "0.0");
            row.B = double.IsNaN(vb) ? "—" : vb.ToString(keys[i] is "p" or "level" or "mix" or "heat" ? "0" : "0.0");
            row.Delta = double.IsNaN(va) || double.IsNaN(vb) ? "" : $"{(vb - va >= 0 ? "+" : "−")}{Math.Abs(vb - va):0.0}";
        }
    }

    private static double Value(string key, in NodeState s, Node n) => key switch
    {
        "t" => n.Info.IsVessel ? s.Temp : s.TOut,
        "mix" => n.Info.HasMixing ? s.Mixing * 100 : double.NaN,
        "heat" => n.Info.HasHeating ? s.Heating * 100 : double.NaN,
        "v" or "level" when !n.Info.IsVessel => double.NaN,
        _ => InspectorViewModel.NodeValue(key, s, n),
    };

    private (List<TrendPoint> Temp, List<TrendPoint> Level) Trends(Node? n, double start, double end)
    {
        var t = new List<TrendPoint>();
        var l = new List<TrendPoint>();
        if (n == null) return (t, l);
        var vessel = n.Info.IsVessel;
        foreach (var f in _m.Sim.History.Append(_m.Sim.Live))
        {
            if (f.Time < start - 1e-6) continue;
            var date = MainViewModel.ToDate(f.Time);
            if (f.TryNode(n.Id, out var s))
            {
                t.Add(new TrendPoint(date, vessel ? s.Temp : s.TOut));
                l.Add(new TrendPoint(date, vessel ? s.Level * 100 : s.QOut));
            }
        }
        return (t, l);
    }

    public void UpdateReadouts()
    {
        var t = double.IsNaN(CursorTime) ? _m.ViewTime : CursorTime;
        var f = _m.Sim.GetFrame(t, 2);
        foreach (var p in Plots)
        {
            p.Readout = f.TryInst(p.InstId, out var s) && !s.Lost && !double.IsNaN(s.Value)
                ? $"{(p.Kind == InstKind.PT ? s.Value.ToString("0") : p.Kind == InstKind.LT ? s.Value.ToString("0.00") : s.Value.ToString("0.0"))} {Instrument.Unit(p.Kind)}"
                : "NO SIGNAL";
        }
        CursorText = double.IsNaN(CursorTime)
            ? $"READING AT {Simulator.Clock(t)} (TIMELINE) · HOVER TO MOVE THE SHARED CURSOR"
            : $"SHARED CURSOR {Simulator.Clock(t)} · TAP TO MOVE THE TIMELINE HERE";
    }
}
