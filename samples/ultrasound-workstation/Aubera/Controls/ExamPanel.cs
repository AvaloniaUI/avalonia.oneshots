using System;
using Avalonia;
using Avalonia.Media;
using Aubera.Sim;
using Aubera.ViewModels;

namespace Aubera.Controls;

/// <summary>
/// Anatomical reference with the virtual probe (drag to slide, handle to rotate, gauge to tilt),
/// the examination preset selector and the transducer selector.
/// </summary>
public sealed class ExamPanel : Surface
{
    static readonly IBrush MapGlow = Skin.Radial(0xFF24142B, 0xFF0F0813, 0.5, 0.45, 0.75);
    static readonly IBrush FanBrush = Skin.Brush(0x38FF6F61);

    double _s = 20, _ox, _oy;
    Point _probeC, _tiltPivot;
    double _tiltHalf = 30;

    Point Map(double x, double y) => new(_ox + x * _s, _oy + y * _s);

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        Ui.Chassis(ctx, b, false);
        ctx.FillRectangle(Skin.Brush(0xFF120916), new Rect(b.X, b.Y, 1, b.Height));
        var inner = b.Deflate(10);
        Rect map, presets, probes;
        if (b.Width > b.Height * 1.7)
        {
            double mw = Math.Min(inner.Width * 0.44, inner.Height * 1.5);
            map = new Rect(inner.X, inner.Y, mw, inner.Height);
            double rx = inner.X + mw + 10, rw = inner.Right - rx;
            double ph = Math.Floor((inner.Height - 8) * 0.42);
            presets = new Rect(rx, inner.Y, rw, ph);
            probes = new Rect(rx, inner.Y + ph + 8, rw, inner.Height - ph - 8);
        }
        else
        {
            double probeH = Math.Clamp(inner.Height * 0.21, 56, 108), presetH = Math.Clamp(inner.Height * 0.14, 44, 70);
            probes = new Rect(inner.X, inner.Bottom - probeH, inner.Width, probeH);
            presets = new Rect(inner.X, probes.Y - 8 - presetH, inner.Width, presetH);
            map = new Rect(inner.X, inner.Y, inner.Width, Math.Max(20, presets.Y - 8 - inner.Y));
        }
        DrawMap(ctx, map, vm);
        DrawPresets(ctx, presets, vm);
        DrawProbes(ctx, probes, vm);
    }

    // ─────────────────────────────────────────────── anatomical reference

    void DrawMap(DrawingContext ctx, Rect r, MainViewModel vm)
    {
        var e = vm.E; var s = e.Scene; var pose = e.Pose; var probe = e.Probe;
        Ui.Recess(ctx, r, 10);
        var well = r.Deflate(2);
        using var clip = ctx.PushClip(new RoundedRect(well, 9));
        ctx.FillRectangle(MapGlow, well);
        AddZone(r, "map");

        bool tiny = r.Height < 120;
        double top = tiny ? 4 : 30;
        var area = new Rect(r.X + 8, r.Y + top, r.Width - 16, Math.Max(10, r.Height - top - 8));
        _s = Math.Min(area.Width / (s.MapX1 - s.MapX0), area.Height / (s.MapY1 - s.MapY0));
        _ox = area.Center.X - (s.MapX0 + s.MapX1) / 2 * _s;
        _oy = area.Center.Y - (s.MapY0 + s.MapY1) / 2 * _s;

        // centimetre grid
        var gridPen = Skin.Pen(0x12D3CEDF, 1);
        for (double x = Math.Ceiling(s.MapX0 / 2) * 2; x <= s.MapX1; x += 2)
            ctx.DrawLine(gridPen, Map(x, s.MapY0 - 4), Map(x, s.MapY1 + 4));
        for (double y = Math.Ceiling(s.MapY0 / 2) * 2; y <= s.MapY1; y += 2)
            ctx.DrawLine(gridPen, Map(s.MapX0 - 8, y), Map(s.MapX1 + 8, y));

        // organs and vessels beneath the skin
        foreach (var p in s.Prims)
        {
            if (!p.OnMap) continue;
            if (p.Kind == 1)
                ctx.DrawLine(new Pen(Skin.Brush(p.MapColor), Math.Max(2, 2 * p.Rx0 * _s), null, PenLineCap.Round), Map(p.Cx0, p.Cy0), Map(p.Ex0, p.Ey0));
            else
            {
                var c = Map(p.Cx0, p.Cy0);
                double ang = p.Rot ? Math.Atan2(p.M01, p.M00) : 0;
                using (ctx.PushTransform(Matrix.CreateRotation(ang) * Matrix.CreateTranslation(c.X, c.Y)))
                    ctx.DrawEllipse(Skin.Brush(p.MapColor), null, default, p.Rx0 * _s, p.Ry0 * _s);
            }
        }

        // surface landmarks
        foreach (var lm in s.Landmarks)
        {
            if (lm.Pts.Length < 4) continue;
            var geo = new StreamGeometry();
            using (var k = geo.Open())
            {
                k.BeginFigure(Map(lm.Pts[0], lm.Pts[1]), lm.Fill);
                for (int i = 2; i + 1 < lm.Pts.Length; i += 2) k.LineTo(Map(lm.Pts[i], lm.Pts[i + 1]));
                k.EndFigure(lm.Closed);
            }
            ctx.DrawGeometry(lm.Fill ? Skin.Brush(0x12D3CEDF) : null, Skin.Pen(lm.Dotted ? Skin.Lav3 : Skin.Lav2, Math.Max(1, lm.Weight * 1.15), lm.Dotted ? 2 : 0), geo);
        }

        // probe
        double psi = pose.Rot * Math.PI / 180, lx = Math.Cos(psi), ly = Math.Sin(psi), nx = -ly, ny = lx;
        var pc = _probeC = Map(pose.X, pose.Y);
        double half = Math.Max(11, probe.Footprint / 2 * _s), thick = Math.Clamp(0.42 * _s, 5.5, 11);
        Point a = new(pc.X - lx * half, pc.Y - ly * half), bb = new(pc.X + lx * half, pc.Y + ly * half);
        double d = e.Depth * Math.Sin(pose.Tilt * Math.PI / 180) * _s;
        if (Math.Abs(d) > 1.5)
        {
            var fan = new StreamGeometry();
            using (var k = fan.Open())
            {
                k.BeginFigure(a, true);
                k.LineTo(bb); k.LineTo(new Point(bb.X + nx * d, bb.Y + ny * d)); k.LineTo(new Point(a.X + nx * d, a.Y + ny * d));
                k.EndFigure(true);
            }
            ctx.DrawGeometry(FanBrush, Skin.Pen(0x66FF6F61, 1, 1), fan);
        }
        ctx.DrawLine(Skin.Pen(Skin.Coral, 1.4), new Point(a.X - lx * 4, a.Y - ly * 4), new Point(bb.X + lx * 4, bb.Y + ly * 4));
        using (ctx.PushOpacity(e.Frozen ? 0.55 : 1))
        {
            using (ctx.PushTransform(Matrix.CreateRotation(psi) * Matrix.CreateTranslation(pc.X, pc.Y)))
            {
                ctx.DrawEllipse(Skin.Brush(0x55000000), null, new Point(1, 3), half + 5, thick + 3);
                var body = new Rect(-half - 3, -thick, 2 * half + 6, 2 * thick);
                ctx.DrawRectangle(Ui.Cap, Skin.Pen(0xFF1D1023, 1), body, thick * 0.7, thick * 0.7);
                ctx.DrawLine(Skin.Pen(0x55FFFFFF, 1), new Point(-half + 2, -thick + 2.5), new Point(half - 2, -thick + 2.5));
                ctx.DrawEllipse(Skin.Brush(Skin.Coral), Skin.Pen(0xFF1D1023, 1), new Point(-half + 1, 0), 3.2, 3.2);
            }
            // rotation handle
            var h0 = new Point(pc.X + lx * (half + 4), pc.Y + ly * (half + 4));
            var h1 = new Point(pc.X + lx * (half + 21), pc.Y + ly * (half + 21));
            bool rot = IsDown("prot");
            ctx.DrawLine(Skin.Pen(Skin.Lav2, 1.2), h0, h1);
            ctx.DrawEllipse(Skin.Brush(rot ? Skin.Coral : Skin.Lav0), Skin.Pen(0xFF1D1023, 1), h1, 6.5, 6.5);
            Icons.Arc(ctx, Skin.Pen(rot ? Skin.Coral : Skin.Lav2, 1.1), pc, half + 21, psi - 0.42, psi - 0.14);
            Icons.Arc(ctx, Skin.Pen(rot ? Skin.Coral : Skin.Lav2, 1.1), pc, half + 21, psi + 0.14, psi + 0.42);
            double pr = Math.Max(half + 6, 22);
            AddZone(new Rect(pc.X - pr, pc.Y - pr, 2 * pr, 2 * pr), "pmove");
            AddZone(new Rect(h1.X - 15, h1.Y - 15, 30, 30), "prot");
        }

        // tilt gauge
        if (!tiny && r.Width > 170)
        {
            var tg = new Rect(r.Right - 82, r.Bottom - 60, 74, 52);
            ctx.DrawRectangle(Skin.Brush(0xB8130A18), Skin.Pen(0xFF3A2C45, 1), tg, 6, 6);
            double skin = tg.Bottom - 15;
            var pv = _tiltPivot = new Point(tg.Center.X, skin);
            _tiltHalf = tg.Width / 2 - 6;
            double ta = pose.Tilt * Math.PI / 180;
            bool td = IsDown("ptilt");
            Icons.Arc(ctx, Skin.Pen(Skin.Lav4, 1, 1), pv, 27, -Math.PI / 2 - 0.7, -Math.PI / 2 + 0.7);
            ctx.DrawLine(Skin.Pen(Skin.Lav3, 1), new Point(tg.X + 6, skin), new Point(tg.Right - 6, skin));
            ctx.DrawLine(Skin.Pen(0x99FF6F61, 1.2, 1), pv, new Point(pv.X - Math.Sin(ta) * 13, pv.Y + Math.Cos(ta) * 13));
            ctx.DrawLine(new Pen(Skin.Brush(td ? Skin.Coral : Skin.Lav1), 5.5, null, PenLineCap.Round), new Point(pv.X + Math.Sin(ta) * 4, pv.Y - Math.Cos(ta) * 4),
                new Point(pv.X + Math.Sin(ta) * 24, pv.Y - Math.Cos(ta) * 24));
            Skin.Draw(ctx, "TILT " + (pose.Tilt >= 0 ? "+" : "") + Skin.F(pose.Tilt, "0") + "°", Font.Mono, 9, Skin.ScreenDim, new Point(tg.Center.X, tg.Bottom - 2), 0.5, 1);
            AddZone(tg.Inflate(4), "ptilt");
        }

        if (!tiny)
        {
            Skin.Draw(ctx, s.Title.ToUpperInvariant(), Font.SansBold, 10.5, Skin.Warm, new Point(r.X + 12, r.Y + 9));
            Skin.Draw(ctx, s.Window, Font.Sans, 10, Skin.WarmFaint, new Point(r.X + 12, r.Y + 23));
            string rd = "ROT " + Skin.F(pose.Rot, "0") + "°";
            if (r.Width > 250) rd = "X " + Skin.F(pose.X, "+0.0;-0.0") + "  Y " + Skin.F(pose.Y, "+0.0;-0.0") + " cm   " + rd;
            double rw = Skin.Measure(rd, Font.Mono, 9.5);
            ctx.DrawRectangle(Skin.Brush(0xB8130A18), null, new Rect(r.X + 8, r.Bottom - 24, rw + 12, 16), 4, 4);
            Skin.Draw(ctx, rd, Font.Mono, 9.5, Skin.ScreenText, new Point(r.X + 14, r.Bottom - 10.5), 0, 1);
            if (e.Frozen)
                Skin.Draw(ctx, "PROBE HELD · FROZEN", Font.SansBold, 9, Skin.Coral, new Point(r.Right - 12, r.Y + 10), 1, 0);
        }
    }

    // ─────────────────────────────────────────────── presets

    void DrawPresets(DrawingContext ctx, Rect r, MainViewModel vm)
    {
        var all = Preset.All;
        double cw = r.Width / all.Length;
        for (int i = 0; i < all.Length; i++)
        {
            var cell = new Rect(r.X + i * cw, r.Y, cw, r.Height);
            bool lit = all[i] == vm.E.Preset, ok = vm.Supports(vm.E.Probe, all[i].Key);
            Ui.Key(ctx, cell, "", lit, IsDown("preset", i), led: false);
            var k = cell.Deflate(2);
            uint ink = lit ? Skin.Ink : ok ? Skin.Lav0 : Skin.Lav2;
            bool label = k.Height >= 40;
            double gs = Math.Min(label ? k.Height - 22 : k.Height - 10, Math.Min(26, k.Width - 12));
            using (ctx.PushOpacity(ok || lit ? 1 : 0.6))
            {
                PresetGlyph(ctx, all[i].Key, new Point(k.Center.X, k.Y + (label ? 5 + gs / 2 : k.Height / 2)), gs, ink);
                if (label)
                {
                    string nm = all[i].Name.ToUpperInvariant();
                    double fs = 9.5;
                    while (fs > 6.5 && Skin.Measure(nm, Font.SansBold, fs) > k.Width - 8) fs -= 0.5;
                    Skin.Draw(ctx, nm, Font.SansBold, fs, ink, new Point(k.Center.X, k.Bottom - 4), 0.5, 1);
                }
            }
            if (lit) ctx.DrawRectangle(Skin.Brush(Skin.Coral), null, new Rect(k.Center.X - 9, k.Bottom - 2.5, 18, 2.5), 1, 1);
            AddZone(cell, "preset", i);
        }
    }

    static void PresetGlyph(DrawingContext ctx, string key, Point c, double s, uint color)
    {
        double h = s / 2;
        var pen = Skin.Pen(color, Math.Max(1.4, s / 13));
        Point P(double x, double y) => new(c.X + x * h, c.Y + y * h);
        var g = new StreamGeometry();
        switch (key)
        {
            case "cardiac":
                using (var k = g.Open())
                {
                    k.BeginFigure(P(0, 0.9), false);
                    k.CubicBezierTo(P(-1.35, 0.0), P(-0.85, -1.15), P(0, -0.45));
                    k.CubicBezierTo(P(0.85, -1.15), P(1.35, 0.0), P(0, 0.9));
                    k.EndFigure(true);
                }
                ctx.DrawGeometry(null, pen, g);
                ctx.DrawLine(pen, P(-0.55, 0.05), P(-0.2, 0.05)); ctx.DrawLine(pen, P(-0.2, 0.05), P(-0.05, -0.3));
                ctx.DrawLine(pen, P(-0.05, -0.3), P(0.15, 0.35)); ctx.DrawLine(pen, P(0.15, 0.35), P(0.28, 0.05));
                ctx.DrawLine(pen, P(0.28, 0.05), P(0.55, 0.05));
                break;
            case "abdominal":
                using (var k = g.Open())
                {
                    k.BeginFigure(P(-0.98, -0.3), false);
                    k.CubicBezierTo(P(-0.95, -0.95), P(0.35, -0.9), P(0.98, -0.5));
                    k.CubicBezierTo(P(1.05, -0.05), P(0.45, 0.0), P(0.05, 0.3));
                    k.CubicBezierTo(P(-0.35, 0.62), P(-0.98, 0.6), P(-0.98, -0.3));
                    k.EndFigure(true);
                }
                ctx.DrawGeometry(null, pen, g);
                ctx.DrawEllipse(null, pen, P(0.42, 0.52), h * 0.17, h * 0.3);
                break;
            case "vascular":
            {
                var thick = Skin.Pen(color, Math.Max(2.4, s / 6));
                using (var k = g.Open())
                {
                    k.BeginFigure(P(0, 0.95), false);
                    k.LineTo(P(0, 0.2));
                    k.QuadraticBezierTo(P(0, -0.3), P(-0.55, -0.9));
                    k.EndFigure(false);
                    k.BeginFigure(P(0, 0.2), false);
                    k.QuadraticBezierTo(P(0.05, -0.3), P(0.6, -0.9));
                    k.EndFigure(false);
                }
                ctx.DrawGeometry(null, thick, g);
                break;
            }
            case "msk":
                ctx.DrawEllipse(null, pen, P(-0.15, -0.05), h * 0.5, h * 0.5);
                ctx.DrawLine(pen, P(0.18, 0.33), P(0.6, 0.95)); ctx.DrawLine(pen, P(-0.45, 0.36), P(0.0, 0.98));
                Icons.Arc(ctx, pen, P(-0.15, -0.05), h * 0.78, -2.75, -0.5);
                ctx.DrawLine(pen, P(0.25, -0.9), P(0.95, -0.72));
                break;
            default:
                using (ctx.PushTransform(Matrix.CreateRotation(0.22) * Matrix.CreateTranslation(c.X - h * 0.52, c.Y)))
                    ctx.DrawEllipse(null, pen, default, h * 0.32, h * 0.8);
                using (ctx.PushTransform(Matrix.CreateRotation(-0.22) * Matrix.CreateTranslation(c.X + h * 0.52, c.Y)))
                    ctx.DrawEllipse(null, pen, default, h * 0.32, h * 0.8);
                ctx.DrawLine(pen, P(-0.28, 0.32), P(0.28, 0.32));
                ctx.DrawLine(pen, P(-0.26, 0.56), P(0.26, 0.56));
                break;
        }
    }

    // ─────────────────────────────────────────────── transducers

    void DrawProbes(DrawingContext ctx, Rect r, MainViewModel vm)
    {
        var all = ProbeSpec.All;
        double cw = r.Width / all.Length;
        for (int i = 0; i < all.Length; i++)
        {
            var cell = new Rect(r.X + i * cw, r.Y, cw, r.Height);
            bool lit = all[i] == vm.E.Probe;
            Ui.Key(ctx, cell, "", lit, IsDown("xdcr", i), led: false);
            var k = cell.Deflate(2);
            uint ink = lit ? Skin.Ink : Skin.Lav0;
            bool side = k.Width > 150 && k.Height < 86;
            bool names = k.Height >= 84 || side;
            if (side)
            {
                ProbeArt(ctx, all[i].Kind, new Rect(k.X + 6, k.Y + 5, k.Height * 0.9, k.Height - 12), lit);
                double tx = k.X + 12 + k.Height * 0.9;
                Skin.Draw(ctx, all[i].Model, Font.MonoMed, 12, ink, new Point(tx, k.Center.Y - 2), 0, 1);
                Skin.Draw(ctx, all[i].Name, Font.Sans, 9.5, lit ? Skin.InkDim : Skin.Lav2, new Point(tx, k.Center.Y + 1), 0, 0);
            }
            else
            {
                double textH = names ? 30 : 16;
                ProbeArt(ctx, all[i].Kind, new Rect(k.X + 4, k.Y + 5, k.Width - 8, k.Height - textH - 9), lit);
                Skin.Draw(ctx, all[i].Model, Font.MonoMed, 11, ink, new Point(k.Center.X, k.Bottom - (names ? 17 : 4)), 0.5, 1);
                if (names) Skin.Draw(ctx, all[i].Name, Font.Sans, 9, lit ? Skin.InkDim : Skin.Lav2, new Point(k.Center.X, k.Bottom - 5), 0.5, 1);
            }
            AddZone(cell, "xdcr", i);
        }
        // the active indicator glides between transducers
        double gx = r.X + (vm.ProbeGlide + 0.5) * cw;
        ctx.DrawRectangle(Skin.Brush(Skin.Coral), null, new Rect(gx - 16, r.Bottom - 4.5, 32, 3), 1.5, 1.5, Ui.CoralGlow);
    }

    /// <summary>Rendered illustration of a transducer: cable, handle, flared head and lens, with its field shape when active.</summary>
    static void ProbeArt(DrawingContext ctx, ProbeKind kind, Rect box, bool lit)
    {
        if (box.Width < 14 || box.Height < 14) return;
        double u = Math.Min(box.Width / 2.5, box.Height / 2.35);
        var c = new Point(box.Center.X, box.Y + u * 1.25);
        Point P(double x, double y) => new(c.X + x * u, c.Y + y * u);
        uint body = lit ? 0xFF4A3558 : Skin.Lav2, edge = lit ? Skin.Ink : 0xFF1D1023, hi = lit ? 0x40FFFFFFu : 0x66FFFFFFu;
        uint lens = lit ? Skin.Coral : Skin.Lav4;
        var pen = Skin.Pen(edge, 1);
        double hw = kind == ProbeKind.Linear ? 1.0 : kind == ProbeKind.Convex ? 0.92 : 0.46;

        // cable
        var cable = new StreamGeometry();
        using (var k = cable.Open())
        {
            k.BeginFigure(P(0, -1.0), false);
            k.CubicBezierTo(P(0, -1.3), P(0.5, -1.2), P(0.75, -1.22));
            k.EndFigure(false);
        }
        ctx.DrawGeometry(null, Skin.Pen(lit ? Skin.InkDim : Skin.Lav3, Math.Max(1.5, u * 0.09)), cable);

        var g = new StreamGeometry();
        using (var k = g.Open())
        {
            k.BeginFigure(P(-0.2, -1.0), true);
            k.LineTo(P(0.2, -1.0));
            k.LineTo(P(0.27, -0.1));
            k.CubicBezierTo(P(0.3, 0.2), P(hw, 0.2), P(hw, 0.52));
            if (kind == ProbeKind.Convex) { k.LineTo(P(hw, 0.6)); k.QuadraticBezierTo(P(0, 1.18), P(-hw, 0.6)); }
            else { k.LineTo(P(hw, 0.82)); k.LineTo(P(-hw, 0.82)); }
            k.LineTo(P(-hw, 0.52));
            k.CubicBezierTo(P(-hw, 0.2), P(-0.3, 0.2), P(-0.27, -0.1));
            k.EndFigure(true);
        }
        ctx.DrawGeometry(Skin.Brush(body), pen, g);
        ctx.DrawLine(Skin.Pen(hi, Math.Max(1, u * 0.07)), P(-0.1, -0.9), P(-0.14, -0.15));
        ctx.DrawLine(Skin.Pen(edge, 1), P(-0.24, -0.42), P(0.24, -0.42));

        // lens
        var lensPen = Skin.Pen(lens, Math.Max(2, u * 0.13));
        if (kind == ProbeKind.Convex)
        {
            var lg = new StreamGeometry();
            using (var k = lg.Open())
            {
                k.BeginFigure(P(-hw * 0.96, 0.62), false);
                k.QuadraticBezierTo(P(0, 1.17), P(hw * 0.96, 0.62));
                k.EndFigure(false);
            }
            ctx.DrawGeometry(null, lensPen, lg);
        }
        else ctx.DrawLine(lensPen, P(-hw * 0.94, 0.82), P(hw * 0.94, 0.82));

        // field shape
        if (lit && u > 13)
        {
            var beam = Skin.Pen(0xAAFF6F61, 1, 1);
            for (int i = -2; i <= 2; i++)
            {
                double f = i / 2.0;
                if (kind == ProbeKind.Linear) ctx.DrawLine(beam, P(f * 0.85, 0.92), P(f * 0.85, 1.12));
                else if (kind == ProbeKind.Convex) ctx.DrawLine(beam, P(f * 0.7, 1.0 - Math.Abs(f) * 0.22), P(f * 0.95, 1.16 - Math.Abs(f) * 0.16));
                else ctx.DrawLine(beam, P(f * 0.12, 0.92), P(f * 0.62, 1.14 - Math.Abs(f) * 0.06));
            }
        }
    }

    // ─────────────────────────────────────────────── input

    void SetTilt(MainViewModel vm, Point p) => vm.TiltProbe(Math.Round((p.X - _tiltPivot.X) / _tiltHalf * 40));

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        switch (id)
        {
            case "preset": vm.SelectPreset(Preset.All[arg].Key); break;
            case "xdcr": vm.SelectProbe(ProbeSpec.All[arg].Key); break;
            case "ptilt": SetTilt(vm, p); break;
        }
    }

    protected override void Drag(MainViewModel vm, string id, int arg, Point p, Vector delta)
    {
        switch (id)
        {
            case "map":
            case "pmove": vm.MoveProbe(delta.X / _s, delta.Y / _s); break;
            case "prot": vm.RotateProbe(Math.Round(Math.Atan2(p.Y - _probeC.Y, p.X - _probeC.X) * 180 / Math.PI)); break;
            case "ptilt": SetTilt(vm, p); break;
        }
    }

    protected override bool Wheel(MainViewModel vm, string id, int arg, double delta)
    {
        if (id is not ("map" or "pmove" or "prot")) return false;
        vm.RotateProbe(vm.E.Pose.Rot + delta * 6);
        return true;
    }
}
