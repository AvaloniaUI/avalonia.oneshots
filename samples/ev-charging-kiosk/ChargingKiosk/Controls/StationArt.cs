using System;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChargingKiosk.ViewModels;

namespace ChargingKiosk.Controls;

/// <summary>
/// The charging station, drawn front-on: a pillar with a screen and two cabled connectors.
/// Each connector shows its own status: green breathes, in-use turns, out-of-service is struck through.
/// </summary>
public class StationArt : AnimatedControl
{
    public static readonly StyledProperty<BayStatus> StatusAProperty =
        AvaloniaProperty.Register<StationArt, BayStatus>(nameof(StatusA));

    public static readonly StyledProperty<BayStatus> StatusBProperty =
        AvaloniaProperty.Register<StationArt, BayStatus>(nameof(StatusB));

    public static readonly StyledProperty<bool> IsASelectedProperty =
        AvaloniaProperty.Register<StationArt, bool>(nameof(IsASelected));

    public static readonly StyledProperty<bool> IsBSelectedProperty =
        AvaloniaProperty.Register<StationArt, bool>(nameof(IsBSelected));

    private double _selA, _selB;

    public BayStatus StatusA
    {
        get => GetValue(StatusAProperty);
        set => SetValue(StatusAProperty, value);
    }

    public BayStatus StatusB
    {
        get => GetValue(StatusBProperty);
        set => SetValue(StatusBProperty, value);
    }

    public bool IsASelected
    {
        get => GetValue(IsASelectedProperty);
        set => SetValue(IsASelectedProperty, value);
    }

    public bool IsBSelected
    {
        get => GetValue(IsBSelectedProperty);
        set => SetValue(IsBSelectedProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var w = double.IsInfinity(availableSize.Width) ? 520 : Math.Min(availableSize.Width, 640);
        var h = w * 0.62;
        if (!double.IsInfinity(availableSize.Height))
            h = Math.Min(h, availableSize.Height);
        return new Size(w, Math.Max(h, 150));
    }

    protected override void Step(double dt)
    {
        _selA += ((IsASelected ? 1 : 0) - _selA) * Math.Min(1, dt * 9);
        _selB += ((IsBSelected ? 1 : 0) - _selB) * Math.Min(1, dt * 9);
    }

    private static ImmutableSolidColorBrush A(Color c, double o = 1) => new(c, o);

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 80 || h < 80)
            return;

        var cream = Palette.CreamColor;
        var u = Math.Min(w / 520, h / 320);
        var cx = w / 2;
        var ground = h - 10 * u;

        // Ground shadow and plinth.
        ctx.DrawEllipse(A(Palette.InkColor, 0.35), null, new Point(cx, ground), 150 * u, 9 * u);
        var pw = 104 * u;
        var ph = h - 34 * u;
        var pillar = new Rect(cx - pw / 2, ground - ph, pw, ph);
        ctx.DrawRectangle(A(Palette.InkColor), null, new Rect(cx - pw * 0.66, ground - 14 * u, pw * 1.32, 14 * u), 5 * u, 5 * u);

        // Pillar body with a light spine.
        ctx.DrawRectangle(A(cream), null, pillar, 22 * u, 22 * u);
        var inset = pillar.Deflate(7 * u);
        ctx.DrawRectangle(A(Palette.DeepColor), null, inset, 16 * u, 16 * u);

        // Light bar breathing across the top.
        var glow = 0.65 + 0.35 * Math.Sin(Time * 1.7);
        ctx.DrawRectangle(A(Palette.AcidColor, glow), null,
            new Rect(inset.X + 12 * u, inset.Y + 12 * u, inset.Width - 24 * u, 7 * u), 3.5 * u, 3.5 * u);

        // Screen with the bolt mark.
        var screen = new Rect(inset.X + 12 * u, inset.Y + 30 * u, inset.Width - 24 * u, inset.Height * 0.36);
        ctx.DrawRectangle(A(Palette.UltraColor), null, screen, 8 * u, 8 * u);
        ctx.DrawGeometry(A(Palette.AcidColor), null, ChargeSymbol.Bolt(screen.Center, screen.Width * 0.62));

        // Tap pad and vents.
        var padY = screen.Bottom + 20 * u;
        ctx.DrawEllipse(null, new Pen(A(cream, 0.9), 2.4 * u), new Point(cx, padY + 9 * u), 11 * u, 11 * u);
        ctx.DrawEllipse(A(cream, 0.9), null, new Point(cx, padY + 9 * u), 3.4 * u, 3.4 * u);
        for (var i = 0; i < 3; i++)
        {
            var y = inset.Bottom - 20 * u - i * 8 * u;
            ctx.DrawLine(new Pen(A(cream, 0.4), 2.2 * u, lineCap: PenLineCap.Round),
                new Point(inset.X + 18 * u, y), new Point(inset.Right - 18 * u, y));
        }

        var r = Math.Min(54 * u, w * 0.13);
        var headY = Math.Max(r + 14 * u, h * 0.40);
        DrawConnector(ctx, u, pillar, new Point(Math.Max(r + 12 * u, cx - 190 * u), headY), r, "A", StatusA, _selA, -1);
        DrawConnector(ctx, u, pillar, new Point(Math.Min(w - r - 12 * u, cx + 190 * u), headY), r, "B", StatusB, _selB, 1);
    }

    private void DrawConnector(DrawingContext ctx, double u, Rect pillar, Point head, double r, string letter,
        BayStatus status, double selected, int side)
    {
        var cream = Palette.CreamColor;
        var tone = status switch
        {
            BayStatus.Available => Palette.AcidColor,
            BayStatus.Occupied => cream,
            _ => Palette.CoralColor
        };

        // Cable sagging from the pillar's flank to the connector.
        var from = new Point(side < 0 ? pillar.X + 4 * u : pillar.Right - 4 * u, pillar.Bottom - pillar.Height * 0.30);
        var to = new Point(head.X, head.Y + r * 0.96);
        var sag = pillar.Bottom - 6 * u;
        var c1 = new Point(from.X + side * 46 * u, sag + 30 * u);
        var c2 = new Point(to.X - side * 6 * u, sag + 26 * u);
        var cable = new StreamGeometry();
        using (var g = cable.Open())
        {
            g.BeginFigure(from, false);
            g.CubicBezierTo(c1, c2, to);
            g.EndFigure(false);
        }

        ctx.DrawGeometry(null, new Pen(A(Palette.InkColor), 9 * u, lineCap: PenLineCap.Round), cable);
        ctx.DrawGeometry(null, new Pen(A(cream, status == BayStatus.Unavailable ? 0.35 : 0.9), 4 * u, lineCap: PenLineCap.Round), cable);

        // Energy running down a cable that is in use.
        if (status == BayStatus.Occupied)
        {
            for (var i = 0; i < 4; i++)
            {
                var t = (Time * 0.45 + i / 4.0) % 1.0;
                var p = Bezier(from, c1, c2, to, t);
                ctx.DrawEllipse(A(Palette.AcidColor, 0.95), null, p, 3.4 * u, 3.4 * u);
            }
        }

        // Selection halo.
        if (selected > 0.01)
        {
            var hr = r + (10 + 3 * Math.Sin(Time * 3)) * u * selected;
            ctx.DrawEllipse(null, new Pen(A(cream, selected), 3.2 * u), head, hr, hr);
        }

        switch (status)
        {
            case BayStatus.Available:
            {
                for (var i = 0; i < 2; i++)
                {
                    var t = (Time * 0.5 + i * 0.5) % 1.0;
                    var pr = r * (1 + 0.42 * Ease(t));
                    ctx.DrawEllipse(null, new Pen(A(tone, 0.6 * (1 - t)), 3 * u), head, pr, pr);
                }

                ctx.DrawEllipse(A(tone), null, head, r, r);
                break;
            }
            case BayStatus.Occupied:
            {
                ctx.DrawEllipse(A(Palette.DeepColor), new Pen(A(cream, 0.35), 3 * u), head, r, r);
                var dash = new DashStyle(new double[] { 5, 4 }, Time * 5);
                ctx.DrawEllipse(null, new Pen(A(cream), 3.4 * u, dash, PenLineCap.Round), head, r - 7 * u, r - 7 * u);
                break;
            }
            default:
            {
                ctx.DrawEllipse(A(Palette.DeepColor), new Pen(A(tone), 3.4 * u), head, r, r);
                var k = r * 0.72;
                ctx.DrawLine(new Pen(A(tone), 3.4 * u, lineCap: PenLineCap.Round),
                    new Point(head.X - k, head.Y + k), new Point(head.X + k, head.Y - k));
                break;
            }
        }

        // Connector letter.
        var ink = status == BayStatus.Available ? Palette.InkColor : tone;
        var text = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Palette.Inter, FontStyle.Normal, FontWeight.Bold), r * 1.05, A(ink));
        var geometry = text.BuildGeometry(new Point(head.X - text.Width / 2, head.Y - text.Height / 2));
        if (geometry is not null)
            ctx.DrawGeometry(A(ink), new Pen(A(ink), r * 0.045, lineJoin: PenLineJoin.Round), geometry);

        // Pins of the plug under the letter ring.
        var plug = new Rect(to.X - 9 * u, to.Y - 3 * u, 18 * u, 12 * u);
        ctx.DrawRectangle(A(Palette.InkColor), null, plug, 3 * u, 3 * u);
    }

    private static Point Bezier(Point p0, Point p1, Point p2, Point p3, double t)
    {
        var m = 1 - t;
        var x = m * m * m * p0.X + 3 * m * m * t * p1.X + 3 * m * t * t * p2.X + t * t * t * p3.X;
        var y = m * m * m * p0.Y + 3 * m * m * t * p1.Y + 3 * m * t * t * p2.Y + t * t * t * p3.Y;
        return new Point(x, y);
    }
}
