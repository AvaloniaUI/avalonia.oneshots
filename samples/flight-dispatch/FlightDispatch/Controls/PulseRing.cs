using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace FlightDispatch.Controls;

/// <summary>A solid dot with a halo that grows and fades as <see cref="Phase"/> runs from 0 to 1.</summary>
public class PulseRing : Control
{
    public static readonly StyledProperty<double> PhaseProperty =
        AvaloniaProperty.Register<PulseRing, double>(nameof(Phase));

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<PulseRing, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<double> CoreSizeProperty =
        AvaloniaProperty.Register<PulseRing, double>(nameof(CoreSize), 9);

    static PulseRing()
    {
        AffectsRender<PulseRing>(PhaseProperty, FillProperty, CoreSizeProperty);
    }

    public double Phase
    {
        get => GetValue(PhaseProperty);
        set => SetValue(PhaseProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>Diameter of the solid dot; the halo grows from it to the control's bounds.</summary>
    public double CoreSize
    {
        get => GetValue(CoreSizeProperty);
        set => SetValue(CoreSizeProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Fill is not { } fill)
        {
            return;
        }

        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var core = CoreSize / 2;
        var outer = Math.Min(Bounds.Width, Bounds.Height) / 2;
        var phase = Math.Clamp(Phase, 0, 1);
        var radius = core + (outer - core) * phase;

        using (context.PushOpacity(0.5 * (1 - phase)))
        {
            context.DrawEllipse(fill, null, centre, radius, radius);
        }

        context.DrawEllipse(fill, null, centre, core, core);
    }
}
