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
using InfusionPumpSim.Services;
using InfusionPumpSim.Simulation;

namespace InfusionPumpSim.ViewModels;

/// <summary>
/// Drives the simulated device: owns the simulation, ticks it on the UI thread and exposes
/// everything the touchscreen shows. All data is generated locally.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    private static readonly double[] Speeds = { 1, 20, 60, 300 };
    private const int MaxChartPoints = 64;

    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private double _lastTick;
    private double _slowAcc = 1;
    private double _chartAcc = 1;
    private double _toneAcc = 10;
    private double _pulseLeft;
    private int _eventsRev = -1;
    private int _historyRev = -1;
    private int _alarmRaised;
    private bool _syncing;
    private int _scrubSample;
    private Alarm? _shownAlarm;
    private Alarm? _bannerAlarm;
    private string _entry = "";

    public PumpSimulation Sim { get; } = new();
    public ChannelViewModel ChannelA { get; }
    public ChannelViewModel ChannelB { get; }

    public string[] ScreenNames { get; } = { "Channels", "Profile", "Monitor", "Device", "Sim" };
    public string[] ChannelNames { get; } = { "Channel A", "Channel B" };
    public string[] SpeedNames { get; } = { "1x", "20x", "60x", "300x" };
    public string[] FieldNames { get; } = { "Stage rate", "Stage time", "Reservoir" };
    public string[] ModeNames { get; } = { "Portrait", "Landscape" };

    public ObservableCollection<EventItem> Events { get; } = new();
    public ObservableCollection<EventItem> SubsystemEvents { get; } = new();
    public ObservableCollection<ScenarioOption> Scenarios { get; } = new();
    public ObservableCollection<DemoProfileOption> DemoProfileOptions { get; } = new();
    public ObservableCollection<FluidOption> Fluids { get; } = new();
    public ObservableCollection<SubsystemViewModel> Subsystems { get; } = new();
    public ObservableCollection<TelemetryRow> Telemetry { get; } = new();

    // Navigation and device state
    [ObservableProperty] private int _selectedScreen;
    [ObservableProperty] private int _selectedChannelIndex;
    [ObservableProperty] private ChannelViewModel _selectedChannel;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private string _runLabel = "START";
    [ObservableProperty] private string _clockText = "08:00";
    [ObservableProperty] private string _sessionText = "T+0:00";
    [ObservableProperty] private string _scenarioName = "Normal operation";
    [ObservableProperty] private string _batteryText = "100%";
    [ObservableProperty] private string _powerText = "Mains";
    [ObservableProperty] private double _batteryFill = 24;
    [ObservableProperty] private double _batteryBar = 100;
    [ObservableProperty] private IBrush _batteryBrush = Palette.Teal;
    [ObservableProperty] private bool _onMains = true;
    [ObservableProperty] private IBrush _powerLed = Palette.Teal;
    [ObservableProperty] private IBrush _runLed = Palette.LedOff;
    [ObservableProperty] private IBrush _alarmLed = Palette.LedOff;
    [ObservableProperty] private IBrush _sensorLed = Palette.Teal;
    [ObservableProperty] private bool _alarmBlink;
    [ObservableProperty] private string _alarmStatusText = "No alarms";
    [ObservableProperty] private bool _isLandscape = true;
    [ObservableProperty] private int _modeIndex = 1;
    [ObservableProperty] private bool _soundOn;
    [ObservableProperty] private bool _tonePulse;
    [ObservableProperty] private string _soundLabel = "Sound off";
    [ObservableProperty] private string _soundNote = "";
    [ObservableProperty] private int _speedIndex = 2;

    // Alarm overlay
    [ObservableProperty] private bool _hasAlarm;
    [ObservableProperty] private bool _alarmCritical;
    [ObservableProperty] private string _alarmBadge = "";
    [ObservableProperty] private string _alarmTitle = "";
    [ObservableProperty] private string _alarmDetail = "";
    [ObservableProperty] private string _alarmContext = "";
    [ObservableProperty] private string _alarmSource = "";
    [ObservableProperty] private string _alarmTime = "";
    [ObservableProperty] private string _alarmAction = "";
    [ObservableProperty] private string _alarmOthers = "";
    [ObservableProperty] private IBrush _alarmBrush = Palette.Red;
    [ObservableProperty] private IBrush _alarmSoftBrush = Palette.RedSoft;
    [ObservableProperty] private IBrush _alarmInk = Palette.RedInk;
    [ObservableProperty] private bool _hasBanner;
    [ObservableProperty] private string _bannerText = "";
    [ObservableProperty] private string _bannerAction = "";
    [ObservableProperty] private IBrush _bannerBrush = Palette.Red;
    [ObservableProperty] private IBrush _bannerSoftBrush = Palette.RedSoft;
    [ObservableProperty] private IBrush _bannerInk = Palette.RedInk;

    // History, scrubbing and the mini timeline
    [ObservableProperty] private List<HistoryPoint> _chartPoints = new();
    [ObservableProperty] private int _scrubIndex = -1;
    [ObservableProperty] private double _scrubValue;
    [ObservableProperty] private double _scrubMax = 1;
    [ObservableProperty] private double _scrubFraction = 1;
    [ObservableProperty] private bool _isLive = true;
    [ObservableProperty] private string _scrubTimeText = "";
    [ObservableProperty] private string _scrubModeText = "LIVE";
    [ObservableProperty] private double _scrubRateA;
    [ObservableProperty] private double _scrubRateB;
    [ObservableProperty] private double _scrubVolA;
    [ObservableProperty] private double _scrubVolB;
    [ObservableProperty] private double _scrubPresA;
    [ObservableProperty] private double _scrubPresB;
    [ObservableProperty] private IReadOnlyList<TimelineMark> _marks = Array.Empty<TimelineMark>();
    [ObservableProperty] private double _sessionSeconds = 1;

    // Equipment overview
    [ObservableProperty] private SubsystemViewModel? _selectedSubsystem;
    [ObservableProperty] private string _subsystemTitle = "";
    [ObservableProperty] private string _subsystemBlurb = "";
    [ObservableProperty] private string _subsystemState = "";
    [ObservableProperty] private IBrush _subsystemLed = Palette.Teal;
    [ObservableProperty] private string _sparkCaption = "";
    [ObservableProperty] private List<double> _sparkValues = new();
    [ObservableProperty] private IBrush _sparkBrush = Palette.Teal;
    [ObservableProperty] private bool _hasSubsystemEvents;

    // Profile editor keypad
    [ObservableProperty] private int _editField;
    [ObservableProperty] private string _entryDisplay = "0";
    [ObservableProperty] private string _entryUnit = "mL/h";
    [ObservableProperty] private string _entryHint = "";
    [ObservableProperty] private bool _isEntering;
    [ObservableProperty] private bool _isLimitsOpen;
    [ObservableProperty] private string _limitsLabel = "Show fluid and limits";

    public MainViewModel()
    {
        ChannelA = new ChannelViewModel(this, Sim.Channels[0], Palette.ChannelAColor, Palette.ChannelASoft);
        ChannelB = new ChannelViewModel(this, Sim.Channels[1], Palette.ChannelBColor, Palette.ChannelBSoft);
        _selectedChannel = ChannelA;
        ChannelA.IsSelected = true;

        Add(ScenarioKind.Normal, "All subsystems healthy. Clears any simulated fault.");
        Add(ScenarioKind.EmptyReservoir, "Channel A runs its reservoir dry within a few seconds.");
        Add(ScenarioKind.Obstruction, "Channel B line pressure climbs until delivery is held.");
        Add(ScenarioKind.LowBattery, "Mains is removed and the battery drains quickly.");
        Add(ScenarioKind.SensorDisconnect, "Channel A loses its flow sensor signal.");

        foreach (var p in DemoProfiles.All) DemoProfileOptions.Add(new DemoProfileOption { Profile = p });
        foreach (var f in new[] { "FX-210 Carrier", "NV-34 Lumen", "KT-88 Tracer", "OR-05 Rinse" })
            Fluids.Add(new FluidOption { Id = f });

        AddSubsystem("resA", "Reservoir A", "Reservoir A", "Fluid reservoir and spike connection for channel A.", 6, 66);
        AddSubsystem("driveA", "Peristaltic drive A", "Drive A", "Roller drive that meters channel A delivery.", 6, 216);
        AddSubsystem("sensA", "Line sensors A", "Sensors A", "Pressure, flow and air detection on the channel A line.", 6, 282);
        AddSubsystem("battery", "Battery pack", "Battery", "Internal pack that carries the device when mains is removed.", 6, 334);
        AddSubsystem("controller", "Controller", "Controller", "Supervises both channels, alarms and the display.", 232, 270);
        AddSubsystem("resB", "Reservoir B", "Reservoir B", "Fluid reservoir and spike connection for channel B.", 456, 66);
        AddSubsystem("driveB", "Peristaltic drive B", "Drive B", "Roller drive that meters channel B delivery.", 456, 216);
        AddSubsystem("sensB", "Line sensors B", "Sensors B", "Pressure, flow and air detection on the channel B line.", 456, 282);
        AddSubsystem("mains", "Mains supply", "Mains", "External power inlet and charger.", 456, 334);
        for (int i = 0; i < 4; i++) Telemetry.Add(new TelemetryRow());

        Sim.Speed = Speeds[_speedIndex];
        Sim.Warmup(46 * 60);
        _alarmRaised = Sim.AlarmRaisedCount;

        SelectSubsystem(Subsystems[1]);
        RefreshDemoProfiles();
        UpdateEntry();
        UpdateSoundText();
        Tick(0);

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Normal, OnTimer);
        _lastTick = _watch.Elapsed.TotalSeconds;
        _timer.Start();
    }

    private void Add(ScenarioKind kind, string blurb) =>
        Scenarios.Add(new ScenarioOption { Kind = kind, Title = PumpSimulation.ScenarioTitle(kind), Blurb = blurb });

    private void AddSubsystem(string key, string name, string shortName, string blurb, double x, double y) =>
        Subsystems.Add(new SubsystemViewModel { Key = key, Name = name, Short = shortName, Blurb = blurb, X = x, Y = y });

    private ChannelViewModel[] ChannelList => new[] { ChannelA, ChannelB };

    // ------------------------------------------------------------------ tick

    private void OnTimer(object? sender, EventArgs e)
    {
        double now = _watch.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastTick, 0, 0.25);
        _lastTick = now;
        Sim.Advance(dt);
        Tick(dt);
    }

    private void Tick(double dt)
    {
        ChannelA.Refresh(dt, Sim);
        ChannelB.Refresh(dt, Sim);

        IsRunning = Sim.Running;
        RunLabel = Sim.Running ? "PAUSE" : "START";
        ClockText = Fmt.Clock(Sim.Time);
        SessionText = Fmt.Session(Sim.Time);
        SessionSeconds = Math.Max(1, Sim.Time);
        ScenarioName = PumpSimulation.ScenarioTitle(Sim.Scenario);
        foreach (var s in Scenarios) s.IsActive = s.Kind == Sim.Scenario;

        OnMains = Sim.Mains;
        PowerText = Sim.Mains ? "Mains" : "Battery";
        BatteryText = Fmt.Num(Sim.Battery, "0") + "%";
        BatteryFill = Math.Max(2, 24 * Sim.Battery / 100.0);
        BatteryBar = Math.Max(3, Sim.Battery);
        BatteryBrush = Sim.Battery < 8 ? Palette.Red : Sim.Battery < 20 ? Palette.Amber : Palette.Teal;
        PowerLed = Sim.Mains ? Palette.Teal : Palette.Amber;
        RunLed = Sim.Running ? Palette.Teal : Palette.LedOff;
        SensorLed = Sim.Channels.All(c => c.SensorConnected) ? Palette.Teal : Palette.Red;

        UpdateAlarms(dt);

        if (_eventsRev != Sim.EventsRevision)
        {
            _eventsRev = Sim.EventsRevision;
            RebuildEvents();
        }

        _chartAcc += dt;
        if (_historyRev != Sim.HistoryRevision && (_chartAcc >= 0.5 || dt == 0))
        {
            _historyRev = Sim.HistoryRevision;
            _chartAcc = 0;
            RebuildCharts();
            RebuildSpark();
        }

        if (IsLive)
        {
            _syncing = true;
            ScrubFraction = 1;
            _syncing = false;
            UpdateScrubReadouts();
        }

        _slowAcc += dt;
        if (_slowAcc >= 0.25 || dt == 0)
        {
            _slowAcc = 0;
            RefreshSubsystems();
            if (!IsEntering) UpdateEntry();
        }

        if (_pulseLeft > 0)
        {
            _pulseLeft -= dt;
            if (_pulseLeft <= 0) TonePulse = false;
        }
    }

    // ---------------------------------------------------------------- alarms

    private void UpdateAlarms(double dt)
    {
        Alarm? top = null;
        Alarm? standing = null;
        int critical = 0, warning = 0, unacked = 0;
        foreach (var al in Sim.Alarms)
        {
            if (al.Severity == Severity.Critical) critical++;
            else warning++;
            if (al.Acknowledged)
            {
                if (standing == null || al.Severity > standing.Severity) standing = al;
                continue;
            }
            unacked++;
            if (top == null || al.Severity > top.Severity || (al.Severity == top.Severity && al.RaisedAt < top.RaisedAt))
                top = al;
        }

        AlarmLed = critical > 0 ? Palette.Red : warning > 0 ? Palette.Amber : Palette.LedOff;
        AlarmBlink = unacked > 0;
        int total = critical + warning;
        AlarmStatusText = total == 0 ? "No alarms"
            : critical > 0 ? (critical == 1 ? "1 alarm active" : critical + " alarms active")
            : (warning == 1 ? "1 warning active" : warning + " warnings active");

        // An acknowledged alarm stays on screen as a banner until its cause is cleared.
        _bannerAlarm = top == null ? standing : null;
        HasBanner = _bannerAlarm != null;
        if (_bannerAlarm != null)
        {
            bool crit = _bannerAlarm.Severity == Severity.Critical;
            var ch = _bannerAlarm.Channel >= 0 ? Sim.Channels[_bannerAlarm.Channel] : null;
            BannerText = (ch != null ? $"Channel {ch.Name}: " : "") + _bannerAlarm.Title;
            BannerAction = _bannerAlarm.Action;
            BannerBrush = crit ? Palette.Red : Palette.Amber;
            BannerSoftBrush = crit ? Palette.RedSoft : Palette.AmberSoft;
            BannerInk = crit ? Palette.RedInk : Palette.AmberInk;
        }

        _shownAlarm = top;
        HasAlarm = top != null;
        if (top != null)
        {
            bool crit = top.Severity == Severity.Critical;
            AlarmCritical = crit;
            AlarmBadge = crit ? "CRITICAL ALARM" : "WARNING";
            AlarmBrush = crit ? Palette.Red : Palette.Amber;
            AlarmSoftBrush = crit ? Palette.RedSoft : Palette.AmberSoft;
            AlarmInk = crit ? Palette.RedInk : Palette.AmberInk;
            AlarmTitle = top.Title;
            AlarmDetail = top.Detail;
            AlarmAction = top.Action;
            var ch = top.Channel >= 0 ? Sim.Channels[top.Channel] : null;
            AlarmSource = ch != null ? $"Channel {ch.Name} · {ch.FluidId}" : "Device power";
            AlarmTime = $"Raised {Fmt.Clock(top.RaisedAt)} · {Fmt.Session(top.RaisedAt)}";
            AlarmOthers = unacked > 1 ? $"{unacked - 1} more waiting" : "";
            AlarmContext = top.Kind switch
            {
                AlarmKind.ReservoirLow or AlarmKind.ReservoirEmpty when ch != null =>
                    $"{Fmt.Num(ch.Remaining)} mL left of {Fmt.Num(ch.Capacity, "0")} mL",
                AlarmKind.PressureRising or AlarmKind.Occlusion when ch != null =>
                    $"Line pressure {Fmt.Num(ch.PressureShown, "0")} kPa · limit {Fmt.Num(ch.PressureLimit, "0")} kPa",
                AlarmKind.SensorLost when ch != null =>
                    $"Flow signal lost · last rate {Fmt.Num(ch.RateShown)} mL/h",
                _ => $"Battery {Fmt.Num(Sim.Battery, "0")}% · {(Sim.Mains ? "mains connected" : "running on battery")}",
            };
        }

        // Audible feedback: a repeating pattern while an alarm waits for acknowledgement.
        if (Sim.AlarmRaisedCount != _alarmRaised)
        {
            _alarmRaised = Sim.AlarmRaisedCount;
            _toneAcc = 10;
        }
        _toneAcc += dt;
        if (top != null && SoundOn && _toneAcc >= (top.Severity == Severity.Critical ? 1.5 : 2.6))
        {
            _toneAcc = 0;
            if (top.Severity == Severity.Critical)
            {
                Tone(988, 120, 0.09, 0);
                Tone(988, 120, 0.09, 180);
                Tone(1319, 170, 0.09, 360);
            }
            else
            {
                Tone(660, 170, 0.07, 0);
            }
        }
    }

    private void Tone(double frequency, double ms, double gain, double delay)
    {
        if (!SoundOn) return;
        ToneService.Play(frequency, ms, gain, delay);
        TonePulse = true;
        _pulseLeft = 0.45;
    }

    [RelayCommand]
    private void AcknowledgeAlarm()
    {
        if (_shownAlarm == null) return;
        Sim.Acknowledge(_shownAlarm);
        Tone(520, 60, 0.05, 0);
        UpdateAlarms(0);
    }

    [RelayCommand]
    private void ResolveAlarm()
    {
        if (_shownAlarm == null) return;
        Sim.Resolve(_shownAlarm);
        Tone(784, 80, 0.05, 0);
        UpdateAlarms(0);
    }

    [RelayCommand]
    private void ResolveBanner()
    {
        if (_bannerAlarm == null) return;
        Sim.Resolve(_bannerAlarm);
        Tone(784, 80, 0.05, 0);
        UpdateAlarms(0);
    }

    // ------------------------------------------------------------ navigation

    [RelayCommand]
    private void ToggleRun()
    {
        Sim.ToggleRun();
        Tone(Sim.Running ? 784 : 523, 70, 0.06, 0);
    }

    [RelayCommand]
    private void GoScreen(string index)
    {
        if (int.TryParse(index, out int i)) SelectedScreen = Math.Clamp(i, 0, ScreenNames.Length - 1);
    }

    [RelayCommand]
    private void NextScreen() => SelectedScreen = Math.Min(ScreenNames.Length - 1, SelectedScreen + 1);

    [RelayCommand]
    private void PrevScreen() => SelectedScreen = Math.Max(0, SelectedScreen - 1);

    /// <summary>The physical A and B keys: choose a channel and open its configuration screen.</summary>
    [RelayCommand]
    private void ChannelKey(string index)
    {
        if (!int.TryParse(index, out int i)) return;
        SelectedChannelIndex = Math.Clamp(i, 0, 1);
        SelectedScreen = 1;
        Tone(660, 40, 0.04, 0);
    }

    public void OpenChannel(ChannelViewModel channel)
    {
        SelectedChannelIndex = channel == ChannelB ? 1 : 0;
        SelectedScreen = 1;
    }

    partial void OnSelectedChannelIndexChanged(int value)
    {
        if (value < 0)
        {
            // A segmented control can momentarily report no selection; keep the current channel.
            SelectedChannelIndex = SelectedChannel == ChannelB ? 1 : 0;
            return;
        }
        SelectedChannel = value == 1 ? ChannelB : ChannelA;
        ChannelA.IsSelected = value == 0;
        ChannelB.IsSelected = value == 1;
        _entry = "";
        RefreshDemoProfiles();
        UpdateEntry();
    }

    partial void OnSelectedScreenChanged(int value)
    {
        if (value < 0) SelectedScreen = 0;
    }

    public void ToggleHold(ChannelViewModel channel) => Sim.ToggleHold(channel.Sim);

    [RelayCommand]
    private void ToggleMains() => Sim.ToggleMains();

    [RelayCommand]
    private void ToggleLandscape()
    {
        IsLandscape = !IsLandscape;
    }

    partial void OnIsLandscapeChanged(bool value) => ModeIndex = value ? 1 : 0;

    partial void OnModeIndexChanged(int value)
    {
        if (value < 0) ModeIndex = IsLandscape ? 1 : 0;
        else IsLandscape = value == 1;
    }

    partial void OnSpeedIndexChanged(int value)
    {
        if (value < 0)
        {
            SpeedIndex = Array.IndexOf(Speeds, Sim.Speed);
            return;
        }
        Sim.Speed = Speeds[Math.Clamp(value, 0, Speeds.Length - 1)];
        Sim.Log(Severity.Info, $"Simulation speed set to {SpeedNames[Math.Clamp(value, 0, Speeds.Length - 1)]}", -1, "controller");
    }

    [RelayCommand]
    private void ToggleSound()
    {
        SoundOn = !SoundOn;
        UpdateSoundText();
        if (SoundOn) Tone(880, 90, 0.07, 0);
    }

    [RelayCommand]
    private void TestTone()
    {
        if (!SoundOn)
        {
            SoundOn = true;
            UpdateSoundText();
        }
        Tone(660, 110, 0.08, 0);
        Tone(880, 110, 0.08, 150);
        Tone(1175, 160, 0.08, 300);
    }

    private void UpdateSoundText()
    {
        SoundLabel = SoundOn ? "Sound on" : "Sound off";
        SoundNote = ToneService.IsAvailable
            ? "Alarm and key tones play through the browser."
            : "This build has no audio device; tones show on the speaker indicator.";
    }

    // --------------------------------------------------------------- history

    private void RebuildEvents()
    {
        Events.Clear();
        var src = Sim.Events;
        for (int i = src.Count - 1; i >= 0 && Events.Count < 60; i--) Events.Add(ToItem(src[i]));

        var marks = new List<TimelineMark>(src.Count);
        foreach (var e in src) marks.Add(new TimelineMark(e.Time, e.Severity));
        Marks = marks;
        RebuildSubsystemEvents();
    }

    private static EventItem ToItem(SessionEvent e) => new()
    {
        Time = e.Time,
        TimeText = Fmt.Session(e.Time),
        ClockText = Fmt.Clock(e.Time),
        Text = e.Text,
        Dot = e.Severity == Severity.Critical ? Palette.Red : e.Severity == Severity.Warning ? Palette.Amber : Palette.Teal,
    };

    private void RebuildCharts()
    {
        var h = Sim.History;
        if (h.Count == 0) return;
        int stride = Math.Max(1, (int)Math.Ceiling(h.Count / (double)MaxChartPoints));
        var points = new List<HistoryPoint>(MaxChartPoints + 2);
        for (int i = 0; i < h.Count; i += stride) points.Add(ToPoint(h[i], i));
        if (points[^1].SampleIndex != h.Count - 1) points.Add(ToPoint(h[^1], h.Count - 1));

        _syncing = true;
        ChartPoints = points;
        ScrubMax = Math.Max(1, points.Count - 1);
        int idx = points.Count - 1;
        if (!IsLive)
        {
            _scrubSample = Math.Clamp(_scrubSample, 0, h.Count - 1);
            idx = NearestPoint(h[_scrubSample].Time);
        }
        ScrubIndex = idx;
        ScrubValue = idx;
        _syncing = false;
        UpdateScrubReadouts();
    }

    private static HistoryPoint ToPoint(HistorySample s, int index) => new()
    {
        Label = Fmt.SessionShort(s.Time),
        RateA = Math.Round(s.RateA, 1), RateB = Math.Round(s.RateB, 1),
        VolA = Math.Round(s.VolA, 1), VolB = Math.Round(s.VolB, 1),
        PresA = Math.Round(s.PresA, 1), PresB = Math.Round(s.PresB, 1),
        SampleIndex = index,
    };

    private int NearestPoint(double time)
    {
        var h = Sim.History;
        int best = 0;
        double bestGap = double.MaxValue;
        for (int i = 0; i < ChartPoints.Count; i++)
        {
            int si = Math.Clamp(ChartPoints[i].SampleIndex, 0, h.Count - 1);
            double gap = Math.Abs(h[si].Time - time);
            if (gap < bestGap)
            {
                bestGap = gap;
                best = i;
            }
        }
        return best;
    }

    private void SetScrub(int chartIndex)
    {
        if (ChartPoints.Count == 0) return;
        chartIndex = Math.Clamp(chartIndex, 0, ChartPoints.Count - 1);
        var h = Sim.History;
        _scrubSample = Math.Clamp(ChartPoints[chartIndex].SampleIndex, 0, h.Count - 1);
        _syncing = true;
        IsLive = chartIndex >= ChartPoints.Count - 1;
        ScrubIndex = chartIndex;
        ScrubValue = chartIndex;
        ScrubFraction = IsLive ? 1 : Math.Clamp(h[_scrubSample].Time / Math.Max(1, Sim.Time), 0, 1);
        _syncing = false;
        UpdateScrubReadouts();
    }

    partial void OnScrubIndexChanged(int value)
    {
        if (_syncing || value < 0) return;
        SetScrub(value);
    }

    partial void OnScrubValueChanged(double value)
    {
        if (_syncing) return;
        SetScrub((int)Math.Round(value));
    }

    partial void OnScrubFractionChanged(double value)
    {
        if (_syncing) return;
        if (value >= 0.985) SetScrub(ChartPoints.Count - 1);
        else SetScrub(NearestPoint(value * Sim.Time));
    }

    private void UpdateScrubReadouts()
    {
        if (IsLive)
        {
            var a = Sim.Channels[0];
            var b = Sim.Channels[1];
            ScrubModeText = "LIVE";
            ScrubTimeText = $"{Fmt.Session(Sim.Time)} · {Fmt.Clock(Sim.Time)}";
            ScrubRateA = a.RateShown;
            ScrubRateB = b.RateShown;
            ScrubVolA = a.Delivered;
            ScrubVolB = b.Delivered;
            ScrubPresA = a.PressureShown;
            ScrubPresB = b.PressureShown;
            return;
        }
        var h = Sim.History;
        if (h.Count == 0) return;
        var s = h[Math.Clamp(_scrubSample, 0, h.Count - 1)];
        ScrubModeText = "REVIEW";
        ScrubTimeText = $"{Fmt.Session(s.Time)} · {Fmt.Clock(s.Time)}";
        ScrubRateA = s.RateA;
        ScrubRateB = s.RateB;
        ScrubVolA = s.VolA;
        ScrubVolB = s.VolB;
        ScrubPresA = s.PresA;
        ScrubPresB = s.PresB;
    }

    [RelayCommand]
    private void GoLive() => SetScrub(ChartPoints.Count - 1);

    [RelayCommand]
    private void JumpToEvent(EventItem? item)
    {
        if (item == null) return;
        SetScrub(NearestPoint(item.Time));
    }

    [RelayCommand]
    private void StepScrub(string direction)
    {
        int d = direction == "back" ? -1 : 1;
        SetScrub(Math.Max(0, ScrubIndex) + d);
    }

    // ------------------------------------------------------------- equipment

    [RelayCommand]
    private void SelectSubsystem(SubsystemViewModel? subsystem)
    {
        if (subsystem == null) return;
        foreach (var s in Subsystems) s.IsSelected = s == subsystem;
        SelectedSubsystem = subsystem;
        SubsystemTitle = subsystem.Name;
        SubsystemBlurb = subsystem.Blurb;
        RefreshSubsystems();
        RebuildSpark();
        RebuildSubsystemEvents();
    }

    private void RefreshSubsystems()
    {
        foreach (var s in Subsystems)
        {
            var (led, text) = StateOf(s.Key);
            s.Led = led;
            s.StateText = text;
        }

        var sel = SelectedSubsystem;
        if (sel == null) return;
        SubsystemLed = sel.Led;
        SubsystemState = sel.StateText;
        var rows = TelemetryFor(sel.Key);
        for (int i = 0; i < Telemetry.Count; i++)
        {
            Telemetry[i].Label = rows[i].Item1;
            Telemetry[i].Value = rows[i].Item2;
        }
    }

    private (IBrush, string) StateOf(string key)
    {
        Severity? worst = null;
        foreach (var al in Sim.Alarms)
            if (al.Subsystem == key && (worst == null || al.Severity > worst)) worst = al.Severity;
        if (worst == Severity.Critical) return (Palette.Red, "Fault");
        if (worst == Severity.Warning) return (Palette.Amber, "Attention");

        var ch = key.EndsWith('B') ? Sim.Channels[1] : Sim.Channels[0];
        if (key.StartsWith("drive"))
        {
            if (ch.Held) return (Palette.Amber, "Clamp closed");
            if (ch.Faulted) return (Palette.Red, "Held by alarm");
            return ch.IsDelivering(Sim.Running) ? (Palette.Teal, "Delivering") : (Palette.LedOff, "Idle");
        }
        if (key == "mains") return Sim.Mains ? (Palette.Teal, "Connected") : (Palette.Amber, "Removed");
        if (key == "battery")
            return Sim.Mains ? (Palette.Teal, Sim.Battery >= 99.5 ? "Full" : "Charging") : (Palette.Teal, "Discharging");
        return (Palette.Teal, "Nominal");
    }

    private (string, string)[] TelemetryFor(string key)
    {
        var ch = key.EndsWith('B') ? Sim.Channels[1] : Sim.Channels[0];
        if (key.StartsWith("res"))
            return new[]
            {
                ("Fluid", ch.FluidId),
                ("Volume remaining", Fmt.Num(ch.Remaining) + " mL"),
                ("Fill level", Fmt.Num(ch.Capacity > 0 ? ch.Remaining / ch.Capacity * 100 : 0, "0") + "%"),
                ("Connection", ch.EmptyLatched ? "Empty" : "Seated"),
            };
        if (key.StartsWith("drive"))
            return new[]
            {
                ("Rotor speed", Fmt.Num(ch.Rate * 0.45) + " rpm"),
                ("Delivery rate", Fmt.Num(ch.RateShown) + " mL/h"),
                ("Target rate", Fmt.Num(ch.TargetRate) + " mL/h"),
                ("Profile stage", $"{ch.Stage + 1} of {ch.Segments.Count}"),
            };
        if (key.StartsWith("sens"))
            return new[]
            {
                ("Line pressure", ch.SensorConnected ? Fmt.Num(ch.PressureShown, "0") + " kPa" : "No signal"),
                ("Pressure limit", Fmt.Num(ch.PressureLimit, "0") + " kPa"),
                ("Flow sensor", ch.SensorConnected ? "Connected" : "Disconnected"),
                ("Air detector", "Clear"),
            };
        if (key == "battery")
            return new[]
            {
                ("Charge", Fmt.Num(Sim.Battery, "0") + "%"),
                ("State", Sim.Mains ? (Sim.Battery >= 99.5 ? "Full" : "Charging") : "Discharging"),
                ("Estimated runtime", Fmt.Duration(Sim.Battery * 3.2 * 60)),
                ("Cell temperature", Fmt.Num(Sim.ControllerTemp - 4.5) + " °C"),
            };
        if (key == "mains")
            return new[]
            {
                ("Supply", Sim.Mains ? "Connected" : "Removed"),
                ("Voltage", Fmt.Num(Sim.MainsVoltage, "0") + " V"),
                ("Frequency", Sim.Mains ? "50 Hz" : "none"),
                ("Power draw", Fmt.Num(Sim.Load * 0.6) + " W"),
            };
        return new[]
        {
            ("Processor load", Fmt.Num(Sim.Load, "0") + "%"),
            ("Board temperature", Fmt.Num(Sim.ControllerTemp) + " °C"),
            ("Simulation speed", SpeedNames[Math.Clamp(SpeedIndex, 0, SpeedNames.Length - 1)]),
            ("Active alarms", Sim.Alarms.Count.ToString(CultureInfo.InvariantCulture)),
        };
    }

    private void RebuildSpark()
    {
        var sel = SelectedSubsystem;
        if (sel == null) return;
        string key = sel.Key;
        bool isB = key.EndsWith('B');
        Func<HistorySample, double> pick;
        if (key.StartsWith("res")) { pick = s => isB ? s.RemB : s.RemA; SparkCaption = "Volume remaining, mL"; }
        else if (key.StartsWith("drive")) { pick = s => isB ? s.RateB : s.RateA; SparkCaption = "Delivery rate, mL/h"; }
        else if (key.StartsWith("sens")) { pick = s => isB ? s.PresB : s.PresA; SparkCaption = "Line pressure, kPa"; }
        else if (key == "battery") { pick = s => s.Battery; SparkCaption = "Charge, %"; }
        else if (key == "mains") { pick = s => s.Volts; SparkCaption = "Supply voltage, V"; }
        else { pick = s => s.Temp; SparkCaption = "Board temperature, °C"; }

        SparkBrush = key.EndsWith('A') ? Palette.ChannelA : isB ? Palette.ChannelB : Palette.Teal;
        var h = Sim.History;
        int stride = Math.Max(1, (int)Math.Ceiling(h.Count / 60.0));
        var values = new List<double>(64);
        for (int i = 0; i < h.Count; i += stride) values.Add(Math.Round(pick(h[i]), 2));
        if (values.Count < 2) values.Add(values.Count == 1 ? values[0] : 0);
        SparkValues = values;
    }

    private void RebuildSubsystemEvents()
    {
        SubsystemEvents.Clear();
        var sel = SelectedSubsystem;
        if (sel != null)
        {
            var src = Sim.Events;
            for (int i = src.Count - 1; i >= 0 && SubsystemEvents.Count < 6; i--)
                if (src[i].Subsystem == sel.Key) SubsystemEvents.Add(ToItem(src[i]));
        }
        HasSubsystemEvents = SubsystemEvents.Count > 0;
    }

    // ------------------------------------------------------------- scenarios

    [RelayCommand]
    private void ApplyScenario(ScenarioOption? option)
    {
        if (option == null) return;
        Sim.ApplyScenario(option.Kind);
        Tone(587, 60, 0.05, 0);
    }

    [RelayCommand]
    private void ResetSession()
    {
        Sim.Reset();
        Sim.Speed = Speeds[Math.Clamp(SpeedIndex, 0, Speeds.Length - 1)];
        ChannelA.Rebind(Sim.Channels[0]);
        ChannelB.Rebind(Sim.Channels[1]);
        _scrubSample = 0;
        _entry = "";
        IsLive = true;
        _historyRev = -1;
        _eventsRev = -1;
        RefreshDemoProfiles();
        Tick(0);
    }

    // -------------------------------------------------------- profile editor

    public void RefreshDemoProfiles()
    {
        var ch = SelectedChannel;
        foreach (var p in DemoProfileOptions) p.IsActive = p.Name == ch.Sim.ProfileName;
        foreach (var f in Fluids) f.IsActive = f.Id == ch.Sim.FluidId;
    }

    public void OnSegmentSelectionChanged(ChannelViewModel channel)
    {
        if (channel != SelectedChannel) return;
        _entry = "";
        UpdateEntry();
    }

    [RelayCommand]
    private void ApplyDemoProfile(DemoProfileOption? option)
    {
        if (option == null) return;
        var ch = SelectedChannel;
        ch.ApplyProfile(option.Profile);
        Sim.Log(Severity.Info, $"Channel {ch.Name} profile loaded: {option.Name} ({option.Kind.ToLowerInvariant()})", ch.Sim.Index, "drive" + ch.Name);
        RefreshDemoProfiles();
        _entry = "";
        UpdateEntry();
    }

    [RelayCommand]
    private void AddStage()
    {
        var ch = SelectedChannel;
        if (ch.AddStage()) Sim.Log(Severity.Info, $"Channel {ch.Name} profile: stage added", ch.Sim.Index, "drive" + ch.Name);
    }

    [RelayCommand]
    private void RemoveStage()
    {
        var ch = SelectedChannel;
        if (ch.RemoveStage()) Sim.Log(Severity.Info, $"Channel {ch.Name} profile: stage removed", ch.Sim.Index, "drive" + ch.Name);
    }

    [RelayCommand]
    private void RestartProfile() => Sim.RestartProfile(SelectedChannel.Sim);

    [RelayCommand]
    private void ToggleHoldSelected() => Sim.ToggleHold(SelectedChannel.Sim);

    /// <summary>Raised by the timeline editor when a drag finishes.</summary>
    [RelayCommand]
    private void ProfileEdited()
    {
        var ch = SelectedChannel;
        Sim.Log(Severity.Info, $"Channel {ch.Name} profile edited on the timeline", ch.Sim.Index, "drive" + ch.Name);
        _entry = "";
        UpdateEntry();
    }

    [RelayCommand]
    private void SelectFluid(FluidOption? option)
    {
        if (option == null) return;
        var ch = SelectedChannel;
        ch.Sim.FluidId = option.Id;
        Sim.Log(Severity.Info, $"Channel {ch.Name} fluid identifier set to {option.Id}", ch.Sim.Index, "res" + ch.Name);
        RefreshDemoProfiles();
    }

    [RelayCommand]
    private void NudgeLimit(string direction)
    {
        var ch = SelectedChannel.Sim;
        ch.PressureLimit = Math.Clamp(ch.PressureLimit + (direction == "down" ? -10 : 10), 80, 160);
        Sim.Log(Severity.Info, $"Channel {ch.Name} pressure limit set to {Fmt.Num(ch.PressureLimit, "0")} kPa", ch.Index, "sens" + ch.Name);
    }

    [RelayCommand]
    private void ToggleLimits()
    {
        IsLimitsOpen = !IsLimitsOpen;
        LimitsLabel = IsLimitsOpen ? "Hide fluid and limits" : "Show fluid and limits";
    }

    partial void OnEditFieldChanged(int value)
    {
        if (value < 0)
        {
            EditField = 0;
            return;
        }
        _entry = "";
        UpdateEntry();
    }

    [RelayCommand]
    private void KeypadKey(string key)
    {
        if (key == "apply")
        {
            ApplyEntry();
            return;
        }
        if (key == "clear") _entry = "";
        else if (key == "back") _entry = _entry.Length > 0 ? _entry[..^1] : "";
        else if (key == ".")
        {
            if (EditField == 0 && !_entry.Contains('.')) _entry = _entry.Length == 0 ? "0." : _entry + ".";
        }
        else if (key.Length == 1 && char.IsDigit(key[0]) && _entry.Replace(".", "").Length < 4)
        {
            _entry = _entry == "0" ? key : _entry + key;
        }
        Tone(1200, 22, 0.03, 0);
        UpdateEntry();
    }

    private void ApplyEntry()
    {
        var ch = SelectedChannel;
        if (_entry.Length > 0 &&
            double.TryParse(_entry, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
        {
            int i = Math.Clamp(ch.SelectedSegmentIndex, 0, ch.Segments.Count - 1);
            switch (EditField)
            {
                case 0:
                    v = Math.Clamp(Math.Round(v, 1), 0, ChannelSim.MaxRate);
                    ch.Segments[i].Rate = v;
                    Sim.Log(Severity.Info, $"Channel {ch.Name} stage {i + 1} rate set to {Fmt.Num(v, "0.#")} mL/h", ch.Sim.Index, "drive" + ch.Name);
                    break;
                case 1:
                    v = Math.Clamp(Math.Round(v / 5) * 5, 5, 240);
                    ch.Segments[i].Minutes = v;
                    Sim.Log(Severity.Info, $"Channel {ch.Name} stage {i + 1} time set to {Fmt.Num(v, "0")} min", ch.Sim.Index, "drive" + ch.Name);
                    break;
                default:
                    v = Math.Clamp(Math.Round(v), 50, 1000);
                    ch.Sim.Capacity = v;
                    Sim.Refill(ch.Sim);
                    break;
            }
            Tone(880, 70, 0.05, 0);
        }
        _entry = "";
        UpdateEntry();
    }

    private void UpdateEntry()
    {
        var ch = SelectedChannel;
        int i = Math.Clamp(ch.SelectedSegmentIndex, 0, Math.Max(0, ch.Segments.Count - 1));
        var seg = ch.Segments.Count > 0 ? ch.Segments[i] : null;
        IsEntering = _entry.Length > 0;
        switch (EditField)
        {
            case 0:
                EntryUnit = "mL/h";
                EntryHint = $"Stage {i + 1} rate · 0 to {Fmt.Num(ChannelSim.MaxRate, "0")}";
                EntryDisplay = IsEntering ? _entry : Fmt.Num(seg?.Rate ?? 0, "0.#");
                break;
            case 1:
                EntryUnit = "min";
                EntryHint = $"Stage {i + 1} time · 5 to 240, in steps of 5";
                EntryDisplay = IsEntering ? _entry : Fmt.Num(seg?.Minutes ?? 0, "0");
                break;
            default:
                EntryUnit = "mL";
                EntryHint = $"Channel {ch.Name} reservoir size · 50 to 1000 · refills it";
                EntryDisplay = IsEntering ? _entry : Fmt.Num(ch.Sim.Capacity, "0");
                break;
        }
    }
}
