using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Atrium.Models;
using Atrium.ViewModels;

namespace Atrium.Views;

/// <summary>The model workspace: wires the model control's gestures to the shared selection.</summary>
public partial class ModelView : UserControl
{
    MainViewModel? _vm;

    public ModelView()
    {
        InitializeComponent();
        Model.BedClicked += b => _vm?.ShowBed(b, switchToModel: false);
        Model.RoomClicked += r => { if (_vm is null) return; _vm.SelectedBed = null; _vm.SelectedRoom = r; };
        Model.FloorClicked += lv => { if (_vm is not null) _vm.FocusLevel = lv; };
        Model.BackgroundClicked += () => _vm?.ClearSelection();
        Model.TransferDropped += (from, to) =>
        {
            if (_vm is null) return;
            _vm.Section = Workspace.Transfers;
            _vm.Transfers.Dropped(from, to);
        };
    }

    protected override void OnDataContextChanged(System.EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) { _vm.FlyToBed -= OnFlyToBed; _vm.FlyToRoom -= OnFlyToRoom; _vm.ResetCamera -= OnReset; }
        _vm = DataContext as MainViewModel;
        if (_vm is not null) { _vm.FlyToBed += OnFlyToBed; _vm.FlyToRoom += OnFlyToRoom; _vm.ResetCamera += OnReset; }
    }

    void OnFlyToBed(Bed b) => Model.FlyTo(b);
    void OnFlyToRoom(Room r) => Model.FlyTo(r);
    void OnReset() => Model.ResetView();

    void OnRotateLeft(object? s, RoutedEventArgs e) => Model.RotateBy(-45);
    void OnRotateRight(object? s, RoutedEventArgs e) => Model.RotateBy(45);
    void OnZoomIn(object? s, RoutedEventArgs e) => Model.ZoomBy(1.35);
    void OnZoomOut(object? s, RoutedEventArgs e) => Model.ZoomBy(1 / 1.35);
    void OnResetView(object? s, RoutedEventArgs e) => Model.ResetView();
}
