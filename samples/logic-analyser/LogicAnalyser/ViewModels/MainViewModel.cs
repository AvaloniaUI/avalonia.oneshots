using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LogicAnalyser.Models;

namespace LogicAnalyser.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public const double SignalRowHeight = 26;
    public const double LaneRowHeight = 22;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly double[] Rates = { 1e6, 2e6, 5e6, 10e6, 25e6, 50e6, 100e6, 200e6 };
    private static readonly int[] Depths = { 50_000, 100_000, 200_000, 500_000, 1_000_000, 2_000_000, 4_000_000 };
    private static readonly double[] InitialSpan = { 1.25e-3, 105e-6, 2.3e-3, 44e-6 };
    // Where the trigger sits in the first view: the bus demo triggers on nIRQ, after the faulty burst.
    private static readonly double[] InitialTriggerAt = { 0.1, 0.1, 0.1, 0.78 };
    private static readonly double[] MinSpan = { 12e-3, 2e-3, 30e-3, 1e-3 };
    private const double DeviceMemoryBits = 64e6;

    private enum AcqState { Stopped, Running, Armed }
    private enum Anim { None, Zoom, Nav }

    private readonly DispatcherTimer _animTimer;
    private readonly DispatcherTimer _runTimer;
    private readonly DispatcherTimer _armTimer;
    private readonly DispatcherTimer _acquireTimer;
    private readonly Stopwatch _clock = new();
    private readonly Dictionary<Transaction, TransactionRow> _rowByTx = new();
    private List<Transaction> _allTx = new();

    private int _suspend = 1;
    private int _seed = 1;
    private int _busCounter;
    private int _bookmarkCounter;
    private AcqState _state = AcqState.Stopped;
    private bool _viewportKnown;
    private bool _suppressRowSelect;
    private bool _memberOrderDirty;

    private Anim _anim;
    private double _zoomTarget, _anchorSample, _anchorX;
    private double _navFromCentre, _navToCentre, _navFromSpp, _navToSpp;

    private int _selectedDemoIndex;
    private int _rateIndex = 2;
    private int _depthIndex = 3;
    private int _triggerKindIndex = 1;
    private int _triggerChannelIndex;
    private int _radixIndex;
    private int _bottomTabIndex;
    private IReadOnlyList<string> _triggerChannelOptions = Array.Empty<string>();

    public MainViewModel()
    {
        Channels = new ChannelViewModel[Capture.ChannelCount];
        var bits = new PatternBitViewModel[Capture.ChannelCount];
        for (int i = 0; i < Channels.Length; i++)
        {
            Channels[i] = new ChannelViewModel(this, i);
            bits[i] = new PatternBitViewModel(this, i);
        }
        PatternBits = bits;
        RateOptions = Array.ConvertAll(Rates, Fmt.Rate);
        DepthOptions = Array.ConvertAll(Depths, d => Fmt.Count(d) + "S");

        Shortcuts = new ShortcutItem[]
        {
            new("SPACE", "Run / stop acquisition"),
            new("S", "Single capture"),
            new("WHEEL", "Zoom at the pointer"),
            new("SHIFT + WHEEL", "Pan the timeline"),
            new("CTRL + WHEEL", "Scroll channels (also wheel over labels)"),
            new("DRAG", "Pan; drag a label to reorder channels"),
            new("DOUBLE-CLICK", "Put cursors A and B around a pulse"),
            new("+  /  -", "Zoom in / out"),
            new("F", "Fit the whole capture"),
            new("LEFT / RIGHT", "Pan"),
            new("UP / DOWN", "Scroll channels"),
            new("HOME / END", "Start / end of the buffer"),
            new("T", "Go to the trigger"),
            new("A  /  B", "Place cursor A / B at the pointer"),
            new("C", "Show or hide the cursors"),
            new("G", "Snap to transitions on / off"),
            new("M", "Add a bookmark at the pointer"),
            new("[  /  ]", "Previous / next bookmark"),
            new(",  /  .", "Previous / next transaction"),
            new("H", "Hexadecimal / decimal"),
            new("1 - 4", "Load a demonstration capture"),
            new("L", "Channel panel"),
            new("I", "Inspection panel"),
            new("Q", "Acquisition setup"),
            new("ESC", "Clear selection, close overlays"),
            new("F1  or  ?", "This help"),
        };

        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _animTimer.Tick += (_, _) => OnAnimTick();
        _runTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _runTimer.Tick += (_, _) => { _seed++; Acquire(false); };
        _armTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _armTimer.Tick += (_, _) =>
        {
            _armTimer.Stop();
            _seed++;
            Acquire(false);
            SetState(AcqState.Stopped);
        };
        _acquireTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        _acquireTimer.Tick += (_, _) =>
        {
            _acquireTimer.Stop();
            Acquire(false);
        };

        LoadDemo(0);
        _suspend = 0;
        SetState(AcqState.Stopped);
    }

    // ───────────────────────── Events ─────────────────────────

    public event Action? Redraw;
    public event Action? CaptureChanged;
    public event Action<TransactionRow>? RevealRow;

    public void RequestRedraw() => Redraw?.Invoke();

    // ───────────────────────── Collections ─────────────────────────

    public ChannelViewModel[] Channels { get; }
    public ObservableCollection<ChannelViewModel> ChannelList { get; } = new();
    public ObservableCollection<BusGroupViewModel> Groups { get; } = new();
    public List<object> Items { get; } = new();
    public List<WaveRow> Rows { get; private set; } = new();
    public BulkObservableCollection<TransactionRow> Transactions { get; } = new();
    public ObservableCollection<BookmarkViewModel> Bookmarks { get; } = new();
    public IReadOnlyList<PatternBitViewModel> PatternBits { get; }
    public IReadOnlyList<ShortcutItem> Shortcuts { get; }
    public IReadOnlyList<string> RateOptions { get; }
    public IReadOnlyList<string> DepthOptions { get; }
    public IReadOnlyList<string> DemoOptions { get; } = new[] { "I2C SENSOR", "SPI FLASH", "UART LINK", "BUS FAULTS" };
    public IReadOnlyList<string> TriggerKindOptions { get; } = new[] { "RISING", "FALLING", "PATTERN", "IMMEDIATE" };
    public IReadOnlyList<string> RadixOptions { get; } = new[] { "HEX", "DEC" };
    public IReadOnlyList<string> BottomTabs { get; } = new[] { "TRANSACTIONS", "BOOKMARKS" };
    public IReadOnlyList<string> RoleChoices { get; private set; } = Array.Empty<string>();
    public IReadOnlyList<Transaction> AllTransactions => _allTx;

    public Capture Capture { get; private set; } = new();
    public int OverviewVersion { get; private set; }

    // ───────────────────────── Observable state ─────────────────────────

    [ObservableProperty] private string _acqStateText = "STOPPED";
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private bool _isStopped = true;
    [ObservableProperty] private bool _isArmed;
    [ObservableProperty] private bool _isConnected = true;
    [ObservableProperty] private string _linkText = "USB 3.0";
    [ObservableProperty] private string _rateText = "";
    [ObservableProperty] private string _spanText = "";
    [ObservableProperty] private string _depthText = "";
    [ObservableProperty] private string _memoryText = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(MemoryBarWidth))] private double _memoryPercent;
    public double MemoryBarWidth => 48 * MemoryPercent / 100;
    [ObservableProperty] private string _triggerText = "";
    [ObservableProperty] private string _trigStateText = "";
    [ObservableProperty] private bool _isTriggered;
    [ObservableProperty] private string _demoTitle = "";
    [ObservableProperty] private string _rateWarning = "";
    [ObservableProperty] private bool _hasRateWarning;

    [ObservableProperty] private bool _isChannelPanelOpen = true;
    [ObservableProperty] private bool _isBottomPanelOpen = true;
    [ObservableProperty] private bool _isAcqPanelOpen;
    [ObservableProperty] private bool _isHelpOpen;
    [ObservableProperty] private double _channelPanelWidth = 252;

    [ObservableProperty] private bool _cursorsVisible = true;
    [ObservableProperty] private bool _snapEnabled = true;
    [ObservableProperty] private string _measA = "";
    [ObservableProperty] private string _measB = "";
    [ObservableProperty] private string _measDelta = "";
    [ObservableProperty] private string _measFreq = "";
    [ObservableProperty] private string _measSamples = "";
    [ObservableProperty] private string _pulseTitle = "HOVER A PULSE";
    [ObservableProperty] private string _pulseWidth = "---";
    [ObservableProperty] private string _pulsePeriod = "---";
    [ObservableProperty] private string _pulseFreq = "---";
    [ObservableProperty] private string _pulseDuty = "---";

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private bool _errorsOnly;
    [ObservableProperty] private TransactionRow? _selectedRow;
    [ObservableProperty] private string _tableCountText = "";
    [ObservableProperty] private string _detailTitle = "NO SELECTION";
    [ObservableProperty] private string _detailText = "";
    [ObservableProperty] private bool _detailIsError;
    [ObservableProperty] private bool _isTransactionsTab = true;
    [ObservableProperty] private bool _isBookmarksTab;
    [ObservableProperty] private bool _hasNoBookmarks = true;

    [ObservableProperty] private double _preTriggerPercent = 10;
    [ObservableProperty] private string _preTriggerText = "10 %";
    [ObservableProperty] private bool _isEdgeTrigger = true;
    [ObservableProperty] private bool _isPatternTrigger;
    [ObservableProperty] private string _acqSummary = "";

    [ObservableProperty] private string _viewText = "";
    [ObservableProperty] private string _hoverText = "";
    [ObservableProperty] private string _summaryText = "";
    [ObservableProperty] private bool _hasErrors;
    [ObservableProperty] private bool _canGroup;
    [ObservableProperty] private string _groupButtonText = "GROUP SELECTED";

    private bool SetIndex(ref int field, int value, int count, [CallerMemberName] string? name = null)
    {
        if (value < 0 || value >= count || value == field) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    public int SelectedDemoIndex
    {
        get => _selectedDemoIndex;
        set { if (SetIndex(ref _selectedDemoIndex, value, Demos.All.Length)) LoadDemo(value); }
    }

    public int RateIndex
    {
        get => _rateIndex;
        set { if (SetIndex(ref _rateIndex, value, Rates.Length) && _suspend == 0) Acquire(false); }
    }

    public int DepthIndex
    {
        get => _depthIndex;
        set { if (SetIndex(ref _depthIndex, value, Depths.Length) && _suspend == 0) Acquire(false); }
    }

    public int TriggerKindIndex
    {
        get => _triggerKindIndex;
        set
        {
            if (!SetIndex(ref _triggerKindIndex, value, 4)) return;
            IsEdgeTrigger = value <= 1;
            IsPatternTrigger = value == 2;
            if (_suspend == 0) Acquire(false);
        }
    }

    public int TriggerChannelIndex
    {
        get => _triggerChannelIndex;
        set { if (SetIndex(ref _triggerChannelIndex, value, Capture.ChannelCount) && _suspend == 0) Acquire(false); }
    }

    public IReadOnlyList<string> TriggerChannelOptions
    {
        get => _triggerChannelOptions;
        private set
        {
            _triggerChannelOptions = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TriggerChannelIndex));
        }
    }

    public int RadixIndex
    {
        get => _radixIndex;
        set
        {
            if (!SetIndex(ref _radixIndex, value, 2)) return;
            RefreshTable();
            UpdateDetail();
            RequestRedraw();
        }
    }

    public bool IsHex => _radixIndex == 0;

    public int BottomTabIndex
    {
        get => _bottomTabIndex;
        set
        {
            if (!SetIndex(ref _bottomTabIndex, value, 2)) return;
            IsTransactionsTab = value == 0;
            IsBookmarksTab = value == 1;
        }
    }

    partial void OnSearchTextChanged(string value) => RefreshTable();
    partial void OnErrorsOnlyChanged(bool value) => RefreshTable();

    partial void OnSelectedRowChanged(TransactionRow? value)
    {
        if (_suppressRowSelect || value == null) return;
        SelectTransaction(value.Tx, null, true);
    }

    partial void OnPreTriggerPercentChanged(double value)
    {
        PreTriggerText = Math.Round(value).ToString("0", Inv) + " %";
        if (_suspend == 0) ScheduleAcquire();
    }

    partial void OnCursorsVisibleChanged(bool value)
    {
        if (value)
        {
            double a = Capture.SampleOf(CursorATime), b = Capture.SampleOf(CursorBTime);
            if (a < ViewStart || a > ViewEnd || b < ViewStart || b > ViewEnd)
            {
                CursorATime = Capture.TimeOf(Math.Round(ViewStart + PlotWidth * SamplesPerPixel * 0.35));
                CursorBTime = Capture.TimeOf(Math.Round(ViewStart + PlotWidth * SamplesPerPixel * 0.65));
            }
        }
        UpdateMeasurements();
        RequestRedraw();
    }

    partial void OnSnapEnabledChanged(bool value) => RequestRedraw();

    partial void OnIsConnectedChanged(bool value)
    {
        LinkText = value ? "USB 3.0" : "NO DEVICE";
        if (!value)
        {
            _runTimer.Stop();
            _armTimer.Stop();
        }
        SetState(AcqState.Stopped);
        RunCommand.NotifyCanExecuteChanged();
        SingleCommand.NotifyCanExecuteChanged();
    }

    // ───────────────────────── Change hooks from child view models ─────────────────────────

    internal void OnChannelNameChanged()
    {
        if (_suspend > 0) return;
        RefreshChoices();
        foreach (var g in Groups) g.RefreshMembers();
        UpdateHeader();
        RequestRedraw();
    }

    internal void OnLayoutChanged()
    {
        if (_suspend > 0) return;
        RebuildRows();
        OverviewVersion++;
        RequestRedraw();
    }

    internal void OnChannelEnableChanged()
    {
        if (_suspend > 0) return;
        ScheduleAcquire();
    }

    internal void OnSelectionCountChanged()
    {
        if (_suspend > 0) return;
        int n = 0;
        foreach (var c in Channels) if (c.IsSelected) n++;
        CanGroup = n > 0;
        GroupButtonText = n > 0 ? "GROUP " + n.ToString(Inv) + " AS BUS" : "GROUP SELECTED";
        GroupSelectedCommand.NotifyCanExecuteChanged();
    }

    internal void OnChannelColorChanged()
    {
        if (_suspend > 0) return;
        OverviewVersion++;
        RequestRedraw();
    }

    internal void OnGroupSettingsChanged()
    {
        if (_suspend > 0) return;
        foreach (var c in Channels) c.GroupName = c.Group?.Name ?? "";
        Decode();
    }

    internal void OnTriggerSettingChanged()
    {
        if (_suspend > 0) return;
        ScheduleAcquire();
    }

    private void RefreshChoices()
    {
        var roles = new string[Capture.ChannelCount + 1];
        var trig = new string[Capture.ChannelCount];
        roles[0] = "NONE";
        for (int i = 0; i < Channels.Length; i++)
        {
            trig[i] = Channels[i].Tag + "  " + Channels[i].Name;
            roles[i + 1] = trig[i];
        }
        RoleChoices = roles;
        foreach (var g in Groups)
            foreach (var r in g.Roles) r.Refresh(roles);
        TriggerChannelOptions = trig;
    }

    // ───────────────────────── Demonstration captures ─────────────────────────

    private void LoadDemo(int index)
    {
        var preset = Demos.All[index];
        _suspend++;
        _runTimer.Stop();
        _armTimer.Stop();
        _acquireTimer.Stop();

        for (int i = 0; i < Channels.Length; i++)
        {
            var c = Channels[i];
            c.Name = preset.Names[i];
            c.Color = Palette.ForIndex(i);
            c.IsVisible = true;
            c.IsEnabled = true;
            c.IsSelected = false;
            c.IsPaletteOpen = false;
            c.IsHighlighted = false;
            c.Group = null;
        }
        RefreshChoices();

        Groups.Clear();
        Items.Clear();
        _busCounter = 0;
        var groupOf = new BusGroupViewModel?[Channels.Length];
        foreach (var gp in preset.Groups)
        {
            var g = new BusGroupViewModel(this, gp.Name);
            foreach (int ch in gp.Channels)
            {
                g.Members.Add(Channels[ch]);
                Channels[ch].Group = g;
                groupOf[ch] = g;
            }
            g.Configure(gp.Decoder, gp.Roles, gp.Baud);
            g.SetCollapsedQuiet(gp.Collapsed);
            g.RefreshMembers();
            Groups.Add(g);
        }
        for (int i = 0; i < Channels.Length; i++)
        {
            var g = groupOf[i];
            if (g == null) Items.Add(Channels[i]);
            else if (!Items.Contains(g)) Items.Add(g);
        }
        RebuildChannelList();

        RateIndex = Math.Max(0, Array.IndexOf(Rates, preset.SampleRate));
        DepthIndex = Math.Max(0, Array.IndexOf(Depths, preset.Depth));
        TriggerKindIndex = (int)preset.Trigger;
        TriggerChannelIndex = preset.TriggerChannel;
        for (int i = 0; i < PatternBits.Count; i++) PatternBits[i].State = i == preset.TriggerChannel ? 1 : 0;
        PreTriggerPercent = 10;
        SearchText = "";
        ErrorsOnly = false;
        Bookmarks.Clear();
        _bookmarkCounter = 0;
        _seed = 1;
        DemoTitle = preset.Title;
        _suspend--;

        Acquire(true);

        // Seed the cursors and two bookmarks from what was actually decoded.
        Transaction? first = null, firstError = null;
        foreach (var t in _allTx)
        {
            if (first == null && t.Start >= Capture.TriggerSample - 2) first = t;
            if (firstError == null && t.IsError && t.Start >= Capture.TriggerSample) firstError = t;
            if (first != null && firstError != null) break;
        }
        Transaction? causeOfTrigger = null;
        if (preset.Kind == DemoKind.ParallelBus)
            foreach (var t in _allTx)
                if (t.IsError && t.Start < Capture.TriggerSample) causeOfTrigger = t;

        if (causeOfTrigger != null)
        {
            // The interrupt that triggered this capture follows a bad word: put the cursors on it.
            CursorATime = Capture.TimeOf(causeOfTrigger.Start);
            CursorBTime = Capture.TimeOf(causeOfTrigger.End);
            AddBookmarkAt(causeOfTrigger.Start, "FAULT " + causeOfTrigger.Event, Palette.Colors[2]);
        }
        else
        {
            CursorATime = 0;
            CursorBTime = first != null ? Capture.TimeOf(first.End) : InitialSpan[index] * 0.4;
            if (first != null) AddBookmarkAt(first.Start, "TRIGGER " + first.Event, Palette.Colors[2]);
        }
        if (firstError != null) AddBookmarkAt(firstError.Start, "FIRST " + firstError.Event, Palette.Colors[8]);
        UpdateMeasurements();
        OnSelectionCountChanged();
        if (_state != AcqState.Stopped) SetState(AcqState.Stopped);
        RequestRedraw();
    }

    [RelayCommand]
    private void RestoreDemo() => LoadDemo(_selectedDemoIndex);

    // ───────────────────────── Acquisition ─────────────────────────

    private void ScheduleAcquire()
    {
        _acquireTimer.Stop();
        _acquireTimer.Start();
    }

    private void Acquire(bool resetView)
    {
        var preset = Demos.All[_selectedDemoIndex];
        double rate = Rates[_rateIndex];
        int depth = Depths[_depthIndex];
        double duration = depth / rate;
        double span = Math.Max(2.2 * duration, MinSpan[_selectedDemoIndex] + duration);

        var waves = SignalGenerator.Generate(preset.Kind, _seed, span);
        var enabled = new bool[Channels.Length];
        var pattern = new int[Channels.Length];
        int enabledCount = 0;
        for (int i = 0; i < Channels.Length; i++)
        {
            enabled[i] = Channels[i].IsEnabled;
            if (enabled[i]) enabledCount++;
            pattern[i] = PatternBits[i].State;
        }

        double pre = duration * PreTriggerPercent / 100.0;
        var kind = (TriggerKind)_triggerKindIndex;
        double? trig = Acquisition.FindTrigger(waves, kind, _triggerChannelIndex, pattern, enabled, pre + 1e-9, span - (duration - pre));
        double windowStart = trig.HasValue ? trig.Value - pre : (span - duration) * 0.25;

        var cap = Acquisition.Sample(waves, windowStart, rate, depth, enabled);
        cap.TriggerSample = (int)Math.Round(pre * rate);
        cap.Triggered = trig.HasValue;

        var old = Capture;
        bool sameTimebase = old.SampleRate == rate && old.SampleCount == depth;
        double t0 = old.TimeOf(ViewStart);
        double tSpan = PlotWidth * SamplesPerPixel / old.SampleRate;
        Capture = cap;
        TriggerDragSample = null;
        StopAnim();

        if (resetView) ApplyInitialView();
        else if (!sameTimebase)
        {
            SamplesPerPixel = tSpan * rate / PlotWidth;
            ViewStart = cap.SampleOf(t0);
        }
        ClampView();

        // Header read-outs
        RateText = Fmt.Rate(rate);
        SpanText = Fmt.Duration(duration);
        DepthText = Fmt.Count(depth) + "S";
        double usedBits = (double)depth * enabledCount;
        MemoryPercent = Math.Min(100, 100.0 * usedBits / DeviceMemoryBits);
        MemoryText = MemoryPercent.ToString(MemoryPercent < 10 ? "0.0" : "0", Inv) + " %";
        AcqSummary = "WINDOW " + Fmt.Duration(duration) + "   " + (usedBits / 1e6).ToString("0.0", Inv) + " / 64 Mbit   " +
                     enabledCount.ToString(Inv) + " CH";
        IsTriggered = cap.Triggered;
        TrigStateText = cap.Triggered ? "TRIG'D" : kind == TriggerKind.Auto ? "AUTO" : "NO TRIG";
        HasRateWarning = rate < preset.MinRate;
        RateWarning = HasRateWarning
            ? "UNDERSAMPLED: " + preset.MinRateReason + " NEEDS " + Fmt.Rate(preset.MinRate) + " OR MORE"
            : "";
        UpdateHeader();

        Decode();
        OverviewVersion++;
        CaptureChanged?.Invoke();
        UpdateMeasurements();
        OnViewChanged();
    }

    private void UpdateHeader()
    {
        var kind = (TriggerKind)_triggerKindIndex;
        string ch = Channels[_triggerChannelIndex].Name;
        TriggerText = kind switch
        {
            TriggerKind.Rising => "RISE " + ch,
            TriggerKind.Falling => "FALL " + ch,
            TriggerKind.Pattern => "PATTERN",
            _ => "IMMEDIATE",
        };
    }

    private void SetState(AcqState state)
    {
        _state = state;
        IsRunning = state == AcqState.Running;
        IsArmed = state == AcqState.Armed;
        IsStopped = state == AcqState.Stopped;
        AcqStateText = !IsConnected ? "OFFLINE" : state == AcqState.Running ? "RUNNING" : state == AcqState.Armed ? "ARMED" : "STOPPED";
    }

    private bool CanAcquire() => IsConnected;

    [RelayCommand(CanExecute = nameof(CanAcquire))]
    private void Run()
    {
        _armTimer.Stop();
        SetState(AcqState.Running);
        _seed++;
        Acquire(false);
        _runTimer.Start();
    }

    [RelayCommand]
    private void Stop()
    {
        _runTimer.Stop();
        _armTimer.Stop();
        SetState(AcqState.Stopped);
    }

    [RelayCommand(CanExecute = nameof(CanAcquire))]
    private void Single()
    {
        _runTimer.Stop();
        SetState(AcqState.Armed);
        _armTimer.Stop();
        _armTimer.Start();
    }

    public void ToggleRun()
    {
        if (_state == AcqState.Stopped)
        {
            if (IsConnected) Run();
        }
        else Stop();
    }

    [RelayCommand]
    private void ToggleLink() => IsConnected = !IsConnected;

    [RelayCommand]
    private void EnableAllChannels() => SetAllEnabled(true);

    [RelayCommand]
    private void EnableNoChannels() => SetAllEnabled(false);

    private void SetAllEnabled(bool value)
    {
        _suspend++;
        foreach (var c in Channels) c.IsEnabled = value;
        _suspend--;
        ScheduleAcquire();
    }

    // ───────────────────────── Trigger marker ─────────────────────────

    public double? TriggerDragSample { get; private set; }

    public void DragTrigger(double sample)
    {
        TriggerDragSample = Math.Clamp(sample, 0, Capture.SampleCount);
        RequestRedraw();
    }

    public void DropTrigger()
    {
        if (TriggerDragSample is not { } s) return;
        double pct = Math.Clamp(100.0 * s / Capture.SampleCount, 1, 99);
        TriggerDragSample = null;
        _suspend++;
        PreTriggerPercent = pct;
        _suspend--;
        Acquire(false);
    }

    // ───────────────────────── Layout of rows ─────────────────────────

    private void RebuildChannelList()
    {
        ChannelList.Clear();
        foreach (var item in Items)
        {
            if (item is ChannelViewModel c) ChannelList.Add(c);
            else if (item is BusGroupViewModel g)
                foreach (var m in g.Members) ChannelList.Add(m);
        }
        foreach (var c in Channels) c.GroupName = c.Group?.Name ?? "";
    }

    public void RebuildRows()
    {
        var rows = new List<WaveRow>();
        double y = 0;
        foreach (var item in Items)
        {
            if (item is ChannelViewModel c)
            {
                if (!c.IsVisible) continue;
                rows.Add(new WaveRow { Channel = c, Top = y, Height = SignalRowHeight, Item = item });
                y += SignalRowHeight;
            }
            else if (item is BusGroupViewModel g)
            {
                if (!g.IsCollapsed)
                {
                    foreach (var m in g.Members)
                    {
                        if (!m.IsVisible) continue;
                        rows.Add(new WaveRow { Channel = m, Group = g, Top = y, Height = SignalRowHeight, Item = item });
                        y += SignalRowHeight;
                    }
                }
                int lanes = g.Result?.Lanes.Length ?? 1;
                for (int l = 0; l < lanes; l++)
                {
                    rows.Add(new WaveRow { IsLane = true, Group = g, Lane = l, Top = y, Height = LaneRowHeight, Item = item });
                    y += LaneRowHeight;
                }
            }
        }
        Rows = rows;
        ContentHeight = y;
        ClampView();
    }

    public WaveRow? RowAt(double contentY)
    {
        foreach (var r in Rows)
            if (contentY >= r.Top && contentY < r.Top + r.Height) return r;
        return null;
    }

    public WaveRow? FindRow(ChannelViewModel? channel, BusGroupViewModel? group, int lane)
    {
        foreach (var r in Rows)
        {
            if (channel != null) { if (!r.IsLane && r.Channel == channel) return r; }
            else if (r.IsLane && r.Group == group && r.Lane == lane) return r;
        }
        return null;
    }

    private (double Top, double Height) Extent(object item)
    {
        double top = double.MaxValue, bottom = 0;
        foreach (var r in Rows)
        {
            if (!ReferenceEquals(r.Item, item)) continue;
            top = Math.Min(top, r.Top);
            bottom = Math.Max(bottom, r.Top + r.Height);
        }
        return top == double.MaxValue ? (0, 0) : (top, bottom - top);
    }

    /// <summary>Moves the dragged row towards the row under the pointer. Returns true when the order changed.</summary>
    public bool DragReorder(WaveRow dragged, double contentY)
    {
        var target = RowAt(contentY);
        if (target == null) return false;

        if (!dragged.IsLane && dragged.Group != null && dragged.Channel != null)
        {
            if (target.IsLane || target.Group != dragged.Group || target.Channel == null || target.Channel == dragged.Channel) return false;
            var members = dragged.Group.Members;
            int a = members.IndexOf(dragged.Channel), b = members.IndexOf(target.Channel);
            if (a < 0 || b < 0) return false;
            members.Move(a, b);
            dragged.Group.RefreshMembers();
            _memberOrderDirty = true;
        }
        else
        {
            object item = dragged.Item, other = target.Item;
            if (ReferenceEquals(item, other)) return false;
            int from = Items.IndexOf(item), to = Items.IndexOf(other);
            if (from < 0 || to < 0) return false;
            var (tTop, tH) = Extent(other);
            var (_, dH) = Extent(item);
            if (to > from) { if (contentY < tTop + Math.Max(0, tH - dH)) return false; }
            else if (contentY > tTop + Math.Min(tH, dH)) return false;
            Items.RemoveAt(from);
            Items.Insert(to, item);
        }

        RebuildRows();
        RebuildChannelList();
        OverviewVersion++;
        RequestRedraw();
        return true;
    }

    public void EndReorder()
    {
        if (!_memberOrderDirty) return;
        _memberOrderDirty = false;
        Decode();
    }

    // ───────────────────────── Grouping ─────────────────────────

    private bool HasSelection() => CanGroup;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void GroupSelected()
    {
        var selected = new List<ChannelViewModel>();
        foreach (var c in ChannelList) if (c.IsSelected) selected.Add(c);
        if (selected.Count == 0) return;

        _suspend++;
        object? anchor = null;
        int anchorIndex = Items.Count;
        for (int i = 0; i < Items.Count; i++)
        {
            bool hit = Items[i] is ChannelViewModel ch ? ch.IsSelected
                : Items[i] is BusGroupViewModel bg && ContainsSelected(bg);
            if (!hit) continue;
            anchor = Items[i];
            anchorIndex = i;
            break;
        }

        var g = new BusGroupViewModel(this, "BUS " + (++_busCounter).ToString(Inv));
        foreach (var c in selected)
        {
            if (c.Group != null) c.Group.Members.Remove(c);
            else Items.Remove(c);
            c.Group = g;
            c.IsSelected = false;
            g.Members.Add(c);
        }
        for (int i = Groups.Count - 1; i >= 0; i--)
        {
            var old = Groups[i];
            if (old.Members.Count > 0) { old.RefreshMembers(); continue; }
            Groups.RemoveAt(i);
            Items.Remove(old);
        }

        int at = anchor != null ? Items.IndexOf(anchor) : -1;
        if (at < 0) at = Math.Min(anchorIndex, Items.Count);
        Items.Insert(at, g);
        Groups.Add(g);
        g.Configure(DecoderKind.None, null, 115200);
        g.RefreshMembers();
        g.IsSettingsOpen = true;
        _suspend--;

        RebuildChannelList();
        OnSelectionCountChanged();
        Decode();
    }

    private static bool ContainsSelected(BusGroupViewModel g)
    {
        foreach (var m in g.Members) if (m.IsSelected) return true;
        return false;
    }

    internal void Ungroup(BusGroupViewModel g)
    {
        int at = Items.IndexOf(g);
        if (at < 0) return;
        _suspend++;
        Items.RemoveAt(at);
        Groups.Remove(g);
        foreach (var m in g.Members)
        {
            m.Group = null;
            Items.Insert(at++, m);
        }
        _suspend--;
        RebuildChannelList();
        Decode();
    }

    // ───────────────────────── Decoding ─────────────────────────

    private DecodeResult RunDecoder(BusGroupViewModel g)
    {
        var cap = Capture;
        var members = new int[g.Members.Count];
        var names = new string[g.Members.Count];
        for (int i = 0; i < members.Length; i++)
        {
            members[i] = g.Members[i].Index;
            names[i] = g.Members[i].Name;
        }
        return g.Decoder switch
        {
            DecoderKind.I2c => Decoders.I2c(cap, g.Role(0), g.Role(1), g.Annotate, g.Name),
            DecoderKind.Spi => Decoders.Spi(cap, g.Role(0), g.Role(1), g.Role(2), g.Role(3),
                Math.Clamp(g.SpiModeIndex, 0, 3), g.BitOrderIndex == 1, g.Annotate, g.Name),
            DecoderKind.Uart => Decoders.Uart(cap, g.Role(0), g.Role(1), g.Baud, Math.Clamp(g.ParityIndex, 0, 2), g.Name),
            DecoderKind.Parallel => Decoders.Parallel(cap, members, names, g.Role(0), g.Role(1), g.EdgeIndex != 1, g.SetupNs, g.HoldNs, g.Name),
            _ => Decoders.BusValues(cap, members),
        };
    }

    public void Decode()
    {
        var all = new List<Transaction>();
        int errors = 0;
        foreach (var g in Groups)
        {
            var r = RunDecoder(g);
            g.Result = r;
            int ge = 0;
            foreach (var t in r.Transactions)
            {
                t.Owner = g;
                all.Add(t);
                if (t.IsError) ge++;
            }
            errors += ge;
            g.HasError = ge > 0;
            string kind = BusGroupViewModel.DecoderShort[(int)g.Decoder];
            g.StatusText = r.Status.Length > 0
                ? kind + "  " + r.Status
                : g.Decoder == DecoderKind.None
                    ? kind + "  " + g.Members.Count.ToString(Inv) + " BIT"
                    : kind + "  " + r.Transactions.Count.ToString(Inv) + " TXN  " + ge.ToString(Inv) + " ERR";
        }
        all.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End));
        for (int i = 0; i < all.Count; i++) all[i].Index = i + 1;
        _allTx = all;

        SelectedTx = null;
        SelectedSegment = null;
        foreach (var c in Channels) c.IsHighlighted = false;
        HasErrors = errors > 0;
        SummaryText = all.Count.ToString(Inv) + " TXN   " + errors.ToString(Inv) + " ERR";
        RebuildRows();
        RefreshTable();
        UpdateDetail();
        OverviewVersion++;
        RequestRedraw();
    }

    private void RefreshTable()
    {
        string q = SearchText.Trim();
        var rows = new List<TransactionRow>(_allTx.Count);
        _rowByTx.Clear();
        foreach (var tx in _allTx)
        {
            if (ErrorsOnly && !tx.IsError) continue;
            var row = new TransactionRow(tx, Capture, IsHex);
            if (q.Length > 0 && !row.Matches(q)) continue;
            rows.Add(row);
            _rowByTx[tx] = row;
        }
        _suppressRowSelect = true;
        Transactions.ReplaceAll(rows);
        SelectedRow = SelectedTx != null && _rowByTx.TryGetValue(SelectedTx, out var keep) ? keep : null;
        _suppressRowSelect = false;
        TableCountText = rows.Count.ToString(Inv) + " / " + _allTx.Count.ToString(Inv);
    }

    // ───────────────────────── Selection ─────────────────────────

    public Transaction? SelectedTx { get; private set; }
    public Segment? SelectedSegment { get; private set; }

    private void SelectTransaction(Transaction tx, Segment? seg, bool navigate)
    {
        SelectedTx = tx;
        SelectedSegment = seg;
        foreach (var c in Channels) c.IsHighlighted = false;
        foreach (int ch in tx.Channels)
            if (ch >= 0 && ch < Channels.Length) Channels[ch].IsHighlighted = true;
        UpdateDetail();

        if (navigate)
        {
            // Bring the decoder lane of this transaction into the vertical view, then glide to it.
            if (tx.Owner is BusGroupViewModel g)
            {
                var (top, height) = Extent(g);
                if (top < ScrollY) ScrollY = top;
                else if (top + height > ScrollY + ViewHeight) ScrollY = Math.Max(0, Math.Min(top, top + height - ViewHeight));
            }
            NavigateToRange(tx.Start, tx.End);
        }
        RequestRedraw();
    }

    /// <summary>Called when a decoded segment is clicked in the waveform.</summary>
    public void SelectSegment(Segment seg)
    {
        if (seg.Tx == null)
        {
            SelectedTx = null;
            SelectedSegment = seg;
            foreach (var c in Channels) c.IsHighlighted = false;
            _suppressRowSelect = true;
            SelectedRow = null;
            _suppressRowSelect = false;
            UpdateDetail();
            RequestRedraw();
            return;
        }

        if (!_rowByTx.ContainsKey(seg.Tx))
        {
            _suppressRowSelect = true;
            ErrorsOnly = false;
            SearchText = "";
            _suppressRowSelect = false;
        }
        _rowByTx.TryGetValue(seg.Tx, out var row);
        _suppressRowSelect = true;
        SelectedRow = row;
        _suppressRowSelect = false;
        BottomTabIndex = 0;
        SelectTransaction(seg.Tx, seg, false);
        if (row != null) RevealRow?.Invoke(row);
    }

    public void ClearSelection()
    {
        SelectedTx = null;
        SelectedSegment = null;
        foreach (var c in Channels) c.IsHighlighted = false;
        _suppressRowSelect = true;
        SelectedRow = null;
        _suppressRowSelect = false;
        UpdateDetail();
        RequestRedraw();
    }

    private void UpdateDetail()
    {
        var tx = SelectedTx;
        var seg = SelectedSegment;
        if (tx == null && seg == null)
        {
            DetailTitle = "NO SELECTION";
            DetailText = "Select a table row or click a decoded segment.";
            DetailIsError = false;
            return;
        }

        var sb = new StringBuilder();
        if (tx != null)
        {
            DetailTitle = "#" + tx.Index.ToString("0000", Inv) + "  " + tx.Source + "  " + tx.Event;
            DetailIsError = tx.IsError;
            sb.Append("START     ").Append(Fmt.Time(Capture.TimeOf(tx.Start))).Append('\n');
            sb.Append("END       ").Append(Fmt.Time(Capture.TimeOf(tx.End))).Append('\n');
            sb.Append("DURATION  ").Append(Fmt.Duration((tx.End - tx.Start) / Capture.SampleRate))
              .Append("  ").Append((tx.End - tx.Start).ToString(Inv)).Append(" samples\n");
            if (tx.Address >= 0)
                sb.Append("ADDRESS   ").Append(Fmt.Value(tx.Address, tx.AddressBits, true, true))
                  .Append("  /  ").Append(tx.Address.ToString(Inv)).Append('\n');
            if (tx.Data.Count > 0)
                sb.Append("PAYLOAD   ").Append(tx.Data.Count.ToString(Inv)).Append(" x ").Append(tx.DataBits.ToString(Inv)).Append(" bit\n");
            if (tx.Info.Length > 0) sb.Append("RESULT    ").Append(tx.Info).Append('\n');
        }
        else
        {
            DetailTitle = seg!.Title;
            DetailIsError = seg.IsError;
        }

        if (seg != null)
        {
            sb.Append("SEGMENT   ").Append(seg.Title).Append('\n');
            if (seg.Bits > 0)
            {
                sb.Append("VALUE     ").Append(Fmt.Value(seg.Value, seg.Bits, true, true)).Append("  /  ").Append(seg.Value.ToString(Inv));
                if (seg.Bits <= 8) sb.Append("  /  ").Append(Convert.ToString(seg.Value, 2).PadLeft(seg.Bits, '0')).Append('b');
                sb.Append('\n');
            }
            sb.Append("AT        ").Append(Fmt.Time(Capture.TimeOf(seg.Start))).Append("  for ")
              .Append(Fmt.Duration((seg.End - seg.Start) / Capture.SampleRate)).Append('\n');
            if (seg.Detail.Length > 0) sb.Append(seg.Detail);
        }
        DetailText = sb.ToString().TrimEnd();
    }

    private void StepTransaction(int direction)
    {
        if (Transactions.Count == 0) return;
        int index = SelectedRow != null ? Transactions.IndexOf(SelectedRow) : -1;
        if (index < 0)
        {
            double centre = ViewStart + PlotWidth * SamplesPerPixel / 2;
            index = 0;
            for (int i = 0; i < Transactions.Count; i++)
            {
                if (Transactions[i].Tx.Start > centre) break;
                index = i;
            }
            if (direction > 0 && Transactions[index].Tx.Start <= centre) index = Math.Min(index + 1, Transactions.Count - 1);
        }
        else index = Math.Clamp(index + direction, 0, Transactions.Count - 1);

        var row = Transactions[index];
        BottomTabIndex = 0;
        SelectedRow = row;
        RevealRow?.Invoke(row);
    }

    [RelayCommand]
    private void NextTransaction() => StepTransaction(1);

    [RelayCommand]
    private void PrevTransaction() => StepTransaction(-1);

    // ───────────────────────── View (time axis and vertical scroll) ─────────────────────────

    public double ViewStart { get; private set; }
    public double SamplesPerPixel { get; private set; } = 1;
    public double PlotWidth { get; private set; } = 900;
    public double ViewHeight { get; private set; } = 400;
    public double ScrollY { get; private set; }
    public double ContentHeight { get; private set; }
    public double ViewEnd => ViewStart + PlotWidth * SamplesPerPixel;
    public double MinSpp => 1.0 / 80;
    public double MaxSpp => Math.Max(MinSpp, Capture.SampleCount / PlotWidth);

    public void SetViewport(double plotWidth, double viewHeight)
    {
        plotWidth = Math.Max(40, plotWidth);
        viewHeight = Math.Max(20, viewHeight);
        if (Math.Abs(plotWidth - PlotWidth) < 0.5 && Math.Abs(viewHeight - ViewHeight) < 0.5 && _viewportKnown) return;
        bool first = !_viewportKnown;
        _viewportKnown = true;
        PlotWidth = plotWidth;
        ViewHeight = viewHeight;
        if (first) ApplyInitialView();
        ClampView();
        OnViewChanged();
    }

    private void ApplyInitialView()
    {
        double span = Math.Min(InitialSpan[_selectedDemoIndex], Capture.Duration);
        SamplesPerPixel = span * Capture.SampleRate / PlotWidth;
        ViewStart = Capture.TriggerSample - InitialTriggerAt[_selectedDemoIndex] * PlotWidth * SamplesPerPixel;
        ScrollY = 0;
    }

    private void ClampView()
    {
        SamplesPerPixel = Math.Clamp(SamplesPerPixel, MinSpp, MaxSpp);
        double maxStart = Capture.SampleCount - PlotWidth * SamplesPerPixel;
        ViewStart = maxStart <= 0 ? 0 : Math.Clamp(ViewStart, 0, maxStart);
        ScrollY = Math.Clamp(ScrollY, 0, Math.Max(0, ContentHeight - ViewHeight));
    }

    private void OnViewChanged()
    {
        double seconds = PlotWidth * SamplesPerPixel / Capture.SampleRate;
        ViewText = "VIEW " + Fmt.Duration(seconds) + "   " + Fmt.Duration(SamplesPerPixel / Capture.SampleRate) + "/px";
        UpdateStates();
        RequestRedraw();
    }

    private void StopAnim()
    {
        _anim = Anim.None;
        _animTimer.Stop();
    }

    public void ZoomAt(double factor, double x, bool smooth)
    {
        double from = _anim == Anim.Zoom ? _zoomTarget : SamplesPerPixel;
        double target = Math.Clamp(from * factor, MinSpp, MaxSpp);
        double anchor = ViewStart + x * SamplesPerPixel;
        if (!smooth)
        {
            StopAnim();
            SamplesPerPixel = target;
            ViewStart = anchor - x * target;
            ClampView();
            OnViewChanged();
            return;
        }
        _anchorSample = anchor;
        _anchorX = x;
        _zoomTarget = target;
        _anim = Anim.Zoom;
        _animTimer.Start();
    }

    public void PanByPixels(double dx)
    {
        StopAnim();
        ViewStart += dx * SamplesPerPixel;
        ClampView();
        OnViewChanged();
    }

    public void ScrollBy(double dy) => SetScrollY(ScrollY + dy);

    public void SetScrollY(double y)
    {
        double clamped = Math.Clamp(y, 0, Math.Max(0, ContentHeight - ViewHeight));
        if (Math.Abs(clamped - ScrollY) < 0.01) return;
        ScrollY = clamped;
        RequestRedraw();
    }

    public void SetView(double start, double spp)
    {
        StopAnim();
        SamplesPerPixel = spp;
        ViewStart = start;
        ClampView();
        OnViewChanged();
    }

    public void AnimateTo(double centre, double spp)
    {
        spp = Math.Clamp(spp, MinSpp, MaxSpp);
        _navFromCentre = ViewStart + PlotWidth * SamplesPerPixel / 2;
        _navToCentre = centre;
        _navFromSpp = SamplesPerPixel;
        _navToSpp = spp;
        _anim = Anim.Nav;
        _clock.Restart();
        _animTimer.Start();
    }

    public void NavigateToRange(double start, double end)
    {
        double length = Math.Max(1, end - start);
        double spp = SamplesPerPixel;
        double pixels = length / spp;
        if (pixels > PlotWidth * 0.8 || pixels < 70) spp = length / (PlotWidth * 0.45);
        AnimateTo((start + end) / 2, spp);
    }

    public void NavigateToSample(double sample) => AnimateTo(sample, SamplesPerPixel);

    private void OnAnimTick()
    {
        if (_anim == Anim.Zoom)
        {
            double l = Math.Log(SamplesPerPixel), t = Math.Log(_zoomTarget);
            l += (t - l) * 0.38;
            if (Math.Abs(t - l) < 0.004)
            {
                l = t;
                _anim = Anim.None;
            }
            SamplesPerPixel = Math.Exp(l);
            ViewStart = _anchorSample - _anchorX * SamplesPerPixel;
        }
        else if (_anim == Anim.Nav)
        {
            double p = Math.Min(1, _clock.Elapsed.TotalMilliseconds / 260.0);
            double e = 1 - Math.Pow(1 - p, 3);
            SamplesPerPixel = Math.Exp(Math.Log(_navFromSpp) + (Math.Log(_navToSpp) - Math.Log(_navFromSpp)) * e);
            double centre = _navFromCentre + (_navToCentre - _navFromCentre) * e;
            ViewStart = centre - PlotWidth * SamplesPerPixel / 2;
            if (p >= 1) _anim = Anim.None;
        }
        if (_anim == Anim.None) _animTimer.Stop();
        ClampView();
        OnViewChanged();
    }

    [RelayCommand]
    private void ZoomIn() => ZoomAt(0.5, PlotWidth / 2, true);

    [RelayCommand]
    private void ZoomOut() => ZoomAt(2.0, PlotWidth / 2, true);

    [RelayCommand]
    private void Fit() => AnimateTo(Capture.SampleCount / 2.0, MaxSpp);

    [RelayCommand]
    private void GoToTrigger() => NavigateToSample(Capture.TriggerSample);

    public void GoToStart() => NavigateToSample(PlotWidth * SamplesPerPixel / 2);

    public void GoToEnd() => NavigateToSample(Capture.SampleCount - PlotWidth * SamplesPerPixel / 2);

    // ───────────────────────── Hover, snapping and logic states ─────────────────────────

    public double? HoverSample { get; private set; }

    public void SetHover(double? sample, string text)
    {
        HoverSample = sample;
        HoverText = text;
        UpdateStates();
    }

    private void UpdateStates()
    {
        double s = HoverSample ?? (CursorsVisible ? Capture.SampleOf(CursorATime) : ViewStart + PlotWidth * SamplesPerPixel / 2);
        int si = (int)Math.Clamp(Math.Floor(s), 0, Math.Max(0, Capture.SampleCount - 1));
        foreach (var c in Channels)
        {
            if (!c.IsEnabled)
            {
                c.StateHigh = false;
                c.StateText = "-";
                continue;
            }
            bool high = Capture.Channels[c.Index].LevelAt(si);
            c.StateHigh = high;
            c.StateText = high ? "1" : "0";
        }
    }

    /// <summary>Rounds to a sample and, when snapping is on, pulls to the nearest transition within reach.</summary>
    public double Snap(double sample, WaveRow? row, out bool snapped)
    {
        snapped = false;
        double rounded = Math.Clamp(Math.Round(sample), 0, Capture.SampleCount);
        if (!SnapEnabled) return rounded;

        double best = double.MaxValue, bestSample = rounded;
        void Consider(double candidate)
        {
            double d = Math.Abs(candidate - sample);
            if (d < best)
            {
                best = d;
                bestSample = candidate;
            }
        }

        void Edges(ChannelViewModel ch)
        {
            var d = Capture.Channels[ch.Index];
            int i = d.LowerBound((int)Math.Round(sample));
            if (i > 0) Consider(d.Edges[i - 1]);
            if (i < d.Edges.Length) Consider(d.Edges[i]);
        }

        if (row is { IsLane: false, Channel: not null }) Edges(row.Channel);
        else if (row is { IsLane: true } && row.Group?.Result is { } result && row.Lane < result.Lanes.Length)
        {
            var segs = result.Lanes[row.Lane];
            int lo = 0, hi = segs.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (segs[mid].End < sample) lo = mid + 1;
                else hi = mid;
            }
            for (int k = Math.Max(0, lo - 1); k < Math.Min(segs.Count, lo + 2); k++)
            {
                Consider(segs[k].Start);
                Consider(segs[k].End);
            }
        }
        else
        {
            foreach (var r in Rows)
                if (!r.IsLane && r.Channel != null) Edges(r.Channel);
        }

        if (best > 9 * SamplesPerPixel) return rounded;
        snapped = true;
        return bestSample;
    }

    // ───────────────────────── Cursors and measurements ─────────────────────────

    public double CursorATime { get; private set; }
    public double CursorBTime { get; private set; }

    public void SetCursor(int which, double sample)
    {
        double t = Capture.TimeOf(Math.Clamp(sample, 0, Capture.SampleCount));
        if (which == 0) CursorATime = t;
        else CursorBTime = t;
        if (!CursorsVisible) CursorsVisible = true;
        UpdateMeasurements();
        UpdateStates();
        RequestRedraw();
    }

    public void SetCursors(double sampleA, double sampleB)
    {
        CursorATime = Capture.TimeOf(sampleA);
        CursorBTime = Capture.TimeOf(sampleB);
        if (!CursorsVisible) CursorsVisible = true;
        UpdateMeasurements();
        RequestRedraw();
    }

    public void PlaceCursorAtHover(int which)
    {
        double s = HoverSample ?? ViewStart + PlotWidth * SamplesPerPixel * (which == 0 ? 0.4 : 0.6);
        SetCursor(which, s);
    }

    private void UpdateMeasurements()
    {
        double dt = CursorBTime - CursorATime;
        MeasA = Fmt.Time(CursorATime);
        MeasB = Fmt.Time(CursorBTime);
        MeasDelta = Fmt.Time(dt);
        MeasFreq = Fmt.Frequency(1.0 / Math.Abs(dt));
        MeasSamples = Math.Round(Math.Abs(dt) * Capture.SampleRate).ToString("0", Inv);
    }

    public void SetPulse(string title, double width, double period, double duty)
    {
        PulseTitle = title;
        PulseWidth = width > 0 ? Fmt.Duration(width) : "---";
        PulsePeriod = period > 0 ? Fmt.Duration(period) : "---";
        PulseFreq = period > 0 ? Fmt.Frequency(1.0 / period) : "---";
        PulseDuty = period > 0 ? (duty * 100).ToString("0.0", Inv) + " %" : "---";
    }

    public void ClearPulse()
    {
        PulseTitle = "HOVER A PULSE";
        PulseWidth = PulsePeriod = PulseFreq = PulseDuty = "---";
    }

    // ───────────────────────── Bookmarks ─────────────────────────

    public void AddBookmarkAt(double sample, string? name = null, Color? color = null)
    {
        _bookmarkCounter++;
        var b = new BookmarkViewModel(this,
            name ?? "MARK " + _bookmarkCounter.ToString(Inv),
            Capture.TimeOf(Math.Clamp(sample, 0, Capture.SampleCount)),
            color ?? Palette.ForIndex(_bookmarkCounter + 1));
        int at = 0;
        while (at < Bookmarks.Count && Bookmarks[at].Time <= b.Time) at++;
        Bookmarks.Insert(at, b);
        HasNoBookmarks = false;
        RequestRedraw();
    }

    [RelayCommand]
    private void AddBookmark()
    {
        double sample = HoverSample ?? ViewStart + PlotWidth * SamplesPerPixel / 2;
        AddBookmarkAt(Snap(sample, null, out _));
    }

    internal void RemoveBookmark(BookmarkViewModel b)
    {
        Bookmarks.Remove(b);
        HasNoBookmarks = Bookmarks.Count == 0;
        RequestRedraw();
    }

    internal void GoToBookmark(BookmarkViewModel b) => NavigateToSample(Capture.SampleOf(b.Time));

    public void MoveBookmark(BookmarkViewModel b, double sample)
    {
        b.Time = Capture.TimeOf(Math.Clamp(sample, 0, Capture.SampleCount));
        RequestRedraw();
    }

    private void StepBookmark(int direction)
    {
        if (Bookmarks.Count == 0) return;
        double centre = Capture.TimeOf(ViewStart + PlotWidth * SamplesPerPixel / 2);
        double tol = 1.5 * SamplesPerPixel / Capture.SampleRate;
        BookmarkViewModel? best = null;
        foreach (var b in Bookmarks)
        {
            if (direction > 0 && b.Time > centre + tol && (best == null || b.Time < best.Time)) best = b;
            if (direction < 0 && b.Time < centre - tol && (best == null || b.Time > best.Time)) best = b;
        }
        if (best == null)
        {
            // Wrap around.
            foreach (var b in Bookmarks)
                if (best == null || (direction > 0 ? b.Time < best.Time : b.Time > best.Time)) best = b;
        }
        if (best != null) GoToBookmark(best);
    }

    [RelayCommand]
    private void NextBookmark() => StepBookmark(1);

    [RelayCommand]
    private void PrevBookmark() => StepBookmark(-1);

    // ───────────────────────── Panels ─────────────────────────

    [RelayCommand]
    private void CloseOverlays()
    {
        IsHelpOpen = false;
        IsAcqPanelOpen = false;
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = "";
}
