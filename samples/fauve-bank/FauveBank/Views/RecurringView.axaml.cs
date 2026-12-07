using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using FauveBank.ViewModels;

namespace FauveBank.Views;

public partial class RecurringView : UserControl
{
    private RecurringViewModel? _vm;

    public RecurringView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Hook(DataContext as RecurringViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Hook(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.IsAttachedToVisualTree()) Hook(DataContext as RecurringViewModel);
    }

    private void Hook(RecurringViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm)) return;
        if (_vm is not null) _vm.PropertyChanged -= OnVmChanged;
        _vm = vm;
        if (_vm is null) return;
        _vm.PropertyChanged += OnVmChanged;
        ApplyAxis();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RecurringViewModel.AxisMin) or nameof(RecurringViewModel.AxisMax)) ApplyAxis();
        else if (e.PropertyName == nameof(RecurringViewModel.SelectedDay)) Reveal();
    }

    // The value axis is not part of the visual tree, so its range is pushed from the view model here.
    private void ApplyAxis()
    {
        if (_vm is null) return;
        FlowAxis.Minimum = _vm.AxisMin;
        FlowAxis.Maximum = _vm.AxisMax;
    }

    // Keep the selected day in view while the chart cursor is dragged.
    private void Reveal()
    {
        if (_vm?.SelectedDay is not { } day || _vm.Days.Count == 0) return;
        var column = CalScroll.Extent.Width / _vm.Days.Count;
        if (column <= 0) return;
        var view = CalScroll.Viewport.Width;
        var left = day.Index * column;
        var x = CalScroll.Offset.X;
        if (left < x) x = left;
        else if (left + column > x + view) x = left + column - view;
        else return;
        CalScroll.Offset = new Vector(Math.Max(0, x), 0);
    }
}
