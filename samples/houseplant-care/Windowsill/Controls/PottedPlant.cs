using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Windowsill.Controls;

/// <summary>
/// The hero illustration: a terracotta pot whose leaves droop and whose soil pales as the plant
/// gets thirstier. The clearest cue on the page, and it animates when the care tier changes.
/// </summary>
public class PottedPlant : Control
{
    public static readonly StyledProperty<double> DroopProperty =
        AvaloniaProperty.Register<PottedPlant, double>(nameof(Droop));

    public static readonly StyledProperty<double> MoistureProperty =
        AvaloniaProperty.Register<PottedPlant, double>(nameof(Moisture), 0.6);

    public static readonly StyledProperty<bool> ShowMistProperty =
        AvaloniaProperty.Register<PottedPlant, bool>(nameof(ShowMist));

    private static readonly Color LeafDark = Color.Parse("#5E8650");
    private static readonly Color LeafLight = Color.Parse("#7BA05F");
    private static readonly Color LeafDarkTired = Color.Parse("#8C8B55");
    private static readonly Color LeafLightTired = Color.Parse("#A39C63");
    private static readonly Color RibFresh = Color.Parse("#3F6238");
    private static readonly Color RibTired = Color.Parse("#6B6A3E");
    private static readonly Color SoilDry = Color.Parse("#B79C7C");
    private static readonly Color SoilMoist = Color.Parse("#4F382C");

    private static readonly IBrush Pot = new ImmutableSolidColorBrush(Color.Parse("#C4623D"));
    private static readonly IBrush PotShade = new ImmutableSolidColorBrush(Color.Parse("#A84B2B"), 0.55);
    private static readonly IBrush Rim = new ImmutableSolidColorBrush(Color.Parse("#CF6F47"));
    private static readonly IBrush RimShade = new ImmutableSolidColorBrush(Color.Parse("#A84B2B"), 0.35);
    private static readonly IBrush Mist = new ImmutableSolidColorBrush(Color.Parse("#4E8A8B"), 0.5);

    // Angle from upright, length, half-width, and whether the leaf uses the lighter green.
    private static readonly (double Angle, double Length, double Width, bool Light)[] Leaves =
    [
        (-66, 68, 15, true),
        (62, 72, 16, false),
        (-33, 90, 19, false),
        (29, 94, 20, true),
        (-3, 106, 21, false)
    ];

    private static readonly (double X, double Y, double R)[] MistDots =
    [
        (36, 60, 3), (52, 34, 2.2), (150, 40, 2.6), (166, 66, 3),
        (28, 94, 2.2), (174, 98, 2.4), (100, 12, 2.4), (76, 20, 1.8), (128, 18, 2)
    ];

    static PottedPlant()
    {
        AffectsRender<PottedPlant>(DroopProperty, MoistureProperty, ShowMistProperty);
    }

    public PottedPlant()
    {
        Transitions =
        [
            new DoubleTransition { Property = DroopProperty, Duration = TimeSpan.FromMilliseconds(900), Easing = new CubicEaseOut() },
            new DoubleTransition { Property = MoistureProperty, Duration = TimeSpan.FromMilliseconds(900), Easing = new CubicEaseOut() }
        ];
    }

    /// <summary>0 is perky, 1 is fully wilted.</summary>
    public double Droop
    {
        get => GetValue(DroopProperty);
        set => SetValue(DroopProperty, value);
    }

    /// <summary>0 is dry, pale soil; 1 is dark, damp soil.</summary>
    public double Moisture
    {
        get => GetValue(MoistureProperty);
        set => SetValue(MoistureProperty, value);
    }

    public bool ShowMist
    {
        get => GetValue(ShowMistProperty);
        set => SetValue(ShowMistProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        // Drawn on a 200 x 220 grid and scaled to fit.
        var scale = Math.Min(Bounds.Width / 200, Bounds.Height / 220);
        if (scale <= 0)
            return;

        var matrix = Matrix.CreateScale(scale, scale)
                     * Matrix.CreateTranslation((Bounds.Width - 200 * scale) / 2, (Bounds.Height - 220 * scale) / 2);

        var droop = Math.Clamp(Droop, 0, 1);
        var moisture = Math.Clamp(Moisture, 0, 1);

        using (context.PushTransform(matrix))
        {
            DrawPot(context);

            var soil = new ImmutableSolidColorBrush(Mix(SoilDry, SoilMoist, moisture));
            context.DrawEllipse(soil, null, new Point(100, 131), 44, 5.5);

            var rib = new ImmutablePen(new ImmutableSolidColorBrush(Mix(RibFresh, RibTired, droop)), 1.4, lineCap: PenLineCap.Round);
            var dark = new ImmutableSolidColorBrush(Mix(LeafDark, LeafDarkTired, droop * 0.85));
            var light = new ImmutableSolidColorBrush(Mix(LeafLight, LeafLightTired, droop * 0.85));

            foreach (var leaf in Leaves)
                DrawLeaf(context, leaf.Angle, leaf.Length, leaf.Width, leaf.Light ? light : dark, rib, droop);

            if (ShowMist)
            {
                foreach (var dot in MistDots)
                    context.DrawEllipse(Mist, null, new Point(dot.X, dot.Y), dot.R, dot.R);
            }
        }
    }

    private static void DrawPot(DrawingContext context)
    {
        var body = new StreamGeometry();
        using (var g = body.Open())
        {
            g.BeginFigure(new Point(58, 142), true);
            g.LineTo(new Point(142, 142));
            g.LineTo(new Point(133, 201));
            g.QuadraticBezierTo(new Point(132, 208), new Point(125, 208));
            g.LineTo(new Point(75, 208));
            g.QuadraticBezierTo(new Point(68, 208), new Point(67, 201));
            g.EndFigure(true);
        }

        var shade = new StreamGeometry();
        using (var g = shade.Open())
        {
            g.BeginFigure(new Point(116, 142), true);
            g.LineTo(new Point(142, 142));
            g.LineTo(new Point(133, 201));
            g.QuadraticBezierTo(new Point(132, 208), new Point(125, 208));
            g.LineTo(new Point(108, 208));
            g.EndFigure(true);
        }

        context.DrawGeometry(Pot, null, body);
        context.DrawGeometry(PotShade, null, shade);
        context.DrawRectangle(Rim, null, new RoundedRect(new Rect(50, 127, 100, 19), 6));
        context.DrawRectangle(RimShade, null, new RoundedRect(new Rect(50, 139, 100, 7), 0, 0, 6, 6));
    }

    private static void DrawLeaf(
        DrawingContext context,
        double angleDegrees,
        double length,
        double width,
        IBrush fill,
        IPen rib,
        double droop)
    {
        var side = angleDegrees < 0 ? -1 : 1;
        var root = new Point(100 + side * Math.Min(Math.Abs(angleDegrees), 40) * 0.3, 131);

        // A thirsty leaf leans further out, shortens a little and lets its tip sag.
        var angle = (angleDegrees * (1 + 0.45 * droop) + side * 16 * droop) * Math.PI / 180;
        var reach = length * (1 - 0.1 * droop);
        var tip = root + new Vector(Math.Sin(angle), -Math.Cos(angle)) * reach;
        var sag = Math.Min(1, Math.Abs(Math.Sin(angle)) + 0.35);
        tip += new Vector(side * 6 * droop, 28 * droop * sag);

        // Leaves leave the soil fairly upright, then bend toward the tip.
        var early = angle * 0.45;
        var bend = root + new Vector(Math.Sin(early), -Math.Cos(early)) * reach * 0.55;

        var along = new Vector(tip.X - root.X, tip.Y - root.Y);
        var normal = new Vector(-along.Y, along.X) / Math.Max(along.Length, 1);
        var half = width * (1 - 0.15 * droop);

        var lower = root + (bend - root) * 0.5;
        var upper = bend + (tip - bend) * 0.45;

        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(root, true);
            g.CubicBezierTo(lower + normal * half * 0.9, upper + normal * half, tip);
            g.CubicBezierTo(upper - normal * half, lower - normal * half * 0.9, root);
            g.EndFigure(true);
        }

        var midrib = new StreamGeometry();
        using (var g = midrib.Open())
        {
            g.BeginFigure(root, false);
            g.QuadraticBezierTo(bend, root + (tip - root) * 0.94);
            g.EndFigure(false);
        }

        context.DrawGeometry(fill, null, shape);
        context.DrawGeometry(null, rib, midrib);
    }

    private static Color Mix(Color from, Color to, double amount)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return Color.FromRgb(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }
}
