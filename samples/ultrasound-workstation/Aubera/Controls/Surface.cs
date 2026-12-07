using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Aubera.ViewModels;

namespace Aubera.Controls;

/// <summary>
/// Base class for the custom-drawn parts of the console. A surface paints itself from the view
/// model and declares hit zones while painting; pointer input is routed to the zone under it.
/// </summary>
public abstract class Surface : Control
{
    struct Zone { public Rect R; public string Id; public int Arg; }

    readonly List<Zone> _zones = new();
    protected string? Hot;
    protected int HotArg;
    protected Point PressPt, LastPt;
    protected bool Moved;

    public MainViewModel? Vm => DataContext as MainViewModel;

    protected Surface() { ClipToBounds = true; }

    protected void AddZone(Rect r, string id, int arg = 0) => _zones.Add(new Zone { R = r, Id = id, Arg = arg });
    protected bool IsDown(string id, int arg = 0) => Hot == id && HotArg == arg;

    public sealed override void Render(DrawingContext ctx)
    {
        _zones.Clear();
        var b = new Rect(Bounds.Size);
        if (Vm is not { } vm || b.Width < 8 || b.Height < 8) return;
        Paint(ctx, b, vm);
    }

    protected abstract void Paint(DrawingContext ctx, Rect b, MainViewModel vm);
    protected virtual void Press(MainViewModel vm, string id, int arg, Point p) { }
    protected virtual void Drag(MainViewModel vm, string id, int arg, Point p, Vector delta) { }
    protected virtual void Release(MainViewModel vm, string id, int arg, Point p, bool click) { }
    protected virtual bool Wheel(MainViewModel vm, string id, int arg, double delta) => false;

    bool Find(Point p, out Zone z)
    {
        for (int i = _zones.Count - 1; i >= 0; i--)
            if (_zones[i].R.Contains(p)) { z = _zones[i]; return true; }
        z = default;
        return false;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Vm is not { } vm) return;
        var p = e.GetPosition(this);
        if (!Find(p, out var z)) return;
        Hot = z.Id; HotArg = z.Arg; PressPt = LastPt = p; Moved = false;
        e.Pointer.Capture(this);
        e.Handled = true;
        Press(vm, z.Id, z.Arg, p);
        vm.Bump();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Hot == null || Vm is not { } vm) return;
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - PressPt.X) + Math.Abs(p.Y - PressPt.Y) > 6) Moved = true;
        Drag(vm, Hot, HotArg, p, p - LastPt);
        LastPt = p;
        vm.Bump();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Hot == null || Vm is not { } vm) return;
        var p = e.GetPosition(this);
        string id = Hot; int arg = HotArg;
        Hot = null;
        e.Pointer.Capture(null);
        Release(vm, id, arg, p, !Moved);
        vm.Bump();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (Hot == null) return;
        Hot = null;
        Vm?.Bump();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Vm is not { } vm) return;
        if (Find(e.GetPosition(this), out var z) && Wheel(vm, z.Id, z.Arg, e.Delta.Y))
        {
            e.Handled = true;
            vm.Bump();
        }
    }
}

/// <summary>Shared widget painting: chassis surfaces, recesses, illuminated keys, recessed sliders.</summary>
public static class Ui
{
    static readonly IBrush ChassisBrush = Skin.Linear3(Skin.ChassisHi, Skin.Chassis, Skin.ChassisLo, 0.35);
    static readonly IBrush RecessBrush = Skin.Linear(0xFF0E0712, Skin.Recess);
    static readonly IBrush KeyOff = Skin.Linear(0xFF51486B, 0xFF3A3254);
    static readonly IBrush KeyOffDown = Skin.Linear(0xFF3A3254, 0xFF443C5E);
    static readonly IBrush KeyOn = Skin.Linear(0xFFE4DFEC, 0xFFB3ACC6);
    static readonly IBrush KeyOnDown = Skin.Linear(0xFFC4BDD4, 0xFFD3CEDF);
    static readonly IBrush CapBrush = Skin.Linear3(0xFFE0DBEA, 0xFFB5AEC8, 0xFF8D86A6, 0.45);
    static readonly IBrush TrackFill = Skin.Linear(Skin.CoralDim, Skin.Coral, 0, 0, 1, 0);
    static readonly BoxShadows Glow = new(new BoxShadow { Blur = 12, Spread = 0, Color = Skin.C(0x77FF6F61) });
    static readonly BoxShadows KeyShadow = new(new BoxShadow { Blur = 4, OffsetY = 2, Color = Skin.C(0x88000000) });
    static readonly BoxShadows Inset = new(new BoxShadow { Blur = 6, OffsetY = 2, IsInset = true, Color = Skin.C(0xCC000000) });

    /// <summary>Aubergine instrument surface with a fine seam along the top edge.</summary>
    public static void Chassis(DrawingContext ctx, Rect b, bool seamTop = true)
    {
        ctx.FillRectangle(ChassisBrush, b);
        if (seamTop)
        {
            ctx.FillRectangle(Skin.Brush(0xFF120916), new Rect(b.X, b.Y, b.Width, 1));
            ctx.FillRectangle(Skin.Brush(0x22FFFFFF), new Rect(b.X, b.Y + 1, b.Width, 1));
        }
    }

    /// <summary>Dark well set into the chassis.</summary>
    public static void Recess(DrawingContext ctx, Rect r, double radius = 8)
    {
        ctx.DrawRectangle(RecessBrush, null, r, radius, radius, Inset);
        ctx.DrawRectangle(null, Skin.Pen(0x30FFFFFF, 1), new Rect(r.X + 0.5, r.Y + 1.5, r.Width - 1, r.Height - 1), radius, radius);
        ctx.DrawRectangle(null, Skin.Pen(0xFF0A050D, 1), new Rect(r.X + 0.5, r.Y + 0.5, r.Width - 1, r.Height - 1), radius, radius);
    }

    /// <summary>Illuminated key. Lit keys carry a bright lavender cap and a coral indicator.</summary>
    public static void Key(DrawingContext ctx, Rect r, string label, bool lit, bool down, string? icon = null,
        double size = 10.5, bool enabled = true, string? sub = null, bool led = true)
    {
        var k = r.Deflate(2);
        if (k.Width < 6 || k.Height < 6) return;
        double rad = Math.Min(7, k.Height / 3);
        using var op = ctx.PushOpacity(enabled ? 1 : 0.42);
        if (down) k = k.Translate(new Vector(0, 1));
        ctx.DrawRectangle(lit ? (down ? KeyOnDown : KeyOn) : (down ? KeyOffDown : KeyOff), null, k, rad, rad, lit ? Glow : KeyShadow);
        ctx.DrawRectangle(null, Skin.Pen(lit ? 0x66FFFFFFu : 0x26FFFFFFu, 1), new Rect(k.X + 0.5, k.Y + 0.5, k.Width - 1, k.Height - 1), rad, rad);
        uint ink = lit ? Skin.Ink : Skin.Lav0;
        if (led && k.Height >= 26)
        {
            var l = new Rect(k.Center.X - 7, k.Y + 4, 14, 3);
            ctx.DrawRectangle(Skin.Brush(lit ? Skin.Coral : 0xFF2A2238), null, l, 1.5, 1.5);
        }
        double cy = k.Center.Y + (led && k.Height >= 26 ? 2 : 0);
        bool hasLabel = !string.IsNullOrEmpty(label);
        if (icon != null)
        {
            bool stack = hasLabel && k.Height >= 40;
            bool side = hasLabel && !stack && k.Width >= 78;
            double s = Math.Min(stack ? k.Height - 26 : k.Height - 14, 20);
            s = Math.Min(s, k.Width - 10);
            if (stack)
            {
                Icons.Draw(ctx, icon, new Point(k.Center.X, cy - 6), s, ink);
                Skin.Draw(ctx, label, Font.SansBold, Math.Min(size, 9.5), ink, new Point(k.Center.X, k.Bottom - 5), 0.5, 1);
            }
            else if (side)
            {
                double tw = Skin.Measure(label, Font.SansBold, size);
                double x0 = k.Center.X - (s + 6 + tw) / 2;
                Icons.Draw(ctx, icon, new Point(x0 + s / 2, cy), s, ink);
                Skin.Draw(ctx, label, Font.SansBold, size, ink, new Point(x0 + s + 6, cy), 0, 0.5);
            }
            else Icons.Draw(ctx, icon, new Point(k.Center.X, cy), s, ink);
            return;
        }
        double fs = size;
        while (fs > 7.5 && Skin.Measure(label, Font.SansBold, fs) > k.Width - 6) fs -= 0.5;
        if (sub != null && k.Height >= 38)
        {
            Skin.Draw(ctx, label, Font.SansBold, fs, ink, new Point(k.Center.X, cy - 1), 0.5, 1);
            Skin.Draw(ctx, sub, Font.Mono, 9, lit ? Skin.InkDim : Skin.Lav2, new Point(k.Center.X, cy + 1), 0.5, 0);
        }
        else Skin.Draw(ctx, label, Font.SansBold, fs, ink, new Point(k.Center.X, cy), 0.5, 0.5);
    }

    /// <summary>Recessed horizontal slider. Returns the track rectangle for hit testing.</summary>
    public static Rect Slider(DrawingContext ctx, Rect r, double t, string label, string value, bool down)
    {
        t = Math.Clamp(t, 0, 1);
        double th = Math.Min(12, Math.Max(8, r.Height - 22));
        // caption and track stay together, centred when the row is taller than they need
        double blockH = 16 + th + 10;
        double top = r.Y + Math.Max(0, (r.Height - blockH) / 2);
        Skin.Draw(ctx, label, Font.SansBold, 9, Skin.WarmFaint, new Point(r.X + 2, top + 1));
        Skin.Draw(ctx, value, Font.MonoMed, 10.5, Skin.Warm, new Point(r.Right - 2, top), 1, 0);
        var track = new Rect(r.X + 2, Math.Min(r.Bottom - th - 5, top + 20), r.Width - 4, th);
        Recess(ctx, track, th / 2);
        double capW = 22, x = track.X + capW / 2 + (track.Width - capW) * t;
        if (t > 0.01)
            ctx.DrawRectangle(TrackFill, null, new Rect(track.X + 3, track.Center.Y - 1.5, Math.Max(0, x - track.X - 3), 3), 1.5, 1.5);
        var cap = new Rect(x - capW / 2, track.Center.Y - th / 2 - 4, capW, th + 8);
        ctx.DrawRectangle(CapBrush, Skin.Pen(0xFF241630, 1), cap, 5, 5, KeyShadow);
        ctx.FillRectangle(Skin.Brush(down ? Skin.Coral : Skin.Lav4), new Rect(x - 0.75, cap.Y + 4, 1.5, cap.Height - 8));
        return new Rect(track.X, track.Y - 10, track.Width, th + 20);
    }

    public static double SliderValue(Rect track, Point p) => Math.Clamp((p.X - track.X - 11) / Math.Max(1, track.Width - 22), 0, 1);

    public static void Caption(DrawingContext ctx, string s, Point p, double ax = 0)
        => Skin.Draw(ctx, s, Font.SansBold, 9, Skin.WarmFaint, p, ax, 0);

    public static IBrush Cap => CapBrush;
    public static BoxShadows CapShadow => KeyShadow;
    public static BoxShadows CoralGlow => Glow;
}

/// <summary>Small vector pictograms, drawn rather than taken from a font so they render identically in the browser.</summary>
public static class Icons
{
    public static void Draw(DrawingContext ctx, string name, Point c, double s, uint color)
    {
        double h = s / 2;
        var pen = Skin.Pen(color, Math.Max(1.3, s / 11));
        var dot = Skin.Pen(color, Math.Max(1.2, s / 12), 1);
        var fill = Skin.Brush(color);
        Point P(double x, double y) => new(c.X + x * h, c.Y + y * h);
        switch (name)
        {
            case "select":
            {
                var g = new StreamGeometry();
                using (var k = g.Open())
                {
                    k.BeginFigure(P(-0.55, -0.85), true);
                    k.LineTo(P(0.6, 0.15)); k.LineTo(P(0.05, 0.2)); k.LineTo(P(0.4, 0.85));
                    k.LineTo(P(0.1, 0.95)); k.LineTo(P(-0.22, 0.32)); k.LineTo(P(-0.55, 0.65));
                    k.EndFigure(true);
                }
                ctx.DrawGeometry(fill, null, g);
                break;
            }
            case "dist":
                ctx.DrawLine(dot, P(-0.6, 0.55), P(0.6, -0.55));
                Cross(ctx, pen, P(-0.6, 0.55), h * 0.32); Cross(ctx, pen, P(0.6, -0.55), h * 0.32);
                break;
            case "ellipse":
                using (ctx.PushTransform(Matrix.CreateRotation(-0.45) * Matrix.CreateTranslation(c.X, c.Y)))
                    ctx.DrawEllipse(null, dot, default, h * 0.95, h * 0.58);
                Cross(ctx, pen, P(-0.84, 0.4), h * 0.24); Cross(ctx, pen, P(0.84, -0.4), h * 0.24);
                break;
            case "trace":
            {
                var g = new StreamGeometry();
                using (var k = g.Open())
                {
                    k.BeginFigure(P(-0.8, 0.1), false);
                    k.CubicBezierTo(P(-0.9, -0.9), P(0.1, -0.9), P(0.3, -0.45));
                    k.CubicBezierTo(P(0.5, -0.1), P(1.0, -0.1), P(0.8, 0.5));
                    k.CubicBezierTo(P(0.6, 1.0), P(-0.7, 0.95), P(-0.8, 0.1));
                    k.EndFigure(false);
                }
                ctx.DrawGeometry(null, pen, g);
                break;
            }
            case "angle":
                ctx.DrawLine(pen, P(-0.8, 0.7), P(0.8, 0.7));
                ctx.DrawLine(pen, P(-0.8, 0.7), P(0.45, -0.8));
                Arc(ctx, dot, P(-0.8, 0.7), h * 0.85, -0.88, 0);
                break;
            case "text":
                ctx.DrawLine(pen, P(-0.6, -0.7), P(0.6, -0.7));
                ctx.DrawLine(pen, P(0, -0.7), P(0, 0.75));
                ctx.DrawLine(pen, P(-0.25, 0.75), P(0.25, 0.75));
                break;
            case "delete":
                ctx.DrawLine(pen, P(-0.6, -0.6), P(0.6, 0.6));
                ctx.DrawLine(pen, P(0.6, -0.6), P(-0.6, 0.6));
                break;
            case "clear":
                ctx.DrawLine(pen, P(-0.7, -0.5), P(0.7, -0.5));
                ctx.DrawLine(pen, P(-0.25, -0.8), P(0.25, -0.8));
                ctx.DrawLine(pen, P(-0.5, -0.5), P(-0.4, 0.85)); ctx.DrawLine(pen, P(0.5, -0.5), P(0.4, 0.85));
                ctx.DrawLine(pen, P(-0.4, 0.85), P(0.4, 0.85));
                break;
            case "play":
                Poly(ctx, fill, P(-0.5, -0.75), P(0.75, 0), P(-0.5, 0.75));
                break;
            case "pause":
                ctx.FillRectangle(fill, new Rect(P(-0.6, -0.7), P(-0.15, 0.7)));
                ctx.FillRectangle(fill, new Rect(P(0.15, -0.7), P(0.6, 0.7)));
                break;
            case "prev":
                Poly(ctx, fill, P(0.65, -0.7), P(-0.35, 0), P(0.65, 0.7));
                ctx.FillRectangle(fill, new Rect(P(-0.7, -0.7), P(-0.42, 0.7)));
                break;
            case "next":
                Poly(ctx, fill, P(-0.65, -0.7), P(0.35, 0), P(-0.65, 0.7));
                ctx.FillRectangle(fill, new Rect(P(0.42, -0.7), P(0.7, 0.7)));
                break;
            case "left":
                Poly(ctx, fill, P(0.45, -0.7), P(-0.55, 0), P(0.45, 0.7));
                break;
            case "right":
                Poly(ctx, fill, P(-0.45, -0.7), P(0.55, 0), P(-0.45, 0.7));
                break;
            case "store":
                ctx.DrawRectangle(null, pen, new Rect(P(-0.85, -0.5), P(0.85, 0.7)), 2, 2);
                ctx.DrawLine(pen, P(-0.3, -0.8), P(0.3, -0.8));
                ctx.DrawEllipse(null, pen, P(0, 0.1), h * 0.36, h * 0.36);
                break;
            case "clip":
                ctx.DrawRectangle(null, pen, new Rect(P(-0.9, -0.6), P(0.9, 0.6)), 2, 2);
                for (int i = -1; i <= 1; i++)
                {
                    ctx.FillRectangle(fill, new Rect(P(i * 0.55 - 0.12, -0.45), P(i * 0.55 + 0.12, -0.25)));
                    ctx.FillRectangle(fill, new Rect(P(i * 0.55 - 0.12, 0.25), P(i * 0.55 + 0.12, 0.45)));
                }
                break;
            case "review":
                for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                    ctx.DrawRectangle(null, pen, new Rect(P(-0.8 + i * 0.9, -0.8 + j * 0.9), P(-0.1 + i * 0.9, -0.1 + j * 0.9)), 1.5, 1.5);
                break;
            case "up":
                ctx.DrawLine(pen, P(-0.6, 0.3), P(0, -0.3)); ctx.DrawLine(pen, P(0, -0.3), P(0.6, 0.3));
                break;
            case "down":
                ctx.DrawLine(pen, P(-0.6, -0.3), P(0, 0.3)); ctx.DrawLine(pen, P(0, 0.3), P(0.6, -0.3));
                break;
            case "check":
                ctx.DrawLine(pen, P(-0.6, 0.05), P(-0.15, 0.5)); ctx.DrawLine(pen, P(-0.15, 0.5), P(0.65, -0.5));
                break;
            case "freeze":
                for (int i = 0; i < 3; i++)
                {
                    double a = i * Math.PI / 3, x = Math.Cos(a), y = Math.Sin(a);
                    ctx.DrawLine(pen, P(-x * 0.85, -y * 0.85), P(x * 0.85, y * 0.85));
                }
                break;
        }
    }

    public static void Cross(DrawingContext ctx, IPen pen, Point p, double r)
    {
        ctx.DrawLine(pen, new Point(p.X - r, p.Y), new Point(p.X + r, p.Y));
        ctx.DrawLine(pen, new Point(p.X, p.Y - r), new Point(p.X, p.Y + r));
    }

    public static void Poly(DrawingContext ctx, IBrush fill, Point a, Point b, Point c2)
    {
        var g = new StreamGeometry();
        using (var k = g.Open()) { k.BeginFigure(a, true); k.LineTo(b); k.LineTo(c2); k.EndFigure(true); }
        ctx.DrawGeometry(fill, null, g);
    }

    /// <summary>Circular arc from angle a0 to a1 (radians, screen orientation).</summary>
    public static void Arc(DrawingContext ctx, IPen pen, Point c, double r, double a0, double a1)
    {
        var g = new StreamGeometry();
        using (var k = g.Open())
        {
            k.BeginFigure(new Point(c.X + Math.Cos(a0) * r, c.Y + Math.Sin(a0) * r), false);
            int n = Math.Max(2, (int)(Math.Abs(a1 - a0) / 0.2));
            for (int i = 1; i <= n; i++)
            {
                double a = a0 + (a1 - a0) * i / n;
                k.LineTo(new Point(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r));
            }
            k.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, g);
    }
}
