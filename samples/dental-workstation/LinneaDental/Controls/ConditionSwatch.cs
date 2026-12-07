using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LinneaDental.Drawing;
using LinneaDental.Models;

namespace LinneaDental.Controls;

/// <summary>A legend swatch showing how a condition is drawn on the chart.</summary>
public sealed class ConditionSwatch : Control
{
    public static readonly StyledProperty<Condition> ConditionProperty =
        AvaloniaProperty.Register<ConditionSwatch, Condition>(nameof(Condition));

    static ConditionSwatch()
    {
        AffectsRender<ConditionSwatch>(ConditionProperty);
        WidthProperty.OverrideDefaultValue<ConditionSwatch>(18);
        HeightProperty.OverrideDefaultValue<ConditionSwatch>(18);
    }

    public Condition Condition
    {
        get => GetValue(ConditionProperty);
        set => SetValue(ConditionProperty, value);
    }

    public override void Render(DrawingContext dc)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var rect = new Rect(0.5, 0.5, Bounds.Width - 1, Bounds.Height - 1);
        ToothArt.DrawSwatch(dc, Condition, rect);
        dc.DrawRectangle(null, new Pen(Palette.Brush(Palette.EnamelLine, 0.7), 1), rect, 4, 4);
    }
}
