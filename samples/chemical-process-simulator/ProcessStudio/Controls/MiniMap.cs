using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ProcessStudio.Model;
using ProcessStudio.Rendering;
using ProcessStudio.Simulation;

namespace ProcessStudio.Controls;

/// <summary>Overview of the whole sheet with the visible part outlined. Click or drag to move the view.</summary>
public sealed class MiniMap : Control
{
    private bool _dragging;

    public FlowCanvas? Canvas { get; set; }

    public MiniMap()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    private (double Scale, Vector Offset) Fit()
    {
        var r = Canvas!.SheetFrame;
        var b = Bounds.Size;
        var s = Math.Min((b.Width - 12) / r.Width, (b.Height - 12) / r.Height);
        var off = new Vector((b.Width - r.Width * s) / 2 - r.X * s, (b.Height - r.Height * s) / 2 - r.Y * s);
        return (s, off);
    }

    public override void Render(DrawingContext ctx)
    {
        var b = new Rect(Bounds.Size);
        ctx.DrawRectangle(Bp.Brush(Bp.PaperDeep, 0.94), Bp.P(Bp.Ink, 1, 0.55), b.Deflate(0.5));
        var vm = Canvas?.Vm;
        if (vm == null || b.Width < 20) return;
        var (s, off) = Fit();
        Point M(Point w) => new(w.X * s + off.X, w.Y * s + off.Y);

        var sheet = Canvas!.SheetFrame;
        ctx.DrawRectangle(null, Bp.P(Bp.Ink, 0.8, 0.35), new Rect(M(sheet.TopLeft), M(sheet.BottomRight)));
        var frame = vm.View;
        foreach (var p in vm.Sheet.Pipes)
        {
            if (p.Route.Count < 2) continue;
            frame.TryPipe(p.Id, out var ps);
            var col = ps.R + ps.G + ps.B < 1 ? Bp.WithAlpha(Bp.Ink, 0.4) : Bp.Rgb(ps.R, ps.G, ps.B);
            var onPath = vm.PathPipes.Contains(p.Id);
            var pen = Bp.P(onPath ? vm.Sheet.Accent : col, onPath ? 2 : 1, ps.Flow > 0.05 ? 0.9 : 0.4);
            for (var i = 0; i + 1 < p.Route.Count; i++) ctx.DrawLine(pen, M(p.Route[i]), M(p.Route[i + 1]));
        }
        foreach (var n in vm.Sheet.Nodes)
        {
            var r = new Rect(M(n.Bounds.TopLeft), M(n.Bounds.BottomRight));
            frame.TryNode(n.Id, out var st);
            ctx.DrawRectangle(Bp.Brush(Bp.Paper), Bp.P(n.Id == vm.SelectedNodeId ? vm.Sheet.Accent : Bp.Ink, 0.9, 0.85), r);
            if (n.Info.IsVessel)
            {
                var h = r.Height * Math.Clamp(st.Level, 0, 1);
                var liquid = vm.IsThermal ? vm.Thermal.Color(st.Temp) : Painter.LiquidColor(st);
                ctx.DrawRectangle(Bp.Brush(liquid, 0.7), null, new Rect(r.X + 0.5, r.Bottom - h, Math.Max(0, r.Width - 1), h));
            }
        }
        var view = Canvas.VisibleWorld;
        var vr = new Rect(M(view.TopLeft), M(view.BottomRight)).Intersect(b.Deflate(1));
        ctx.DrawRectangle(Bp.Brush(vm.Sheet.Accent, 0.1), Bp.P(vm.Sheet.Accent, 1.4), vr);
        var t = Bp.Text("OVERVIEW", 7, Bp.WithAlpha(Bp.Ink, 0.7), FontKind.SansSemi);
        ctx.DrawText(t, new Point(6, 4));
    }

    private void MoveTo(Point p)
    {
        if (Canvas == null || Bounds.Width < 20) return;
        var (s, off) = Fit();
        Canvas.CenterOn(new Point((p.X - off.X) / s, (p.Y - off.Y) / s), false);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragging = true;
        e.Pointer.Capture(this);
        MoveTo(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) MoveTo(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }
}
