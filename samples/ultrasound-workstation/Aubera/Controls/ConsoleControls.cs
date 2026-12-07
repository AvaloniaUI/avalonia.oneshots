using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Aubera.Sim;
using Aubera.ViewModels;

namespace Aubera.Controls;

/// <summary>Time gain compensation: eight depth-zone sliders and the smooth curve they produce.</summary>
public sealed class TgcBank : Surface
{
    Rect _tracks;

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        Ui.Chassis(ctx, b);
        var inner = b.Deflate(new Thickness(10, 8, 10, 8));
        Ui.Caption(ctx, "TIME GAIN COMPENSATION", new Point(inner.X + 2, inner.Y));
        var reset = new Rect(inner.Right - 50, inner.Y - 4, 50, 20);
        Ui.Key(ctx, reset, "RESET", false, IsDown("reset"), null, 8.5, true, null, false);
        AddZone(reset, "reset");

        var body = new Rect(inner.X, inner.Y + 18, inner.Width, inner.Height - 18);
        double curveW = Math.Clamp(body.Width * 0.3, 52, 120);
        var sl = new Rect(body.X, body.Y, body.Width - curveW - 8, body.Height);
        var cv = new Rect(sl.Right + 8, body.Y, curveW, body.Height);
        _tracks = new Rect(sl.X + 14, sl.Y, sl.Width - 28, sl.Height);
        double rowH = sl.Height / 8;
        double capW = 26, capH = Math.Clamp(rowH - 5, 9, 20);
        for (int i = 0; i < 8; i++)
        {
            double cy = sl.Y + (i + 0.5) * rowH;
            var slot = new Rect(sl.X, cy - 3.5, sl.Width, 7);
            Ui.Recess(ctx, slot, 3.5);
            ctx.FillRectangle(Skin.Brush(0x40D3CEDF), new Rect(sl.Center.X - 0.5, cy - 6, 1, 12));
            double v = vm.E.Tgc[i];
            double x = _tracks.X + (v + 1) / 2 * _tracks.Width;
            bool down = IsDown("tgc", i);
            if (Math.Abs(v) > 0.02)
            {
                double x0 = Math.Min(x, sl.Center.X), x1 = Math.Max(x, sl.Center.X);
                ctx.FillRectangle(Skin.Brush(Skin.CoralDim), new Rect(x0, cy - 1, x1 - x0, 2));
            }
            var cap = new Rect(x - capW / 2, cy - capH / 2, capW, capH);
            ctx.DrawRectangle(Ui.Cap, Skin.Pen(0xFF241630, 1), cap, 4, 4, Ui.CapShadow);
            ctx.FillRectangle(Skin.Brush(down ? Skin.Coral : Skin.Lav4), new Rect(x - 0.75, cap.Y + 3, 1.5, cap.Height - 6));
            AddZone(new Rect(sl.X, cy - rowH / 2, sl.Width, rowH), "tgc", i);
        }

        // compensation curve: gain offset against depth
        Ui.Recess(ctx, cv, 6);
        var plot = cv.Deflate(new Thickness(7, 6, 7, 6));
        ctx.DrawLine(Skin.Pen(0x38D3CEDF, 1, 2), new Point(plot.Center.X, plot.Y), new Point(plot.Center.X, plot.Bottom));
        var geo = new StreamGeometry();
        var fill = new StreamGeometry();
        int n = Math.Max(16, (int)(plot.Height / 3));
        using (var k = geo.Open())
        using (var fk = fill.Open())
        {
            fk.BeginFigure(new Point(plot.Center.X, plot.Y), true);
            for (int j = 0; j <= n; j++)
            {
                double f = j / (double)n * 8 - 0.5;
                int i1 = (int)Math.Floor(f); double t = f - i1;
                double p0 = At(vm, i1 - 1), p1 = At(vm, i1), p2 = At(vm, i1 + 1), p3 = At(vm, i1 + 2);
                double v = 0.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t);
                var p = new Point(plot.Center.X + Math.Clamp(v, -1.15, 1.15) / 1.15 * plot.Width / 2, plot.Y + plot.Height * j / n);
                if (j == 0) k.BeginFigure(p, false); else k.LineTo(p);
                fk.LineTo(p);
            }
            k.EndFigure(false);
            fk.LineTo(new Point(plot.Center.X, plot.Bottom));
            fk.EndFigure(true);
        }
        ctx.DrawGeometry(Skin.Brush(0x2EFF6F61), null, fill);
        ctx.DrawGeometry(null, Skin.Pen(Skin.Coral, 1.5), geo);
        if (cv.Height > 90)
        {
            Skin.Draw(ctx, "NEAR", Font.Mono, 7.5, Skin.Lav3, new Point(cv.X + 5, cv.Y + 4));
            Skin.Draw(ctx, "FAR", Font.Mono, 7.5, Skin.Lav3, new Point(cv.X + 5, cv.Bottom - 4), 0, 1);
        }
    }

    static double At(MainViewModel vm, int i) => vm.E.Tgc[Math.Clamp(i, 0, 7)];

    void Set(MainViewModel vm, int i, Point p)
    {
        double v = (p.X - _tracks.X) / Math.Max(1, _tracks.Width) * 2 - 1;
        if (Math.Abs(v) < 0.06) v = 0;
        vm.SetTgc(i, v);
    }

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        if (id == "reset") vm.ResetTgc();
        else if (id == "tgc") Set(vm, arg, p);
    }

    protected override void Drag(MainViewModel vm, string id, int arg, Point p, Vector delta)
    {
        if (id == "tgc") Set(vm, arg, p);
    }
}

/// <summary>Illuminated imaging mode keys with the colour-flow sliders.</summary>
public sealed class ModeBar : Surface
{
    static readonly (string Label, Rep Rep)[] Modes = { ("B", Rep.B), ("COLOUR", Rep.Color), ("M-MODE", Rep.M), ("PW", Rep.Pw) };
    Rect _scale, _opacity;

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        Ui.Chassis(ctx, b);
        var inner = b.Deflate(new Thickness(8, 6, 8, 6));
        double keysH = Math.Clamp(inner.Height * 0.5, 30, 54);
        // keys and sliders stay together as one block, centred when the panel is taller than they need
        double rowH = Math.Min(inner.Height - keysH - 4, 62);
        double blockH = keysH + 4 + Math.Max(0, rowH);
        inner = new Rect(inner.X, inner.Y + Math.Max(0, (inner.Height - blockH) / 2), inner.Width, blockH);
        double kw = inner.Width / 5;
        for (int i = 0; i < 4; i++)
        {
            var r = new Rect(inner.X + i * kw, inner.Y, kw, keysH);
            Ui.Key(ctx, r, Modes[i].Label, vm.PaneRep[vm.ActivePane] == Modes[i].Rep, IsDown("mode", i));
            AddZone(r, "mode", i);
        }
        var dr = new Rect(inner.X + 4 * kw, inner.Y, kw, keysH);
        Ui.Key(ctx, dr, "DUAL", vm.Dual, IsDown("dual"));
        AddZone(dr, "dual");

        var row = new Rect(inner.X, inner.Y + keysH + 4, inner.Width, inner.Height - keysH - 4);
        if (row.Height < 26) return;
        double mapW = Math.Clamp(row.Width * 0.17, 44, 70);
        double sw = (row.Width - mapW - 16) / 2;
        var e = vm.E;
        _scale = Ui.Slider(ctx, new Rect(row.X + 2, row.Y, sw, row.Height), (e.ColorScale - 10) / 110, "COLOUR SCALE", "±" + Skin.F(e.ColorScale, "0") + " cm/s", IsDown("scale"));
        AddZone(_scale, "scale");
        _opacity = Ui.Slider(ctx, new Rect(row.X + sw + 10, row.Y, sw, row.Height), (e.ColorOpacity - 0.1) / 0.9, "OVERLAY", Skin.F(e.ColorOpacity * 100, "0") + " %", IsDown("opacity"));
        AddZone(_opacity, "opacity");
        double mh = Math.Min(38, row.Height);
        var mr = new Rect(row.Right - mapW, row.Y + (row.Height - mh) / 2, mapW, mh);
        Ui.Key(ctx, mr, "MAP " + (char)('A' + e.Tint), false, IsDown("map"), null, 9.5, true, null, false);
        AddZone(mr, "map");
    }

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        switch (id)
        {
            case "mode": vm.SetRep(Modes[arg].Rep); break;
            case "dual": vm.ToggleDual(); break;
            case "map": vm.CycleTint(); break;
            default: Drag(vm, id, arg, p, default); break;
        }
    }

    protected override void Drag(MainViewModel vm, string id, int arg, Point p, Vector delta)
    {
        if (id == "scale") vm.SetColorScale(10 + Ui.SliderValue(_scale, p) * 110);
        else if (id == "opacity") vm.SetColorOpacity(0.1 + Ui.SliderValue(_opacity, p) * 0.9);
    }
}

/// <summary>Measurement and annotation tools, with a results list when there is room.</summary>
public sealed class ToolBar : Surface
{
    static readonly (string Id, string Label)[] Tools =
    {
        ("select", "SELECT"), ("dist", "DIST"), ("ellipse", "ELLIPSE"), ("trace", "TRACE"),
        ("angle", "ANGLE"), ("text", "TEXT"), ("delete", "DELETE"), ("clear", "CLEAR"),
    };
    static readonly List<string> Lines = new();

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        Ui.Chassis(ctx, b);
        var inner = b.Deflate(new Thickness(8, 6, 8, 6));
        bool list = inner.Height >= 150 || (inner.Width >= 560 && inner.Height >= 96);
        Rect keys = inner, res = default;
        if (list)
        {
            if (inner.Width >= 560) { keys = new Rect(inner.X, inner.Y, inner.Width * 0.56, inner.Height); res = new Rect(keys.Right + 8, inner.Y, inner.Width - keys.Width - 8, inner.Height); }
            else { double kh = Math.Min(inner.Height * 0.55, 118); keys = new Rect(inner.X, inner.Y, inner.Width, kh); res = new Rect(inner.X, inner.Y + kh + 6, inner.Width, inner.Height - kh - 6); }
        }
        int rows = keys.Height >= 70 && keys.Width < 620 ? 2 : 1, cols = Tools.Length / rows;
        double kw = keys.Width / cols, khh = keys.Height / rows;
        for (int i = 0; i < Tools.Length; i++)
        {
            var r = new Rect(keys.X + (i % cols) * kw, keys.Y + (i / cols) * khh, kw, khh);
            bool act = i < 6, lit = act && vm.Tool == Tools[i].Id;
            bool enabled = act || vm.Measures.Count > 0;
            Ui.Key(ctx, r, Tools[i].Label, lit, IsDown("tool", i), Tools[i].Id, 9, enabled, null, act && r.Height >= 44);
            AddZone(r, "tool", i);
        }
        if (!list) return;

        Ui.Recess(ctx, res, 6);
        Lines.Clear();
        PanePainter.ResultLines(vm.Measures, Lines);
        foreach (var m in vm.Measures)
            if (m.Kind == MeasureKind.Text && m.Text.Length > 0) Lines.Add(m.Label.PadRight(3) + m.Text);
        if (Lines.Count == 0)
        {
            string hint = vm.E.Frozen ? "Pick a tool, then drag on the image." : "Choosing a tool freezes the image.";
            Skin.Draw(ctx, hint, Font.Sans, 10.5, Skin.WarmFaint, new Point(res.X + 10, res.Y + 9));
            return;
        }
        using var clip = ctx.PushClip(res.Deflate(3));
        double y = res.Y + 8, x = res.X + 10, lh = 14;
        int perCol = Math.Max(1, (int)((res.Height - 12) / lh));
        for (int i = 0; i < Lines.Count; i++)
        {
            int c = i / perCol;
            Skin.Draw(ctx, Lines[i], Font.Mono, 10.5, Skin.Caliper, new Point(x + c * 150, y + (i % perCol) * lh));
        }
    }

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        if (id != "tool") return;
        if (arg < 6) vm.SetTool(Tools[arg].Id);
        else if (arg == 6) vm.DeleteSelected();
        else vm.ClearMeasures();
    }
}

/// <summary>The five large rotary controls: gain, depth, frequency, dynamic range and focal position.</summary>
public sealed class KnobBank : Surface
{
    static readonly IBrush Body = Skin.Radial(0xFFEDE9F3, 0xFF8D86A6, 0.5, 0.5, 0.62, 0.36, 0.26);
    static readonly IBrush Top = Skin.Linear3(0xFFD9D4E4, 0xFFAFA8C2, 0xFF8F88A8, 0.5);
    static readonly IBrush Well = Skin.Radial(0xFF08040B, 0xFF1A0F20, 0.5, 0.5, 0.5);
    double _start, _acc;

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        Ui.Chassis(ctx, b);
        var inner = b.Deflate(new Thickness(6, 6, 6, 6));
        int n = vm.Knobs.Length;
        double cw = inner.Width / n;
        bool roomy = inner.Height >= 120;
        for (int i = 0; i < n; i++)
        {
            var k = vm.Knobs[i];
            var cell = new Rect(inner.X + i * cw, inner.Y, cw, inner.Height);
            double labelH = roomy ? 16 : 12, valueH = roomy ? 22 : 15;
            double r = Math.Min((cell.Width - 24) / 2, (cell.Height - labelH - valueH - 26) / 2);
            r = Math.Clamp(r, 9, 62);
            // label, knob and value form one group, centred in the cell
            double groupH = labelH + 2 * (r + 11) + valueH;
            double gy = cell.Y + Math.Max(0, (cell.Height - groupH) / 2);
            var c = new Point(cell.Center.X, gy + labelH + r + 11);
            bool down = IsDown("knob", i);
            double f = Math.Clamp(k.Fraction, 0, 1);

            double fs = cw < 74 ? 7.5 : 9;
            Skin.Draw(ctx, cw < 84 ? k.Short : k.Name, Font.SansBold, fs, Skin.WarmFaint, new Point(cell.Center.X, gy + 1), 0.5, 0);

            // illuminated scale
            int ticks = r > 30 ? 31 : 21;
            double a0 = Math.PI * 0.75, sweep = Math.PI * 1.5;
            for (int t = 0; t < ticks; t++)
            {
                double tf = t / (double)(ticks - 1), a = a0 + sweep * tf;
                bool on = tf <= f + 1e-6;
                double r0 = r + 4, r1 = r + (t % 5 == 0 ? 9.5 : 7.5);
                ctx.DrawLine(Skin.Pen(on ? Skin.Coral : Skin.Lav4, on ? 1.6 : 1.1),
                    new Point(c.X + Math.Cos(a) * r0, c.Y + Math.Sin(a) * r0), new Point(c.X + Math.Cos(a) * r1, c.Y + Math.Sin(a) * r1));
            }
            // body
            ctx.DrawEllipse(Well, null, c, r + 2.5, r + 2.5);
            ctx.DrawEllipse(Skin.Brush(0x66000000), null, new Point(c.X + 1, c.Y + r * 0.12 + 2), r, r);
            ctx.DrawEllipse(Body, Skin.Pen(0xFF1D1023, 1), c, r, r);
            double ang = a0 + sweep * f;
            if (r > 18)
            {
                // knurled rim turns with the value
                var rim = Skin.Pen(0x38241630, 1);
                for (int q = 0; q < 28; q++)
                {
                    double a = ang + q * Math.PI * 2 / 28;
                    ctx.DrawLine(rim, new Point(c.X + Math.Cos(a) * r * 0.8, c.Y + Math.Sin(a) * r * 0.8), new Point(c.X + Math.Cos(a) * r * 0.97, c.Y + Math.Sin(a) * r * 0.97));
                }
            }
            ctx.DrawEllipse(Top, Skin.Pen(0x55FFFFFF, 1), c, r * 0.74, r * 0.74);
            var i0 = new Point(c.X + Math.Cos(ang) * r * 0.3, c.Y + Math.Sin(ang) * r * 0.3);
            var i1 = new Point(c.X + Math.Cos(ang) * r * 0.66, c.Y + Math.Sin(ang) * r * 0.66);
            ctx.DrawLine(Skin.Pen(down ? 0x66FF6F61u : 0x33FF6F61u, Math.Max(4, r * 0.2)), i0, i1);
            ctx.DrawLine(Skin.Pen(Skin.Coral, Math.Max(1.8, r * 0.085)), i0, i1);

            string val = Skin.F(k.Get(), k.Format);
            double vy = Math.Min(cell.Bottom - 1, gy + groupH);
            if (roomy)
            {
                double vw = Skin.Measure(val, Font.MonoMed, 13.5), uw = Skin.Measure(k.Unit, Font.Mono, 9.5);
                double x0 = cell.Center.X - (vw + 4 + uw) / 2;
                Skin.Draw(ctx, val, Font.MonoMed, 13.5, Skin.Warm, new Point(x0, vy), 0, 1);
                Skin.Draw(ctx, k.Unit, Font.Mono, 9.5, Skin.WarmFaint, new Point(x0 + vw + 4, vy - 1.5), 0, 1);
            }
            else Skin.Draw(ctx, val, Font.MonoMed, 10.5, Skin.Warm, new Point(cell.Center.X, vy), 0.5, 1);
            AddZone(cell, "knob", i);
        }
    }

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        _start = vm.Knobs[arg].Get(); _acc = 0;
    }

    protected override void Drag(MainViewModel vm, string id, int arg, Point p, Vector delta)
    {
        var k = vm.Knobs[arg];
        _acc += delta.X - delta.Y;
        k.SetSnapped(_start + _acc / 190 * (k.Max() - k.Min()));
    }

    protected override bool Wheel(MainViewModel vm, string id, int arg, double delta)
    {
        var k = vm.Knobs[arg];
        k.SetSnapped(k.Get() + Math.Sign(delta) * k.Step());
        return true;
    }
}

/// <summary>The oversized freeze control with image and sequence capture.</summary>
public sealed class FreezePanel : Surface
{
    static readonly IBrush Off = Skin.Linear3(0xFFD9D4E4, 0xFFA8A1BC, 0xFF7F7899, 0.5);
    static readonly IBrush On = Skin.Linear3(0xFFFF9A8E, 0xFFFF6F61, 0xFFD9544A, 0.5);
    static readonly BoxShadows OnGlow = new(new BoxShadow { Blur = 22, Color = Skin.C(0x99FF6F61) });
    static readonly BoxShadows OffShadow = new(new BoxShadow { Blur = 8, OffsetY = 3, Color = Skin.C(0xAA000000) });

    public static void DrawFreeze(DrawingContext ctx, Rect r, bool frozen, bool down)
    {
        Ui.Recess(ctx, r, Math.Min(18, r.Height / 2.4));
        var cap = r.Deflate(5);
        if (down) cap = cap.Translate(new Vector(0, 1.5));
        double rad = Math.Min(14, cap.Height / 2.6);
        ctx.DrawRectangle(frozen ? On : Off, Skin.Pen(frozen ? 0xFF8E2F28 : 0xFF241630, 1), cap, rad, rad, frozen ? OnGlow : OffShadow);
        ctx.DrawRectangle(null, Skin.Pen(0x66FFFFFF, 1), cap.Deflate(1.5), rad - 1, rad - 1);
        uint ink = frozen ? 0xFF3A0F0B : Skin.Ink;
        bool tall = cap.Height >= 62;
        double s = tall ? Math.Min(30, cap.Height * 0.34) : Math.Min(18, cap.Height - 14);
        if (tall)
        {
            Icons.Draw(ctx, "freeze", new Point(cap.Center.X, cap.Center.Y - 9), s, ink);
            Skin.Draw(ctx, frozen ? "UNFREEZE" : "FREEZE", Font.SansBold, cap.Width < 110 ? 11 : 13, ink, new Point(cap.Center.X, cap.Center.Y + s / 2 - 2), 0.5, 0);
        }
        else if (cap.Width >= 92)
        {
            string t = frozen ? "LIVE" : "FREEZE";
            double tw = Skin.Measure(t, Font.SansBold, 11);
            double x0 = cap.Center.X - (s + 6 + tw) / 2;
            Icons.Draw(ctx, "freeze", new Point(x0 + s / 2, cap.Center.Y), s, ink);
            Skin.Draw(ctx, t, Font.SansBold, 11, ink, new Point(x0 + s + 6, cap.Center.Y), 0, 0.5);
        }
        else Icons.Draw(ctx, "freeze", cap.Center, s, ink);
    }

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        Ui.Chassis(ctx, b);
        var inner = b.Deflate(new Thickness(8, 8, 10, 8));
        double rowH = Math.Clamp(inner.Height * 0.2, 34, 50);
        var fr = new Rect(inner.X, inner.Y, inner.Width, inner.Height - 2 * rowH - 8);
        DrawFreeze(ctx, fr, vm.E.Frozen, IsDown("freeze"));
        AddZone(fr, "freeze");
        var row = new Rect(inner.X, fr.Bottom + 4, inner.Width, rowH);
        var a = new Rect(row.X, row.Y, row.Width / 2, row.Height);
        var c = new Rect(row.X + row.Width / 2, row.Y, row.Width / 2, row.Height);
        Ui.Key(ctx, a, "STORE", false, IsDown("store"), "store", 9, true, null, false); AddZone(a, "store");
        Ui.Key(ctx, c, "CLIP", false, IsDown("clip"), "clip", 9, true, null, false); AddZone(c, "clip");
        var rv = new Rect(inner.X, row.Bottom + 4, inner.Width, rowH);
        int n = vm.Exam.Items.Count;
        Ui.Key(ctx, rv, n > 0 ? "REVIEW · " + n : "REVIEW", false, IsDown("review"), "review", 10, true, null, false);
        AddZone(rv, "review");
    }

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        switch (id)
        {
            case "freeze": vm.ToggleFreeze(); break;
            case "store": vm.Store(false); break;
            case "clip": vm.Store(true); break;
            case "review": vm.OpenReview(); break;
        }
    }
}

/// <summary>Compact console: freeze, capture and the tabs of the retractable control panel.</summary>
public sealed class MiniBar : Surface
{
    static readonly string[] Tabs = { "IMAGE", "TGC", "MEASURE", "EXAM" };

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        Ui.Chassis(ctx, b);
        var inner = b.Deflate(new Thickness(5, 5, 5, 4));
        bool narrow = inner.Width < 470;
        double fw = inner.Width * (narrow ? 0.2 : 0.2), sw = inner.Width * (narrow ? 0.115 : 0.1);
        var fr = new Rect(inner.X, inner.Y, fw, inner.Height);
        FreezePanel.DrawFreeze(ctx, fr, vm.E.Frozen, IsDown("freeze")); AddZone(fr, "freeze");
        var st = new Rect(fr.Right + 2, inner.Y, sw, inner.Height);
        Ui.Key(ctx, st, narrow ? "" : "STORE", false, IsDown("store"), "store", 8.5, true, null, false); AddZone(st, "store");
        var cl = new Rect(st.Right, inner.Y, sw, inner.Height);
        Ui.Key(ctx, cl, narrow ? "" : "CLIP", false, IsDown("clip"), "clip", 8.5, true, null, false); AddZone(cl, "clip");
        double x = cl.Right + 6, tw = (inner.Right - x) / Tabs.Length;
        for (int i = 0; i < Tabs.Length; i++)
        {
            var r = new Rect(x + i * tw, inner.Y, tw, inner.Height);
            bool lit = vm.SheetOpen && vm.SheetTab == i;
            Ui.Key(ctx, r, narrow && i == 2 ? "MEAS" : Tabs[i], lit, IsDown("tab", i), null, narrow ? 9 : 10);
            AddZone(r, "tab", i);
        }
    }

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        switch (id)
        {
            case "freeze": vm.ToggleFreeze(); break;
            case "store": vm.Store(false); break;
            case "clip": vm.Store(true); break;
            case "tab": vm.SelectTab(arg); break;
        }
    }
}

/// <summary>Instrument identity, examination context and the non-clinical simulation notice.</summary>
public sealed class StatusStrip : Surface
{
    static readonly IBrush Back = Skin.Linear(0xFF341F3E, 0xFF261530);

    protected override void Paint(DrawingContext ctx, Rect b, MainViewModel vm)
    {
        ctx.FillRectangle(Back, b);
        ctx.FillRectangle(Skin.Brush(0xFF120916), new Rect(b.X, b.Bottom - 1, b.Width, 1));
        double cy = b.Center.Y - 0.5, x = b.X + 12;
        ctx.DrawEllipse(null, Skin.Pen(Skin.Coral, 1.8), new Point(x + 7, cy), 6.5, 6.5);
        ctx.DrawEllipse(Skin.Brush(Skin.Lav0), null, new Point(x + 7, cy), 2.2, 2.2);
        x += 21;
        x += Skin.Draw(ctx, "AUBERA", Font.SansBold, 13, Skin.Warm, new Point(x, cy), 0, 0.5).Width + 5;
        x += Skin.Draw(ctx, "S9", Font.Mono, 11.5, Skin.Lav1, new Point(x, cy + 0.5), 0, 0.5).Width + 14;

        bool wide = b.Width >= 900, mid = b.Width >= 560;
        double right = b.Right - 8;
        if (vm.Compact || !wide)
        {
            int n = vm.Exam.Items.Count;
            double rw = mid ? 104 : 74;
            var rv = new Rect(right - rw, b.Y + 3, rw, b.Height - 7);
            Ui.Key(ctx, rv, n > 0 ? "REVIEW · " + n : "REVIEW", false, IsDown("review"), null, 9.5, true, null, false);
            AddZone(rv, "review");
            right = rv.X - 8;
        }
        if (mid)
        {
            string clock = DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            right -= Skin.Draw(ctx, clock, Font.Mono, 11, Skin.WarmDim, new Point(right, cy), 1, 0.5).Width + 14;
        }
        string notice = wide ? "ILLUSTRATIVE SIMULATION · NOT FOR CLINICAL USE" : b.Width >= 430 ? "SIMULATION · NON-CLINICAL" : "SIMULATION";
        double nw = Skin.Measure(notice, Font.SansBold, 9) + 18;
        var nr = new Rect(Math.Round(right - nw), Math.Round(cy - 9.5), nw, 19);
        ctx.DrawRectangle(Skin.Brush(Skin.CoralFaint), Skin.Pen(Skin.CoralDim, 1), nr, 9.5, 9.5);
        Skin.Draw(ctx, notice, Font.SansBold, 9, Skin.Coral, nr.Center, 0.5, 0.5);
        right = nr.X - 14;

        if (wide)
        {
            string ctxText = vm.Exam.Subject + "  ·  ID " + vm.Exam.Id + "  ·  " + vm.E.Preset.Name + "  ·  " + vm.E.Probe.Model + " " + vm.E.Probe.Name.ToLowerInvariant();
            if (x + Skin.Measure(ctxText, Font.Sans, 11) < right)
                Skin.Draw(ctx, ctxText, Font.Sans, 11, Skin.WarmDim, new Point(x, cy), 0, 0.5);
        }
        else if (mid)
        {
            string ctxText = vm.E.Preset.Name + " · " + vm.E.Probe.Model;
            if (x + Skin.Measure(ctxText, Font.Sans, 11) < right)
                Skin.Draw(ctx, ctxText, Font.Sans, 11, Skin.WarmDim, new Point(x, cy), 0, 0.5);
        }
    }

    protected override void Press(MainViewModel vm, string id, int arg, Point p)
    {
        if (id == "review") vm.OpenReview();
    }
}
