using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LinneaDental.ViewModels;

namespace LinneaDental.Views;

public partial class TreatmentPlanView : UserControl
{
    private bool? _multiSelectOnArrival;

    public TreatmentPlanView()
    {
        InitializeComponent();
        Sequence.StepActivated += OnStepActivated;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is not TreatmentPlanViewModel vm) return;
        // "Select several" belongs to the session: start from its value and hand it back on leaving.
        _multiSelectOnArrival = vm.State.MultiSelect;
        vm.SyncMultiSelect();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (DataContext is TreatmentPlanViewModel vm && _multiSelectOnArrival is { } was) vm.State.MultiSelect = was;
        _multiSelectOnArrival = null;
    }

    /// <summary>On a stacked layout the editor lies below the chart: bring it into view when a step is tapped.</summary>
    private void OnStepActivated(object? sender, EventArgs e)
    {
        if (!Split.Stacked) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!Split.Stacked || !Editor.IsVisible) return;
            var top = Editor.TranslatePoint(default, Split);
            if (top is not { } p) return;
            var max = Math.Max(0, Page.Extent.Height - Page.Viewport.Height);
            Page.Offset = new Vector(0, Math.Clamp(p.Y - 8, 0, max));
        }, DispatcherPriority.Background);
    }

    private void OnBackToSequence(object? sender, RoutedEventArgs e)
    {
        Page.Offset = default;
        Sequence.Focus();
    }
}
