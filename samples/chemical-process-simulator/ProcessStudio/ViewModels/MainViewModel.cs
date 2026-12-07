using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProcessStudio.Model;
using ProcessStudio.Rendering;
using ProcessStudio.Simulation;

namespace ProcessStudio.ViewModels;

public enum Workspace { Flowsheet, Thermal, Analysis, Balance }

public sealed class Probe
{
    public int Number { get; init; }
    public Point At { get; set; }
}

/// <summary>The studio session: one process, its simulation clock, selection, editing and view settings.</summary>
public partial class MainViewModel : ViewModelBase
{
    public static readonly double[] Speeds = { 0.25, 0.5, 1, 2, 4, 8 };
    public static readonly int[] CompareOffsets = { 15, 30, 60, 120 };
    public static readonly DateTime Day0 = new(2026, 12, 7);

    private readonly Stack<LayoutSnapshot> _undo = new();
    private readonly Stack<LayoutSnapshot> _redo = new();
    private double _uiAccum;
    private double _slowAccum;
    private double _toastLeft;
    private int _probeCounter;

    public MainViewModel()
    {
        Inspector = new InspectorViewModel(this);
        Analysis = new AnalysisViewModel(this);
        Balance = new BalanceViewModel(this);
        LoadProcess(0);
    }

    public InspectorViewModel Inspector { get; }
    public AnalysisViewModel Analysis { get; }
    public BalanceViewModel Balance { get; }

    public Flowsheet Sheet { get; private set; } = null!;
    public Simulator Sim { get; private set; } = null!;
    public Frame View { get; private set; } = null!;
    public Frame? CompareView { get; private set; }
    public double ViewTime { get; private set; }
    public bool IsLive => ViewTime >= Sim.Time - 0.02;
    public double Clock { get; private set; }

    public string[] ProcessTitles => ProcessLibrary.Titles;
    public ObservableCollection<EventItem> Events { get; } = new();
    public List<Probe> Probes { get; } = new();
    public ThermalScale Thermal { get; } = new() { Min = 0, Max = 90 };

    public int SelectedNodeId { get; private set; } = -1;
    public int SelectedPipeId { get; private set; } = -1;
    public int SelectedInstId { get; private set; } = -1;
    public HashSet<int> PathPipes { get; } = new();
    public HashSet<int> PathNodes { get; } = new();
    public Chain? SelectedChain { get; private set; }
    public int InspectedNodeId { get; private set; } = -1;
    public Rect InspectionOrigin { get; set; }
    public double CompareSplit { get; set; } = 0.5;

    /// <summary>Raised after equipment, pipes or instruments are added, removed or moved.</summary>
    public event Action? TopologyChanged;

    /// <summary>Raised after another demonstration process is loaded.</summary>
    public event Action? ProcessChanged;

    /// <summary>Raised when the selection changes, with whether the view should fly to it.</summary>
    public event Action<bool>? SelectionChanged;

    [ObservableProperty] private int _processIndex = -1;
    [ObservableProperty] private Workspace _workspace = Workspace.Flowsheet;
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private bool _isLibraryOpen = true;
    [ObservableProperty] private bool _showLabels = true;
    [ObservableProperty] private bool _showInstruments = true;
    [ObservableProperty] private bool _showFlows = true;
    [ObservableProperty] private bool _showMeasurements = true;
    [ObservableProperty] private bool _showMinimap = true;
    [ObservableProperty] private bool _isPlaying = true;
    [ObservableProperty] private int _speedIndex = 2;
    [ObservableProperty] private bool _isTimelineExpanded;
    [ObservableProperty] private bool _isInspectorOpen = true;
    [ObservableProperty] private bool _isInspecting;
    [ObservableProperty] private bool _isComparing;
    [ObservableProperty] private int _compareOffsetIndex = 2;
    [ObservableProperty] private int _paletteIndex;
    [ObservableProperty] private bool _isFollowing;
    [ObservableProperty] private bool _canUndo;
    [ObservableProperty] private bool _canRedo;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private string _clockText = "";
    [ObservableProperty] private string _statusText = "LIVE";
    [ObservableProperty] private bool _isReviewing;
    [ObservableProperty] private string _speedText = "1×";
    [ObservableProperty] private string _drawingText = "";
    [ObservableProperty] private string _processDescription = "";
    [ObservableProperty] private string _sessionText = "";
    [ObservableProperty] private string? _toast;
    [ObservableProperty] private bool _isToastVisible;
    [ObservableProperty] private Scenario _scenario;
    [ObservableProperty] private string _scenarioDetail = "All equipment follows its own parameters.";
    [ObservableProperty] private string _zoomText = "100 %";
    [ObservableProperty] private string _lodText = "EQUIPMENT";
    [ObservableProperty] private string _compareText = "";
    [ObservableProperty] private string _probeHint = "Tap the drawing to place a probe";

    public double Speed => Speeds[Math.Clamp(SpeedIndex, 0, Speeds.Length - 1)];
    public double CompareMinutes => CompareOffsets[Math.Clamp(CompareOffsetIndex, 0, CompareOffsets.Length - 1)];
    public bool IsThermal => Workspace == Workspace.Thermal;
    public bool IsFlowsheet => Workspace == Workspace.Flowsheet;
    public bool ScNormal => Scenario == Scenario.Normal;
    public bool ScFlow => Scenario == Scenario.FlowChange;
    public bool ScIdle => Scenario == Scenario.Inactivity;
    public bool ScTemp => Scenario == Scenario.TempFluctuation;
    public bool ScSensor => Scenario == Scenario.SensorLoss;

    partial void OnScenarioChanged(Scenario value)
    {
        OnPropertyChanged(nameof(ScNormal));
        OnPropertyChanged(nameof(ScFlow));
        OnPropertyChanged(nameof(ScIdle));
        OnPropertyChanged(nameof(ScTemp));
        OnPropertyChanged(nameof(ScSensor));
    }
    public bool IsAnalysis => Workspace == Workspace.Analysis;
    public bool IsBalance => Workspace == Workspace.Balance;
    public bool HasSecondary => Workspace is Workspace.Analysis or Workspace.Balance;
    public string PaletteName => Bp.PaletteNames[PaletteIndex % Bp.PaletteNames.Length];
    public static DateTime ToDate(double minutes) => Day0.AddMinutes(minutes);

    // ------------------------------------------------------------------ process

    private bool _loadingProcess;

    partial void OnProcessIndexChanged(int value)
    {
        if (!_loadingProcess && value >= 0) LoadProcess(value);
    }

    private void LoadProcess(int index)
    {
        if (Sim != null) Sim.EventRaised -= OnSimEvent;
        Sheet = ProcessLibrary.Create(ProcessLibrary.Keys[index]);
        Router.RouteAll(Sheet);
        Sim = new Simulator(Sheet);
        Sim.Warmup(360, 540);
        Sim.EventRaised += OnSimEvent;
        ViewTime = Sim.Time;
        View = Sim.Live;
        CompareView = null;
        _undo.Clear();
        _redo.Clear();
        CanUndo = CanRedo = false;
        Probes.Clear();
        _probeCounter = 0;
        IsInspecting = false;
        IsFollowing = false;
        Scenario = Scenario.Normal;
        ScenarioDetail = Sim.ScenarioDetail.Length > 0 ? Sim.ScenarioDetail : "All equipment follows its own parameters.";
        OnPropertyChanged(nameof(Sheet));
        DrawingText = $"{Sheet.Drawing} · {Sheet.Title.ToUpperInvariant()}";
        ProcessDescription = Sheet.Description;
        Events.Clear();
        foreach (var e in Sim.Events) Events.Insert(0, ToItem(e));
        _loadingProcess = true;
        ProcessIndex = index;
        _loadingProcess = false;
        ClearSelectionCore();
        AutoScale();
        Analysis.ResetForProcess();
        Balance.ResetForProcess();
        RefreshTexts();
        Inspector.Load();
        ProcessChanged?.Invoke();
        SelectionChanged?.Invoke(false);
        Analysis.Refresh();
        Balance.Refresh(true);
    }

    private static EventItem ToItem(SimEvent e) => new(e.Time, Simulator.Clock(e.Time), e.Text, e.Tag, e.Kind);

    private void OnSimEvent(SimEvent e)
    {
        Events.Insert(0, ToItem(e));
        while (Events.Count > 400) Events.RemoveAt(Events.Count - 1);
        if (e.Kind is EventKind.Fault or EventKind.Warning or EventKind.Scenario) ShowToast($"{Simulator.Clock(e.Time)}  {e.Text}");
    }

    public void ShowToast(string text)
    {
        Toast = text;
        IsToastVisible = true;
        _toastLeft = 4.5;
    }

    // ------------------------------------------------------------------ clock

    /// <summary>Called once per rendered frame with real elapsed seconds.</summary>
    public void Tick(double seconds)
    {
        var dt = Math.Clamp(seconds, 0, 0.1);
        Clock += dt;
        if (IsPlaying)
        {
            var minutes = dt * Speed;
            if (IsLive)
            {
                Sim.Advance(minutes);
                ViewTime = Sim.Time;
            }
            else
            {
                ViewTime = Math.Min(Sim.Time, ViewTime + minutes);
            }
        }
        UpdateFrames();

        if (_toastLeft > 0)
        {
            _toastLeft -= dt;
            if (_toastLeft <= 0) IsToastVisible = false;
        }

        _uiAccum += dt;
        if (_uiAccum >= 0.2)
        {
            _uiAccum = 0;
            RefreshTexts();
            Inspector.RefreshLive();
        }
        _slowAccum += dt;
        if (_slowAccum >= 1)
        {
            _slowAccum = 0;
            Inspector.RefreshCharts();
            if (IsAnalysis) Analysis.Refresh();
            if (IsBalance) Balance.Refresh(false);
        }
    }

    private void UpdateFrames()
    {
        View = Sim.GetFrame(ViewTime, 0);
        CompareView = IsComparing ? Sim.GetFrame(Math.Max(Sim.EarliestTime, ViewTime - CompareMinutes), 1) : null;
    }

    private void RefreshTexts()
    {
        ClockText = Simulator.Clock(ViewTime);
        IsReviewing = !IsLive;
        StatusText = IsLive ? "LIVE" : $"REVIEW  −{Sim.Time - ViewTime:0} MIN";
        SpeedText = $"{Speed:0.##}×";
        SessionText = $"SESSION {Simulator.Clock(Sim.StartTime)} – {Simulator.Clock(Sim.Time)}";
        if (IsComparing)
        {
            var b = Math.Max(Sim.EarliestTime, ViewTime - CompareMinutes);
            CompareText = $"A  {Simulator.Clock(ViewTime)}    B  {Simulator.Clock(b)}";
        }
    }

    /// <summary>Moves the view to a moment in the recorded history; the live simulation waits.</summary>
    public void Scrub(double minutes)
    {
        ViewTime = Math.Clamp(minutes, Sim.EarliestTime, Sim.Time);
        UpdateFrames();
        RefreshTexts();
        Inspector.RefreshLive();
        Inspector.RefreshCharts();
        Inspector.UpdateCanAdjust();
    }

    [RelayCommand]
    private void TogglePlay() => IsPlaying = !IsPlaying;

    [RelayCommand]
    private void GoLive()
    {
        Scrub(Sim.Time);
        IsPlaying = true;
    }

    [RelayCommand]
    private void Faster() => SpeedIndex = Math.Min(Speeds.Length - 1, SpeedIndex + 1);

    [RelayCommand]
    private void Slower() => SpeedIndex = Math.Max(0, SpeedIndex - 1);

    [RelayCommand]
    private void StepBack() => Scrub(ViewTime - 5);

    [RelayCommand]
    private void StepForward() => Scrub(ViewTime + 5);

    [RelayCommand]
    private void ToggleTimeline() => IsTimelineExpanded = !IsTimelineExpanded;

    partial void OnSpeedIndexChanged(int value) => SpeedText = $"{Speed:0.##}×";

    [RelayCommand]
    private void ApplyScenario(string name)
    {
        var sc = Enum.TryParse<Scenario>(name, out var s) ? s : Scenario.Normal;
        if (!IsLive) Scrub(Sim.Time);
        Sim.SetScenario(sc);
        Scenario = sc;
        ScenarioDetail = Sim.ScenarioDetail;
        IsPlaying = true;
    }

    // ------------------------------------------------------------------ workspace and layers

    [RelayCommand]
    private void SetWorkspace(string name)
    {
        if (Enum.TryParse<Workspace>(name, out var w)) Workspace = w;
    }

    partial void OnWorkspaceChanged(Workspace value)
    {
        OnPropertyChanged(nameof(IsFlowsheet));
        OnPropertyChanged(nameof(IsThermal));
        OnPropertyChanged(nameof(IsAnalysis));
        OnPropertyChanged(nameof(IsBalance));
        OnPropertyChanged(nameof(HasSecondary));
        if (value != Workspace.Thermal) IsComparing = false;
        if (value == Workspace.Thermal) AutoScale();
        if (value == Workspace.Analysis) Analysis.Refresh();
        if (value == Workspace.Balance) Balance.Refresh(true);
    }

    partial void OnIsComparingChanged(bool value)
    {
        UpdateFrames();
        RefreshTexts();
    }

    public string CompareOffsetText => $"B = A − {CompareMinutes:0} MIN";

    [RelayCommand]
    private void ScrubTo(double minutes)
    {
        Scrub(minutes);
        if (!IsLive) IsPlaying = false;
    }

    partial void OnCompareOffsetIndexChanged(int value)
    {
        OnPropertyChanged(nameof(CompareOffsetText));
        UpdateFrames();
        RefreshTexts();
    }

    partial void OnPaletteIndexChanged(int value)
    {
        Thermal.Palette = value % Bp.PaletteNames.Length;
        OnPropertyChanged(nameof(PaletteName));
    }

    [RelayCommand]
    private void CyclePalette() => PaletteIndex = (PaletteIndex + 1) % Bp.PaletteNames.Length;

    [RelayCommand]
    private void ToggleCompare() => IsComparing = !IsComparing;

    [RelayCommand]
    private void CycleCompareOffset() => CompareOffsetIndex = (CompareOffsetIndex + 1) % CompareOffsets.Length;

    /// <summary>Fits the thermal legend to the temperatures currently on the sheet.</summary>
    [RelayCommand]
    public void AutoScale()
    {
        var lo = double.MaxValue;
        var hi = double.MinValue;
        foreach (var s in View.Nodes)
        {
            lo = Math.Min(lo, Math.Min(s.TempTop, Math.Min(s.TempBottom, s.TOut)));
            hi = Math.Max(hi, Math.Max(s.TempTop, Math.Max(s.TempBottom, s.TOut)));
        }
        if (lo > hi)
        {
            lo = 0;
            hi = 100;
        }
        lo = Math.Floor(Math.Min(lo, Simulator.Ambient - 2) / 5) * 5;
        hi = Math.Ceiling((hi + 3) / 5) * 5;
        if (hi - lo < 15) hi = lo + 15;
        Thermal.Min = lo;
        Thermal.Max = hi;
        ThermalVersion++;
    }

    /// <summary>Bumped whenever the legend range or palette changes, so the field is recoloured.</summary>
    public int ThermalVersion { get; set; }

    public Probe AddProbe(Point world)
    {
        if (Probes.Count >= 8) Probes.RemoveAt(0);
        var p = new Probe { Number = ++_probeCounter, At = world };
        Probes.Add(p);
        ProbeHint = $"{Probes.Count} probe{(Probes.Count == 1 ? "" : "s")} · drag to move, double-tap to remove";
        return p;
    }

    public void RemoveProbe(Probe p)
    {
        Probes.Remove(p);
        ProbeHint = Probes.Count == 0 ? "Tap the drawing to place a probe" : $"{Probes.Count} probe{(Probes.Count == 1 ? "" : "s")} · drag to move, double-tap to remove";
    }

    [RelayCommand]
    private void ClearProbes()
    {
        Probes.Clear();
        ProbeHint = "Tap the drawing to place a probe";
    }

    // ------------------------------------------------------------------ selection

    public void SelectNode(int id, bool fly = false)
    {
        ClearSelectionCore();
        SelectedNodeId = id;
        PathNodes.Add(id);
        FinishSelection(fly);
    }

    public void SelectPipe(int id, bool fly = false)
    {
        ClearSelectionCore();
        SelectedPipeId = id;
        var chain = Sim.Chains.FirstOrDefault(c => c.Pipes.Contains(id));
        SetPath(chain);
        if (chain == null) PathPipes.Add(id);
        FinishSelection(fly);
    }

    public void SelectChain(int chainIndex, bool fly = true)
    {
        if (chainIndex < 0 || chainIndex >= Sim.Chains.Count) return;
        var chain = Sim.Chains[chainIndex];
        ClearSelectionCore();
        SelectedPipeId = chain.Pipes.Count > 0 ? chain.Pipes[0] : -1;
        SetPath(chain);
        FinishSelection(fly);
    }

    public void SelectInstrument(int id, bool fly = false)
    {
        ClearSelectionCore();
        SelectedInstId = id;
        var inst = Sheet.FindInstrument(id);
        if (inst != null) PathNodes.Add(inst.NodeId);
        FinishSelection(fly);
    }

    private void SetPath(Chain? chain)
    {
        SelectedChain = chain;
        if (chain == null) return;
        foreach (var p in chain.Pipes) PathPipes.Add(p);
        foreach (var n in chain.Through) PathNodes.Add(n);
        PathNodes.Add(chain.FromNode);
        if (chain.ToNode >= 0) PathNodes.Add(chain.ToNode);
    }

    [RelayCommand]
    public void ClearSelection()
    {
        ClearSelectionCore();
        FinishSelection(false);
    }

    private void ClearSelectionCore()
    {
        SelectedNodeId = SelectedPipeId = SelectedInstId = -1;
        SelectedChain = null;
        PathPipes.Clear();
        PathNodes.Clear();
        IsFollowing = false;
    }

    private void FinishSelection(bool fly)
    {
        HasSelection = SelectedNodeId >= 0 || SelectedPipeId >= 0 || SelectedInstId >= 0;
        Inspector.Load();
        Balance.SyncSelection();
        SelectionChanged?.Invoke(fly);
    }

    [RelayCommand]
    private void ToggleFollow()
    {
        if (SelectedChain == null && SelectedPipeId < 0) return;
        IsFollowing = !IsFollowing;
    }

    [RelayCommand]
    private void ToggleInspector() => IsInspectorOpen = !IsInspectorOpen;

    // ------------------------------------------------------------------ inspection

    public void Inspect(int nodeId)
    {
        if (Sheet.FindNode(nodeId) == null) return;
        if (SelectedNodeId != nodeId) SelectNode(nodeId);
        InspectedNodeId = nodeId;
        IsInspecting = true;
    }

    [RelayCommand]
    private void InspectSelected()
    {
        if (SelectedNodeId >= 0) InspectRequested?.Invoke(SelectedNodeId);
    }

    /// <summary>Asks the canvas for the node's on-screen rectangle before the inspection opens.</summary>
    public event Action<int>? InspectRequested;

    [RelayCommand]
    private void CloseInspection() => IsInspecting = false;

    // ------------------------------------------------------------------ editing

    [RelayCommand]
    private void ToggleEditing() => IsEditing = !IsEditing;

    partial void OnIsEditingChanged(bool value)
    {
        if (value)
        {
            Workspace = Workspace.Flowsheet;
            IsLibraryOpen = true;
            ShowToast("Editing: drag from the library, drag equipment to move it, drag between ports to connect");
        }
    }

    [RelayCommand]
    private void ToggleLibrary() => IsLibraryOpen = !IsLibraryOpen;

    [RelayCommand]
    private void ToggleLayer(string name)
    {
        switch (name)
        {
            case "labels": ShowLabels = !ShowLabels; break;
            case "instruments": ShowInstruments = !ShowInstruments; break;
            case "flows": ShowFlows = !ShowFlows; break;
            case "measurements": ShowMeasurements = !ShowMeasurements; break;
            case "minimap": ShowMinimap = !ShowMinimap; break;
        }
    }

    // ------------------------------------------------------------------ process menu

    public IReadOnlyList<ProcessChoice> ProcessChoices { get; } = ProcessLibrary.Keys
        .Select((k, i) => (Sheet: ProcessLibrary.Create(k), Index: i))
        .Select(t => new ProcessChoice(t.Index, t.Sheet.Title, t.Sheet.Drawing, t.Sheet.Description, Bp.Brush(t.Sheet.Accent)))
        .ToList();

    [ObservableProperty] private bool _isProcessMenuOpen;

    [RelayCommand]
    private void ToggleProcessMenu() => IsProcessMenuOpen = !IsProcessMenuOpen;

    [RelayCommand]
    private void SelectProcess(ProcessChoice? choice)
    {
        IsProcessMenuOpen = false;
        if (choice != null && choice.Index != ProcessIndex) ProcessIndex = choice.Index;
    }

    /// <summary>Records the layout before a change so it can be undone.</summary>
    public void BeginEdit()
    {
        _undo.Push(Sheet.Snapshot());
        if (_undo.Count > 80)
        {
            var keep = _undo.Take(60).Reverse().ToList();
            _undo.Clear();
            foreach (var k in keep) _undo.Push(k);
        }
        _redo.Clear();
        CanUndo = true;
        CanRedo = false;
    }

    /// <summary>Discards the snapshot of a change that did not happen.</summary>
    public void CancelEdit()
    {
        if (_undo.Count > 0) _undo.Pop();
        CanUndo = _undo.Count > 0;
    }

    public void CommitEdit(string description, string tag = "")
    {
        Sim.Rebuild();
        UpdateFrames();
        Sim.Log(description, tag, EventKind.Edit);
        TopologyChanged?.Invoke();
        Analysis.SyncAfterEdit();
        Balance.Refresh(true);
    }

    [RelayCommand]
    private void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(Sheet.Snapshot());
        Sheet.Restore(_undo.Pop());
        AfterRestore("Undo");
    }

    [RelayCommand]
    private void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(Sheet.Snapshot());
        Sheet.Restore(_redo.Pop());
        AfterRestore("Redo");
    }

    private void AfterRestore(string what)
    {
        Router.RouteAll(Sheet);
        CanUndo = _undo.Count > 0;
        CanRedo = _redo.Count > 0;
        if (SelectedNodeId >= 0 && Sheet.FindNode(SelectedNodeId) == null) ClearSelection();
        else if (SelectedPipeId >= 0 && Sheet.FindPipe(SelectedPipeId) == null) ClearSelection();
        else if (SelectedInstId >= 0 && Sheet.FindInstrument(SelectedInstId) == null) ClearSelection();
        CommitEdit($"{what} layout change");
        if (HasSelection)
        {
            if (SelectedPipeId >= 0) SelectPipe(SelectedPipeId);
            else Inspector.Load();
        }
    }

    public Node AddNode(EqType type, Point world)
    {
        var info = EqCatalog.Get(type);
        BeginEdit();
        var n = new Node
        {
            Id = Sheet.NextId++, Type = type, Tag = Sheet.NextTag(info.Prefix), Name = info.Title, Stage = "Added",
            X = Snap(world.X - info.Width / 2.0), Y = Snap(world.Y - info.Height / 2.0),
            AnnDx = info.Width + 16, AnnDy = -58, InitialLevel = info.IsVessel ? 0.12 : 0, InitialTemp = Simulator.Ambient,
        };
        switch (type)
        {
            case EqType.Feed:
                n.Feed = 0.45;
                n.FeedComp = new float[Sheet.Materials.Length];
                n.FeedComp[0] = 1;
                n.FeedTemp = 16;
                n.InitialLevel = 0.4;
                break;
            case EqType.Mixer: n.Mixing = 0.55; break;
            case EqType.Reactor:
                n.Mixing = 0.5;
                n.Heating = 0.25;
                break;
            case EqType.Exchanger: n.Setpoint = 45; break;
            case EqType.Pump: n.Mixing = 0.6; break;
            case EqType.Valve: n.Opening = 0.8; break;
            case EqType.Storage: n.Mixing = 0; break;
        }
        Sheet.Nodes.Add(n);
        CommitEdit($"{n.Tag} {info.Title.ToLowerInvariant()} added", n.Tag);
        SelectNode(n.Id);
        return n;
    }

    public static double Snap(double v) => Math.Round(v / 10) * 10;

    /// <summary>Whether an outlet port can be piped to an inlet port.</summary>
    public string? CanConnect(Node from, PortDef fp, Node to, PortDef tp)
    {
        if (from.Id == to.Id) return "A port cannot connect to its own equipment";
        if (fp.IsOutlet == tp.IsOutlet) return fp.IsOutlet ? "Outlets connect to inlets" : "Inlets connect to outlets";
        if (!fp.IsOutlet)
        {
            (from, to) = (to, from);
            (fp, tp) = (tp, fp);
        }
        if (Sheet.PipeAt(from.Id, fp.Name) != null) return $"{from.Tag} {fp.Name} is already connected";
        if (Sheet.PipeAt(to.Id, tp.Name) != null) return $"{to.Tag} {tp.Name} is already connected";
        return null;
    }

    public Pipe? Connect(Node a, PortDef ap, Node b, PortDef bp)
    {
        // Allow the drag to start from either end.
        if (!ap.IsOutlet && bp.IsOutlet)
        {
            (a, b) = (b, a);
            (ap, bp) = (bp, ap);
        }
        if (CanConnect(a, ap, b, bp) != null) return null;
        BeginEdit();
        var number = Sheet.Pipes.Count + 101;
        while (Sheet.Pipes.Any(p => p.LineNo.EndsWith($"-{number}"))) number++;
        var code = Sheet.Key switch { "paint" => "PT", "emulsion" => "EM", "food" => "FD", _ => "PW" };
        var pipe = new Pipe { Id = Sheet.NextId++, From = a.Id, FromPort = ap.Name, To = b.Id, ToPort = bp.Name, LineNo = $"2\"-{code}-{number}" };
        Sheet.Pipes.Add(pipe);
        Router.RouteOne(Sheet, pipe);
        CommitEdit($"{pipe.LineNo} connected {a.Tag} {ap.Name} → {b.Tag} {bp.Name}", a.Tag);
        SelectPipe(pipe.Id);
        return pipe;
    }

    public Instrument? AddInstrument(InstKind kind, Node node, Point world)
    {
        BeginEdit();
        var used = Sheet.Instruments.Where(i => i.Kind == kind).Select(i => i.Tag).ToHashSet();
        var num = 601;
        while (used.Contains($"{kind}-{num}")) num++;
        var inst = new Instrument
        {
            Id = Sheet.NextId++, Kind = kind, NodeId = node.Id, Tag = $"{kind}-{num}",
            Dx = (int)Snap(world.X - node.X), Dy = (int)Snap(world.Y - node.Y),
        };
        Sheet.Instruments.Add(inst);
        CommitEdit($"{inst.Tag} {Instrument.Quantity(kind).ToLowerInvariant()} transmitter added on {node.Tag}", inst.Tag);
        SelectInstrument(inst.Id);
        return inst;
    }

    [RelayCommand]
    public void DeleteSelection()
    {
        if (!IsEditing) return;
        if (SelectedNodeId >= 0)
        {
            var n = Sheet.FindNode(SelectedNodeId);
            if (n == null) return;
            BeginEdit();
            Sheet.Nodes.Remove(n);
            Sheet.Pipes.RemoveAll(p => p.From == n.Id || p.To == n.Id);
            Sheet.Instruments.RemoveAll(i => i.NodeId == n.Id);
            ClearSelection();
            CommitEdit($"{n.Tag} removed", n.Tag);
        }
        else if (SelectedPipeId >= 0)
        {
            var p = Sheet.FindPipe(SelectedPipeId);
            if (p == null) return;
            BeginEdit();
            Sheet.Pipes.Remove(p);
            ClearSelection();
            CommitEdit($"{p.LineNo} disconnected");
        }
        else if (SelectedInstId >= 0)
        {
            var i = Sheet.FindInstrument(SelectedInstId);
            if (i == null) return;
            BeginEdit();
            Sheet.Instruments.Remove(i);
            ClearSelection();
            CommitEdit($"{i.Tag} removed", i.Tag);
        }
    }

    /// <summary>Updates the zoom readout shown in the toolbar.</summary>
    public void ReportZoom(double zoom, int lod)
    {
        var z = $"{zoom * 100:0} %";
        if (z != ZoomText) ZoomText = z;
        var l = lod switch { 0 => "PROCESS", 1 => "EQUIPMENT", _ => "DETAIL" };
        if (l != LodText) LodText = l;
    }
}
