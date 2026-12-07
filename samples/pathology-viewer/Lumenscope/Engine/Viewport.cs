using System;
using Avalonia;

namespace Lumenscope.Engine;

/// <summary>
/// The optical state of one microscope view: where it looks, how far it is zoomed, its rotation, focal plane and stain.
/// Screen pixels relate to world micrometres by <c>screen = R(θ)·(world − centre) / umPerPx</c>.
/// It also owns the smooth motions: cursor-anchored zoom, inertial panning and fly-to.
/// </summary>
public sealed class Viewport
{
    public const double MinMag = 0.5, MaxMag = 80;

    Specimen _specimen;
    double _cx, _cy, _um = 5, _rot, _focus;

    public Viewport(Specimen specimen, StainProfile? profile = null)
    {
        _specimen = specimen;
        Profile = profile ?? new StainProfile();
        Profile.Changed += () => Changed?.Invoke(ViewportChange.Stain);
        Home();
    }

    public event Action<ViewportChange>? Changed;

    public StainProfile Profile { get; }
    public Specimen Specimen
    {
        get => _specimen;
        set { if (_specimen == value) return; _specimen = value; StopMotion(); Home(); Changed?.Invoke(ViewportChange.Specimen); }
    }

    public double CenterX => _cx;
    public double CenterY => _cy;
    public double UmPerPx => _um;
    public double Rotation => _rot;
    public double Focus => _focus;
    public double Magnification => 10.0 / _um;
    public Size ScreenSize { get; set; } = new(800, 600);

    public void Home()
    {
        _cx = _specimen.HomeX; _cy = _specimen.HomeY; _um = 10.0 / _specimen.HomeMagnification; _rot = 0;
        Changed?.Invoke(ViewportChange.Camera);
    }

    public void Set(double cx, double cy, double umPerPx, double rotation, bool notify = true)
    {
        _cx = Math.Clamp(cx, -500, _specimen.Width + 500);
        _cy = Math.Clamp(cy, -500, _specimen.Height + 500);
        _um = Math.Clamp(umPerPx, 10.0 / MaxMag, 10.0 / MinMag);
        _rot = NormaliseAngle(rotation);
        if (notify) Changed?.Invoke(ViewportChange.Camera);
    }

    public void SetFocus(double focus)
    {
        focus = Math.Clamp(focus, -4, 4);
        if (Math.Abs(focus - _focus) < 1e-4) return;
        _focus = focus;
        Changed?.Invoke(ViewportChange.Focus);
    }

    public static double NormaliseAngle(double a)
    {
        a %= Math.PI * 2;
        if (a > Math.PI) a -= Math.PI * 2;
        if (a < -Math.PI) a += Math.PI * 2;
        return a;
    }

    public Point WorldToScreen(Point w)
    {
        double dx = w.X - _cx, dy = w.Y - _cy, c = Math.Cos(_rot), s = Math.Sin(_rot);
        return new Point((dx * c - dy * s) / _um + ScreenSize.Width / 2, (dx * s + dy * c) / _um + ScreenSize.Height / 2);
    }

    public Point ScreenToWorld(Point p)
    {
        double vx = (p.X - ScreenSize.Width / 2) * _um, vy = (p.Y - ScreenSize.Height / 2) * _um;
        double c = Math.Cos(_rot), s = Math.Sin(_rot);
        return new Point(_cx + vx * c + vy * s, _cy - vx * s + vy * c);
    }

    /// <summary>Matrix that maps world micrometres to screen pixels, for drawing world-space geometry.</summary>
    public Matrix WorldMatrix =>
        Matrix.CreateTranslation(-_cx, -_cy) * Matrix.CreateScale(1 / _um, 1 / _um) * Matrix.CreateRotation(_rot) *
        Matrix.CreateTranslation(ScreenSize.Width / 2, ScreenSize.Height / 2);

    // ───────────────────────────── motion ─────────────────────────────

    double _zoomTarget = double.NaN; Point _zoomAnchor;
    Vector _velocity;
    Fly? _fly;

    sealed record Fly(double X0, double Y0, double Um0, double R0, double X1, double Y1, double Um1, double R1, double Duration)
    {
        public double T;
    }

    public bool IsMoving => !double.IsNaN(_zoomTarget) || _velocity.Length > 2 || _fly != null;

    public void StopMotion() { _zoomTarget = double.NaN; _velocity = default; _fly = null; }

    /// <summary>Zooms by a factor towards a screen point, smoothly.</summary>
    public void ZoomAt(Point screen, double factor, bool animate = true)
    {
        _fly = null;
        double from = double.IsNaN(_zoomTarget) ? _um : _zoomTarget;
        double target = Math.Clamp(from / factor, 10.0 / MaxMag, 10.0 / MinMag);
        if (!animate) { ApplyZoom(screen, target); return; }
        _zoomTarget = target; _zoomAnchor = screen;
        FrameLoop.Wake();
    }

    public void ZoomToMagnification(double mag, bool animate = true)
    {
        double from = double.IsNaN(_zoomTarget) ? _um : _zoomTarget;
        ZoomAt(new Point(ScreenSize.Width / 2, ScreenSize.Height / 2), from / (10.0 / mag), animate);
    }

    void ApplyZoom(Point anchor, double um)
    {
        var w = ScreenToWorld(anchor);
        _um = um;
        var w2 = ScreenToWorld(anchor);
        Set(_cx + w.X - w2.X, _cy + w.Y - w2.Y, _um, _rot);
    }

    /// <summary>Pans by a screen-space delta (positive moves the content with the pointer).</summary>
    public void PanBy(Vector screenDelta)
    {
        double c = Math.Cos(_rot), s = Math.Sin(_rot);
        double vx = -screenDelta.X * _um, vy = -screenDelta.Y * _um;
        Set(_cx + vx * c + vy * s, _cy - vx * s + vy * c, _um, _rot);
    }

    public void Fling(Vector screenVelocity)
    {
        _velocity = screenVelocity.Length > 4000 ? screenVelocity / screenVelocity.Length * 4000 : screenVelocity;
        if (_velocity.Length > 30) FrameLoop.Wake(); else _velocity = default;
    }

    public void RotateBy(double radians) => Set(_cx, _cy, _um, _rot + radians);

    /// <summary>Glides to a camera position with a zoom-out-and-in arc.</summary>
    public void FlyTo(double x, double y, double mag, double rotation = double.NaN, double duration = 1.1)
    {
        StopMotion();
        double r1 = double.IsNaN(rotation) ? _rot : _rot + NormaliseAngle(rotation - _rot);
        _fly = new Fly(_cx, _cy, _um, _rot, x, y, Math.Clamp(10.0 / mag, 10.0 / MaxMag, 10.0 / MinMag), r1, duration);
        FrameLoop.Wake();
    }

    /// <summary>Advances motion; call once per frame. Returns true while still moving.</summary>
    public bool Step(double dt)
    {
        bool moving = false;
        if (_fly != null)
        {
            var f = _fly;
            f.T = Math.Min(1, f.T + dt / f.Duration);
            double e = f.T < 0.5 ? 4 * f.T * f.T * f.T : 1 - Math.Pow(-2 * f.T + 2, 3) / 2;
            // Zoom out in the middle of long hops so the context stays visible.
            double dist = Math.Sqrt((f.X1 - f.X0) * (f.X1 - f.X0) + (f.Y1 - f.Y0) * (f.Y1 - f.Y0));
            double spanUm = Math.Max(f.Um0, f.Um1) * Math.Max(ScreenSize.Width, 1);
            double lift = Math.Clamp(dist / spanUm, 0, 3) * 0.55;
            double logUm = Lerp(Math.Log(f.Um0), Math.Log(f.Um1), e) + lift * Math.Sin(Math.PI * e);
            Set(Lerp(f.X0, f.X1, e), Lerp(f.Y0, f.Y1, e), Math.Exp(logUm), Lerp(f.R0, f.R1, e));
            if (f.T >= 1) _fly = null; else moving = true;
        }
        if (!double.IsNaN(_zoomTarget))
        {
            double k = 1 - Math.Exp(-dt * 16);
            double next = Math.Exp(Lerp(Math.Log(_um), Math.Log(_zoomTarget), k));
            if (Math.Abs(Math.Log(next / _zoomTarget)) < 0.002) { next = _zoomTarget; _zoomTarget = double.NaN; }
            else moving = true;
            ApplyZoom(_zoomAnchor, next);
        }
        if (_velocity.Length > 0)
        {
            PanBy(_velocity * dt);
            _velocity *= Math.Exp(-dt * 4.2);
            if (_velocity.Length < 12) _velocity = default; else moving = true;
        }
        return moving;
    }

    static double Lerp(double a, double b, double t) => a + (b - a) * t;
}

public enum ViewportChange { Camera, Focus, Stain, Specimen }
