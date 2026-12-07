using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using TheatreOps.Models;

namespace TheatreOps.Controls;

/// <summary>Shared text, pen and pattern helpers for the custom-drawn controls.</summary>
public static class Draw
{
    public static readonly FontFamily Display = new("avares://TheatreOps/Assets/Fonts#Poppins");
    public static readonly FontFamily Body = new("avares://TheatreOps/Assets/Fonts#Lato");

    private static readonly Dictionary<(bool, FontWeight), Typeface> Typefaces = new();
    private static readonly Dictionary<(string, double, bool, FontWeight, Color, int), FormattedText> TextCache = new();
    private static readonly Dictionary<(Color, double, bool), IPen> PenCache = new();

    public static Typeface Face(bool display, FontWeight weight)
    {
        if (!Typefaces.TryGetValue((display, weight), out var tf))
        {
            tf = new Typeface(display ? Display : Body, FontStyle.Normal, weight);
            Typefaces[(display, weight)] = tf;
        }
        return tf;
    }

    public static FormattedText Text(string text, double size, Color color, FontWeight weight = FontWeight.Normal, bool display = false, double maxWidth = 0)
    {
        var key = (text, size, display, weight, color, (int)Math.Round(maxWidth));
        if (TextCache.TryGetValue(key, out var ft)) return ft;
        if (TextCache.Count > 6000) TextCache.Clear();
        ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face(display, weight), size, Palette.Brush(color));
        if (maxWidth > 0)
        {
            ft.MaxTextWidth = Math.Max(1, maxWidth);
            ft.MaxLineCount = 1;
            ft.Trimming = TextTrimming.CharacterEllipsis;
        }
        TextCache[key] = ft;
        return ft;
    }

    public static Size TextAt(DrawingContext dc, string text, double x, double y, double size, Color color, FontWeight weight = FontWeight.Normal, bool display = false, double maxWidth = 0, TextAlignment align = TextAlignment.Left)
    {
        var ft = Text(text, size, color, weight, display, maxWidth);
        var w = ft.WidthIncludingTrailingWhitespace;
        if (maxWidth > 0) w = Math.Min(w, maxWidth);
        var dx = align switch { TextAlignment.Center => -w / 2, TextAlignment.Right => -w, _ => 0 };
        dc.DrawText(ft, new Point(x + dx, y));
        return new Size(w, ft.Height);
    }

    public static IPen Pen(Color color, double thickness, bool dashed = false)
    {
        var key = (color, thickness, dashed);
        if (!PenCache.TryGetValue(key, out var pen))
        {
            pen = new ImmutablePen(Palette.Brush(color), thickness, dashed ? new ImmutableDashStyle(new double[] { 3, 3 }, 0) : null, PenLineCap.Flat);
            if (PenCache.Count < 2000) PenCache[key] = pen;
        }
        return pen;
    }

    /// <summary>Diagonal hatch clipped to a rectangle.</summary>
    public static void Hatch(DrawingContext dc, Rect r, Color color, double spacing = 6, double thickness = 1, bool reverse = false)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        var pen = Pen(color, thickness);
        using (dc.PushClip(r))
        {
            var start = Math.Floor((r.Left - r.Height) / spacing) * spacing;
            for (var x = start; x < r.Right; x += spacing)
            {
                if (reverse)
                    dc.DrawLine(pen, new Point(x, r.Top), new Point(x + r.Height, r.Bottom));
                else
                    dc.DrawLine(pen, new Point(x, r.Bottom), new Point(x + r.Height, r.Top));
            }
        }
    }

    /// <summary>Row of small dots, used for recovery handover segments.</summary>
    public static void Dots(DrawingContext dc, Rect r, Color color, double spacing = 5)
    {
        if (r.Width <= 2 || r.Height <= 2) return;
        var brush = Palette.Brush(color);
        using (dc.PushClip(r))
        {
            var row = 0;
            for (var y = r.Top + spacing / 2; y < r.Bottom; y += spacing, row++)
            for (var x = r.Left + (row % 2 == 0 ? spacing / 2 : spacing); x < r.Right; x += spacing)
                dc.DrawEllipse(brush, null, new Point(x, y), 0.9, 0.9);
        }
    }

    public static void Fill(DrawingContext dc, Rect r, Color c) => dc.FillRectangle(Palette.Brush(c), r);

    public static Color Alpha(Color c, double a) => Palette.WithAlpha(c, a);

    public static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);

    public static Color LerpColor(Color a, Color b, double t) => Palette.Mix(a, b, t);
}
