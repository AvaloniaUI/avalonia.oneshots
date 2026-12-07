using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RefineryConsole.Models;
using RefineryConsole.Rendering;
using RefineryConsole.Simulation;

namespace RefineryConsole.ViewModels;

public partial class ScenarioRow : ObservableObject
{
    public ScenarioRow(ScenarioInfo info, Action<ScenarioRow> pick)
    {
        Info = info;
        Command = new RelayCommand(() => pick(this));
    }

    public ScenarioInfo Info { get; }
    public string Code => Info.Code;
    public string Name => Info.Name;
    public string Description => Info.Description;
    public IRelayCommand Command { get; }
    [ObservableProperty] public partial bool IsActive { get; set; }
}

public partial class MainViewModel : ViewModelBase
{
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private double _lastSeconds, _acc, _toastLeft;
    private double _speed = 1;
    private bool _internalReplay;
    private long _alarmVersion = -1, _alarmStep = -1;

    public MainViewModel()
    {
        Context = new ConsoleContext();
        Historian = new HistorianViewModel(Context);
        Historian.Notify += Toast;
        Inspector = new InspectorViewModel(Context, t => Historian.AddTag(t));
        Tanks = new TankFarmViewModel(Context, e => Context.Select(e));
        Flows = new FlowsViewModel(Context);

        Tabs = new ObservableCollection<Option>
        {
            new("PROCESS", SetTab, 0) { IsActive = true }, new("ISOMETRIC", SetTab, 1), new("TANK FARM", SetTab, 2),
            new("HISTORIAN", SetTab, 3), new("FLOWS", SetTab, 4)
        };
        foreach (var a in Context.Plant.Areas)
        {
            Areas.Add(new AreaNode(a, GoToArea, GoToEquipment));
            AreaTiles.Add(new AreaTile(a, GoToArea));
            Comm.Add(new CommNode(a));
        }
        foreach (var s in Simulator.Scenarios) Scenarios.Add(new ScenarioRow(s, PickScenario) { IsActive = s.Id == ScenarioId.Stable });
        Speeds = new ObservableCollection<Option>
        {
            new("x1", SetSpeed, 1.0) { IsActive = true }, new("x4", SetSpeed, 4.0), new("x12", SetSpeed, 12.0), new("x30", SetSpeed, 30.0)
        };
        Filters = new ObservableCollection<Option>
        {
            new("CRITICAL", ToggleFilter) { IsActive = true }, new("WARNING", ToggleFilter) { IsActive = true },
            new("ADVISORY", ToggleFilter) { IsActive = true }, new("ACTIVE ONLY", ToggleFilter)
        };

        Context.SelectionChanged += OnSelection;
        UpdateAll(true);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => OnTimer();
        _timer.Start();
    }

    public ConsoleContext Context { get; }
    public HistorianViewModel Historian { get; }
    public InspectorViewModel Inspector { get; }
    public TankFarmViewModel Tanks { get; }
    public FlowsViewModel Flows { get; }

    public ObservableCollection<Option> Tabs { get; }
    public ObservableCollection<AreaNode> Areas { get; } = new();
    public ObservableCollection<AreaTile> AreaTiles { get; } = new();
    public ObservableCollection<CommNode> Comm { get; } = new();
    public ObservableCollection<AlarmRow> Alarms { get; } = new();
    public ObservableCollection<Option> Filters { get; }
    public ObservableCollection<ScenarioRow> Scenarios { get; } = new();
    public ObservableCollection<Option> Speeds { get; }

    /// <summary>Ask the view to fit the diagrams again, after a layout change.</summary>
    public event Action? FitRequested;

    // workspace
    [ObservableProperty] public partial bool IsProcess { get; set; } = true;
    [ObservableProperty] public partial bool IsIso { get; set; }
    [ObservableProperty] public partial bool IsTanks { get; set; }
    [ObservableProperty] public partial bool IsHistorian { get; set; }
    [ObservableProperty] public partial bool IsFlows { get; set; }
    [ObservableProperty] public partial bool DockVisible { get; set; } = true;
    [ObservableProperty] public partial bool DockOpen { get; set; } = true;
    [ObservableProperty] public partial string DockToggleText { get; set; } = "HIDE TREND DOCK";

    // layout
    [ObservableProperty] public partial bool IsPanoramic { get; set; }
    [ObservableProperty] public partial string PanoramaText { get; set; } = "PANORAMA";
    [ObservableProperty] public partial bool NavOpen { get; set; }
    [ObservableProperty] public partial bool SimOpen { get; set; }
    [ObservableProperty] public partial bool AlarmsOpen { get; set; }
    [ObservableProperty] public partial bool InspectorOpen { get; set; }
    [ObservableProperty] public partial double InspectorWidth { get; set; } = 344;
    [ObservableProperty] public partial double SheetHeight { get; set; } = 330;
    [ObservableProperty] public partial double DockHeight { get; set; } = 196;

    // header
    [ObservableProperty] public partial string ClockText { get; set; } = "";
    [ObservableProperty] public partial string DateText { get; set; } = "";
    [ObservableProperty] public partial string ModeText { get; set; } = "LIVE";
    [ObservableProperty] public partial IBrush ModeBrush { get; set; } = Pal.Blue;
    [ObservableProperty] public partial string ScenarioText { get; set; } = "";
    [ObservableProperty] public partial string ThroughputText { get; set; } = "";

    // annunciator
    [ObservableProperty] public partial string CritText { get; set; } = "0";
    [ObservableProperty] public partial string WarnText { get; set; } = "0";
    [ObservableProperty] public partial string AdvText { get; set; } = "0";
    [ObservableProperty] public partial string UnackText { get; set; } = "0";
    [ObservableProperty] public partial bool HasCritical { get; set; }
    [ObservableProperty] public partial bool HasWarning { get; set; }
    [ObservableProperty] public partial bool HasUnacked { get; set; }
    [ObservableProperty] public partial string LatestText { get; set; } = "";
    [ObservableProperty] public partial IBrush LatestBrush { get; set; } = Pal.Ink2;
    [ObservableProperty] public partial string CommText { get; set; } = "";
    [ObservableProperty] public partial IBrush CommBrush { get; set; } = Pal.Blue;
    [ObservableProperty] public partial string AlarmCountText { get; set; } = "";

    // simulation panel
    [ObservableProperty] public partial bool Paused { get; set; }
    [ObservableProperty] public partial string PauseText { get; set; } = "PAUSE";
    [ObservableProperty] public partial bool IsReplay { get; set; }
    [ObservableProperty] public partial double ReplayMin { get; set; }
    [ObservableProperty] public partial double ReplayMax { get; set; } = 1;
    [ObservableProperty] public partial double ReplayValue { get; set; }
    [ObservableProperty] public partial string ReplayText { get; set; } = "";
    [ObservableProperty] public partial string ScenarioClock { get; set; } = "";

    // drag and toast
    [ObservableProperty] public partial bool IsDragging { get; set; }
    [ObservableProperty] public partial string DragText { get; set; } = "";
    [ObservableProperty] public partial double DragLeft { get; set; }
    [ObservableProperty] public partial double DragTop { get; set; }
    [ObservableProperty] public partial bool DropHot { get; set; }
    [ObservableProperty] public partial bool ToastVisible { get; set; }
    [ObservableProperty] public partial string ToastText { get; set; } = "";

    // ------------------------------------------------------------------ time

    private void OnTimer()
    {
        double now = _watch.Elapsed.TotalSeconds;
        double dt = Math.Min(now - _lastSeconds, 0.6);
        _lastSeconds = now;
        if (_toastLeft > 0 && (_toastLeft -= dt) <= 0) ToastVisible = false;
        if (IsFlows) Flows.Refresh();
        if (Paused) return;
        _acc += dt * _speed;
        int n = (int)_acc;
        if (n <= 0) return;
        _acc -= n;
        if (IsReplay)
        {
            long step = Context.ViewStep + n;
            if (step >= Context.Sim.Latest) GoLive();
            else
            {
                Context.SetView(step, true);
                UpdateAll(false);
            }
        }
        else
        {
            for (int i = 0; i < Math.Min(n, 40); i++) Context.Sim.Advance();
            Context.SetView(Context.Sim.Latest, false);
            UpdateAll(false);
        }
    }

    private void SetSpeed(Option o)
    {
        foreach (var s in Speeds) s.IsActive = s == o;
        _speed = (double)o.Value!;
    }

    [RelayCommand]
    private void TogglePause()
    {
        Paused = !Paused;
        PauseText = Paused ? "RESUME" : "PAUSE";
        UpdateHeader();
    }

    [RelayCommand]
    private void Reset()
    {
        Context.Sim.Reset();
        IsReplay = false;
        Historian.Shared.EndOffset = 0;
        Context.SetView(Context.Sim.Latest, false);
        Historian.Shared.Raise();
        UpdateAll(true);
        Toast("SIMULATION RESET: SIX HOURS OF HISTORY REBUILT");
    }

    private void PickScenario(ScenarioRow row)
    {
        foreach (var s in Scenarios) s.IsActive = s == row;
        if (IsReplay) GoLive();
        Context.Sim.SetScenario(row.Info.Id);
        Context.Refresh();
        UpdateAll(true);
        Toast("SCENARIO " + row.Code + " STARTED: " + row.Name);
    }

    partial void OnReplayValueChanged(double value)
    {
        if (_internalReplay) return;
        long step = (long)Math.Round(value);
        if (step >= Context.Sim.Latest) GoLive();
        else EnterReplay(step);
    }

    private void EnterReplay(long step)
    {
        IsReplay = true;
        Context.SetView(step, true);
        UpdateAll(true);
    }

    [RelayCommand]
    private void GoLive()
    {
        IsReplay = false;
        Context.SetView(Context.Sim.Latest, false);
        UpdateAll(true);
    }

    [RelayCommand] private void StepBack() => EnterReplay(Context.ViewStep - 15);

    [RelayCommand]
    private void StepForward()
    {
        if (Context.ViewStep + 15 >= Context.Sim.Latest) GoLive();
        else EnterReplay(Context.ViewStep + 15);
    }

    // ------------------------------------------------------------------ workspaces and layout

    private void SetTab(Option o)
    {
        int i = (int)o.Value!;
        foreach (var t in Tabs) t.IsActive = t == o;
        IsProcess = i == 0; IsIso = i == 1; IsTanks = i == 2; IsHistorian = i == 3; IsFlows = i == 4;
        UpdateDock();
        NavOpen = false;
        // the charts of a workspace are refreshed only while it is on screen
        Dispatcher.UIThread.Post(() => { Context.Refresh(); UpdateAll(true); }, DispatcherPriority.Background);
    }

    private void UpdateDock()
    {
        DockVisible = DockOpen && (IsProcess || IsIso);
        DockToggleText = DockOpen ? "HIDE TREND DOCK" : "SHOW TREND DOCK";
    }

    [RelayCommand]
    private void ToggleDock()
    {
        DockOpen = !DockOpen;
        UpdateDock();
    }

    [RelayCommand] private void ToggleNav() => NavOpen = !NavOpen;
    [RelayCommand]
    private void ToggleSim()
    {
        SimOpen = !SimOpen;
        if (SimOpen) AlarmsOpen = false;
    }

    [RelayCommand]
    private void ToggleAlarms()
    {
        AlarmsOpen = !AlarmsOpen;
        if (AlarmsOpen)
        {
            SimOpen = false;
            UpdateAlarms(true);
        }
    }

    [RelayCommand]
    private void TogglePanorama()
    {
        IsPanoramic = !IsPanoramic;
        PanoramaText = IsPanoramic ? "EXIT PANORAMA" : "PANORAMA";
        if (IsPanoramic)
        {
            NavOpen = false; SimOpen = false; AlarmsOpen = false;
            SetTab(Tabs[0]);
        }
        Dispatcher.UIThread.Post(() => FitRequested?.Invoke(), DispatcherPriority.Background);
    }

    [RelayCommand] private void CloseInspector() => InspectorOpen = false;

    [RelayCommand]
    private void Overview()
    {
        if (!IsProcess && !IsIso) SetTab(Tabs[0]);
        NavOpen = false;
        FitRequested?.Invoke();
    }

    private void GoToArea(Area a)
    {
        if (!IsProcess) SetTab(Tabs[0]);
        NavOpen = false;
        Context.Navigate(a.Bounds);
    }

    private void GoToEquipment(Equipment e)
    {
        Context.Select(e);
        if (!IsProcess && !IsIso && !(IsTanks && e.Tank != null)) SetTab(Tabs[0]);
        NavOpen = false;
        if (IsProcess) Context.Navigate(e.Bounds.Inflate(new Thickness(230, 150)));
    }

    private void OnSelection()
    {
        var e = Context.Selected;
        Inspector.OnSelection();
        Tanks.OnSelection();
        InspectorOpen = e != null;
        foreach (var a in Areas)
        {
            foreach (var n in a.Items) n.IsSelected = n.Equipment == e;
            if (e != null && a.Area == e.Area) a.IsExpanded = true;
        }
    }

    // ------------------------------------------------------------------ alarms

    private void ToggleFilter(Option o)
    {
        o.IsActive = !o.IsActive;
        UpdateAlarms(true);
    }

    [RelayCommand]
    private void AckAll()
    {
        Context.Sim.AckAll();
        Context.Refresh();
        UpdateAll(true);
    }

    private void Ack(AlarmEvent ev)
    {
        Context.Sim.Ack(ev);
        Context.Refresh();
        UpdateAll(true);
    }

    private void GoToAlarm(AlarmEvent ev)
    {
        AlarmsOpen = false;
        if (ev.Equipment != null) GoToEquipment(ev.Equipment);
        else if (ev.Area != null) GoToArea(ev.Area);
    }

    private void UpdateAlarms(bool force)
    {
        if (!AlarmsOpen) return;
        if (!force && _alarmVersion == Context.Sim.EventVersion && _alarmStep == Context.ViewStep) return;
        if (!force && _alarmVersion == Context.Sim.EventVersion && !Context.Replay) return;
        _alarmVersion = Context.Sim.EventVersion;
        _alarmStep = Context.ViewStep;
        Alarms.Clear();
        bool crit = Filters[0].IsActive, warn = Filters[1].IsActive, adv = Filters[2].IsActive, activeOnly = Filters[3].IsActive;
        var ev = Context.Sim.Events;
        for (int i = ev.Count - 1; i >= 0 && Alarms.Count < 120; i--)
        {
            var e = ev[i];
            if (e.Step > Context.ViewStep) continue;
            if (e.Severity == Severity.Critical && !crit) continue;
            if (e.Severity == Severity.Warning && !warn) continue;
            if (e.Severity == Severity.Advisory && !adv) continue;
            if (activeOnly && !e.ActiveAt(Context.ViewStep)) continue;
            Alarms.Add(new AlarmRow(e, Context, Ack, GoToAlarm));
        }
        AlarmCountText = Alarms.Count + " EVENTS SHOWN";
    }

    // ------------------------------------------------------------------ refresh

    private void UpdateHeader()
    {
        var t = Context.Time;
        ClockText = t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        DateText = t.ToString("dd MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant();
        ModeText = IsReplay ? "REPLAY" : Paused ? "PAUSED" : "LIVE";
        ModeBrush = IsReplay ? Pal.Amber : Paused ? Pal.Ink3 : Pal.Blue;
        var sc = Simulator.Scenarios.First(s => s.Id == Context.Sim.Scenario);
        ScenarioText = sc.Code + "  " + sc.Name;
        var fi = Context.Plant.Tag["FI-101"];
        ThroughputText = "CHARGE " + fi.Text(Context.V(fi)) + " m³/h";
        double m = Context.Sim.ScenarioMinutes;
        ScenarioClock = "T+ " + ((int)m).ToString("00", CultureInfo.InvariantCulture) + ":" + ((int)(m * 60) % 60).ToString("00", CultureInfo.InvariantCulture) + " min";
    }

    private void UpdateAnnunciator()
    {
        CritText = Context.Critical.ToString(CultureInfo.InvariantCulture);
        WarnText = Context.Warning.ToString(CultureInfo.InvariantCulture);
        AdvText = Context.Advisory.ToString(CultureInfo.InvariantCulture);
        UnackText = Context.Unacked.ToString(CultureInfo.InvariantCulture);
        HasCritical = Context.Critical > 0;
        HasWarning = Context.Warning > 0;
        HasUnacked = Context.Unacked > 0;

        var latest = Context.Latest;
        if (latest != null)
        {
            LatestText = Fmt.T(Context.Sim.TimeAt(latest.Step)) + "  " + latest.Source + "  " + latest.Message;
            LatestBrush = Pal.Sev(latest.Severity);
        }
        else
        {
            AlarmEvent? last = null;
            for (int i = Context.Sim.Events.Count - 1; i >= 0; i--)
                if (Context.Sim.Events[i].Step <= Context.ViewStep) { last = Context.Sim.Events[i]; break; }
            LatestText = last == null ? "NO EVENTS" : Fmt.T(Context.Sim.TimeAt(last.Step)) + "  " + last.Source + "  " + last.Message;
            LatestBrush = Pal.Ink2;
        }

        int ok = 0;
        foreach (var c in Comm)
        {
            bool fault = Context.CommFault(c.Area);
            if (!fault) ok++;
            c.Brush = fault ? Pal.Amber : Pal.Blue;
            c.Text = fault ? "LOST" : "OK";
        }
        CommText = "COMM " + ok + "/" + Comm.Count;
        CommBrush = ok == Comm.Count ? Pal.Blue : Pal.Amber;

        foreach (var tile in AreaTiles)
        {
            if (Context.TryAlarm(tile.Area, out var sev, out _) && sev != Severity.Advisory)
            {
                tile.Fill = Pal.Sev(sev);
                tile.Fore = Pal.Ivory;
            }
            else
            {
                tile.Fill = Brushes.Transparent;
                tile.Fore = Pal.Ink;
            }
        }
    }

    private void UpdateNavigator()
    {
        foreach (var a in Areas)
        {
            a.StatusBrush = Context.TryAlarm(a.Area, out var sev, out _) && sev != Severity.Advisory ? Pal.Sev(sev) : Pal.Blue;
            var k = a.Area.KeyTag;
            a.KeyText = k == null ? "" : k.Text(Context.V(k)) + " " + k.Unit;
            if (!a.IsExpanded) continue;
            foreach (var n in a.Items)
                n.StateBrush = Context.TryAlarm(n.Equipment, out var es, out _) && es != Severity.Advisory
                    ? Pal.Sev(es) : Fmt.StateBrush(Context.State(n.Equipment));
        }
    }

    private void UpdateReplay()
    {
        _internalReplay = true;
        ReplayMin = Context.Sim.Oldest;
        ReplayMax = Context.Sim.Latest;
        ReplayValue = Context.ViewStep;
        _internalReplay = false;
        long back = (Context.Sim.Latest - Context.ViewStep) * (long)Simulator.StepSeconds;
        ReplayText = IsReplay
            ? Fmt.T(Context.Time) + "   " + (back / 60).ToString(CultureInfo.InvariantCulture) + " MIN BEHIND LIVE"
            : Fmt.T(Context.Time) + "   AT LIVE";
    }

    private void UpdateAll(bool force)
    {
        UpdateHeader();
        UpdateAnnunciator();
        UpdateNavigator();
        UpdateReplay();
        Inspector.Refresh();
        Historian.Refresh();
        if (IsTanks || force) Tanks.Refresh();
        if (IsFlows || force) Flows.Refresh();
        UpdateAlarms(force);
    }

    // ------------------------------------------------------------------ tag drag and messages

    public void BeginDrag(Tag tag)
    {
        DragText = tag.Id + "  " + tag.Description.ToUpperInvariant();
        IsDragging = true;
    }

    public void MoveDrag(double x, double y, bool hot)
    {
        DragLeft = x;
        DragTop = y;
        DropHot = hot;
    }

    public void EndDrag(Tag? tag, bool dropped)
    {
        IsDragging = false;
        DropHot = false;
        if (tag == null || !dropped) return;
        if (!DockOpen) ToggleDock();
        Historian.AddTag(tag, true);
    }

    public void Toast(string text)
    {
        ToastText = text;
        ToastVisible = true;
        _toastLeft = 3.2;
    }
}
