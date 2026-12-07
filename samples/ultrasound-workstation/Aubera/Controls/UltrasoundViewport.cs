using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Aubera.Sim;
using Aubera.ViewModels;

namespace Aubera.Controls;

/// <summary>
/// The imaging display: one or two panes of live or frozen imagery with their overlays,
/// and the cine filmstrip that appears while the image is frozen.
/// </summary>
public sealed class UltrasoundViewport : Surface
{
    static readonly IBrush Bezel = Skin.Linear(0xFF0B060E, 0xFF170C1C);
    static readonly IBrush StripBrush = Skin.Linear(0xFF1B1022, 0xFF120A17);
    static readonly RenderOptions LoQ = new() { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality };

    readonly PaneGeom[] _geom = new PaneGeom[2];
    readonly Rect[] _paneRect = new Rect[2];
    readonly MeasureEditor _editor = new();
    Rect _track;
    int _dragPane;
    double _u0, _r0;

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        var e = vm.E;
        ctx.FillRectangle(Bezel, b);
        var screen = b.Deflate(new Thickness(6, 6, 6, 6));
        ctx.DrawRectangle(Skin.Brush(Skin.Black), Skin.Pen(0xFF000000, 1), screen, 4, 4);
        ctx.DrawRectangle(null, Skin.Pen(0x24FFFFFF, 1), new Rect(b.X + 4.5, b.Y + 4.5, b.Width - 9, b.Height - 9), 5, 5);

        bool frozen = e.Frozen && e.CineCount > 0;
        double cineH = frozen ? (screen.Width < 520 ? 64 : 76) : 0;
        var area = new Rect(screen.X + 1, screen.Y + 1, screen.Width - 2, screen.Height - 2 - cineH);
        int panes = vm.Dual ? 2 : 1;
        if (panes == 2)
        {
            if (area.Width >= area.Height * 1.05)
            {
                double w = Math.Floor((area.Width - 1) / 2);
                _paneRect[0] = new Rect(area.X, area.Y, w, area.Height);
                _paneRect[1] = new Rect(area.X + w + 1, area.Y, area.Width - w - 1, area.Height);
                ctx.FillRectangle(Skin.Brush(0xFF2A1F33), new Rect(area.X + w, area.Y, 1, area.Height));
            }
            else
            {
                double h = Math.Floor((area.Height - 1) / 2);
                _paneRect[0] = new Rect(area.X, area.Y, area.Width, h);
                _paneRect[1] = new Rect(area.X, area.Y + h + 1, area.Width, area.Height - h - 1);
                ctx.FillRectangle(Skin.Brush(0xFF2A1F33), new Rect(area.X, area.Y + h, area.Width, 1));
            }
        }
        else _paneRect[0] = area;

        double tr = vm.TransT;
        double sweep = Math.Clamp(tr / 0.62, 0, 1);
        sweep = sweep * sweep * (3 - 2 * sweep);
        for (int i = 0; i < panes; i++)
        {
            var shot = vm.ShotFor(i);
            var opts = new PaneOpts { Selected = vm.Selected, Handles = true, Hide = 1 - sweep };
            _geom[i] = PanePainter.Draw(ctx, _paneRect[i], shot, opts);
            AddZone(_paneRect[i], "pane", i);
            if (panes == 2)
            {
                bool act = i == vm.ActivePane;
                var r = _paneRect[i];
                if (act) ctx.FillRectangle(Skin.Brush(Skin.Coral), new Rect(r.X + 8, r.Y, 44, 2));
                Skin.Draw(ctx, (i + 1).ToString(), Font.MonoMed, 10, act ? Skin.Coral : Skin.ScreenFaint, new Point(r.Right - 30, r.Bottom - 6), 1, 1);
            }
            if (tr < 1.6) DrawTransition(ctx, vm, _geom[i], tr, sweep);
        }

        if (frozen) DrawCine(ctx, vm, new Rect(screen.X + 1, screen.Bottom - cineH - 1, screen.Width - 2, cineH));

        if (vm.Toast.Length > 0)
        {
            double tw = Skin.Measure(vm.Toast, Font.SansBold, 11.5) + 28;
            var r = new Rect(Math.Round(b.Center.X - tw / 2), screen.Y + 34, tw, 26);
            ctx.DrawRectangle(Skin.Brush(0xE62A1731), Skin.Pen(Skin.CoralDim, 1), r, 13, 13);
            Skin.Draw(ctx, vm.Toast, Font.SansBold, 11.5, Skin.Warm, r.Center, 0.5, 0.5);
        }
    }

    /// <summary>Transducer or preset change: the old field outline morphs into the new one as the image sweeps in.</summary>
    static void DrawTransition(DrawingContext ctx, MainViewModel vm, in PaneGeom g, double tr, double sweep)
    {
        var now = g.F.Outline();
        var old = vm.OldOutline;
        double fade = 1 - Math.Clamp((tr - 0.62) / 0.5, 0, 1);
        if (fade > 0.01)
        {
            var geo = new StreamGeometry();
            using (var k = geo.Open())
            {
                for (int i = 0; i < now.Length; i++)
                {
                    var a = old != null && old.Length == now.Length ? old[i] : now[i];
                    var p = g.ToScreen(new Point(a.X + (now[i].X - a.X) * sweep, a.Y + (now[i].Y - a.Y) * sweep));
                    if (i == 0) k.BeginFigure(p, false); else k.LineTo(p);
                }
                k.EndFigure(true);
            }
            ctx.DrawGeometry(null, Skin.Pen(Skin.WithAlpha(Skin.Coral, 0.9 * fade), 1.4), geo);
            if (sweep < 1)
            {
                double y = g.View.Y + g.View.Height * sweep;
                ctx.DrawLine(Skin.Pen(Skin.WithAlpha(Skin.Coral, 0.55), 1), new Point(g.View.X, y), new Point(g.View.Right, y));
            }
        }
        double ba = 1 - Math.Clamp((tr - 1.0) / 0.6, 0, 1);
        if (ba > 0.01 && vm.TransBadge.Length > 0 && g.View.Width > 150)
        {
            using var op = ctx.PushOpacity(ba);
            double fs = g.View.Width > 330 ? 11 : 9.5;
            double tw = Skin.Measure(vm.TransBadge, Font.SansBold, fs) + 26;
            var r = new Rect(Math.Round(g.View.Center.X - tw / 2), Math.Round(g.View.Center.Y - 13), tw, 26);
            ctx.DrawRectangle(Skin.Brush(0xD8130A18), Skin.Pen(Skin.Coral, 1), r, 13, 13);
            Skin.Draw(ctx, vm.TransBadge, Font.SansBold, fs, Skin.Warm, r.Center, 0.5, 0.5);
        }
    }

    void DrawCine(DrawingContext ctx, MainViewModel vm, Rect r)
    {
        var e = vm.E;
        ctx.FillRectangle(StripBrush, r);
        ctx.FillRectangle(Skin.Brush(0xFF2A1F33), new Rect(r.X, r.Y, r.Width, 1));
        bool small = r.Width < 520;
        double kw = small ? 32 : 40, pad = 6;
        double x = r.X + pad;
        var keyR = new Rect(x, r.Y + 8, kw, r.Height - 16);
        Ui.Key(ctx, keyR, "", false, IsDown("step", -1), "prev", led: false); AddZone(keyR, "step", -1); x += kw + 2;
        keyR = new Rect(x, r.Y + 8, kw, r.Height - 16);
        Ui.Key(ctx, keyR, "", e.Playing, IsDown("play"), e.Playing ? "pause" : "play", led: false); AddZone(keyR, "play"); x += kw + 2;
        keyR = new Rect(x, r.Y + 8, kw, r.Height - 16);
        Ui.Key(ctx, keyR, "", false, IsDown("step", 1), "next", led: false); AddZone(keyR, "step", 1); x += kw + 8;

        double sw = small ? 44 : 58;
        var speedR = new Rect(r.Right - pad - sw, r.Y + 8, sw, r.Height - 16);
        Ui.Key(ctx, speedR, Skin.F(e.PlaySpeed, "0.##") + "×", false, IsDown("speed"), null, 11, true, small ? null : "SPEED", false);
        AddZone(speedR, "speed");

        var mid = new Rect(x, r.Y + 6, speedR.X - 8 - x, r.Height - 12);
        if (mid.Width < 40) return;
        double trackH = 14, th = mid.Height - trackH - 3;
        double aspect = e.F.W / (double)e.F.H;
        double tw = Math.Max(18, th * Math.Min(aspect, 1.5));
        int n = (int)Math.Clamp(Math.Floor((mid.Width + 3) / (tw + 3)), 3, Engine.ThumbCount);
        e.ThumbN = n;
        double cell = mid.Width / n;
        int cur = 0; double best = 1e9;
        for (int t = 0; t < n; t++)
        {
            double d = Math.Abs(e.ThumbFrame[t] - e.CineIndex);
            if (d < best) { best = d; cur = t; }
        }
        using (ctx.PushRenderOptions(LoQ))
        {
            int tW = Math.Max(1, e.ThumbW), tH = Math.Max(1, e.ThumbH);
            for (int t = 0; t < n; t++)
            {
                var c = new Rect(mid.X + t * cell + 1.5, mid.Y, cell - 3, th);
                ctx.FillRectangle(Skin.Brush(0xFF000000), c);
                double sc = Math.Min(c.Width / tW, c.Height / tH);
                var dst = new Rect(c.Center.X - tW * sc / 2, c.Center.Y - tH * sc / 2, tW * sc, tH * sc);
                using (ctx.PushClip(c))
                    ctx.DrawImage(e.Thumbs[t], new Rect(0, 0, tW, tH), dst);
                ctx.DrawRectangle(null, Skin.Pen(t == cur ? Skin.Coral : 0xFF3A2C45, t == cur ? 1.6 : 1), c.Deflate(0.5), 2, 2);
                AddZone(c, "thumb", t);
            }
        }
        _track = new Rect(mid.X + 2, mid.Bottom - trackH + 2, mid.Width - 4, trackH - 4);
        ctx.DrawRectangle(Skin.Brush(0xFF07040A), Skin.Pen(0xFF34263E, 1), _track, 5, 5);
        double frac = e.CineCount > 1 ? e.CineIndex / (double)(e.CineCount - 1) : 0;
        double kx = _track.X + 6 + (_track.Width - 12) * frac;
        ctx.DrawRectangle(Skin.Brush(Skin.CoralDim), null, new Rect(_track.X + 2, _track.Center.Y - 1, Math.Max(0, kx - _track.X - 2), 2), 1, 1);
        ctx.DrawRectangle(Ui.Cap, Skin.Pen(0xFF1D1023, 1), new Rect(kx - 7, _track.Y - 3, 14, _track.Height + 6), 4, 4);
        AddZone(new Rect(_track.X - 4, _track.Y - 6, _track.Width + 8, _track.Height + 12), "scrub");
        string cnt = (e.CineIndex + 1).ToString("000") + "/" + e.CineCount.ToString("000");
        if (!small) Skin.Draw(ctx, cnt, Font.Mono, 9, Skin.ScreenDim, new Point(mid.Right - 2, mid.Y + 2), 1, 0);
    }

    void Scrub(MainViewModel vm, Point p)
    {
        var e = vm.E;
        if (e.CineCount < 2) return;
        e.Playing = false;
        double f = Math.Clamp((p.X - _track.X - 6) / Math.Max(1, _track.Width - 12), 0, 1);
        e.Seek((int)Math.Round(f * (e.CineCount - 1)));
    }

    static bool ToBeam(in PaneGeom g, Point px, out double u, out double r)
    {
        var p = g.ToPlane(px);
        g.F.PlaneToBeam(p.X, p.Y, out u, out r);
        r /= g.F.Depth;
        return true;
    }

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        var e = vm.E;
        switch (id)
        {
            case "play": vm.TogglePlay(); break;
            case "step": e.Step(arg); break;
            case "speed": vm.CycleSpeed(); break;
            case "thumb": e.Playing = false; e.Seek(e.ThumbFrame[arg]); break;
            case "scrub": Scrub(vm, p); break;
            case "pane":
            {
                if (vm.Dual && arg != vm.ActivePane) vm.SetActivePane(arg);
                _dragPane = arg;
                var g = _geom[arg];
                if (_editor.Press(vm.Measures, ref vm.Selected, vm.Tool, p, g)) break;
                if (!g.View.Contains(p)) break;
                ToBeam(g, p, out _u0, out _r0);
                MoveCursor(vm, g, p);
                break;
            }
        }
    }

    void MoveCursor(MainViewModel vm, in PaneGeom g, Point p)
    {
        var e = vm.E;
        ToBeam(g, p, out var u, out var r);
        switch (vm.PaneRep[_dragPane])
        {
            case Rep.M:
                e.MLineU = Math.Clamp(u, -0.98, 0.98);
                break;
            case Rep.Pw:
                e.GateU = Math.Clamp(u, -0.96, 0.96);
                e.GateR = Math.Clamp(r, 0.06, 0.94);
                break;
            case Rep.Color:
            {
                double du = u - _u0, dr = r - _r0;
                double w = e.BoxU1 - e.BoxU0, h = e.BoxR1 - e.BoxR0;
                double u0 = Math.Clamp(e.BoxU0 + du, -1, 1 - w), r0 = Math.Clamp(e.BoxR0 + dr, 0.02, 0.98 - h);
                e.BoxU0 = u0; e.BoxU1 = u0 + w; e.BoxR0 = r0; e.BoxR1 = r0 + h;
                _u0 = u; _r0 = r;
                break;
            }
            default: return;
        }
        if (e.Frozen) e.Touch();
    }

    protected override void Drag(MainViewModel vm, string id, int arg, Point p, Vector delta)
    {
        if (id == "scrub") Scrub(vm, p);
        else if (id == "pane")
        {
            var g = _geom[_dragPane];
            if (_editor.Active) _editor.Drag(p, g);
            else MoveCursor(vm, g, p);
        }
    }

    protected override void Release(MainViewModel vm, string id, int arg, Point p, bool click)
    {
        if (id != "pane" || !_editor.Active) return;
        var m = _editor.Release(_geom[_dragPane]);
        if (m != null) vm.BeginText(m, vm.Measures);
    }

    protected override bool Wheel(MainViewModel vm, string id, int arg, double delta)
    {
        if (id != "pane" || !vm.E.Frozen) return false;
        vm.E.Step(delta > 0 ? -1 : 1);
        return true;
    }
}
