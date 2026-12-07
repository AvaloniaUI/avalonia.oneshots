using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProcessStudio.Controls;
using ProcessStudio.Model;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _vm;
    private bool _attached;
    private TimeSpan? _lastFrame;
    private double _midClock;
    private double _secondaryFraction = 0.52;
    private bool _splitting;
    private double _splitStartY;
    private double _splitStartHeight;

    private LibraryItem? _libItem;
    private Point _libDown;
    private bool _libDragging;

    private Instrument? _tagInst;

    public MainView()
    {
        InitializeComponent();
        MiniMapView.Canvas = Canvas;
        Canvas.TagDragged += OnTagDragged;
        ZoomIn.Click += (_, _) => Canvas.ZoomBy(1.3);
        ZoomOut.Click += (_, _) => Canvas.ZoomBy(1 / 1.3);
        FitButton.Click += (_, _) => Canvas.FitAll();

        Splitter.PointerPressed += OnSplitterPressed;
        Splitter.PointerMoved += OnSplitterMoved;
        Splitter.PointerReleased += OnSplitterReleased;

        LibraryList.AddHandler(PointerPressedEvent, OnLibraryPressed, RoutingStrategies.Bubble, true);
        Root.AddHandler(PointerMovedEvent, OnRootPointerMoved, RoutingStrategies.Bubble, true);
        Root.AddHandler(PointerReleasedEvent, OnRootPointerReleased, RoutingStrategies.Bubble, true);
        Root.AddHandler(KeyDownEvent, OnRootKeyDown, RoutingStrategies.Bubble, true);
        MenuScrim.PointerPressed += (_, _) =>
        {
            if (_vm != null) _vm.IsProcessMenuOpen = false;
        };

        Probe.PropertyChanged += (_, e) =>
        {
            if (e.Property == Responsive.MediumProperty || e.Property == Responsive.NarrowProperty) ApplyBreakpoint();
        };
        Center.SizeChanged += (_, _) => ApplySecondaryHeight();
        Work.SizeChanged += (_, _) => ApplyInspectorHeight();
    }

    private bool IsMedium => Responsive.GetMedium(Probe);

    private bool IsNarrow => Responsive.GetNarrow(Probe);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Bind(DataContext as MainViewModel);
    }

    private void Bind(MainViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.SelectionChanged -= OnSelectionChanged;
        }
        _vm = vm;
        Canvas.Vm = vm;
        Legend.Vm = vm;
        Timeline.Vm = vm;
        InspectionView.Bind(vm, Canvas);
        AnalysisView.Bind(vm);
        BalanceView.Bind(vm);
        if (vm != null)
        {
            vm.PropertyChanged += OnVmPropertyChanged;
            vm.SelectionChanged += OnSelectionChanged;
        }
        ApplyBreakpoint();
    }

    // ------------------------------------------------------------------ frame loop

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        _lastFrame = null;
        RequestFrame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
    }

    private void RequestFrame() => TopLevel.GetTopLevel(this)?.RequestAnimationFrame(OnFrame);

    private void OnFrame(TimeSpan time)
    {
        if (!_attached) return;
        var dt = _lastFrame is { } last ? (time - last).TotalSeconds : 1 / 60.0;
        _lastFrame = time;
        dt = Math.Clamp(dt, 0, 0.1);
        var vm = _vm;
        // Ask for the next frame first, so one faulty frame can never stop the clock for good.
        RequestFrame();
        if (vm != null)
        {
            vm.Tick(dt);
            Canvas.Advance(dt);
            if (!vm.IsInspecting) Canvas.InvalidateVisual();
            else InspectionView.Advance(dt);
            _midClock += dt;
            if (_midClock >= 1 / 15.0)
            {
                _midClock = 0;
                if (MiniMapView.IsEffectivelyVisible) MiniMapView.InvalidateVisual();
                Timeline.InvalidateVisual();
                if (Legend.IsEffectivelyVisible) Legend.InvalidateVisual();
            }
        }
    }

    // ------------------------------------------------------------------ layout

    private void ApplyBreakpoint()
    {
        if (_vm == null) return;
        _vm.IsInspectorOpen = !IsMedium || _vm.HasSelection;
        if (IsNarrow && _secondaryFraction < 0.5) _secondaryFraction = 0.56;
        ApplySecondaryHeight();
        ApplyInspectorHeight();
    }

    private void ApplySecondaryHeight()
    {
        if (_vm == null) return;
        var row = Center.RowDefinitions[2];
        var h = Center.Bounds.Height;
        if (!_vm.HasSecondary || h < 50)
        {
            row.Height = GridLength.Auto;
            return;
        }
        row.Height = new GridLength(Math.Clamp(h * _secondaryFraction, Math.Min(180, h * 0.4), Math.Max(120, h - 110)));
    }

    private void ApplyInspectorHeight()
    {
        InspectorHost.Height = IsNarrow ? Math.Max(240, Work.Bounds.Height * 0.66) : double.NaN;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsInspecting) when _vm!.IsInspecting:
                InspectionView.Open();
                break;
            case nameof(MainViewModel.Workspace):
                ApplySecondaryHeight();
                break;
        }
    }

    private void OnSelectionChanged(bool fly)
    {
        if (_vm != null && IsMedium) _vm.IsInspectorOpen = _vm.HasSelection;
    }

    private void OnSplitterPressed(object? sender, PointerPressedEventArgs e)
    {
        _splitting = true;
        _splitStartY = e.GetPosition(Center).Y;
        _splitStartHeight = SecondaryHost.Bounds.Height;
        e.Pointer.Capture(Splitter);
        e.Handled = true;
    }

    private void OnSplitterMoved(object? sender, PointerEventArgs e)
    {
        if (!_splitting) return;
        var h = Center.Bounds.Height;
        if (h < 50) return;
        var target = _splitStartHeight - (e.GetPosition(Center).Y - _splitStartY);
        _secondaryFraction = Math.Clamp(target / h, 0.18, 0.85);
        ApplySecondaryHeight();
    }

    private void OnSplitterReleased(object? sender, PointerReleasedEventArgs e)
    {
        _splitting = false;
        e.Pointer.Capture(null);
    }

    private void OnRootKeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm == null || e.Key != Key.Escape) return;
        if (_vm.IsProcessMenuOpen) _vm.IsProcessMenuOpen = false;
        else if (_vm.IsInspecting) _vm.IsInspecting = false;
        else return;
        e.Handled = true;
    }

    // ------------------------------------------------------------------ library drag and drop

    private void OnLibraryPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm == null || e.Source is not Visual source) return;
        LibraryItem? item = null;
        for (Visual? v = source; v != null && v != LibraryList; v = v.GetVisualParent())
        {
            if (v is StyledElement { DataContext: LibraryItem li })
            {
                item = li;
                break;
            }
        }
        if (item == null) return;
        _libItem = item;
        _libDown = e.GetPosition(Root);
        _libDragging = false;
        e.Pointer.Capture(Root);
        e.Handled = true;
    }

    private bool OverCanvas(PointerEventArgs e, out Point canvasPoint)
    {
        canvasPoint = e.GetPosition(Canvas);
        if (!new Rect(Canvas.Bounds.Size).Contains(canvasPoint)) return false;
        if (Library.IsEffectivelyVisible && new Rect(Library.Bounds.Size).Contains(e.GetPosition(Library))) return false;
        return true;
    }

    private void ShowGhost(LibraryItem? icon, string text, Point at)
    {
        GhostIcon.Item = icon;
        GhostIcon.IsVisible = icon != null;
        GhostText.Text = text;
        Ghost.IsVisible = true;
        MoveGhost(at);
    }

    private void MoveGhost(Point at)
    {
        Avalonia.Controls.Canvas.SetLeft(Ghost, at.X + 14);
        Avalonia.Controls.Canvas.SetTop(Ghost, at.Y + 14);
    }

    private void OnRootPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_libItem == null) return;
        var p = e.GetPosition(Root);
        if (!_libDragging)
        {
            if (((Vector)(p - _libDown)).Length < 6) return;
            _libDragging = true;
            ShowGhost(_libItem, _libItem.Title.ToUpperInvariant(), p);
        }
        MoveGhost(p);
        Canvas.PreviewLibrary(OverCanvas(e, out var cp) ? _libItem : null, cp);
    }

    private void OnRootPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_libItem == null || _vm == null) return;
        var item = _libItem;
        _libItem = null;
        Ghost.IsVisible = false;
        e.Pointer.Capture(null);
        if (_libDragging)
        {
            if (OverCanvas(e, out var cp)) Canvas.DropLibrary(item, cp);
            else Canvas.PreviewLibrary(null, default);
        }
        else if (item.Kind == LibraryKind.Equipment)
        {
            // A tap places the equipment in the middle of the visible drawing.
            var centre = new Point(Canvas.Bounds.Width / 2 + (Library.IsVisible ? Library.Bounds.Width / 2 : 0), Canvas.Bounds.Height / 2);
            Canvas.DropLibrary(item, centre);
        }
        else
        {
            _vm.ShowToast(item.Kind == LibraryKind.Pipe ? "Drag the process line onto the equipment it should leave from" : "Drag the transmitter onto a piece of equipment");
        }
        _libDragging = false;
    }

    // ------------------------------------------------------------------ instrument tags to the analysis canvas

    private bool OverPlotTarget(PointerEventArgs? e)
    {
        if (e == null) return false;
        if (AnalysisView.IsEffectivelyVisible && new Rect(AnalysisView.Bounds.Size).Contains(e.GetPosition(AnalysisView))) return true;
        return DropZone.IsVisible && new Rect(DropZone.Bounds.Size).Contains(e.GetPosition(DropZone));
    }

    private void OnTagDragged(Instrument inst, TagDragPhase phase, PointerEventArgs? e)
    {
        var vm = _vm;
        if (vm == null) return;
        switch (phase)
        {
            case TagDragPhase.Start:
                _tagInst = inst;
                var icon = LibraryItem.Lines.FirstOrDefault(l => l.Kind == LibraryKind.Instrument && l.Instrument == inst.Kind);
                ShowGhost(icon, $"{inst.Tag}  →  PLOT", e?.GetPosition(Root) ?? default);
                DropZone.IsVisible = !vm.IsAnalysis;
                vm.Analysis.IsDropTarget = true;
                break;
            case TagDragPhase.Move when e != null:
                MoveGhost(e.GetPosition(Root));
                var over = OverPlotTarget(e);
                Ghost.BorderBrush = over ? Rendering.Bp.Brush(Rendering.Bp.Turquoise) : Rendering.Bp.Brush(Rendering.Bp.Ink, 0.5);
                break;
            case TagDragPhase.Drop:
                if (OverPlotTarget(e))
                {
                    vm.Workspace = Workspace.Analysis;
                    vm.Analysis.AddPlot(inst.Id);
                }
                EndTagDrag();
                break;
            default:
                EndTagDrag();
                break;
        }
    }

    private void EndTagDrag()
    {
        _tagInst = null;
        Ghost.IsVisible = false;
        DropZone.IsVisible = false;
        if (_vm != null) _vm.Analysis.IsDropTarget = false;
    }
}
