using System;
using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace Etalon.Core;

/// <summary>Colours, pens and typefaces shared by every custom-drawn surface.</summary>
public static class Palette
{
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Structural surfaces: pale mint-grey.
    public static readonly Color Mint = Color.Parse("#DCE4DF");
    public static readonly Color MintLight = Color.Parse("#E9EFEB");
    public static readonly Color MintDeep = Color.Parse("#C8D4CD");
    public static readonly Color Rule = Color.Parse("#A9B9B0");
    public static readonly Color RuleDark = Color.Parse("#7C8C83");

    // Plotting areas: warm white with ruled graph paper.
    public static readonly Color Paper = Color.Parse("#FBF8F1");
    public static readonly Color PaperShade = Color.Parse("#F3EEE2");
    public static readonly Color GridMicro = Color.Parse("#F1EBDD");
    public static readonly Color GridMinor = Color.Parse("#E7DECB");
    public static readonly Color GridMajor = Color.Parse("#D3C6AC");

    // Accents and ink.
    public static readonly Color Burgundy = Color.Parse("#7A1D2C");
    public static readonly Color BurgundyLight = Color.Parse("#A3404F");
    public static readonly Color Graphite = Color.Parse("#22272B");
    public static readonly Color Ink2 = Color.Parse("#4B5551");
    public static readonly Color Ink3 = Color.Parse("#7A8580");
    public static readonly Color Ink4 = Color.Parse("#A7B0AB");

    public static readonly Color Ok = Color.Parse("#3D6B57");
    public static readonly Color Warn = Color.Parse("#B07B22");
    public static readonly Color Fail = Color.Parse("#A3202F");

    // Instrument metal and glass.
    public static readonly Color Steel1 = Color.Parse("#EEF1EF");
    public static readonly Color Steel2 = Color.Parse("#C5CCC8");
    public static readonly Color Steel3 = Color.Parse("#8E9893");
    public static readonly Color Steel4 = Color.Parse("#5F6964");
    public static readonly Color Lcd = Color.Parse("#1D2320");
    public static readonly Color LcdOn = Color.Parse("#F2D9A6");
    public static readonly Color LcdOff = Color.Parse("#2C3430");

    public static IBrush B(Color c) => new SolidColorBrush(c);
    public static IBrush B(Color c, double opacity) => new SolidColorBrush(c, opacity);
    public static Color WithA(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    public static readonly IBrush PaperBrush = B(Paper);
    public static readonly IBrush GraphiteBrush = B(Graphite);
    public static readonly IBrush Ink2Brush = B(Ink2);
    public static readonly IBrush Ink3Brush = B(Ink3);
    public static readonly IBrush BurgundyBrush = B(Burgundy);
    public static readonly IBrush MintBrush = B(Mint);

    public static Pen P(Color c, double w, IDashStyle? dash = null, PenLineCap cap = PenLineCap.Flat)
        => new(new SolidColorBrush(c), w, dash, cap);

    public static readonly Pen MicroPen = P(GridMicro, 0.5);
    public static readonly Pen MinorPen = P(GridMinor, 0.6);
    public static readonly Pen MajorPen = P(GridMajor, 0.8);
    public static readonly Pen FramePen = P(Graphite, 1);
    public static readonly Pen HairPen = P(Ink3, 0.6);
    public static readonly Pen IdealPen = P(Graphite, 1, new DashStyle(new double[] { 5, 4 }, 0));
    public static readonly Pen CursorPen = P(Burgundy, 0.8, new DashStyle(new double[] { 2, 2 }, 0));

    // Typefaces.
    public static readonly FontFamily SerifFamily = new("avares://Etalon/Assets/Fonts#IBM Plex Serif");
    public static readonly FontFamily SansFamily = new("avares://Etalon/Assets/Fonts#IBM Plex Sans Condensed");
    public static readonly FontFamily MonoFamily = new("avares://Etalon/Assets/Fonts#IBM Plex Mono");

    public static readonly Typeface Serif = new(SerifFamily);
    public static readonly Typeface SerifMedium = new(SerifFamily, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface SerifItalic = new(SerifFamily, FontStyle.Italic);
    public static readonly Typeface SerifSemi = new(SerifFamily, FontStyle.Normal, FontWeight.SemiBold);
    public static readonly Typeface Sans = new(SansFamily);
    public static readonly Typeface SansMedium = new(SansFamily, FontStyle.Normal, FontWeight.Medium);
    public static readonly Typeface SansSemi = new(SansFamily, FontStyle.Normal, FontWeight.SemiBold);
    public static readonly Typeface Mono = new(MonoFamily);
    public static readonly Typeface MonoMedium = new(MonoFamily, FontStyle.Normal, FontWeight.Medium);

    public static FormattedText Text(string s, Typeface tf, double size, IBrush brush)
        => new(s, Inv, FlowDirection.LeftToRight, tf, size, brush);

    public static FormattedText Text(string s, Typeface tf, double size, Color c) => Text(s, tf, size, B(c));

    /// <summary>Draws text aligned around a point. ax/ay: 0 = left/top, 0.5 = centre, 1 = right/bottom.</summary>
    public static Size DrawText(DrawingContext dc, string s, Typeface tf, double size, IBrush brush, Point p, double ax = 0, double ay = 0)
    {
        var ft = Text(s, tf, size, brush);
        dc.DrawText(ft, new Point(Math.Round(p.X - ft.Width * ax, 1), Math.Round(p.Y - ft.Height * ay, 1)));
        return new Size(ft.Width, ft.Height);
    }

    public static Size DrawText(DrawingContext dc, string s, Typeface tf, double size, Color c, Point p, double ax = 0, double ay = 0)
        => DrawText(dc, s, tf, size, B(c), p, ax, ay);

    /// <summary>Engraved label: dark glyphs with a light lower highlight.</summary>
    public static void Engrave(DrawingContext dc, string s, Typeface tf, double size, Point p, double ax = 0, double ay = 0, Color? ink = null)
    {
        DrawText(dc, s, tf, size, B(Colors.White, 0.75), new Point(p.X, p.Y + 0.8), ax, ay);
        DrawText(dc, s, tf, size, ink ?? Ink2, p, ax, ay);
    }

    public static string F(double v, int decimals) => v.ToString("F" + Math.Clamp(decimals, 0, 10), Inv);
    public static string Signed(double v, int decimals) => (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("F" + Math.Clamp(decimals, 0, 10), Inv);

    /// <summary>Scientific-style compact number for coefficients.</summary>
    public static string Sci(double v)
    {
        if (v == 0 || double.IsNaN(v)) return "0";
        var a = Math.Abs(v);
        if (a >= 1e-3 && a < 1e5) return (v < 0 ? "−" : "+") + a.ToString(a >= 100 ? "F3" : a >= 1 ? "F5" : "F6", Inv);
        var e = (int)Math.Floor(Math.Log10(a));
        var m = a / Math.Pow(10, e);
        return (v < 0 ? "−" : "+") + m.ToString("F4", Inv) + "×10" + Superscript(e);
    }

    public static string Superscript(int e)
    {
        const string sup = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        var s = Math.Abs(e).ToString(Inv);
        var r = e < 0 ? "⁻" : "";
        foreach (var ch in s) r += sup[ch - '0'];
        return r;
    }
}
