using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace RadiologyWorkstation.Controls;

/// <summary>Colours, pens and typefaces shared by the custom-drawn controls.</summary>
internal static class Ui
{
    public static readonly FontFamily Mono = new("avares://RadiologyWorkstation/Assets/Fonts#IBM Plex Mono");
    public static readonly FontFamily Condensed = new("avares://RadiologyWorkstation/Assets/Fonts#Barlow Condensed");
    public static readonly Typeface MonoFace = new(Mono);
    public static readonly Typeface CondensedFace = new(Condensed, FontStyle.Normal, FontWeight.SemiBold);

    public static readonly Color CyanColor = Color.Parse("#00D8FF");
    public static readonly Color AmberColor = Color.Parse("#FFB000");
    public static readonly Color GreenColor = Color.Parse("#6FA98A");

    public static readonly ImmutableSolidColorBrush Black = new ImmutableSolidColorBrush(Colors.Black);
    public static readonly ImmutableSolidColorBrush Shadow = new ImmutableSolidColorBrush(Color.FromArgb(220, 0, 0, 0));
    public static readonly ImmutableSolidColorBrush Cyan = new ImmutableSolidColorBrush(CyanColor);
    public static readonly ImmutableSolidColorBrush CyanSoft = new ImmutableSolidColorBrush(CyanColor, 0.6);
    public static readonly ImmutableSolidColorBrush CyanFaint = new ImmutableSolidColorBrush(CyanColor, 0.07);
    public static readonly ImmutableSolidColorBrush Amber = new ImmutableSolidColorBrush(AmberColor);
    public static readonly ImmutableSolidColorBrush AmberDim = new ImmutableSolidColorBrush(AmberColor, 0.75);
    public static readonly ImmutableSolidColorBrush Green = new ImmutableSolidColorBrush(GreenColor);
    public static readonly ImmutableSolidColorBrush Text = new ImmutableSolidColorBrush(Color.Parse("#C9CED3"));
    public static readonly ImmutableSolidColorBrush TextBright = new ImmutableSolidColorBrush(Color.Parse("#EEF1F3"));
    public static readonly ImmutableSolidColorBrush TextDim = new ImmutableSolidColorBrush(Color.Parse("#7E868D"));
    public static readonly ImmutableSolidColorBrush TextFaint = new ImmutableSolidColorBrush(Color.Parse("#555C63"));
    public static readonly ImmutableSolidColorBrush Divider = new ImmutableSolidColorBrush(Color.Parse("#2B3035"));
    public static readonly ImmutableSolidColorBrush DividerBright = new ImmutableSolidColorBrush(Color.Parse("#3A4046"));
    public static readonly ImmutableSolidColorBrush Veil = new ImmutableSolidColorBrush(Color.FromArgb(120, 0, 0, 0));
    public static readonly ImmutableSolidColorBrush HitArea = new ImmutableSolidColorBrush(Color.FromArgb(1, 0, 0, 0));

    public static readonly IPen CyanPen = new ImmutablePen(Cyan, 1);
    public static readonly IPen CyanSoftPen = new ImmutablePen(CyanSoft, 1);
    public static readonly IPen CyanBoldPen = new ImmutablePen(Cyan, 1.6);
    public static readonly IPen AmberPen = new ImmutablePen(Amber, 1.3);
    public static readonly IPen GreenPen = new ImmutablePen(Green, 1.3);
    public static readonly IPen TextPen = new ImmutablePen(Text, 1);
    public static readonly IPen DimPen = new ImmutablePen(TextDim, 1);
    public static readonly IPen DividerPen = new ImmutablePen(Divider, 1);
    public static readonly IPen DividerBrightPen = new ImmutablePen(DividerBright, 1);
    public static readonly IPen ShadowPen = new ImmutablePen(Shadow, 3);

    public static double Snap(double v) => Math.Floor(v) + 0.5;
}

/// <summary>Caches laid-out text, because every overlay is redrawn on each frame.</summary>
internal sealed class TextCache
{
    private readonly Dictionary<(string Text, IBrush Brush, double Size, bool Condensed), FormattedText> _map = new();

    public FormattedText Get(string text, IBrush brush, double size = 11, bool condensed = false)
    {
        var key = (text, brush, size, condensed);
        if (_map.TryGetValue(key, out var ft)) return ft;
        if (_map.Count > 500) _map.Clear();
        ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            condensed ? Ui.CondensedFace : Ui.MonoFace, size, brush);
        _map[key] = ft;
        return ft;
    }

    /// <summary>Draws text with a dark offset copy underneath so it reads over bright anatomy.</summary>
    public FormattedText Draw(DrawingContext ctx, string text, Point at, IBrush brush, double size = 11, bool condensed = false)
    {
        var ft = Get(text, brush, size, condensed);
        ctx.DrawText(Get(text, Ui.Shadow, size, condensed), new Point(at.X + 1, at.Y + 1));
        ctx.DrawText(ft, at);
        return ft;
    }
}

/// <summary>A 16 x 16 line icon that takes its colour from the inherited foreground.</summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<Icon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<bool> FilledProperty =
        AvaloniaProperty.Register<Icon, bool>(nameof(Filled));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Icon>();

    static Icon()
    {
        AffectsRender<Icon>(DataProperty, FilledProperty, ForegroundProperty);
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public bool Filled
    {
        get => GetValue(FilledProperty);
        set => SetValue(FilledProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(16, 16);

    public override void Render(DrawingContext context)
    {
        var data = Data;
        var brush = Foreground;
        if (data is null || brush is null) return;
        var pen = new Pen(brush, 1.25, lineCap: PenLineCap.Square, lineJoin: PenLineJoin.Miter);
        context.DrawGeometry(Filled ? brush : null, pen, data);
    }
}

/// <summary>True when the bound value's text equals the converter parameter.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public static readonly EqualsConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
