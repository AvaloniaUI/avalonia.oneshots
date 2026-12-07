using Avalonia.Controls;
using Atrium.ViewModels;

namespace Atrium.Views;

/// <summary>Wallboard: clicking a band of the section shows that floor and restarts the cycle timer.</summary>
public partial class WallboardView : UserControl
{
    public WallboardView()
    {
        InitializeComponent();
        Section.FloorClicked += level =>
        {
            if (DataContext is WallboardViewModel vm && level >= 0 && level < vm.FloorRows.Count)
                vm.ShowFloorCommand.Execute(System.Linq.Enumerable.First(vm.FloorRows, r => r.Floor.Level == level));
        };
    }
}
