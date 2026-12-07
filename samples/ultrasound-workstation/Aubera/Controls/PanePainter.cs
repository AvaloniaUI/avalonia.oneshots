using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Aubera.Sim;

namespace Aubera.Controls;

/// <summary>Where an imaging pane puts its image and trace, and the plane-to-screen calibration.</summary>
public struct PaneGeom
{
    public Rect Pane, View, Image, Trace;
    public double Scale, X0, Z0;
    public bool InfoCol;
    public Field F;

    public readonly Point ToScreen(Point cm) => new(Image.X + (cm.X - X0) * Scale, Image.Y + (cm.Y - Z0) * Scale);
    public readonly Point ToPlane(Point px) => new(X0 + (px.X - Image.X) / Scale, Z0 + (px.Y - Image.Y) / Scale);
    public readonly Point Beam(double u, double r) => ToScreen(F.BeamPoint(u, r));
    public readonly Point ClampPlane(Point p) => new(Math.Clamp(p.X, F.X0, F.X1), Math.Clamp(p.Y, Math.Max(0, F.Z0), F.Z1));
}

public struct PaneOpts
{
    public bool Mini;          // thumbnail: image and measurement geometry only
    public bool Handles;       // draw drag handles on the selected measurement
    public Measure? Selected;
    public double Zoom;        // 0 or 1 = fit
    public Vector Pan;
    public double Hide;        // fraction of the image still to be swept in (transducer change)
}

/// <summary>Paints an imaging pane: scan-converted image, rulers, cursors, traces, measurements and parameters.</summary>
public static class PanePainter
{
    static readonly IBrush Black = Skin.Brush(Skin.Black);
    static readonly RenderOptions HiQ = new() { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality };
    static readonly RenderOptions LoQ = new() { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality };
    static readonly IBrush[] GreyBars =
    {
        Skin.Linear(0xFFFFFBF0, 0xFF000000), Skin.Linear(0xFFF2FBFF, 0xFF000000), Skin.Linear(0xFFFFF5E0, 0xFF000000),
    };
    static readonly IBrush FlowBar = MakeFlowBar();
    static readonly IBrush Backing = Skin.Brush(0xB0000000);

    static IBrush MakeFlowBar()
    {
        var stops = new ImmutableGradientStop[9];
        for (int i = 0; i < 9; i++)
        {
            int idx = Math.Clamp(255 - i * 254 / 8, 1, 255);
            stops[i] = new ImmutableGradientStop(i / 8.0, Skin.C(idx == 128 ? 0xFF000000 : Palettes.Flow[idx]));
        }
        return new ImmutableLinearGradientBrush(stops, 1, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(0, 0, RelativeUnit.Relative), new RelativePoint(0, 1, RelativeUnit.Relative));
    }

    public static PaneGeom Layout(Rect pane, Shot s, in PaneOpts o)
    {
        bool mini = o.Mini;
        var f = s.F;
        bool info = !mini && pane.Width >= 560 && pane.Height >= 250;
        double padL = mini ? 2 : info ? 136 : 8, padT = mini ? 2 : info ? 10 : 24, padR = mini ? 2 : 46, padB = mini ? 2 : 24;
        var avail = new Rect(pane.X + padL, pane.Y + padT, Math.Max(8, pane.Width - padL - padR), Math.Max(8, pane.Height - padT - padB));
        Rect imgArea = avail, trace = default;
        if (s.Rep is Rep.M or Rep.Pw)
        {
            double gap = mini ? 3 : 16, ih = Math.Round(avail.Height * 0.47);
            imgArea = new Rect(avail.X, avail.Y, avail.Width, ih);
            trace = new Rect(avail.X, avail.Y + ih + gap, avail.Width, Math.Max(4, avail.Height - ih - gap));
        }
        double fw = f.X1 - f.X0, fh = f.Z1 - f.Z0;
        double sc = Math.Min(imgArea.Width / fw, imgArea.Height / fh);
        double w = fw * sc, h = fh * sc;
        var view = new Rect(imgArea.X + (imgArea.Width - w) / 2, imgArea.Y, w, h);
        var image = view;
        double z = o.Zoom <= 0 ? 1 : o.Zoom;
        if (z > 1.001)
        {
            // keep the image covering the view while panning
            double mx = Math.Max(0, (w * z - imgArea.Width) / 2), my = Math.Max(0, (h * z - imgArea.Height) / 2);
            double cx = imgArea.Center.X + Math.Clamp(o.Pan.X, -mx, mx), cy = imgArea.Center.Y + Math.Clamp(o.Pan.Y, -my, my);
            image = new Rect(cx - w * z / 2, cy - h * z / 2, w * z, h * z);
            view = imgArea.Intersect(image);
        }
        return new PaneGeom { Pane = pane, View = view, Image = image, Trace = trace, Scale = sc * z, X0 = f.X0, Z0 = f.Z0, InfoCol = info, F = f };
    }

    public static PaneGeom Draw(DrawingContext ctx, Rect pane, Shot s, in PaneOpts o)
    {
        var g = Layout(pane, s, o);
        var f = s.F;
        using var paneClip = ctx.PushClip(pane);
        ctx.FillRectangle(Black, pane);

        double hide = Math.Clamp(o.Hide, 0, 1);
        using (ctx.PushClip(new Rect(g.View.X, g.View.Y, g.View.Width, g.View.Height * (1 - hide))))
        using (ctx.PushRenderOptions(HiQ))
            ctx.DrawImage(s.Image, new Rect(0, 0, f.W, f.H), g.Image);

        DrawTrace(ctx, g, s, o.Mini);
        using (ctx.PushClip(g.View))
        {
            DrawCursors(ctx, g, s, o.Mini);
            if (!o.Mini && s.PresetKey == "cardiac" && g.View.Height > 150) DrawEcg(ctx, g, s);
        }
        if (o.Mini)
        {
            using (ctx.PushClip(g.View)) DrawMeasures(ctx, g, s.Measures, null, true, false);
            return g;
        }
        DrawRulers(ctx, g, s);
        DrawBars(ctx, g, s);
        DrawMeasures(ctx, g, s.Measures, o.Selected, false, o.Handles);
        DrawInfo(ctx, g, s);

        if (s.Frozen)
        {
            string t = s.FrameCount > 1 ? "FROZEN  " + (s.FrameIndex + 1).ToString("000") + "/" + s.FrameCount.ToString("000") : "FROZEN";
            double tw = Skin.Measure(t, Font.MonoMed, 10.5);
            var r = new Rect(g.View.Right - tw - 18, g.View.Y + 6, tw + 12, 17);
            ctx.DrawRectangle(Backing, Skin.Pen(Skin.CoralDim, 1), r, 3, 3);
            Skin.Draw(ctx, t, Font.MonoMed, 10.5, Skin.Coral, new Point(r.X + 6, r.Center.Y), 0, 0.5);
        }
        string wm = pane.Width >= 330 ? "SIMULATED IMAGE · NOT FOR DIAGNOSTIC USE" : "SIMULATED · NON-CLINICAL";
        Skin.Draw(ctx, wm, Font.SansBold, 8.5, Skin.ScreenFaint, new Point(pane.Center.X, pane.Bottom - 5), 0.5, 1);
        return g;
    }

    // ─────────────────────────────────────────────── rulers, bars, cursors

    static void DrawRulers(DrawingContext ctx, in PaneGeom g, Shot s)
    {
        var f = s.F;
        double x = Math.Round(g.View.Right) + 5.5;
        double major = f.Depth <= 6 ? 1 : f.Depth <= 12 ? 2 : 5, minor = f.Depth <= 6 ? 0.5 : 1;
        var penMaj = Skin.Pen(Skin.ScreenDim, 1);
        var penMin = Skin.Pen(Skin.ScreenFaint, 1);
        int n = (int)Math.Round(f.Depth / minor);
        for (int i = 0; i <= n; i++)
        {
            double z = i * minor;
            double y = Math.Round(g.Image.Y + (z - g.Z0) * g.Scale) + 0.5;
            if (y < g.View.Y - 1 || y > g.View.Bottom + 1) continue;
            bool maj = Math.Abs(z / major - Math.Round(z / major)) < 1e-6;
            ctx.DrawLine(maj ? penMaj : penMin, new Point(x, y), new Point(x + (maj ? 7 : 4), y));
            if (maj && g.Scale * major > 13) Skin.Draw(ctx, Skin.F(z, "0"), Font.Mono, 9.5, Skin.ScreenDim, new Point(x + 10, y), 0, 0.5);
        }
        double yf = g.Image.Y + (s.Focus - g.Z0) * g.Scale;
        if (yf >= g.View.Y && yf <= g.View.Bottom)
            Icons.Poly(ctx, Skin.Brush(Skin.Coral), new Point(x - 3.5, yf), new Point(x + 4.5, yf - 4.5), new Point(x + 4.5, yf + 4.5));

        if (g.Trace.Width < 1)
        {
            double fw = f.X1 - f.X0, step = fw <= 8 ? 1 : fw <= 20 ? 2 : 5;
            double yb = Math.Round(g.View.Bottom) + 4.5;
            for (double xc = Math.Ceiling(f.X0 / step) * step; xc <= f.X1 + 1e-6; xc += step)
            {
                double xs = Math.Round(g.Image.X + (xc - g.X0) * g.Scale) + 0.5;
                if (xs < g.View.X - 1 || xs > g.View.Right + 1) continue;
                bool centre = Math.Abs(xc) < 1e-6;
                ctx.DrawLine(centre ? penMaj : penMin, new Point(xs, yb), new Point(xs, yb + (centre ? 7 : 4)));
            }
        }

        // orientation marker: matches the dot on the probe in the anatomical reference
        var p = g.Beam(-1, 0);
        var mk = new Point(Math.Max(g.View.X + 7, p.X - 10), Math.Max(g.View.Y + 7, p.Y + 4));
        ctx.DrawEllipse(Skin.Brush(Skin.Coral), Skin.Pen(0xFF000000, 1), mk, 3.6, 3.6);
    }

    static void DrawBars(DrawingContext ctx, in PaneGeom g, Shot s)
    {
        var pane = g.Pane;
        if (pane.Height < 210) return;
        var edge = Skin.Pen(Skin.ScreenFaint, 1);
        var gb = new Rect(pane.Right - 12.5, pane.Y + 12.5, 6, 62);
        ctx.DrawRectangle(GreyBars[Math.Clamp(s.Tint, 0, 2)], edge, gb);
        if (s.Rep == Rep.Color && pane.Height >= 280)
        {
            var cb = new Rect(pane.Right - 12.5, pane.Y + 100.5, 6, 70);
            ctx.DrawRectangle(FlowBar, edge, cb);
            Skin.Draw(ctx, "+" + Skin.F(s.ColorScale, "0"), Font.Mono, 9, Skin.ScreenDim, new Point(pane.Right - 3, cb.Y - 2), 1, 1);
            Skin.Draw(ctx, "-" + Skin.F(s.ColorScale, "0"), Font.Mono, 9, Skin.ScreenDim, new Point(pane.Right - 3, cb.Bottom + 2), 1, 0);
            Skin.Draw(ctx, "cm/s", Font.Mono, 8.5, Skin.ScreenFaint, new Point(pane.Right - 3, cb.Bottom + 13), 1, 0);
        }
    }

    static void DrawCursors(DrawingContext ctx, in PaneGeom g, Shot s, bool mini)
    {
        var f = s.F;
        var dot = Skin.Pen(Skin.Caliper, mini ? 1 : 1.25, 1);
        if (s.Rep == Rep.M)
            ctx.DrawLine(dot, g.Beam(s.MLineU, 0), g.Beam(s.MLineU, f.Depth));
        else if (s.Rep == Rep.Pw)
        {
            Point a = g.Beam(s.GateU, 0), b = g.Beam(s.GateU, f.Depth);
            ctx.DrawLine(dot, a, b);
            double len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            if (len < 1) return;
            double dx = (b.X - a.X) / len, dy = (b.Y - a.Y) / len, w = mini ? 4 : 9;
            var solid = Skin.Pen(Skin.Coral, mini ? 1.2 : 1.8);
            for (int k = -1; k <= 1; k += 2)
            {
                var c = g.Beam(s.GateU, (s.GateR + k * 0.022) * f.Depth);
                ctx.DrawLine(solid, new Point(c.X - dy * w, c.Y + dx * w), new Point(c.X + dy * w, c.Y - dx * w));
            }
        }
        else if (s.Rep == Rep.Color)
        {
            var geo = new StreamGeometry();
            using (var k = geo.Open())
            {
                const int n = 14;
                k.BeginFigure(g.Beam(s.BoxU0, s.BoxR0 * f.Depth), false);
                for (int i = 1; i <= n; i++) k.LineTo(g.Beam(s.BoxU0 + (s.BoxU1 - s.BoxU0) * i / n, s.BoxR0 * f.Depth));
                for (int i = 0; i <= n; i++) k.LineTo(g.Beam(s.BoxU1 - (s.BoxU1 - s.BoxU0) * i / n, s.BoxR1 * f.Depth));
                k.EndFigure(true);
            }
            ctx.DrawGeometry(null, Skin.Pen(0xC0F2E3B8, 1), geo);
        }
    }

    static void DrawEcg(DrawingContext ctx, in PaneGeom g, Shot s)
    {
        double w = g.View.Width - 28, x0 = g.View.X + 14, yb = g.View.Bottom - 12, amp = 22, span = 3.2;
        int n = (int)Math.Clamp(w / 2.5, 20, 180);
        var geo = new StreamGeometry();
        Point last = default;
        using (var k = geo.Open())
        {
            for (int i = 0; i <= n; i++)
            {
                double t = s.T - span + span * i / n;
                double ph = t * s.HeartRate / 60;
                ph -= Math.Floor(ph);
                last = new Point(x0 + w * i / n, yb - Engine.Ecg(ph) * amp);
                if (i == 0) k.BeginFigure(last, false); else k.LineTo(last);
            }
            k.EndFigure(false);
        }
        ctx.DrawGeometry(null, Skin.Pen(0xD8F2E3B8, 1.1), geo);
        ctx.DrawEllipse(Skin.Brush(Skin.Coral), null, last, 2.4, 2.4);
        Skin.Draw(ctx, Skin.F(s.HeartRate, "0") + " bpm", Font.Mono, 9.5, Skin.ScreenDim, new Point(x0, yb - amp - 4), 0, 1);
    }

    static void DrawTrace(DrawingContext ctx, in PaneGeom g, Shot s, bool mini)
    {
        var r = g.Trace;
        if (r.Width < 8 || r.Height < 8 || s.Trace == null) return;
        int cols = s.Trace.PixelSize.Width, rows = s.Trace.PixelSize.Height;
        using (ctx.PushRenderOptions(LoQ))
            ctx.DrawImage(s.Trace, new Rect(0, 0, cols, rows), r);
        ctx.DrawRectangle(null, Skin.Pen(Skin.ScreenFaint, 1), new Rect(Math.Round(r.X) - 0.5, Math.Round(r.Y) - 0.5, Math.Round(r.Width) + 1, Math.Round(r.Height) + 1));
        if (s.TraceCursor >= 0 && s.Frozen)
        {
            double x = r.X + (s.TraceCursor + 1.0) / cols * r.Width;
            ctx.DrawLine(Skin.Pen(Skin.Coral, 1), new Point(x, r.Y), new Point(x, r.Bottom));
        }
        if (mini) return;
        double xr = r.Right + 5.5;
        var tick = Skin.Pen(Skin.ScreenDim, 1);
        if (s.Rep == Rep.Pw)
        {
            double scale = s.ColorScale * 2.4;
            ctx.DrawLine(Skin.Pen(0x70F2E3B8, 1), new Point(r.X, Math.Round(r.Center.Y) + 0.5), new Point(r.Right, Math.Round(r.Center.Y) + 0.5));
            for (int i = 0; i <= 4; i++)
            {
                double y = Math.Round(r.Y + r.Height * i / 4) + 0.5;
                ctx.DrawLine(tick, new Point(xr, y), new Point(xr + (i % 2 == 0 ? 7 : 4), y));
            }
            Skin.Draw(ctx, Skin.F(scale, "0"), Font.Mono, 9.5, Skin.ScreenDim, new Point(xr + 10, r.Y), 0, 0);
            Skin.Draw(ctx, "0", Font.Mono, 9.5, Skin.ScreenDim, new Point(xr + 10, r.Center.Y), 0, 0.5);
            Skin.Draw(ctx, "cm/s", Font.Mono, 8.5, Skin.ScreenFaint, new Point(xr + 10, r.Bottom), 0, 1);
            if (!g.InfoCol)
            {
                double ri = s.PwPsv > 1 ? (s.PwPsv - s.PwEdv) / s.PwPsv : 0;
                string t = "PSV " + Skin.F(s.PwPsv, "0") + "  EDV " + Skin.F(s.PwEdv, "0") + "  RI " + Skin.F(ri, "0.00");
                Skin.Draw(ctx, t, Font.Mono, 9.5, Skin.Caliper, new Point(r.X, r.Y - 2), 0, 1);
            }
        }
        else
        {
            double major = s.F.Depth <= 6 ? 1 : s.F.Depth <= 12 ? 2 : 5;
            for (double z = 0; z <= s.F.Depth + 1e-6; z += major)
            {
                double y = Math.Round(r.Y + r.Height * z / s.F.Depth) + 0.5;
                ctx.DrawLine(tick, new Point(xr, y), new Point(xr + 6, y));
                if (r.Height / s.F.Depth * major > 13) Skin.Draw(ctx, Skin.F(z, "0"), Font.Mono, 9.5, Skin.ScreenDim, new Point(xr + 10, y), 0, 0.5);
            }
            // one-second time marks along the sweep (two columns per frame at thirty frames a second)
            for (int i = 1; i < 6; i++)
            {
                double x = Math.Round(r.X + r.Width * i / 6) + 0.5;
                ctx.DrawLine(Skin.Pen(Skin.ScreenFaint, 1), new Point(x, r.Bottom + 1), new Point(x, r.Bottom + 5));
            }
        }
    }

    // ─────────────────────────────────────────────── parameters

    static readonly List<string> Lines = new();

    public static void ResultLines(List<Measure> list, List<string> into)
    {
        foreach (var m in list)
        {
            switch (m.Kind)
            {
                case MeasureKind.Distance: into.Add(m.Label.PadRight(3) + Skin.F(m.Length, "0.00") + " cm"); break;
                case MeasureKind.Angle: into.Add(m.Label.PadRight(3) + Skin.F(m.AngleDeg, "0.0") + "°"); break;
                case MeasureKind.Ellipse:
                case MeasureKind.Trace:
                    if (m.Open) break;
                    into.Add(m.Label.PadRight(3) + "C " + Skin.F(m.Perimeter, "0.00") + " cm");
                    into.Add("   A " + Skin.F(m.Area, "0.00") + " cm²");
                    break;
            }
        }
    }

    static void DrawInfo(DrawingContext ctx, in PaneGeom g, Shot s)
    {
        var pane = g.Pane;
        Lines.Clear();
        ResultLines(s.Measures, Lines);
        if (g.InfoCol)
        {
            double x = pane.X + 12, y = pane.Y + 10, xr = x + 108;
            Skin.Draw(ctx, s.ModeName, Font.SansBold, 10, Skin.Coral, new Point(x, y)); y += 17;
            Skin.Draw(ctx, s.ProbeModel, Font.MonoMed, 12.5, Skin.ScreenText, new Point(x, y)); y += 16;
            Skin.Draw(ctx, s.PresetName, Font.Sans, 11, Skin.ScreenDim, new Point(x, y)); y += 22;
            void Row(string k, string v)
            {
                Skin.Draw(ctx, k, Font.Mono, 10, Skin.ScreenFaint, new Point(x, y));
                Skin.Draw(ctx, v, Font.Mono, 10, Skin.ScreenText, new Point(xr, y), 1, 0);
                y += 13.5;
            }
            Row("FRQ", Skin.F(s.Freq) + " MHz");
            Row("GN", Skin.F(s.Gain, "0") + " dB");
            Row("DR", Skin.F(s.DynRange, "0") + " dB");
            Row("DEP", Skin.F(s.F.Depth) + " cm");
            Row("FOC", Skin.F(s.Focus, "0.0#") + " cm");
            Row("FR", s.Frozen ? "--" : Skin.F(s.Fps, "0") + " Hz");
            if (s.Rep == Rep.Color)
            {
                y += 5;
                Row("SCL", "±" + Skin.F(s.ColorScale, "0") + " cm/s");
                Row("OPA", Skin.F(s.ColorOpacity * 100, "0") + " %");
            }
            if (s.Rep == Rep.Pw)
            {
                y += 5;
                double ri = s.PwPsv > 1 ? (s.PwPsv - s.PwEdv) / s.PwPsv : 0;
                Row("PSV", Skin.F(s.PwPsv, "0") + " cm/s");
                Row("EDV", Skin.F(s.PwEdv, "0") + " cm/s");
                Row("RI", Skin.F(ri, "0.00"));
            }
            y += 8;
            for (int i = 0; i < Lines.Count && y < pane.Bottom - 34; i++)
            {
                Skin.Draw(ctx, Lines[i], Font.Mono, 10, Skin.Caliper, new Point(x, y));
                y += 13.5;
            }
        }
        else
        {
            string t = s.ModeShort + " · " + s.ProbeModel + " · " + Skin.F(s.Freq) + "M · G" + Skin.F(s.Gain, "0") + " · DR" + Skin.F(s.DynRange, "0") + " · " + Skin.F(s.F.Depth) + "cm";
            double fs = 10;
            while (fs > 8 && Skin.Measure(t, Font.Mono, fs) > pane.Width - 16) fs -= 0.5;
            Skin.Draw(ctx, t, Font.Mono, fs, Skin.ScreenDim, new Point(pane.X + 8, pane.Y + 6));
            int n = Math.Min(Lines.Count, 6);
            if (n > 0)
            {
                double lh = 12.5, wmax = 0;
                for (int i = 0; i < n; i++) wmax = Math.Max(wmax, Skin.Measure(Lines[i], Font.Mono, 9.5));
                double yb = g.View.Bottom - 6 - (s.PresetKey == "cardiac" ? 44 : 0);
                var r = new Rect(g.View.X + 6, yb - n * lh - 4, wmax + 10, n * lh + 6);
                ctx.DrawRectangle(Backing, null, r, 3, 3);
                for (int i = 0; i < n; i++)
                    Skin.Draw(ctx, Lines[i], Font.Mono, 9.5, Skin.Caliper, new Point(r.X + 5, r.Y + 3 + i * lh));
            }
        }
    }

    // ─────────────────────────────────────────────── measurements

    public static Rect TextRect(in PaneGeom g, Measure m)
    {
        var p = g.ToScreen(m.Pts[m.Pts.Count > 1 ? 1 : 0]);
        string t = m.Text.Length == 0 ? "…" : m.Text;
        double w = Skin.Measure(t, Font.Sans, 12) + 12;
        return new Rect(p.X, p.Y - 10, w, 20);
    }

    static void Mark(DrawingContext ctx, Point p, uint col, bool mini)
    {
        double r = mini ? 3 : 5.5;
        if (!mini) Icons.Cross(ctx, Skin.Pen(0xC0000000, 3.2), p, r);
        Icons.Cross(ctx, Skin.Pen(col, mini ? 1 : 1.3), p, r);
    }

    static void Tag(DrawingContext ctx, in PaneGeom g, string text, Point anchor, uint col)
    {
        double w = Skin.Measure(text, Font.MonoMed, 10.5) + 10, h = 17;
        double x = anchor.X + 14, y = anchor.Y - 26;
        var lim = g.Pane.Deflate(4);
        if (x + w > lim.Right) x = anchor.X - 14 - w;
        if (y < lim.Y) y = anchor.Y + 12;
        x = Math.Clamp(x, lim.X, Math.Max(lim.X, lim.Right - w));
        var r = new Rect(Math.Round(x), Math.Round(y), w, h);
        var near = new Point(Math.Clamp(anchor.X, r.X, r.Right), Math.Clamp(anchor.Y, r.Y, r.Bottom));
        ctx.DrawLine(Skin.Pen(Skin.WithAlpha(col, 0.75), 1, 1), anchor, near);
        ctx.DrawRectangle(Backing, null, r, 3, 3);
        Skin.Draw(ctx, text, Font.MonoMed, 10.5, col, new Point(r.X + 5, r.Center.Y), 0, 0.5);
    }

    static void Handle(DrawingContext ctx, Point p)
    {
        var r = new Rect(Math.Round(p.X) - 4.5, Math.Round(p.Y) - 4.5, 9, 9);
        ctx.DrawRectangle(Skin.Brush(0x90000000), Skin.Pen(Skin.Coral, 1.2), r, 1.5, 1.5);
    }

    public static void DrawMeasures(DrawingContext ctx, in PaneGeom g, List<Measure> list, Measure? selected, bool mini, bool handles)
    {
        foreach (var m in list)
        {
            if (m.Pts.Count == 0) continue;
            bool sel = m == selected && !mini;
            uint col = sel ? Skin.Coral : Skin.Caliper;
            var dot = Skin.Pen(col, mini ? 1 : 1.3, 1);
            var solid = Skin.Pen(col, mini ? 1 : 1.2);
            switch (m.Kind)
            {
                case MeasureKind.Distance:
                {
                    Point a = g.ToScreen(m.Pts[0]), b = g.ToScreen(m.Pts[1]);
                    ctx.DrawLine(dot, a, b);
                    Mark(ctx, a, col, mini); Mark(ctx, b, col, mini);
                    if (!mini) Tag(ctx, g, m.Label + "  " + m.ShortValue, b, col);
                    break;
                }
                case MeasureKind.Ellipse:
                {
                    m.EllipseAxes(out var c, out var ea, out var eb, out var ang);
                    double ca = Math.Cos(ang), sa = Math.Sin(ang);
                    var geo = new StreamGeometry();
                    using (var k = geo.Open())
                    {
                        const int n = 64;
                        for (int i = 0; i < n; i++)
                        {
                            double t = i * 2 * Math.PI / n, ex = Math.Cos(t) * ea, ey = Math.Sin(t) * eb;
                            var p = g.ToScreen(new Point(c.X + ex * ca - ey * sa, c.Y + ex * sa + ey * ca));
                            if (i == 0) k.BeginFigure(p, false); else k.LineTo(p);
                        }
                        k.EndFigure(true);
                    }
                    ctx.DrawGeometry(null, dot, geo);
                    Point a = g.ToScreen(m.Pts[0]), b = g.ToScreen(m.Pts[1]);
                    Mark(ctx, a, col, mini); Mark(ctx, b, col, mini);
                    if (!mini)
                    {
                        if (m.Pts.Count > 2) Mark(ctx, g.ToScreen(m.Pts[2]), col, true);
                        Tag(ctx, g, m.Label + "  " + m.ShortValue, b, col);
                    }
                    break;
                }
                case MeasureKind.Trace:
                {
                    if (m.Pts.Count >= 2)
                    {
                        var geo = new StreamGeometry();
                        using (var k = geo.Open())
                        {
                            k.BeginFigure(g.ToScreen(m.Pts[0]), false);
                            for (int i = 1; i < m.Pts.Count; i++) k.LineTo(g.ToScreen(m.Pts[i]));
                            k.EndFigure(!m.Open);
                        }
                        ctx.DrawGeometry(null, dot, geo);
                    }
                    Mark(ctx, g.ToScreen(m.Pts[0]), col, mini);
                    if (!mini && !m.Open) Tag(ctx, g, m.Label + "  " + m.ShortValue, g.ToScreen(m.Pts[0]), col);
                    break;
                }
                case MeasureKind.Angle:
                {
                    Point v = g.ToScreen(m.Pts[0]), a = g.ToScreen(m.Pts[1]), b = g.ToScreen(m.Pts[2]);
                    ctx.DrawLine(solid, v, a); ctx.DrawLine(solid, v, b);
                    double a0 = Math.Atan2(a.Y - v.Y, a.X - v.X), a1 = Math.Atan2(b.Y - v.Y, b.X - v.X);
                    double d = a1 - a0;
                    while (d > Math.PI) d -= 2 * Math.PI;
                    while (d < -Math.PI) d += 2 * Math.PI;
                    if (!mini) Icons.Arc(ctx, dot, v, 22, a0, a0 + d);
                    Mark(ctx, a, col, mini); Mark(ctx, b, col, mini);
                    if (!mini) Tag(ctx, g, m.Label + "  " + m.ShortValue, v, col);
                    break;
                }
                case MeasureKind.Text:
                {
                    var a = g.ToScreen(m.Pts[0]);
                    if (mini) { ctx.DrawEllipse(Skin.Brush(col), null, a, 2, 2); break; }
                    var r = TextRect(g, m);
                    var near = new Point(Math.Clamp(a.X, r.X, r.Right), Math.Clamp(a.Y, r.Y, r.Bottom));
                    ctx.DrawLine(Skin.Pen(Skin.WithAlpha(col, 0.8), 1, 1), a, near);
                    ctx.DrawEllipse(Skin.Brush(col), Skin.Pen(0xC0000000, 1), a, 3, 3);
                    ctx.DrawRectangle(Backing, sel ? Skin.Pen(Skin.CoralDim, 1) : null, r, 3, 3);
                    Skin.Draw(ctx, m.Text.Length == 0 ? "…" : m.Text, Font.Sans, 12, sel ? Skin.Coral : Skin.Warm, new Point(r.X + 6, r.Center.Y), 0, 0.5);
                    break;
                }
            }
            if (sel && handles && m.Kind != MeasureKind.Trace && m.Kind != MeasureKind.Text)
                foreach (var p in m.Pts) Handle(ctx, g.ToScreen(p));
        }
    }
}

/// <summary>Creates measurements with the active tool and drags their handles. Shared by the live screen and the review inspector.</summary>
public sealed class MeasureEditor
{
    Measure? _m;
    List<Measure>? _list;
    int _pt;
    bool _creating, _moved;
    double _b = -1, _sign = 1;
    Point _press, _lastPlane;

    public bool Active => _m != null;

    static double D(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    static int Hit(Measure m, Point px, in PaneGeom g)
    {
        if (m.Pts.Count == 0) return -1;
        if (m.Kind == MeasureKind.Text)
        {
            if (PanePainter.TextRect(g, m).Inflate(4).Contains(px)) return 1;
            return D(g.ToScreen(m.Pts[0]), px) < 12 ? 0 : -1;
        }
        if (m.Kind == MeasureKind.Trace)
        {
            for (int i = 0; i < m.Pts.Count; i++)
                if (D(g.ToScreen(m.Pts[i]), px) < 9) return 100;
            return -1;
        }
        int best = -1; double bd = 14;
        for (int i = m.Pts.Count - 1; i >= 0; i--)
        {
            double d = D(g.ToScreen(m.Pts[i]), px);
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    /// <summary>Starts dragging an existing handle, or creates a measurement with the given tool. False if nothing was hit.</summary>
    public bool Press(List<Measure> list, ref Measure? selected, string tool, Point px, in PaneGeom g)
    {
        _moved = false; _press = px; _list = list;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            int h = Hit(list[i], px, g);
            if (h < 0) continue;
            _m = list[i]; _pt = h; _creating = false; selected = _m;
            _lastPlane = g.ToPlane(px);
            if (_m.Kind == MeasureKind.Ellipse)
            {
                _m.EllipseAxes(out var c, out _, out _b, out var ang);
                double nx = -Math.Sin(ang), ny = Math.Cos(ang);
                _sign = _m.Pts.Count > 2 && (_m.Pts[2].X - c.X) * nx + (_m.Pts[2].Y - c.Y) * ny < 0 ? -1 : 1;
            }
            return true;
        }
        if (tool == "select" || !g.View.Contains(px)) { _m = null; return false; }
        var kind = tool switch
        {
            "dist" => MeasureKind.Distance, "ellipse" => MeasureKind.Ellipse, "trace" => MeasureKind.Trace,
            "angle" => MeasureKind.Angle, _ => MeasureKind.Text,
        };
        var p = g.ClampPlane(g.ToPlane(px));
        var m = new Measure { Kind = kind, Label = ViewModels.MainViewModel.NextLabel(kind, list) };
        switch (kind)
        {
            case MeasureKind.Distance: m.Pts.Add(p); m.Pts.Add(p); _pt = 1; break;
            case MeasureKind.Ellipse: m.Pts.Add(p); m.Pts.Add(p); m.Pts.Add(p); _pt = 1; _b = -1; _sign = 1; break;
            case MeasureKind.Trace: m.Pts.Add(p); m.Open = true; _pt = -1; break;
            case MeasureKind.Angle: m.Pts.Add(p); m.Pts.Add(p); m.Pts.Add(p); _pt = 1; break;
            default:
                m.Pts.Add(p);
                m.Pts.Add(g.ToPlane(new Point(Math.Min(px.X + 30, g.Pane.Right - 90), Math.Max(px.Y - 30, g.Pane.Y + 16))));
                _pt = -1;
                break;
        }
        list.Add(m);
        _m = m; _creating = true; selected = m;
        return true;
    }

    void FixEllipse(Measure m, double b)
    {
        m.EllipseAxes(out var c, out var a, out _, out var ang);
        if (b < 0) b = a * 0.6;
        m.Pts[2] = new Point(c.X - Math.Sin(ang) * b * _sign, c.Y + Math.Cos(ang) * b * _sign);
    }

    public void Drag(Point px, in PaneGeom g)
    {
        if (_m is not { } m) return;
        if (D(px, _press) > 4) _moved = true;
        var raw = g.ToPlane(px);
        var p = g.ClampPlane(raw);
        switch (m.Kind)
        {
            case MeasureKind.Distance:
                m.Pts[_pt] = p;
                break;
            case MeasureKind.Ellipse:
                if (_pt < 2) { m.Pts[_pt] = p; FixEllipse(m, _b); }
                else
                {
                    m.EllipseAxes(out var c, out _, out _, out var ang);
                    double nx = -Math.Sin(ang), ny = Math.Cos(ang);
                    double d = (p.X - c.X) * nx + (p.Y - c.Y) * ny;
                    _sign = d < 0 ? -1 : 1; _b = Math.Abs(d);
                    m.Pts[2] = new Point(c.X + nx * d, c.Y + ny * d);
                }
                break;
            case MeasureKind.Trace:
                if (m.Open)
                {
                    if (D(g.ToScreen(m.Pts[^1]), px) >= 3.5) m.Pts.Add(p);
                }
                else
                {
                    double dx = raw.X - _lastPlane.X, dy = raw.Y - _lastPlane.Y;
                    for (int i = 0; i < m.Pts.Count; i++) m.Pts[i] = new Point(m.Pts[i].X + dx, m.Pts[i].Y + dy);
                }
                break;
            case MeasureKind.Angle:
                m.Pts[_pt] = p;
                if (_creating)
                {
                    double dx = p.X - m.Pts[0].X, dy = p.Y - m.Pts[0].Y, ca = Math.Cos(-0.87), sa = Math.Sin(-0.87);
                    m.Pts[2] = g.ClampPlane(new Point(m.Pts[0].X + dx * ca - dy * sa, m.Pts[0].Y + dx * sa + dy * ca));
                }
                break;
            case MeasureKind.Text:
                if (_pt == 0) m.Pts[0] = p;
                else if (_pt == 1)
                {
                    double dx = raw.X - _lastPlane.X, dy = raw.Y - _lastPlane.Y;
                    m.Pts[1] = new Point(m.Pts[1].X + dx, m.Pts[1].Y + dy);
                }
                break;
        }
        _lastPlane = raw;
    }

    /// <summary>Ends the gesture. Returns a text annotation that now needs its wording entered or edited.</summary>
    public Measure? Release(in PaneGeom g)
    {
        var m = _m;
        _m = null;
        if (m == null) return null;
        var f = g.F;
        double len = (f.X1 - f.X0) * 0.22;
        if (_creating)
        {
            switch (m.Kind)
            {
                case MeasureKind.Distance:
                    if (!_moved) m.Pts[1] = g.ClampPlane(new Point(m.Pts[0].X + len, m.Pts[0].Y));
                    break;
                case MeasureKind.Ellipse:
                    if (!_moved) { m.Pts[1] = g.ClampPlane(new Point(m.Pts[0].X + len, m.Pts[0].Y)); _b = -1; FixEllipse(m, -1); }
                    break;
                case MeasureKind.Trace:
                    m.Open = false;
                    if (m.Pts.Count < 4) _list?.Remove(m);
                    break;
                case MeasureKind.Angle:
                    if (!_moved)
                    {
                        m.Pts[1] = g.ClampPlane(new Point(m.Pts[0].X + len, m.Pts[0].Y));
                        m.Pts[2] = g.ClampPlane(new Point(m.Pts[0].X + len * 0.64, m.Pts[0].Y - len * 0.76));
                    }
                    break;
                case MeasureKind.Text:
                    return m;
            }
            return null;
        }
        return m.Kind == MeasureKind.Text && !_moved && _pt == 1 ? m : null;
    }
}
