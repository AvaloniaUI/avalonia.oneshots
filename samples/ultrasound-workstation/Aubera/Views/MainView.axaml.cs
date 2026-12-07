using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Aubera.Controls;
using Aubera.ViewModels;

namespace Aubera.Views;

public partial class MainView : UserControl
{
    readonly List<Surface> _surfaces = new();
    MainViewModel? _vm;
    TopLevel? _top;
    bool _running;
    TimeSpan _last;
    double _acc;
    int _rev = -1;

    public MainView()
    {
        InitializeComponent();
        foreach (var child in Deck.Children)
            if (child is Surface s) _surfaces.Add(s);
        _surfaces.Add(Lightbox);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.TextEditStarted -= FocusNote;
        _vm = DataContext as MainViewModel;
        if (_vm != null) _vm.TextEditStarted += FocusNote;
    }

    void FocusNote() => Dispatcher.UIThread.Post(() =>
    {
        NoteBox.Focus();
        NoteBox.SelectAll();
    }, DispatcherPriority.Background);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _running = true;
        _last = default;
        _top?.RequestAnimationFrame(Frame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _running = false;
    }

    /// <summary>One display refresh: animate the console, advance the scanner at about thirty frames a second, repaint what changed.</summary>
    void Frame(TimeSpan t)
    {
        if (!_running) return;
        double dt = _last == default ? 0.016 : Math.Clamp((t - _last).TotalSeconds, 0, 0.1);
        _last = t;
        if (_vm is { } vm)
        {
            bool compact = Deck.Mode == ConsoleMode.Compact;
            if (vm.Compact != compact) { vm.Compact = compact; vm.Bump(); }
            if (Deck.SheetTab != vm.SheetTab) Deck.SheetTab = vm.SheetTab;
            double target = vm.SheetOpen ? 1 : 0, cur = Deck.SheetT;
            if (cur != target)
            {
                cur += (target - cur) * Math.Min(1, dt * 14);
                if (Math.Abs(cur - target) < 0.004) cur = target;
                Deck.SheetT = cur;
                vm.Bump();
            }

            _acc += dt;
            if (_acc >= 0.030)
            {
                double step = _acc;
                _acc = 0;
                if (vm.Tick(step)) Viewport.InvalidateVisual();
                if (vm.ReviewOpen) Lightbox.Advance(step);
            }
            if (vm.UiRev != _rev)
            {
                _rev = vm.UiRev;
                foreach (var s in _surfaces) s.InvalidateVisual();
            }
        }
        _top?.RequestAnimationFrame(Frame);
    }
}
