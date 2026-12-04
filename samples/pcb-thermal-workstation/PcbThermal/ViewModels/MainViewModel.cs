using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcbThermal.Models;
using PcbThermal.Rendering;
using PcbThermal.Simulation;

namespace PcbThermal.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    /// <summary>Simulated seconds per wall-clock second at 1x.</summary>
    private const double SimRate = 4.0;
    private static readonly double[] Speeds = [0.5, 1, 2, 4];
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<ComponentNode> _partNodes = [];
    private readonly PcbComponent?[] _monitors = new PcbComponent?[4];
    private double _last;
    private int _tick;
    private double _reviewPos;
    private bool _syncing;
    private bool _framesDirty = true;
    private int _nextId = 1;

    public MainViewModel()
    {
        Boards = BoardLibrary.CreateAll();
        BoardNames = Boards.Select(b => b.Name).ToArray();
        Design = Boards[0];
        Engine = new ThermalEngine(Design);
        CondA = Design.DefaultA.Clone();
        CondB = Design.DefaultB.Clone();
        LoadBoard(0);
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Background, (_, _) => Tick());
        _timer.Start();
    }

    // ---- board ---------------------------------------------------------------------------

    public IReadOnlyList<BoardDesign> Boards { get; }
    public string[] BoardNames { get; }
    public BoardDesign Design { get; private set; }
    public ThermalEngine Engine { get; private set; }
    public Conditions CondA { get; private set; }
    public Conditions CondB { get; private set; }

    public event Action? BoardChanged;
    public event Action? FrameUpdated;
    public event Action<NavAction, PcbComponent?>? NavRequested;

    public int FrameVersion { get; private set; }

    [ObservableProperty] public partial int BoardIndex { get; set; }
    [ObservableProperty] public partial string BoardSummary { get; set; } = "";
    [ObservableProperty] public partial string BoardStackup { get; set; } = "";
    [ObservableProperty] public partial string BoardSizeText { get; set; } = "";

    partial void OnBoardIndexChanged(int value)
    {
        if (value >= 0 && value < Boards.Count && !ReferenceEquals(Boards[value], Design)) LoadBoard(value);
    }

    private void LoadBoard(int index)
    {
        if (!ReferenceEquals(Design, Boards[index]) || Engine.Design != Boards[index])
        {
            Design = Boards[index];
            Engine = new ThermalEngine(Design);
        }
        CondA = Design.DefaultA.Clone();
        CondB = Design.DefaultB.Clone();
        Engine.A.SetConditions(CondA);
        Engine.B.SetConditions(CondB);
        Engine.SetCompare(CompareEnabled);

        Probes.Clear();
        Regions.Clear();
        Gradients.Clear();
        IsReview = false;
        ScrubValue = 1;
        for (int i = 0; i < 4; i++)
            _monitors[i] = i < Design.DefaultMonitors.Length ? Design.Components.FirstOrDefault(c => c.Ref == Design.DefaultMonitors[i]) : null;
        Select(null, false);

        _syncing = true;
        ScaleMin = Design.ScaleMin;
        ScaleMax = Design.ScaleMax;
        DomainMin = 10;
        DomainMax = Math.Ceiling((Design.ScaleMax + 45) / 10) * 10;
        ConditionIndex = 0;
        _syncing = false;
        PullConditions();

        BoardSummary = Design.Summary;
        BoardStackup = Design.Stackup;
        BoardSizeText = string.Format(Inv, "{0:0} x {1:0} mm", Design.Width, Design.Height);
        ConditionBNote = "B: " + Design.ConditionBNote;
        SearchText = "";
        RebuildTree();
        _framesDirty = true;
        BoardChanged?.Invoke();
        RefreshReadouts();
        RefreshCharts();
    }

    // ---- view ----------------------------------------------------------------------------

    [ObservableProperty] public partial int ViewModeIndex { get; set; } = 2;
    [ObservableProperty] public partial int PaletteIndex { get; set; }
    [ObservableProperty] public partial double OverlayOpacity { get; set; } = 0.62;
    [ObservableProperty] public partial double ScaleMin { get; set; } = 25;
    [ObservableProperty] public partial double ScaleMax { get; set; } = 90;
    [ObservableProperty] public partial double DomainMin { get; set; } = 10;
    [ObservableProperty] public partial double DomainMax { get; set; } = 140;
    [ObservableProperty] public partial bool AutoScale { get; set; }
    [ObservableProperty] public partial int ToolIndex { get; set; }
    [ObservableProperty] public partial bool ShowHotspots { get; set; } = true;
    [ObservableProperty] public partial bool CompareEnabled { get; set; }
    [ObservableProperty] public partial bool CompareShowDelta { get; set; } = true;
    [ObservableProperty] public partial double Split { get; set; } = 0.5;
    [ObservableProperty] public partial string OpacityText { get; set; } = "62 %";
    [ObservableProperty] public partial bool IsOpacityEnabled { get; set; } = true;

    public string[] PaletteNames => Palettes.Names;
    public uint[] Lut => Palettes.Get(PaletteIndex);

    partial void OnOverlayOpacityChanged(double value) => OpacityText = string.Format(Inv, "{0:0} %", value * 100);
    partial void OnViewModeIndexChanged(int value) => IsOpacityEnabled = value == 2;

    partial void OnCompareEnabledChanged(bool value)
    {
        Engine.B.SetConditions(CondB);
        Engine.SetCompare(value);
        if (!value && ConditionIndex == 1) ConditionIndex = 0;
        _framesDirty = true;
    }

    partial void OnScaleMinChanged(double value)
    {
        if (!_syncing && value > ScaleMax - 2) ScaleMin = ScaleMax - 2;
    }

    partial void OnScaleMaxChanged(double value)
    {
        if (!_syncing && value < ScaleMin + 2) ScaleMax = ScaleMin + 2;
    }

    public void FitScaleToData()
    {
        _syncing = true;
        ScaleMin = Math.Floor(Engine.FrameA.Min - 1);
        ScaleMax = Math.Max(ScaleMin + 4, Math.Ceiling(Engine.FrameA.Max + 1));
        _syncing = false;
    }

    [RelayCommand] private void ZoomIn() => NavRequested?.Invoke(NavAction.ZoomIn, null);
    [RelayCommand] private void ZoomOut() => NavRequested?.Invoke(NavAction.ZoomOut, null);
    [RelayCommand] private void Fit() => NavRequested?.Invoke(NavAction.Fit, null);
    [RelayCommand] private void RotateLeft() => NavRequested?.Invoke(NavAction.RotateLeft, null);
    [RelayCommand] private void RotateRight() => NavRequested?.Invoke(NavAction.RotateRight, null);

    // ---- annotations ---------------------------------------------------------------------

    public List<Probe> Probes { get; } = [];
    public List<RegionBox> Regions { get; } = [];
    public List<GradientLine> Gradients { get; } = [];
    [ObservableProperty] public partial string AnnotationText { get; set; } = "No annotations";

    public int NextId() => _nextId++;

    public void AnnotationsChanged()
    {
        int n = Probes.Count + Regions.Count + Gradients.Count;
        AnnotationText = n == 0
            ? "No annotations"
            : $"{Probes.Count} probe{(Probes.Count == 1 ? "" : "s")} · {Regions.Count} region{(Regions.Count == 1 ? "" : "s")} · {Gradients.Count} gradient{(Gradients.Count == 1 ? "" : "s")}";
    }

    [RelayCommand]
    private void ClearAnnotations()
    {
        Probes.Clear();
        Regions.Clear();
        Gradients.Clear();
        AnnotationsChanged();
    }

    // ---- explorer ------------------------------------------------------------------------

    public ObservableCollection<ComponentNode> ComponentGroups { get; } = [];
    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial ComponentNode? SelectedNode { get; set; }
    [ObservableProperty] public partial string ExplorerSummary { get; set; } = "";

    partial void OnSearchTextChanged(string value)
    {
        if (!_syncing) RebuildTree();
    }

    partial void OnSelectedNodeChanged(ComponentNode? value)
    {
        if (_syncing || value?.Component == null) return;
        Select(value.Component, true);
        IsExplorerOpen = false;
    }

    private void RebuildTree()
    {
        _syncing = true;
        ComponentGroups.Clear();
        _partNodes.Clear();
        string q = (SearchText ?? "").Trim();
        bool filtering = q.Length > 0;
        int shown = 0;
        foreach (var grp in Design.Components.GroupBy(c => c.Kind).OrderBy(g => (int)g.Key))
        {
            string name = PcbComponent.GroupName(grp.Key);
            bool groupMatch = filtering && name.Contains(q, StringComparison.OrdinalIgnoreCase);
            var parts = grp.Where(c => !filtering || groupMatch
                    || c.Ref.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || c.Description.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || c.Package.Contains(q, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => RefPrefix(c.Ref)).ThenBy(c => RefNumber(c.Ref)).ToList();
            if (parts.Count == 0) continue;
            var node = new ComponentNode(name, parts.Count.ToString(Inv), null)
            {
                IsExpanded = filtering ? parts.Count <= 60 : grp.Key <= ComponentKind.Sensor && parts.Count <= 14,
            };
            foreach (var c in parts)
            {
                var child = new ComponentNode(c.Ref, c.Description, c);
                node.Children.Add(child);
                _partNodes.Add(child);
            }
            shown += parts.Count;
            ComponentGroups.Add(node);
        }
        ExplorerSummary = filtering
            ? $"{shown} of {Design.Components.Count} parts"
            : $"{Design.Components.Count} parts · {ComponentGroups.Count} types";
        SelectedNode = SelectedComponent == null ? null : _partNodes.FirstOrDefault(n => n.Component == SelectedComponent);
        _syncing = false;
        RefreshTreeTemps();
    }

    private static string RefPrefix(string r) => new(r.TakeWhile(ch => !char.IsDigit(ch)).ToArray());

    private static int RefNumber(string r)
        => int.TryParse(new string(r.SkipWhile(ch => !char.IsDigit(ch)).ToArray()), out int n) ? n : 0;

    // ---- selection and inspector ---------------------------------------------------------

    public PcbComponent? SelectedComponent { get; private set; }
    [ObservableProperty] public partial bool HasSelection { get; set; }
    [ObservableProperty] public partial bool NoSelection { get; set; } = true;
    [ObservableProperty] public partial string SelRef { get; set; } = "";
    [ObservableProperty] public partial string SelDescription { get; set; } = "";
    [ObservableProperty] public partial string SelKind { get; set; } = "";
    [ObservableProperty] public partial string SelTempText { get; set; } = "--";
    [ObservableProperty] public partial string SelStatusText { get; set; } = "";
    [ObservableProperty] public partial IBrush SelStatusBrush { get; set; } = Theme.B(Theme.Ok);
    [ObservableProperty] public partial string SelRiseText { get; set; } = "";
    [ObservableProperty] public partial string SelPackage { get; set; } = "";
    [ObservableProperty] public partial string SelPower { get; set; } = "";
    [ObservableProperty] public partial string SelRatedPower { get; set; } = "";
    [ObservableProperty] public partial string SelThetaJb { get; set; } = "";
    [ObservableProperty] public partial string SelThetaJa { get; set; } = "";
    [ObservableProperty] public partial string SelTMax { get; set; } = "";
    [ObservableProperty] public partial string SelPosition { get; set; } = "";
    [ObservableProperty] public partial string SelBoardTemp { get; set; } = "";
    [ObservableProperty] public partial string SelHeadroomText { get; set; } = "";
    [ObservableProperty] public partial string SelHeadroomNote { get; set; } = "";
    [ObservableProperty] public partial double SelTemp { get; set; } = double.NaN;
    [ObservableProperty] public partial double SelBulletValue { get; set; }
    [ObservableProperty] public partial double SelBulletTarget { get; set; } = 125;
    [ObservableProperty] public partial double SelBulletMax { get; set; } = 150;
    [ObservableProperty] public partial double SelPowerTrim { get; set; } = 100;
    [ObservableProperty] public partial string SelPowerTrimText { get; set; } = "100 %";
    [ObservableProperty] public partial bool IsSelMonitored { get; set; }
    [ObservableProperty] public partial string MonitorButtonText { get; set; } = "Monitor in timeline";
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> InspectorSeries { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> InspectorBoardSeries { get; set; } = [];

    [ObservableProperty] public partial string SumMaxText { get; set; } = "";
    [ObservableProperty] public partial string SumMinText { get; set; } = "";
    [ObservableProperty] public partial string SumPowerText { get; set; } = "";
    [ObservableProperty] public partial string SumHottestText { get; set; } = "";
    [ObservableProperty] public partial string SumHottestNote { get; set; } = "";
    [ObservableProperty] public partial string SumCountText { get; set; } = "";
    [ObservableProperty] public partial string SumOverText { get; set; } = "";

    public void Select(PcbComponent? c, bool centre)
    {
        if (ReferenceEquals(c, SelectedComponent) && !centre) return;
        SelectedComponent = c;
        HasSelection = c != null;
        NoSelection = c == null;
        _syncing = true;
        if (c != null)
        {
            var node = _partNodes.FirstOrDefault(n => n.Component == c);
            if (node != null)
            {
                var group = ComponentGroups.FirstOrDefault(g => g.Children.Contains(node));
                if (group != null) group.IsExpanded = true;
            }
            SelectedNode = node;
            SelRef = c.Ref;
            SelDescription = c.Description;
            SelKind = PcbComponent.KindName(c.Kind).ToUpperInvariant();
            SelPackage = c.Package + (c.Pins > 0 ? $" · {c.Pins} pins" : "");
            SelRatedPower = FormatPower(c.Power) + " at 100 % load";
            SelThetaJb = string.Format(Inv, "{0:0.#} °C/W", c.ThetaJB);
            SelThetaJa = string.Format(Inv, "{0:0.#} °C/W", c.ThetaJA);
            SelTMax = string.Format(Inv, "{0:0} °C", c.TMax);
            SelPosition = string.Format(Inv, "X {0:0.00}  Y {1:0.00} mm · {2}°", c.X, c.Y, c.Rotation);
            SelPowerTrim = c.PowerTrim * 100;
            SelBulletTarget = c.TMax;
            SelBulletMax = Math.Ceiling(c.TMax * 1.2 / 10) * 10;
        }
        else SelectedNode = null;
        _syncing = false;
        UpdateMonitorState();
        RefreshSelection();
        RefreshCharts();
        if (c != null && centre) NavRequested?.Invoke(NavAction.Centre, c);
        OnPropertyChanged(nameof(SelectedComponent));
    }

    partial void OnSelPowerTrimChanged(double value)
    {
        SelPowerTrimText = string.Format(Inv, "{0:0} %", value);
        if (_syncing || SelectedComponent == null) return;
        SelectedComponent.PowerTrim = value / 100.0;
    }

    private static string FormatPower(double w)
        => w >= 1 ? string.Format(Inv, "{0:0.00} W", w) : string.Format(Inv, "{0:0} mW", w * 1000);

    [RelayCommand]
    private void ToggleMonitor()
    {
        var c = SelectedComponent;
        if (c == null) return;
        int at = Array.IndexOf(_monitors, c);
        if (at >= 0) _monitors[at] = null;
        else
        {
            int free = Array.IndexOf(_monitors, null);
            if (free < 0)
            {
                for (int i = 0; i < 3; i++) _monitors[i] = _monitors[i + 1];
                free = 3;
            }
            _monitors[free] = c;
        }
        UpdateMonitorState();
        RefreshCharts();
    }

    [RelayCommand]
    private void ClearSelection() => Select(null, false);

    private void UpdateMonitorState()
    {
        IsSelMonitored = SelectedComponent != null && Array.IndexOf(_monitors, SelectedComponent) >= 0;
        MonitorButtonText = IsSelMonitored ? "Remove from timeline" : "Monitor in timeline";
    }

    public bool IsMonitored(PcbComponent c) => Array.IndexOf(_monitors, c) >= 0;

    // ---- timeline ------------------------------------------------------------------------

    [ObservableProperty] public partial bool IsPlaying { get; set; } = true;
    [ObservableProperty] public partial bool IsPaused { get; set; }
    [ObservableProperty] public partial int SpeedIndex { get; set; } = 1;
    [ObservableProperty] public partial bool IsReview { get; set; }
    [ObservableProperty] public partial double ScrubValue { get; set; } = 1;
    [ObservableProperty] public partial string SimTimeText { get; set; } = "T+ 00:00";
    [ObservableProperty] public partial string ReviewText { get; set; } = "LIVE";
    [ObservableProperty] public partial string HistoryText { get; set; } = "";
    [ObservableProperty] public partial bool IsTimelineExpanded { get; set; } = true;
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> Monitor0 { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> Monitor1 { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> Monitor2 { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<ChartPoint> Monitor3 { get; set; } = [];
    [ObservableProperty] public partial string Monitor0Name { get; set; } = "";
    [ObservableProperty] public partial string Monitor1Name { get; set; } = "";
    [ObservableProperty] public partial string Monitor2Name { get; set; } = "";
    [ObservableProperty] public partial string Monitor3Name { get; set; } = "";

    partial void OnIsPlayingChanged(bool value) => IsPaused = !value;

    [RelayCommand] private void TogglePlay() => IsPlaying = !IsPlaying;
    [RelayCommand] private void ToggleTimeline() => IsTimelineExpanded = !IsTimelineExpanded;

    [RelayCommand]
    private void GoLive()
    {
        IsReview = false;
        ScrubValue = 1;
        _framesDirty = true;
        UpdateTimeTexts();
    }

    [RelayCommand]
    private void GoStart() => Scrub(0);

    /// <summary>Called by the scrubber: moves the view to a point in the recorded history.</summary>
    public void Scrub(double value)
    {
        int n = Engine.History.Count;
        if (value >= 0.997 || n < 2)
        {
            GoLive();
            return;
        }
        IsReview = true;
        _reviewPos = Math.Clamp(value, 0, 1) * (n - 1);
        ScrubValue = Math.Clamp(value, 0, 1);
        _framesDirty = true;
        UpdateTimeTexts();
    }

    private static string Clock(double seconds)
    {
        int s = (int)Math.Max(0, seconds);
        return string.Format(Inv, "{0:00}:{1:00}", s / 60, s % 60);
    }

    private void UpdateTimeTexts()
    {
        var h = Engine.History;
        double live = Engine.SimTime;
        if (IsReview && h.Count > 0)
        {
            double t = h[Math.Clamp((int)_reviewPos, 0, h.Count - 1)].Time;
            SimTimeText = "T+ " + Clock(t);
            ReviewText = "REVIEW  -" + Clock(live - t);
        }
        else
        {
            SimTimeText = "T+ " + Clock(live);
            ReviewText = IsPlaying ? "LIVE" : "PAUSED";
        }
        HistoryText = h.Count > 0 ? "T+ " + Clock(h[0].Time) : "";
    }

    // ---- operating conditions ------------------------------------------------------------

    [ObservableProperty] public partial int ConditionIndex { get; set; }
    [ObservableProperty] public partial double Ambient { get; set; } = 25;
    [ObservableProperty] public partial double Airflow { get; set; } = 0.5;
    [ObservableProperty] public partial double LoadPercent { get; set; } = 100;
    [ObservableProperty] public partial int HeatsinkIndex { get; set; }
    [ObservableProperty] public partial string AmbientText { get; set; } = "";
    [ObservableProperty] public partial string AirflowText { get; set; } = "";
    [ObservableProperty] public partial string LoadText { get; set; } = "";
    [ObservableProperty] public partial string ConditionBNote { get; set; } = "";
    [ObservableProperty] public partial string ConditionTitle { get; set; } = "CONDITION A";

    public string[] HeatsinkNames => Conditions.HeatsinkNames;

    partial void OnConditionIndexChanged(int value)
    {
        if (_syncing) return;
        PullConditions();
    }

    private void PullConditions()
    {
        var c = ConditionIndex == 1 ? CondB : CondA;
        _syncing = true;
        Ambient = c.Ambient;
        Airflow = c.Airflow;
        LoadPercent = c.Load * 100;
        HeatsinkIndex = c.Heatsink;
        _syncing = false;
        ConditionTitle = ConditionIndex == 1 ? "CONDITION B" : "CONDITION A";
        UpdateConditionTexts();
    }

    private void UpdateConditionTexts()
    {
        AmbientText = string.Format(Inv, "{0:0.0} °C", Ambient);
        AirflowText = string.Format(Inv, "{0:0.0} m/s", Airflow);
        LoadText = string.Format(Inv, "{0:0} %", LoadPercent);
    }

    partial void OnAmbientChanged(double value) => PushConditions();
    partial void OnAirflowChanged(double value) => PushConditions();
    partial void OnLoadPercentChanged(double value) => PushConditions();
    partial void OnHeatsinkIndexChanged(int value) => PushConditions();

    private void PushConditions()
    {
        UpdateConditionTexts();
        if (_syncing || HeatsinkIndex < 0) return;
        bool b = ConditionIndex == 1;
        var c = b ? CondB : CondA;
        c.Ambient = Ambient;
        c.Airflow = Airflow;
        c.Load = LoadPercent / 100.0;
        c.Heatsink = HeatsinkIndex;
        (b ? Engine.B : Engine.A).SetConditions(c);
        OnPropertyChanged(nameof(CondA));
    }

    // ---- status and drawers --------------------------------------------------------------

    [ObservableProperty] public partial string HoverText { get; set; } = "Move over the board to read temperatures";
    [ObservableProperty] public partial double HoverTemp { get; set; } = double.NaN;
    [ObservableProperty] public partial bool IsExplorerOpen { get; set; }
    [ObservableProperty] public partial bool IsInspectorOpen { get; set; }
    [ObservableProperty] public partial bool IsScrimVisible { get; set; }

    partial void OnIsExplorerOpenChanged(bool value)
    {
        if (value) IsInspectorOpen = false;
        IsScrimVisible = IsExplorerOpen || IsInspectorOpen;
    }

    partial void OnIsInspectorOpenChanged(bool value)
    {
        if (value) IsExplorerOpen = false;
        IsScrimVisible = IsExplorerOpen || IsInspectorOpen;
    }

    [RelayCommand] private void ToggleExplorer() => IsExplorerOpen = !IsExplorerOpen;
    [RelayCommand] private void ToggleInspector() => IsInspectorOpen = !IsInspectorOpen;

    [RelayCommand]
    private void CloseDrawers()
    {
        IsExplorerOpen = false;
        IsInspectorOpen = false;
    }

    public void SetHover(string text, double temp)
    {
        HoverText = text;
        HoverTemp = temp;
    }

    // ---- main loop -----------------------------------------------------------------------

    private void Tick()
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Min(0.15, now - _last);
        _last = now;
        _tick++;
        bool changed = _framesDirty;
        if (IsPlaying)
        {
            double sim = dt * SimRate * Speeds[Math.Clamp(SpeedIndex, 0, 3)];
            if (IsReview)
            {
                _reviewPos += sim / ThermalEngine.SnapshotInterval;
                int n = Engine.History.Count;
                if (_reviewPos >= n - 1) GoLive();
                else ScrubValue = _reviewPos / Math.Max(1, n - 1);
            }
            else Engine.Advance(sim, 12);
            changed = true;
        }
        if (changed)
        {
            Engine.BuildFrames(IsReview ? (int)_reviewPos : -1);
            _framesDirty = false;
            if (AutoScale)
            {
                _syncing = true;
                double lo = Math.Floor(Engine.FrameA.Min - 1), hi = Math.Max(lo + 4, Math.Ceiling(Engine.FrameA.Max + 1));
                ScaleMin += (lo - ScaleMin) * 0.2;
                ScaleMax += (hi - ScaleMax) * 0.2;
                _syncing = false;
            }
            FrameVersion++;
        }
        FrameUpdated?.Invoke();
        if (_tick % 4 == 0) UpdateTimeTexts();
        if (_tick % 8 == 0) RefreshReadouts();
        if (_tick % 16 == 0 && changed) RefreshCharts();
    }

    private void RefreshTreeTemps()
    {
        foreach (var g in ComponentGroups)
        {
            double max = double.MinValue;
            int worst = 0;
            foreach (var n in g.Children)
            {
                var c = n.Component!;
                double t = Engine.TempOf(c);
                int level = Theme.StatusLevel(t, c.TMax);
                string text = t.ToString("0.0", Inv);
                if (n.TempText != text) n.TempText = text;
                var brush = Theme.B(Theme.StatusColor(level));
                if (!ReferenceEquals(n.StatusBrush, brush)) n.StatusBrush = brush;
                if (t > max) max = t;
                if (level > worst) worst = level;
            }
            string gt = max.ToString("0.0", Inv);
            if (g.TempText != gt) g.TempText = gt;
            var gb = Theme.B(Theme.StatusColor(worst));
            if (!ReferenceEquals(g.StatusBrush, gb)) g.StatusBrush = gb;
        }
    }

    private void RefreshSelection()
    {
        var c = SelectedComponent;
        if (c == null)
        {
            SelTemp = double.NaN;
            return;
        }
        double t = Engine.TempOf(c), tb = Engine.BoardTempAt(c), amb = Engine.A.Cond.Ambient;
        int level = Theme.StatusLevel(t, c.TMax);
        SelTemp = t;
        SelTempText = t.ToString("0.0", Inv);
        SelStatusText = Theme.StatusName(level);
        SelStatusBrush = Theme.B(Theme.StatusColor(level));
        SelRiseText = string.Format(Inv, "+{0:0.0} °C over ambient", Math.Max(0, t - amb));
        SelPower = FormatPower(Engine.PowerOf(c)) + " now";
        SelBoardTemp = string.Format(Inv, "{0:0.0} °C", tb);
        SelBulletValue = Math.Clamp(t, 0, SelBulletMax);
        double head = c.TMax - t;
        SelHeadroomText = head >= 0
            ? string.Format(Inv, "{0:0.0} °C headroom", head)
            : string.Format(Inv, "{0:0.0} °C over rating", -head);
        double used = (t - amb) / Math.Max(1, c.TMax - amb) * 100;
        SelHeadroomNote = string.Format(Inv, "{0:0} % of the allowed rise used · limit {1:0} °C", Math.Max(0, used), c.TMax);
    }

    private void RefreshReadouts()
    {
        RefreshTreeTemps();
        RefreshSelection();
        var d = Design;
        double total = 0, hottest = double.MinValue;
        PcbComponent? hot = null;
        int over = 0;
        foreach (var c in d.Components)
        {
            total += Engine.PowerOf(c);
            double t = Engine.TempOf(c);
            if (t > hottest)
            {
                hottest = t;
                hot = c;
            }
            if (t >= c.TMax * 0.85) over++;
        }
        SumMaxText = string.Format(Inv, "{0:0.0} °C", Engine.FrameA.Max);
        SumMinText = string.Format(Inv, "{0:0.0} °C", Engine.FrameA.Min);
        SumPowerText = string.Format(Inv, "{0:0.00} W", total);
        SumHottestText = hot == null ? "" : string.Format(Inv, "{0}  {1:0.0} °C", hot.Ref, hottest);
        SumHottestNote = hot?.Description ?? "";
        SumCountText = $"{d.Components.Count} parts · {Engine.Layout.Nodes.Length} thermal nodes";
        SumOverText = over == 0 ? "All parts within 85 % of rating" : $"{over} part{(over == 1 ? "" : "s")} above 85 % of rating";
    }

    private void RefreshCharts()
    {
        var h = Engine.History;
        if (h.Count == 0) return;
        int end = IsReview ? Math.Clamp((int)_reviewPos, 0, h.Count - 1) : h.Count - 1;
        int start = Math.Max(0, end - 149);
        int step = Math.Max(1, (int)Math.Ceiling((end - start + 1) / 50.0));
        var idx = new List<int>();
        for (int i = end; i >= start; i -= step) idx.Add(i);
        idx.Reverse();
        double tEnd = h[end].Time;
        string Label(int i) => string.Format(Inv, "{0:0}s", h[i].Time - tEnd);

        IReadOnlyList<ChartPoint> Series(PcbComponent? c, bool board = false)
        {
            if (c == null) return [];
            var list = new List<ChartPoint>(idx.Count);
            foreach (int i in idx)
                list.Add(new ChartPoint(Label(i), Math.Round(board ? Engine.HistoryBoardTemp(h[i], c) : Engine.HistoryTemp(h[i], c), 2)));
            return list;
        }

        Monitor0 = Series(_monitors[0]);
        Monitor1 = Series(_monitors[1]);
        Monitor2 = Series(_monitors[2]);
        Monitor3 = Series(_monitors[3]);
        Monitor0Name = _monitors[0]?.Ref ?? "";
        Monitor1Name = _monitors[1]?.Ref ?? "";
        Monitor2Name = _monitors[2]?.Ref ?? "";
        Monitor3Name = _monitors[3]?.Ref ?? "";
        InspectorSeries = Series(SelectedComponent);
        InspectorBoardSeries = Series(SelectedComponent, true);
    }
}
