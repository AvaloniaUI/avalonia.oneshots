using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using PcbThermal.ViewModels;

namespace PcbThermal.Views;

public partial class MainView : UserControl
{
    private bool _sized;

    public MainView()
    {
        InitializeComponent();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        // On a phone-sized view start with the timeline collapsed so the canvas keeps most of the height.
        if (_sized || e.NewSize.Width < 1 || DataContext is not MainViewModel vm) return;
        _sized = true;
        if (e.NewSize.Width < 700 || e.NewSize.Height < 620) vm.IsTimelineExpanded = false;
    }

    private void OnScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.CloseDrawersCommand.Execute(null);
    }
}
