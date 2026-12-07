using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using GlassCockpit.Drawing;

namespace GlassCockpit.Controls;

/// <summary>
/// Segmented engine indicators: thrust, N2, fuel flow and fuel remaining for both engines.
/// They sit beside the circular N1 and ITT gauges in the engine strip.
/// </summary>
public sealed class EngineTapes : Control
{
    public static readonly StyledProperty<Deck?> DeckProperty =
        AvaloniaProperty.Register<EngineTapes, Deck?>(nameof(Deck));

    public Deck? Deck
    {
        get => GetValue(DeckProperty);
        set => SetValue(DeckProperty, value);
    }

    const int Segments = 14;
    static readonly ImmutableSolidColorBrush Off = Gfx.B(0x1B2024);
    static readonly ImmutableSolidColorBrush Command = Gfx.B(0x31E6FF);

    public EngineTapes() => ClipToBounds = true;

    public override void Render(DrawingContext c)
    {
        var r = new Rect(Bounds.Size);
        c.DrawRectangle(Gfx.Black, null, r);
        var deck = Deck;
        if (deck == null || r.Width < 80 || r.Height < 40) return;
        var s = deck.Sim;
        double gw = r.Width / 4;
        double k = Math.Clamp(Math.Min(gw / 78, r.Height / 92), 0.78, 1.2);

        // Thrust is shown as a fraction of rated thrust, derived from fan speed.
        double thrL = Thrust(s.Eng[0].N1), thrR = Thrust(s.Eng[1].N1);
        Group(c, new Rect(r.X, r.Y, gw, r.Height), "THRUST %", thrL / 100, thrR / 100, Gfx.I(thrL), Gfx.I(thrR), 0.93, 0.98, s.Throttle, k);
        Group(c, new Rect(r.X + gw, r.Y, gw, r.Height), "N2 %", s.Eng[0].N2 / 105, s.Eng[1].N2 / 105, Gfx.F1(s.Eng[0].N2), Gfx.F1(s.Eng[1].N2), 0.93, 0.98, -1, k);
        Group(c, new Rect(r.X + gw * 2, r.Y, gw, r.Height), "FF PPH", s.Eng[0].Ff / 2400, s.Eng[1].Ff / 2400,
            Gfx.I(Math.Round(s.Eng[0].Ff / 10) * 10), Gfx.I(Math.Round(s.Eng[1].Ff / 10) * 10), 2, 2, -1, k);
        Group(c, new Rect(r.X + gw * 3, r.Y, gw, r.Height), "FUEL LB", s.FuelL / 3600, s.FuelR / 3600,
            Gfx.I(Math.Round(s.FuelL / 10) * 10), Gfx.I(Math.Round(s.FuelR / 10) * 10), -0.13, -0.07, -1, k);
        for (int i = 1; i < 4; i++) Gfx.Line(c, Gfx.FaintThin, r.X + gw * i, r.Y + 6, r.X + gw * i, r.Bottom - 6);
    }

    static double Thrust(double n1) => Math.Pow(Math.Clamp((n1 - 20) / 78, 0, 1), 1.55) * 100;

    /// <summary>
    /// amber/red are fractions above which a segment is drawn in the caution or warning colour;
    /// negative values mean the limit is at the low end (fuel remaining).
    /// </summary>
    static void Group(DrawingContext c, Rect g, string title, double left, double right, string lv, string rv,
        double amber, double red, double command, double k)
    {
        Gfx.Text(c, title, g.Center.X, g.Y + 9 * k, 9 * k, Gfx.Dim, 0, true);
        double top = g.Y + 18 * k, bottom = g.Bottom - 17 * k;
        double bw = Math.Min(15 * k, g.Width * 0.2), gap = g.Width * 0.14;
        Bar(c, g.Center.X - gap - bw, top, bw, bottom - top, left, amber, red);
        Bar(c, g.Center.X + gap, top, bw, bottom - top, right, amber, red);
        if (command >= 0)
        {
            double y = bottom - (bottom - top) * Math.Clamp(command, 0, 1);
            Gfx.Fill(c, Command, null, g.Center.X - 4 * k, y, g.Center.X + 4 * k, y, g.Center.X, y + 0.1);
            Gfx.Line(c, Gfx.Cyan15, g.Center.X - gap + 1, y, g.Center.X + gap - 1, y);
        }
        Gfx.Text(c, lv, g.Center.X - gap - bw / 2, g.Bottom - 8 * k, 10.5 * k, Gfx.White, 0, true);
        Gfx.Text(c, rv, g.Center.X + gap + bw / 2, g.Bottom - 8 * k, 10.5 * k, Gfx.White, 0, true);
    }

    static void Bar(DrawingContext c, double x, double top, double w, double h, double value, double amber, double red)
    {
        double sh = h / Segments;
        int lit = (int)Math.Round(Math.Clamp(value, 0, 1) * Segments);
        bool low = amber < 0;
        for (int i = 0; i < Segments; i++)
        {
            double frac = (i + 1.0) / Segments;
            IBrush on = Gfx.Green;
            if (low)
            {
                if (value <= -red) on = Gfx.Red;
                else if (value <= -amber) on = Gfx.Amber;
            }
            else if (frac > red) on = Gfx.Red;
            else if (frac > amber) on = Gfx.Amber;
            c.DrawRectangle(i < lit ? on : Off, null, new Rect(x, top + h - (i + 1) * sh + 1, w, sh - 2));
        }
    }
}
