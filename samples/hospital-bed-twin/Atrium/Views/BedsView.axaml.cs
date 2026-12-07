using System.ComponentModel;
using Avalonia.Controls;
using Atrium.ViewModels;

namespace Atrium.Views;

/// <summary>The bed table. Column visibility and custom sort orders are set here; a selected bed is found on the locator model.</summary>
public partial class BedsView : UserControl
{
    BedTableViewModel? _vm;

    public BedsView()
    {
        InitializeComponent();
        // floors sort by level, statuses by their order, not alphabetically
        Table.Columns[1].CompareAscending = (a, b) => Key(a, r => r.FloorSort).CompareTo(Key(b, r => r.FloorSort));
        Table.Columns[1].CompareDescending = (a, b) => Key(b, r => r.FloorSort).CompareTo(Key(a, r => r.FloorSort));
        Table.Columns[3].CompareAscending = (a, b) => Key(a, r => r.StatusSort).CompareTo(Key(b, r => r.StatusSort));
        Table.Columns[3].CompareDescending = (a, b) => Key(b, r => r.StatusSort).CompareTo(Key(a, r => r.StatusSort));
        Table.Columns[4].CompareAscending = (a, b) => Key(a, r => r.Occupancy).CompareTo(Key(b, r => r.Occupancy));
        Table.Columns[4].CompareDescending = (a, b) => Key(b, r => r.Occupancy).CompareTo(Key(a, r => r.Occupancy));
    }

    static double Key(object? o, System.Func<TableRow, double> f) => o is TableRow r ? f(r) : 0;

    protected override void OnDataContextChanged(System.EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) { _vm.LocateRequested -= OnLocate; _vm.PropertyChanged -= OnVmChanged; }
        _vm = DataContext as BedTableViewModel;
        if (_vm is not null) { _vm.LocateRequested += OnLocate; _vm.PropertyChanged += OnVmChanged; ApplyColumns(); }
    }

    void OnLocate(Atrium.Models.Bed b) => Locator.FlyTo(b, 14);

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BedTableViewModel.ShowFloor) or nameof(BedTableViewModel.ShowRoom) or nameof(BedTableViewModel.ShowPatient)
            or nameof(BedTableViewModel.ShowSince) or nameof(BedTableViewModel.ShowExpected))
            ApplyColumns();
    }

    void ApplyColumns()
    {
        if (_vm is null) return;
        Table.Columns[1].IsVisible = _vm.ShowFloor;
        Table.Columns[2].IsVisible = _vm.ShowRoom;
        Table.Columns[5].IsVisible = _vm.ShowPatient;
        Table.Columns[6].IsVisible = _vm.ShowSince;
        Table.Columns[7].IsVisible = _vm.ShowExpected;
    }
}
