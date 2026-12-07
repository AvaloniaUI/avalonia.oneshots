using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProcessStudio.Model;
using ProcessStudio.Rendering;
using ProcessStudio.Simulation;

namespace ProcessStudio.ViewModels;

/// <summary>Material balance: stream flows for the Sankey, compositions and hourly volumes.</summary>
public partial class BalanceViewModel : ObservableObject
{
    private readonly MainViewModel _m;
    private double _lastPush = -999;
    private string _structure = "";

    public BalanceViewModel(MainViewModel m) => _m = m;

    public ObservableCollection<StreamRow> Streams { get; } = new();

    [ObservableProperty] private IList<FlowLink> _links = new List<FlowLink>();
    [ObservableProperty] private string _totals = "";
    [ObservableProperty] private string _windowText = "";

    /// <summary>One list of points per material, for the 100 % stacked composition chart.</summary>
    public List<(Material Material, List<CompPoint> Points)> CompositionSeries { get; } = new();

    /// <summary>Raised when the Sankey or composition data changed.</summary>
    public event Action? Updated;

    public void ResetForProcess()
    {
        _structure = "";
        _lastPush = -999;
        Streams.Clear();
    }

    public void SyncSelection()
    {
        var sel = _m.SelectedChain;
        foreach (var s in Streams)
        {
            s.IsSelected = sel != null && _m.Sim.Chains.IndexOf(sel) == s.ChainIndex;
        }
    }

    [RelayCommand]
    private void SelectStream(StreamRow? row)
    {
        if (row != null) _m.SelectChain(row.ChainIndex);
    }

    public void SelectLink(FlowLink? link)
    {
        if (link == null) return;
        if (link.ChainIndex >= 0) _m.SelectChain(link.ChainIndex);
        else
        {
            var node = _m.Sheet.Nodes.FirstOrDefault(n => link.Source.EndsWith(n.Tag) || link.Target.StartsWith(n.Tag));
            if (node != null) _m.SelectNode(node.Id, true);
        }
    }

    /// <summary>Selects the stream behind a Sankey band, matched by its two node names.</summary>
    public void SelectFlow(string? source, string? target)
    {
        SelectLink(Links.FirstOrDefault(l => l.Source == source && l.Target == target));
    }

    /// <summary>Selects the equipment behind a Sankey node; supply nodes ("In TK-101") select their vessel.</summary>
    public void SelectNamed(string? name)
    {
        if (string.IsNullOrEmpty(name)) return;
        var tag = name.StartsWith("In ", StringComparison.Ordinal) ? name[3..] : name;
        var node = _m.Sheet.Nodes.FirstOrDefault(n => n.Tag == tag);
        if (node != null) _m.SelectNode(node.Id, true);
    }

    public void Refresh(bool force)
    {
        var sim = _m.Sim;
        var sheet = _m.Sheet;
        var end = sim.Time;
        var start = Math.Max(sim.EarliestTime, end - 30);
        var frames = sim.History.Where(f => f.Time >= start).Append(sim.Live).ToList();
        WindowText = $"30-MINUTE AVERAGE · {Simulator.Clock(start)} – {Simulator.Clock(end)}";

        double Avg(Func<Frame, double> pick)
        {
            double sum = 0;
            var count = 0;
            foreach (var f in frames)
            {
                var v = pick(f);
                if (double.IsNaN(v)) continue;
                sum += v;
                count++;
            }
            return count == 0 ? 0 : sum / count;
        }

        var links = new List<FlowLink>();
        var rows = new List<(int Chain, string Label, double Rate, double Hour, int Main, Comp6 Comp)>();
        var edges = new Dictionary<string, HashSet<string>>();

        bool CreatesCycle(string a, string b)
        {
            var stack = new Stack<string>();
            var seen = new HashSet<string>();
            stack.Push(b);
            while (stack.Count > 0)
            {
                var x = stack.Pop();
                if (x == a) return true;
                if (!seen.Add(x) || !edges.TryGetValue(x, out var next)) continue;
                foreach (var y in next) stack.Push(y);
            }
            return false;
        }

        void AddLink(string a, string b, double v, int chain)
        {
            if (v < 0.05 || a == b || CreatesCycle(a, b)) return;
            if (!edges.TryGetValue(a, out var set)) edges[a] = set = new HashSet<string>();
            set.Add(b);
            links.Add(new FlowLink(a, b, Math.Round(v, 2), chain));
        }

        // Off-sheet supply into each feed tank.
        var inflow = 0.0;
        foreach (var n in sheet.Nodes.Where(n => n.Type == EqType.Feed))
        {
            var supply = Avg(f => f.TryNode(n.Id, out var s) ? s.Supply : double.NaN);
            inflow += supply;
            AddLink($"In {n.Tag}", n.Tag, supply, -1);
        }

        for (var c = 0; c < sim.Chains.Count; c++)
        {
            var ch = sim.Chains[c];
            var from = sheet.FindNode(ch.FromNode);
            if (from == null || ch.Pipes.Count == 0) continue;
            var pipeId = ch.Pipes[0];
            var to = ch.ToNode >= 0 ? sheet.FindNode(ch.ToNode) : null;
            var target = to?.Tag ?? "Off-sheet";
            var rate = Avg(f => f.TryPipe(pipeId, out var p) ? p.Flow : double.NaN);
            AddLink(from.Tag, target, rate, c);
            var hour = 0.0;
            foreach (var f in sim.History.Where(f => f.Time >= end - 60))
            {
                if (f.TryPipe(pipeId, out var p)) hour += p.Flow / 60;
            }
            sim.Live.TryPipe(pipeId, out var live);
            var mainK = 0;
            for (var k = 1; k < Math.Min(6, sheet.Materials.Length); k++)
            {
                if (live.C[k] > live.C[mainK]) mainK = k;
            }
            rows.Add((c, $"{from.Tag} → {target}", rate, hour, mainK, live.C));
        }

        // Batch dispatch from final storage.
        foreach (var n in sheet.Nodes.Where(n => n.Type == EqType.Storage && !sheet.Pipes.Any(p => p.From == n.Id)))
        {
            AddLink(n.Tag, "Dispatch", Avg(f => f.TryNode(n.Id, out var s) ? s.QOut : double.NaN), -1);
        }

        var outflow = links.Where(l => l.Target is "Dispatch" or "Off-sheet").Sum(l => l.Value);
        var holdup = sim.Live.Nodes.Sum(s => s.Volume);
        Totals = $"IN {inflow:0.0} m³/h   ·   OUT {outflow:0.0} m³/h   ·   HOLD-UP {holdup:0.0} m³   ·   DISPATCHED {sim.DispatchedTotal:0.0} m³";

        // Rows for the stream table.
        var structure = string.Join("|", rows.Select(r => r.Label));
        if (structure != _structure || Streams.Count != rows.Count)
        {
            Streams.Clear();
            for (var i = 0; i < rows.Count; i++) Streams.Add(new StreamRow(rows[i].Chain, $"S{i + 1:00}", rows[i].Label));
            SyncSelection();
        }
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var s = Streams[i];
            s.Rate = $"{r.Rate:0.0}";
            s.Hour = $"{r.Hour:0.0}";
            var mat = sheet.Materials[Math.Clamp(r.Main, 0, sheet.Materials.Length - 1)];
            s.Main = mat.Name.ToUpperInvariant();
            s.MainBrush = Bp.Brush(mat.Color);
        }

        // Push to the charts at most every few seconds, so their transitions can play.
        var changed = structure != _structure;
        if (force || changed || _m.Clock - _lastPush > 5)
        {
            _structure = structure;
            _lastPush = _m.Clock;
            Links = links;
            CompositionSeries.Clear();
            for (var k = 0; k < Math.Min(6, sheet.Materials.Length); k++)
            {
                var pts = rows.Select((r, i) => new CompPoint($"S{i + 1:00}", Math.Round(Math.Max(0, r.Comp[k]) * 100, 2))).ToList();
                CompositionSeries.Add((sheet.Materials[k], pts));
            }
            Updated?.Invoke();
        }
    }
}
