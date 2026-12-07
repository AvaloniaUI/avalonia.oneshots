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

/// <summary>The properties inspector: specifications, live measurements, history and adjustable parameters.</summary>
public partial class InspectorViewModel : ObservableObject
{
    private static readonly string[] Quantities = { "TEMP", "PRESS", "VOLUME", "FLOW" };
    private readonly MainViewModel _m;
    private bool _loading;
    private Node? _node;
    private Pipe? _pipe;
    private Instrument? _inst;
    private string? _pendingText;
    private string _pendingTag = "";
    private double _pendingAt;

    public InspectorViewModel(MainViewModel m) => _m = m;

    public ObservableCollection<SpecRow> Specs { get; } = new();
    public ObservableCollection<MeasureRow> Measures { get; } = new();

    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private bool _isNode;
    [ObservableProperty] private bool _isPipe;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FirstHistoryTab))]
    private bool _isInstrument;

    /// <summary>An instrument's history is its own reading, not the equipment temperature.</summary>
    public string FirstHistoryTab => IsInstrument ? "READING" : "TEMP";
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _kindText = "";
    [ObservableProperty] private string _blurb = "";
    [ObservableProperty] private IBrush _accent = Bp.Brush(Bp.Turquoise);

    [ObservableProperty] private IList<TrendPoint> _history = new List<TrendPoint>();
    [ObservableProperty] private int _historyIndex;
    [ObservableProperty] private string _historyTitle = "";
    [ObservableProperty] private bool _hasVolume;
    [ObservableProperty] private IBrush _historyBrush = Bp.Brush(Bp.Turquoise);
    [ObservableProperty] private DateTime _historyStart = MainViewModel.Day0;
    [ObservableProperty] private DateTime _historyEnd = MainViewModel.Day0.AddHours(1);

    [ObservableProperty] private bool _showMixing;
    [ObservableProperty] private bool _showHeating;
    [ObservableProperty] private bool _showFeed;
    [ObservableProperty] private bool _showSetpoint;
    [ObservableProperty] private bool _showOpening;
    [ObservableProperty] private bool _showRunning;
    [ObservableProperty] private bool _hasParameters;
    [ObservableProperty] private string _mixingLabel = "AGITATOR SPEED";
    [ObservableProperty] private string _heatingLabel = "JACKET DUTY";
    [ObservableProperty] private double _mixingValue;
    [ObservableProperty] private double _heatingValue;
    [ObservableProperty] private double _feedValue;
    [ObservableProperty] private double _setpointValue;
    [ObservableProperty] private double _openingValue;
    [ObservableProperty] private bool _isRunning = true;
    [ObservableProperty] private bool _canAdjust = true;
    [ObservableProperty] private string _effectHint = "";

    [ObservableProperty] private IList<Slice> _composition = new List<Slice>();
    [ObservableProperty] private string _streamRoute = "";
    [ObservableProperty] private bool _canFollow;

    [ObservableProperty] private string _instrumentValue = "";
    [ObservableProperty] private bool _instrumentLost;
    [ObservableProperty] private bool _canInspect;
    [ObservableProperty] private bool _isPlotted;

    public string MixingText => $"{MixingValue:0} %";
    public string HeatingText => $"{HeatingValue:0} %";
    public string FeedText => $"{FeedValue:0} %";
    public string SetpointText => $"{SetpointValue:0} °C";
    public string OpeningText => $"{OpeningValue:0} %";

    // ------------------------------------------------------------------ load

    public void Load()
    {
        var m = _m;
        _node = m.SelectedNodeId >= 0 ? m.Sheet.FindNode(m.SelectedNodeId) : null;
        _pipe = m.SelectedPipeId >= 0 ? m.Sheet.FindPipe(m.SelectedPipeId) : null;
        _inst = m.SelectedInstId >= 0 ? m.Sheet.FindInstrument(m.SelectedInstId) : null;
        IsNode = _node != null;
        IsPipe = _node == null && _pipe != null;
        IsInstrument = _node == null && _pipe == null && _inst != null;
        IsEmpty = !IsNode && !IsPipe && !IsInstrument;
        Specs.Clear();
        Measures.Clear();
        _loading = true;
        try
        {
            if (_node != null) LoadNode(_node);
            else if (_pipe != null) LoadPipe(_pipe);
            else if (_inst != null) LoadInstrument(_inst);
            else
            {
                Title = m.Sheet.Drawing;
                Subtitle = m.Sheet.Title;
                KindText = "PROCESS";
                Blurb = m.Sheet.Description;
                HasParameters = false;
                Specs.Add(new SpecRow("Equipment", m.Sheet.Nodes.Count.ToString()));
                Specs.Add(new SpecRow("Process lines", m.Sheet.Pipes.Count.ToString()));
                Specs.Add(new SpecRow("Instruments", m.Sheet.Instruments.Count.ToString()));
                Specs.Add(new SpecRow("Materials", string.Join(", ", m.Sheet.Materials.Select(x => x.Name))));
            }
        }
        finally
        {
            _loading = false;
        }
        UpdateCanAdjust();
        RefreshLive();
        RefreshCharts();
    }

    private void LoadNode(Node n)
    {
        var info = n.Info;
        Title = n.Tag;
        Subtitle = n.Name;
        KindText = $"{info.Title.ToUpperInvariant()} · {n.Stage.ToUpperInvariant()}";
        Blurb = info.Blurb;
        Accent = Bp.Brush(_m.Sheet.Accent);
        HasVolume = info.IsVessel;
        if (!HasVolume && HistoryIndex == 2) HistoryIndex = 0;
        CanInspect = true;
        foreach (var s in SpecsFor(n)) Specs.Add(s);

        void M(string key, string label, string unit) => Measures.Add(new MeasureRow(key, label, unit));
        switch (n.Type)
        {
            case EqType.Pump:
                M("tout", "Temperature", "°C");
                M("p", "Discharge pressure", "kPa");
                M("qout", "Flow", "m³/h");
                M("speed", "Speed", "%");
                break;
            case EqType.Valve:
                M("open", "Opening", "%");
                M("qout", "Flow", "m³/h");
                M("p", "Pressure", "kPa");
                M("tout", "Temperature", "°C");
                break;
            case EqType.Exchanger:
                M("tin", "Inlet temperature", "°C");
                M("tout", "Outlet temperature", "°C");
                M("qout", "Flow", "m³/h");
                M("duty", "Duty (illustrative)", "kW");
                break;
            default:
                M("t", "Temperature", "°C");
                if (n.Type == EqType.Column)
                {
                    M("ttop", "Top temperature", "°C");
                    M("tbot", "Bottom temperature", "°C");
                }
                M("p", "Pressure", "kPa");
                M("v", "Volume", "m³");
                M("level", "Level", "%");
                if (n.Type == EqType.Feed) M("supply", "Incoming flow", "m³/h");
                else M("qin", "Inflow", "m³/h");
                M("qout", "Outflow", "m³/h");
                if (n.Type == EqType.Filter) M("cake", "Filter cake", "%");
                break;
        }

        ShowMixing = info.HasMixing;
        MixingLabel = n.Type == EqType.Pump ? "PUMP SPEED" : "AGITATOR SPEED";
        ShowHeating = info.HasHeating && n.Type != EqType.Exchanger;
        HeatingLabel = n.Type switch { EqType.Reactor => "JACKET DUTY", EqType.Column => "REBOILER DUTY", EqType.Storage => "COIL DUTY", _ => "HEATING DUTY" };
        ShowFeed = n.Type == EqType.Feed;
        ShowSetpoint = n.Type == EqType.Exchanger;
        ShowOpening = n.Type == EqType.Valve;
        ShowRunning = n.Type is EqType.Pump or EqType.Mixer or EqType.Reactor or EqType.Valve or EqType.Feed;
        HasParameters = ShowMixing || ShowHeating || ShowFeed || ShowSetpoint || ShowOpening || ShowRunning;
        MixingValue = n.Mixing * 100;
        HeatingValue = n.Heating * 100;
        FeedValue = n.Feed * 100;
        SetpointValue = n.Setpoint;
        OpeningValue = n.Opening * 100;
        IsRunning = n.Active;
        EffectHint = n.Type switch
        {
            EqType.Mixer => "Agitation deepens the vortex, speeds circulation and blends incoming streams faster.",
            EqType.Reactor => "Jacket duty raises the batch temperature; agitation evens out the gradient.",
            EqType.Pump => "Speed scales the flow the pump delivers downstream.",
            EqType.Feed => "Incoming flow sets how fast material arrives from off-sheet supply.",
            EqType.Exchanger => "The outlet moves towards the set-point; the shell side switches between steam and chilled water.",
            EqType.Valve => "Opening throttles the line and everything downstream of it.",
            EqType.Column => "Reboiler duty widens the temperature profile between top and bottom.",
            EqType.Storage => "Coil duty warms the stored material.",
            _ => "",
        };
    }

    private IEnumerable<SpecRow> SpecsFor(Node n)
    {
        var info = n.Info;
        var seed = n.Tag.Aggregate(17, (h, c) => h * 31 + c);
        var r = new Random(seed);
        var dia = (int)(Math.Round(info.Width * 18.0 / 50) * 50);
        var height = (int)(Math.Round(info.Height * 22.0 / 50) * 50);
        yield return new SpecRow("Tag", n.Tag);
        yield return new SpecRow("Service", n.Name);
        switch (n.Type)
        {
            case EqType.Pump:
                yield return new SpecRow("Type", "End-suction centrifugal");
                yield return new SpecRow("Rated flow", $"{info.NominalFlow + 6:0} m³/h at 3.2 bar");
                yield return new SpecRow("Drive", $"{4 + r.Next(4)}.{r.Next(10)} kW · 2 900 rpm · VSD");
                yield return new SpecRow("Seal", "Single cartridge mechanical seal");
                break;
            case EqType.Valve:
                yield return new SpecRow("Type", "Globe, equal percentage trim");
                yield return new SpecRow("Capacity", $"Cv {30 + r.Next(30)}");
                yield return new SpecRow("Actuator", "Pneumatic diaphragm · fail closed");
                break;
            case EqType.Exchanger:
                yield return new SpecRow("Type", "Shell and tube · BEM · 1-2 pass");
                yield return new SpecRow("Surface", $"{18 + r.Next(20)} m²");
                yield return new SpecRow("Tubes", $"{60 + r.Next(60)} × Ø 19 mm, 316L");
                yield return new SpecRow("Utility", "LP steam / chilled water");
                break;
            default:
                yield return new SpecRow("Working volume", $"{info.Capacity:0.0} m³");
                yield return new SpecRow("Shell", $"Ø {dia:#,0} × {height:#,0} mm".Replace(',', ' '));
                yield return new SpecRow("Material", n.Type == EqType.Reactor ? "Glass-lined carbon steel" : r.Next(2) == 0 ? "316L stainless steel" : "Duplex 2205");
                yield return new SpecRow("Design rating", n.Type == EqType.Reactor ? "FV / 6.0 bar g · −10 / 180 °C" : $"Atm / {1 + r.Next(3)}.{r.Next(10)} bar g · 0 / 120 °C");
                var internals = n.Type switch
                {
                    EqType.Mixer => $"Pitched-blade impeller · {5 + r.Next(6)}.5 kW · 4 baffles",
                    EqType.Reactor => $"Rushton + pitched blade · {11 + r.Next(8)} kW · sparger",
                    EqType.Column => n.Internals == ColumnInternals.Trays ? "9 sieve trays · 450 mm spacing" : "2 beds structured packing",
                    EqType.Filter => "Sand 0.8 m on graded gravel",
                    EqType.Storage => "Bottom heating coil · roof vent",
                    _ => "Conical roof · level switch",
                };
                yield return new SpecRow("Internals", internals);
                break;
        }
        yield return new SpecRow("Serial", $"NH-{n.Tag.Replace("-", "")}-{2019 + r.Next(6)}");
    }

    private void LoadPipe(Pipe p)
    {
        var from = _m.Sheet.FindNode(p.From);
        var to = _m.Sheet.FindNode(p.To);
        Title = p.LineNo;
        Subtitle = $"{from?.Tag ?? "?"} {p.FromPort}  →  {to?.Tag ?? "?"} {p.ToPort}";
        KindText = "PROCESS LINE";
        Blurb = "Follow the stream to trace it from vessel to vessel through pumps, valves and exchangers.";
        Accent = Bp.Brush(_m.Sheet.Accent);
        CanInspect = false;
        HasVolume = false;
        if (HistoryIndex == 2 || HistoryIndex == 1) HistoryIndex = 0;
        var chain = _m.SelectedChain;
        if (chain != null)
        {
            var tags = new List<string> { _m.Sheet.FindNode(chain.FromNode)?.Tag ?? "?" };
            tags.AddRange(chain.Through.Select(id => _m.Sheet.FindNode(id)?.Tag ?? "?"));
            tags.Add(chain.ToNode >= 0 ? _m.Sheet.FindNode(chain.ToNode)?.Tag ?? "?" : "OFF-SHEET");
            StreamRoute = string.Join("  →  ", tags);
        }
        else StreamRoute = Subtitle;
        CanFollow = true;
        Specs.Add(new SpecRow("Line", p.LineNo));
        Specs.Add(new SpecRow("Route", StreamRoute));
        Specs.Add(new SpecRow("Length", $"{Router.Length(p.Route) / 20:0.0} m (scaled)"));
        Measures.Add(new MeasureRow("pflow", "Flow", "m³/h"));
        Measures.Add(new MeasureRow("ptin", "Temperature at source", "°C"));
        Measures.Add(new MeasureRow("ptout", "Temperature at end", "°C"));
        HasParameters = false;
    }

    private void LoadInstrument(Instrument i)
    {
        var node = _m.Sheet.FindNode(i.NodeId);
        Title = i.Tag;
        Subtitle = $"{Instrument.Quantity(i.Kind)} transmitter on {node?.Tag ?? "?"}";
        KindText = "FIELD INSTRUMENT";
        Blurb = "Drag the tag from the drawing onto the analysis workspace to plot it, or add it here.";
        Accent = Bp.Brush(Bp.Violet);
        CanInspect = false;
        HasVolume = false;
        HasParameters = false;
        Specs.Add(new SpecRow("Measures", $"{Instrument.Quantity(i.Kind)} ({Instrument.Unit(i.Kind)})"));
        Specs.Add(new SpecRow("Mounted on", node == null ? "—" : $"{node.Tag} · {node.Name}"));
        Specs.Add(new SpecRow("Signal", "4–20 mA HART (simulated)"));
        Measures.Add(new MeasureRow("inst", Instrument.Quantity(i.Kind), Instrument.Unit(i.Kind)));
        IsPlotted = _m.Analysis.Plots.Any(p => p.InstId == i.Id);
    }

    public void UpdateCanAdjust()
    {
        CanAdjust = _m.IsLive;
    }

    // ------------------------------------------------------------------ live values

    public void RefreshLive()
    {
        var f = _m.View;
        if (CanAdjust != _m.IsLive) UpdateCanAdjust();
        FlushPending();
        if (_node != null && f.TryNode(_node.Id, out var s))
        {
            foreach (var row in Measures) row.Value = Format(NodeValue(row.Key, s, _node), row.Key);
        }
        else if (_pipe != null && f.TryPipe(_pipe.Id, out var ps))
        {
            foreach (var row in Measures) row.Value = Format(PipeValue(row.Key, ps), row.Key);
        }
        else if (_inst != null && f.TryInst(_inst.Id, out var ins))
        {
            InstrumentLost = ins.Lost || double.IsNaN(ins.Value);
            InstrumentValue = InstrumentLost ? "SIGNAL LOST" : $"{Fmt(ins.Value, _inst.Kind)} {Instrument.Unit(_inst.Kind)}";
            foreach (var row in Measures)
            {
                row.IsLost = InstrumentLost;
                row.Value = InstrumentLost ? "— — —" : Fmt(ins.Value, _inst.Kind);
            }
        }
    }

    private static string Fmt(double v, InstKind k) => k switch
    {
        InstKind.PT => v.ToString("0"),
        InstKind.LT => v.ToString("0.00"),
        _ => v.ToString("0.0"),
    };

    private static string Format(double v, string key) => double.IsNaN(v) ? "—" : key switch
    {
        "p" or "duty" => v.ToString("0"),
        "v" => v.ToString("0.00"),
        "level" or "speed" or "open" or "cake" => v.ToString("0"),
        _ => v.ToString("0.0"),
    };

    public static double NodeValue(string key, in NodeState s, Node n) => key switch
    {
        "t" => s.Temp,
        "ttop" => s.TempTop,
        "tbot" => s.TempBottom,
        "tin" => s.TIn,
        "tout" => s.TOut,
        "p" => s.Pressure,
        "v" => s.Volume,
        "level" => s.Level * 100,
        "qin" => s.QIn,
        "qout" => s.QOut,
        "supply" => s.Supply,
        "speed" => s.Active > 0.5 ? s.Mixing * 100 : 0,
        "open" => s.Opening * s.Active * 100,
        "cake" => s.Cake * 100,
        "duty" => Math.Abs(s.TOut - s.TIn) * s.QOut * 1.16,
        _ => double.NaN,
    };

    private static double PipeValue(string key, in PipeState s) => key switch
    {
        "pflow" => s.Flow,
        "ptin" => s.Temp,
        "ptout" => s.TempEnd,
        _ => double.NaN,
    };

    // ------------------------------------------------------------------ history

    public bool HistTemp => HistoryIndex == 0;
    public bool HistPress => HistoryIndex == 1;
    public bool HistVolume => HistoryIndex == 2;
    public bool HistFlow => HistoryIndex == 3;

    partial void OnHistoryIndexChanged(int value)
    {
        OnPropertyChanged(nameof(HistTemp));
        OnPropertyChanged(nameof(HistPress));
        OnPropertyChanged(nameof(HistVolume));
        OnPropertyChanged(nameof(HistFlow));
        RefreshCharts();
    }

    [RelayCommand]
    private void SetHistory(string index)
    {
        if (int.TryParse(index, out var i)) HistoryIndex = i;
    }

    public void RefreshCharts()
    {
        var sim = _m.Sim;
        var end = _m.ViewTime;
        var start = Math.Max(sim.EarliestTime, end - 120);
        HistoryStart = MainViewModel.ToDate(start);
        HistoryEnd = MainViewModel.ToDate(Math.Max(end, start + 10));
        var points = new List<TrendPoint>();
        Func<Frame, double>? pick = null;
        var color = Bp.Turquoise;

        if (_node != null)
        {
            var n = _node;
            var isVessel = n.Info.IsVessel;
            var q = Quantities[Math.Clamp(HistoryIndex, 0, 3)];
            HistoryTitle = q switch
            {
                "TEMP" => "TEMPERATURE · °C",
                "PRESS" => "PRESSURE · kPa",
                "VOLUME" => "VOLUME · m³",
                _ => "FLOW · m³/h",
            };
            color = q switch { "TEMP" => Bp.Amber, "PRESS" => Bp.Violet, "VOLUME" => Bp.Turquoise, _ => Bp.Utility };
            pick = q switch
            {
                "TEMP" => f => f.TryNode(n.Id, out var s) ? (isVessel ? s.Temp : s.TOut) : double.NaN,
                "PRESS" => f => f.TryNode(n.Id, out var s) ? s.Pressure : double.NaN,
                "VOLUME" => f => f.TryNode(n.Id, out var s) ? s.Volume : double.NaN,
                _ => f => f.TryNode(n.Id, out var s) ? s.QOut : double.NaN,
            };
            foreach (var row in Measures) row.Spark = Spark(f => f.TryNode(n.Id, out var s) ? NodeValue(row.Key, s, n) : double.NaN, end);
        }
        else if (_pipe != null)
        {
            var p = _pipe;
            var q = Math.Clamp(HistoryIndex, 0, 3);
            HistoryTitle = q == 0 ? "STREAM TEMPERATURE · °C" : "STREAM FLOW · m³/h";
            color = q == 0 ? Bp.Amber : Bp.Utility;
            pick = q == 0 ? f => f.TryPipe(p.Id, out var s) ? s.Temp : double.NaN : f => f.TryPipe(p.Id, out var s) ? s.Flow : double.NaN;
            foreach (var row in Measures) row.Spark = Spark(f => f.TryPipe(p.Id, out var s) ? PipeValue(row.Key, s) : double.NaN, end);
            if (_m.View.TryPipe(p.Id, out var cur)) Composition = SlicesFor(cur);
        }
        else if (_inst != null)
        {
            var i = _inst;
            HistoryTitle = $"{i.Tag} · {Instrument.Unit(i.Kind)}";
            color = Bp.Violet;
            pick = f => f.TryInst(i.Id, out var s) ? s.Value : double.NaN;
            foreach (var row in Measures) row.Spark = Spark(pick, end);
            IsPlotted = _m.Analysis.Plots.Any(x => x.InstId == i.Id);
        }

        if (pick != null)
        {
            foreach (var f in sim.History)
            {
                if (f.Time < start - 1e-6 || f.Time > end + 1e-6) continue;
                points.Add(new TrendPoint(MainViewModel.ToDate(f.Time), pick(f)));
            }
            points.Add(new TrendPoint(MainViewModel.ToDate(end), pick(_m.View)));
        }
        HistoryBrush = Bp.Brush(color);
        History = points;
    }

    private IList<TrendPoint> Spark(Func<Frame, double> pick, double end)
    {
        var list = new List<TrendPoint>(64);
        foreach (var f in _m.Sim.History)
        {
            if (f.Time < end - 60 || f.Time > end + 1e-6) continue;
            var v = pick(f);
            list.Add(new TrendPoint(MainViewModel.ToDate(f.Time), double.IsNaN(v) ? 0 : v));
        }
        var cur = pick(_m.View);
        list.Add(new TrendPoint(MainViewModel.ToDate(end), double.IsNaN(cur) ? 0 : cur));
        if (list.Count < 2) list.Add(list[0]);
        return list;
    }

    public IList<Slice> SlicesFor(in PipeState ps)
    {
        var list = new List<Slice>();
        var mats = _m.Sheet.Materials;
        double sum = 0;
        for (var k = 0; k < Math.Min(6, mats.Length); k++) sum += Math.Max(0, ps.C[k]);
        if (sum <= 0) return list;
        for (var k = 0; k < Math.Min(6, mats.Length); k++)
        {
            var frac = Math.Max(0, ps.C[k]) / sum;
            if (frac >= 0.004) list.Add(new Slice(mats[k].Name, Math.Round(frac * 100, 1), Bp.Brush(mats[k].Color)));
        }
        return list;
    }

    // ------------------------------------------------------------------ parameters

    partial void OnMixingValueChanged(double value)
    {
        OnPropertyChanged(nameof(MixingText));
        if (_loading || _node == null) return;
        _node.Mixing = value / 100;
        Pending($"{_node.Tag} {(_node.Type == EqType.Pump ? "pump speed" : "agitator speed")} set to {value:0} %");
    }

    partial void OnHeatingValueChanged(double value)
    {
        OnPropertyChanged(nameof(HeatingText));
        if (_loading || _node == null) return;
        _node.Heating = value / 100;
        Pending($"{_node.Tag} {HeatingLabel.ToLowerInvariant()} set to {value:0} %");
    }

    partial void OnFeedValueChanged(double value)
    {
        OnPropertyChanged(nameof(FeedText));
        if (_loading || _node == null) return;
        _node.Feed = value / 100;
        Pending($"{_node.Tag} incoming flow set to {value:0} %");
    }

    partial void OnSetpointValueChanged(double value)
    {
        OnPropertyChanged(nameof(SetpointText));
        if (_loading || _node == null) return;
        _node.Setpoint = value;
        Pending($"{_node.Tag} outlet set-point {value:0} °C");
    }

    partial void OnOpeningValueChanged(double value)
    {
        OnPropertyChanged(nameof(OpeningText));
        if (_loading || _node == null) return;
        _node.Opening = value / 100;
        Pending($"{_node.Tag} opening set to {value:0} %");
    }

    partial void OnIsRunningChanged(bool value)
    {
        if (_loading || _node == null) return;
        _node.Active = value;
        FlushPending(true);
        _m.Sim.Log(value ? $"{_node.Tag} started" : $"{_node.Tag} stopped by operator", _node.Tag, value ? EventKind.Edit : EventKind.Warning);
    }

    private void Pending(string text)
    {
        if (_pendingText != null && _node != null && _pendingTag != _node.Tag) FlushPending(true);
        _pendingText = text;
        _pendingTag = _node?.Tag ?? "";
        _pendingAt = _m.Clock;
    }

    private void FlushPending(bool force = false)
    {
        if (_pendingText == null) return;
        if (!force && _m.Clock - _pendingAt < 0.9) return;
        _m.Sim.Log(_pendingText, _pendingTag, EventKind.Edit);
        _pendingText = null;
    }

    [RelayCommand]
    private void AddPlot()
    {
        if (_inst == null) return;
        _m.Analysis.AddPlot(_inst.Id);
        IsPlotted = true;
        _m.Workspace = Workspace.Analysis;
    }
}
