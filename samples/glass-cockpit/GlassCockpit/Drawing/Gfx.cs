using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using GlassCockpit.Sim;

namespace GlassCockpit.Drawing;

/// <summary>What the two displays are showing. Written by the view model, read by the renderers.</summary>
public sealed class DisplayState
{
    public bool Svs, Reversion, Night, HdgUp = true;
    public double Brightness = 1;
    public int MfdPage;
    public int SysTab;
    public int RangeIndex = 3;
    public Waypoint? Selected;
    public int PlanRow = -1;

    /// <summary>1 = display blanked, decays to 0: used for page and scenario transitions.</summary>
    public double PfdFade = 1, MfdFade = 1;

    /// <summary>Wall-clock seconds, for animation that should run even while the sim is paused.</summary>
    public double UiTime;

    /// <summary>UiTime of the last change to SPD, HDG, ALT, VS selections (selection feedback).</summary>
    public readonly double[] SelTouched = { -99, -99, -99, -99 };

    public static readonly double[] Ranges = { 5, 10, 20, 40, 80, 160 };
    public double RangeNm => Ranges[RangeIndex];

    public void Tick(double dt)
    {
        UiTime += dt;
        PfdFade = Math.Max(0, PfdFade - dt * 2.6);
        MfdFade = Math.Max(0, MfdFade - dt * 2.6);
    }

    public bool Touched(int i) => UiTime - SelTouched[i] < 2.2;
}

public sealed class Deck
{
    public readonly FlightSim Sim = new();
    public readonly DisplayState Ui = new();
}

/// <summary>Display palette, pens and a FormattedText cache shared by every instrument.</summary>
public static class Gfx
{
    public static readonly FontFamily Family = new("fonts:Inter#Inter");
    static readonly Typeface Regular = new(Family, FontStyle.Normal, FontWeight.Medium);
    static readonly Typeface Heavy = new(Family, FontStyle.Normal, FontWeight.SemiBold);

    public static ImmutableSolidColorBrush B(uint rgb, byte a = 255)
        => new(Color.FromArgb(a, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    public static ImmutablePen P(IImmutableBrush b, double t, bool round = false)
        => new(b, t, null, round ? PenLineCap.Round : PenLineCap.Flat, PenLineJoin.Round);

    public static ImmutablePen Dash(IImmutableBrush b, double t, double on, double off, double offset = 0)
        => new(b, t, new ImmutableDashStyle(new[] { on, off }, offset));

    // Avionics colour conventions.
    public static readonly ImmutableSolidColorBrush White = B(0xF2F5F7);
    public static readonly ImmutableSolidColorBrush Dim = B(0x9AA3AA);
    public static readonly ImmutableSolidColorBrush Faint = B(0x4A5157);
    public static readonly ImmutableSolidColorBrush Cyan = B(0x31E6FF);
    public static readonly ImmutableSolidColorBrush Magenta = B(0xFF4DF0);
    public static readonly ImmutableSolidColorBrush Green = B(0x3DF07A);
    public static readonly ImmutableSolidColorBrush Amber = B(0xFFB627);
    public static readonly ImmutableSolidColorBrush Red = B(0xFF4136);
    public static readonly ImmutableSolidColorBrush Black = B(0x000000);
    public static readonly ImmutableSolidColorBrush Sky = B(0x2A73C9);
    public static readonly ImmutableSolidColorBrush Ground = B(0x8A5A1E);
    public static readonly ImmutableSolidColorBrush TapeBack = B(0x05080B, 150);
    public static readonly ImmutableSolidColorBrush Shadow = B(0x000000, 170);
    public static readonly ImmutableSolidColorBrush Water = B(0x5E93B8);

    public static readonly ImmutablePen WhiteThin = P(White, 1);
    public static readonly ImmutablePen White15 = P(White, 1.5);
    public static readonly ImmutablePen White2 = P(White, 2, true);
    public static readonly ImmutablePen DimThin = P(Dim, 1);
    public static readonly ImmutablePen FaintThin = P(Faint, 1);
    public static readonly ImmutableSolidColorBrush KeyBack = B(0x0B0E11);
    public static readonly ImmutablePen CyanThin = P(Cyan, 1);
    public static readonly ImmutablePen Cyan15 = P(Cyan, 1.5);
    public static readonly ImmutablePen Cyan2 = P(Cyan, 2);
    public static readonly ImmutablePen Magenta15 = P(Magenta, 1.5);
    public static readonly ImmutablePen Magenta2 = P(Magenta, 2.2, true);
    public static readonly ImmutablePen Green15 = P(Green, 1.5);
    public static readonly ImmutablePen Amber15 = P(Amber, 1.5);
    public static readonly ImmutablePen Black1 = P(Black, 1);
    public static readonly ImmutablePen Black3 = P(Shadow, 3.4, true);

    static readonly Dictionary<(string, int, IBrush, bool), FormattedText> Cache = new();

    public static FormattedText T(string s, double size, IBrush brush, bool heavy = false)
    {
        var key = (s, (int)(size * 8), brush, heavy);
        if (Cache.TryGetValue(key, out var ft)) return ft;
        if (Cache.Count > 2600) Cache.Clear();
        ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            heavy ? Heavy : Regular, size, brush);
        Cache[key] = ft;
        return ft;
    }

    /// <summary>Draws text with its vertical centre on y. align: -1 left, 0 centre, 1 right.</summary>
    public static double Text(DrawingContext c, string s, double x, double y, double size, IBrush brush,
        int align = 0, bool heavy = false)
    {
        var ft = T(s, size, brush, heavy);
        double w = ft.Width;
        double ox = align < 0 ? x : align == 0 ? x - w / 2 : x - w;
        c.DrawText(ft, new Point(Math.Round(ox), Math.Round(y - ft.Height / 2)));
        return w;
    }

    public static void Line(DrawingContext c, IPen p, double x1, double y1, double x2, double y2)
        => c.DrawLine(p, new Point(x1, y1), new Point(x2, y2));

    public static StreamGeometry Poly(bool closed, params double[] xy)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(xy[0], xy[1]), true);
            for (int i = 2; i < xy.Length; i += 2) ctx.LineTo(new Point(xy[i], xy[i + 1]));
            ctx.EndFigure(closed);
        }
        return g;
    }

    public static void Fill(DrawingContext c, IBrush? fill, IPen? pen, params double[] xy)
        => c.DrawGeometry(fill, pen, Poly(true, xy));

    public static Matrix Rot(double degrees) => Matrix.CreateRotation(degrees * Math.PI / 180.0);

    public static Matrix RotAt(double degrees, double x, double y)
        => Matrix.CreateTranslation(-x, -y) * Rot(degrees) * Matrix.CreateTranslation(x, y);

    public static string I(double v) => ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture);

    public static string F1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

    public static string Hdg(double v)
    {
        int h = (int)Math.Round(v) % 360;
        if (h <= 0) h += 360;
        return h.ToString("000", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A mechanical-counter style readout. The last digit turns continuously and each higher
    /// digit rolls over only while the digit below it passes from nine to zero.
    /// </summary>
    public static void Drum(DrawingContext c, double value, int digits, double rightX, double cy,
        double cellW, double lineH, double size, IBrush brush, bool blankLeading = true)
    {
        value = Math.Max(0, value);
        double frac = value - Math.Floor(value);
        long whole = (long)Math.Floor(value);
        bool carry = true;
        long pow = 1;
        for (int i = 0; i < digits; i++)
        {
            int d = (int)(whole / pow % 10);
            double roll = carry ? frac : 0;
            double x = rightX - cellW * (i + 0.5);
            bool leading = blankLeading && i > 0 && whole < pow;
            if (!leading || roll > 0)
            {
                if (!leading) Text(c, Digits[d], x, cy + roll * lineH, size, brush, 0, true);
                if (roll > 0.001)
                {
                    int next = (d + 1) % 10;
                    if (!(leading && next == 0)) Text(c, Digits[next], x, cy + (roll - 1) * lineH, size, brush, 0, true);
                }
            }
            carry = carry && d == 9;
            pow *= 10;
        }
    }

    public static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

    /// <summary>An avionics soft key drawn on the glass.</summary>
    public static void SoftKey(DrawingContext c, Rect r, string label, bool lit, bool pressed, double size)
    {
        var edge = lit ? Cyan : Dim;
        c.DrawRectangle(pressed ? edge : KeyBack, lit ? CyanThin : DimThin, r, 2, 2);
        Text(c, label, r.Center.X, r.Center.Y, size, pressed ? Black : lit ? Cyan : White, 0, true);
    }
}
