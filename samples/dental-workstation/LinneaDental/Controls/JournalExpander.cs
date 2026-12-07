using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace LinneaDental.Controls;

/// <summary>
/// Reveals its child by growing to the child's natural height and fading it in, and folds it away again.
/// Used for journal entries that expand in place and for panels that open under a toggle.
/// </summary>
public sealed class JournalExpander : Decorator
{
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<JournalExpander, bool>(nameof(IsOpen));

    private readonly FrameAnimator _animator;
    private double _t;
    private bool _snap;
    private bool _attached;

    static JournalExpander()
    {
        AffectsMeasure<JournalExpander>(IsOpenProperty);
    }

    public JournalExpander()
    {
        _animator = new FrameAnimator(this, Tick);
        ClipToBounds = true;
    }

    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ChildProperty) ShowChild();
        if (change.Property != IsOpenProperty) return;
        if (_snap || !_attached)
        {
            _t = IsOpen ? 1 : 0;
            InvalidateMeasure();
        }
        else _animator.Start();
        ShowChild();
    }

    /// <summary>A folded child is hidden outright, so that nothing inside it can take keyboard focus.</summary>
    private void ShowChild() => Child?.SetCurrentValue(IsVisibleProperty, IsOpen || _t > 0);

    // A recycled list row arrives with another entry's state: show it as it is rather than animating to it.
    protected override void OnDataContextBeginUpdate()
    {
        base.OnDataContextBeginUpdate();
        SnapForNow();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        SnapForNow();
    }

    private void SnapForNow()
    {
        if (_snap) return;
        _snap = true;
        Dispatcher.UIThread.Post(() =>
        {
            _snap = false;
            var target = IsOpen ? 1.0 : 0.0;
            if (Math.Abs(_t - target) < 0.001 || _animator.IsRunning) return;
            _t = target;
            ShowChild();
            InvalidateMeasure();
        }, DispatcherPriority.Loaded);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        _t = IsOpen ? 1 : 0;
        ShowChild();
        InvalidateMeasure();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        _animator.Stop();
        _t = IsOpen ? 1 : 0;
    }

    private bool Tick(double dt)
    {
        var target = IsOpen ? 1.0 : 0.0;
        _t = Ease.Approach(_t, target, dt, 0.3);
        InvalidateMeasure();
        if (Math.Abs(_t - target) > 0.0005) return true;
        ShowChild();
        return false;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var child = Child;
        if (child is null) return default;
        if (_t <= 0 && !IsOpen)
        {
            child.Opacity = 0;
            return default;
        }
        child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        var eased = Ease.InOutCubic(_t);
        child.Opacity = Math.Clamp(eased * 1.25 - 0.25, 0, 1);
        return new Size(child.DesiredSize.Width, child.DesiredSize.Height * eased);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var child = Child;
        if (child is null) return finalSize;
        if (_t <= 0 && !IsOpen) return new Size(finalSize.Width, 0);
        child.Arrange(new Rect(0, 0, finalSize.Width, Math.Max(child.DesiredSize.Height, finalSize.Height)));
        return finalSize;
    }
}
