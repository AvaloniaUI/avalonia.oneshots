using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using LogicAnalyser.ViewModels;

namespace LogicAnalyser.Views;

public partial class MainView : UserControl
{
    private const double CompactWidth = 760;

    private MainViewModel? _vm;
    private TopLevel? _top;
    private bool? _compact;
    private double _bottomHeight = 232;

    private bool _gripDrag;
    private double _gripStartX, _gripStartWidth;

    private bool _measureDrag;
    private Point _measureGrab;
    private readonly TranslateTransform _measureOffset = new();

    public MainView()
    {
        InitializeComponent();
        Focusable = true;

        MeasureBox.RenderTransform = _measureOffset;
        MeasureBox.PointerPressed += OnMeasurePressed;
        MeasureBox.PointerMoved += OnMeasureMoved;
        MeasureBox.PointerReleased += (_, e) => { _measureDrag = false; e.Pointer.Capture(null); };
        MeasureBox.PointerCaptureLost += (_, _) => _measureDrag = false;

        PanelGrip.PointerPressed += OnGripPressed;
        PanelGrip.PointerMoved += OnGripMoved;
        PanelGrip.PointerReleased += (_, e) => { _gripDrag = false; e.Pointer.Capture(null); };
        PanelGrip.PointerCaptureLost += (_, _) => _gripDrag = false;

        HelpBackdrop.PointerPressed += (_, _) => { if (_vm != null) _vm.IsHelpOpen = false; };

        MainArea.RowDefinitions[1].MinHeight = 70;
        MainArea.RowDefinitions[3].MinHeight = 58;

        // Columns show formatted text, so give the numeric ones a numeric sort order.
        SetSort(1, (a, b) => a.Tx.Start.CompareTo(b.Tx.Start));
        SetSort(2, (a, b) => (a.Tx.End - a.Tx.Start).CompareTo(b.Tx.End - b.Tx.Start));
        SetSort(6, (a, b) => a.Tx.Address.CompareTo(b.Tx.Address));

        // Rows are recycled, so the error tint is re-applied each time a row is given a transaction.
        TxGrid.RowPrepared += (_, e) => e.Row.Classes.Set("err", e.Row.Model is TransactionRow { IsError: true });

        AddHandler(PointerPressedEvent, OnAnyPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private void SetSort(int column, Comparison<TransactionRow> compare)
    {
        var col = TxGrid.Columns[column];
        col.CompareAscending = (a, b) => Compare(a, b, compare);
        col.CompareDescending = (a, b) => Compare(b, a, compare);
    }

    private static int Compare(object? a, object? b, Comparison<TransactionRow> compare) =>
        a is TransactionRow x && b is TransactionRow y ? compare(x, y) : 0;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.RevealRow -= OnRevealRow;
        }
        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.RevealRow += OnRevealRow;
            ApplyBottomPanel();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
        Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnKeyDown);
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    // ───────────────────────── Layout ─────────────────────────

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_vm == null || e.NewSize.Width <= 0) return;

        bool compact = e.NewSize.Width < CompactWidth;
        if (_compact != compact)
        {
            // In the narrow layout the channel panel floats over the timeline, so start with it shut.
            if (compact) _vm.IsChannelPanelOpen = false;
            else if (_compact == true) _vm.IsChannelPanelOpen = true;
            _compact = compact;
        }
        if (_vm.ChannelPanelWidth > e.NewSize.Width - 40)
            _vm.ChannelPanelWidth = Math.Max(190, e.NewSize.Width - 40);

        // Keep the inspection panel from swallowing the timeline in a short window.
        var row = MainArea.RowDefinitions[3];
        double room = MainArea.Bounds.Height;
        if (_vm.IsBottomPanelOpen && room > 0 && row.Height.IsAbsolute && row.Height.Value > room * 0.55)
            row.Height = new GridLength(Math.Max(row.MinHeight, Math.Round(room * 0.45)));
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsBottomPanelOpen)) ApplyBottomPanel();
    }

    private void ApplyBottomPanel()
    {
        if (_vm == null) return;
        var row = MainArea.RowDefinitions[3];
        if (_vm.IsBottomPanelOpen)
        {
            row.MinHeight = 58;
            row.Height = new GridLength(_bottomHeight);
        }
        else
        {
            if (row.Height.IsAbsolute && row.Height.Value > 0) _bottomHeight = row.Height.Value;
            row.MinHeight = 0;
            row.Height = new GridLength(0);
        }
        BottomPanel.IsVisible = _vm.IsBottomPanelOpen;
        BottomSplitter.IsVisible = _vm.IsBottomPanelOpen;
    }

    private void OnRevealRow(TransactionRow row)
    {
        if (_vm == null || !_vm.IsBottomPanelOpen || !_vm.IsTransactionsTab) return;
        int i = _vm.Transactions.IndexOf(row);
        if (i >= 0) TxGrid.BringRowIntoView(new IndexPath(i));
    }

    // ───────────────────────── Pointer helpers ─────────────────────────

    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Clicking the instrument (not a text field or list) returns the keyboard to the shortcuts.
        if (e.Source is Visual v && !IsTextInput(v) && v.FindAncestorOfType<ComboBox>(true) == null)
            Focus();
    }

    private static bool IsTextInput(Visual v) => v.FindAncestorOfType<TextBox>(true) != null;

    private void OnGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm == null) return;
        _gripDrag = true;
        _gripStartX = e.GetPosition(this).X;
        _gripStartWidth = _vm.ChannelPanelWidth;
        e.Pointer.Capture(PanelGrip);
        e.Handled = true;
    }

    private void OnGripMoved(object? sender, PointerEventArgs e)
    {
        if (!_gripDrag || _vm == null) return;
        double max = Math.Max(190, Math.Min(440, Bounds.Width - 220));
        _vm.ChannelPanelWidth = Math.Clamp(Math.Round(_gripStartWidth + e.GetPosition(this).X - _gripStartX), 190, max);
    }

    private void OnMeasurePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(MeasureBox).Properties.IsLeftButtonPressed) return;
        _measureDrag = true;
        var p = e.GetPosition(this);
        _measureGrab = new Point(p.X - _measureOffset.X, p.Y - _measureOffset.Y);
        e.Pointer.Capture(MeasureBox);
        e.Handled = true;
    }

    private void OnMeasureMoved(object? sender, PointerEventArgs e)
    {
        if (!_measureDrag || MeasureBox.Parent is not Control host) return;
        var p = e.GetPosition(this);
        double x = p.X - _measureGrab.X, y = p.Y - _measureGrab.Y;

        // The box rests at the top-right corner of the timeline; keep it inside the timeline.
        var m = MeasureBox.Margin;
        double minX = -(host.Bounds.Width - MeasureBox.Bounds.Width - m.Right);
        double maxY = host.Bounds.Height - MeasureBox.Bounds.Height - m.Top;
        _measureOffset.X = Math.Clamp(x, Math.Min(0, minX), m.Right);
        _measureOffset.Y = Math.Clamp(y, -m.Top, Math.Max(-m.Top, maxY));
    }

    // ───────────────────────── Keyboard ─────────────────────────

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var vm = _vm;
        if (vm == null || e.Handled) return;
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) != 0) return;

        if (e.Source is Visual v && IsTextInput(v))
        {
            if (e.Key == Key.Escape || e.Key == Key.Enter)
            {
                Focus();
                e.Handled = true;
            }
            return;
        }

        bool handled = true;
        switch (e.Key)
        {
            case Key.Space: vm.ToggleRun(); break;
            case Key.Left: vm.PanByPixels(-vm.PlotWidth * 0.15); break;
            case Key.Right: vm.PanByPixels(vm.PlotWidth * 0.15); break;
            case Key.Up: vm.ScrollBy(-MainViewModel.SignalRowHeight * 2); break;
            case Key.Down: vm.ScrollBy(MainViewModel.SignalRowHeight * 2); break;
            case Key.Home: vm.GoToStart(); break;
            case Key.End: vm.GoToEnd(); break;
            case Key.F1: vm.IsHelpOpen = !vm.IsHelpOpen; break;
            case Key.Escape:
                if (vm.IsHelpOpen || vm.IsAcqPanelOpen) vm.CloseOverlaysCommand.Execute(null);
                else vm.ClearSelection();
                break;
            default:
                handled = OnSymbol(vm, Symbol(e));
                break;
        }
        e.Handled = handled;
    }

    private static string Symbol(KeyEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.KeySymbol)) return e.KeySymbol.ToLowerInvariant();
        return e.Key switch
        {
            >= Key.A and <= Key.Z => ((char)('a' + (e.Key - Key.A))).ToString(),
            >= Key.D0 and <= Key.D9 => ((char)('0' + (e.Key - Key.D0))).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => ((char)('0' + (e.Key - Key.NumPad0))).ToString(),
            Key.OemPlus or Key.Add => "+",
            Key.OemMinus or Key.Subtract => "-",
            Key.OemOpenBrackets => "[",
            Key.OemCloseBrackets => "]",
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            Key.OemQuestion => "?",
            _ => "",
        };
    }

    private static bool OnSymbol(MainViewModel vm, string s)
    {
        switch (s)
        {
            case "s": vm.SingleCommand.Execute(null); break;
            case "+" or "=": vm.ZoomInCommand.Execute(null); break;
            case "-" or "_": vm.ZoomOutCommand.Execute(null); break;
            case "f": vm.FitCommand.Execute(null); break;
            case "t": vm.GoToTriggerCommand.Execute(null); break;
            case "a": vm.PlaceCursorAtHover(0); break;
            case "b": vm.PlaceCursorAtHover(1); break;
            case "c": vm.CursorsVisible = !vm.CursorsVisible; break;
            case "g": vm.SnapEnabled = !vm.SnapEnabled; break;
            case "m": vm.AddBookmarkCommand.Execute(null); break;
            case "[" or "{": vm.PrevBookmarkCommand.Execute(null); break;
            case "]" or "}": vm.NextBookmarkCommand.Execute(null); break;
            case "," or "<": vm.PrevTransactionCommand.Execute(null); break;
            case "." or ">": vm.NextTransactionCommand.Execute(null); break;
            case "h": vm.RadixIndex = vm.RadixIndex == 0 ? 1 : 0; break;
            case "1" or "2" or "3" or "4": vm.SelectedDemoIndex = s[0] - '1'; break;
            case "l": vm.IsChannelPanelOpen = !vm.IsChannelPanelOpen; break;
            case "i": vm.IsBottomPanelOpen = !vm.IsBottomPanelOpen; break;
            case "q": vm.IsAcqPanelOpen = !vm.IsAcqPanelOpen; break;
            case "?" or "/": vm.IsHelpOpen = !vm.IsHelpOpen; break;
            default: return false;
        }
        return true;
    }
}
