using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ProcessStudio.Rendering;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Controls;

/// <summary>Draws the illustration for a library entry: a small cutaway, a process line or a transmitter bubble.</summary>
public sealed class EquipmentIcon : Control
{
    public static readonly StyledProperty<LibraryItem?> ItemProperty =
        AvaloniaProperty.Register<EquipmentIcon, LibraryItem?>(nameof(Item));

    static EquipmentIcon()
    {
        AffectsRender<EquipmentIcon>(ItemProperty);
    }

    public LibraryItem? Item
    {
        get => GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    public override void Render(DrawingContext ctx)
    {
        var item = Item;
        var b = new Rect(Bounds.Size).Deflate(2);
        if (item == null || b.Width < 4) return;
        switch (item.Kind)
        {
            case LibraryKind.Equipment:
                Painter.DrawIcon(ctx, item.Equipment, b);
                break;
            case LibraryKind.Pipe:
            {
                var y = b.Center.Y;
                var x0 = b.X + 4;
                var x1 = b.Right - 6;
                var mid = b.X + b.Width * 0.55;
                var top = b.Y + b.Height * 0.25;
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(x0, y + b.Height * 0.2), false);
                    c.LineTo(new Point(mid, y + b.Height * 0.2));
                    c.LineTo(new Point(mid, top));
                    c.LineTo(new Point(x1, top));
                    c.EndFigure(false);
                }
                ctx.DrawGeometry(null, Bp.P(Bp.Ink, 7, 0.9), g);
                ctx.DrawGeometry(null, Bp.P(Bp.Paper, 4.6), g);
                ctx.DrawGeometry(null, Bp.P(Bp.Turquoise, 3.2), g);
                ctx.DrawGeometry(null, new Pen(Bp.Brush(Colors.White, 0.6), 1.2, new DashStyle(new double[] { 2, 3 }, 0)), g);
                var flange = Bp.P(Bp.Ink, 1.4);
                ctx.DrawLine(flange, new Point(x0 + 8, y + b.Height * 0.2 - 6), new Point(x0 + 8, y + b.Height * 0.2 + 6));
                ctx.DrawLine(flange, new Point(x1 - 10, top - 6), new Point(x1 - 10, top + 6));
                var arrow = new StreamGeometry();
                using (var c = arrow.Open())
                {
                    c.BeginFigure(new Point(x1 + 3, top), true);
                    c.LineTo(new Point(x1 - 5, top - 5));
                    c.LineTo(new Point(x1 - 5, top + 5));
                    c.EndFigure(true);
                }
                ctx.DrawGeometry(Bp.Brush(Bp.Ink), null, arrow);
                break;
            }
            default:
            {
                var r = Math.Min(b.Width, b.Height) * 0.3;
                var c = new Point(b.X + b.Width * 0.42, b.Center.Y);
                var tap = new Point(b.Right - 4, b.Center.Y + r * 1.1);
                ctx.DrawLine(Bp.P(Bp.Violet, 1.2, 0.9, PenLineCap.Flat, 2), c + new Vector(r * 0.7, r * 0.7), tap);
                ctx.DrawRectangle(Bp.Brush(Bp.Violet), null, new Rect(tap.X - 2, tap.Y - 2, 4, 4));
                ctx.DrawEllipse(Bp.Brush(Bp.Paper), Bp.P(Bp.Ink, 1.4), c, r, r);
                ctx.DrawLine(Bp.P(Bp.Ink, 1, 0.8), c + new Vector(-r, 0), c + new Vector(r, 0));
                var code = Bp.Text(item.Code, Math.Max(8, r * 0.62), Bp.Ink, FontKind.SansSemi);
                ctx.DrawText(code, new Point(c.X - code.Width / 2, c.Y - code.Height - 1));
                var num = Bp.Text("6xx", Math.Max(7, r * 0.5), Bp.WithAlpha(Bp.Ink, 0.8), FontKind.Mono);
                ctx.DrawText(num, new Point(c.X - num.Width / 2, c.Y + 1));
                break;
            }
        }
    }
}
