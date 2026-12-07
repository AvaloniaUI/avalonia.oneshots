using Avalonia.Controls;
using Quartermaster.ViewModels;

namespace Quartermaster.Views;

public partial class MaintenanceView : UserControl
{
    public MaintenanceView()
    {
        InitializeComponent();
        // the zoom presets are expressed in weeks, so the view model needs the board's pixel width
        Board.SizeChanged += (_, e) => (DataContext as MaintenanceVm)?.SetViewWidth(e.NewSize.Width);
        DataContextChanged += (_, _) =>
        {
            if (Board.Bounds.Width > 0) (DataContext as MaintenanceVm)?.SetViewWidth(Board.Bounds.Width);
        };
    }
}
