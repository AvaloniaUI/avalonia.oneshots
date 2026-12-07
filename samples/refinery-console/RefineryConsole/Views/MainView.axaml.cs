using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using RefineryConsole.Controls;
using RefineryConsole.Models;
using RefineryConsole.ViewModels;

namespace RefineryConsole.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _vm;

    public MainView()
    {
        InitializeComponent();
        Mini.Target = Synoptic;
        Synoptic.TagDrag += OnTagDrag;
        Synoptic.TagDragCancelled += () => _vm?.EndDrag(null, false);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.FitRequested -= FitDiagrams;
        _vm = DataContext as MainViewModel;
        if (_vm != null) _vm.FitRequested += FitDiagrams;
    }

    private PanZoomCanvas ActiveDiagram => _vm is { IsIso: true } ? Iso : Synoptic;

    private void FitDiagrams()
    {
        Synoptic.FitAll();
        Iso.FitAll();
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e) => ActiveDiagram.ZoomBy(1.35);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => ActiveDiagram.ZoomBy(1 / 1.35);
    private void OnFit(object? sender, RoutedEventArgs e) => ActiveDiagram.FitAll();

    // ---------------------------------------------------------------- dragging a reading to the historian

    private void OnTagDrag(Tag tag, PointerEventArgs e, int phase)
    {
        if (_vm == null) return;
        var inHost = e.GetPosition(WorkspaceHost);
        // the drop zone is the strip along the bottom of the workspace and everything below it (the dock)
        bool hot = inHost.X >= 0 && inHost.X <= WorkspaceHost.Bounds.Width && inHost.Y >= WorkspaceHost.Bounds.Height - 40;
        var p = e.GetPosition(Shell);
        double x = Math.Clamp(p.X + 14, 0, Math.Max(0, Shell.Bounds.Width - 220));
        double y = Math.Clamp(p.Y + 16, 0, Math.Max(0, Shell.Bounds.Height - 30));
        if (phase == 0) _vm.BeginDrag(tag);
        _vm.MoveDrag(x, y, hot);
        if (phase == 2) _vm.EndDrag(tag, hot);
    }

    // ---------------------------------------------------------------- resizable panels

    private void OnInspectorWidthDrag(object? sender, VectorEventArgs e)
    {
        if (_vm == null) return;
        double max = Math.Max(280, Shell.Bounds.Width - 360);
        _vm.InspectorWidth = Math.Clamp(_vm.InspectorWidth - e.Vector.X, 280, Math.Min(640, max));
    }

    private void OnInspectorHeightDrag(object? sender, VectorEventArgs e)
    {
        if (_vm == null) return;
        double max = Math.Max(200, Shell.Bounds.Height - 190);
        _vm.SheetHeight = Math.Clamp(_vm.SheetHeight - e.Vector.Y, 160, max);
    }

    private void OnDockDrag(object? sender, VectorEventArgs e)
    {
        if (_vm == null) return;
        double max = Math.Max(140, MainHost.Bounds.Height - 180);
        _vm.DockHeight = Math.Clamp(_vm.DockHeight - e.Vector.Y, 120, Math.Min(460, max));
    }
}
