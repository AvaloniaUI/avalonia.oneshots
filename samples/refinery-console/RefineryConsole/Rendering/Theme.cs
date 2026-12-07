using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using RefineryConsole.Models;

namespace RefineryConsole.Rendering;

/// <summary>Palette and type for the console: mineral grey, ivory, charcoal, one blue, one amber, one red.</summary>
public static class Pal
{
    public static ImmutableSolidColorBrush B(string hex, double alpha = 1)
    {
        var c = Color.Parse(hex);
        return new ImmutableSolidColorBrush(Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B));
    }

    public static readonly ImmutableSolidColorBrush Bg = B("#B8B3A7");
    public static readonly ImmutableSolidColorBrush Rail = B("#A8A397");
    public static readonly ImmutableSolidColorBrush Ivory = B("#F1EDE1");
    public static readonly ImmutableSolidColorBrush IvoryDim = B("#E6E1D3");
    public static readonly ImmutableSolidColorBrush IvoryDeep = B("#D9D4C5");
    public static readonly ImmutableSolidColorBrush Ink = B("#2A2C2E");
    public static readonly ImmutableSolidColorBrush Ink2 = B("#55575A");
    public static readonly ImmutableSolidColorBrush Ink3 = B("#8C897F");
    public static readonly ImmutableSolidColorBrush Line = B("#A39F93");
    public static readonly ImmutableSolidColorBrush Blue = B("#3D6B8A");
    public static readonly ImmutableSolidColorBrush BlueDeep = B("#2A4D66");
    public static readonly ImmutableSolidColorBrush BlueSoft = B("#3D6B8A", 0.22);
    public static readonly ImmutableSolidColorBrush BlueWash = B("#3D6B8A", 0.10);
    public static readonly ImmutableSolidColorBrush Amber = B("#C4841C");
    public static readonly ImmutableSolidColorBrush AmberWash = B("#C4841C", 0.16);
    public static readonly ImmutableSolidColorBrush Red = B("#B3382C");
    public static readonly ImmutableSolidColorBrush RedWash = B("#B3382C", 0.14);
    public static readonly ImmutableSolidColorBrush Shade = B("#2A2C2E", 0.10);
    public static readonly ImmutableSolidColorBrush ShadeDeep = B("#2A2C2E", 0.18);
    public static readonly ImmutableSolidColorBrush Glint = B("#FFFFFF", 0.55);
    public static readonly ImmutableSolidColorBrush GridMinor = B("#2A2C2E", 0.045);
    public static readonly ImmutableSolidColorBrush GridMajor = B("#2A2C2E", 0.09);
    public static readonly ImmutableSolidColorBrush Pulse = B("#F1EDE1", 0.85);

    public static readonly FontFamily Cond = new("avares://RefineryConsole/Assets/Fonts#Barlow Condensed");
    public static readonly FontFamily Mono = new("avares://RefineryConsole/Assets/Fonts#IBM Plex Mono");

    public static readonly Typeface[] Faces =
    {
        new(Cond, FontStyle.Normal, FontWeight.Normal),
        new(Cond, FontStyle.Normal, FontWeight.Medium),
        new(Cond, FontStyle.Normal, FontWeight.SemiBold),
        new(Mono, FontStyle.Normal, FontWeight.Normal),
        new(Mono, FontStyle.Normal, FontWeight.Medium)
    };

    public const int CondR = 0, CondM = 1, CondS = 2, MonoR = 3, MonoM = 4;

    private static readonly Dictionary<Fluid, ImmutableSolidColorBrush> Products = new()
    {
        [Fluid.Crude] = B("#4B443C"), [Fluid.Naphtha] = B("#B5AA80"), [Fluid.Gasoline] = B("#A9A27A"),
        [Fluid.Kerosene] = B("#9DADA6"), [Fluid.Diesel] = B("#8D7B60"), [Fluid.Vgo] = B("#77694F"),
        [Fluid.Residue] = B("#3C3733"), [Fluid.Lpg] = B("#A7B5BE"), [Fluid.Slop] = B("#7B7166"),
        [Fluid.Water] = B("#8FA9B8"), [Fluid.Gas] = B("#B9BDB6"), [Fluid.Hydrogen] = B("#C3C9C9"),
        [Fluid.Steam] = B("#C9C9C2"), [Fluid.Air] = B("#C9C9C2"), [Fluid.Catalyst] = B("#8C8473")
    };

    public static IBrush Product(Fluid f) => Products[f];

    public static IBrush Sev(Severity s) => s switch { Severity.Critical => Red, Severity.Warning => Amber, _ => Ink2 };

    public static readonly ImmutableSolidColorBrush[] Series =
    {
        B("#3D6B8A"), B("#2A2C2E"), B("#8A6A3F"), B("#5E8580"), B("#7A5C74"), B("#76804A")
    };

    /// <summary>Node colours of the flow diagram: muted, with no alarm colours in it.</summary>
    public static readonly Avalonia.Controls.Charts.ChartPalette Flow = Avalonia.Controls.Charts.ChartPalette.FromColors(
        Color.Parse("#3D6B8A"), Color.Parse("#55575A"), Color.Parse("#8A7B5C"), Color.Parse("#6F8B8E"),
        Color.Parse("#2A4D66"), Color.Parse("#8C897F"), Color.Parse("#A79C78"), Color.Parse("#5E6F5A"));

    public static double Smooth(double a, double b, double x)
    {
        double t = (x - a) / (b - a);
        t = t < 0 ? 0 : t > 1 ? 1 : t;
        return t * t * (3 - 2 * t);
    }
}

/// <summary>Cached text drawing at any size: one layout per string, scaled with a transform.</summary>
public static class Txt
{
    private const double BaseSize = 20;
    private static readonly Dictionary<(string, int, IBrush), FormattedText> Cache = new();

    public static FormattedText Get(string s, int face, IBrush brush)
    {
        var key = (s, face, brush);
        if (Cache.TryGetValue(key, out var ft)) return ft;
        if (Cache.Count > 5000) Cache.Clear();
        ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Pal.Faces[face], BaseSize, brush);
        Cache[key] = ft;
        return ft;
    }

    public static double Width(string s, int face, double size) =>
        Get(s, face, Pal.Ink).WidthIncludingTrailingWhitespace * size / BaseSize;

    public static double Height(int face, double size) => Get("0", face, Pal.Ink).Height * size / BaseSize;

    /// <param name="align">0 left, 1 centre, 2 right.</param>
    /// <param name="valign">0 top, 1 middle, 2 bottom.</param>
    public static void Draw(DrawingContext c, string s, double x, double y, double size, int face, IBrush brush,
        int align = 0, int valign = 0)
    {
        if (string.IsNullOrEmpty(s)) return;
        var ft = Get(s, face, brush);
        double k = size / BaseSize;
        double w = ft.WidthIncludingTrailingWhitespace * k, h = ft.Height * k;
        if (align == 1) x -= w / 2; else if (align == 2) x -= w;
        if (valign == 1) y -= h / 2; else if (valign == 2) y -= h;
        using (c.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(x, y)))
            c.DrawText(ft, default);
    }
}
