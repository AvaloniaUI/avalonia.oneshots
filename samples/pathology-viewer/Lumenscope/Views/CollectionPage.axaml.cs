using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Lumenscope.ViewModels;

namespace Lumenscope.Views;

public partial class CollectionPage : UserControl
{
    public CollectionPage() => InitializeComponent();

    void OnSlideDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainViewModel vm && sender is Control { DataContext: SpecimenItem item })
            vm.OpenSpecimenCommand.Execute(item);
    }

    void OnTourClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.OpenSpecimenCommand.Execute(vm.SelectedSpecimen);
        vm.StartTourCommand.Execute(null);
    }
}
