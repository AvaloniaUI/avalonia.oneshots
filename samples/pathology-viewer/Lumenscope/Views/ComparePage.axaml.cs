using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Lumenscope.Controls;
using Lumenscope.ViewModels;

namespace Lumenscope.Views;

public partial class ComparePage : UserControl
{
    CompareViewModel? _vm;

    public ComparePage() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = (DataContext as MainViewModel)?.Compare;
        if (_vm != null) _vm.PropertyChanged += OnVmChanged;
        Arrange();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == Breakpoints.MidProperty) Arrange();
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CompareViewModel.Mode)) Arrange();
    }

    /// <summary>Split: one pane. Two: side by side, or stacked when compact. Four: a 2×2 grid.</summary>
    void Arrange()
    {
        if (_vm == null) return;
        bool mid = Breakpoints.GetMid(this);
        PaneB.IsVisible = !_vm.IsSplit;
        PaneC.IsVisible = PaneD.IsVisible = _vm.IsFour;
        (Panes.Columns, Panes.Rows) = _vm.Mode switch
        {
            CompareMode.Split => (1, 1),
            CompareMode.Two => mid ? (2, 1) : (1, 2),
            _ => (2, 2)
        };
        // The split pane's own caption names the left stain; its picker stays top-right like the others.
        foreach (var p in new[] { PaneA, PaneB, PaneC, PaneD }) p.Margin = new Thickness(0.5);
    }
}
