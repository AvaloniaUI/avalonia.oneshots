using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AtcSimulator.Controls;
using AtcSimulator.ViewModels;

namespace AtcSimulator.Views;

public partial class MainView : UserControl
{

    private MainViewModel? _vm;
    private TopLevel? _top;
    private TimeSpan _last;
    private bool _running;

    // Strip drag state.
    private FlightStripViewModel? _dragStrip;
    private Point _dragStart;
    private bool _dragging, _dropValid;
    private StripBay _dropBay;
    private int _dropIndex;

    // Analysis panel resize state.
    private bool _resizing;
    private double _resizeStartY, _resizeStartHeight;

    public MainView()
    {
        InitializeComponent();
        ProfileChart.DataPointClicked += (_, e) => _vm?.ProfilePicked(e.DataPointIndex);
        SizeChanged += (_, _) => { if (Bounds.Width > 0) _vm?.SetWidth(Bounds.Width); };
    }

    private MapControlBase ActiveMap => _vm is { IsSurfaceMode: true } ? SurfaceMap : Radar;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null)
        {
            _vm.FocusRequested -= OnFocusRequested;
            _vm.StripRevealRequested -= OnStripReveal;
            _vm.ScenarioLoaded -= OnScenarioLoaded;
        }
        _vm = DataContext as MainViewModel;
        Radar.Vm = _vm;
        SurfaceMap.Vm = _vm;
        if (_vm == null) return;
        _vm.FocusRequested += OnFocusRequested;
        _vm.StripRevealRequested += OnStripReveal;
        _vm.ScenarioLoaded += OnScenarioLoaded;
        if (Bounds.Width > 0) _vm.SetWidth(Bounds.Width);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _running = true;
        _last = default;
        _top?.RequestAnimationFrame(OnFrame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _running = false;
    }

    /// <summary>One simulation and render step. Capped at about 30 frames a second, which is plenty for radar motion.</summary>
    private void OnFrame(TimeSpan now)
    {
        if (!_running) return;
        _top?.RequestAnimationFrame(OnFrame);
        if (_last == default)
        {
            _last = now;
            return;
        }
        var dt = (now - _last).TotalSeconds;
        if (dt < 0.030) return;
        _last = now;
        dt = Math.Min(dt, 0.1);
        if (_vm == null) return;

        _vm.Tick(dt);
        var map = ActiveMap;
        map.Advance(dt);
        map.InvalidateVisual();
    }

    private void OnFocusRequested(Simulation.Vec2 pos) => Radar.CenterOn(pos, 2.4);

    private void OnScenarioLoaded()
    {
        Radar.ClearMeasures();
        Radar.ResetLabels();
        Radar.ResetView();
        SurfaceMap.ResetView();
    }

    private ItemsControl ItemsFor(StripBay bay) => bay switch
    {
        StripBay.Arrival => ItemsArrival,
        StripBay.Departure => ItemsDeparture,
        StripBay.Transit => ItemsTransit,
        _ => ItemsCompleted,
    };

    private Control BayPanel(StripBay bay) => bay switch
    {
        StripBay.Arrival => BayArrival,
        StripBay.Departure => BayDeparture,
        StripBay.Transit => BayTransit,
        _ => BayCompleted,
    };

    private void OnStripReveal(FlightStripViewModel strip) => ItemsFor(strip.Bay).ContainerFromItem(strip)?.BringIntoView();

    // ───────────────────────────── radar buttons ─────────────────────────────

    private void ZoomIn_Click(object? sender, RoutedEventArgs e) => ActiveMap.ZoomBy(1.5);
    private void ZoomOut_Click(object? sender, RoutedEventArgs e) => ActiveMap.ZoomBy(1 / 1.5);
    private void ZoomHome_Click(object? sender, RoutedEventArgs e) => ActiveMap.ResetView();
    private void ResetLabels_Click(object? sender, RoutedEventArgs e) => Radar.ResetLabels();

    private void ClearTools_Click(object? sender, RoutedEventArgs e)
    {
        Radar.ClearMeasures();
        _vm?.ClearInspectCommand.Execute(null);
    }

    private void ScenarioBackdrop_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm != null) _vm.IsScenarioMenuOpen = false;
    }

    // ───────────────────────────── analysis panel resize ─────────────────────────────

    private void Handle_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm == null || sender is not Control c) return;
        _resizing = true;
        _resizeStartY = e.GetPosition(this).Y;
        _resizeStartHeight = _vm.IsAnalysisOpen ? _vm.AnalysisHeight : 0;
        e.Pointer.Capture(c);
        e.Handled = true;
    }

    private void Handle_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_resizing || _vm == null) return;
        var wanted = _resizeStartHeight + (_resizeStartY - e.GetPosition(this).Y);
        if (wanted < 50)
        {
            _vm.IsAnalysisOpen = false;
            return;
        }
        _vm.IsAnalysisOpen = true;
        _vm.AnalysisHeight = Math.Clamp(wanted, 96, Math.Max(140, Bounds.Height * 0.6));
    }

    private void Handle_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _resizing = false;
        e.Pointer.Capture(null);
    }

    // ───────────────────────────── strip drag and drop ─────────────────────────────

    private void Strip_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control c || c.DataContext is not FlightStripViewModel strip) return;
        if (!e.GetCurrentPoint(c).Properties.IsLeftButtonPressed) return;
        _dragStrip = strip;
        _dragStart = e.GetPosition(this);
        _dragging = false;
        // The colour tab is a grip: it takes the pointer at once, so a finger can drag a strip
        // without the board scrolling underneath it.
        if (e.Source is Control { } src && src.Classes.Contains("grip"))
        {
            e.Pointer.Capture(c);
            e.Handled = true;
        }
    }

    private void Strip_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStrip == null || sender is not Control c) return;
        var p = e.GetPosition(this);
        if (!_dragging)
        {
            if (Math.Abs(p.X - _dragStart.X) < 6 && Math.Abs(p.Y - _dragStart.Y) < 6) return;
            _dragging = true;
            e.Pointer.Capture(c);
            DragGhostText.Text = $"{_dragStrip.Callsign}  {_dragStrip.Dep} > {_dragStrip.Arr}";
            DragGhost.IsVisible = true;
        }
        Canvas.SetLeft(DragGhost, p.X + 10);
        Canvas.SetTop(DragGhost, p.Y - 12);

        // Scroll the board when the strip is held near its top or bottom edge.
        var inScroll = this.TranslatePoint(p, StripScroll);
        if (inScroll is { } sp)
        {
            if (sp.Y < 28) StripScroll.Offset = StripScroll.Offset.WithY(Math.Max(0, StripScroll.Offset.Y - 14));
            else if (sp.Y > StripScroll.Bounds.Height - 28) StripScroll.Offset = StripScroll.Offset.WithY(StripScroll.Offset.Y + 14);
        }
        UpdateDrop(p);
    }

    private void UpdateDrop(Point p)
    {
        _dropValid = false;
        DropLine.IsVisible = false;
        var scrollTop = StripScroll.TranslatePoint(new Point(0, 0), this);
        if (scrollTop is not { } st || p.Y < st.Y || p.Y > st.Y + StripScroll.Bounds.Height) return;

        foreach (var bay in new[] { StripBay.Arrival, StripBay.Departure, StripBay.Transit, StripBay.Completed })
        {
            var panel = BayPanel(bay);
            if (panel.TranslatePoint(new Point(0, 0), this) is not { } origin) continue;
            if (p.X < origin.X || p.X > origin.X + panel.Bounds.Width || p.Y < origin.Y || p.Y > origin.Y + panel.Bounds.Height) continue;

            var items = ItemsFor(bay);
            var index = items.ItemCount;
            var lineY = (items.TranslatePoint(new Point(0, 0), this)?.Y ?? origin.Y) + items.Bounds.Height;
            if (items.ItemCount == 0) lineY -= items.Bounds.Height;
            for (var i = 0; i < items.ItemCount; i++)
            {
                if (items.ContainerFromIndex(i) is not { } c || c.TranslatePoint(new Point(0, 0), this) is not { } top) continue;
                if (p.Y >= top.Y + c.Bounds.Height / 2) continue;
                index = i;
                lineY = top.Y;
                break;
            }
            _dropValid = true;
            _dropBay = bay;
            _dropIndex = index;
            DropLine.Width = panel.Bounds.Width;
            Canvas.SetLeft(DropLine, origin.X);
            Canvas.SetTop(DropLine, lineY - 1);
            DropLine.IsVisible = true;
            return;
        }
    }

    private void Strip_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var strip = _dragStrip;
        var wasDragging = _dragging;
        EndStripDrag();
        e.Pointer.Capture(null);
        if (strip == null || _vm == null) return;
        if (wasDragging)
        {
            if (_dropValid) _vm.MoveStrip(strip, _dropBay, _dropIndex);
        }
        else _vm.SelectAndFocus(strip.Id);
    }

    private void Strip_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndStripDrag();

    private void EndStripDrag()
    {
        _dragStrip = null;
        _dragging = false;
        DragGhost.IsVisible = false;
        DropLine.IsVisible = false;
    }
}
