using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Aubera;

public enum Font { Sans, SansBold, Mono, MonoMed }

/// <summary>Palette, fonts and small drawing helpers shared by every custom-drawn control.</summary>
public static class Skin
{
    public static readonly FontFamily SansFamily = new("avares://Aubera/Assets/Fonts#Lato");
    public static readonly FontFamily MonoFamily = new("avares://Aubera/Assets/Fonts#IBM Plex Mono");

    static readonly Typeface[] Faces =
    {
        new(SansFamily, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal),
        new(SansFamily, FontStyle.Normal, FontWeight.Bold, FontStretch.Normal),
        new(MonoFamily, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal),
        new(MonoFamily, FontStyle.Normal, FontWeight.Medium, FontStretch.Normal),
    };

    // Deep aubergine instrument surfaces
    public const uint Chassis = 0xFF2A1731;
    public const uint ChassisHi = 0xFF3B2346;
    public const uint ChassisLo = 0xFF1D1023;
    public const uint Recess = 0xFF130A18;
    public const uint Seam = 0xFF4A2F57;
    // Soft lavender-grey controls
    public const uint Lav0 = 0xFFD3CEDF;
    public const uint Lav1 = 0xFFADA6BF;
    public const uint Lav2 = 0xFF80799A;
    public const uint Lav3 = 0xFF5A5270;
    public const uint Lav4 = 0xFF41395A;
    // Warm white typography
    public const uint Warm = 0xFFF6EFE5;
    public const uint WarmDim = 0xFFC2B8B4;
    public const uint WarmFaint = 0xFF8F8390;
    // Restrained coral accent
    public const uint Coral = 0xFFFF6F61;
    public const uint CoralDim = 0xFFB34E48;
    public const uint CoralGlow = 0x66FF6F61;
    public const uint CoralFaint = 0x22FF6F61;
    // Imaging workspace
    public const uint Black = 0xFF020203;
    public const uint ScreenText = 0xFFE8E1D6;
    public const uint ScreenDim = 0xFF9690A6;
    public const uint ScreenFaint = 0xFF5C566B;
    public const uint Caliper = 0xFFF2E3B8;
    // Lightbox
    public const uint Light0 = 0xFFFBF7EE;
    public const uint Light1 = 0xFFEDE6D8;
    public const uint Ink = 0xFF2A1731;
    public const uint InkDim = 0xFF6F6078;

    static readonly Dictionary<uint, IBrush> Brushes = new();
    static readonly Dictionary<(uint, int, int), IPen> Pens = new();
    static readonly Dictionary<(string, int, int, IBrush), FormattedText> Texts = new();

    public static IBrush Brush(uint argb)
    {
        if (!Brushes.TryGetValue(argb, out var b))
            Brushes[argb] = b = new ImmutableSolidColorBrush(argb);
        return b;
    }

    /// <summary>Solid pen. style: 0 solid, 1 fine dots, 2 dashes. Round caps.</summary>
    public static IPen Pen(uint argb, double width = 1, int style = 0)
    {
        var key = (argb, (int)Math.Round(width * 100), style);
        if (!Pens.TryGetValue(key, out var p))
        {
            ImmutableDashStyle? dash = style switch
            {
                1 => new ImmutableDashStyle(new double[] { 0.1, 2.6 }, 0),
                2 => new ImmutableDashStyle(new double[] { 3, 3 }, 0),
                _ => null,
            };
            Pens[key] = p = new ImmutablePen(argb, width, dash, PenLineCap.Round, PenLineJoin.Round, 10);
        }
        return p;
    }

    public static Color C(uint argb) => Color.FromUInt32(argb);

    public static uint WithAlpha(uint argb, double a)
        => (argb & 0x00FFFFFF) | ((uint)Math.Clamp((int)(a * 255), 0, 255) << 24);

    public static uint Mix(uint a, uint b, double t)
    {
        static uint ch(uint x, uint y, int sh, double t)
        {
            double xa = (x >> sh) & 0xFF, ya = (y >> sh) & 0xFF;
            return (uint)Math.Clamp((int)Math.Round(xa + (ya - xa) * t), 0, 255) << sh;
        }
        return ch(a, b, 24, t) | ch(a, b, 16, t) | ch(a, b, 8, t) | ch(a, b, 0, t);
    }

    public static IBrush Linear(uint from, uint to, double x0 = 0, double y0 = 0, double x1 = 0, double y1 = 1)
        => new ImmutableLinearGradientBrush(
            new[] { new ImmutableGradientStop(0, C(from)), new ImmutableGradientStop(1, C(to)) },
            1, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(x0, y0, RelativeUnit.Relative), new RelativePoint(x1, y1, RelativeUnit.Relative));

    public static IBrush Linear3(uint a, uint b, uint c, double mid = 0.5, double x1 = 0, double y1 = 1)
        => new ImmutableLinearGradientBrush(
            new[] { new ImmutableGradientStop(0, C(a)), new ImmutableGradientStop(mid, C(b)), new ImmutableGradientStop(1, C(c)) },
            1, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(x1, y1, RelativeUnit.Relative));

    public static IBrush Radial(uint inner, uint outer, double cx = 0.5, double cy = 0.5, double radius = 0.5, double ox = double.NaN, double oy = double.NaN)
    {
        var b = new RadialGradientBrush
        {
            Center = new RelativePoint(cx, cy, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(double.IsNaN(ox) ? cx : ox, double.IsNaN(oy) ? cy : oy, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(radius, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(radius, RelativeUnit.Relative),
        };
        b.GradientStops.Add(new GradientStop(C(inner), 0));
        b.GradientStops.Add(new GradientStop(C(outer), 1));
        return b.ToImmutable();
    }

    public static FormattedText Text(string s, Font font, double size, uint argb)
    {
        var brush = Brush(argb);
        var key = (s, (int)font, (int)Math.Round(size * 10), brush);
        if (!Texts.TryGetValue(key, out var ft))
        {
            if (Texts.Count > 900) Texts.Clear();
            Texts[key] = ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Faces[(int)font], size, brush);
        }
        return ft;
    }

    /// <summary>Draws text. ax/ay: 0 = left/top, 0.5 = centre, 1 = right/bottom anchoring at p.</summary>
    public static Size Draw(DrawingContext ctx, string s, Font font, double size, uint argb, Point p, double ax = 0, double ay = 0)
    {
        if (string.IsNullOrEmpty(s)) return default;
        var ft = Text(s, font, size, argb);
        ctx.DrawText(ft, new Point(Math.Round(p.X - ft.Width * ax), Math.Round(p.Y - ft.Height * ay)));
        return new Size(ft.Width, ft.Height);
    }

    public static double Measure(string s, Font font, double size) => Text(s, font, size, Warm).Width;

    public static string F(double v, string fmt = "0.0") => v.ToString(fmt, CultureInfo.InvariantCulture);
}
