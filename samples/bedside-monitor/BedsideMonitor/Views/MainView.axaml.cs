using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using BedsideMonitor.Controls;
using BedsideMonitor.ViewModels;

namespace BedsideMonitor.Views;

public partial class MainView : UserControl
{
    private TopLevel? _topLevel;
    private bool _running;
    private long _lastTicks;

    public MainView()
    {
        InitializeComponent();

        // The channel stack lives in a ScrollViewer so very short windows scroll
        // instead of crushing the channels; it needs to know the viewport height
        // to fill it exactly when there is room.
        LiveScroll.GetObservable(BoundsProperty).Subscribe(new BoundsObserver(this));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _running = true;
        _lastTicks = Stopwatch.GetTimestamp();
        _topLevel?.RequestAnimationFrame(OnFrame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _running = false;
        base.OnDetachedFromVisualTree(e);
    }

    // One loop drives everything that moves: it advances the simulation by the
    // real time that has passed, then tells the custom-drawn controls to redraw.
    private void OnFrame(TimeSpan _)
    {
        if (!_running) return;

        var now = Stopwatch.GetTimestamp();
        var seconds = (now - _lastTicks) / (double)Stopwatch.Frequency;
        _lastTicks = now;

        if (DataContext is MainViewModel vm) vm.OnFrame(seconds);
        FrameTicker.Raise();

        _topLevel?.RequestAnimationFrame(OnFrame);
    }

    private sealed class BoundsObserver(MainView view) : IObserver<Rect>
    {
        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(Rect value)
        {
            if (value.Height > 0) view.ChannelPanel.ViewportHeight = Math.Floor(value.Height);
        }
    }
}
