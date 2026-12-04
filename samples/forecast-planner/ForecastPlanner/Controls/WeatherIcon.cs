using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ForecastPlanner.Models;

namespace ForecastPlanner.Controls;

/// <summary>
/// A weather glyph drawn in code on a 100 x 100 canvas and animated from the shared <see cref="Motion"/>
/// clock: the sun's rays turn, clouds drift, rain and snow fall, lightning flickers and fog slides.
/// </summary>
public class WeatherIcon : Control
{
    public static readonly StyledProperty<WeatherCondition> ConditionProperty =
        AvaloniaProperty.Register<WeatherIcon, WeatherCondition>(nameof(Condition));

    public static readonly StyledProperty<bool> IsNightProperty =
        AvaloniaProperty.Register<WeatherIcon, bool>(nameof(IsNight));

    public static readonly StyledProperty<bool> AnimateProperty =
        AvaloniaProperty.Register<WeatherIcon, bool>(nameof(Animate), true);

    private const double StillFrame = 0.37;

    private static readonly IBrush SunFill = Gradient("#FFE066", "#FF9F1C");
    private static readonly IBrush SunGlow = Glow("#66FFC83D");
    private static readonly IBrush MoonFill = Gradient("#FFF3C4", "#E8C96A");
    private static readonly IBrush MoonGlow = Glow("#40C7D2FF");
    private static readonly IBrush StarFill = Brush.Parse("#FFE9A8");
    private static readonly IBrush CloudFill = Gradient("#FFFFFF", "#C6D3E8");
    private static readonly IBrush CloudBackFill = Gradient("#DCE4F0", "#A9B7CE");
    private static readonly IBrush StormCloudFill = Gradient("#C3CEDF", "#8090AB");
    private static readonly IPen CloudOutline = new Pen(Brush.Parse("#668296B5"), 1.6).ToImmutable();
    private static readonly IPen RayPen = RoundPen("#FFB627", 5);
    private static readonly IPen RainPen = RoundPen("#3D8BFD", 3.6);
    private static readonly IPen DrizzlePen = RoundPen("#5AA2FF", 3);
    private static readonly IPen FogPen = RoundPen("#9AA9C0", 6.5);
    private static readonly IBrush SnowFill = Brush.Parse("#7FB8F0");
    private static readonly IBrush BoltFill = Gradient("#FFE066", "#FFA51F");

    private static readonly Geometry CloudShape =
        StreamGeometry.Parse("M 16 42 A 14 14 0 0 1 14 14 A 20 20 0 0 1 52 10 A 16.2 16.2 0 0 1 56 42 Z");

    private static readonly Geometry MoonShape =
        StreamGeometry.Parse("M 8 -28 A 30 30 0 1 0 28 12 A 25 25 0 0 1 8 -28 Z");

    private static readonly Geometry BoltShape =
        StreamGeometry.Parse("M 52 56 L 40 76 L 49 76 L 44 94 L 61 70 L 51.5 70 L 57 56 Z");

    private bool _attached;
    private bool _frameQueued;
    private double _lastFrame;

    static WeatherIcon()
    {
        AffectsRender<WeatherIcon>(ConditionProperty, IsNightProperty, AnimateProperty);
        WidthProperty.OverrideDefaultValue<WeatherIcon>(40);
        HeightProperty.OverrideDefaultValue<WeatherIcon>(40);
    }

    public WeatherCondition Condition
    {
        get => GetValue(ConditionProperty);
        set => SetValue(ConditionProperty, value);
    }

    public bool IsNight
    {
        get => GetValue(IsNightProperty);
        set => SetValue(IsNightProperty, value);
    }

    public bool Animate
    {
        get => GetValue(AnimateProperty);
        set => SetValue(AnimateProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Motion.Changed += OnMotionChanged;
        QueueFrame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Motion.Changed -= OnMotionChanged;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AnimateProperty)
            QueueFrame();
    }

    private void OnMotionChanged()
    {
        InvalidateVisual();
        QueueFrame();
    }

    private void QueueFrame()
    {
        if (_frameQueued || !_attached || !Animate || !Motion.Enabled)
            return;
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
            return;

        _frameQueued = true;
        topLevel.RequestAnimationFrame(OnFrame);
    }

    private void OnFrame(TimeSpan _)
    {
        _frameQueued = false;
        if (!_attached)
            return;

        // Thirty frames a second is plenty for drifting clouds and keeps the browser build light.
        var now = Motion.Seconds;
        if (now - _lastFrame >= 1 / 30.0 && IsEffectivelyVisible)
        {
            _lastFrame = now;
            InvalidateVisual();
        }

        QueueFrame();
    }

    public override void Render(DrawingContext context)
    {
        var side = Math.Min(Bounds.Width, Bounds.Height);
        if (side <= 0)
            return;

        var t = Animate && Motion.Enabled ? Motion.Seconds : StillFrame;
        var scale = side / 100.0;
        var offset = new Vector((Bounds.Width - side) / 2, (Bounds.Height - side) / 2);

        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset)))
        {
            switch (Condition)
            {
                case WeatherCondition.Clear:
                    if (IsNight) DrawMoon(context, 50, 50, 1, t, true);
                    else DrawSun(context, 50, 50, 20, t);
                    break;

                case WeatherCondition.PartlyCloudy:
                    if (IsNight) DrawMoon(context, 38, 38, 0.72, t, false);
                    else DrawSun(context, 38, 38, 15, t);
                    DrawCloud(context, 24, 44, 1, CloudFill, t, 0);
                    break;

                case WeatherCondition.Cloudy:
                    DrawCloud(context, 36, 18, 0.74, CloudBackFill, t, 1.9);
                    DrawCloud(context, 10, 36, 1.08, CloudFill, t, 0);
                    break;

                case WeatherCondition.Fog:
                    DrawFog(context, t);
                    break;

                case WeatherCondition.Drizzle:
                    DrawCloud(context, 14, 12, 1, CloudFill, t, 0);
                    DrawRain(context, t, 3, DrizzlePen, 0.75, 7);
                    break;

                case WeatherCondition.Rain:
                    DrawCloud(context, 14, 12, 1, StormCloudFill, t, 0);
                    DrawRain(context, t, 4, RainPen, 1.25, 10);
                    break;

                case WeatherCondition.Thunderstorm:
                    DrawCloud(context, 14, 10, 1, StormCloudFill, t, 0);
                    DrawRain(context, t, 3, RainPen, 1.25, 9);
                    DrawBolt(context, t);
                    break;

                case WeatherCondition.Snow:
                    DrawCloud(context, 14, 12, 1, CloudFill, t, 0);
                    DrawSnow(context, t);
                    break;
            }
        }
    }

    private static void DrawSun(DrawingContext context, double cx, double cy, double radius, double t)
    {
        var centre = new Point(cx, cy);
        var pulse = 1 + 0.06 * Math.Sin(t * 1.6);
        context.DrawEllipse(SunGlow, null, centre, radius * 2.1 * pulse, radius * 2.1 * pulse);

        var turn = t * 0.45;
        for (var i = 0; i < 8; i++)
        {
            var angle = turn + i * Math.PI / 4;
            var inner = radius * 1.38;
            var outer = radius * (1.72 + 0.14 * Math.Sin(t * 2.2 + i * 0.9));
            var direction = new Vector(Math.Cos(angle), Math.Sin(angle));
            context.DrawLine(RayPen, centre + direction * inner, centre + direction * outer);
        }

        context.DrawEllipse(SunFill, null, centre, radius, radius);
    }

    private static void DrawMoon(DrawingContext context, double cx, double cy, double scale, double t, bool stars)
    {
        context.DrawEllipse(MoonGlow, null, new Point(cx, cy), 46 * scale, 46 * scale);
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(cx - 4 * scale, cy)))
            context.DrawGeometry(MoonFill, null, MoonShape);

        if (!stars)
            return;

        Twinkle(context, 74, 26, 3.2, t, 0);
        Twinkle(context, 84, 52, 2.4, t, 1.7);
        Twinkle(context, 66, 74, 2.8, t, 3.1);
    }

    private static void Twinkle(DrawingContext context, double x, double y, double radius, double t, double phase)
    {
        using (context.PushOpacity(0.35 + 0.65 * Math.Abs(Math.Sin(t * 1.4 + phase))))
            context.DrawEllipse(StarFill, null, new Point(x, y), radius, radius);
    }

    private static void DrawCloud(
        DrawingContext context, double x, double y, double scale, IBrush fill, double t, double phase)
    {
        var drift = Math.Sin(t * 0.7 + phase) * 2.6;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x + drift, y)))
            context.DrawGeometry(fill, CloudOutline, CloudShape);
    }

    private static void DrawRain(DrawingContext context, double t, int drops, IPen pen, double speed, double length)
    {
        for (var i = 0; i < drops; i++)
        {
            var progress = Frac(t * speed + i * 0.37);
            var x = 30 + i * (44.0 / Math.Max(1, drops - 1));
            var y = 62 + progress * 22;
            using (context.PushOpacity(Math.Sin(Math.PI * progress)))
                context.DrawLine(pen, new Point(x, y), new Point(x - length * 0.36, y + length));
        }
    }

    private static void DrawSnow(DrawingContext context, double t)
    {
        for (var i = 0; i < 4; i++)
        {
            var progress = Frac(t * 0.42 + i * 0.29);
            var x = 28 + i * 15 + Math.Sin(t * 1.8 + i * 1.3) * 2.6;
            var y = 62 + progress * 30;
            using (context.PushOpacity(Math.Sin(Math.PI * progress)))
                context.DrawEllipse(SnowFill, null, new Point(x, y), 3.2, 3.2);
        }
    }

    private static void DrawBolt(DrawingContext context, double t)
    {
        var beat = Frac(t * 0.8);
        var opacity = beat switch
        {
            < 0.07 => 1,
            < 0.13 => 0.35,
            < 0.2 => 1,
            _ => 0.6
        };
        using (context.PushOpacity(opacity))
            context.DrawGeometry(BoltFill, null, BoltShape);
    }

    private static void DrawFog(DrawingContext context, double t)
    {
        for (var i = 0; i < 4; i++)
        {
            var slide = Math.Sin(t * 0.8 + i * 1.4) * 5;
            var inset = i % 2 == 0 ? 16 : 26;
            var y = 28 + i * 15;
            using (context.PushOpacity(1 - i * 0.14))
                context.DrawLine(FogPen, new Point(inset + slide, y), new Point(100 - inset + slide, y));
        }
    }

    private static double Frac(double value) => value - Math.Floor(value);

    private static IBrush Gradient(string top, string bottom) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse(top), 0), new GradientStop(Color.Parse(bottom), 1) }
    }.ToImmutable();

    private static IBrush Glow(string colour)
    {
        var inner = Color.Parse(colour);
        return new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(inner, 0),
                new GradientStop(Color.FromArgb(0, inner.R, inner.G, inner.B), 1)
            }
        }.ToImmutable();
    }

    private static IPen RoundPen(string colour, double thickness) =>
        new Pen(Brush.Parse(colour), thickness, lineCap: PenLineCap.Round).ToImmutable();
}
