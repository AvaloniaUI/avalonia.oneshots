using Avalonia.Controls;
using Avalonia.Input;
using FlightDispatch.ViewModels;

namespace FlightDispatch.Views;

public partial class ActionDrawer : UserControl
{
    public ActionDrawer()
    {
        InitializeComponent();
    }

    // Clicking outside the drawer dismisses it.
    private void OnScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.Drawer.CloseCommand.Execute(null);
        }
    }
}
