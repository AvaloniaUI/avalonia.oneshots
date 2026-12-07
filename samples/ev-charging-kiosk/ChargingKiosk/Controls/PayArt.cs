using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ChargingKiosk.Controls;

/// <summary>
/// Payment illustration. Stage 0 invites a tap, stage 1 spins while the hold is authorised,
/// stage 2 celebrates the approval.
/// </summary>
public class PayArt : AnimatedControl
{
    public static readonly StyledProperty<int> StageProperty =
        AvaloniaProperty.Register<PayArt, int>(nameof(Stage));

    private double _approved;
    private double _busy;

    public int Stage
    {
        get => GetValue(StageProperty);
        set => SetValue(StageProperty, value);
    }

    protected override void Step(double dt)
    {
        _approved += ((Stage == 2 ? 1.0 : 0.0) - _approved) * Math.Min(1, dt * 5);
        _busy += ((Stage == 1 ? 1.0 : 0.0) - _busy) * Math.Min(1, dt * 6);
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        var d = Math.Min(w, h);
        if (d < 40)
            return;
        var unit = d / 420.0;
        var centre = new Point(w / 2, h / 2);
        var r = d * 0.36;

        // Reader pad.
        context.DrawEllipse(new ImmutableSolidColorBrush(Palette.UltraColor, 0.08), null, centre, d * 0.48, d * 0.48);
        context.DrawEllipse(Palette.Ultra, null, centre, r, r);

        // Approval floods the pad with green.
        if (_approved > 0.01)
            context.DrawEllipse(Palette.Acid, null, centre, r * _approved, r * _approved);

        // Contactless waves.
        var waveAlpha = 1 - _approved;
        if (waveAlpha > 0.02)
        {
            for (var i = 0; i < 4; i++)
            {
                var beat = Stage == 0 ? 0.35 + 0.65 * Math.Max(0, Math.Sin(Time * 3.2 - i * 0.75)) : 0.45;
                var radius = (26 + i * 26) * unit;
                var arc = new StreamGeometry();
                using (var g = arc.Open())
                {
                    const double span = 0.62;
                    var origin = new Point(centre.X - 46 * unit, centre.Y);
                    g.BeginFigure(new Point(origin.X + Math.Cos(-span) * radius, origin.Y + Math.Sin(-span) * radius), false);
                    g.ArcTo(new Point(origin.X + Math.Cos(span) * radius, origin.Y + Math.Sin(span) * radius),
                        new Size(radius, radius), 0, false, SweepDirection.Clockwise);
                    g.EndFigure(false);
                }

                context.DrawGeometry(null,
                    new Pen(new ImmutableSolidColorBrush(Palette.CreamColor, beat * waveAlpha), 9 * unit, lineCap: PenLineCap.Round), arc);
            }
        }

        // Spinner while the bank is asked.
        if (_busy > 0.02)
        {
            var spin = new StreamGeometry();
            var ring = r + 20 * unit;
            var a0 = Time * 4.2;
            var a1 = a0 + 1.9;
            using (var g = spin.Open())
            {
                g.BeginFigure(new Point(centre.X + Math.Cos(a0) * ring, centre.Y + Math.Sin(a0) * ring), false);
                g.ArcTo(new Point(centre.X + Math.Cos(a1) * ring, centre.Y + Math.Sin(a1) * ring), new Size(ring, ring), 0, false, SweepDirection.Clockwise);
                g.EndFigure(false);
            }

            context.DrawEllipse(null, new Pen(new ImmutableSolidColorBrush(Palette.InkColor, 0.12 * _busy), 8 * unit), centre, ring, ring);
            context.DrawGeometry(null, new Pen(new ImmutableSolidColorBrush(Palette.UltraColor, _busy), 8 * unit, lineCap: PenLineCap.Round), spin);
        }

        // Card hovering towards the reader.
        if (Stage == 0)
        {
            var bob = Math.Sin(Time * 1.7);
            var cardCentre = new Point(centre.X + (150 - 34 * Ease((bob + 1) / 2)) * unit, centre.Y + (96 - 20 * Ease((bob + 1) / 2)) * unit);
            using (context.PushTransform(Matrix.CreateRotation(-0.32) * Matrix.CreateTranslation(cardCentre.X, cardCentre.Y)))
            {
                var card = new Rect(-92 * unit, -58 * unit, 184 * unit, 116 * unit);
                context.DrawRectangle(Palette.Ink, null, card.Translate(new Vector(6 * unit, 8 * unit)), 16 * unit, 16 * unit);
                context.DrawRectangle(Palette.Cream, new Pen(Palette.Ink, 4 * unit), card, 16 * unit, 16 * unit);
                context.DrawRectangle(Palette.Acid, new Pen(Palette.Ink, 3 * unit), new Rect(card.X + 20 * unit, card.Y + 26 * unit, 38 * unit, 28 * unit), 6 * unit, 6 * unit);
                context.DrawRectangle(Palette.Ink, null, new Rect(card.X + 20 * unit, card.Bottom - 30 * unit, 96 * unit, 8 * unit), 4 * unit, 4 * unit);
                context.DrawGeometry(Palette.Ultra, null, ChargeSymbol.Bolt(new Point(card.Right - 34 * unit, card.Y + 38 * unit), 40 * unit));
            }
        }

        // Tick.
        if (_approved > 0.05)
        {
            var size = r * 0.56 * _approved;
            var tick = new StreamGeometry();
            using (var g = tick.Open())
            {
                g.BeginFigure(new Point(centre.X - size * 0.86, centre.Y + size * 0.04), false);
                g.LineTo(new Point(centre.X - size * 0.22, centre.Y + size * 0.66));
                g.LineTo(new Point(centre.X + size * 0.92, centre.Y - size * 0.62));
                g.EndFigure(false);
            }

            context.DrawGeometry(null, new Pen(Palette.Ink, 30 * unit * _approved, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), tick);
        }
    }
}
