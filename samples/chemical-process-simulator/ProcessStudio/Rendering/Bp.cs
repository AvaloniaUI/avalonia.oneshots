using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ProcessStudio.Rendering;

public enum FontKind { Sans, SansMedium, SansSemi, Mono, MonoMedium }

/// <summary>Blueprint palette, typefaces and small caches shared by every custom-drawn control.</summary>
public static class Bp
{
    public static readonly Color Paper = Color.Parse("#0C2B48");
    public static readonly Color PaperDeep = Color.Parse("#071E34");
    public static readonly Color PaperLift = Color.Parse("#12385C");
    public static readonly Color Ink = Color.Parse("#EFE8D4");
    public static readonly Color Turquoise = Color.Parse("#45D3CB");
    public static readonly Color Violet = Color.Parse("#A699DD");
    public static readonly Color Amber = Color.Parse("#E7B65C");
    public static readonly Color Coral = Color.Parse("#E87C6C");
    public static readonly Color Utility = Color.Parse("#7FB2E8");

    public const string SansFamily = "avares://ProcessStudio/Assets/Fonts#Montserrat";
    public const string MonoFamily = "avares://ProcessStudio/Assets/Fonts#IBM Plex Mono";

    private static readonly Typeface[] Faces =
    {
        new(new FontFamily(SansFamily), FontStyle.Normal, FontWeight.Normal),
        new(new FontFamily(SansFamily), FontStyle.Normal, FontWeight.Medium),
        new(new FontFamily(SansFamily), FontStyle.Normal, FontWeight.SemiBold),
        new(new FontFamily(MonoFamily), FontStyle.Normal, FontWeight.Normal),
        new(new FontFamily(MonoFamily), FontStyle.Normal, FontWeight.Medium),
    };

    private static readonly Dictionary<(string, int, int, uint), FormattedText> TextCache = new();
    private static readonly Dictionary<uint, IImmutableSolidColorBrush> BrushCache = new();

    public static FormattedText Text(string s, double size, Color color, FontKind kind = FontKind.Mono)
    {
        var key = (s, (int)Math.Round(size * 10), (int)kind, color.ToUInt32());
        if (TextCache.TryGetValue(key, out var ft)) return ft;
        if (TextCache.Count > 5000) TextCache.Clear();
        ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Faces[(int)kind], size, Brush(color));
        TextCache[key] = ft;
        return ft;
    }

    public static IImmutableSolidColorBrush Brush(Color c)
    {
        var key = c.ToUInt32();
        if (BrushCache.TryGetValue(key, out var b)) return b;
        if (BrushCache.Count > 4000) BrushCache.Clear();
        b = new ImmutableSolidColorBrush(c);
        BrushCache[key] = b;
        return b;
    }

    public static IImmutableSolidColorBrush Brush(Color c, double opacity) => Brush(WithAlpha(c, opacity));

    public static Color WithAlpha(Color c, double opacity) =>
        Color.FromArgb((byte)Math.Clamp(c.A * opacity, 0, 255), c.R, c.G, c.B);

    public static Color Rgb(float r, float g, float b) =>
        Color.FromRgb((byte)Math.Clamp(r, 0, 255), (byte)Math.Clamp(g, 0, 255), (byte)Math.Clamp(b, 0, 255));

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static Pen Pen(Color c, double width, double opacity = 1, double[]? dash = null, double dashOffset = 0,
        PenLineCap cap = PenLineCap.Flat)
    {
        var p = new Pen(Brush(c, opacity), width, null, cap, PenLineJoin.Miter);
        if (dash != null) p.DashStyle = new DashStyle(dash, dashOffset);
        return p;
    }

    private static readonly Dictionary<(uint, int, int, int), IPen> PenCache = new();

    /// <summary>A cached solid pen. Widths are quantised so a steady view reuses the same objects every frame.</summary>
    public static IPen P(Color c, double width, double opacity = 1, PenLineCap cap = PenLineCap.Flat, int dash = 0)
    {
        var col = opacity >= 1 ? c : WithAlpha(c, opacity);
        var key = (col.ToUInt32(), (int)Math.Round(width * 400), (int)cap, dash);
        if (PenCache.TryGetValue(key, out var pen)) return pen;
        if (PenCache.Count > 6000) PenCache.Clear();
        var p = new Pen(Brush(col), width, null, cap, PenLineJoin.Round);
        if (dash == 1) p.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
        else if (dash == 2) p.DashStyle = new DashStyle(new double[] { 1, 2.5 }, 0);
        else if (dash == 3) p.DashStyle = new DashStyle(new double[] { 10, 4, 2, 4 }, 0);
        PenCache[key] = p;
        return p;
    }

    public static void DrawTextCentered(DrawingContext dc, FormattedText ft, Point center) =>
        dc.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));

    // ----------------------------------------------------------------- thermal palettes

    public static readonly string[] PaletteNames = { "Spectral", "Inferno", "Ironbow" };

    private static readonly Color[][] Palettes =
    {
        new[] { Color.Parse("#2B3FB0"), Color.Parse("#2E8CD6"), Color.Parse("#3FD0C9"), Color.Parse("#B8E07A"), Color.Parse("#F2D45C"), Color.Parse("#F08A4B"), Color.Parse("#D8404A") },
        new[] { Color.Parse("#0E0A2A"), Color.Parse("#3D0F6E"), Color.Parse("#7A1F6D"), Color.Parse("#B8364F"), Color.Parse("#E5602B"), Color.Parse("#F7A31C"), Color.Parse("#F6F08E") },
        new[] { Color.Parse("#0B0B40"), Color.Parse("#4A0E82"), Color.Parse("#A0198C"), Color.Parse("#E0434E"), Color.Parse("#F58A1F"), Color.Parse("#FBD035"), Color.Parse("#FFF8D8") },
    };

    public static Color Thermal(int palette, double t)
    {
        var p = Palettes[Math.Clamp(palette, 0, Palettes.Length - 1)];
        if (double.IsNaN(t)) t = 0;
        t = Math.Clamp(t, 0, 1) * (p.Length - 1);
        var i = Math.Min((int)Math.Floor(t), p.Length - 2);
        return Mix(p[i], p[i + 1], t - i);
    }

    public static IReadOnlyList<Color> PaletteStops(int palette) => Palettes[Math.Clamp(palette, 0, Palettes.Length - 1)];
}

/// <summary>Temperature range shown by the thermal colouring.</summary>
public sealed class ThermalScale
{
    public double Min { get; set; } = 0;
    public double Max { get; set; } = 100;
    public int Palette { get; set; }

    public double Norm(double t) => (t - Min) / Math.Max(0.5, Max - Min);

    public Color Color(double t) => Bp.Thermal(Palette, Norm(t));
}
