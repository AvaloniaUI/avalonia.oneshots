using Avalonia.Controls;
using Avalonia.Interactivity;
using Lumenscope.Models;
using Lumenscope.ViewModels;

namespace Lumenscope.Views;

public partial class InstrumentPanel : UserControl
{
    public InstrumentPanel() => InitializeComponent();

    void OnInspectClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.Scope.UseTool(CanvasTool.Inspect);
    }
}
