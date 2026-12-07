using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using LinneaDental.Drawing;

namespace LinneaDental.Controls;

/// <summary>
/// A hairline that fills as the plan is carried out: sage for the share of steps completed, then copper for
/// the share that is booked. Give the two properties a transition in XAML to animate them.
/// </summary>
public sealed class PlanProgressLine : Control
{
    public static readonly StyledProperty<double> CompletedProperty =
        AvaloniaProperty.Register<PlanProgressLine, double>(nameof(Completed));

    public static readonly StyledProperty<double> BookedProperty =
        AvaloniaProperty.Register<PlanProgressLine, double>(nameof(Booked));

    static PlanProgressLine()
    {
        AffectsRender<PlanProgressLine>(CompletedProperty, BookedProperty);
        HeightProperty.OverrideDefaultValue<PlanProgressLine>(7);
    }

    /// <summary>Share of the steps that are completed, 0 to 1.</summary>
    public double Completed
    {
        get => GetValue(CompletedProperty);
        set => SetValue(CompletedProperty, value);
    }

    /// <summary>Share of the steps that are booked, 0 to 1.</summary>
    public double Booked
    {
        get => GetValue(BookedProperty);
        set => SetValue(BookedProperty, value);
    }

    public override void Render(DrawingContext dc)
    {
        var w = Bounds.Width;
        if (w < 4) return;
        var y = Math.Round(Bounds.Height / 2) + 0.5;
        dc.DrawLine(new Pen(Palette.DividerBrush, 1), new Point(0, y), new Point(w, y));
        var done = Math.Clamp(Completed, 0, 1) * w;
        var booked = Math.Clamp(Completed + Booked, 0, 1) * w;
        if (booked > done + 0.5)
            dc.DrawLine(new Pen(Palette.CopperBrush, 3, null, PenLineCap.Round), new Point(Math.Max(1.5, done), y), new Point(booked - 1.5, y));
        if (done > 0.5)
        {
            dc.DrawLine(new Pen(Palette.SageDeepBrush, 3, null, PenLineCap.Round), new Point(1.5, y), new Point(Math.Max(1.5, done - 1.5), y));
            dc.DrawEllipse(Palette.SageDeepBrush, null, new Point(Math.Max(3, done - 1.5), y), 3.2, 3.2);
        }
    }
}
