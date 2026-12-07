using Avalonia.Controls;
using Avalonia.Input;
using Atrium.ViewModels;

namespace Atrium.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
    }

    void OnScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.NavOpen = false;
    }
}
