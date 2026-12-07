using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls.Charts;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Atrium.Models;

namespace Atrium.ViewModels;

/// <summary>
/// Patient flow as a Sankey: where admissions came from, the department they were admitted to, and where
/// they went on discharge. Built from the same episodes as the bed history, so it agrees with the model.
/// Stream widths tween towards new values instead of jumping.
/// </summary>
public sealed partial class FlowViewModel : ViewModelBase
{
    public MainViewModel Main { get; }
    public ObservableCollection<DeptChip> Departments { get; } = new();
    public Choice<int>[] Periods { get; } =
    [
        new() { Label = "Today", Value = 1 }, new() { Label = "7 days", Value = 7 },
        new() { Label = "28 days", Value = 28 }, new() { Label = "42 days", Value = 42 },
    ];

    [ObservableProperty] public partial Choice<int> Period { get; set; }
    [ObservableProperty] public partial List<SankeyLink> Links { get; set; } = new();
    [ObservableProperty] public partial ChartPalette? Palette { get; set; }
    [ObservableProperty] public partial Department? SelectedDepartment { get; set; }
    [ObservableProperty] public partial string Caption { get; set; } = "";
    [ObservableProperty] public partial string AdmissionsText { get; set; } = "";
    [ObservableProperty] public partial string DischargesText { get; set; } = "";
    [ObservableProperty] public partial string HomeText { get; set; } = "";
    [ObservableProperty] public partial string SelectionText { get; set; } = "Select a department or a stream to highlight it in the model.";
    [ObservableProperty] public partial bool Replaying { get; set; }

    Dictionary<(string, string), double> _target = new(), _shown = new();
    List<(string, string)> _order = new();
    double _tween = 1;
    int _replayDay = -1;
    double _replayClock;
    int _rev = -1;

    public FlowViewModel(MainViewModel main)
    {
        Main = main;
        Period = Periods[1];
        foreach (var d in main.Hospital.Departments) Departments.Add(new DeptChip { Department = d });
    }

    partial void OnPeriodChanged(Choice<int> value) { if (!Replaying) Rebuild(); }

    partial void OnSelectedDepartmentChanged(Department? value)
    {
        foreach (var c in Departments) { c.IsSelected = c.Department == value; c.Refresh(); }
        if (value is null) { SelectionText = "Select a department or a stream to highlight it in the model."; return; }
        var into = _target.Where(k => k.Key.Item2 == value.Name).Sum(k => k.Value);
        var outOf = _target.Where(k => k.Key.Item1 == value.Name).Sum(k => k.Value);
        var top = _target.Where(k => k.Key.Item1 == value.Name).OrderByDescending(k => k.Value).FirstOrDefault();
        SelectionText = $"{value.Name}: {into:0} admitted, {outOf:0} left" + (top.Value > 0 ? $", most often to {top.Key.Item2.ToLowerInvariant()}." : ".");
    }

    public void Refresh()
    {
        if (Main.Sim.Revision == _rev || Replaying) return;
        _rev = Main.Sim.Revision;
        if (Period.Value == 1) Rebuild(); // today's flows move as the day goes on
    }

    public void Rebuild()
    {
        var sim = Main.Sim;
        var h = sim.History;
        int days = Period.Value;
        int today = (int)Math.Floor((sim.Now - h.Start).TotalDays);
        int from = Math.Max(0, today - days + 1), to = today;
        if (Replaying && _replayDay >= 0) { from = to = _replayDay; }
        _target = Compute(sim, from, to);
        if (_order.Count == 0 || _target.Keys.Any(k => !_order.Contains(k))) _order = Ordered(_target.Keys, sim.Hospital);
        _tween = 0;
        var start = h.Start.AddDays(from);
        var end = h.Start.AddDays(to);
        Caption = from == to ? start.ToString("dddd d MMMM") : $"{start:d MMM} – {end:d MMM}";
        double adm = _target.Where(k => Names.Sources.Contains(k.Key.Item1)).Sum(k => k.Value);
        double dis = _target.Where(k => Names.Destinations.Contains(k.Key.Item2)).Sum(k => k.Value);
        double home = _target.Where(k => k.Key.Item2 == "Home").Sum(k => k.Value);
        AdmissionsText = adm.ToString("0");
        DischargesText = dis.ToString("0");
        HomeText = dis > 0 ? $"{home / dis:P0}" : "—";
        OnSelectedDepartmentChanged(SelectedDepartment);
        Push();
    }

    /// <summary>Admissions source → department, department → discharge destination (or still in hospital).</summary>
    public static Dictionary<(string, string), double> Compute(Simulation sim, int fromDay, int toDay)
    {
        var h = sim.History;
        var d = new Dictionary<(string, string), double>();
        void Add(string a, string b, double v) { d[(a, b)] = d.GetValueOrDefault((a, b)) + v; }
        for (int day = fromDay; day <= toDay; day++)
        {
            if (day < 0) continue;
            if (day < h.AdmissionsByDay.Count)
                foreach (var e in h.AdmissionsByDay[day])
                    Add(Names.Sources[Math.Clamp(e.Source, 0, Names.Sources.Length - 1)], e.Bed.Department.Name, 1);
            if (day < h.DischargesByDay.Count)
                foreach (var e in h.DischargesByDay[day])
                    Add(e.Bed.Department.Name, Names.Destinations[Math.Clamp(e.Destination, 0, Names.Destinations.Length - 1)], 1);
        }
        // Admissions in the window who are still in a bed.
        var windowStart = h.Start.AddDays(fromDay);
        foreach (var (p, ep) in sim.OpenStays)
            if (ep.Start >= windowStart) Add(ep.Bed.Department.Name, "Still in hospital", 1);
        return d;
    }

    static List<(string, string)> Ordered(IEnumerable<(string, string)> keys, Hospital h)
    {
        int Rank(string n)
        {
            int s = Array.IndexOf(Names.Sources, n);
            if (s >= 0) return s;
            var dep = h.Departments.FindIndex(x => x.Name == n);
            if (dep >= 0) return 100 + dep;
            int t = Array.IndexOf(Names.Destinations, n);
            return t >= 0 ? 200 + t : 300;
        }
        return keys.OrderBy(k => Rank(k.Item1)).ThenBy(k => Rank(k.Item2)).ToList();
    }

    static readonly Color[] SourceColors = [Color.Parse("#7E8DB5"), Color.Parse("#A9B4D0"), Color.Parse("#93A7C9"), Color.Parse("#C9A6BC"), Color.Parse("#B8B2A1")];
    static readonly Color[] DestinationColors = [Color.Parse("#E3C978"), Color.Parse("#EBD79A"), Color.Parse("#BFD3A5"), Color.Parse("#A8CFC8"), Color.Parse("#C9C3D9"), Color.Parse("#D9D2C2")];

    Color NodeColor(string name)
    {
        int s = Array.IndexOf(Names.Sources, name);
        if (s >= 0) return SourceColors[s % SourceColors.Length];
        var dep = Main.Hospital.Departments.FirstOrDefault(d => d.Name == name);
        if (dep is not null) return dep.Tint;
        int t = Array.IndexOf(Names.Destinations, name);
        return t >= 0 ? DestinationColors[t % DestinationColors.Length] : Color.Parse("#D9D2C2");
    }

    /// <summary>The chart hands out palette entries in the order nodes first appear in the links, so the palette follows that order.</summary>
    public ChartPalette PaletteFor(List<SankeyLink> links)
    {
        var seen = new List<string>();
        foreach (var l in links)
        {
            if (!seen.Contains(l.Source)) seen.Add(l.Source);
            if (!seen.Contains(l.Target)) seen.Add(l.Target);
        }
        return ChartPalette.FromColors(seen.Count == 0 ? [Color.Parse("#D9D2C2")] : seen.Select(NodeColor).ToArray());
    }

    void Push()
    {
        double k = Math.Clamp(_tween, 0, 1);
        k = k * k * (3 - 2 * k);
        var list = new List<SankeyLink>();
        foreach (var key in _order)
        {
            double target = _target.GetValueOrDefault(key);
            double shown = _shown.GetValueOrDefault(key);
            double v = shown + (target - shown) * k;
            if (k >= 1) _shown[key] = target;
            if (v < 0.05) continue;
            list.Add(new SankeyLink { Source = key.Item1, Target = key.Item2, Value = Math.Round(v, 2) });
        }
        if (k >= 1) foreach (var key in _shown.Keys.ToList()) if (!_target.ContainsKey(key)) _shown.Remove(key);
        Palette = PaletteFor(list);
        Links = list;
    }

    public void Tick(double dt)
    {
        if (Main.Section != Workspace.Flow) return;
        if (Replaying)
        {
            _replayClock += dt;
            if (_replayClock >= 1.6)
            {
                _replayClock = 0;
                int today = (int)Math.Floor((Main.Sim.Now - Main.Sim.History.Start).TotalDays);
                _replayDay++;
                if (_replayDay > today) { Replaying = false; _replayDay = -1; Rebuild(); return; }
                Rebuild();
            }
        }
        if (_tween < 1)
        {
            _tween = Math.Min(1, _tween + dt / 0.9);
            Push();
        }
    }

    [RelayCommand]
    void Replay()
    {
        if (Replaying) { Replaying = false; _replayDay = -1; Rebuild(); return; }
        int today = (int)Math.Floor((Main.Sim.Now - Main.Sim.History.Start).TotalDays);
        _replayDay = Math.Max(0, today - 7);
        _replayClock = 0;
        Replaying = true;
        Rebuild();
    }

    [RelayCommand]
    void SelectDepartment(DeptChip chip) => SelectedDepartment = SelectedDepartment == chip.Department ? null : chip.Department;

    public void SelectNode(string? name)
    {
        var d = Main.Hospital.Departments.FirstOrDefault(x => x.Name == name);
        if (d is not null) SelectedDepartment = d;
    }

    [RelayCommand]
    void ShowInModel()
    {
        if (SelectedDepartment is { } d) Main.ShowDepartment(d);
    }
}
