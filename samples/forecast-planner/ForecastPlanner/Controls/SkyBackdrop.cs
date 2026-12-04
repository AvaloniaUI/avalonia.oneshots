using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using ForecastPlanner.Models;

namespace ForecastPlanner.Controls;

/// <summary>
/// The scene behind every acrylic surface: a sky gradient with two soft lights, chosen from the current
/// weather, the time of day and the theme. It cross-fades to the next sky when any of those change and
/// is otherwise still, so it costs nothing while the app is idle.
/// </summary>
public class SkyBackdrop : Control
{
    public static readonly StyledProperty<WeatherCondition> ConditionProperty =
        AvaloniaProperty.Register<SkyBackdrop, WeatherCondition>(nameof(Condition));

    public static readonly StyledProperty<bool> IsNightProperty =
        AvaloniaProperty.Register<SkyBackdrop, bool>(nameof(IsNight));

    private const double FadeSeconds = 0.9;

    private readonly record struct Sky(Color Top, Color Middle, Color Bottom, Color LightA, Color LightB);

    private Sky _from;
    private Sky _to;
    private Sky _shown;
    private double _fadeStart = -1;
    private bool _initialised;
    private bool _frameQueued;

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

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ActualThemeVariantChanged += OnThemeChanged;
        Retarget();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ActualThemeVariantChanged -= OnThemeChanged;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ConditionProperty || change.Property == IsNightProperty)
            Retarget();
    }

    private void OnThemeChanged(object? sender, EventArgs e) => Retarget();

    private void Retarget()
    {
        var target = Palette(Condition, IsNight, ActualThemeVariant == ThemeVariant.Dark);
        if (!_initialised || !Motion.Enabled || TopLevel.GetTopLevel(this) is null)
        {
            _initialised = true;
            _shown = _to = target;
            _fadeStart = -1;
            InvalidateVisual();
            return;
        }

        _from = _shown;
        _to = target;
        _fadeStart = Motion.Seconds;
        QueueFrame();
    }

    private void QueueFrame()
    {
        if (_frameQueued || TopLevel.GetTopLevel(this) is not { } topLevel)
            return;
        _frameQueued = true;
        topLevel.RequestAnimationFrame(OnFrame);
    }

    private void OnFrame(TimeSpan _)
    {
        _frameQueued = false;
        if (_fadeStart < 0)
            return;

        var progress = Math.Clamp((Motion.Seconds - _fadeStart) / FadeSeconds, 0, 1);
        var eased = progress * progress * (3 - 2 * progress);
        _shown = new Sky(
            Mix(_from.Top, _to.Top, eased),
            Mix(_from.Middle, _to.Middle, eased),
            Mix(_from.Bottom, _to.Bottom, eased),
            Mix(_from.LightA, _to.LightA, eased),
            Mix(_from.LightB, _to.LightB, eased));
        InvalidateVisual();

        if (progress < 1)
            QueueFrame();
        else
            _fadeStart = -1;
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        var sky = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.2, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.8, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(_shown.Top, 0),
                new GradientStop(_shown.Middle, 0.5),
                new GradientStop(_shown.Bottom, 1)
            }
        };
        context.DrawRectangle(sky, null, rect);

        var reach = Math.Max(rect.Width, rect.Height);
        DrawLight(context, new Point(rect.Width * 0.84, rect.Height * 0.1), reach * 0.5, _shown.LightA);
        DrawLight(context, new Point(rect.Width * 0.12, rect.Height * 0.92), reach * 0.55, _shown.LightB);
    }

    private static void DrawLight(DrawingContext context, Point centre, double radius, Color colour)
    {
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(colour, 0),
                new GradientStop(Color.FromArgb(0, colour.R, colour.G, colour.B), 1)
            }
        };
        context.DrawEllipse(brush, null, centre, radius, radius);
    }

    private static Sky Palette(WeatherCondition condition, bool night, bool dark)
    {
        var sky = condition switch
        {
            WeatherCondition.Clear => Day("#2F8FEF", "#6DB8F8", "#CDE9FF", "#B3FFE08A", "#80FFFFFF"),
            WeatherCondition.PartlyCloudy => Day("#4A97E6", "#8CC2F3", "#DCECFA", "#99FFE9A8", "#80FFFFFF"),
            WeatherCondition.Cloudy => Day("#7D93AE", "#A9BACD", "#DDE5EE", "#66FFFFFF", "#66C3D0DF"),
            WeatherCondition.Fog => Day("#98A6B5", "#BFC9D3", "#E6EAEE", "#73FFFFFF", "#59D5DCE4"),
            WeatherCondition.Drizzle => Day("#6C87A6", "#9DB2C8", "#D3DEE9", "#59FFFFFF", "#66A8C6E8"),
            WeatherCondition.Rain => Day("#4F6E91", "#7F9BB8", "#C3D2E1", "#4DFFFFFF", "#6689B4E3"),
            WeatherCondition.Thunderstorm => Day("#3C4A6B", "#6A7A9C", "#B1BCD2", "#73C9B6FF", "#5989A6E3"),
            _ => Day("#8FB2DB", "#C4D9F0", "#F1F6FC", "#8CFFFFFF", "#66D6E6FA")
        };

        if (night)
        {
            sky = condition == WeatherCondition.Clear
                ? Day("#1B2A63", "#3C4F9A", "#8EA2DB", "#80BFD0FF", "#667C8FE0")
                : Shade(sky, Color.Parse("#1E2A52"), 0.55, 0.5);
        }

        return dark ? Shade(sky, Color.Parse("#080C18"), 0.7, 0.62) : sky;
    }

    private static Sky Day(string top, string middle, string bottom, string lightA, string lightB) =>
        new(Color.Parse(top), Color.Parse(middle), Color.Parse(bottom), Color.Parse(lightA), Color.Parse(lightB));

    private static Sky Shade(Sky sky, Color towards, double amount, double lightAmount) => new(
        Mix(sky.Top, towards, amount),
        Mix(sky.Middle, towards, amount),
        Mix(sky.Bottom, towards, amount),
        Dim(sky.LightA, lightAmount),
        Dim(sky.LightB, lightAmount));

    private static Color Dim(Color colour, double amount) =>
        Color.FromArgb((byte)(colour.A * (1 - amount)), colour.R, colour.G, colour.B);

    private static Color Mix(Color a, Color b, double amount) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * amount),
        (byte)(a.R + (b.R - a.R) * amount),
        (byte)(a.G + (b.G - a.G) * amount),
        (byte)(a.B + (b.B - a.B) * amount));
}
