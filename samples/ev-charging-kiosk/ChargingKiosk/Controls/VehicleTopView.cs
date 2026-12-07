using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using ChargingKiosk.Simulation;

namespace ChargingKiosk.Controls;

/// <summary>A static top view of one vehicle with its battery filled to <see cref="Soc"/>.</summary>
public class VehicleTopView : Control
{
    public static readonly StyledProperty<VehicleKind> KindProperty =
        AvaloniaProperty.Register<VehicleTopView, VehicleKind>(nameof(Kind));

    public static readonly StyledProperty<double> SocProperty =
        AvaloniaProperty.Register<VehicleTopView, double>(nameof(Soc));

    public static readonly StyledProperty<Color> LineColorProperty =
        AvaloniaProperty.Register<VehicleTopView, Color>(nameof(LineColor), Palette.CreamColor);

    public static readonly StyledProperty<Color> BodyColorProperty =
        AvaloniaProperty.Register<VehicleTopView, Color>(nameof(BodyColor), Palette.DeepColor);

    static VehicleTopView()
    {
        AffectsRender<VehicleTopView>(KindProperty, SocProperty, LineColorProperty, BodyColorProperty);
    }

    public VehicleTopView()
    {
        // The battery fills fluidly when the target changes.
        Transitions =
        [
            new DoubleTransition { Property = SocProperty, Duration = TimeSpan.FromMilliseconds(450), Easing = new CubicEaseOut() }
        ];
    }

    public VehicleKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public double Soc
    {
        get => GetValue(SocProperty);
        set => SetValue(SocProperty, value);
    }

    public Color LineColor
    {
        get => GetValue(LineColorProperty);
        set => SetValue(LineColorProperty, value);
    }

    public Color BodyColor
    {
        get => GetValue(BodyColorProperty);
        set => SetValue(BodyColorProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        VehicleArt.Draw(context, new Rect(Bounds.Size).Deflate(4), Kind, Soc, false, 0, LineColor, BodyColor);
    }
}
