using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Lumenscope.ViewModels;

namespace Lumenscope.Views;

public partial class MainView : UserControl
{
    MainViewModel? _vm;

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

    /// <summary>On desktop, full-screen mode also takes the window full screen; in the browser it fills the page.</summary>
    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsImmersive) || _vm == null) return;
        if (TopLevel.GetTopLevel(this) is Window w)
            w.WindowState = _vm.IsImmersive ? WindowState.FullScreen : WindowState.Normal;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _vm is { } vm)
        {
            if (vm.ShowAbout) vm.ShowAbout = false;
            else if (vm.IsImmersive) vm.IsImmersive = false;
            else if (vm.IsTourActive) vm.EndTourCommand.Execute(null);
        }
    }

    void OnScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm != null) _vm.ShowAbout = false;
    }

    void OnSheetPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;
}
