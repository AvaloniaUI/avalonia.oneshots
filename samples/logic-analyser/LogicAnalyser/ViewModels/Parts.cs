using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LogicAnalyser.Models;

namespace LogicAnalyser.ViewModels;

public static class Palette
{
    public static readonly Color[] Colors =
    {
        Color.Parse("#5CF2C2"), Color.Parse("#4CC9F0"), Color.Parse("#FFD166"), Color.Parse("#FF7EB6"),
        Color.Parse("#B794F6"), Color.Parse("#7AE582"), Color.Parse("#FF9F5A"), Color.Parse("#6EA8FF"),
        Color.Parse("#F25C7A"), Color.Parse("#E6E86B"), Color.Parse("#63E6E2"), Color.Parse("#D0D7E5"),
    };

    private static readonly Dictionary<Color, IBrush> Cache = new();

    public static IBrush Brush(Color c)
    {
        if (!Cache.TryGetValue(c, out var b)) Cache[c] = b = new ImmutableSolidColorBrush(c);
        return b;
    }

    public static Color ForIndex(int i) => Colors[((i % Colors.Length) + Colors.Length) % Colors.Length];
}

public sealed partial class SwatchViewModel
{
    private readonly ColorItemViewModel _owner;

    public SwatchViewModel(ColorItemViewModel owner, Color color)
    {
        _owner = owner;
        Color = color;
        Brush = Palette.Brush(color);
    }

    public Color Color { get; }
    public IBrush Brush { get; }

    [RelayCommand]
    private void Pick()
    {
        _owner.Color = Color;
        _owner.IsPaletteOpen = false;
    }
}

/// <summary>Anything that owns a user-selectable colour (channels and bookmarks).</summary>
public abstract partial class ColorItemViewModel : ObservableObject
{
    [ObservableProperty] private Color _color;
    [ObservableProperty] private IBrush _brush = Brushes.Transparent;
    [ObservableProperty] private bool _isPaletteOpen;

    protected ColorItemViewModel()
    {
        var list = new List<SwatchViewModel>();
        foreach (var c in Palette.Colors) list.Add(new SwatchViewModel(this, c));
        Swatches = list;
    }

    public IReadOnlyList<SwatchViewModel> Swatches { get; }

    partial void OnColorChanged(Color value)
    {
        Brush = Palette.Brush(value);
        OnColorUpdated();
    }

    protected virtual void OnColorUpdated() { }

    [RelayCommand]
    private void TogglePalette() => IsPaletteOpen = !IsPaletteOpen;
}

public sealed partial class ChannelViewModel : ColorItemViewModel
{
    private readonly MainViewModel _owner;

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _isVisible = true;
    [ObservableProperty] private bool _isEnabled = true;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _stateHigh;
    [ObservableProperty] private string _stateText = "0";
    [ObservableProperty] private bool _isHighlighted;
    [ObservableProperty] private string _groupName = "";

    public ChannelViewModel(MainViewModel owner, int index)
    {
        _owner = owner;
        Index = index;
        Tag = "D" + index.ToString(CultureInfo.InvariantCulture);
    }

    public int Index { get; }
    public string Tag { get; }
    public BusGroupViewModel? Group { get; set; }

    partial void OnNameChanged(string value) => _owner.OnChannelNameChanged();
    partial void OnIsVisibleChanged(bool value) => _owner.OnLayoutChanged();
    partial void OnIsEnabledChanged(bool value) => _owner.OnChannelEnableChanged();
    partial void OnIsSelectedChanged(bool value) => _owner.OnSelectionCountChanged();
    protected override void OnColorUpdated() => _owner.OnChannelColorChanged();
}

public sealed partial class BookmarkViewModel : ColorItemViewModel
{
    private readonly MainViewModel _owner;

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private double _time;
    [ObservableProperty] private string _timeText = "";

    public BookmarkViewModel(MainViewModel owner, string name, double time, Color color)
    {
        _owner = owner;
        Name = name;
        Color = color;
        Time = time;
    }

    partial void OnNameChanged(string value) => _owner.RequestRedraw();
    partial void OnTimeChanged(double value) => TimeText = Fmt.Time(value);
    protected override void OnColorUpdated() => _owner.RequestRedraw();

    [RelayCommand]
    private void GoTo() => _owner.GoToBookmark(this);

    [RelayCommand]
    private void Remove() => _owner.RemoveBookmark(this);
}

/// <summary>One signal role of a decoder (SCL, MOSI, ...) mapped to a channel.</summary>
public sealed class RoleViewModel : ObservableObject
{
    private readonly BusGroupViewModel _group;
    private IReadOnlyList<string> _choices;
    private int _selectedIndex;

    public RoleViewModel(BusGroupViewModel group, string label, IReadOnlyList<string> choices, int channel)
    {
        _group = group;
        Label = label;
        _choices = choices;
        _selectedIndex = Math.Clamp(channel + 1, 0, choices.Count - 1);
    }

    public string Label { get; }

    public IReadOnlyList<string> Choices
    {
        get => _choices;
        private set => SetProperty(ref _choices, value);
    }

    /// <summary>0 = unassigned, n = channel n-1.</summary>
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value < 0 || value == _selectedIndex) return;
            _selectedIndex = value;
            OnPropertyChanged();
            _group.OnSettingsChanged();
        }
    }

    public int Channel => _selectedIndex - 1;

    public void Refresh(IReadOnlyList<string> choices)
    {
        Choices = choices;
        OnPropertyChanged(nameof(SelectedIndex));
    }
}

/// <summary>A named bus: a set of channels plus an optional protocol decoder.</summary>
public sealed partial class BusGroupViewModel : ObservableObject
{
    public static readonly string[] DecoderNames = { "BUS VALUE", "I2C", "SPI", "UART", "PARALLEL + TIMING" };
    public static readonly string[] DecoderShort = { "BUS", "I2C", "SPI", "UART", "PAR" };
    public static readonly int[] Bauds = { 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600 };
    public static readonly double[] TimingNs = { 5, 10, 20, 40, 80, 160 };

    private readonly MainViewModel _owner;
    private bool _quiet;

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _isCollapsed;
    [ObservableProperty] private bool _isSettingsOpen;
    [ObservableProperty] private int _decoderIndex;
    [ObservableProperty] private int _spiModeIndex;
    [ObservableProperty] private int _bitOrderIndex;
    [ObservableProperty] private int _baudIndex = 7;
    [ObservableProperty] private int _parityIndex;
    [ObservableProperty] private int _edgeIndex;
    [ObservableProperty] private int _setupIndex = 3;
    [ObservableProperty] private int _holdIndex = 2;
    [ObservableProperty] private bool _annotate = true;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _memberText = "";
    [ObservableProperty] private bool _hasError;

    public BusGroupViewModel(MainViewModel owner, string name)
    {
        _owner = owner;
        _quiet = true;
        Name = name;
        _quiet = false;
    }

    public ObservableCollection<ChannelViewModel> Members { get; } = new();
    public ObservableCollection<RoleViewModel> Roles { get; } = new();
    public DecodeResult? Result { get; set; }

    public IReadOnlyList<string> DecoderOptions => DecoderNames;
    public IReadOnlyList<string> SpiModeOptions { get; } = new[] { "MODE 0", "MODE 1", "MODE 2", "MODE 3" };
    public IReadOnlyList<string> BitOrderOptions { get; } = new[] { "MSB FIRST", "LSB FIRST" };
    public IReadOnlyList<string> BaudOptions { get; } = Array.ConvertAll(Bauds, b => b.ToString(CultureInfo.InvariantCulture));
    public IReadOnlyList<string> ParityOptions { get; } = new[] { "NONE", "EVEN", "ODD" };
    public IReadOnlyList<string> EdgeOptions { get; } = new[] { "RISING", "FALLING" };
    public IReadOnlyList<string> TimingOptions { get; } = Array.ConvertAll(TimingNs, t => t.ToString("0", CultureInfo.InvariantCulture) + " ns");

    public DecoderKind Decoder => (DecoderKind)Math.Clamp(DecoderIndex, 0, 4);
    public bool IsI2c => Decoder == DecoderKind.I2c;
    public bool IsSpi => Decoder == DecoderKind.Spi;
    public bool IsUart => Decoder == DecoderKind.Uart;
    public bool IsParallel => Decoder == DecoderKind.Parallel;
    public bool HasAnnotate => IsI2c || IsSpi;
    public bool HasRoles => Decoder != DecoderKind.None;

    public int Baud => Bauds[Math.Clamp(BaudIndex, 0, Bauds.Length - 1)];
    public double SetupNs => TimingNs[Math.Clamp(SetupIndex, 0, TimingNs.Length - 1)];
    public double HoldNs => TimingNs[Math.Clamp(HoldIndex, 0, TimingNs.Length - 1)];

    public int Role(int i) => i < Roles.Count ? Roles[i].Channel : -1;

    /// <summary>Applies a decoder and its channel roles without triggering a decode per property.</summary>
    public void Configure(DecoderKind kind, int[]? roles, int baud)
    {
        _quiet = true;
        DecoderIndex = (int)kind;
        int bi = Array.IndexOf(Bauds, baud);
        if (bi >= 0) BaudIndex = bi;
        BuildRoles(roles);
        _quiet = false;
        NotifyKind();
    }

    public void BuildRoles(int[]? preset)
    {
        string[] labels = Decoder switch
        {
            DecoderKind.I2c => new[] { "SCL", "SDA" },
            DecoderKind.Spi => new[] { "CS", "SCK", "MOSI", "MISO" },
            DecoderKind.Uart => new[] { "TX", "RX" },
            DecoderKind.Parallel => new[] { "CLOCK", "STROBE" },
            _ => Array.Empty<string>(),
        };
        var choices = _owner.RoleChoices;
        Roles.Clear();
        for (int i = 0; i < labels.Length; i++)
        {
            int ch;
            if (preset != null) ch = i < preset.Length ? preset[i] : -1;
            else if (Decoder == DecoderKind.Parallel) ch = -1;
            else ch = i < Members.Count ? Members[i].Index : -1;
            Roles.Add(new RoleViewModel(this, labels[i], choices, ch));
        }
    }

    public void RefreshMembers()
    {
        var sb = new StringBuilder();
        foreach (var m in Members)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(m.Name);
        }
        MemberText = sb.ToString();
    }

    private void NotifyKind()
    {
        OnPropertyChanged(nameof(IsI2c));
        OnPropertyChanged(nameof(IsSpi));
        OnPropertyChanged(nameof(IsUart));
        OnPropertyChanged(nameof(IsParallel));
        OnPropertyChanged(nameof(HasAnnotate));
        OnPropertyChanged(nameof(HasRoles));
    }

    public void OnSettingsChanged()
    {
        if (!_quiet) _owner.OnGroupSettingsChanged();
    }

    partial void OnDecoderIndexChanged(int value)
    {
        if (_quiet || value < 0) return;
        BuildRoles(null);
        NotifyKind();
        _owner.OnGroupSettingsChanged();
    }

    partial void OnNameChanged(string value) => OnSettingsChanged();
    partial void OnIsCollapsedChanged(bool value) { if (!_quiet) _owner.OnLayoutChanged(); }
    partial void OnSpiModeIndexChanged(int value) => OnSettingsChanged();
    partial void OnBitOrderIndexChanged(int value) => OnSettingsChanged();
    partial void OnBaudIndexChanged(int value) => OnSettingsChanged();
    partial void OnParityIndexChanged(int value) => OnSettingsChanged();
    partial void OnEdgeIndexChanged(int value) => OnSettingsChanged();
    partial void OnSetupIndexChanged(int value) => OnSettingsChanged();
    partial void OnHoldIndexChanged(int value) => OnSettingsChanged();
    partial void OnAnnotateChanged(bool value) => OnSettingsChanged();

    public void SetCollapsedQuiet(bool value)
    {
        _quiet = true;
        IsCollapsed = value;
        _quiet = false;
    }

    [RelayCommand]
    private void ToggleSettings() => IsSettingsOpen = !IsSettingsOpen;

    [RelayCommand]
    private void ToggleCollapsed() => IsCollapsed = !IsCollapsed;

    [RelayCommand]
    private void Ungroup() => _owner.Ungroup(this);
}

/// <summary>One bit of the pattern trigger: don't care, low or high.</summary>
public sealed partial class PatternBitViewModel : ObservableObject
{
    private readonly MainViewModel _owner;

    [ObservableProperty] private int _state;
    [ObservableProperty] private string _text = "X";

    public PatternBitViewModel(MainViewModel owner, int index)
    {
        _owner = owner;
        Tag = index.ToString(CultureInfo.InvariantCulture);
    }

    public string Tag { get; }

    partial void OnStateChanged(int value)
    {
        Text = value == 0 ? "X" : value == 1 ? "0" : "1";
        _owner.OnTriggerSettingChanged();
    }

    [RelayCommand]
    private void Cycle() => State = (State + 1) % 3;
}

/// <summary>A row of the transaction table.</summary>
public sealed class TransactionRow
{
    private static readonly IBrush NormalText = new ImmutableSolidColorBrush(Color.Parse("#C9D6EA"));
    private static readonly IBrush ErrorText = new ImmutableSolidColorBrush(Color.Parse("#FF7088"));
    private string? _blob;

    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(TransactionRow))]
    public TransactionRow(Transaction tx, Capture cap, bool hex)
    {
        var inv = CultureInfo.InvariantCulture;
        Tx = tx;
        Index = tx.Index.ToString("0000", inv);
        Time = Fmt.Time(cap.TimeOf(tx.Start));
        Duration = Fmt.Duration((tx.End - tx.Start) / cap.SampleRate);
        Source = tx.Source;
        Event = tx.Event;
        Status = tx.IsError ? "ERR" : "OK";
        Address = tx.Address >= 0 ? Fmt.Value(tx.Address, tx.AddressBits, hex, true) : "";
        var sb = new StringBuilder();
        int n = Math.Min(tx.Data.Count, 24);
        for (int i = 0; i < n; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(Fmt.Value(tx.Data[i], tx.DataBits, hex, false));
        }
        if (tx.Data.Count > n) sb.Append(" ... +").Append((tx.Data.Count - n).ToString(inv));
        Data = sb.ToString();
        Info = tx.Info;
        IsError = tx.IsError;
        TextBrush = tx.IsError ? ErrorText : NormalText;
    }

    public Transaction Tx { get; }
    public string Index { get; }
    public string Time { get; }
    public string Duration { get; }
    public string Source { get; }
    public string Event { get; }
    public string Status { get; }
    public string Address { get; }
    public string Data { get; }
    public string Info { get; }
    public bool IsError { get; }
    public IBrush TextBrush { get; }

    public bool Matches(string query)
    {
        if (_blob == null)
        {
            var sb = new StringBuilder();
            sb.Append(Index).Append(' ').Append(Time).Append(' ').Append(Source).Append(' ').Append(Event).Append(' ')
              .Append(Status).Append(' ').Append(Address).Append(' ').Append(Data).Append(' ').Append(Info);
            if (Tx.Address >= 0) sb.Append(' ').Append(Fmt.Value(Tx.Address, Tx.AddressBits, true, true));
            foreach (int b in Tx.Data) sb.Append(' ').Append(Fmt.Value(b, Tx.DataBits, true, true));
            _blob = sb.ToString();
        }
        return _blob.Contains(query, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>A horizontal strip of the waveform area: a signal trace or a decoder lane.</summary>
public sealed class WaveRow
{
    public bool IsLane;
    public ChannelViewModel? Channel;
    public BusGroupViewModel? Group;
    public int Lane;
    public double Top;
    public double Height;
    public object Item = "";
}

public sealed record ShortcutItem(string Keys, string Action);

/// <summary>An observable collection that can swap its whole content with one notification.</summary>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    public void ReplaceAll(IEnumerable<T> items)
    {
        Items.Clear();
        foreach (var item in items) Items.Add(item);
        OnPropertyChanged(new PropertyChangedEventArgs("Count"));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
