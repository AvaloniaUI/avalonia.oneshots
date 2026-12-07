using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ProcessStudio.Rendering;
using ProcessStudio.Simulation;
using ProcessStudio.ViewModels;

namespace ProcessStudio.Controls;

/// <summary>
/// The process timeline: graduated time scale, scenario bands, event markers in lanes, the live edge and a
/// draggable playhead. Tap a marker to jump to it.
/// </summary>
public sealed class TimelineStrip : Control
{
    private const double PadL = 12;
    private const double PadR = 44;
    private bool _scrubbing;
    private Point? _hover;
    private SimEvent? _hoverEvent;

    private static readonly EventKind[] Lanes = { EventKind.Fault, EventKind.Warning, EventKind.Scenario, EventKind.Edit, EventKind.Info };

    public MainViewModel? Vm { get; set; }

    public TimelineStrip()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    private bool Expanded => Bounds.Height > 70;

    private double LabelWidth => Expanded && Bounds.Width > 520 ? 64 : 0;

    private (double Start, double End) Domain()
    {
        var sim = Vm!.Sim;
        var start = sim.EarliestTime;
        var end = sim.Time;
        var pad = Math.Max(3, (end - start) * 0.015);
        return (start, end + pad);
    }

    private double X(double t)
    {
        var (s, e) = Domain();
        var left = PadL + LabelWidth;
        return left + (t - s) / Math.Max(1, e - s) * Math.Max(1, Bounds.Width - left - PadR);
    }

    private double T(double x)
    {
        var (s, e) = Domain();
        var left = PadL + LabelWidth;
        return s + (x - left) / Math.Max(1, Bounds.Width - left - PadR) * (e - s);
    }

    private static Color KindColor(EventKind k) => k switch
    {
        EventKind.Fault => Bp.Coral,
        EventKind.Warning => Bp.Amber,
        EventKind.Edit => Bp.Violet,
        EventKind.Scenario => Bp.Turquoise,
        _ => Bp.Ink,
    };

    private IEnumerable<SimEvent> Visible()
    {
        var sim = Vm!.Sim;
        var start = sim.EarliestTime;
        return sim.Events.Where(e => e.Time >= start && (e.Kind != EventKind.Info || e.Text.Contains("dispatch")));
    }

    private double LaneY(EventKind k)
    {
        if (!Expanded) return 34;
        var top = 30.0;
        var lane = (Bounds.Height - top - 10) / Lanes.Length;
        return top + lane * (Array.IndexOf(Lanes, k) + 0.5);
    }

    public override void Render(DrawingContext ctx)
    {
        var vm = Vm;
        var b = new Rect(Bounds.Size);
        ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep), null, b);
        if (vm == null || b.Width < 80) return;
        var sim = vm.Sim;
        var (ds, de) = Domain();
        var left = PadL + LabelWidth;
        var right = b.Width - PadR;
        var accent = vm.Sheet.Accent;

        // Scale: choose spacing so labels never collide.
        var pxPerMin = (right - left) / Math.Max(1, de - ds);
        int[] steps = { 5, 10, 15, 30, 60, 120, 240 };
        var minor = steps.FirstOrDefault(s => s * pxPerMin >= 7, 240);
        var major = steps.FirstOrDefault(s => s * pxPerMin >= 64 && s % minor == 0, 240);
        var tick = Bp.P(Bp.Ink, 1, 0.45);
        var grid = Bp.P(Bp.Ink, 1, 0.07);
        for (var t = Math.Ceiling(ds / minor) * minor; t <= de; t += minor)
        {
            var x = Math.Round(X(t)) + 0.5;
            var isMajor = Math.Abs(t % major) < 0.01;
            ctx.DrawLine(tick, new Point(x, 0), new Point(x, isMajor ? 9 : 4));
            if (isMajor)
            {
                ctx.DrawLine(grid, new Point(x, 10), new Point(x, b.Height));
                var l = Bp.Text(Simulator.Clock(t), 8.5, Bp.WithAlpha(Bp.Ink, 0.7));
                ctx.DrawText(l, new Point(x + 3, 2));
            }
        }

        // Scenario bands.
        double? bandStart = null;
        var label = "";
        void Band(double from, double to, string text)
        {
            var x0 = Math.Max(left, X(from));
            var x1 = Math.Min(right, X(to));
            if (x1 <= x0) return;
            var r = new Rect(x0, 13, x1 - x0, b.Height - 13);
            ctx.DrawRectangle(Bp.Brush(Bp.Turquoise, 0.08), null, r);
            ctx.DrawLine(Bp.P(Bp.Turquoise, 1, 0.6), new Point(x0, 13), new Point(x1, 13));
            using (ctx.PushClip(r))
            {
                var t = Bp.Text(text, 7, Bp.WithAlpha(Bp.Turquoise, 0.95), FontKind.SansSemi);
                ctx.DrawText(t, new Point(x0 + 4, 15));
            }
        }
        foreach (var e in sim.Events.Where(e => e.Kind == EventKind.Scenario))
        {
            if (bandStart != null) Band(bandStart.Value, e.Time, label);
            bandStart = null;
            if (!e.Text.Contains("normal"))
            {
                bandStart = e.Time;
                label = e.Text.Replace("Scenario: ", "").ToUpperInvariant();
            }
        }
        if (bandStart != null) Band(bandStart.Value, sim.Time, label);

        // Lane labels when expanded.
        if (Expanded)
        {
            foreach (var k in Lanes)
            {
                var y = LaneY(k);
                ctx.DrawLine(Bp.P(Bp.Ink, 1, 0.06), new Point(left, y), new Point(right, y));
                if (LabelWidth > 0)
                {
                    var t = Bp.Text(k switch { EventKind.Info => "DISPATCH", EventKind.Scenario => "SCENARIO", _ => k.ToString().ToUpperInvariant() }, 7, KindColor(k), FontKind.SansSemi);
                    ctx.DrawText(t, new Point(PadL, y - t.Height / 2));
                }
            }
        }

        // Review region: recorded time ahead of the playhead.
        var xp = X(vm.ViewTime);
        var xl = X(sim.Time);
        if (xl - xp > 1)
        {
            var r = new Rect(xp, 13, xl - xp, b.Height - 13);
            ctx.DrawRectangle(Bp.Brush(Bp.Ink, 0.05), null, r);
            using (ctx.PushClip(r))
            {
                var hatch = Bp.P(Bp.Ink, 1, 0.08);
                for (var x = r.X - b.Height; x < r.Right; x += 7) ctx.DrawLine(hatch, new Point(x, b.Height), new Point(x + b.Height, 13));
            }
        }

        // Event markers.
        foreach (var e in Visible())
        {
            var x = X(e.Time);
            var y = LaneY(e.Kind);
            var c = KindColor(e.Kind);
            var s = e == _hoverEvent ? 5.5 : 4;
            var g = new StreamGeometry();
            using (var gc = g.Open())
            {
                gc.BeginFigure(new Point(x, y - s), true);
                gc.LineTo(new Point(x + s, y));
                gc.LineTo(new Point(x, y + s));
                gc.LineTo(new Point(x - s, y));
                gc.EndFigure(true);
            }
            ctx.DrawGeometry(Bp.Brush(c, e.Kind == EventKind.Info ? 0.5 : 0.95), Bp.P(Bp.PaperDeep, 1), g);
        }

        // Compare marker.
        if (vm.IsComparing)
        {
            var xb = X(Math.Max(sim.EarliestTime, vm.ViewTime - vm.CompareMinutes));
            ctx.DrawLine(Bp.P(Bp.Violet, 1.4, 1, PenLineCap.Flat, 1), new Point(xb, 10), new Point(xb, b.Height));
            var t = Bp.Text("B", 8, Bp.Violet, FontKind.SansSemi);
            ctx.DrawText(t, new Point(xb - t.Width - 3, b.Height - t.Height - 2));
        }

        // Live edge.
        ctx.DrawLine(Bp.P(Bp.Ink, 1, 0.5), new Point(xl, 10), new Point(xl, b.Height));
        var live = Bp.Text(vm.IsLive ? "LIVE" : "NOW", 7, vm.IsLive ? accent : Bp.Ink, FontKind.SansSemi);
        ctx.DrawText(live, new Point(xl + 4, b.Height - live.Height - 2));

        // Playhead.
        var pc = vm.IsLive ? accent : Bp.Amber;
        ctx.DrawLine(Bp.P(pc, 2), new Point(xp, 10), new Point(xp, b.Height));
        var knob = new StreamGeometry();
        using (var kc = knob.Open())
        {
            kc.BeginFigure(new Point(xp - 6, 9), true);
            kc.LineTo(new Point(xp + 6, 9));
            kc.LineTo(new Point(xp + 6, 15));
            kc.LineTo(new Point(xp, 20));
            kc.LineTo(new Point(xp - 6, 15));
            kc.EndFigure(true);
        }
        ctx.DrawGeometry(Bp.Brush(pc), Bp.P(Bp.PaperDeep, 1), knob);

        // Hover readout.
        if (_hover is { } h && !_scrubbing)
        {
            string text;
            Color col;
            if (_hoverEvent != null)
            {
                text = $"{Simulator.Clock(_hoverEvent.Time)}  {_hoverEvent.Text}";
                col = KindColor(_hoverEvent.Kind);
            }
            else
            {
                text = Simulator.Clock(Math.Clamp(T(h.X), sim.EarliestTime, sim.Time));
                col = Bp.Ink;
            }
            var t = Bp.Text(text, 9, Bp.Ink, FontKind.MonoMedium);
            var x = Math.Clamp(h.X + 10, 2, Math.Max(2, b.Width - t.Width - 14));
            var r = new Rect(x, Math.Max(12, Math.Min(b.Height - t.Height - 8, h.Y - t.Height - 10)), t.Width + 10, t.Height + 4);
            ctx.DrawRectangle(Bp.Brush(Bp.Paper, 0.96), Bp.P(col, 1), r);
            ctx.DrawText(t, new Point(r.X + 5, r.Y + 2));
        }
    }

    private SimEvent? EventNear(Point p)
    {
        SimEvent? best = null;
        var bestD = 8.0;
        foreach (var e in Visible())
        {
            var d = Math.Abs(X(e.Time) - p.X) + Math.Abs(LaneY(e.Kind) - p.Y) * 0.6;
            if (d < bestD)
            {
                bestD = d;
                best = e;
            }
        }
        return best;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Vm == null) return;
        var p = e.GetPosition(this);
        var ev = EventNear(p);
        if (ev != null)
        {
            Vm.Scrub(ev.Time);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        _scrubbing = true;
        e.Pointer.Capture(this);
        Vm.Scrub(T(p.X));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Vm == null) return;
        var p = e.GetPosition(this);
        if (_scrubbing) Vm.Scrub(T(p.X));
        else
        {
            _hover = p;
            _hoverEvent = EventNear(p);
        }
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _scrubbing = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        _hoverEvent = null;
        InvalidateVisual();
    }
}
