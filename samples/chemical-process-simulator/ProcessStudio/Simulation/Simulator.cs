using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ProcessStudio.Model;

namespace ProcessStudio.Simulation;

/// <summary>
/// An abstract, illustrative process model. Flows follow levels, temperatures and compositions mix by volume,
/// and simple rules stand in for heating, separation and filtration. Nothing here is a real chemical or engineering calculation.
/// Time is measured in process minutes; one real second at 1x speed is one process minute.
/// </summary>
public sealed class Simulator
{
    public const double Ambient = 18;
    public const int MaxHistory = 1440;
    private const double SubStep = 0.1;

    public Flowsheet Sheet { get; }
    public double Time { get; private set; }
    public double StartTime { get; private set; }
    public Frame Live { get; private set; } = null!;
    public List<Frame> History { get; } = new();
    public List<SimEvent> Events { get; } = new();
    public List<Chain> Chains { get; } = new();
    public Scenario Scenario { get; private set; } = Scenario.Normal;
    public double ScenarioStart { get; private set; }
    public string ScenarioDetail { get; private set; } = "";
    public double DispatchedTotal { get; private set; }

    public event Action<SimEvent>? EventRaised;

    private Topology _topo = new();
    private int[] _pipeFrom = Array.Empty<int>();
    private int[] _pipeTo = Array.Empty<int>();
    private List<int>[] _outPipes = Array.Empty<List<int>>();
    private EqInfo[] _info = Array.Empty<EqInfo>();
    private Node[] _nodes = Array.Empty<Node>();
    private Instrument[] _insts = Array.Empty<Instrument>();
    private double[] _inQ = Array.Empty<double>();
    private double[] _inTq = Array.Empty<double>();
    private double[][] _inCq = Array.Empty<double[]>();
    private readonly Dictionary<int, NodeState> _graveyard = new();
    private readonly Dictionary<int, int> _alarmFlags = new();
    private readonly Frame?[] _scratch = new Frame?[4];
    private int _inactivePumpId = -1;
    private int _idleAgitatorId = -1;
    private bool _replaying;

    public Simulator(Flowsheet sheet)
    {
        Sheet = sheet;
        Rebuild();
    }

    private int MatCount => Sheet.Materials.Length;

    // ------------------------------------------------------------------ topology

    /// <summary>Rebuilds arrays after the layout changes, keeping the state of equipment that still exists.</summary>
    public void Rebuild()
    {
        var old = Live;
        var topo = new Topology
        {
            NodeIds = Sheet.Nodes.Select(n => n.Id).ToArray(),
            PipeIds = Sheet.Pipes.Select(p => p.Id).ToArray(),
            InstIds = Sheet.Instruments.Select(i => i.Id).ToArray(),
        };
        for (var i = 0; i < topo.NodeIds.Length; i++) topo.NodeIdx[topo.NodeIds[i]] = i;
        for (var i = 0; i < topo.PipeIds.Length; i++) topo.PipeIdx[topo.PipeIds[i]] = i;
        for (var i = 0; i < topo.InstIds.Length; i++) topo.InstIdx[topo.InstIds[i]] = i;

        var nodes = new NodeState[topo.NodeIds.Length];
        var pipes = new PipeState[topo.PipeIds.Length];
        var insts = new InstState[topo.InstIds.Length];
        _nodes = Sheet.Nodes.ToArray();
        _insts = Sheet.Instruments.ToArray();
        _info = _nodes.Select(n => n.Info).ToArray();

        if (old != null)
        {
            for (var i = 0; i < old.Nodes.Length; i++)
            {
                if (!topo.NodeIdx.ContainsKey(old.Nodes[i].Id)) _graveyard[old.Nodes[i].Id] = old.Nodes[i];
            }
        }

        for (var i = 0; i < nodes.Length; i++)
        {
            var n = _nodes[i];
            if (old != null && old.TryNode(n.Id, out var s)) nodes[i] = s;
            else if (_graveyard.TryGetValue(n.Id, out var g)) nodes[i] = g;
            else nodes[i] = InitialState(n);
        }
        for (var i = 0; i < pipes.Length; i++)
        {
            var id = topo.PipeIds[i];
            if (old != null && old.TryPipe(id, out var s)) pipes[i] = s;
            else pipes[i] = new PipeState { Id = id, Temp = Ambient, TempEnd = Ambient };
        }
        for (var i = 0; i < insts.Length; i++)
        {
            var id = topo.InstIds[i];
            if (old != null && old.TryInst(id, out var s)) insts[i] = s;
            else insts[i] = new InstState { Id = id, Value = double.NaN };
        }

        _topo = topo;
        Live = new Frame { Time = Time, Topo = topo, Nodes = nodes, Pipes = pipes, Insts = insts };
        Array.Clear(_scratch);

        _pipeFrom = new int[pipes.Length];
        _pipeTo = new int[pipes.Length];
        _outPipes = new List<int>[nodes.Length];
        for (var i = 0; i < nodes.Length; i++) _outPipes[i] = new List<int>();
        for (var i = 0; i < pipes.Length; i++)
        {
            var p = Sheet.Pipes[i];
            _pipeFrom[i] = topo.NodeIdx.TryGetValue(p.From, out var a) ? a : -1;
            _pipeTo[i] = topo.NodeIdx.TryGetValue(p.To, out var b) ? b : -1;
            if (_pipeFrom[i] >= 0) _outPipes[_pipeFrom[i]].Add(i);
        }

        _inQ = new double[nodes.Length];
        _inTq = new double[nodes.Length];
        _inCq = new double[nodes.Length][];
        for (var i = 0; i < nodes.Length; i++) _inCq[i] = new double[6];

        BuildChains();
    }

    private NodeState InitialState(Node n)
    {
        var info = n.Info;
        var s = new NodeState
        {
            Id = n.Id, Temp = n.InitialTemp, TempTop = n.InitialTemp, TempBottom = n.InitialTemp, TIn = n.InitialTemp,
            TOut = n.InitialTemp, Pressure = 101.3, Active = n.Active ? 1 : 0, Mixing = n.Mixing, Heating = n.Heating,
            Opening = n.Opening, Level = info.IsVessel ? n.InitialLevel : 0,
        };
        s.Volume = s.Level * info.Capacity;
        if (n.Type == EqType.Feed && n.FeedComp.Length > 0)
        {
            for (var k = 0; k < Math.Min(6, n.FeedComp.Length); k++) s.C[k] = n.FeedComp[k];
        }
        else
        {
            s.C[0] = 1;
        }
        Colour(ref s.C, out s.R, out s.G, out s.B);
        return s;
    }

    private void BuildChains()
    {
        Chains.Clear();
        for (var v = 0; v < _nodes.Length; v++)
        {
            if (!_info[v].IsVessel) continue;
            foreach (var pi in _outPipes[v])
            {
                var ch = new Chain { FromNode = _nodes[v].Id, FromPort = Sheet.Pipes[pi].FromPort };
                ch.Pipes.Add(Sheet.Pipes[pi].Id);
                var n = _pipeTo[pi];
                var guard = 0;
                while (n >= 0 && !_info[n].IsVessel && guard++ < 16)
                {
                    ch.Through.Add(_nodes[n].Id);
                    var next = _outPipes[n].Count > 0 ? _outPipes[n][0] : -1;
                    if (next < 0)
                    {
                        n = -1;
                        break;
                    }
                    ch.Pipes.Add(Sheet.Pipes[next].Id);
                    n = _pipeTo[next];
                }
                ch.ToNode = n >= 0 && _info[n].IsVessel ? _nodes[n].Id : -1;
                Chains.Add(ch);
            }
        }
    }

    // ------------------------------------------------------------------ session

    /// <summary>Builds a few hours of synthetic history, following the process's scripted perturbations.</summary>
    public void Warmup(double from, double to)
    {
        Time = from;
        StartTime = from;
        Live.Time = from;
        History.Clear();
        Events.Clear();
        _replaying = true;
        Log("Session started, all equipment on line", "", EventKind.Info);
        var script = Sheet.HistoryScript.OrderBy(s => s.Minute).ToList();
        var si = 0;
        Record();
        while (Time < to - 1e-9)
        {
            while (si < script.Count && script[si].Minute <= Time + 1e-9)
            {
                ApplyScript(script[si].Action, script[si].Target);
                si++;
            }
            Advance(Math.Min(1, to - Time));
        }
        _replaying = false;
    }

    private void ApplyScript(string action, string target)
    {
        var parts = target.Split(':');
        var tag = parts[0];
        var val = parts.Length > 1 ? double.Parse(parts[1], CultureInfo.InvariantCulture) : 0;
        var node = Sheet.FindByTag(tag);
        var inst = Sheet.Instruments.FirstOrDefault(i => i.Tag == tag);
        switch (action)
        {
            case "feed" when node != null:
                node.Feed = val;
                Log($"Incoming flow at {tag} set to {val:P0}", tag, EventKind.Info);
                break;
            case "mix" when node != null:
                node.Mixing = val;
                Log($"Mixing intensity at {tag} set to {val:P0}", tag, EventKind.Info);
                break;
            case "heat" when node != null:
                node.Heating = val;
                Log($"Heating intensity at {tag} set to {val:P0}", tag, EventKind.Info);
                break;
            case "stop" when node != null:
                node.Active = false;
                Log($"{tag} stopped for inspection", tag, EventKind.Warning);
                break;
            case "start" when node != null:
                node.Active = true;
                Log($"{tag} returned to service", tag, EventKind.Info);
                break;
            case "lose" when inst != null:
                inst.ForcedLost = true;
                break;
            case "restore" when inst != null:
                inst.ForcedLost = false;
                break;
        }
    }

    public void SetScenario(Scenario sc)
    {
        if (sc == Scenario) return;
        Scenario = sc;
        ScenarioStart = Time;
        _inactivePumpId = -1;
        _idleAgitatorId = -1;
        switch (sc)
        {
            case Scenario.Normal:
                ScenarioDetail = "All equipment follows its own parameters.";
                Log("Scenario: normal operation", "", EventKind.Scenario);
                break;
            case Scenario.FlowChange:
                ScenarioDetail = "Incoming material flow swings slowly between about 45 % and 155 % of each supply setting.";
                Log("Scenario: changing material flow", "", EventKind.Scenario);
                break;
            case Scenario.Inactivity:
            {
                var pump = MainPump();
                _inactivePumpId = pump >= 0 ? _nodes[pump].Id : -1;
                var agit = Enumerable.Range(0, _nodes.Length)
                    .Where(i => _info[i].HasMixing && _info[i].IsVessel && _nodes[i].Active)
                    .OrderByDescending(i => Live.Nodes[i].QIn).FirstOrDefault(-1);
                _idleAgitatorId = agit >= 0 ? _nodes[agit].Id : -1;
                var names = new List<string>();
                if (pump >= 0) names.Add(_nodes[pump].Tag);
                if (agit >= 0) names.Add(_nodes[agit].Tag + " agitator");
                ScenarioDetail = names.Count > 0 ? $"{string.Join(" and ", names)} stop. Upstream vessels fill and downstream flows fade." : "No equipment to stop.";
                Log("Scenario: equipment inactivity", "", EventKind.Scenario);
                if (pump >= 0) Log($"{_nodes[pump].Tag} inactive (scenario)", _nodes[pump].Tag, EventKind.Fault);
                if (agit >= 0) Log($"{_nodes[agit].Tag} agitator idle (scenario)", _nodes[agit].Tag, EventKind.Warning);
                break;
            }
            case Scenario.TempFluctuation:
                ScenarioDetail = "Heating duties and supply temperatures oscillate, so temperatures swing through the process.";
                Log("Scenario: temperature fluctuations", "", EventKind.Scenario);
                break;
            case Scenario.SensorLoss:
                ScenarioDetail = "Instruments drop out one at a time for a few minutes. Their tags show signal lost and their plots show gaps.";
                Log("Scenario: sensor disconnection", "", EventKind.Scenario);
                break;
        }
    }

    private int MainPump()
    {
        var best = -1;
        double bestQ = -1;
        for (var i = 0; i < _nodes.Length; i++)
        {
            if (_nodes[i].Type != EqType.Pump || !_nodes[i].Active) continue;
            if (Live.Nodes[i].QOut > bestQ)
            {
                bestQ = Live.Nodes[i].QOut;
                best = i;
            }
        }
        return best;
    }

    public void Log(string text, string tag, EventKind kind)
    {
        var e = new SimEvent { Time = Time, Text = text, Tag = tag, Kind = kind };
        Events.Add(e);
        if (Events.Count > 600) Events.RemoveAt(0);
        if (!_replaying) EventRaised?.Invoke(e);
    }

    // ------------------------------------------------------------------ stepping

    public void Advance(double minutes)
    {
        while (minutes > 1e-9)
        {
            var dt = Math.Min(SubStep, minutes);
            var before = Math.Floor(Time + 1e-9);
            Step(dt);
            minutes -= dt;
            Time += dt;
            Live.Time = Time;
            if (Math.Floor(Time + 1e-9) > before) Record();
        }
    }

    private void Record()
    {
        History.Add(Live.Copy());
        if (History.Count > MaxHistory) History.RemoveAt(0);
    }

    private double ScenarioFeedFactor(int i)
    {
        if (Scenario != Scenario.FlowChange) return 1;
        var t = Time - ScenarioStart;
        return 1 + 0.55 * Math.Sin(2 * Math.PI * t / 24 + i * 0.7) * Math.Min(1, t / 3);
    }

    private double ScenarioHeatFactor(int i)
    {
        if (Scenario != Scenario.TempFluctuation) return 1;
        var t = Time - ScenarioStart;
        return Math.Max(0, 1 + 0.55 * Math.Sin(2 * Math.PI * t / 11 + i) + 0.25 * Math.Sin(2 * Math.PI * t / 4.3 + i * 2));
    }

    private double ScenarioFeedTemp(int i)
    {
        if (Scenario != Scenario.TempFluctuation) return 0;
        var t = Time - ScenarioStart;
        return 7 * Math.Sin(2 * Math.PI * t / 9 + i * 1.3);
    }

    private static double LevelFactor(double level)
    {
        var x = Math.Clamp((level - 0.08) / 0.8, 0, 1);
        return Math.Pow(x, 1.4);
    }

    private void Step(double dt)
    {
        var nodes = Live.Nodes;
        var pipes = Live.Pipes;
        var n = nodes.Length;
        var mats = Sheet.Materials;
        var mc = Math.Min(6, MatCount);

        // Effective parameters, after scenarios.
        for (var i = 0; i < n; i++)
        {
            var node = _nodes[i];
            ref var s = ref nodes[i];
            var active = node.Active && node.Id != _inactivePumpId;
            s.Active = active ? 1 : 0;
            s.Mixing = node.Id == _idleAgitatorId ? 0 : node.Mixing;
            s.Heating = Math.Clamp(node.Heating * ScenarioHeatFactor(i), 0, 1);
            s.Opening = node.Opening;
            s.QIn = 0;
            s.QOut = 0;
            _inQ[i] = 0;
            _inTq[i] = 0;
            Array.Clear(_inCq[i]);
        }
        for (var p = 0; p < pipes.Length; p++) pipes[p].Flow = 0;

        // Supply into feed tanks.
        for (var i = 0; i < n; i++)
        {
            ref var s = ref nodes[i];
            s.Supply = 0;
            if (_nodes[i].Type != EqType.Feed) continue;
            var want = _nodes[i].Feed * 16 * ScenarioFeedFactor(i);
            var room = Math.Clamp((0.985 - s.Level) / 0.03, 0, 1);
            s.Supply = Math.Max(0, want * room);
        }

        // Outflows, traced through pass-through equipment to the next vessel.
        var cTop = new Comp6();
        var cBottom = new Comp6();
        for (var v = 0; v < n; v++)
        {
            if (!_info[v].IsVessel) continue;
            ref var s = ref nodes[v];
            var outs = _outPipes[v];
            var node = _nodes[v];
            var info = _info[v];

            if (node.Type == EqType.Storage && outs.Count == 0)
            {
                // Batch dispatch from a final storage vessel.
                if (s.Dispatch <= 0 && s.Level > 0.9)
                {
                    s.Dispatch = 1;
                    Log($"{node.Tag} batch released for dispatch", node.Tag, EventKind.Info);
                }
                if (s.Dispatch > 0 && s.Level < 0.3)
                {
                    s.Dispatch = 0;
                    Log($"{node.Tag} dispatch complete", node.Tag, EventKind.Info);
                }
                if (s.Dispatch > 0)
                {
                    var q = 30 * s.Active;
                    s.QOut += q;
                    DispatchedTotal += q * dt / 60;
                }
                continue;
            }
            if (outs.Count == 0) continue;

            var qv = info.NominalFlow * LevelFactor(s.Level) * s.Active;
            if (s.Volume <= 0.001) qv = 0;

            foreach (var pi in outs)
            {
                var port = Sheet.Pipes[pi].FromPort;
                double w;
                Comp6 comp;
                var tOut = s.Temp;
                if (node.Type == EqType.Column)
                {
                    double top = 0;
                    for (var k = 0; k < mc; k++) top += s.C[k] * mats[k].Light;
                    top = Math.Clamp(top, 0.02, 0.98);
                    var topConnected = outs.Any(x => Sheet.Pipes[x].FromPort == "N2");
                    var bottomConnected = outs.Any(x => Sheet.Pipes[x].FromPort == "N3");
                    if (port == "N2")
                    {
                        w = bottomConnected ? top : 1;
                        for (var k = 0; k < 6; k++) cTop[k] = k < mc ? (float)(s.C[k] * mats[k].Light) : 0;
                        Normalize(ref cTop);
                        comp = cTop;
                        tOut = s.TempTop;
                    }
                    else
                    {
                        w = topConnected ? 1 - top : 1;
                        for (var k = 0; k < 6; k++) cBottom[k] = k < mc ? (float)(s.C[k] * (1 - mats[k].Light)) : 0;
                        Normalize(ref cBottom);
                        comp = cBottom;
                        tOut = s.TempBottom;
                    }
                }
                else if (node.Type == EqType.Filter)
                {
                    var wasteConnected = outs.Any(x => Sheet.Pipes[x].FromPort == "N3");
                    var wasteW = s.Backwash ? 0.75 : 0.025;
                    if (port == "N3")
                    {
                        w = wasteW;
                        for (var k = 0; k < 6; k++) cBottom[k] = k < mc ? (float)(s.C[k] * (mats[k].Solid * 0.85 + 0.06) + (s.Backwash ? s.C[k] * mats[k].Solid * 2 : 0)) : 0;
                        Normalize(ref cBottom);
                        comp = cBottom;
                    }
                    else
                    {
                        w = wasteConnected ? 1 - wasteW : 1;
                        for (var k = 0; k < 6; k++) cTop[k] = k < mc ? (float)(s.C[k] * (1 - mats[k].Solid * 0.85)) : 0;
                        Normalize(ref cTop);
                        comp = cTop;
                    }
                }
                else
                {
                    w = 1.0 / outs.Count;
                    comp = s.C;
                }

                TraceChain(v, pi, qv * w, tOut, comp, dt);
            }
        }

        // Integrate vessels.
        var colour = new Comp6();
        for (var i = 0; i < n; i++)
        {
            ref var s = ref nodes[i];
            var node = _nodes[i];
            var info = _info[i];
            if (info.IsVessel)
            {
                s.QIn = _inQ[i] + s.Supply;
                var vin = s.QIn * dt / 60;
                var vout = s.QOut * dt / 60;
                var v0 = Math.Max(0, s.Volume);
                if (v0 + vin > 0.005)
                {
                    var inT = _inTq[i];
                    var supplyT = node.FeedTemp + ScenarioFeedTemp(i);
                    var tq = inT * dt / 60 + s.Supply * dt / 60 * supplyT;
                    s.Temp = (s.Temp * v0 + tq) / (v0 + vin);
                    for (var k = 0; k < 6; k++)
                    {
                        var add = _inCq[i][k] * dt / 60;
                        if (node.Type == EqType.Feed && k < node.FeedComp.Length) add += s.Supply * dt / 60 * node.FeedComp[k];
                        colour[k] = (float)((s.C[k] * v0 + add) / (v0 + vin));
                    }
                    Normalize(ref colour);
                    s.C = colour;
                }
                s.Volume = Math.Clamp(v0 + vin - vout, 0, info.Capacity);
                s.Level = s.Volume / info.Capacity;

                var heat = s.Heating * (96 - s.Temp) * 0.05;
                var loss = (Ambient - s.Temp) * 0.006 * (1 + 0.8 * (1 - s.Level));
                var shear = info.HasMixing ? 0.04 * s.Mixing * s.Active : 0;
                var exo = node.Type == EqType.Reactor && s.Active > 0 && Components(ref s.C) >= 2 ? 0.16 * s.Mixing : 0;
                s.Temp += (heat + loss + shear + exo) * dt;
                if (s.Volume < 0.01) s.Temp += (Ambient - s.Temp) * 0.1 * dt;

                var strat = 1 - Math.Min(1, s.Mixing * 1.2);
                s.TempBottom = s.Temp + s.Heating * 8 * (0.35 + strat) + (node.Type == EqType.Column ? 3 : 0);
                s.TempTop = s.Temp - strat * 2.5 - (node.Type == EqType.Column ? 7 : 0) - s.Heating * 2;

                var extra = node.Type switch
                {
                    EqType.Reactor => 16 + s.Mixing * 12,
                    EqType.Column => 5 + s.Heating * 24,
                    EqType.Filter => 22 + s.Cake * 165 + s.QOut * 1.2,
                    _ => 0,
                };
                s.Pressure = 101.3 + 24 * s.Level + Math.Max(0, s.Temp - 55) * 1.6 + extra;

                if (node.Type == EqType.Filter)
                {
                    double solids = 0;
                    for (var k = 0; k < mc; k++) solids += s.C[k] * mats[k].Solid;
                    if (!s.Backwash)
                    {
                        s.Cake += solids * s.QOut * dt * 0.0042 + 0.0006 * dt * s.Active;
                        if (s.Cake >= 1)
                        {
                            s.Backwash = true;
                            var wasteConnected = _outPipes[i].Any(x => Sheet.Pipes[x].FromPort == "N3");
                            Log(wasteConnected ? $"{node.Tag} backwash started" : $"{node.Tag} cartridge change started", node.Tag, EventKind.Info);
                        }
                    }
                    else
                    {
                        s.Cake -= dt / 5.5;
                        if (s.Cake <= 0)
                        {
                            s.Cake = 0;
                            s.Backwash = false;
                            Log($"{node.Tag} back in filtration", node.Tag, EventKind.Info);
                        }
                    }
                }
            }
            else
            {
                if (node.Type == EqType.Pump && s.QOut <= 0.001)
                {
                    s.Pressure = 101.3 + s.Active * (80 + 260 * s.Mixing) * 1.08;
                }
            }

            var spin = info.Type switch
            {
                EqType.Pump => s.Active * (2.5 + 11 * s.Mixing) * (s.QOut > 0.05 ? 1 : 0.7),
                _ => info.HasMixing ? s.Active * (0.35 + 5.2 * s.Mixing) : 0.6,
            };
            s.Phase += spin * dt;
            s.Phase2 += (0.25 + 1.5 * s.Heating + 0.7 * s.Mixing * s.Active + s.QIn * 0.02) * dt;
            Colour(ref s.C, out s.R, out s.G, out s.B);
        }

        for (var p = 0; p < pipes.Length; p++) pipes[p].Phase += pipes[p].Flow * 0.55 * dt;

        // Instruments.
        for (var k = 0; k < _insts.Length; k++)
        {
            var inst = _insts[k];
            ref var st = ref Live.Insts[k];
            var lost = inst.ForcedLost || (Scenario == Scenario.SensorLoss && SensorLostByScenario(k));
            if (lost != st.Lost && !(double.IsNaN(st.Value) && lost))
            {
                Log(lost ? $"{inst.Tag} signal lost" : $"{inst.Tag} signal restored", inst.Tag, lost ? EventKind.Fault : EventKind.Info);
            }
            st.Lost = lost;
            if (!_topo.NodeIdx.TryGetValue(inst.NodeId, out var ni))
            {
                st.Value = double.NaN;
                continue;
            }
            ref var s = ref nodes[ni];
            var t = Time + inst.Id * 3.1;
            var noise = Math.Sin(t * 1.7) * 0.6 + Math.Sin(t * 4.3 + inst.Id) * 0.4;
            var value = inst.Kind switch
            {
                InstKind.TT => (_info[ni].IsVessel ? s.Temp : s.TOut) + noise * 0.15,
                InstKind.PT => s.Pressure + noise * 0.6,
                InstKind.LT => s.Volume + noise * 0.015,
                _ => Math.Max(0, (_info[ni].IsVessel ? s.QOut : s.QOut) + noise * 0.1),
            };
            st.Value = lost ? double.NaN : value;
        }

        CheckAlarms();
    }

    private bool SensorLostByScenario(int k)
    {
        if (_insts.Length == 0) return false;
        var t = Time - ScenarioStart;
        var slot = (int)Math.Floor(t / 7);
        var within = t - slot * 7;
        var idx = (slot * 5 + 3) % _insts.Length;
        return k == idx && within < 5;
    }

    private void TraceChain(int v, int firstPipe, double q, double t, Comp6 comp, double dt)
    {
        var nodes = Live.Nodes;
        var pipes = Live.Pipes;
        Span<int> chainPipes = stackalloc int[18];
        Span<int> chainNodes = stackalloc int[18];
        var np = 0;
        var nn = 0;
        chainPipes[np++] = firstPipe;
        var cur = _pipeTo[firstPipe];
        double factor = 1;
        var guard = 0;
        while (cur >= 0 && !_info[cur].IsVessel && guard++ < 16)
        {
            ref var s = ref nodes[cur];
            var f = _nodes[cur].Type switch
            {
                EqType.Pump => s.Active > 0 ? 0.35 + 0.9 * s.Mixing : 0,
                EqType.Valve => s.Opening * s.Active,
                _ => 1,
            };
            factor *= f;
            chainNodes[nn++] = cur;
            var next = _outPipes[cur].Count > 0 ? _outPipes[cur][0] : -1;
            if (next < 0 || np >= chainPipes.Length)
            {
                cur = -1;
                break;
            }
            chainPipes[np++] = next;
            cur = _pipeTo[next];
        }
        if (cur < 0 || !_info[cur].IsVessel) factor = 0;
        else if (nodes[cur].Level > 0.96) factor *= Math.Clamp((0.995 - nodes[cur].Level) / 0.035, 0, 1);

        var qf = q * factor;
        ref var src = ref nodes[v];
        src.QOut += qf;

        var temp = t;
        float r, g, b;
        Colour(ref comp, out r, out g, out b);
        for (var i = 0; i < np; i++)
        {
            ref var ps = ref pipes[chainPipes[i]];
            ps.Flow = qf;
            ps.Temp = temp;
            ps.C = comp;
            ps.R = r;
            ps.G = g;
            ps.B = b;
            if (i < nn)
            {
                var ni = chainNodes[i];
                ref var s = ref nodes[ni];
                var node = _nodes[ni];
                s.TIn = temp;
                s.QIn = qf;
                s.QOut = qf;
                s.C = comp;
                var outT = temp;
                if (node.Type == EqType.Exchanger)
                {
                    var eff = s.Active > 0 ? 0.25 + 0.7 * s.Heating : 0;
                    outT = temp + (node.Setpoint - temp) * eff;
                    s.Pressure = src.Pressure + 40 - qf * 1.5;
                    s.Temp = (temp + outT) / 2;
                    s.TempTop = outT;
                    s.TempBottom = temp;
                }
                else if (node.Type == EqType.Pump)
                {
                    outT = temp + 0.15 * s.Active;
                    s.Pressure = 101.3 + s.Active * (80 + 260 * s.Mixing) * (1 - 0.006 * qf);
                    s.Temp = outT;
                    s.TempTop = s.TempBottom = outT;
                }
                else
                {
                    s.Pressure = Math.Max(101.3, src.Pressure + 30 * s.Opening);
                    s.Temp = outT;
                    s.TempTop = s.TempBottom = outT;
                }
                s.TOut = outT;
                ps.TempEnd = temp - (temp - Ambient) * 0.01;
                temp = outT;
            }
            else
            {
                ps.TempEnd = temp - (temp - Ambient) * 0.015;
            }
        }

        if (cur >= 0 && _info[cur].IsVessel && qf > 0)
        {
            _inQ[cur] += qf;
            _inTq[cur] += qf * temp;
            for (var k = 0; k < 6; k++) _inCq[cur][k] += qf * comp[k];
        }
    }

    private void CheckAlarms()
    {
        for (var i = 0; i < _nodes.Length; i++)
        {
            if (!_info[i].IsVessel) continue;
            ref var s = ref Live.Nodes[i];
            var node = _nodes[i];
            _alarmFlags.TryGetValue(node.Id, out var flags);
            var high = (flags & 1) != 0;
            var low = (flags & 2) != 0;
            var hot = (flags & 4) != 0;
            if (!high && s.Level > 0.94)
            {
                high = true;
                Log($"{node.Tag} high level {s.Level:P0}", node.Tag, EventKind.Warning);
            }
            else if (high && s.Level < 0.88) high = false;
            if (!low && s.Level < 0.05 && _outPipes[i].Count > 0)
            {
                low = true;
                Log($"{node.Tag} low level", node.Tag, EventKind.Warning);
            }
            else if (low && s.Level > 0.1) low = false;
            if (!hot && s.Temp > 90)
            {
                hot = true;
                Log($"{node.Tag} high temperature {s.Temp:0} °C", node.Tag, EventKind.Warning);
            }
            else if (hot && s.Temp < 86) hot = false;
            _alarmFlags[node.Id] = (high ? 1 : 0) | (low ? 2 : 0) | (hot ? 4 : 0);
        }
    }

    // ------------------------------------------------------------------ helpers

    private static void Normalize(ref Comp6 c)
    {
        double sum = 0;
        for (var k = 0; k < 6; k++) sum += c[k];
        if (sum <= 1e-9)
        {
            c[0] = 1;
            return;
        }
        for (var k = 0; k < 6; k++) c[k] = (float)(c[k] / sum);
    }

    private static int Components(ref Comp6 c)
    {
        var count = 0;
        for (var k = 0; k < 6; k++)
        {
            if (c[k] > 0.04) count++;
        }
        return count;
    }

    public void Colour(ref Comp6 c, out float r, out float g, out float b)
    {
        double rr = 0, gg = 0, bb = 0, sum = 0;
        var mats = Sheet.Materials;
        for (var k = 0; k < Math.Min(6, mats.Length); k++)
        {
            var w = c[k];
            if (w <= 0) continue;
            var col = mats[k].Color;
            rr += w * col.R * col.R;
            gg += w * col.G * col.G;
            bb += w * col.B * col.B;
            sum += w;
        }
        if (sum <= 0)
        {
            r = g = b = 200;
            return;
        }
        r = (float)Math.Sqrt(rr / sum);
        g = (float)Math.Sqrt(gg / sum);
        b = (float)Math.Sqrt(bb / sum);
    }

    // ------------------------------------------------------------------ review

    public double EarliestTime => History.Count > 0 ? History[0].Time : Time;

    /// <summary>The state at any moment in the recorded history, interpolated between samples.
    /// Each slot owns its own scratch frame, so two moments can be held at once.</summary>
    public Frame GetFrame(double t, int slot = 0)
    {
        if (t >= Time - 1e-6 || History.Count == 0) return Live;
        if (t <= History[0].Time) return History[0];

        int lo = 0, hi = History.Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (History[mid].Time <= t) lo = mid;
            else hi = mid - 1;
        }
        var a = History[lo];
        var b = lo + 1 < History.Count ? History[lo + 1] : Live;
        if (a.Topo != b.Topo || b.Time - a.Time <= 1e-9) return a;
        var alpha = (t - a.Time) / (b.Time - a.Time);

        if (_scratch[slot] == null || _scratch[slot]!.Topo != a.Topo)
        {
            _scratch[slot] = new Frame
            {
                Topo = a.Topo, Nodes = new NodeState[a.Nodes.Length], Pipes = new PipeState[a.Pipes.Length],
                Insts = new InstState[a.Insts.Length],
            };
        }
        var f = _scratch[slot]!;
        f.Time = t;
        for (var i = 0; i < a.Nodes.Length; i++) f.Nodes[i] = Lerp(a.Nodes[i], b.Nodes[i], alpha);
        for (var i = 0; i < a.Pipes.Length; i++) f.Pipes[i] = Lerp(a.Pipes[i], b.Pipes[i], alpha);
        for (var i = 0; i < a.Insts.Length; i++)
        {
            var x = a.Insts[i];
            var y = b.Insts[i];
            f.Insts[i] = new InstState
            {
                Id = x.Id, Lost = alpha < 0.5 ? x.Lost : y.Lost,
                Value = double.IsNaN(x.Value) || double.IsNaN(y.Value) ? (alpha < 0.5 ? x.Value : y.Value) : x.Value + (y.Value - x.Value) * alpha,
            };
        }
        return f;
    }

    private static double L(double a, double b, double t) => a + (b - a) * t;

    private static NodeState Lerp(in NodeState a, in NodeState b, double t)
    {
        var s = a;
        s.Volume = L(a.Volume, b.Volume, t);
        s.Level = L(a.Level, b.Level, t);
        s.Temp = L(a.Temp, b.Temp, t);
        s.TempTop = L(a.TempTop, b.TempTop, t);
        s.TempBottom = L(a.TempBottom, b.TempBottom, t);
        s.Pressure = L(a.Pressure, b.Pressure, t);
        s.QIn = L(a.QIn, b.QIn, t);
        s.QOut = L(a.QOut, b.QOut, t);
        s.Supply = L(a.Supply, b.Supply, t);
        s.Phase = L(a.Phase, b.Phase, t);
        s.Phase2 = L(a.Phase2, b.Phase2, t);
        s.Cake = L(a.Cake, b.Cake, t);
        s.TIn = L(a.TIn, b.TIn, t);
        s.TOut = L(a.TOut, b.TOut, t);
        s.Mixing = L(a.Mixing, b.Mixing, t);
        s.Heating = L(a.Heating, b.Heating, t);
        s.R = (float)L(a.R, b.R, t);
        s.G = (float)L(a.G, b.G, t);
        s.B = (float)L(a.B, b.B, t);
        for (var k = 0; k < 6; k++) s.C[k] = (float)L(a.C[k], b.C[k], t);
        return s;
    }

    private static PipeState Lerp(in PipeState a, in PipeState b, double t)
    {
        var s = a;
        s.Flow = L(a.Flow, b.Flow, t);
        s.Temp = L(a.Temp, b.Temp, t);
        s.TempEnd = L(a.TempEnd, b.TempEnd, t);
        s.Phase = L(a.Phase, b.Phase, t);
        s.R = (float)L(a.R, b.R, t);
        s.G = (float)L(a.G, b.G, t);
        s.B = (float)L(a.B, b.B, t);
        for (var k = 0; k < 6; k++) s.C[k] = (float)L(a.C[k], b.C[k], t);
        return s;
    }

    public static string Clock(double minutes)
    {
        var m = (int)Math.Floor(minutes);
        var day = m / 1440;
        var hh = m % 1440 / 60;
        var mm = m % 60;
        return day > 0 ? $"D{day + 1} {hh:00}:{mm:00}" : $"{hh:00}:{mm:00}";
    }
}
