using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Transformation;
using ChargingKiosk.ViewModels;

namespace ChargingKiosk.Views;

public partial class MainView : UserControl
{
    private static readonly TransformOperations DrawerShut = TransformOperations.Parse("translateX(640px)");
    private static readonly TransformOperations DrawerOpen = TransformOperations.Parse("translateX(0px)");
    private MainViewModel? _vm;

    public MainView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
            _vm.PropertyChanged -= OnVmPropertyChanged;
        _vm = DataContext as MainViewModel;
        if (_vm is not null)
            _vm.PropertyChanged += OnVmPropertyChanged;
        SyncDrawer();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsDemoOpen))
            SyncDrawer();
    }

    // The drawer's transform is a local value with its own transition, so it retracts
    // the same way whatever container-query styles are active.
    private void SyncDrawer() => DemoDrawer.RenderTransform = _vm?.IsDemoOpen == true ? DrawerOpen : DrawerShut;

    private void OnScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.CloseDemoCommand.Execute(null);
    }
}
