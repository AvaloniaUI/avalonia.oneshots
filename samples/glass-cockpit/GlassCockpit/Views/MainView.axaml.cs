using System;
using Avalonia;
using Avalonia.Controls;
using GlassCockpit.ViewModels;

namespace GlassCockpit.Views;

public partial class MainView : UserControl
{
    TopLevel? _top;
    TimeSpan _last;
    bool _running, _first = true;

    public MainView()
    {
        InitializeComponent();
        Root.SizeChanged += (_, _) => FitDeck();
        Scroller.SizeChanged += (_, _) => FitDeck();
    }

    /// <summary>
    /// In the wide layout the deck fills the window so the displays take all the height there is.
    /// The narrow layout is a scrolling column with fixed display heights.
    /// </summary>
    void FitDeck()
    {
        bool wide = Root.Bounds.Width >= 900;
        double fill = Math.Max(0, Scroller.Bounds.Height - DeckGrid.Margin.Top - DeckGrid.Margin.Bottom);
        DeckGrid.MinHeight = wide ? fill : 0;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _running = true;
        _first = true;
        _top?.RequestAnimationFrame(OnFrame);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _running = false;
    }

    // One loop drives everything: advance the simulation, then repaint the instruments.
    void OnFrame(TimeSpan now)
    {
        if (!_running) return;
        double dt = _first ? 0 : (now - _last).TotalSeconds;
        _first = false;
        _last = now;
        if (DataContext is MainViewModel vm)
        {
            vm.Tick(dt);
            Pfd.InvalidateVisual();
            Mfd.InvalidateVisual();
            if (Tapes.IsEffectivelyVisible) Tapes.InvalidateVisual();
        }
        _top?.RequestAnimationFrame(OnFrame);
    }
}
