using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Taktwerk.Controls;
using Taktwerk.ViewModels;

namespace Taktwerk.Views;

public partial class MainView : UserControl
{
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private MainViewModel? _vm;
    private TopLevel? _top;
    private bool _running;
    private int _frames;
    private double _viewAt;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Hook(DataContext as MainViewModel);
        Timeline.Scrubbed += t => _vm?.Scrub(t);
        Code.LineActivated += line => _vm?.GoToLine(line);
        Viewport.FeaturePicked += i => _vm?.PickFeatureByIndex(i);
    }

    private void Hook(MainViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm != null)
        {
            _vm.ViewRequested -= Viewport.SetView;
            _vm.ChartsRebuilt -= ApplyChartRanges;
        }

        _vm = vm;
        if (vm == null) return;
        Viewport.Machine = vm.Machine;
        Viewport.Options = vm.Scene;
        Timeline.Machine = vm.Machine;
        Magazine.Machine = vm.Machine;
        vm.ViewRequested += Viewport.SetView;
        vm.ChartsRebuilt += ApplyChartRanges;
        ApplyChartRanges();
    }

    /// <summary>All five charts share one time axis and use the ranges the cursor overlays draw against.</summary>
    private void ApplyChartRanges()
    {
        var link = CursorLink.Shared;
        var charts = new[] { LoadChart, PowerChart, VibChart, TempChart, FeedChart };
        for (int i = 0; i < charts.Length; i++)
        {
            if (charts[i].HorizontalAxis is NumericalAxis x)
            {
                x.Minimum = 0;
                x.Maximum = _vm?.ChartMinutes ?? 10;
                x.MajorStep = link.StepMinutes;
            }

            if (charts[i].VerticalAxis is NumericalAxis y)
            {
                y.Minimum = link.Min[i];
                y.Maximum = link.Max[i];
                y.MajorStep = (link.Max[i] - link.Min[i]) / 4;
            }
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        if (_top == null || _running) return;
        _running = true;
        _top.RequestAnimationFrame(OnFrame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _running = false;
    }

    /// <summary>One loop drives the simulation clock, the animated readouts and the 3D workspace.</summary>
    private void OnFrame(TimeSpan _)
    {
        if (!_running || _top == null) return;
        double now = _watch.Elapsed.TotalSeconds;
        var vm = _vm;
        if (vm != null)
        {
            if (++_frames == 3) vm.Begin();
            vm.Tick(now);
            Timeline.HighlightOp = vm.Scene.HighlightOp;
            if (now > _viewAt)
            {
                _viewAt = now + 0.2;
                vm.SyncView(Viewport.ViewName);
            }
        }

        FrameClock.Raise(now);
        Viewport.Frame(now);
        _top.RequestAnimationFrame(OnFrame);
    }
}
