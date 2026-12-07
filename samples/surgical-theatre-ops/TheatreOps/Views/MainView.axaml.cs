using System;
using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using TheatreOps.Controls;
using TheatreOps.ViewModels;

namespace TheatreOps.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _vm;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _last;
    private DispatcherTimer? _toastTimer;

    public MainView()
    {
        InitializeComponent();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, OnTick);
        Probe.PropertyChanged += OnProbeChanged;
        Drawer.SizeChanged += (_, _) => SyncDrawer(animate: false);
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _last = _clock.Elapsed;
        _timer.Start();
        SyncDrawer(animate: false);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = DataContext as MainViewModel;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.IsNarrow = Responsive.GetNarrow(Probe);
            _vm.IsCompact = Responsive.GetCompact(Probe);
        }
        SyncDrawer(animate: false);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed;
        var dt = (now - _last).TotalSeconds;
        _last = now;
        // A backgrounded tab can deliver one very late tick; cap it so the day does not jump.
        _vm?.Tick(Math.Min(dt, 0.5));
    }

    private void OnProbeChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_vm == null) return;
        if (e.Property == Responsive.NarrowProperty) _vm.IsNarrow = Responsive.GetNarrow(Probe);
        else if (e.Property == Responsive.CompactProperty) _vm.IsCompact = Responsive.GetCompact(Probe);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsDrawerOpen):
                SyncDrawer(animate: true);
                break;
            case nameof(MainViewModel.ActionNonce):
                ShowToast();
                break;
        }
    }

    // The drawer slides with a transform so its content stays laid out and the slide is smooth.
    private void SyncDrawer(bool animate)
    {
        var open = _vm?.IsDrawerOpen == true;
        var offset = Math.Max(480, Drawer.Bounds.Width + 60);
        Drawer.RenderTransform = TransformOperations.Parse(open ? "translateX(0px)" : $"translateX({offset:0}px)");
        Drawer.Opacity = open ? 1 : 0;
    }

    private void ShowToast()
    {
        if (string.IsNullOrEmpty(_vm?.LastAction)) return;
        Toast.Opacity = 1;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer(TimeSpan.FromSeconds(3.2), DispatcherPriority.Background, (_, _) =>
        {
            Toast.Opacity = 0;
            _toastTimer?.Stop();
        });
        _toastTimer.Start();
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm == null) return;
        var inText = e.Source is TextBox;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (ctrl && e.Key == Key.Z && !inText)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) _vm.RedoCommand.Execute(null);
            else _vm.UndoCommand.Execute(null);
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.Y && !inText)
        {
            _vm.RedoCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (_vm.IsScenarioPanelOpen) _vm.IsScenarioPanelOpen = false;
            else if (_vm.IsAboutOpen) _vm.IsAboutOpen = false;
            else if (_vm.IsFeedOpen) _vm.IsFeedOpen = false;
            else if (_vm.IsConflictListOpen) _vm.IsConflictListOpen = false;
            else if (_vm.IsDrawerOpen) _vm.CloseDrawerCommand.Execute(null);
            else if (_vm.IsWallboard) _vm.ToggleWallboardCommand.Execute(null);
            e.Handled = true;
        }
        else if (!ctrl && !inText && e.Source is not ComboBox && e.Source is not ComboBoxItem)
        {
            if (e.Key == Key.Space && e.Source is not Button)
            {
                _vm.TogglePlayCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.W)
            {
                _vm.ToggleWallboardCommand.Execute(null);
                e.Handled = true;
            }
        }
    }

    private void OnScenarioScrimPressed(object? sender, PointerPressedEventArgs e) => _vm!.IsScenarioPanelOpen = false;
    private void OnFeedScrimPressed(object? sender, PointerPressedEventArgs e) => _vm!.IsFeedOpen = false;
    private void OnAboutScrimPressed(object? sender, PointerPressedEventArgs e) => _vm!.IsAboutOpen = false;
    private void OnDrawerScrimPressed(object? sender, PointerPressedEventArgs e) => _vm?.CloseDrawerCommand.Execute(null);
}
