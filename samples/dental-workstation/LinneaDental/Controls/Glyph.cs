using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace LinneaDental.Controls;

/// <summary>
/// The practice's own line icons, drawn on a 24 unit grid in the colour of the surrounding text.
/// Set <see cref="Kind"/> to one of the names in <see cref="Paths"/>.
/// </summary>
public sealed class Glyph : Control
{
    public static readonly StyledProperty<string> KindProperty =
        AvaloniaProperty.Register<Glyph, string>(nameof(Kind), "leaf");

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Glyph>();

    public static readonly StyledProperty<double> StrokeProperty =
        AvaloniaProperty.Register<Glyph, double>(nameof(Stroke), 1.5);

    private static readonly Dictionary<string, string> Paths = new()
    {
        // Navigation
        ["patients"] = "M12 4.2a3.6 3.6 0 1 0 0 7.2a3.6 3.6 0 1 0 0-7.2z M4.8 20.2c.4-4 3.3-6.2 7.2-6.2s6.8 2.2 7.2 6.2",
        ["tooth"] = "M8 3.5C5.6 3.5 4 5.3 4 7.9c0 2.1.9 3.4 1.4 5.6.5 2.3.5 7 2.3 7 1.8 0 1.6-4.8 2.9-5.4.9-.4 1.9-.4 2.8 0 1.3.6 1.1 5.4 2.9 5.4 1.8 0 1.8-4.7 2.3-7 .5-2.2 1.4-3.5 1.4-5.6 0-2.6-1.6-4.4-4-4.4-1.6 0-2.4.9-4 .9s-2.4-.9-4-.9z",
        ["calendar"] = "M5.5 6h13a1.5 1.5 0 0 1 1.5 1.5v11a1.5 1.5 0 0 1-1.5 1.5h-13A1.5 1.5 0 0 1 4 18.5v-11A1.5 1.5 0 0 1 5.5 6z M4 10.2h16 M8.2 3.8v4 M15.8 3.8v4 M8 13.6h2 M13 13.6h2 M8 16.8h2",
        ["records"] = "M7.5 3.8h7.2l3.8 3.8v11.1a1.5 1.5 0 0 1-1.5 1.5h-9.5A1.5 1.5 0 0 1 6 18.7V5.3a1.5 1.5 0 0 1 1.5-1.5z M14.5 3.9v3.9h3.9 M9 11.5h6 M9 14.5h6 M9 17.3h3.4",
        ["imaging"] = "M5.2 5h13.6a1.4 1.4 0 0 1 1.4 1.4v11.2a1.4 1.4 0 0 1-1.4 1.4H5.2a1.4 1.4 0 0 1-1.4-1.4V6.4A1.4 1.4 0 0 1 5.2 5z M9.9 8.6c-1.1 0-1.8.8-1.8 2 0 .9.4 1.5.6 2.5.2 1 .3 2.6 1 2.6.8 0 .7-1.8 1.3-2.1.6-.3 1.4-.3 2 0 .6.3.5 2.1 1.3 2.1.7 0 .8-1.6 1-2.6.2-1 .6-1.6.6-2.5 0-1.2-.7-2-1.8-2-.7 0-1.3.4-2.1.4s-1.4-.4-2.1-.4z",
        ["practice"] = "M4.5 11L12 4.6L19.5 11 M6.3 9.6V19.4h11.4V9.6 M12 19.4v-4.2 M12 15.2c-2.2 0-3.3-1.2-3.3-3 2.2 0 3.3 1.2 3.3 3z M12 15.2c2.2 0 3.3-1.2 3.3-3-2.2 0-3.3 1.2-3.3 3z",
        ["present"] = "M4 5.5h16v10.5H4z M12 16v3.2 M8.5 19.6h7 M9 12.2l2.2-2.4 1.9 1.6L15.2 9",
        ["leaf"] = "M5 19c0-8 5-13 14-14-.6 9-5.6 14-14 14z M5 19c3-4.5 6.2-7.4 10-9.6",
        // Movement
        ["chevron-left"] = "M14.5 6l-6 6 6 6",
        ["chevron-right"] = "M9.5 6l6 6-6 6",
        ["chevron-down"] = "M6 9.5l6 6 6-6",
        ["chevron-up"] = "M6 14.5l6-6 6 6",
        ["arrow-right"] = "M5 12h13.5 M13 6.5l5.5 5.5-5.5 5.5",
        ["arrow-left"] = "M19 12H5.5 M11 6.5L5.5 12l5.5 5.5",
        // Actions
        ["close"] = "M6.5 6.5l11 11 M17.5 6.5l-11 11",
        ["plus"] = "M12 5.5v13 M5.5 12h13",
        ["minus"] = "M5.5 12h13",
        ["check"] = "M5.5 12.5l4.2 4.2 8.8-9.4",
        ["search"] = "M10.8 4.8a6 6 0 1 0 0 12a6 6 0 1 0 0-12z M15.2 15.2l4.3 4.3",
        ["trash"] = "M5.5 7.5h13 M9.5 7.5V5.2h5v2.3 M7.2 7.5l.8 11.3h8l.8-11.3 M10.4 10.8v5 M13.6 10.8v5",
        ["note"] = "M5 19l.9-3.9L15.8 5.2a1.4 1.4 0 0 1 2 0l1 1a1.4 1.4 0 0 1 0 2L8.9 18.1z M14.4 6.6l3 3",
        ["undo"] = "M5.5 9.5h8.2a4.8 4.8 0 0 1 0 9.6H9 M8.6 6.2L5.3 9.5l3.3 3.3",
        ["filter"] = "M4.5 6h15l-5.8 6.8v5.2l-3.4-1.6v-3.6z",
        ["menu"] = "M5 7.5h14 M5 12h14 M5 16.5h14",
        ["play"] = "M8 5.5l10.5 6.5L8 18.5z",
        ["info"] = "M12 4.5a7.5 7.5 0 1 0 0 15a7.5 7.5 0 1 0 0-15z M12 11v5.2 M12 7.9v.2",
        // Subjects
        ["clock"] = "M12 4.5a7.5 7.5 0 1 0 0 15a7.5 7.5 0 1 0 0-15z M12 8v4.3l2.8 1.7",
        ["layers"] = "M12 4.5l8 4-8 4-8-4z M4.6 12.3l7.4 3.7 7.4-3.7 M4.6 15.8l7.4 3.7 7.4-3.7",
        ["mail"] = "M4.5 6.5h15v11h-15z M4.8 7l7.2 6 7.2-6",
        ["drop"] = "M12 4.2c3 3.8 5.4 6.6 5.4 9.6a5.4 5.4 0 0 1-10.8 0c0-3 2.4-5.8 5.4-9.6z",
        ["coin"] = "M12 4.5a7.5 7.5 0 1 0 0 15a7.5 7.5 0 1 0 0-15z M14.6 9.4c-.5-.9-1.4-1.4-2.6-1.4-1.6 0-2.7.8-2.7 2 0 2.8 5.5 1.2 5.5 4 0 1.2-1.1 2-2.8 2-1.3 0-2.3-.5-2.9-1.5 M12 6.6V8 M12 16v1.4",
        ["door"] = "M7 20V4.5h10V20 M5 20h14 M14 12.3v.2",
        // Imaging tools
        ["zoom-in"] = "M10.8 4.8a6 6 0 1 0 0 12a6 6 0 1 0 0-12z M15.2 15.2l4.3 4.3 M8.3 10.8h5 M10.8 8.3v5",
        ["zoom-out"] = "M10.8 4.8a6 6 0 1 0 0 12a6 6 0 1 0 0-12z M15.2 15.2l4.3 4.3 M8.3 10.8h5",
        ["fit"] = "M4.5 9V4.5H9 M15 4.5h4.5V9 M19.5 15v4.5H15 M9 19.5H4.5V15",
        ["sun"] = "M12 8.2a3.8 3.8 0 1 0 0 7.6a3.8 3.8 0 1 0 0-7.6z M12 3.6v2 M12 18.4v2 M3.6 12h2 M18.4 12h2 M6 6l1.4 1.4 M16.6 16.6L18 18 M6 18l1.4-1.4 M16.6 7.4L18 6",
        ["contrast"] = "M12 4.5a7.5 7.5 0 1 0 0 15a7.5 7.5 0 1 0 0-15z M12 4.5v15 M12 8h5.6 M12 12h7.4 M12 16h5.6",
        ["compare"] = "M4.5 6h6v12h-6z M13.5 6h6v12h-6z",
        ["pin"] = "M12 20.2s-5.6-5.4-5.6-9.6a5.6 5.6 0 0 1 11.2 0c0 4.2-5.6 9.6-5.6 9.6z M12 8.6a2 2 0 1 0 0 4a2 2 0 1 0 0-4z",
        ["ruler"] = "M4.2 15.2L15.2 4.2l4.6 4.6-11 11z M8 11.6l1.6 1.6 M10.8 8.8l1.6 1.6 M13.6 6l1.6 1.6",
        ["text"] = "M6 6.5h12 M12 6.5v12 M9.5 18.5h5",
        ["hand"] = "M8.5 12V6.4a1.4 1.4 0 0 1 2.8 0V11 M11.3 10.5V5.2a1.4 1.4 0 0 1 2.8 0v5.3 M14.1 10.8V6.6a1.4 1.4 0 0 1 2.8 0v7.2c0 3.6-2.2 6-5.6 6-2.6 0-3.9-1.3-5.2-3.6l-1.8-3.3c-.5-.9.6-1.9 1.5-1.2L8.5 13.6"
    };

    private static readonly Dictionary<string, Geometry> Cache = new();

    static Glyph()
    {
        AffectsRender<Glyph>(KindProperty, ForegroundProperty, StrokeProperty);
    }

    public string Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>Line weight on the 24 unit grid.</summary>
    public double Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public static Geometry? GeometryOf(string kind)
    {
        if (Cache.TryGetValue(kind, out var g)) return g;
        if (!Paths.TryGetValue(kind, out var data)) return null;
        g = Geometry.Parse(data);
        Cache[kind] = g;
        return g;
    }

    public override void Render(DrawingContext dc)
    {
        var g = GeometryOf(Kind);
        if (g is null || Foreground is null) return;
        var size = System.Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0) return;
        var s = size / 24.0;
        var m = Matrix.CreateScale(s, s) * Matrix.CreateTranslation((Bounds.Width - size) / 2, (Bounds.Height - size) / 2);
        using (dc.PushTransform(m))
            dc.DrawGeometry(null, new Pen(Foreground, Stroke, null, PenLineCap.Round, PenLineJoin.Round), g);
    }
}
