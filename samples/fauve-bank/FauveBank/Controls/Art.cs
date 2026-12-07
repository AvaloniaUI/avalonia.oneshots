using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using FauveBank.Models;
using FauveBank.Services;

namespace FauveBank.Controls;

public static class Ink
{
    public static readonly Color Aubergine = Color.Parse("#2B0F3A");
    public static readonly Color Lavender = Color.Parse("#E9E4F7");
    public static readonly Color Paper = Color.Parse("#F6F3FF");
    public static readonly Color Violet = Color.Parse("#6A2BFF");
    public static readonly Color Chartreuse = Color.Parse("#C6F432");
    public static readonly Color Lilac = Color.Parse("#B79CFF");
    public static readonly Color Coral = Color.Parse("#FF6A4D");

    public static IBrush B(Color c) => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(c);
    public static IBrush B(string hex) => B(Color.Parse(hex));
    public static IBrush A(Color c, double alpha) => B(Color.FromArgb((byte)(Math.Clamp(alpha, 0, 1) * 255), c.R, c.G, c.B));

    public static Geometry Poly(bool closed, params Point[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], closed);
        for (var i = 1; i < pts.Length; i++) c.LineTo(pts[i]);
        c.EndFigure(closed);
        return g;
    }

    /// <summary>Pie wedge or ring segment, angles in degrees clockwise from 12 o'clock.</summary>
    public static Geometry Arc(Point center, double radius, double startDeg, double sweepDeg, bool wedge)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        sweepDeg = Math.Clamp(sweepDeg, -359.9, 359.9);
        Point At(double deg)
        {
            var r = (deg - 90) * Math.PI / 180;
            return new Point(center.X + radius * Math.Cos(r), center.Y + radius * Math.Sin(r));
        }
        if (wedge)
        {
            c.BeginFigure(center, true);
            c.LineTo(At(startDeg));
        }
        else
        {
            c.BeginFigure(At(startDeg), false);
        }
        c.ArcTo(At(startDeg + sweepDeg), new Size(radius, radius), 0, Math.Abs(sweepDeg) > 180,
            sweepDeg >= 0 ? SweepDirection.Clockwise : SweepDirection.CounterClockwise);
        c.EndFigure(wedge);
        return g;
    }
}

/// <summary>The abstract composition printed on each account and payment card.</summary>
public class CardArt : Control
{
    public static readonly StyledProperty<int> StyleIndexProperty = AvaloniaProperty.Register<CardArt, int>(nameof(StyleIndex));
    public static readonly StyledProperty<double> FrostProperty = AvaloniaProperty.Register<CardArt, double>(nameof(Frost));
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<CardArt, double>(nameof(Radius), 10);

    static CardArt() => AffectsRender<CardArt>(StyleIndexProperty, FrostProperty, RadiusProperty);

    public int StyleIndex { get => GetValue(StyleIndexProperty); set => SetValue(StyleIndexProperty, value); }
    public double Frost { get => GetValue(FrostProperty); set => SetValue(FrostProperty, value); }
    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var rect = new Rect(0, 0, w, h);
        using var clip = ctx.PushClip(new RoundedRect(rect, Radius));

        switch (StyleIndex)
        {
            case 0: // Everyday · violet field, chartreuse disc
                ctx.FillRectangle(Ink.B(Ink.Violet), rect);
                ctx.DrawEllipse(Ink.B(Ink.Chartreuse), null, new Point(w * 0.86, h * 0.92), h * 0.62, h * 0.62);
                ctx.DrawGeometry(Ink.B(Ink.Aubergine), null, Ink.Arc(new Point(0, 0), h * 0.5, 90, 90, true));
                ctx.DrawLine(new Pen(Ink.B(Ink.Lavender), 1), new Point(w * 0.3, h), new Point(w * 0.72, 0));
                break;
            case 1: // Household · coral field, aubergine bars
                ctx.FillRectangle(Ink.B(Ink.Coral), rect);
                for (var i = 0; i < 6; i++)
                    ctx.FillRectangle(Ink.B(Ink.Aubergine), new Rect(w * 0.6 + i * w * 0.07, 0, w * 0.032, h * (0.35 + i * 0.11)));
                ctx.DrawGeometry(Ink.B(Ink.Lavender), null, Ink.Arc(new Point(w * 0.26, h), h * 0.44, 270, 180, true));
                break;
            case 2: // Reserve · chartreuse field, concentric rings
                ctx.FillRectangle(Ink.B(Ink.Chartreuse), rect);
                ctx.DrawEllipse(Ink.B(Ink.Aubergine), null, new Point(w * 0.08, h * 0.2), h * 0.52, h * 0.52);
                for (var i = 0; i < 4; i++)
                    ctx.DrawEllipse(null, new Pen(Ink.B(Ink.Aubergine), 1.4), new Point(w * 0.82, h * 0.74), h * (0.14 + i * 0.1), h * (0.14 + i * 0.1));
                ctx.FillRectangle(Ink.B(Ink.Violet), new Rect(w * 0.82 - h * 0.07, h * 0.74 - h * 0.07, h * 0.14, h * 0.14));
                break;
            case 3: // Horizon · lilac sky, rising sun
                ctx.FillRectangle(Ink.B(Ink.Lilac), rect);
                ctx.DrawGeometry(Ink.B(Ink.Chartreuse), null, Ink.Arc(new Point(w * 0.68, h * 0.66), h * 0.36, 270, 180, true));
                ctx.FillRectangle(Ink.B(Ink.Aubergine), new Rect(0, h * 0.66, w, h * 0.34));
                for (var i = 0; i < 3; i++)
                    ctx.DrawLine(new Pen(Ink.B(Ink.Lilac), 1), new Point(0, h * (0.76 + i * 0.08)), new Point(w, h * (0.76 + i * 0.08)));
                break;
            case 4: // Credit · aubergine field, violet wedge
                ctx.FillRectangle(Ink.B(Ink.Aubergine), rect);
                ctx.DrawGeometry(Ink.B(Ink.Violet), null, Ink.Poly(true, new Point(w * 0.42, h), new Point(w, h * 0.12), new Point(w, h)));
                ctx.DrawEllipse(null, new Pen(Ink.B(Ink.Chartreuse), 2), new Point(w * 0.74, h * 0.34), h * 0.2, h * 0.2);
                for (var x = 0; x < 5; x++)
                for (var y = 0; y < 3; y++)
                    ctx.DrawEllipse(Ink.A(Ink.Lavender, 0.55), null, new Point(w * 0.08 + x * h * 0.09, h * 0.7 + y * h * 0.09), 1.6, 1.6);
                break;
            default: // Virtual · paper field, pixel grid
                ctx.FillRectangle(Ink.B(Ink.Paper), rect);
                for (var x = 0; x < 9; x++)
                for (var y = 0; y < 5; y++)
                {
                    if ((x * 7 + y * 3) % 4 == 0) continue;
                    var c = (x + y) % 5 == 0 ? Ink.Chartreuse : (x * y) % 3 == 0 ? Ink.Violet : Ink.Lilac;
                    ctx.FillRectangle(Ink.B(c), new Rect(w * 0.44 + x * h * 0.125, h * 0.2 + y * h * 0.125, h * 0.095, h * 0.095));
                }
                ctx.DrawRectangle(null, new Pen(Ink.B(Ink.Aubergine), 1.2, new DashStyle(new double[] { 4, 4 }, 0)), rect.Deflate(0.6), (float)Radius, (float)Radius);
                break;
        }

        if (Frost > 0.001)
        {
            ctx.FillRectangle(Ink.A(Ink.Lavender, 0.78 * Frost), rect);
            var pen = new Pen(Ink.A(Ink.Aubergine, 0.22 * Frost), 1);
            for (var x = -h; x < w; x += 12) ctx.DrawLine(pen, new Point(x, h), new Point(x + h, 0));
        }
    }
}

/// <summary>A generated logo tile for merchants, people and accounts.</summary>
public class MerchantLogo : Control
{
    public static readonly StyledProperty<string?> KeyProperty = AvaloniaProperty.Register<MerchantLogo, string?>(nameof(Key));
    public static Ledger? Directory { get; set; }

    static MerchantLogo() => AffectsRender<MerchantLogo>(KeyProperty);

    public string? Key { get => GetValue(KeyProperty); set => SetValue(KeyProperty, value); }

    public override void Render(DrawingContext ctx)
    {
        var s = Math.Min(Bounds.Width, Bounds.Height);
        if (s <= 0) return;
        var rect = new Rect(0, 0, s, s);
        var key = Key ?? "";
        using var clip = ctx.PushClip(new RoundedRect(rect, 3));

        if (key.StartsWith("rcp:", StringComparison.Ordinal) && Directory?.Recipient(key[4..]) is { } r)
        {
            ctx.FillRectangle(Ink.B(r.Tint), rect);
            DrawInitials(ctx, r.Initials, s, Ink.B(Ink.Paper));
            return;
        }

        if (key.StartsWith("acct:", StringComparison.Ordinal) && Directory is not null && Directory.IsAccount(key[5..]))
        {
            var a = Directory.Account(key[5..]);
            ctx.FillRectangle(Ink.B(Ink.Paper), rect);
            ctx.DrawRectangle(null, new Pen(Ink.B(Ink.Aubergine), 1), rect.Deflate(0.5), 3, 3);
            ctx.DrawEllipse(Ink.B(a.Accent), null, new Point(s * 0.36, s * 0.5), s * 0.2, s * 0.2);
            ctx.DrawEllipse(null, new Pen(Ink.B(Ink.Aubergine), 1.2), new Point(s * 0.62, s * 0.5), s * 0.2, s * 0.2);
            return;
        }

        var m = Directory?.Merchant(key);
        var ca = Ink.B(m?.ColorA ?? "#8F84A6");
        var cb = Ink.B(m?.ColorB ?? "#F6F3FF");
        ctx.FillRectangle(ca, rect);
        var c = new Point(s / 2, s / 2);
        switch (m?.Mark ?? 0)
        {
            case 0: ctx.DrawEllipse(cb, null, c, s * 0.24, s * 0.24); break;
            case 1:
                ctx.FillRectangle(cb, new Rect(s * 0.22, s * 0.3, s * 0.56, s * 0.13));
                ctx.FillRectangle(cb, new Rect(s * 0.22, s * 0.57, s * 0.36, s * 0.13));
                break;
            case 2: ctx.DrawGeometry(cb, null, Ink.Arc(new Point(s * 0.22, s * 0.78), s * 0.56, 0, 90, true)); break;
            case 3: ctx.DrawGeometry(cb, null, Ink.Poly(true, new Point(s * 0.5, s * 0.2), new Point(s * 0.8, s * 0.5), new Point(s * 0.5, s * 0.8), new Point(s * 0.2, s * 0.5))); break;
            case 4: ctx.DrawGeometry(cb, null, Ink.Arc(new Point(s * 0.5, s * 0.62), s * 0.3, 270, 180, true)); break;
            case 5: ctx.DrawGeometry(cb, null, Ink.Poly(true, new Point(s * 0.5, s * 0.22), new Point(s * 0.8, s * 0.76), new Point(s * 0.2, s * 0.76))); break;
            case 6: ctx.DrawEllipse(null, new Pen(cb, s * 0.1), c, s * 0.23, s * 0.23); break;
            default:
                ctx.DrawEllipse(cb, null, new Point(s * 0.38, s * 0.5), s * 0.17, s * 0.17);
                ctx.DrawEllipse(null, new Pen(cb, Math.Max(1, s * 0.05)), new Point(s * 0.62, s * 0.5), s * 0.17, s * 0.17);
                break;
        }
    }

    private static void DrawInitials(DrawingContext ctx, string text, double s, IBrush brush)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), s * 0.36, brush);
        ctx.DrawText(ft, new Point((s - ft.Width) / 2, (s - ft.Height) / 2));
    }
}

/// <summary>A small pictogram per spending category.</summary>
public class CategoryGlyph : Control
{
    public static readonly StyledProperty<string?> CategoryIdProperty = AvaloniaProperty.Register<CategoryGlyph, string?>(nameof(CategoryId));
    public static readonly StyledProperty<IBrush?> InkBrushProperty = AvaloniaProperty.Register<CategoryGlyph, IBrush?>(nameof(InkBrush));

    static CategoryGlyph() => AffectsRender<CategoryGlyph>(CategoryIdProperty, InkBrushProperty);

    public string? CategoryId { get => GetValue(CategoryIdProperty); set => SetValue(CategoryIdProperty, value); }
    public IBrush? InkBrush { get => GetValue(InkBrushProperty); set => SetValue(InkBrushProperty, value); }

    public override void Render(DrawingContext ctx)
    {
        var s = Math.Min(Bounds.Width, Bounds.Height);
        if (s <= 0) return;
        var fill = InkBrush ?? Ink.B(Categories.Get(CategoryId ?? "").Color);
        var pen = new Pen(fill, Math.Max(1.4, s * 0.09), lineCap: PenLineCap.Round);
        Point P(double x, double y) => new(x * s, y * s);

        switch (CategoryId)
        {
            case "groceries":
                ctx.DrawGeometry(fill, null, Ink.Poly(true, P(0.14, 0.46), P(0.86, 0.46), P(0.74, 0.86), P(0.26, 0.86)));
                ctx.DrawGeometry(null, pen, Ink.Arc(P(0.5, 0.46), s * 0.24, 270, 180, false));
                break;
            case "dining":
                ctx.DrawEllipse(null, pen, P(0.42, 0.52), s * 0.26, s * 0.26);
                ctx.DrawLine(pen, P(0.86, 0.18), P(0.86, 0.86));
                break;
            case "home":
                ctx.DrawGeometry(fill, null, Ink.Poly(true, P(0.5, 0.14), P(0.88, 0.46), P(0.76, 0.46), P(0.76, 0.86), P(0.24, 0.86), P(0.24, 0.46), P(0.12, 0.46)));
                break;
            case "travel":
                ctx.DrawGeometry(fill, null, Ink.Poly(true, P(0.1, 0.5), P(0.9, 0.14), P(0.62, 0.88), P(0.48, 0.58)));
                break;
            case "shopping":
                ctx.FillRectangle(fill, new Rect(P(0.2, 0.4), P(0.8, 0.88)));
                ctx.DrawGeometry(null, pen, Ink.Arc(P(0.5, 0.4), s * 0.16, 270, 180, false));
                break;
            case "transport":
                ctx.DrawEllipse(null, pen, P(0.25, 0.66), s * 0.15, s * 0.15);
                ctx.DrawEllipse(null, pen, P(0.75, 0.66), s * 0.15, s * 0.15);
                ctx.DrawGeometry(null, pen, Ink.Poly(false, P(0.25, 0.66), P(0.44, 0.3), P(0.75, 0.66)));
                break;
            case "subscriptions":
                ctx.DrawGeometry(null, pen, Ink.Arc(P(0.5, 0.5), s * 0.32, 30, 290, false));
                ctx.DrawEllipse(fill, null, P(0.5, 0.5), s * 0.1, s * 0.1);
                break;
            case "health":
                ctx.FillRectangle(fill, new Rect(P(0.4, 0.14), P(0.6, 0.86)));
                ctx.FillRectangle(fill, new Rect(P(0.14, 0.4), P(0.86, 0.6)));
                break;
            case "entertainment":
                ctx.DrawGeometry(fill, null, Ink.Poly(true, P(0.5, 0.08), P(0.62, 0.38), P(0.92, 0.5), P(0.62, 0.62), P(0.5, 0.92), P(0.38, 0.62), P(0.08, 0.5), P(0.38, 0.38)));
                break;
            case "payments":
                ctx.DrawEllipse(fill, null, P(0.36, 0.5), s * 0.22, s * 0.22);
                ctx.DrawEllipse(null, pen, P(0.64, 0.5), s * 0.22, s * 0.22);
                break;
            case "income":
                ctx.DrawGeometry(fill, null, Ink.Poly(true, P(0.2, 0.3), P(0.8, 0.3), P(0.5, 0.68)));
                ctx.FillRectangle(fill, new Rect(P(0.16, 0.76), P(0.84, 0.86)));
                break;
            default:
                ctx.DrawGeometry(fill, null, Ink.Poly(true, P(0.12, 0.34), P(0.52, 0.12), P(0.52, 0.56)));
                ctx.DrawGeometry(fill, null, Ink.Poly(true, P(0.88, 0.66), P(0.48, 0.88), P(0.48, 0.44)));
                break;
        }
    }
}

/// <summary>Stripes derived from a string, used on the digital receipt.</summary>
public class Barcode : Control
{
    public static readonly StyledProperty<string?> CodeProperty = AvaloniaProperty.Register<Barcode, string?>(nameof(Code));

    static Barcode() => AffectsRender<Barcode>(CodeProperty);

    public string? Code { get => GetValue(CodeProperty); set => SetValue(CodeProperty, value); }

    public override void Render(DrawingContext ctx)
    {
        var code = Code ?? "";
        var brush = Ink.B(Ink.Aubergine);
        uint h = 2166136261;
        foreach (var ch in code) h = (h ^ ch) * 16777619;
        double x = 0;
        var i = 0;
        while (x < Bounds.Width)
        {
            h ^= h << 13; h ^= h >> 17; h ^= h << 5;
            var w = 1 + (h % 3);
            if (i++ % 2 == 0) ctx.FillRectangle(brush, new Rect(x, 0, Math.Min(w, Bounds.Width - x), Bounds.Height));
            x += w + (i % 2 == 0 ? 1 : 0);
        }
    }
}
