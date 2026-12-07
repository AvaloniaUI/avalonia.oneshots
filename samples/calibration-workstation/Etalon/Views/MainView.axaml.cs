using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Etalon.ViewModels;

namespace Etalon.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _vm;

    public MainView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(System.EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = DataContext as MainViewModel;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.SelectedTab) || _vm == null) return;
        Border? target = _vm.Current switch
        {
            Workspace.Bench => WsBench,
            Workspace.Uncertainty => WsUncertainty,
            Workspace.Hysteresis => WsHysteresis,
            Workspace.Compare => WsCompare,
            Workspace.History => WsHistory,
            Workspace.Report => WsReport,
            _ => WsCalibrate,
        };
        Scroller.Offset = default;
        // Settle the incoming sheet in: start faint and slightly lowered, then let the transitions run.
        var transitions = target.Transitions;
        target.Transitions = null;
        target.Opacity = 0;
        target.RenderTransform = TransformOperations.Parse("translateY(10px)");
        target.Transitions = transitions;
        Dispatcher.UIThread.Post(() =>
        {
            target.Opacity = 1;
            target.RenderTransform = TransformOperations.Parse("translateY(0px)");
        }, DispatcherPriority.Background);
    }
}
