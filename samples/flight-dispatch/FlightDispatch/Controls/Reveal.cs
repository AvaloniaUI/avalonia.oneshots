using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace FlightDispatch.Controls;

/// <summary>
/// Attached property that plays a spring entrance on a control when it first appears. The
/// order sets the stagger, so cards land one after another.
/// </summary>
public static class Reveal
{
    public static readonly AttachedProperty<int> OrderProperty =
        AvaloniaProperty.RegisterAttached<Control, int>("Order", typeof(Reveal), -1);

    private static readonly TimeSpan Stagger = TimeSpan.FromMilliseconds(85);
    private static readonly TimeSpan Length = TimeSpan.FromMilliseconds(820);

    static Reveal()
    {
        OrderProperty.Changed.AddClassHandler<Control>(OnOrderChanged);
    }

    public static int GetOrder(Control control) => control.GetValue(OrderProperty);

    public static void SetOrder(Control control, int value) => control.SetValue(OrderProperty, value);

    private static void OnOrderChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is not int order || order < 0)
        {
            return;
        }

        // Hide straight away so nothing flashes in before its turn.
        control.Opacity = 0;
        control.RenderTransform = TransformOperations.Parse("translateY(28px) scale(0.965)");
        control.AttachedToVisualTree += OnAttached;
    }

    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not Control control)
        {
            return;
        }

        control.AttachedToVisualTree -= OnAttached;
        var order = GetOrder(control);

        // An underdamped spring (damping ratio 0.5) overshoots by about 16% before it settles.
        var spring = new SpringEasing { Mass = 1, Stiffness = 100, Damping = 10 };
        control.Transitions =
        [
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(320) },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Length, Easing = spring }
        ];

        DispatcherTimer.RunOnce(
            () =>
            {
                control.Opacity = 1;
                control.RenderTransform = TransformOperations.Parse("translateY(0px) scale(1)");
            },
            TimeSpan.FromMilliseconds(120) + Stagger * order);

        // Hand the control back to its styles once it has landed, so hover effects apply.
        DispatcherTimer.RunOnce(
            () =>
            {
                control.ClearValue(Animatable.TransitionsProperty);
                control.ClearValue(Visual.RenderTransformProperty);
                control.ClearValue(Visual.OpacityProperty);
            },
            TimeSpan.FromMilliseconds(120) + Stagger * order + Length + TimeSpan.FromMilliseconds(120));
    }
}
