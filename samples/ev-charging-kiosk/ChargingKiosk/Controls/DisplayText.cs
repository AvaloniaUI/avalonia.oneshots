using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace ChargingKiosk.Controls;

/// <summary>
/// Heavy display type. Inter ships no weight above Bold, so the headline is turned into
/// geometry and stroked in its own colour, which fattens every glyph into a black weight.
/// </summary>
public class DisplayText : Control
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<DisplayText, string?>(nameof(Text));

    public static readonly StyledProperty<double> FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner<DisplayText>();

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<DisplayText>();

    public static readonly StyledProperty<double> BoostProperty =
        AvaloniaProperty.Register<DisplayText, double>(nameof(Boost), 0.034);

    public static readonly StyledProperty<double> LeadingProperty =
        AvaloniaProperty.Register<DisplayText, double>(nameof(Leading), 0.94);

    private Geometry? _geometry;
    private Size _textSize;
    private double _builtWidth = double.NaN;

    static DisplayText()
    {
        AffectsRender<DisplayText>(ForegroundProperty);
        AffectsMeasure<DisplayText>(TextProperty, FontSizeProperty, BoostProperty, LeadingProperty);
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>Extra stroke weight as a fraction of the font size.</summary>
    public double Boost
    {
        get => GetValue(BoostProperty);
        set => SetValue(BoostProperty, value);
    }

    /// <summary>Line height as a fraction of the font size.</summary>
    public double Leading
    {
        get => GetValue(LeadingProperty);
        set => SetValue(LeadingProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == FontSizeProperty ||
            change.Property == BoostProperty || change.Property == LeadingProperty)
            _geometry = null;
    }

    private double Pad => Math.Ceiling(FontSize * Boost * 0.5) + 1;

    private void Build(double maxWidth)
    {
        var text = Text;
        if (string.IsNullOrEmpty(text))
        {
            _geometry = null;
            _textSize = default;
            _builtWidth = maxWidth;
            return;
        }

        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Palette.Inter, FontStyle.Normal, FontWeight.Bold), FontSize, Brushes.Black)
        {
            LineHeight = FontSize * Leading
        };
        if (!double.IsInfinity(maxWidth) && maxWidth > 0)
            formatted.MaxTextWidth = maxWidth;

        _geometry = formatted.BuildGeometry(new Point(Pad, Pad));
        // Tight leading leaves the last line's descenders hanging below the line box; reserve room for them.
        _textSize = new Size(formatted.Width, formatted.Height + FontSize * 0.14);
        _builtWidth = maxWidth;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var max = availableSize.Width - Pad * 2;
        if (_geometry is null || !_builtWidth.Equals(max))
            Build(max);
        return new Size(Math.Ceiling(_textSize.Width + Pad * 2), Math.Ceiling(_textSize.Height + Pad * 2));
    }

    public override void Render(DrawingContext context)
    {
        if (_geometry is null || Foreground is not { } brush)
            return;
        var pen = new Pen(brush, FontSize * Boost, lineJoin: PenLineJoin.Round);
        context.DrawGeometry(brush, pen, _geometry);
    }
}
