using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ProcessStudio.Rendering;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Controls;

/// <summary>
/// Adjustable colour legend for the thermal view. The bar spans a fixed domain; the two handles set the range the
/// palette is stretched over, so dragging them re-colours the whole field.
/// </summary>
public sealed class ThermalLegend : Control
{
    private const double DomainMin = -10;
    private const double DomainMax = 130;
    private const double Pad = 14;
    private int _dragHandle = -1;
    private double _grabOffset;

    public MainViewModel? Vm { get; set; }

    public ThermalLegend()
    {
        Height = 50;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    private double X(double t) => Pad + (t - DomainMin) / (DomainMax - DomainMin) * (Bounds.Width - 2 * Pad);

    private double T(double x) => DomainMin + (x - Pad) / Math.Max(1, Bounds.Width - 2 * Pad) * (DomainMax - DomainMin);

    public override void Render(DrawingContext ctx)
    {
        var vm = Vm;
        if (vm == null || Bounds.Width < 60) return;
        var scale = vm.Thermal;
        var bar = new Rect(Pad, 16, Bounds.Width - 2 * Pad, 12);

        // Colour bar: flat ends outside the range, the palette stretched between the handles.
        var x0 = X(scale.Min);
        var x1 = X(scale.Max);
        var stops = new GradientStops();
        var span = Math.Max(1, x1 - x0);
        stops.Add(new GradientStop(scale.Color(scale.Min), 0));
        for (var i = 0; i <= 16; i++)
        {
            var t = scale.Min + (scale.Max - scale.Min) * i / 16.0;
            var off = (x0 + span * i / 16.0 - bar.X) / bar.Width;
            stops.Add(new GradientStop(scale.Color(t), Math.Clamp(off, 0, 1)));
        }
        stops.Add(new GradientStop(scale.Color(scale.Max), 1));
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = stops,
        };
        ctx.DrawRectangle(brush, Bp.P(Bp.Ink, 1, 0.7), bar);
        // Hatch the parts outside the range so it reads as clamped.
        using (ctx.PushClip(bar))
        {
            var hatch = Bp.P(Bp.PaperDeep, 1, 0.55);
            for (var x = bar.X - bar.Height; x < bar.Right; x += 5)
            {
                if (x + bar.Height < x0 || x > x1) ctx.DrawLine(hatch, new Point(x, bar.Bottom), new Point(x + bar.Height, bar.Y));
            }
        }

        // Graduations every 10 °C, labels every 20 °C.
        var tick = Bp.P(Bp.Ink, 1, 0.6);
        for (var t = DomainMin; t <= DomainMax + 0.01; t += 10)
        {
            var x = Math.Round(X(t)) + 0.5;
            var major = Math.Abs(t % 20) < 0.01;
            ctx.DrawLine(tick, new Point(x, bar.Bottom), new Point(x, bar.Bottom + (major ? 5 : 3)));
            if (major)
            {
                var l = Bp.Text($"{t:0}", 8, Bp.WithAlpha(Bp.Ink, 0.75));
                ctx.DrawText(l, new Point(x - l.Width / 2, bar.Bottom + 6));
            }
        }

        // Handles: pointed markers with their values.
        DrawHandle(ctx, x0, bar, $"{scale.Min:0}°", _dragHandle == 0);
        DrawHandle(ctx, x1, bar, $"{scale.Max:0}°", _dragHandle == 1);
    }

    private static void DrawHandle(DrawingContext ctx, double x, Rect bar, string text, bool active)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, bar.Y + 2), true);
            c.LineTo(new Point(x - 6, bar.Y - 7));
            c.LineTo(new Point(x + 6, bar.Y - 7));
            c.EndFigure(true);
        }
        ctx.DrawGeometry(Bp.Brush(active ? Bp.Turquoise : Bp.Ink), Bp.P(Bp.PaperDeep, 1), g);
        ctx.DrawLine(Bp.P(Bp.Ink, 1.4), new Point(x, bar.Y), new Point(x, bar.Bottom));
        var t = Bp.Text(text, 8.5, active ? Bp.Turquoise : Bp.Ink, FontKind.MonoMedium);
        ctx.DrawText(t, new Point(x - t.Width / 2, bar.Y - 9 - t.Height));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Vm == null) return;
        var x = e.GetPosition(this).X;
        var d0 = Math.Abs(x - X(Vm.Thermal.Min));
        var d1 = Math.Abs(x - X(Vm.Thermal.Max));
        _dragHandle = d0 <= d1 ? 0 : 1;
        _grabOffset = x - X(_dragHandle == 0 ? Vm.Thermal.Min : Vm.Thermal.Max);
        if (Math.Abs(_grabOffset) > 18) _grabOffset = 0;
        e.Pointer.Capture(this);
        Apply(x);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragHandle >= 0) Apply(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragHandle = -1;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    private void Apply(double x)
    {
        var vm = Vm!;
        var t = Math.Round(T(x - _grabOffset));
        if (_dragHandle == 0) vm.Thermal.Min = Math.Clamp(t, DomainMin, vm.Thermal.Max - 5);
        else vm.Thermal.Max = Math.Clamp(t, vm.Thermal.Min + 5, DomainMax);
        vm.ThermalVersion++;
        InvalidateVisual();
    }
}
