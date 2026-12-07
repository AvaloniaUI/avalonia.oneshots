using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace DeliPos.Controls;

/// <summary>A stroked 24×24 line icon that takes its colour from the inherited text foreground.</summary>
public class Icon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<Icon, Geometry?>(nameof(Data));
    public static readonly StyledProperty<double> StrokeProperty =
        AvaloniaProperty.Register<Icon, double>(nameof(Stroke), 1.7);

    static Icon()
    {
        AffectsRender<Icon>(DataProperty, StrokeProperty, TextElement.ForegroundProperty);
        WidthProperty.OverrideDefaultValue<Icon>(20);
        HeightProperty.OverrideDefaultValue<Icon>(20);
    }

    public Geometry? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public double Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    public override void Render(DrawingContext context)
    {
        if (Data is null) return;
        var s = Math.Min(Bounds.Width, Bounds.Height) / 24.0;
        if (s <= 0) return;
        var brush = TextElement.GetForeground(this) ?? Brushes.Black;
        var pen = new Pen(brush, Stroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(s, s) *
                                     Matrix.CreateTranslation((Bounds.Width - 24 * s) / 2, (Bounds.Height - 24 * s) / 2)))
        {
            context.DrawGeometry(null, pen, Data);
        }
    }
}

/// <summary>The row of dots that joins an item to its price on a printed receipt.</summary>
public class DotLeader : Control
{
    public static readonly StyledProperty<IBrush?> BrushProperty =
        AvaloniaProperty.Register<DotLeader, IBrush?>(nameof(Brush));

    static DotLeader()
    {
        AffectsRender<DotLeader>(BrushProperty);
    }

    public IBrush? Brush { get => GetValue(BrushProperty); set => SetValue(BrushProperty, value); }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        if (w < 8) return;
        var brush = Brush ?? TextElement.GetForeground(this) ?? Brushes.Gray;
        var y = Math.Round(Bounds.Height - 5) + 0.5;
        for (double x = 4; x < w - 3; x += 5)
            context.DrawEllipse(brush, null, new Point(x, y), 0.8, 0.8);
    }
}

/// <summary>The pinked edge of a till roll.</summary>
public class TornEdge : Control
{
    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<TornEdge, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<bool> FlipProperty =
        AvaloniaProperty.Register<TornEdge, bool>(nameof(Flip));

    static TornEdge()
    {
        AffectsRender<TornEdge>(FillProperty, FlipProperty);
        HeightProperty.OverrideDefaultValue<TornEdge>(7);
    }

    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    /// <summary>False: teeth point up (top edge). True: teeth point down (bottom edge).</summary>
    public bool Flip { get => GetValue(FlipProperty); set => SetValue(FlipProperty, value); }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0 || Fill is null) return;
        const double tooth = 9;
        var n = Math.Max(1, (int)Math.Round(w / tooth));
        var step = w / n;
        var flat = Flip ? 0 : h;
        var tip = Flip ? h : 0;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, flat), true);
            for (var i = 0; i < n; i++)
            {
                c.LineTo(new Point(i * step + step / 2, tip));
                c.LineTo(new Point((i + 1) * step, flat));
            }
            c.EndFigure(true);
        }
        context.DrawGeometry(Fill, null, g);
    }
}
