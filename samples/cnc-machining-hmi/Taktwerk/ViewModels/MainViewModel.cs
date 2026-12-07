using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taktwerk.Controls;
using Taktwerk.Scene;
using Taktwerk.Sim;

namespace Taktwerk.ViewModels;

/// <summary>
/// Everything the operator panel shows. The machine itself lives in <see cref="Machine"/>; this
/// class turns its state into readouts once per display frame and routes the controls back to it.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    private const int HistoryPoints = 64;
    private const double HistorySpan = 120;

    private double _clock = -1, _midAt, _slowAt, _pendingSeek = -1, _repeatAt = -1;
    private bool _ready, _loading;

    public MainViewModel()
    {
        Modes = Choices(new[] { "MACHINING", "TOOLS", "ANALYSIS", "INSPECTION" }, null, c => SetMode(c.Key));
        Views = Choices(new[] { "PERSP", "ORTHO", "ISO", "TOP", "SIDE" }, null, c => ViewRequested?.Invoke(c.Key));
        Speeds = Choices(new[] { "1", "5", "20", "60", "200" }, new[] { "×1", "×5", "×20", "×60", "×200" }, c =>
        {
            Machine.Speed = double.Parse(c.Key, Geo.Inv);
            Select(Speeds!, c.Key);
            SpeedText = c.Label;
        });
        Looks = Choices(new[] { "-1", "0", "1", "2", "3" }, new[] { "AS PROGRAMMED", "ALUMINIUM", "BRASS", "TITANIUM", "STEEL" }, c =>
        {
            Scene.LookIndex = int.Parse(c.Key, Geo.Inv);
            Select(Looks!, c.Key);
        });
        PathModes = Choices(new[] { "0", "1", "2" }, new[] { "OFF", "ACTIVE OP", "ALL OPS" }, c =>
        {
            Scene.PathMode = int.Parse(c.Key, Geo.Inv);
            Select(PathModes!, c.Key);
        });
        InspectModes = Choices(new[] { "1", "2", "0" }, new[] { "DEVIATION", "SURFACE FINISH", "MATERIAL" }, c =>
        {
            Scene.InspectColour = int.Parse(c.Key, Geo.Inv);
            Select(InspectModes!, c.Key);
            IsDeviationMap = c.Key == "1";
            IsFinishMap = c.Key == "2";
        });
        Select(Modes, "MACHINING");
        Select(Views, "PERSP");
        Select(Speeds, "5");
        Select(Looks, "-1");
        Select(PathModes, "1");
        Select(InspectModes, "1");

        foreach (var t in ToolLibrary.All) Tools.Add(new ToolItem(t, item => SelectedToolNumber = item.Def.Number));
        SelectedTool = Tools[^1];
        SelectedTool.IsSelected = true;

        Machine.Event += OnMachineEvent;
        CursorLink.Shared.Attach(Machine);
        CursorLink.Shared.Dragged += t => CursorTime = t;
    }

    public Machine Machine { get; } = new();
    public SceneOptions Scene { get; } = new();

    /// <summary>Asks the workspace to move its camera to a named view.</summary>
    public event Action<string>? ViewRequested;

    public ObservableCollection<Choice> Modes { get; }
    public ObservableCollection<Choice> Views { get; }
    public ObservableCollection<Choice> Speeds { get; }
    public ObservableCollection<Choice> Looks { get; }
    public ObservableCollection<Choice> PathModes { get; }
    public ObservableCollection<Choice> InspectModes { get; }
    public ObservableCollection<OpItem> Sections { get; } = new();
    public ObservableCollection<ToolItem> Tools { get; } = new();
    public ObservableCollection<FeatureItem> Features { get; } = new();
    public ObservableCollection<AnomalyItem> Anomalies { get; } = new();
    public ObservableCollection<ProjectItem> Projects { get; } = new();
    public ObservableCollection<EventItem> Toasts { get; } = new();
    public ObservableCollection<EventItem> EventLog { get; } = new();

    private static ObservableCollection<Choice> Choices(string[] keys, string[]? labels, Action<Choice> pick)
    {
        var list = new ObservableCollection<Choice>();
        for (int i = 0; i < keys.Length; i++) list.Add(new Choice(keys[i], labels?[i] ?? keys[i], pick));
        return list;
    }

    private static void Select(IEnumerable<Choice> list, string key)
    {
        foreach (var c in list) c.IsSelected = c.Key == key;
    }

    // ------------------------------------------------------------------ header

    [ObservableProperty] public partial string ProgrammeNo { get; set; } = "O----";
    [ObservableProperty] public partial string ProjectName { get; set; } = "NO PROGRAMME";
    [ObservableProperty] public partial string ProjectSubtitle { get; set; } = "";
    [ObservableProperty] public partial string MaterialName { get; set; } = "";
    [ObservableProperty] public partial string StatusText { get; set; } = "STARTING";
    [ObservableProperty] public partial IBrush StatusBrush { get; set; } = Ui.Brush(Ui.Ice);
    [ObservableProperty] public partial string ModeText { get; set; } = "AUTOMATIC";
    [ObservableProperty] public partial string Elapsed { get; set; } = "00:00:00";
    [ObservableProperty] public partial string Remaining { get; set; } = "00:00:00";
    [ObservableProperty] public partial string Completion { get; set; } = "--:--";
    [ObservableProperty] public partial string TotalText { get; set; } = "00:00:00";
    [ObservableProperty] public partial bool IsCycleOn { get; set; }
    [ObservableProperty] public partial bool IsHold { get; set; }
    [ObservableProperty] public partial bool IsFault { get; set; }

    // ------------------------------------------------------------------ digital readout

    [ObservableProperty] public partial double PosX { get; set; }
    [ObservableProperty] public partial double PosY { get; set; }
    [ObservableProperty] public partial double PosZ { get; set; }
    [ObservableProperty] public partial double BarX { get; set; }
    [ObservableProperty] public partial double BarY { get; set; }
    [ObservableProperty] public partial double BarZ { get; set; }
    [ObservableProperty] public partial double Rpm { get; set; }
    [ObservableProperty] public partial double Feed { get; set; }
    [ObservableProperty] public partial double Load { get; set; }
    [ObservableProperty] public partial double Power { get; set; }
    [ObservableProperty] public partial double Vib { get; set; }
    [ObservableProperty] public partial double Temp { get; set; } = 22;
    [ObservableProperty] public partial double RpmBar { get; set; }
    [ObservableProperty] public partial double FeedBar { get; set; }
    [ObservableProperty] public partial double LoadBar { get; set; }
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial string ProgressText { get; set; } = "0.0";
    [ObservableProperty] public partial double ProgressPercent { get; set; }
    [ObservableProperty] public partial string BlockText { get; set; } = "";
    [ObservableProperty] public partial string OpText { get; set; } = "";
    [ObservableProperty] public partial string OpStage { get; set; } = "";
    [ObservableProperty] public partial string ToolLabel { get; set; } = "T12";
    [ObservableProperty] public partial string ToolName { get; set; } = "";
    [ObservableProperty] public partial string ToolOffset { get; set; } = "";
    [ObservableProperty] public partial string PocketText { get; set; } = "";
    [ObservableProperty] public partial string OverrideText { get; set; } = "100";
    [ObservableProperty] public partial string SpeedText { get; set; } = "×5";
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> LoadHistory { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> RpmHistory { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> FeedHistory { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> VibHistory { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> TempHistory { get; set; } = Array.Empty<ChartPoint>();

    // ------------------------------------------------------------------ modes and panels

    [ObservableProperty] public partial bool IsMachining { get; set; } = true;
    [ObservableProperty] public partial bool IsTools { get; set; }
    [ObservableProperty] public partial bool IsAnalysis { get; set; }
    [ObservableProperty] public partial bool IsInspection { get; set; }
    [ObservableProperty] public partial bool ShowWorkspace { get; set; } = true;
    [ObservableProperty] public partial bool ShowReadout { get; set; } = true;
    [ObservableProperty] public partial bool ShowMachineOverlay { get; set; } = true;
    [ObservableProperty] public partial bool IsExplorerOpen { get; set; } = true;
    [ObservableProperty] public partial bool IsRepeat { get; set; } = true;
    [ObservableProperty] public partial bool IsConfigOpen { get; set; }
    [ObservableProperty] public partial bool IsProjectsOpen { get; set; }
    [ObservableProperty] public partial bool IsSideCollapsed { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; } = true;
    [ObservableProperty] public partial string BusyText { get; set; } = "GENERATING TOOL PATHS";

    // ------------------------------------------------------------------ programme explorer

    [ObservableProperty] public partial Programme? Programme { get; set; }
    [ObservableProperty] public partial int CurrentLine { get; set; }
    [ObservableProperty] public partial int RangeStart { get; set; } = -1;
    [ObservableProperty] public partial int RangeEnd { get; set; } = -1;
    [ObservableProperty] public partial bool Follow { get; set; } = true;
    [ObservableProperty] public partial bool IsSingleBlock { get; set; }
    [ObservableProperty] public partial string SectionSummary { get; set; } = "";
    [ObservableProperty] public partial string LineSummary { get; set; } = "";

    // ------------------------------------------------------------------ tool magazine

    [ObservableProperty] public partial int SelectedToolNumber { get; set; } = 12;
    [ObservableProperty] public partial ToolItem SelectedTool { get; set; }
    [ObservableProperty] public partial IReadOnlyList<SpecRow> ToolSpecs { get; set; } = Array.Empty<SpecRow>();
    [ObservableProperty] public partial IReadOnlyList<ToolUse> ToolHistory { get; set; } = Array.Empty<ToolUse>();
    [ObservableProperty] public partial string ToolUsage { get; set; } = "";
    [ObservableProperty] public partial string ToolState { get; set; } = "";

    // ------------------------------------------------------------------ analysis

    [ObservableProperty] public partial IReadOnlyList<ChartPoint> LoadSeries { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> PowerSeries { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> VibSeries { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> TempSeries { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> FeedSeries { get; set; } = Array.Empty<ChartPoint>();
    [ObservableProperty] public partial double ChartMinutes { get; set; } = 10;
    [ObservableProperty] public partial double ChartStep { get; set; } = 2;
    [ObservableProperty] public partial double PowerMax { get; set; } = 20;
    [ObservableProperty] public partial double VibMax { get; set; } = 4;
    [ObservableProperty] public partial double TempMin { get; set; } = 20;
    [ObservableProperty] public partial double TempMax { get; set; } = 40;
    [ObservableProperty] public partial double FeedMax { get; set; } = 4000;
    [ObservableProperty] public partial double CursorTime { get; set; }
    [ObservableProperty] public partial string CursorClock { get; set; } = "00:00:00";
    [ObservableProperty] public partial string CursorLoad { get; set; } = "0";
    [ObservableProperty] public partial string CursorPower { get; set; } = "0.0";
    [ObservableProperty] public partial string CursorVib { get; set; } = "0.00";
    [ObservableProperty] public partial string CursorTemp { get; set; } = "0.0";
    [ObservableProperty] public partial string CursorFeed { get; set; } = "0";
    [ObservableProperty] public partial string CursorStage { get; set; } = "";
    [ObservableProperty] public partial string CursorNote { get; set; } = "";
    [ObservableProperty] public partial bool CursorOnAnomaly { get; set; }

    // ------------------------------------------------------------------ inspection

    [ObservableProperty] public partial FeatureItem? SelectedFeature { get; set; }
    [ObservableProperty] public partial string InspectionSummary { get; set; } = "";
    [ObservableProperty] public partial string InspectionVerdict { get; set; } = "";
    [ObservableProperty] public partial IBrush InspectionBrush { get; set; } = Ui.Brush(Ui.Green);
    [ObservableProperty] public partial string SurfaceText { get; set; } = "";
    [ObservableProperty] public partial bool IsDeviationMap { get; set; } = true;
    [ObservableProperty] public partial bool IsFinishMap { get; set; }

    // ------------------------------------------------------------------ simulation configuration

    [ObservableProperty] public partial double LoadPercent { get; set; } = 100;
    [ObservableProperty] public partial bool ShowCoolant { get; set; } = true;
    [ObservableProperty] public partial bool ShowChips { get; set; } = true;
    [ObservableProperty] public partial bool ShowRemovalMap { get; set; }
    [ObservableProperty] public partial bool ShowEnclosure { get; set; } = true;
    [ObservableProperty] public partial bool ShowStockGhost { get; set; } = true;
    [ObservableProperty] public partial bool ShowXRay { get; set; }
    [ObservableProperty] public partial bool IsVibration { get; set; }
    [ObservableProperty] public partial bool IsWearing { get; set; }
    [ObservableProperty] public partial string WearText { get; set; } = "ACCELERATE TOOL WEAR";
    [ObservableProperty] public partial string LoadPercentText { get; set; } = "100 %";

    partial void OnLoadPercentChanged(double value)
    {
        Machine.LoadScale = value / 100;
        LoadPercentText = string.Create(Geo.Inv, $"{value:0} %");
    }

    partial void OnShowCoolantChanged(bool value) => Scene.Coolant = value;
    partial void OnShowChipsChanged(bool value) => Scene.Chips = value;
    partial void OnShowRemovalMapChanged(bool value) => Scene.RemovalMap = value;
    partial void OnShowEnclosureChanged(bool value) => Scene.Enclosure = value;
    partial void OnShowStockGhostChanged(bool value) => Scene.StockGhost = value;
    partial void OnShowXRayChanged(bool value) => Scene.GhostMachine = value;
    partial void OnIsVibrationChanged(bool value) => Machine.VibrationScenario = value;
    partial void OnIsSingleBlockChanged(bool value) => Machine.SingleBlock = value;

    // ------------------------------------------------------------------ loading

    /// <summary>Called by the view once the first frame is on screen.</summary>
    public void Begin()
    {
        if (_ready || _loading) return;
        _ = LoadAsync(ProjectDef.All[0], true);
    }

    private async Task LoadAsync(ProjectDef p, bool demo)
    {
        if (_loading) return;
        _loading = true;
        BusyText = $"GENERATING TOOL PATHS · O{p.ProgrammeNo} {p.Name}";
        IsBusy = true;
        await Task.Delay(90);
        EventLog.Clear();
        Toasts.Clear();
        Machine.Load(p);
        OnProjectLoaded();
        if (demo)
        {
            // Open mid-cycle so the first thing on screen is a part taking shape.
            var ops = Machine.Prog.Ops;
            var start = ops.FirstOrDefault(o => o.Kind == OpKind.Finishing) ?? ops[ops.Length / 2];
            Machine.Seek(start.T0 + start.Duration * 0.22);
            Machine.Start();
        }

        _ready = true;
        _loading = false;
        _midAt = _slowAt = 0;
        IsBusy = false;
        IsProjectsOpen = false;
    }

    private void OnProjectLoaded()
    {
        var p = Machine.Project;
        var prog = Machine.Prog;
        ProgrammeNo = "O" + p.ProgrammeNo;
        ProjectName = p.Name;
        ProjectSubtitle = p.Subtitle;
        MaterialName = p.MaterialName;
        TotalText = Geo.Clock(prog.Total);

        Sections.Clear();
        foreach (var op in prog.Ops) Sections.Add(new OpItem(op, PickSection));
        Scene.HighlightOp = -1;
        RangeStart = RangeEnd = -1;
        Programme = prog;
        Follow = true;
        SectionSummary = string.Create(Geo.Inv, $"{prog.Ops.Length} OPS · {prog.Lines.Length} BLOCKS");

        foreach (var t in Tools) t.InProgramme = prog.Ops.Any(o => o.Tool.Number == t.Def.Number);
        SelectedToolNumber = Machine.Tool;
        RefreshToolDetail();

        Features.Clear();
        for (int i = 0; i < p.Features.Length; i++) Features.Add(new FeatureItem(i, p.Features[i], PickFeature));
        if (Features.Count > 0) PickFeature(Features[0]);
        int pass = Features.Count(f => f.InTolerance);
        InspectionSummary = $"{pass} OF {Features.Count} CHARACTERISTICS IN TOLERANCE";
        InspectionVerdict = pass == Features.Count ? "RELEASED" : "REVIEW REQUIRED";
        InspectionBrush = Ui.Brush(pass == Features.Count ? Ui.Green : Ui.Amber);
        SurfaceText = string.Create(Geo.Inv, $"Ra {0.42 + Geo.Hash(p.Seed * 31) * 0.5:0.00} µm");

        Anomalies.Clear();
        var spans = Machine.Tele.Spans;
        for (int i = 0; i < spans.Length; i++) Anomalies.Add(new AnomalyItem(i, spans[i], prog.Ops[spans[i].OpIndex], PickAnomaly));
        BuildCharts();
        CursorTime = spans.Length > 0 ? (spans[0].T0 + spans[0].T1) / 2 : prog.Total / 2;
        RefreshCursor();

        Scene.LookIndex = -1;
        Select(Looks, "-1");
        IsVibration = false;
        foreach (var item in Projects) item.IsCurrent = ReferenceEquals(item.Def, p);
        CursorLink.Shared.Refresh();
    }

    private void BuildCharts()
    {
        var tele = Machine.Tele;
        double total = Machine.Total;
        ChartMinutes = total / 60;
        double raw = ChartMinutes / 7;
        ChartStep = raw <= 1 ? 1 : raw <= 2 ? 2 : raw <= 5 ? 5 : raw <= 10 ? 10 : 15;
        LoadSeries = Downsample(tele.Load, total, true);
        PowerSeries = Downsample(tele.Power, total, true);
        VibSeries = Downsample(tele.Vib, total, true);
        TempSeries = Downsample(tele.Temp, total, false);
        FeedSeries = Downsample(tele.Feed, total, false);
        PowerMax = Ceil(tele.Power.Max(), 5);
        VibMax = Ceil(tele.Vib.Max(), 1);
        TempMin = Math.Floor(tele.Temp.Min() / 2) * 2;
        TempMax = Ceil(tele.Temp.Max(), 2);
        FeedMax = Ceil(tele.Feed.Max(), 1000);
        var link = CursorLink.Shared;
        link.Max[1] = PowerMax;
        link.Max[2] = VibMax;
        link.Min[3] = TempMin;
        link.Max[3] = TempMax;
        link.Max[4] = FeedMax;
        link.StepMinutes = ChartStep;
        ChartsRebuilt?.Invoke();
    }

    /// <summary>Raised once the chart series and their shared scales are in place for a programme.</summary>
    public event Action? ChartsRebuilt;

    private static double Ceil(double v, double step) => Math.Max(step, Math.Ceiling(v * 1.04 / step) * step);

    private static ChartPoint[] Downsample(float[] a, double total, bool peak)
    {
        const int n = 360;
        var pts = new ChartPoint[n + 1];
        for (int i = 0; i <= n; i++)
        {
            double t0 = total * (i - 0.5) / n, t1 = total * (i + 0.5) / n;
            int k0 = Math.Clamp((int)(t0 / Telemetry.Dt), 0, a.Length - 1), k1 = Math.Clamp((int)(t1 / Telemetry.Dt), k0, a.Length - 1);
            double acc = peak ? double.MinValue : 0;
            for (int k = k0; k <= k1; k++) acc = peak ? Math.Max(acc, a[k]) : acc + a[k];
            if (!peak) acc /= k1 - k0 + 1;
            pts[i] = new ChartPoint(total * i / n / 60, acc);
        }

        return pts;
    }

    // ------------------------------------------------------------------ frame update

    /// <summary>Advances the simulation and refreshes the readouts. Called once per display frame.</summary>
    public void Tick(double now)
    {
        double dt = _clock < 0 ? 0 : Math.Clamp(now - _clock, 0, 0.1);
        _clock = now;
        ExpireToasts(now);
        if (!_ready || _loading) return;
        if (_pendingSeek >= 0)
        {
            Machine.Seek(_pendingSeek);
            _pendingSeek = -1;
        }

        Machine.Advance(dt);
        // Continuous demonstration: a finished cycle rests for a moment, then runs again.
        if (Machine.AtEnd && !Machine.Playing && !Machine.Halted && !Machine.ManualTool && IsRepeat)
        {
            if (_repeatAt < 0) _repeatAt = now + 8;
            else if (now >= _repeatAt)
            {
                _repeatAt = -1;
                Machine.Start();
            }
        }
        else _repeatAt = -1;

        var pos = Machine.ToolPos;
        PosX = pos.X;
        PosY = pos.Y;
        PosZ = pos.Z;

        if (now >= _midAt)
        {
            _midAt = now + 0.09;
            UpdateReadouts();
        }

        if (now >= _slowAt)
        {
            _slowAt = now + 0.5;
            UpdateSlow();
        }
    }

    private Readings Live()
    {
        var r = Machine.Read(Machine.Time, true);
        if (!Machine.Playing || Machine.ManualTool)
        {
            r.Feed = 0;
            r.Rpm = 0;
            r.Load = 0;
            r.Power = 0;
            r.Vib = 0.03;
        }

        return r;
    }

    private void UpdateReadouts()
    {
        var m = Machine;
        var prog = m.Prog;
        var p = m.Project;
        var r = Live();
        Rpm = r.Rpm;
        Feed = r.Feed;
        Load = r.Load;
        Power = r.Power;
        Vib = r.Vib;
        Temp = r.Temp;
        var tool = ToolLibrary.T(m.Tool);
        RpmBar = Math.Clamp(r.Rpm / 24000, 0, 1);
        FeedBar = Math.Clamp(r.Feed / 6000, 0, 1);
        LoadBar = Math.Clamp(r.Load / 125, 0, 1);
        BarX = Math.Clamp(PosX / (p.SizeX / 2 + 70), -1, 1);
        BarY = Math.Clamp(PosY / (p.SizeY / 2 + 50), -1, 1);
        BarZ = Math.Clamp(PosZ / 150, -1, 1);

        Progress = m.Time / Math.Max(1, m.Total);
        ProgressPercent = Progress * 100;
        ProgressText = ProgressPercent.ToString("0.0", Geo.Inv);
        Elapsed = Geo.Clock(m.Time);
        Remaining = Geo.Clock(m.Total - m.Time);
        var op = m.Op;
        ref readonly var mv = ref prog.Moves[m.MoveIndex];
        CurrentLine = mv.Line;
        BlockText = string.Create(Geo.Inv, $"{mv.Line + 1} / {prog.Lines.Length}");
        OpText = $"N{op.Number} {op.Title}";
        OpStage = op.Stage;
        ToolLabel = tool.Label;
        ToolName = tool.Short;
        ToolOffset = string.Create(Geo.Inv, $"H{tool.Number:00}  L {ToolLibrary.Gauge(tool):0.000}");
        PocketText = m.ChangePhase >= 0 ? "CHANGER ACTIVE" : string.Create(Geo.Inv, $"FROM POCKET {tool.Number:00}");
        OverrideText = (m.FeedOverride * 100).ToString("0", Geo.Inv);

        var st = m.Status;
        StatusText = st switch
        {
            MachineStatus.Ready => "READY",
            MachineStatus.Running => "RUNNING",
            MachineStatus.FeedHold => m.ManualTool ? "MANUAL TOOL" : "FEED HOLD",
            MachineStatus.ToolChange => "TOOL CHANGE",
            MachineStatus.Complete => "COMPLETE",
            MachineStatus.Warning => "WARNING",
            MachineStatus.Alarm => "ALARM",
            _ => "INTERRUPTED"
        };
        StatusBrush = Ui.Brush(st switch
        {
            MachineStatus.Running => Ui.Green,
            MachineStatus.Complete => Ui.Green,
            MachineStatus.ToolChange => Ui.Cyan,
            MachineStatus.FeedHold => Ui.Amber,
            MachineStatus.Warning => Ui.Amber,
            MachineStatus.Alarm => Ui.Red,
            MachineStatus.Interrupted => Ui.Red,
            _ => Ui.Ice
        });
        ModeText = m.ManualTool ? "MDI" : m.SingleBlock ? "SINGLE BLOCK" : "AUTOMATIC";
        IsCycleOn = m.Playing || m.ManualBusy;
        IsHold = !m.Playing && !m.ManualBusy && !m.Halted && m.Time > 0 && !m.AtEnd;
        IsFault = m.Halted;
        IsWearing = m.WearScenario;
        WearText = m.WearScenario
            ? string.Create(Geo.Inv, $"T{m.WearTool:00} WEARING · {m.WearProgress * 100:0} %")
            : "ACCELERATE TOOL WEAR";

        for (int i = 0; i < Sections.Count; i++)
        {
            var s = Sections[i];
            double f = s.Op.Duration > 0 ? Math.Clamp((m.Time - s.Op.T0) / s.Op.Duration, 0, 1) : 0;
            s.Progress = f;
            s.IsDone = f >= 1;
            s.IsActive = i == m.OpIndex && f < 1;
        }

        LineSummary = string.Create(Geo.Inv, $"BLOCK {mv.Line + 1}");
        if (IsAnalysis) CursorLink.Shared.Refresh();
    }

    private void UpdateSlow()
    {
        var m = Machine;
        double t = m.Time;
        var load = new ChartPoint[HistoryPoints];
        var rpm = new ChartPoint[HistoryPoints];
        var feed = new ChartPoint[HistoryPoints];
        var vib = new ChartPoint[HistoryPoints];
        var temp = new ChartPoint[HistoryPoints];
        for (int i = 0; i < HistoryPoints; i++)
        {
            double tt = Math.Max(0, t - HistorySpan * (HistoryPoints - 1 - i) / (HistoryPoints - 1));
            var r = i == HistoryPoints - 1 ? Live() : m.Read(tt, false);
            load[i] = new ChartPoint(i, r.Load);
            rpm[i] = new ChartPoint(i, r.Rpm);
            feed[i] = new ChartPoint(i, r.Feed);
            vib[i] = new ChartPoint(i, r.Vib);
            temp[i] = new ChartPoint(i, r.Temp);
        }

        LoadHistory = load;
        RpmHistory = rpm;
        FeedHistory = feed;
        VibHistory = vib;
        TempHistory = temp;
        Completion = DateTime.Now.AddSeconds(m.Total - m.Time).ToString("HH:mm", Geo.Inv);

        foreach (var item in Tools)
        {
            double w = m.WearFraction(item.Def);
            item.Wear = w;
            item.InSpindle = m.Tool == item.Def.Number;
            item.WearBrush = Ui.Brush(w > 0.9 ? Ui.Red : w > 0.7 ? Ui.Amber : Ui.Green);
            item.LifeText = string.Create(Geo.Inv, $"{item.Def.LifeMinutes - m.UsedMinutes(item.Def):0} MIN");
        }

        RefreshToolState();
    }

    // ------------------------------------------------------------------ operator controls

    [RelayCommand]
    private void Start()
    {
        if (_ready) Machine.Start();
    }

    [RelayCommand]
    private void Pause()
    {
        if (_ready) Machine.Hold();
    }

    [RelayCommand]
    private void Reset()
    {
        if (!_ready) return;
        Machine.Reset();
        if (!Machine.Halted) IsVibration = false;
    }

    [RelayCommand]
    private void Step()
    {
        if (!_ready) return;
        if (Machine.ManualTool) Machine.Start();
        else Machine.StepBlock();
    }

    [RelayCommand]
    private void ToggleExplorer()
    {
        IsExplorerOpen = !IsExplorerOpen;
        IsSideCollapsed = IsMachining && !IsExplorerOpen;
    }

    [RelayCommand]
    private void ToggleConfig()
    {
        IsConfigOpen = !IsConfigOpen;
        if (IsConfigOpen) IsProjectsOpen = false;
    }

    [RelayCommand]
    private void CloseOverlays()
    {
        IsConfigOpen = false;
        if (_ready) IsProjectsOpen = false;
    }

    [RelayCommand]
    private void OpenProjects()
    {
        if (Projects.Count == 0)
            foreach (var p in ProjectDef.All)
                Projects.Add(new ProjectItem(p, item => _ = LoadAsync(item.Def, false))
                {
                    IsCurrent = ReferenceEquals(p, Machine.Project)
                });
        IsConfigOpen = false;
        IsProjectsOpen = true;
    }

    [RelayCommand]
    private void WearScenario()
    {
        if (!_ready) return;
        if (!Machine.Playing && !Machine.Halted) Machine.Start();
        Machine.StartWearScenario();
    }

    [RelayCommand]
    private void Interrupt()
    {
        if (_ready) Machine.Interrupt();
    }

    [RelayCommand]
    private void DismissToast(EventItem? item)
    {
        if (item != null) Toasts.Remove(item);
    }

    private void SetMode(string key)
    {
        Select(Modes, key);
        IsMachining = key == "MACHINING";
        IsTools = key == "TOOLS";
        IsAnalysis = key == "ANALYSIS";
        IsInspection = key == "INSPECTION";
        ShowWorkspace = !IsAnalysis;
        ShowReadout = IsMachining || IsAnalysis;
        ShowMachineOverlay = IsMachining || IsTools;
        IsSideCollapsed = IsMachining && !IsExplorerOpen;
        Scene.Mode = IsInspection ? SceneMode.Inspection : SceneMode.Machining;
        if (IsTools && _ready)
        {
            SelectedToolNumber = Machine.Tool;
            RefreshToolDetail();
        }

        if (IsAnalysis) RefreshCursor();
    }

    public void SyncView(string name)
    {
        foreach (var c in Views) c.IsSelected = c.Key == name;
    }

    /// <summary>Timeline scrubbing. The seek is applied once per frame however fast the pointer moves.</summary>
    public void Scrub(double t) => _pendingSeek = t;

    public void GoToLine(int line)
    {
        var prog = Machine.Prog;
        if (!_ready || line < 0 || line >= prog.Lines.Length) return;
        int move = -1;
        for (int i = line; i < prog.Lines.Length && move < 0; i++) move = prog.LineMove[i];
        if (move < 0) return;
        _pendingSeek = prog.Moves[Math.Min(move, prog.Moves.Length - 1)].T0 + 1e-4;
        Follow = true;
    }

    private void PickSection(OpItem item)
    {
        bool same = item.IsSelected;
        foreach (var s in Sections) s.IsSelected = false;
        if (same)
        {
            Scene.HighlightOp = -1;
            RangeStart = RangeEnd = -1;
            return;
        }

        item.IsSelected = true;
        Scene.HighlightOp = item.Op.Index;
        RangeStart = item.Op.FirstLine;
        RangeEnd = item.Op.EndLine;
        _pendingSeek = item.Op.T0 + 1e-4;
        Follow = true;
    }

    // ------------------------------------------------------------------ tools

    partial void OnSelectedToolNumberChanged(int value)
    {
        foreach (var t in Tools) t.IsSelected = t.Def.Number == value;
        SelectedTool = Tools[Math.Clamp(value, 1, Tools.Count) - 1];
        RefreshToolDetail();
        if (IsTools && _ready && !_loading && value != Machine.Tool) Machine.CallTool(value);
    }

    private void RefreshToolDetail()
    {
        var t = SelectedTool.Def;
        ToolSpecs = new[]
        {
            new SpecRow("CUTTING Ø", string.Create(Geo.Inv, $"{t.Diameter:0.0##} mm")),
            new SpecRow("FLUTE LENGTH", string.Create(Geo.Inv, $"{t.FluteLength:0.0} mm")),
            new SpecRow("STICK-OUT", string.Create(Geo.Inv, $"{t.Stickout:0.0} mm")),
            new SpecRow("FLUTES", t.Flutes > 0 ? t.Flutes.ToString(Geo.Inv) : "—"),
            new SpecRow("COATING", t.Coating),
            new SpecRow("SUBSTRATE", t.Substrate),
            new SpecRow("HOLDER", t.Holder),
            new SpecRow("MAX SPEED", t.MaxRpm > 0 ? string.Create(Geo.Inv, $"{t.MaxRpm} rpm") : "NO ROTATION"),
            new SpecRow("ARTICLE", t.Article)
        };
        ToolHistory = t.History;
        var ops = Machine.Prog.Ops.Where(o => o.Tool.Number == t.Number).Select(o => $"N{o.Number} {o.Title}").ToArray();
        ToolUsage = ops.Length > 0 ? string.Join(" · ", ops) : "NOT CALLED BY THIS PROGRAMME";
        RefreshToolState();
    }

    private void RefreshToolState()
    {
        var t = SelectedTool.Def;
        ToolState = Machine.Tool == t.Number
            ? "IN SPINDLE"
            : string.Create(Geo.Inv, $"MAGAZINE POCKET {t.Number:00}");
    }

    // ------------------------------------------------------------------ analysis

    partial void OnCursorTimeChanged(double value)
    {
        RefreshCursor();
    }

    private void RefreshCursor()
    {
        if (Machine.Prog.Moves.Length == 0) return;
        var m = Machine;
        double t = Math.Clamp(CursorTime, 0, m.Total);
        var r = m.Read(t, false);
        CursorClock = Geo.Clock(t);
        CursorLoad = r.Load.ToString("0", Geo.Inv);
        CursorPower = r.Power.ToString("0.0", Geo.Inv);
        CursorVib = r.Vib.ToString("0.00", Geo.Inv);
        CursorTemp = r.Temp.ToString("0.0", Geo.Inv);
        CursorFeed = r.Feed.ToString("0", Geo.Inv);
        var op = m.Prog.Ops[m.Prog.FindOp(t)];
        CursorStage = $"N{op.Number} {op.Stage} · {op.Tool.Label} {op.Tool.Short}";
        int hit = -1;
        for (int i = 0; i < m.Tele.Spans.Length; i++)
            if (t >= m.Tele.Spans[i].T0 - 0.5 && t <= m.Tele.Spans[i].T1 + 0.5)
                hit = i;
        foreach (var a in Anomalies) a.IsSelected = a.Index == hit;
        CursorOnAnomaly = hit >= 0;
        CursorNote = hit >= 0 ? $"{m.Tele.Spans[hit].Def.Title} · {m.Tele.Spans[hit].Def.Detail}" : "No anomaly at the cursor";
        CursorLink.Shared.Set(t, hit);
    }

    private void PickAnomaly(AnomalyItem item)
    {
        CursorTime = (item.Span.T0 + item.Span.T1) / 2;
    }

    /// <summary>Takes the machine to the analysis cursor so the workspace shows that instant.</summary>
    [RelayCommand]
    private void ShowCursorInWorkspace()
    {
        if (!_ready) return;
        Machine.Hold();
        Machine.Seek(CursorTime);
        SetMode("MACHINING");
        Scene.PathMode = 1;
        Select(PathModes, "1");
    }

    // ------------------------------------------------------------------ inspection

    private void PickFeature(FeatureItem item)
    {
        foreach (var f in Features) f.IsSelected = ReferenceEquals(f, item);
        SelectedFeature = item;
        Scene.SelectedFeature = item.Index;
    }

    public void PickFeatureByIndex(int index)
    {
        if (index >= 0 && index < Features.Count) PickFeature(Features[index]);
    }

    // ------------------------------------------------------------------ events

    private void OnMachineEvent(MachineEvent e)
    {
        var item = new EventItem(e, _clock);
        EventLog.Insert(0, item);
        while (EventLog.Count > 40) EventLog.RemoveAt(EventLog.Count - 1);
        Toasts.Insert(0, item);
        while (Toasts.Count > 3) Toasts.RemoveAt(Toasts.Count - 1);
    }

    private void ExpireToasts(double now)
    {
        for (int i = Toasts.Count - 1; i >= 0; i--)
        {
            double life = Toasts[i].Severity switch
            {
                2 => 10,
                1 => 6.5,
                _ => 4
            };
            if (now - Toasts[i].Born > life) Toasts.RemoveAt(i);
        }
    }
}
