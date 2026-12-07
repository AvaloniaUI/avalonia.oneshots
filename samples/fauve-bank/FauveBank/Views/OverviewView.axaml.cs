using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using FauveBank.ViewModels;

namespace FauveBank.Views;

public partial class OverviewView : UserControl
{
    private OverviewViewModel? _vm;

    public OverviewView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Hook(DataContext as OverviewViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Hook(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.IsAttachedToVisualTree()) Hook(DataContext as OverviewViewModel);
    }

    private void Hook(OverviewViewModel? vm)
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
        if (e.PropertyName is nameof(OverviewViewModel.AxisMin) or nameof(OverviewViewModel.AxisMax)) ApplyAxis();
    }

    // The value axis is not part of the visual tree, so its range is pushed from the view model here.
    private void ApplyAxis()
    {
        if (_vm is null) return;
        HeroAxis.Minimum = _vm.AxisMin;
        HeroAxis.Maximum = _vm.AxisMax;
    }
}
