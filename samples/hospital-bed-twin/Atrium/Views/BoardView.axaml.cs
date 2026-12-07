using Avalonia.Controls;
using Avalonia.Input;
using Atrium.ViewModels;

namespace Atrium.Views;

public partial class BoardView : UserControl
{
    public BoardView() => InitializeComponent();

    void OnSelection(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is BoardViewModel vm && e.AddedItems.Count > 0 && e.AddedItems[0] is PatientRow r) vm.Selected = r;
    }

    void OnScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is BoardViewModel vm) vm.PickerOpen = false;
    }
}
