using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace Windowsill.Controls;

/// <summary>
/// A card with a front and a back. A tap, Enter or Space turns it over with a 3D flip.
/// </summary>
public class FlipCard : Panel
{
    public static readonly StyledProperty<Control?> FrontProperty =
        AvaloniaProperty.Register<FlipCard, Control?>(nameof(Front));

    public static readonly StyledProperty<Control?> BackProperty =
        AvaloniaProperty.Register<FlipCard, Control?>(nameof(Back));

    public static readonly StyledProperty<bool> IsFlippedProperty =
        AvaloniaProperty.Register<FlipCard, bool>(nameof(IsFlipped), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> FlipProgressProperty =
        AvaloniaProperty.Register<FlipCard, double>(nameof(FlipProgress));

    private readonly Rotate3DTransform _rotation = new() { Depth = 700 };

    public FlipCard()
    {
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        Transitions =
        [
            new DoubleTransition
            {
                Property = FlipProgressProperty,
                Duration = TimeSpan.FromMilliseconds(520),
                Easing = new CubicEaseInOut()
            }
        ];

        Tapped += (_, e) =>
        {
            IsFlipped = !IsFlipped;
            e.Handled = true;
        };
    }

    public Control? Front
    {
        get => GetValue(FrontProperty);
        set => SetValue(FrontProperty, value);
    }

    public Control? Back
    {
        get => GetValue(BackProperty);
        set => SetValue(BackProperty, value);
    }

    public bool IsFlipped
    {
        get => GetValue(IsFlippedProperty);
        set => SetValue(IsFlippedProperty, value);
    }

    /// <summary>0 shows the front, 1 shows the back; values between are mid-turn.</summary>
    public double FlipProgress
    {
        get => GetValue(FlipProgressProperty);
        set => SetValue(FlipProgressProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == FrontProperty || change.Property == BackProperty)
        {
            if (change.OldValue is Control old)
                Children.Remove(old);
            if (change.NewValue is Control added)
                Children.Add(added);
            UpdateFaces();
        }
        else if (change.Property == IsFlippedProperty)
        {
            FlipProgress = IsFlipped ? 1 : 0;
        }
        else if (change.Property == FlipProgressProperty)
        {
            UpdateFaces();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key is Key.Enter or Key.Space)
        {
            IsFlipped = !IsFlipped;
            e.Handled = true;
        }
    }

    private void UpdateFaces()
    {
        var angle = FlipProgress * 180;
        var showBack = angle >= 90;

        if (Front is { } front)
            front.IsVisible = !showBack;
        if (Back is { } back)
            back.IsVisible = showBack;

        // Past the half-way point the back is drawn at (angle - 180), so it reads the right way round.
        var turn = showBack ? angle - 180 : angle;
        if (Math.Abs(turn) < 0.01)
        {
            RenderTransform = null;
        }
        else
        {
            _rotation.AngleY = turn;
            RenderTransform = _rotation;
        }
    }
}
