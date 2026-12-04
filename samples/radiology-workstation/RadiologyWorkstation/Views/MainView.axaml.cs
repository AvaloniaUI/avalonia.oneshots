using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using RadiologyWorkstation.ViewModels;

namespace RadiologyWorkstation.Views;

public partial class MainView : UserControl
{
    private const double CompactWidth = 900;

    private MainViewModel? _vm;
    private TopLevel? _top;
    private bool _sized, _gripActive, _gripLeft;
    private double _gripStartX, _gripStartWidth;
    private WindowState _restoreState = WindowState.Normal;
    private DateTime _settleUntil;
    private bool _userActed;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as MainViewModel);
        SizeChanged += (_, e) => ApplyWidth(e.NewSize.Width);
        ViewportGrid.SizeChanged += (_, e) => _vm?.SetPortrait(e.NewSize.Height > e.NewSize.Width * 1.15);

        foreach (var grip in new[] { LeftGrip, RightGrip })
        {
            grip.PointerPressed += GripPressed;
            grip.PointerMoved += GripMoved;
            grip.PointerReleased += GripReleased;
            grip.PointerCaptureLost += (_, _) => _gripActive = false;
        }

        Scrim.PointerPressed += (_, e) =>
        {
            _vm?.ClosePanelsCommand.Execute(null);
            e.Handled = true;
        };
        HelpScrim.PointerPressed += (_, e) =>
        {
            if (_vm is not null) _vm.IsHelpOpen = false;
            e.Handled = true;
        };
    }

    private void Attach(MainViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm)) return;
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelChanged;
        _vm = vm;
        HistogramOverlay.ViewModel = vm;
        if (vm is not null) vm.PropertyChanged += OnViewModelChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        _top?.AddHandler(PointerPressedEvent, OnAnyPointerPressed, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnKeyDown);
        _top?.RemoveHandler(PointerPressedEvent, OnAnyPointerPressed);
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        ApplyWidth(Bounds.Width);
        Viewport0.Focus();
        if (_vm is not null) await _vm.StartAsync();
    }

    /// <summary>
    /// Container queries move the panels; this keeps the view model's idea of "narrow" in step.
    /// A browser canvas can report a small provisional size before its real one, so the starting
    /// layout keeps following the width until the size has settled or the user has touched something.
    /// </summary>
    private void ApplyWidth(double width)
    {
        if (_vm is null || width <= 0) return;
        bool compact = width < CompactWidth;
        bool first = !_sized;
        if (first)
        {
            _sized = true;
            _settleUntil = DateTime.UtcNow.AddSeconds(3);
        }
        if (first || compact != _vm.IsCompact)
        {
            _vm.IsCompact = compact;
            if (compact)
            {
                _vm.ClosePanelsCommand.Execute(null);
            }
            else
            {
                _vm.IsLeftPanelOpen = true;
                _vm.IsRightPanelOpen = true;
            }
        }
        if (!_userActed && DateTime.UtcNow < _settleUntil)
            _vm.Layout = width < 700 ? LayoutKind.Single : LayoutKind.Quad;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null) return;
        if (e.PropertyName == nameof(MainViewModel.IsTextEntryOpen))
        {
            bool open = _vm.IsTextEntryOpen;
            Dispatcher.UIThread.Post(() =>
            {
                if (open) TextEntryBox.Focus();
                else Viewport0.Focus();
            }, DispatcherPriority.Background);
        }
        else if (e.PropertyName == nameof(MainViewModel.IsReadingMode) && _top is Window window)
        {
            // On the desktop head, reading mode also takes the whole screen.
            if (_vm.IsReadingMode)
            {
                _restoreState = window.WindowState == WindowState.FullScreen ? WindowState.Normal : window.WindowState;
                window.WindowState = WindowState.FullScreen;
            }
            else
            {
                window.WindowState = _restoreState;
            }
        }
    }

    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e) => _userActed = true;

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null) return;
        _userActed = true;
        if (e.Source is TextBox || _top?.FocusManager?.GetFocusedElement() is TextBox)
        {
            if (e.Key is Key.Enter && _vm.IsTextEntryOpen) _vm.ConfirmTextCommand.Execute(null);
            else if (e.Key is Key.Escape && _vm.IsTextEntryOpen) _vm.CancelTextCommand.Execute(null);
            else if (e.Key is Key.Escape) Viewport0.Focus();
            else return;
            e.Handled = true;
            return;
        }
        if (_vm.HandleKey(e.Key, e.KeyModifiers)) e.Handled = true;
    }

    // ------------------------------------------------------------------ panel resizing

    private void GripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm is null || sender is not Control grip) return;
        _gripLeft = ReferenceEquals(grip, LeftGrip);
        _gripStartX = e.GetPosition(this).X;
        _gripStartWidth = _gripLeft ? _vm.LeftPanelWidth : _vm.RightPanelWidth;
        _gripActive = true;
        e.Pointer.Capture(grip);
        e.Handled = true;
    }

    private void GripMoved(object? sender, PointerEventArgs e)
    {
        if (!_gripActive || _vm is null) return;
        double dx = e.GetPosition(this).X - _gripStartX;
        double other = _gripLeft
            ? (_vm.IsRightPanelVisible ? _vm.RightPanelWidth : 0)
            : (_vm.IsLeftPanelVisible ? _vm.LeftPanelWidth : 0);
        double max = Math.Max(220, Math.Min(520, Bounds.Width - other - 320));
        if (_gripLeft) _vm.LeftPanelWidth = Math.Clamp(_gripStartWidth + dx, 200, max);
        else _vm.RightPanelWidth = Math.Clamp(_gripStartWidth - dx, 220, max);
    }

    private void GripReleased(object? sender, PointerReleasedEventArgs e)
    {
        _gripActive = false;
        e.Pointer.Capture(null);
    }
}
