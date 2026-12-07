using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ChargingKiosk.Controls;

/// <summary>The completion celebration: a burst of geometric confetti that settles into a slow drift.</summary>
public class Confetti : AnimatedControl
{
    private struct Piece
    {
        public double X, Y, Vx, Vy, Spin, Angle, Size;
        public int Shape;
        public IBrush Brush;
    }

    private readonly Piece[] _pieces = new Piece[120];
    private readonly Random _random = new(11);
    private bool _launched;

    private static readonly IBrush[] Brushes =
    [
        Palette.Ink, Palette.Ultra, Palette.Cream, Palette.Coral, new ImmutableSolidColorBrush(Palette.UltraColor, 0.55)
    ];

    private void Launch()
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        for (var i = 0; i < _pieces.Length; i++)
        {
            var angle = -Math.PI / 2 + (_random.NextDouble() - 0.5) * 2.3;
            var speed = (0.55 + _random.NextDouble() * 0.9) * Math.Max(h, 500);
            _pieces[i] = new Piece
            {
                X = w * (0.35 + _random.NextDouble() * 0.3),
                Y = h + 20,
                Vx = Math.Cos(angle) * speed * 0.8,
                Vy = Math.Sin(angle) * speed * 1.25,
                Spin = (_random.NextDouble() - 0.5) * 9,
                Angle = _random.NextDouble() * 6,
                Size = 7 + _random.NextDouble() * 15,
                Shape = _random.Next(4),
                Brush = Brushes[_random.Next(Brushes.Length)]
            };
        }

        _launched = true;
    }

    protected override void Step(double dt)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 10 || h < 10)
            return;
        if (!_launched)
            Launch();

        var gravity = Math.Max(h, 500) * 0.95;
        for (var i = 0; i < _pieces.Length; i++)
        {
            ref var p = ref _pieces[i];
            p.Vy += gravity * dt;
            // Air drag settles the burst into a gentle fall.
            p.Vx *= 1 - Math.Min(1, dt * 0.9);
            if (p.Vy > 150) p.Vy = 150 + (p.Vy - 150) * (1 - Math.Min(1, dt * 3));
            p.X += p.Vx * dt + Math.Sin(Time * 1.4 + i) * 14 * dt;
            p.Y += p.Vy * dt;
            p.Angle += p.Spin * dt;
            if (p.Y > h + 40 && p.Vy > 0)
            {
                // Recycle a third of the pieces as a slow drift from the top.
                if (i % 3 != 0)
                {
                    p.Y = double.MaxValue / 4;
                    p.Vy = 0;
                    continue;
                }

                p.Y = -30;
                p.X = _random.NextDouble() * w;
                p.Vy = 60 + _random.NextDouble() * 70;
                p.Vx = 0;
            }
        }
    }

    public override void Render(DrawingContext context)
    {
        if (!_launched)
            return;
        var h = Bounds.Height;
        foreach (var p in _pieces)
        {
            if (p.Y > h + 40 || p.Y < -40)
                continue;
            using (context.PushTransform(Matrix.CreateRotation(p.Angle) * Matrix.CreateTranslation(p.X, p.Y)))
            {
                var s = p.Size;
                switch (p.Shape)
                {
                    case 0:
                        context.DrawEllipse(p.Brush, null, default, s * 0.5, s * 0.5);
                        break;
                    case 1:
                        context.DrawRectangle(p.Brush, null, new Rect(-s * 0.5, -s * 0.5, s, s));
                        break;
                    case 2:
                        context.DrawRectangle(p.Brush, null, new Rect(-s * 0.9, -s * 0.2, s * 1.8, s * 0.4), s * 0.2, s * 0.2);
                        break;
                    default:
                        context.DrawGeometry(p.Brush, null, ChargeSymbol.Bolt(default, s * 1.7));
                        break;
                }
            }
        }
    }
}
