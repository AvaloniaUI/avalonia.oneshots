using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Lumenscope.Controls;
using Lumenscope.ViewModels;

namespace Lumenscope.Views;

/// <summary>
/// The stage. Placement of the floating instruments depends on the width class and on the view model's state
/// (panel open, full screen, tour), so it is arranged here rather than in a tangle of styles.
/// </summary>
public partial class MicroscopePage : UserControl
{
    MainViewModel? _vm;
    IDisposable? _hintTimer;

    public MicroscopePage()
    {
        InitializeComponent();
        Scope.Inspected += w => _vm?.Scope.Inspect(w);
        Scope.AnnotationCreated += _ =>
        {
            if (_vm != null && Breakpoints.GetWide(this)) _vm.Tab = SideTab.Annotate;
        };
        Stage.AddHandler(PointerMovedEvent, OnStagePointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        SizeChanged += (_, _) => UpdateChrome();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as MainViewModel;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
        UpdateChrome();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == Breakpoints.WideProperty || change.Property == Breakpoints.MidProperty) UpdateChrome();
        if (change.Property == IsVisibleProperty && IsVisible) Dispatcher.UIThread.Post(() => Scope.Focus());
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsImmersive):
                UpdateChrome();
                if (_vm!.IsImmersive) FlashHint();
                break;
            case nameof(MainViewModel.IsPanelOpen):
            case nameof(MainViewModel.ShowNavigator):
            case nameof(MainViewModel.IsTourActive):
            case nameof(MainViewModel.CanTourNext):
                UpdateChrome();
                break;
        }
    }

    void UpdateChrome()
    {
        if (_vm == null) return;
        bool wide = Breakpoints.GetWide(this), mid = Breakpoints.GetMid(this);
        bool chrome = !_vm.IsImmersive;

        // Instrument panel: a docked column when wide, otherwise a bottom sheet over the stage.
        SidePanel.IsVisible = chrome && (wide || _vm.IsPanelOpen);
        if (wide)
        {
            Grid.SetColumn(SidePanel, 1);
            SidePanel.Width = 350;
            SidePanel.Height = double.NaN;
            SidePanel.MaxWidth = double.PositiveInfinity;
            SidePanel.VerticalAlignment = VerticalAlignment.Stretch;
            SidePanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            SidePanel.BorderThickness = new Thickness(1, 0, 0, 0);
            SidePanel.CornerRadius = default;
            SidePanel.BoxShadow = default;
            SheetHeader.IsVisible = false;
        }
        else
        {
            Grid.SetColumn(SidePanel, 0);
            SidePanel.Width = double.NaN;
            SidePanel.Height = Math.Max(260, Math.Min(Bounds.Height * 0.62, 680));
            SidePanel.MaxWidth = 620;
            SidePanel.VerticalAlignment = VerticalAlignment.Bottom;
            SidePanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            SidePanel.BorderThickness = new Thickness(1, 1, 1, 0);
            SidePanel.CornerRadius = new CornerRadius(16, 16, 0, 0);
            SidePanel.BoxShadow = BoxShadows.Parse("0 -8 30 0 #383B1F3A");
            SheetHeader.IsVisible = true;
        }
        PanelButton.IsVisible = !wide;

        ToolDock.IsVisible = chrome;
        Dock.IsVisible = chrome;

        // Compact: navigator shrinks and drops below the tool row; the turret stacks above the scale bar.
        NavDock.IsVisible = chrome && _vm.ShowNavigator && (mid || !_vm.IsTourActive);
        Navigator.Width = mid ? 210 : 128;
        Navigator.Height = mid ? 150 : 92;
        NavDock.Margin = mid ? new Thickness(10) : new Thickness(10, 64, 10, 10);

        Dock.Orientation = mid ? Orientation.Horizontal : Orientation.Vertical;
        Dock.Margin = mid ? new Thickness(12) : new Thickness(12, 12, 12, 92);

        TourCard.VerticalAlignment = mid ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        TourCard.Margin = mid ? new Thickness(12, 0, 12, 78) : new Thickness(8, 62, 8, 0);
        TourNextText.Text = _vm.CanTourNext ? "Next stop" : "Finish";
    }

    void FlashHint()
    {
        _hintTimer?.Dispose();
        ImmersiveHint.Opacity = 1;
        _hintTimer = DispatcherTimer.RunOnce(() => ImmersiveHint.Opacity = 0, TimeSpan.FromSeconds(3.2));
    }

    void OnStagePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_vm is not { IsImmersive: true } vm) return;
        double x = e.GetPosition(Stage).X;
        if (x < 22) vm.IsEdgePaletteOpen = true;
        else if (vm.IsEdgePaletteOpen && x > EdgePalette.Bounds.Right + 70) vm.IsEdgePaletteOpen = false;
    }

    void OnEdgeHandlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm != null) _vm.IsEdgePaletteOpen = !_vm.IsEdgePaletteOpen;
        e.Handled = true;
    }
}
