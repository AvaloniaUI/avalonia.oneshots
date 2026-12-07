using Avalonia.Controls;
using Avalonia.Interactivity;
using Etalon.Core;
using Etalon.ViewModels;

namespace Etalon.Views;

public partial class UncertaintyView : UserControl
{
    public UncertaintyView() => InitializeComponent();

    private void OnPreset(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string t } && DataContext is MainViewModel vm && double.TryParse(t, System.Globalization.NumberStyles.Float, Palette.Inv, out var p))
            vm.Session.Coverage = p;
    }
}
